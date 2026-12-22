using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <param name="Summary">The command, file or address to be approved. Shown only on the approval card.</param>
public sealed record ApprovalAsk(AgentKind Agent, string SessionId, string Tool, string Summary, string? Project)
{
    /// <summary>Recognises the same call when it finishes.</summary>
    public string Call { get; init; } = "";
}

/// <summary>
/// What the agents' hooks have reported. Payloads carry prompts and tool output; only event names, tool names, the
/// folder and test results are kept, plus the thing to approve while an approval is open.
/// </summary>
public sealed partial class HookBoard
{
    private static readonly TimeSpan KeepOpen = TimeSpan.FromHours(2), KeepFinished = TimeSpan.FromMinutes(15), KeepCloud = TimeSpan.FromMinutes(30), LateEvent = TimeSpan.FromSeconds(1.5);

    private sealed class Session
    {
        public SessionPhase Phase = SessionPhase.Idle;
        public string? Detail, Folder, Asked;
        public DateTime Time, AskedAt, Ended = DateTime.MinValue;
        public bool Holding;
        public DateTime? Started;
        public bool Closed, Cloud;
        public (DateTime Until, bool Known)? Limit;
    }

    private readonly object gate = new();
    private readonly Dictionary<(AgentKind Agent, string Id), Session> sessions = [];
    private readonly Queue<CheckResult> checks = [];
    private readonly HashSet<string> seenCalls = [];
    private readonly DateTime started = DateTime.UtcNow;

    /// <returns>The event, its session and its tool call, and an approval request when the event is one.</returns>
    public (string Event, AgentKind Agent, string SessionId, string Call, ApprovalAsk? Ask)? Handle(AgentKind source, string json, DateTime now, bool cloud = false)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement;
        if (e.ValueKind != JsonValueKind.Object) return null;
        // Grok also runs the hooks in Claude's settings. Only Grok sends camelCase names.
        bool grok = Text(e, "sessionId") is not null;
        var agent = grok ? AgentKind.Grok : source;
        string? name = Text(e, "hook_event_name"), id = Text(e, "session_id") ?? Text(e, "sessionId");
        if (name is null || id is null) return null;
        string tool = Text(e, "tool_name") ?? Text(e, "toolName") ?? "", call = tool + Raw(e, "tool_input");

