using System.Globalization;
using System.Text.Json;

namespace AgentDesk.Agents;

public enum SessionPhase { Busy, Waiting, Finished, Idle, Limited }

public sealed record SessionReading(SessionPhase Phase, string? Detail, string? Folder, DateTime Time)
{
    public string? Id { get; init; }
    public DateTime? Started { get; init; }
    /// <summary>Reported by a hook, so it is known rather than guessed.</summary>
    public bool Live { get; init; }
    /// <summary>Runs in the cloud, so no process on this PC belongs to it.</summary>
    public bool Cloud { get; init; }
    /// <summary>For <see cref="SessionPhase.Limited"/>: when work can go on.</summary>
    public (DateTime Until, bool Known)? Limit { get; init; }
    /// <summary>The newest finished test run in the log. Its agent is filled in later.</summary>
    public CheckResult? Check { get; init; }
    /// <summary>The loaded model, for a server on this PC.</summary>
    public string? Model { get; init; }
    public string? Project => SessionLog.FolderName(Folder);
}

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
        string? folder = null;
        (DateTime, bool)? limit = null;
        for (int i = lines.Count - 1; i >= 0 && (found is null || folder is null); i--)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            try
            {
                using var doc = JsonDocument.Parse(lines[i]);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;
                folder ??= Text(root, "cwd") ?? (root.TryGetProperty("payload", out var pay) ? Text(pay, "cwd") : null);
                if (found is not null) continue;
                var at = DateTime.TryParse(Text(root, "timestamp"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : now;
                found = parse(root, now - at);
                time = at;
                if (found?.Phase == SessionPhase.Limited) limit = UsageLimit.Read(ErrorText(root), at);
            }
            catch (JsonException) { /* A line still being written. */ }
        }
        return found is { } f ? new(f.Phase, f.Detail, folder, time) { Check = LastCheck(lines), Limit = limit } : null;
    }

    /// <summary>The error message of a turn that failed.</summary>
    private static string? ErrorText(JsonElement root)
    {
        if (root.TryGetProperty("payload", out var p)) return p.TryGetProperty("error", out var e) ? Text(e, "message") : null;
        return Parts(root).Select(part => Text(part, "text")).FirstOrDefault(t => t is not null);
    }

    /// <summary>Pairs the newest test command with its result. Only the verdict leaves this method.</summary>
    private static CheckResult? LastCheck(IReadOnlyList<string> lines)
    {
        var results = new Dictionary<string, (bool Passed, DateTime Time)>();
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            // Most lines have nothing to do with tool calls, so look before parsing.
            string line = lines[i];
            bool result = line.Contains("\"tool_result\"", StringComparison.Ordinal) || line.Contains("_call_output\"", StringComparison.Ordinal);
            if (!result && !(results.Count > 0 && (line.Contains("\"tool_use\"", StringComparison.Ordinal) || line.Contains("\"function_call\"", StringComparison.Ordinal)))) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                foreach (var part in Parts(doc.RootElement))
                {
                    string? id = Text(part, "tool_use_id") ?? Text(part, "call_id") ?? Text(part, "id");
                    if (id is null) continue;
                    switch (Text(part, "type"))
                    {
                        case "tool_result":
                            string said = part.TryGetProperty("content", out var c) ? c.ToString() : "";
                            // A refused command is also an error, but only a command that ran has an exit code.
                            bool? ran = Flag(part, "is_error") ? TestRun.ExitPassed(said) : said.StartsWith("Command running in background", StringComparison.Ordinal) ? null : true;
                            Add(ran);
                            break;
                        case "function_call_output":
                            Add(part.TryGetProperty("output", out var o) ? TestRun.ExitPassed(o.ToString()) : null);
                            break;
                        case "tool_use" or "function_call" when results.TryGetValue(id, out var r):
                            if (TestRun.Judge(default, Command(part), r.Passed, id, r.Time) is { } check) return check;
                            break;
                    }
                    void Add(bool? passed)
                    {
                        if (passed is { } p && DateTime.TryParse(Text(doc.RootElement, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t))
                            results[id] = (p, t);
                    }
                }
            }
            catch (JsonException) { /* A line still being written. */ }
        }
        return null;
    }

    private static IEnumerable<JsonElement> Parts(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return [];
        if (root.TryGetProperty("payload", out var payload)) return [payload];
        return root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.Object && m.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array ? c.EnumerateArray() : [];
    }

    private static string? Command(JsonElement call)
    {
        if (call.TryGetProperty("input", out var input)) return Text(input, "command");
        using var args = JsonDocument.Parse(Text(call, "arguments") ?? "{}");
        if (Text(args.RootElement, "cmd") is { } cmd) return cmd;
        if (args.RootElement.ValueKind != JsonValueKind.Object || !args.RootElement.TryGetProperty("command", out var c)) return null;
        return c.ValueKind == JsonValueKind.Array ? string.Join(' ', c.EnumerateArray()) : c.ToString();
    }

    private static (SessionPhase, string?)? Claude(JsonElement e, TimeSpan age)
    {
        if (Flag(e, "isSidechain") || Flag(e, "isMeta")) return null;
        string? type = Text(e, "type");
        if (type is not ("user" or "assistant") || !e.TryGetProperty("message", out var message)) return null;
        if (message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("content", out var content)) return null;
        // A turn that ended in an error looks like a normal reply otherwise.
        if (Flag(e, "isApiErrorMessage")) return (Text(e, "error") is "rate_limit" or "billing_error" ? SessionPhase.Limited : SessionPhase.Idle, null);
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
            var (phase, detail) = Activity(tool);
            return detail == "editing files" && age > EditGrace ? (SessionPhase.Waiting, "permission") : (phase, detail);
        }
        if (Text(message, "stop_reason") is "end_turn" or "stop_sequence" or "max_tokens" or "refusal") return (SessionPhase.Finished, null);
        // Text without a stop reason is either mid-turn or the end of an older log format.
        bool isText = block is { } tail && Text(tail, "type") == "text";
        return isText && age > ReplyGrace ? (SessionPhase.Finished, null) : (SessionPhase.Busy, "thinking");
    }

    /// <summary>What a tool call means for the bubble. Covers the tool names of all three agents.</summary>
    public static (SessionPhase Phase, string Detail) Activity(string tool) => tool switch
    {
        "AskUserQuestion" or "request_user_input" or "ask_user_question" => (SessionPhase.Waiting, "question"),
        "ExitPlanMode" or "exit_plan_mode" => (SessionPhase.Waiting, "plan ready"),
        "Edit" or "MultiEdit" or "Write" or "NotebookEdit" or "apply_patch" or "search_replace" or "write" => (SessionPhase.Busy, "editing files"),
        "Bash" or "PowerShell" or "shell" or "shell_command" or "exec_command" or "local_shell" or "run_terminal_command" => (SessionPhase.Busy, "running command"),
        "Read" or "Grep" or "Glob" or "LS" or "read_file" or "grep" or "list_dir" => (SessionPhase.Busy, "reading files"),
        "WebFetch" or "WebSearch" or "web_search" or "web_fetch" => (SessionPhase.Busy, "searching web"),
        "Task" or "Agent" or "spawn_subagent" or "spawn_agent" => (SessionPhase.Busy, "delegating"),
        "TodoWrite" or "update_plan" or "todo_write" => (SessionPhase.Busy, "planning"),
        _ => (SessionPhase.Busy, "working"),
    };

    private static (SessionPhase, string?)? Codex(JsonElement e, TimeSpan age)
    {
        if (!e.TryGetProperty("payload", out var p) || p.ValueKind != JsonValueKind.Object) return null;
        string? kind = Text(p, "type");
        if (Text(e, "type") == "event_msg")
            return kind switch
            {
                "task_complete" or "turn_complete" when p.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object =>
                    (Text(error, "codex_error_info") is "usage_limit_exceeded" or "rate_limit_exceeded" ? SessionPhase.Limited : SessionPhase.Idle, null),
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

    internal static string? FolderName(string? path)
    {
        string name = (path ?? "").TrimEnd('/', '\\');
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        return name.Length == 0 || name.EndsWith(':') ? null : name;
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Flag(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
