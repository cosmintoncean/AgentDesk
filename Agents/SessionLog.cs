using System.Globalization;
using System.Text.Json;

namespace AgentDesk.Agents;

public enum SessionPhase { Busy, Waiting, Finished, Idle }

public sealed record SessionReading(SessionPhase Phase, string? Detail, string? Project, DateTime Time);

/// <summary>
/// Reads the phase of a session from the last lines of its log. Only event types, tool names and the working
/// folder are used. Message text is never kept, so it cannot reach a bubble.
/// </summary>
public static class SessionLog
{
    // File edits finish at once unless the agent is asking permission. Commands can be slow, so they never time out.
    private static readonly TimeSpan EditGrace = TimeSpan.FromSeconds(10), ReplyGrace = TimeSpan.FromSeconds(8);

    public static SessionReading? ReadClaude(IReadOnlyList<string> lines, DateTime now) => Read(lines, now, Claude);

    public static SessionReading? ReadCodex(IReadOnlyList<string> lines, DateTime now) => Read(lines, now, Codex);

    private static SessionReading? Read(IReadOnlyList<string> lines, DateTime now,
        Func<JsonElement, TimeSpan, (SessionPhase Phase, string? Detail)?> parse)
    {
        (SessionPhase Phase, string? Detail)? found = null;
        DateTime time = default;
        string? project = null;
        for (int i = lines.Count - 1; i >= 0 && (found is null || project is null); i--)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            try
            {
                using var doc = JsonDocument.Parse(lines[i]);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;
                project ??= FolderName(Text(root, "cwd") ?? (root.TryGetProperty("payload", out var pay) ? Text(pay, "cwd") : null));
                if (found is not null) continue;
                var at = DateTime.TryParse(Text(root, "timestamp"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : now;
                found = parse(root, now - at);
                time = at;
            }
            catch (JsonException) { /* A line still being written. */ }
        }
        return found is { } f ? new(f.Phase, f.Detail, project, time) : null;
    }

    private static (SessionPhase, string?)? Claude(JsonElement e, TimeSpan age)
    {
        if (Flag(e, "isSidechain") || Flag(e, "isMeta")) return null;
        string? type = Text(e, "type");
        if (type is not ("user" or "assistant") || !e.TryGetProperty("message", out var message)) return null;
        if (message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("content", out var content)) return null;
        JsonElement? block = content.ValueKind == JsonValueKind.Array && content.GetArrayLength() > 0 ? content[content.GetArrayLength() - 1] : null;

        if (type == "user")
        {
            string? text = content.ValueKind == JsonValueKind.String ? content.GetString() : block is { } b ? Text(b, "text") : null;
            if (text is not null)
            {
                if (text.StartsWith("[Request interrupted", StringComparison.Ordinal)) return (SessionPhase.Idle, null);
                // Local slash commands are logged as user messages but start no work.
                if (text.StartsWith("<command-", StringComparison.Ordinal) || text.StartsWith("<local-command", StringComparison.Ordinal)) return null;
            }
            return (SessionPhase.Busy, "thinking");
        }

        if (block is { } last && Text(last, "type") == "tool_use")
        {
            string tool = Text(last, "name") ?? "";
            switch (tool)
            {
                case "AskUserQuestion": return (SessionPhase.Waiting, "question");
                case "ExitPlanMode": return (SessionPhase.Waiting, "plan ready");
                case "Edit" or "MultiEdit" or "Write" or "NotebookEdit":
                    return age > EditGrace ? (SessionPhase.Waiting, "permission") : (SessionPhase.Busy, "editing files");
                case "Bash" or "PowerShell": return (SessionPhase.Busy, "running command");
                case "Read" or "Grep" or "Glob" or "LS": return (SessionPhase.Busy, "reading files");
                case "WebFetch" or "WebSearch": return (SessionPhase.Busy, "searching web");
                case "Task" or "Agent": return (SessionPhase.Busy, "delegating");
                default: return (SessionPhase.Busy, "working");
            }
        }
        if (Text(message, "stop_reason") is "end_turn" or "stop_sequence" or "max_tokens" or "refusal") return (SessionPhase.Finished, null);
        // Text without a stop reason is either mid-turn or the end of an older log format.
        bool isText = block is { } tail && Text(tail, "type") == "text";
        return isText && age > ReplyGrace ? (SessionPhase.Finished, null) : (SessionPhase.Busy, "thinking");
    }

    private static (SessionPhase, string?)? Codex(JsonElement e, TimeSpan age)
    {
        if (!e.TryGetProperty("payload", out var p) || p.ValueKind != JsonValueKind.Object) return null;
        string? kind = Text(p, "type");
        if (Text(e, "type") == "event_msg")
            return kind switch
            {
                "task_complete" or "turn_complete" => (SessionPhase.Finished, null),
                "turn_aborted" => (SessionPhase.Idle, null),
                "task_started" or "turn_started" or "user_message" or "agent_message" or "agent_reasoning" => (SessionPhase.Busy, "thinking"),
                _ => null,
            };
        if (Text(e, "type") != "response_item") return null;
        switch (kind)
        {
            case "function_call" or "custom_tool_call" or "local_shell_call":
                string name = Text(p, "name") ?? "shell", args = Text(p, "arguments") ?? "";
                if (name == "request_user_input") return (SessionPhase.Waiting, "question");
                if (args.Contains("\"require_escalated\"", StringComparison.Ordinal) && age > EditGrace) return (SessionPhase.Waiting, "permission");
                if (name == "apply_patch") return age > EditGrace ? (SessionPhase.Waiting, "permission") : (SessionPhase.Busy, "editing files");
                if (name == "update_plan") return (SessionPhase.Busy, "planning");
                bool shell = name.Contains("shell", StringComparison.Ordinal) || name.StartsWith("exec", StringComparison.Ordinal);
                return (SessionPhase.Busy, shell ? "running command" : "working");
            case "web_search_call": return (SessionPhase.Busy, "searching web");
            case "reasoning" or "function_call_output" or "custom_tool_call_output": return (SessionPhase.Busy, "thinking");
            default: return null;
        }
    }

    private static string? FolderName(string? path)
    {
        string name = (path ?? "").TrimEnd('/', '\\');
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        return name.Length == 0 || name.EndsWith(':') ? null : name;
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