        lock (gate)
        {
            if (!sessions.TryGetValue((agent, id), out var s)) sessions[(agent, id)] = s = new Session();
            s.Cloud = cloud;
            // Each event takes its own way through the network, so an older one can arrive last.
            if (cloud && now < s.Time) return null;
            // A subagent can work in another folder, so only the main session names the project.
            if (Text(e, "agent_id") is null || s.Folder is null) s.Folder = Text(e, "cwd") ?? s.Folder;
            ApprovalAsk? ask = null;
            // Calls that run beside an open question must not hide it.
            bool beside = s.Asked is not null && s.Asked != call && (s.Holding || now - s.AskedAt < LateEvent);
            switch (name)
            {
                case "SessionStart": Set(SessionPhase.Idle, null); break;
                case "UserPromptSubmit":
                    s.Started = now;
                    Set(SessionPhase.Busy, "thinking");
                    break;
                case "PreToolUse":
                    // Tool events are sent in the background and can land just after the turn has ended.
                    if (now - s.Ended < LateEvent || s.Asked is not null && now - s.AskedAt < LateEvent || beside) break;
                    s.Started ??= now;
                    var (phase, detail) = SessionLog.Activity(tool);
                    Set(phase, detail);
                    break;
                case "PostToolUse" or "PostToolUseFailure":
                    Report(FinishedCheck(agent, e, tool, name));
                    if (!beside && s.Phase is (SessionPhase.Busy or SessionPhase.Waiting)) Set(SessionPhase.Busy, "thinking");
                    break;
                case "PermissionRequest":
                    var asked = SessionLog.Activity(tool);
                    if (asked.Phase == SessionPhase.Waiting) { Set(SessionPhase.Waiting, asked.Detail); break; }
                    Set(SessionPhase.Waiting, "approve " + Short(tool));
                    ask = new(agent, id, tool, Summary(e), SessionLog.FolderName(s.Folder)) { Call = call };
                    (s.Asked, s.AskedAt) = (call, now);
                    break;
                case "Notification":
                    switch (Text(e, "notification_type") ?? Text(e, "notificationType"))
                    {
                        case "permission_prompt" when s.Phase != SessionPhase.Waiting: Set(SessionPhase.Waiting, "approval"); break;
                        case "elicitation_dialog" or "elicitation_url_dialog" or "agent_needs_input": Set(SessionPhase.Waiting, "input needed"); break;
                    }
                    break;
                case "Stop": End(SessionPhase.Finished); break;
                case "StopFailure" when Text(e, "error") is "rate_limit" or "billing_error":
                    End(SessionPhase.Limited);
                    s.Limit = UsageLimit.Read(Text(e, "last_assistant_message") ?? Text(e, "lastAssistantMessage"), now);
                    break;
                case "StopFailure" or "StopCancelled": End(SessionPhase.Idle); break;
                case "SessionEnd":
                    End(SessionPhase.Idle);
                    s.Closed = true;
                    break;
            }
            return (name, agent, id, call, ask);

            void Set(SessionPhase phase, string? detail) => (s.Phase, s.Detail, s.Time, s.Closed, s.Asked) = (phase, detail, now, false, null);
            void End(SessionPhase phase)
            {
                Set(phase, null);
                (s.Started, s.Ended) = (null, now);
            }
        }
    }

    /// <summary>Tells the board that an approval is held open, and later whether it was answered.</summary>
    public void Hold(ApprovalAsk ask, bool holding, bool answered, DateTime now)
    {
        lock (gate)
        {
            if (!sessions.TryGetValue((ask.Agent, ask.SessionId), out var s) || s.Asked != ask.Call) return;
            s.Holding = holding;
            if (answered) (s.Phase, s.Detail, s.Time, s.Asked) = (SessionPhase.Busy, "working", now, null);
        }
    }

    public List<CheckResult> TakeChecks()
    {
        lock (gate)
        {
            var all = checks.ToList();
            checks.Clear();
            return all;
        }
    }

    /// <summary>Combines hook and log readings. For the same session the newer one wins, and hooks win a tie.</summary>
    public List<SessionReading> Merge(AgentKind agent, IReadOnlyList<SessionReading> logs, DateTime now)
    {
        lock (gate)
        {
            foreach (var key in sessions.Where(p => now - p.Value.Time > (p.Value is { Cloud: true, Phase: SessionPhase.Busy } ? KeepCloud : p.Value.Phase is SessionPhase.Busy or SessionPhase.Waiting or SessionPhase.Limited ? KeepOpen : KeepFinished)).Select(p => p.Key).ToList())
                sessions.Remove(key);
            var result = new List<SessionReading>();
            foreach (var log in logs)
            {
                if (log.Check is { } check && check.Time > started) Report(check with { Agent = agent });
                if (log.Id is null || !sessions.TryGetValue((agent, log.Id), out var s) || log.Time > s.Time.AddSeconds(2)
                    // Codex sends no event for a turn that fails, so the end of a turn in the log always counts.
                    || log.Time > s.Time && !s.Closed && log.Phase is (SessionPhase.Finished or SessionPhase.Idle or SessionPhase.Limited)) result.Add(log);
                else if (!s.Closed) result.Add(Reading(log.Id, s) with { Folder = s.Folder ?? log.Folder });
            }
            foreach (var ((kind, id), s) in sessions)
                if (kind == agent && !s.Closed && !logs.Any(l => l.Id == id)) result.Add(Reading(id, s));
            return result;
        }
        static SessionReading Reading(string id, Session s) => new(s.Phase, s.Detail, s.Folder, s.Time) { Id = id, Started = s.Started, Live = true, Cloud = s.Cloud, Limit = s.Phase == SessionPhase.Limited ? s.Limit : null };
    }

    /// <summary>A test run can be seen by a hook and in the log, so each call counts once.</summary>
    private void Report(CheckResult? check)
    {
        if (check is not null && (check.CallId is null || seenCalls.Add(check.CallId))) checks.Enqueue(check);
    }

    // ---- Details of a tool call ---------------------------------------------------------------------------

    private static string Short(string tool)
    {
        if (tool.StartsWith("mcp__", StringComparison.Ordinal)) tool = tool[(tool.LastIndexOf("__", StringComparison.Ordinal) + 2)..];
        return tool.Length == 0 ? "tool" : tool.Length > 14 ? tool[..13] + "…" : tool;
    }

    /// <summary>Everything that would be approved: the command or file first, then every other argument.</summary>
    private static string Summary(JsonElement e)
    {
        if (!e.TryGetProperty("tool_input", out var input)) return "";
        if (input.ValueKind != JsonValueKind.Object) return Visible(input.ToString());
        string[] first = ["command", "file_path", "notebook_path", "url", "path"];
        var parts = input.EnumerateObject().OrderBy(p => Array.IndexOf(first, p.Name) is var i && i < 0 ? 99 : i).Select((p, i) =>
            i == 0 && first.Contains(p.Name) ? p.Value.ToString() : $"{p.Name}: {p.Value}");
        return Visible(string.Join("\n", parts));
    }

    /// <summary>Marks characters that could make a command look different from what it is, such as text direction marks.</summary>
    private static string Visible(string text) => string.Concat(text.ReplaceLineEndings("\n").EnumerateRunes().Select(r =>
        r.Value is '\n' or '\t' || Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            ? r.ToString() : $"<U+{r.Value:X4}>"));

    private static CheckResult? FinishedCheck(AgentKind agent, JsonElement e, string tool, string name)
    {
        if (SessionLog.Activity(tool).Detail != "running command" || Raw(e, "tool_input") is { } i && Background().IsMatch(i)) return null;
        if (e.TryGetProperty("is_interrupt", out var stopped) && stopped.ValueKind == JsonValueKind.True) return null;
        string output = Raw(e, "tool_response") ?? Raw(e, "toolResponse") ?? Raw(e, "toolResult") ?? Text(e, "error") ?? "";
        // Claude reports a failing command as PostToolUseFailure. The others may not say, and then nothing is shown.
        bool? passed = name == "PostToolUseFailure" ? false : agent == AgentKind.Claude ? true : TestRun.ExitPassed(output);
        return TestRun.Judge(agent, Text(e, "tool_input", "command") ?? Text(e, "toolInput", "command"), passed, Text(e, "tool_use_id") ?? Text(e, "toolUseId"));
    }

    [GeneratedRegex("\"run_in_background\"\\s*:\\s*true")]
    private static partial Regex Background();

    private static string? Raw(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetRawText() : null;

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Text(JsonElement e, string outer, string name) =>
        e.TryGetProperty(outer, out var v) && v.ValueKind == JsonValueKind.Object ? Text(v, name) : null;
}
