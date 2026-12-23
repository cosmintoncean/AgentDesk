using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>
/// Follows Claude sessions that run in the cloud. A hook there posts state words to an ntfy topic, and this reads them.
/// Anyone who learns the address could write to it, so only known words are taken from a message.
/// </summary>
public sealed partial class CloudSessions(HookBoard board) : IDisposable
{
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };
    // A server without a stream is asked again: often while a session is active, otherwise seldom, as each question can cost its owner.
    private static readonly TimeSpan Active = TimeSpan.FromMinutes(10), AskOften = TimeSpan.FromSeconds(8), AskSeldom = TimeSpan.FromSeconds(30);
    // ntfy sends a sign of life every 45 seconds.
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(110);
    private static readonly HashSet<string> Events = ["UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure", "PermissionRequest", "Notification", "Stop", "StopFailure", "SessionEnd"];

    private CancellationTokenSource? stop;

    /// <summary>Raised on a background thread.</summary>
    public event Action? Changed;

    public static string NewAddress() => "https://ntfy.sh/agentdesk-cloud-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();

    /// <summary>Strict, because the address becomes part of a shell script.</summary>
    public static bool IsValid(string address) => ValidAddress().IsMatch(address);

    /// <param name="address">null stops.</param>
    public void Follow(string? address)
    {
        stop?.Cancel();
        stop = null;
        if (address is null || !IsValid(address)) return;
        stop = new();
        _ = Run(address, stop.Token);
    }

    /// <summary>Asks the server once whether it knows the address.</summary>
    /// <returns>null on success, otherwise a sentence for the user.</returns>
    public static async Task<string?> Test(string address)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var reply = await Client.GetAsync($"{address}/json?since=1m", HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return reply.IsSuccessStatusCode ? null
                : reply.StatusCode == System.Net.HttpStatusCode.NotFound ? "The server does not know this address. Check that you copied all of it."
                : $"The server answered {(int)reply.StatusCode}. Try again later.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return "The server could not be reached. Check the address and your connection."; }
    }

    public void Dispose() => Follow(null);

    private async Task Run(string address, CancellationToken token)
    {
        string since = "2h";
        var news = DateTime.MinValue;
        var retry = AskOften;
        while (!token.IsCancellationRequested)
        {
            TimeSpan pause;
            try
            {
                using var alive = CancellationTokenSource.CreateLinkedTokenSource(token);
                alive.CancelAfter(Silence);
                using var reply = await Client.GetAsync($"{address}/json?since={since}", HttpCompletionOption.ResponseHeadersRead, alive.Token).ConfigureAwait(false);
                reply.EnsureSuccessStatusCode();
                using var reader = new StreamReader(await reply.Content.ReadAsStreamAsync(alive.Token).ConfigureAwait(false));
                while (await reader.ReadLineAsync(alive.Token).ConfigureAwait(false) is { } line)
                {
                    alive.CancelAfter(Silence);
                    if (Take(line, DateTime.UtcNow) is not { } id) continue;
                    since = id;
                    news = DateTime.UtcNow;
                    Changed?.Invoke();
                }
                pause = DateTime.UtcNow - news < Active ? AskOften : AskSeldom;
                retry = AskOften;
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
            {
                pause = retry;
                retry = TimeSpan.FromSeconds(Math.Min(retry.TotalSeconds * 2, 120));
            }
            try { await Task.Delay(pause, token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Handles one line from the server.</summary>
    /// <returns>The message's id, to continue from, or null when the line holds no message.</returns>
    public string? Take(string line, DateTime now)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var envelope = doc.RootElement;
            if (Word(envelope, "event") != "message" || Word(envelope, "id") is not { } id) return null;
            if (envelope.TryGetProperty("message", out var text) && text.ValueKind == JsonValueKind.String) Report(text.GetString()!, now);
            return id;
        }
        catch (JsonException) { return null; }
    }

    private void Report(string text, DateTime now)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var m = doc.RootElement;
            if (m.ValueKind != JsonValueKind.Object || Word(m, "e") is not { } name || !Events.Contains(name) || Word(m, "s") is not { } session) return;
            if (!m.TryGetProperty("t", out var stamp) || !stamp.TryGetInt64(out long ms) || ms is < 0 or > 4102444800000) return;
            var time = DateTime.UnixEpoch.AddMilliseconds(ms);
            string? reset = m.TryGetProperty("r", out var r) && r.ValueKind == JsonValueKind.String && r.GetString() is { Length: < 80 } full ? full : null;
            // Built anew, so that nothing else in the message can pass as a folder or a command.
            board.Handle(AgentKind.Claude, JsonSerializer.Serialize(new
            {
                hook_event_name = name, session_id = "cloud-" + session, tool_name = Word(m, "k") ?? "tool", tool_input = new { id = Word(m, "c") },
                notification_type = Word(m, "n"), error = Word(m, "x"), last_assistant_message = reset,
            }), time < now ? time : now, cloud: true);
        }
        catch (JsonException) { /* Someone else's message. */ }
    }

    private static string? Word(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s && Plain().IsMatch(s) ? s : null;

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,40}\z")]
    private static partial Regex Plain();

    [GeneratedRegex(@"\Ahttps?://[A-Za-z0-9.-]+(:\d+)?(/[A-Za-z0-9_-]{1,40})*/[A-Za-z0-9_-]{8,64}\z")]
    private static partial Regex ValidAddress();

    /// <summary>
    /// Setup script for a cloud environment. It sends event names, common tool names and the reset time of a limit. The
    /// free ntfy server takes 250 messages a day from each address, which cloud sessions share with strangers, so tool
    /// calls are only reported every few minutes.
    /// </summary>
    public static string SetupScript(string address) => IsValid(address) ? Setup.ReplaceLineEndings("\n").Replace("ADDRESS", address) : throw new ArgumentException("Not a topic address.");

    private const string Setup = """
        #!/bin/bash
        # Agent Desk: tells the office on your PC when a cloud session works, waits or stops. Never sends any text.
        mkdir -p ~/.claude
        cat > ~/.claude/agentdesk-cloud.py <<'PY'
        import hashlib, json, os, re, subprocess, sys, time
        URL = "ADDRESS"
        TOOLS = "Bash Edit Write NotebookEdit Read Grep Glob WebFetch WebSearch Task Agent TodoWrite AskUserQuestion ExitPlanMode"
        ASKS = ("AskUserQuestion", "ExitPlanMode")
        NEEDS = ("permission_prompt", "elicitation_dialog", "elicitation_url_dialog", "agent_needs_input")
        EVENTS = ("UserPromptSubmit PreToolUse PostToolUse PostToolUseFailure PermissionRequest Notification "
                  "Stop StopFailure SessionEnd").split()

        def install():
            path = os.path.expanduser("~/.claude/settings.json")
            settings = json.load(open(path)) if os.path.exists(path) else {}
            hooks = settings.setdefault("hooks", {})
            for name in EVENTS:
                hook = {"type": "command", "command": "python3 ~/.claude/agentdesk-cloud.py", "timeout": 5}
                if "ToolUse" in name:
                    hook["async"] = True
                others = [g for g in hooks.get(name, []) if "agentdesk-cloud" not in json.dumps(g)]
                hooks[name] = others + [{"hooks": [hook]}]
            json.dump(settings, open(path + ".tmp", "w"), indent=2)
            os.replace(path + ".tmp", path)

        def short(value):
            return hashlib.sha256(str(value).encode()).hexdigest()[:12]

        def report():
            e, now = json.load(sys.stdin), time.time()
            name, tool, note = e.get("hook_event_name"), e.get("tool_name", ""), e.get("notification_type")
            session, call = short(e.get("session_id")), short([tool, e.get("tool_input")])
            memory = "/tmp/agentdesk-%s.json" % session
            try:
                last = json.load(open(memory))
            except (OSError, ValueError):
                last = {"t": 0, "w": None}
            waits, asks = last["w"], name == "PermissionRequest" or tool in ASKS and name == "PreToolUse"
            if name == "PreToolUse" and not asks:
                # News every four minutes is enough, unless the user has just answered.
                if now - last["t"] < (1.5 if waits else 240):
                    return
            if name.startswith("PostToolUse") and waits not in (call, "note"):
                return
            if name == "Notification" and (waits or note not in NEEDS):
                return
            out = {"t": int(now * 1000), "s": session, "e": name}
            if tool:
                out.update(k=tool if tool in TOOLS.split() else "tool", c=call)
            if name == "Notification":
                out["n"] = note
            if name == "StopFailure":
                text = str(e.get("last_assistant_message"))
                when = re.search(r"resets [\w ,:]{1,30}(\([\w/+-]{1,30}\))?", text)
                plan = "hit your limit " if re.search("(hit|reached) your|usage limit", text) else ""
                out.update(x=str(e.get("error")), r=plan + (when.group(0) if when else ""))
            waits = call if asks else "note" if name == "Notification" else None
            json.dump({"t": now, "w": waits}, open(memory, "w"))
            sent = subprocess.run(["curl", "-sf", "-m", "4", "-o", "/dev/null", "-H", "Priority: min", "-H", "Firebase: no",
                                   "--data-binary", json.dumps(out), URL])
            if sent.returncode:
                # Lets the next tool call report again after half a minute.
                json.dump({"t": now - 210, "w": waits}, open(memory, "w"))

        if sys.argv[1:] == ["install"]:
            install()
        elif os.environ.get("CLAUDE_CODE_REMOTE") == "true":
            try:
                report()
            except Exception:
                pass
        PY
        python3 ~/.claude/agentdesk-cloud.py install || true
        """;
}
