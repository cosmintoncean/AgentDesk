// Checks agent states, session logs and mini movement without Windows: dotnet run --project tools/OfficeCheck
using System.Text.Json;
using AgentDesk.Agents;
using AgentDesk.Art;
using AgentDesk.Office;

// The setup script for a real cloud environment: dotnet run --project tools/OfficeCheck -- script <address>
if (args is ["script", var topic]) { Console.WriteLine(CloudSessions.SetupScript(topic)); return 0; }

int failed = 0, passed = 0;
void Check(bool ok, string what) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL " + what); } }

var now = new DateTime(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);
const string Secret = "SECRET-TEXT";
string Line(object o) => JsonSerializer.Serialize(o);
string At(int ago) => now.AddSeconds(-ago).ToString("o");

// ---- Claude logs
string User(object content, int ago = 1) => Line(new { type = "user", cwd = @"C:\work\AgentDesk", timestamp = At(ago), message = new { role = "user", content } });
string Reply(object block, string? stop, int ago = 1) => Line(new { type = "assistant", cwd = @"C:\work\AgentDesk", timestamp = At(ago), message = new { role = "assistant", content = new[] { block }, stop_reason = stop } });
string Tool(string name, int ago = 1) => Reply(new { type = "tool_use", name, input = new { text = Secret } }, "tool_use", ago);
var text = new { type = "text", text = Secret };
void Claude(string what, SessionPhase phase, string? detail, params string[] lines)
{
    var r = SessionLog.ReadClaude(lines, now);
    Check(r?.Phase == phase && r.Detail == detail && r.Project == "AgentDesk", $"claude {what}: {r}");
    Check(r?.ToString().Contains(Secret) != true, $"claude {what} leaks text");
}
Claude("prompt", SessionPhase.Busy, "thinking", User(Secret));
Claude("edit", SessionPhase.Busy, "editing files", User(Secret), Tool("Edit"));
Claude("edit held", SessionPhase.Waiting, "permission", Tool("Edit", 30));
Claude("long command", SessionPhase.Busy, "running command", Tool("Bash", 300));
Claude("question", SessionPhase.Waiting, "question", Tool("AskUserQuestion"));
Claude("tool result", SessionPhase.Busy, "thinking", Tool("Bash"), User(new[] { new { type = "tool_result", content = Secret } }));
Claude("end", SessionPhase.Finished, null, User(Secret), Reply(text, "end_turn"));
Claude("end then slash command", SessionPhase.Finished, null, Reply(text, "end_turn"), User("<command-name>/model</command-name>"));
Claude("interrupted", SessionPhase.Idle, null, Tool("Bash"), User(new[] { new { type = "text", text = "[Request interrupted by user]" } }));
Claude("cut-off last line", SessionPhase.Finished, null, Reply(text, "end_turn"), "{\"type\":\"user\",\"mess");
Check(SessionLog.ReadClaude([Line(new { type = "summary", summary = Secret })], now) is null, "claude summary only");

// ---- Codex logs
string Event(string type) => Line(new { timestamp = At(1), type = "event_msg", payload = new { type, message = Secret } });
string Call(string name, string arguments, int ago = 1) => Line(new { timestamp = At(ago), type = "response_item", payload = new { type = "function_call", name, arguments } });
string meta = Line(new { timestamp = At(60), type = "session_meta", payload = new { cwd = "/home/me/my-site" } });
void Codex(string what, SessionPhase phase, string? detail, params string[] lines)
{
    var r = SessionLog.ReadCodex([meta, .. lines], now);
    Check(r?.Phase == phase && r.Detail == detail && r.Project == "my-site", $"codex {what}: {r}");
}
Codex("started", SessionPhase.Busy, "thinking", Event("task_started"));
Codex("command", SessionPhase.Busy, "running command", Event("task_started"), Call("shell_command", "{}", 200), Event("token_count"));
Codex("approval", SessionPhase.Waiting, "permission", Call("exec_command", """{"sandbox_permissions":"require_escalated"}""", 20));
Codex("complete", SessionPhase.Finished, null, Call("shell", "{}"), Event("task_complete"));
Codex("aborted", SessionPhase.Idle, null, Event("task_started"), Event("turn_aborted"));

// ---- Files on disk
string dir = Directory.CreateTempSubdirectory("officecheck").FullName;
try
{
    string project = Path.Combine(dir, "p"), sub = Path.Combine(project, "session", "subagents");
    Directory.CreateDirectory(sub);
    // Larger than the tail that is read, and held open by its writer.
    using var writer = new FileStream(Path.Combine(project, "a.jsonl"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
    for (int i = 0; i < 400; i++) writer.Write(System.Text.Encoding.UTF8.GetBytes(User(new string('x', 2000)) + "\n"));
    writer.Write(System.Text.Encoding.UTF8.GetBytes(Tool("Read") + "\n"));
    writer.Flush();
    File.WriteAllText(Path.Combine(sub, "b.jsonl"), Tool("Bash"));
    File.WriteAllText(Path.Combine(project, "old.jsonl"), Tool("Bash"));
    File.SetLastWriteTimeUtc(Path.Combine(project, "old.jsonl"), DateTime.UtcNow.AddHours(-2));
    var read = new SessionFolder(dir, false, SessionLog.ReadClaude).Read(DateTime.UtcNow);
    Check(read.Count == 1 && read[0].Detail == "reading files", $"folder: {read.Count} sessions");
}
finally { Directory.Delete(dir, true); }

// ---- States
var tracker = new StatusTracker();
SessionReading S(SessionPhase p, string? d = null) => new(p, d, "proj", now);
AgentState State(bool running, bool? forced, double at, params SessionReading[] s) => tracker.Update(AgentKind.Claude, running, true, s, forced, now.AddSeconds(at)).State;
Check(State(false, null, 0) == AgentState.Absent, "absent");
Check(State(true, null, 0) == AgentState.Idle, "open without session is idle");
Check(State(true, null, 0, S(SessionPhase.Finished)) == AgentState.Idle, "finished before launch is not done");
Check(State(true, null, 1, S(SessionPhase.Finished), S(SessionPhase.Busy)) == AgentState.Busy, "busy wins");
Check(State(true, null, 2, S(SessionPhase.Busy), S(SessionPhase.Waiting)) == AgentState.Waiting, "waiting wins");
Check(State(true, null, 3, S(SessionPhase.Finished)) == AgentState.Done, "done");
Check(State(true, null, 9, S(SessionPhase.Finished)) == AgentState.Done, "still done");
Check(State(true, null, 12, S(SessionPhase.Finished)) == AgentState.Idle, "done ends");
Check(State(true, null, 13, S(SessionPhase.Busy)) == AgentState.Busy && State(true, null, 14, S(SessionPhase.Idle)) == AgentState.Idle, "abort is not done");
Check(State(false, null, 15, S(SessionPhase.Busy)) == AgentState.Busy, "live session without a process");
Check(State(false, null, 500, S(SessionPhase.Busy)) == AgentState.Absent, "stale session without a process");
Check(State(false, true, 501) == AgentState.Busy && State(true, false, 502, S(SessionPhase.Busy)) == AgentState.Idle, "forced");

// ---- Movement, on both sides of the screen
var art = new OfficeArt([0xFFFFFFFF], 1, 1);
foreach (var view in new OfficeView[] { new(false), new(true) })
{
    var sim = new OfficeSim();
    sim.View = view;
    var before = new Dictionary<(AgentKind, bool), (double X, double Y)>();
    void Run(double seconds)
    {
        for (double t = 0; t < seconds; t += .06)
        {
            sim.Advance(.06);
            foreach (var m in sim.Minis())
            {
                if (before.TryGetValue((m.Agent, m.Extra), out var p))
                {
                    double moved = Math.Abs(m.X - p.X) + Math.Abs(m.Y - p.Y);
                    if (moved > 3) Check(false, $"{view}: jump of {moved:0.0}");
                    if (p.X * m.X < 0 && sim.Door < .7) Check(false, $"{view}: walked through a closed door");
                }
                before[(m.Agent, m.Extra)] = (m.X, m.Y);
                if (m.Pose == MiniPose.Walk && m.Bubble is not null) Check(false, "bubble while walking");
            }
        }
    }
    Mini? Main(AgentKind a) => sim.Minis().Find(m => m.Agent == a && !m.Extra);
    foreach (var a in Enum.GetValues<AgentKind>()) sim.SetStatus(a, new(AgentState.Busy, "editing files", "proj", 3));
    Run(12);
    foreach (var a in Enum.GetValues<AgentKind>())
        Check(Main(a) is { Badge: 2, Bubble: "editing files" } m && m.Seated == (a != AgentKind.ComfyUI) && m.Pose == (a switch { AgentKind.Ollama => MiniPose.Type, AgentKind.ComfyUI => MiniPose.Paint, _ => MiniPose.Work }), $"{view}: {a} works");
    Check(sim.Minis().Count(m => m is { Extra: true, Pose: MiniPose.Stand or MiniPose.Phone or MiniPose.Stretch, Bubble: null }) == 5, $"{view}: extras in the office");
    Check(sim.Door == 0, $"{view}: door closed again");
    sim.View = new(!view.FlipX);
    Check(sim.Minis().TrueForAll(m => m.Pose != MiniPose.Walk), $"{view}: nobody gets up when the picture is mirrored");
    sim.View = view;
    sim.SetStatus(AgentKind.Claude, new(AgentState.Waiting));
    Check(Main(AgentKind.Claude) is { Pose: MiniPose.Wait, Bubble: "?" }, $"{view}: waits");
    sim.SetStatus(AgentKind.Claude, new(AgentState.Done));
    Check(Main(AgentKind.Claude) is { Pose: MiniPose.Done, Bubble: "done" }, $"{view}: done");
    sim.SetStatus(AgentKind.Claude, new(AgentState.Idle, null, "proj"));
    Run(8);
    Check(Main(AgentKind.Claude) is { Seated: false, Pose: MiniPose.Stand, Bubble: "proj" }, $"{view}: idles");
    // Changes of mind in mid-walk, including turning the office round.
    sim.SetStatus(AgentKind.Claude, new(AgentState.Absent));
    Run(1);
    sim.View = new(!view.FlipX);
    sim.View = view;
    sim.SetStatus(AgentKind.Claude, new(AgentState.Busy));
    Run(12);
    Check(Main(AgentKind.Claude) is { Seated: true, Bubble: "working" }, $"{view}: comes back");
    foreach (var a in Enum.GetValues<AgentKind>()) sim.SetStatus(a, new(AgentState.Absent));
    Run(14);
    Check(sim.Minis().Count == 0 && sim.Door == 0, $"{view}: everyone left");
    art.Render(sim.Minis(), sim.View, sim.Door, sim.Tick);
}

// ---- Test runs in logs
string LogCall(string id, string command) => Line(new { type = "assistant", timestamp = At(9), message = new { content = new[] { new { type = "tool_use", id, name = "Bash", input = new { command } } } } });
string LogResult(string id, string content, bool error) => Line(new { type = "user", timestamp = At(5), message = new { content = new[] { new { type = "tool_result", tool_use_id = id, content, is_error = error } } } });
bool? ClaudeRun(string command, string output, bool error) => SessionLog.ReadClaude([LogCall("t1", command), LogResult("t1", output, error)], now)?.Check?.Passed;
Check(ClaudeRun("cd app && npm test", Secret, false) == true, "claude log: tests pass");
Check(ClaudeRun("dotnet test", "Exit code 1\n" + Secret, true) == false, "claude log: tests fail");
Check(ClaudeRun("npm test", "The user doesn't want to proceed with this tool use.", true) is null, "claude log: refused is not failed");
Check(ClaudeRun("npm test | tail -5", "ok", false) is null, "claude log: a pipe hides the exit code");
Check(ClaudeRun("npm test", "Command running in background with ID: x", false) is null, "claude log: background");
Check(ClaudeRun("git commit -m 'latest test'", "ok", false) is null, "claude log: not a test");
string CodexCall(string command) => Line(new { timestamp = At(9), type = "response_item", payload = new { type = "function_call", name = "exec_command", call_id = "c1", arguments = JsonSerializer.Serialize(new { cmd = command }) } });
string CodexOut(int code) => Line(new { timestamp = At(5), type = "response_item", payload = new { type = "function_call_output", call_id = "c1", output = $"Wall time: 1 s\nProcess exited with code {code}\nOutput:\nexit code 7" } });
Check(SessionLog.ReadCodex([meta, CodexCall("pytest -q"), CodexOut(0)], now)?.Check is { Passed: true, Ci: false, CallId: "c1" }, "codex log: tests pass");
Check(SessionLog.ReadCodex([meta, CodexCall("gh pr checks --watch"), CodexOut(1)], now)?.Check is { Passed: false, Ci: true }, "codex log: ci fails");

// ---- Hook events
string Hook(string name, object? more = null, string id = "s1")
{
    var all = new Dictionary<string, object?> { ["session_id"] = id, ["cwd"] = "/work/site", ["hook_event_name"] = name, ["prompt"] = Secret };
    if (more is not null) foreach (var p in more.GetType().GetProperties()) all[p.Name] = p.GetValue(more);
    return Line(all);
}
{
    var board = new HookBoard();
    var t = DateTime.UtcNow;
    SessionReading Now(AgentKind a = AgentKind.Claude) => board.Merge(a, [], t).Single();
    ApprovalAsk? Send(string name, object? more = null, AgentKind from = AgentKind.Claude) { t = t.AddSeconds(3); return board.Handle(from, Hook(name, more), t)?.Ask; }
    Send("UserPromptSubmit");
    Check(Now() is { Phase: SessionPhase.Busy, Detail: "thinking", Live: true, Project: "site" }, "hook: turn starts");
    var began = Now().Started;
    var bash = new { tool_name = "Bash", tool_input = new { command = "rm -rf build\u202E", dangerouslyDisableSandbox = true } };
    Send("PreToolUse", bash);
    Check(Now() is { Detail: "running command" } && Now().Started == began, "hook: command");
    var ask = Send("PermissionRequest", bash);
    Check(Now() is { Phase: SessionPhase.Waiting, Detail: "approve Bash" }, "hook: wait reason names the tool");
    Check(ask?.Summary == "rm -rf build<U+202E>\ndangerouslyDisableSandbox: True", "hook: card shows every argument and hidden characters: " + ask?.Summary);
    board.Hold(ask!, true, false, t);
    Send("PostToolUse", new { tool_name = "Read", tool_input = new { file_path = "a" } });
    Check(Now().Phase == SessionPhase.Waiting, "hook: a parallel tool does not hide the question");
    Send("PostToolUse", bash);
    Check(Now().Phase == SessionPhase.Busy, "hook: the approved call ends the wait");
    Send("Notification", new { notification_type = "permission_prompt" });
    Check(Now() is { Phase: SessionPhase.Waiting, Detail: "approval" }, "hook: sandbox request");
    Send("Notification", new { notification_type = "idle_prompt" });
    Send("PermissionRequest", new { tool_name = "AskUserQuestion", tool_input = new { q = Secret } });
    Check(Now() is { Phase: SessionPhase.Waiting, Detail: "question" }, "hook: question has no approval card");
    Send("Stop");
    Check(Now() is { Phase: SessionPhase.Finished, Started: null }, "hook: turn ends");
    board.Handle(AgentKind.Claude, Hook("PreToolUse", bash), t.AddSeconds(.5));
    Check(Now().Phase == SessionPhase.Finished, "hook: a late event does not restart the turn");
    Check(!Now().ToString().Contains(Secret), "hook: no text kept");
    // The same session in the log: the newer source wins.
    SessionReading Log(int after) => new(SessionPhase.Busy, "thinking", "/work/site", t.AddSeconds(after)) { Id = "s1" };
    Check(board.Merge(AgentKind.Claude, [Log(-5)], t).Single().Phase == SessionPhase.Finished, "merge: hook wins");
    Check(board.Merge(AgentKind.Claude, [Log(9)], t).Single().Phase == SessionPhase.Busy, "merge: newer log wins");
    Send("SessionEnd");
    Check(board.Merge(AgentKind.Claude, [Log(-5)], t).Count == 0, "merge: a closed session is gone");
    // Grok runs Claude's hooks too.
    t = t.AddSeconds(3);
    board.Handle(AgentKind.Claude, Line(new { hookEventName = "pre_tool_use", hook_event_name = "PreToolUse", sessionId = "g1", cwd = "/work/g", toolName = "run_terminal_command" }), t);
    Check(Now(AgentKind.Grok) is { Detail: "running command", Project: "g" }, "hook: grok is not taken for claude");
    // Tests, counted once even when the log shows the same call.
    var test = new { tool_name = "Bash", tool_input = new { command = "npm test" }, tool_use_id = "u1", tool_response = Secret };
    Send("PostToolUse", test);
    Send("PostToolUse", test);
    var logged = new SessionReading(SessionPhase.Busy, null, null, t) { Id = "s1", Check = new(default, true, false, "u1", t) };
    board.Merge(AgentKind.Claude, [logged], t);
    Check(board.TakeChecks() is [{ Passed: true, Agent: AgentKind.Claude }], "hook: a test run counts once");
    board.Merge(AgentKind.Codex, [logged with { Check = new(default, false, false, "old", DateTime.UtcNow.AddHours(-1)) }], t);
    Check(board.TakeChecks().Count == 0, "log: runs from before the start are ignored");
}

// ---- Hook server
{
    var board = new HookBoard();
    using var server = new HookServer(board, "tok") { Hold = TimeSpan.FromSeconds(1) };
    PendingApproval? open = null;
    int closed = 0;
    server.ApprovalOpened += p => open = p;
    server.ApprovalClosed += _ => closed++;
    Check(server.Start(0), "server starts");
    using var second = new HookServer(board, "tok");
    Check(!second.Start(server.Port), "server: a taken port is no error");
    using var http = new HttpClient { BaseAddress = new($"http://127.0.0.1:{server.Port}") };
    async Task<(int, string)> Post(string path, string body, bool browser = false)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body) };
        if (browser) request.Headers.Add("Origin", "https://example.com");
        using var r = await http.SendAsync(request);
        return ((int)r.StatusCode, await r.Content.ReadAsStringAsync());
    }
    async Task<PendingApproval> Opened() { for (int i = 0; i < 100 && open is null; i++) await Task.Delay(10); var p = open!; open = null; return p; }
    string good = HookConfig.Address("tok", AgentKind.Claude), request = Hook("PermissionRequest", new { tool_name = "Bash", tool_input = new { command = "ls" } });
    Check((await Post(good, Hook("UserPromptSubmit"))) == (200, ""), "server: event");
    Check((await Post("/agentdesk/bad/claude", Hook("Stop"))).Item1 == 403, "server: wrong secret");
    Check((await Post(good, Hook("Stop"), true)).Item1 == 403, "server: a web page is refused");
    Check((await http.GetAsync(good)).StatusCode == System.Net.HttpStatusCode.Forbidden, "server: only POST");
    Check(board.Merge(AgentKind.Claude, [], DateTime.UtcNow).Single().Phase == SessionPhase.Busy, "server: refused events change nothing");
    try { await Post(good, "{broken"); } catch (HttpRequestException) { }
    foreach (bool allow in new[] { true, false })
    {
        var call = Post(good, request);
        (await Opened()).Resolve(allow);
        string reply = (await call).Item2;
        using var doc = JsonDocument.Parse(reply);
        var output = doc.RootElement.GetProperty("hookSpecificOutput");
        Check(output.GetProperty("hookEventName").GetString() == "PermissionRequest" && output.GetProperty("decision").GetProperty("behavior").GetString() == (allow ? "allow" : "deny"), "server: answer " + reply);
    }
    var silent = Post(good, request);
    var late = await Opened();
    Check((await silent) == (200, ""), "server: no answer means no decision");
    late.Resolve(true);
    Check(late.Answer.Result is null, "server: a click after the hold does nothing");
    Check(board.Merge(AgentKind.Claude, [], DateTime.UtcNow).Single().Phase == SessionPhase.Waiting, "server: still waiting in the terminal");
    var ended = Post(good, request);
    await Opened();
    await Post(good, Hook("Stop"));
    Check((await ended) == (200, ""), "server: the turn ending closes the card");
    // The agent hangs up.
    using (var raw = new System.Net.Sockets.TcpClient("127.0.0.1", server.Port))
    {
        raw.GetStream().Write(System.Text.Encoding.UTF8.GetBytes($"POST {good} HTTP/1.1\r\nContent-Length: {System.Text.Encoding.UTF8.GetByteCount(request)}\r\n\r\n{request}"));
        await Opened();
    }
    await Task.Delay(200);
    Check(closed == 5, $"server: every card closes ({closed})");
    server.ApprovalsEnabled = false;
    Check((await Post(good, request)) == (200, ""), "server: approvals switched off");
}

// ---- Hook files
foreach (var agent in HookConfig.Agents)
{
    const string Mine = """{ "model": "x", "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "say ü & <done>" } ] } ] } }""";
    string added = HookConfig.Edit(Mine, agent, @"C:\Users\me\AppData\Local\AgentDesk\agentdesk-hook.cmd");
    Check(added.Contains("say ü & <done>") && added.Contains("\"model\": \"x\""), $"{agent}: other settings stay");
    Check(HookConfig.Edit(added, agent, @"C:\Users\me\AppData\Local\AgentDesk\agentdesk-hook.cmd") == added, $"{agent}: connecting twice changes nothing");
    Check(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(HookConfig.Edit(added, agent, null)), System.Text.Json.Nodes.JsonNode.Parse(Mine)), $"{agent}: disconnecting restores the file");
    Check(HookConfig.Edit(HookConfig.Edit(null, agent, "agentdesk-hook.cmd"), agent, null).Trim() == "{}", $"{agent}: nothing left over");
    Check(added.Contains("PermissionRequest") == (agent != AgentKind.Grok), $"{agent}: approvals only where supported");
}
foreach (string broken in new[] { "{ // comment\n}", "[]", """{"hooks":[]}""" })
{
    bool refused = false;
    try { HookConfig.Edit(broken, AgentKind.Claude, "x"); } catch (JsonException) { refused = true; }
    Check(refused, "a file that cannot be kept intact is refused: " + broken);
}

// ---- Long waits and quiet spells
{
    var waits = new StatusTracker();
    var attention = new Attention();
    AgentStatus At2(SessionPhase phase, double minutes, double last) => waits.Update(AgentKind.Claude, true, false, [new(phase, "x", "/a", now.AddMinutes(last)) { Id = "1" }], null, now.AddMinutes(minutes));
    Alert Ask(AgentStatus s, double minutes) => attention.Update(AgentKind.Claude, s, 5, now.AddMinutes(minutes));
    var alerts = new List<Alert>();
    for (int m = 0; m <= 40; m++) alerts.Add(Ask(At2(SessionPhase.Waiting, m, 0), m));
    Check(alerts[0] == Alert.NeedsYou && alerts[5] == Alert.StillWaiting && alerts.Count(a => a == Alert.StillWaiting) == 3, "one alert and three reminders");
    Check(At2(SessionPhase.Waiting, 41, 0).WaitMinutes == 41, "wait time");
    Check(At2(SessionPhase.Busy, 50, 45) is { QuietMinutes: 0 }, "a short silence is normal");
    var quiet = At2(SessionPhase.Busy, 65, 45);
    Check(quiet.QuietMinutes == 20 && Ask(quiet, 65) == Alert.GoneQuiet && Ask(quiet, 66) == Alert.None, "a long silence alerts once");
    Check(OfficeSim.BubbleText(new(AgentState.Waiting, "approve Bash") { WaitMinutes = 6 }) == "approve Bash 6m", "bubble shows the wait");
}

// ---- Recap
{
    string file = Path.Combine(Path.GetTempPath(), $"recap-{Guid.NewGuid()}.json");
    var day = new DateTime(2030, 1, 1, 23, 50, 0);
    var recap = new Recap(file);
    void Tell(AgentState state, int seconds) { day = day.AddSeconds(seconds); recap.Update(new Dictionary<AgentKind, AgentStatus> { [AgentKind.Grok] = new(state) }, day); }
    Tell(AgentState.Busy, 0); Tell(AgentState.Busy, 10); Tell(AgentState.Busy, 7200); Tell(AgentState.Busy, 10);
    day = new(2030, 1, 1, 23, 55, 0);
    Check(recap[AgentKind.Grok].Tasks == 0, "recap: nothing finished yet");
    recap = new Recap(file); day = new(2030, 1, 2, 9, 0, 0);
    Tell(AgentState.Busy, 0); Tell(AgentState.Busy, 10); Tell(AgentState.Waiting, 1); Tell(AgentState.Done, 1); Tell(AgentState.Done, 1);
    recap.Add(new(AgentKind.Grok, false, false));
    recap.Save(day);
    var loaded = new Recap(file)[AgentKind.Grok];
    Check(loaded is { Tasks: 1, TimesNeeded: 1, ChecksFailed: 1, WorkSeconds: 10 }, $"recap: survives a restart {loaded}");
    Tell(AgentState.Idle, 86400);
    Check(recap[AgentKind.Grok].Tasks == 0, "recap: new day, clean board");
    File.Delete(file);
}

// ---- CI, git, dates and versions
{
    var ci = new CiWatcher();
    string Run2(int id, string status, string result) => $$"""[{"databaseId":{{id}},"status":"{{status}}","conclusion":"{{result}}"}]""";
    Check(ci.Observe("a", Run2(1, "completed", "failure")) is null, "ci: old results stay silent");
    Check(ci.Observe("a", Run2(2, "in_progress", "")) is null && ci.Observe("a", Run2(2, "completed", "success")) == true && ci.Observe("a", Run2(2, "completed", "success")) is null, "ci: a finished run reports once");
    Check(ci.Observe("a", Run2(3, "completed", "failure")) == false && ci.Observe("a", Run2(4, "completed", "cancelled")) is null && ci.Observe("b", "[]") is null, "ci: failed, cancelled and none");

    string repo = Directory.CreateTempSubdirectory("git").FullName, tree = Path.Combine(repo, "tree"), deep = Path.Combine(repo, "src", "x");
    Directory.CreateDirectory(Path.Combine(repo, ".git", "worktrees", "t")); Directory.CreateDirectory(tree); Directory.CreateDirectory(deep);
    File.WriteAllText(Path.Combine(repo, ".git", "HEAD"), "ref: refs/heads/feature/one\n");
    File.WriteAllText(Path.Combine(tree, ".git"), "gitdir: ../.git/worktrees/t\n");
    File.WriteAllText(Path.Combine(repo, ".git", "worktrees", "t", "HEAD"), "0123456789abcdef\n");
    Check(GitInfo.Branch(deep) == "feature/one" && GitInfo.Branch(tree) == "0123456" && GitInfo.Branch(null) is null && GitInfo.Branch("/none/here") is null, "git branch");
    Directory.Delete(repo, true);

    Season On(int m, int d) => Ambience.At(new(2030, m, d), true).Season;
    Check(On(12, 1) == Season.Winter && On(1, 6) == Season.Winter && On(1, 7) == Season.None && On(10, 31) == Season.Halloween && On(11, 1) == Season.None, "seasons");
    Check(Ambience.At(new(2030, 12, 24), false).Season == Season.None, "decorations off");

    Version built = new(1, 1, 0, 0);
    Check(AgentDesk.UpdateVersion.IsNewer("v1.1.1", built) && AgentDesk.UpdateVersion.IsNewer("v1.10", built), "newer release");
    Check(!AgentDesk.UpdateVersion.IsNewer("v1.1.0", built) && !AgentDesk.UpdateVersion.IsNewer("v1.0.0", built) && !AgentDesk.UpdateVersion.IsNewer("nightly", built) && !AgentDesk.UpdateVersion.IsNewer(null, built), "same, older and odd tags");
}

// ---- Closing an app
{
    var t = new StatusTracker();
    AgentState Seen(bool running, bool script, double at, double last, SessionPhase phase = SessionPhase.Busy) =>
        t.Update(AgentKind.Codex, running, script, [new(phase, "x", "/a", now.AddSeconds(last)) { Id = "1", Live = true }], null, now.AddSeconds(at)).State;
    Check(Seen(true, true, 0, 0) == AgentState.Busy && Seen(false, true, 1, 0) == AgentState.Busy, "close: one missed look is not a close");
    Check(Seen(false, true, 4, 0) == AgentState.Absent, "close: a killed app leaves at once, even in mid-task");
    Check(Seen(false, true, 60, 0, SessionPhase.Waiting) == AgentState.Absent, "close: and stays away");
    Check(Seen(false, true, 70, 69) == AgentState.Busy, "close: new work under another process name counts");
    Check(Seen(false, false, 71, 69) == AgentState.Absent, "close: no process at all, no mini");
}

// ---- Which apps are open
{
    var finder = new PresenceFinder();
    Presence Find(AgentKind a, (int, int, string)[] processes, (int, string)[] windows, double minutes = 0) => finder.Find(a,
        new(processes.ToDictionary(p => p.Item1, p => (p.Item2, p.Item3)), windows.Select(w => new OpenWindow(w.Item1 * 10, w.Item1, w.Item2)).ToList()), now.AddMinutes(minutes));
    (int, int, string) shell = (1, 0, "explorer.exe");
    Check(Find(AgentKind.Codex, [shell, (2, 1, "Codex.exe"), (3, 2, "codex.exe")], [(2, "Codex")]) == Presence.Open, "open: app with a window");
    Check(Find(AgentKind.Codex, [shell, (2, 1, "Codex.exe"), (3, 2, "codex.exe")], [(1, "Program Manager")]) == Presence.Background, "open: closed to the tray");
    Check(Find(AgentKind.Codex, [shell, (3, 99, "codex.exe")], []) == Presence.Background, "open: helper left behind");
    Check(Find(AgentKind.Codex, [shell, (4, 1, "cmd.exe"), (5, 4, "node.exe"), (3, 5, "codex.exe")], []) == Presence.Open, "open: cli in a terminal that is not its parent");
    Check(Find(AgentKind.Claude, [shell, (4, 1, "Code.exe"), (3, 4, "claude.exe")], [(4, "x - Visual Studio Code")]) == Presence.Background, "open: editor extension");
    Check(Find(AgentKind.Claude, [shell, (4, 1, "Code.exe"), (5, 4, "pwsh.exe"), (3, 5, "claude.exe")], [(4, "x")]) == Presence.Open, "open: terminal in an editor");
    (int, int, string)[] build = [shell, (7, 1, "Cursor.exe"), (8, 7, "Cursor.exe")];
    Check(Find(AgentKind.Grok, build, [(7, "agentdesk - Grok Build")]) == Presence.Open, "open: Grok Build, which is still called Cursor.exe");
    Check(Find(AgentKind.Grok, build, []) == Presence.Background, "open: Grok Build without a window");
    Check(Find(AgentKind.Grok, [shell, (9, 1, "CursorUIViewService.exe")], [(9, "Cursor")]) == Presence.None, "open: Windows' own cursor service is not Grok");
    Check(Find(AgentKind.Claude, [.. build, (3, 8, "claude.exe")], [(7, "x")]) == Presence.Background, "open: Claude extension in Grok Build");
    Check(Find(AgentKind.Codex, build, [(7, "x")]) == Presence.None, "open: Grok Build is only Grok");
    Check(Find(AgentKind.Grok, [shell, (6, 1, "chrome.exe")], [(6, "Ideas - Grok - Google Chrome")]) == Presence.Open, "open: browser tab");
    Check(Find(AgentKind.Grok, [shell, (6, 1, "chrome.exe")], [(6, "News - Google Chrome")], 5) == Presence.Open, "open: another tab in front");
    Check(Find(AgentKind.Grok, [shell, (6, 1, "chrome.exe")], [(6, "News - Google Chrome")], 40) == Presence.None, "open: tab forgotten");
    Check(Find(AgentKind.Grok, [shell, (6, 1, "notepad.exe")], [(6, "Grok - Notepad")]) == Presence.None, "open: only browsers have tabs");
    Check(Find(AgentKind.Grok, [shell, (6, 1, "msedge.exe")], [(6, "Grok")]) == Presence.Open && Find(AgentKind.Grok, [shell], []) == Presence.None, "open: web app, then closed");
}

// ---- Cloud sessions
{
    var board = new HookBoard();
    var feed = new CloudSessions(board);
    var t = DateTime.UtcNow;
    string Sent(string e, double at, object? more = null)
    {
        var m = new Dictionary<string, object?> { ["t"] = new DateTimeOffset(t.AddSeconds(at)).ToUnixTimeMilliseconds(), ["s"] = "abc", ["e"] = e, ["cwd"] = "/" + Secret, ["prompt"] = Secret };
        if (more is not null) foreach (var p in more.GetType().GetProperties()) m[p.Name] = p.GetValue(more);
        return Line(new { id = "m1", @event = "message", message = Line(m) });
    }
    SessionReading One(double at) => board.Merge(AgentKind.Claude, [], t.AddSeconds(at)).Single();
    Check(feed.Take("{\"id\":\"x\",\"event\":\"keepalive\"}", t) is null && feed.Take("junk", t) is null && feed.Take(Line(new { id = "m0", @event = "message", message = "hello" }), t) == "m0", "cloud: other lines");
    feed.Take(Sent("UserPromptSubmit", 0), t);
    Check(One(0) is { Phase: SessionPhase.Busy, Cloud: true, Folder: null } r0 && !r0.ToString().Contains(Secret), "cloud: busy, and nothing else gets in");
    feed.Take(Sent("PermissionRequest", 10, new { k = "Bash", c = "11" }), t.AddSeconds(10));
    Check(One(10) is { Phase: SessionPhase.Waiting, Detail: "approve Bash" }, "cloud: waiting");
    feed.Take(Sent("PreToolUse", 5, new { k = "Edit", c = "12" }), t.AddSeconds(11));
    Check(One(11).Phase == SessionPhase.Waiting, "cloud: a late message changes nothing");
    feed.Take(Sent("PostToolUse", 20, new { k = "Bash", c = "11" }), t.AddSeconds(20));
    Check(One(20).Phase == SessionPhase.Busy, "cloud: answered");

    var tracker2 = new StatusTracker();
    AgentState Seen(double at) => tracker2.Update(AgentKind.Claude, false, false, board.Merge(AgentKind.Claude, [], t.AddSeconds(at)), null, t.AddSeconds(at)).State;
    Check(Seen(21) == AgentState.Busy, "cloud: works with no app on the PC");
    tracker2.Update(AgentKind.Claude, true, false, [], null, t.AddSeconds(22));
    Check(Seen(30) == AgentState.Busy, "cloud: closing the app changes nothing");
    feed.Take(Sent("Stop", 40), t.AddSeconds(40));
    Check(Seen(41) == AgentState.Done && Seen(60) == AgentState.Idle && Seen(110) == AgentState.Absent, "cloud: done, then leaves");
    feed.Take(Sent("UserPromptSubmit", 200), t.AddSeconds(200));
    Check(Seen(201) == AgentState.Busy && Seen(200 + 31 * 60) == AgentState.Absent, "cloud: a session that vanished is dropped");
    feed.Take(Sent("StopFailure", 4000, new { x = "rate_limit", r = "hit your limit resets 6pm (UTC)" }), t.AddSeconds(4000));
    Check(One(4001) is { Phase: SessionPhase.Limited, Limit: { Known: true, Until: { Hour: 18, Minute: 0 } } }, "cloud: limit in the cloud's time zone");
    Check(!CloudSessions.IsValid("https://ntfy.sh/a'b$(x)long") && !CloudSessions.IsValid("https://ntfy.sh/longenough1\n") && CloudSessions.IsValid(CloudSessions.NewAddress()) && CloudSessions.IsValid("https://site.dev/agentdesk/0123456789abcdef"), "cloud: address is safe in a script");
    var script = CloudSessions.SetupScript(CloudSessions.NewAddress()).Split('\n');
    Check(script.Length <= 100 && script.All(l => l.Length <= 200), $"cloud: script fits ({script.Length} lines)");
}

// ---- Usage limit
{
    var utc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(2030, 12, 30, 15, 0, 0), TimeZoneInfo.Local);
    DateTime? Back(string message) => UsageLimit.Read(message, utc) is { Known: true } r ? r.Until.ToLocalTime() : null;
    Check(Back("You've hit your session limit · resets 6pm") == new DateTime(2030, 12, 30, 18, 0, 0), "limit: claude, today");
    Check(Back("You've hit your weekly limit · resets Jan 2, 9:30am") == new DateTime(2031, 1, 2, 9, 30, 0), "limit: claude, next week");
    Check(Back("You’ve hit your usage limit. Visit https://x.y or try again at 9:49 AM.") == new DateTime(2030, 12, 31, 9, 49, 0), "limit: codex, tomorrow");
    Check(Back("or try again at Jan 3rd, 2031 12:05 AM.") == new DateTime(2031, 1, 3, 0, 5, 0), "limit: codex, dated");
    Check(Back("Request rejected (429)") is null && Back("resets 3:99pm") is null, "limit: no time given");

    string broke = Line(new { timestamp = At(1), type = "event_msg", payload = new { type = "task_complete", error = new { message = "try again at 9:49 PM. " + Secret, codex_error_info = "usage_limit_exceeded" } } });
    var codexLimit = SessionLog.ReadCodex([meta, Event("task_started"), broke], now);
    Check(codexLimit is { Phase: SessionPhase.Limited, Limit.Known: true } && !codexLimit.ToString().Contains(Secret), "limit: codex log");
    string Failed(string error) => Line(new { type = "assistant", timestamp = At(1), isApiErrorMessage = true, error, message = new { stop_reason = "stop_sequence", content = new[] { text } } });
    Check(SessionLog.ReadClaude([User(Secret), Failed("rate_limit")], now)?.Phase == SessionPhase.Limited, "limit: claude log");
    Check(SessionLog.ReadClaude([User(Secret), Failed("server_error")], now)?.Phase == SessionPhase.Idle, "a failed turn is not done");

    var board = new HookBoard();
    board.Handle(AgentKind.Codex, Hook("UserPromptSubmit"), now);
    var fast = new SessionReading(SessionPhase.Limited, null, "/a", now.AddSeconds(.1)) { Id = "s1", Limit = (now.AddHours(2), true) };
    Check(board.Merge(AgentKind.Codex, [fast], now.AddSeconds(1)).Single().Phase == SessionPhase.Limited, "limit: codex says it only in the log");
    board.Handle(AgentKind.Claude, Hook("StopFailure", new { error = "rate_limit", last_assistant_message = "resets 6pm" }), now);
    Check(board.Merge(AgentKind.Claude, [], now).Single() is { Phase: SessionPhase.Limited, Limit.Known: true }, "limit: claude hook");

    var t = new StatusTracker();
    var bell = new Attention();
    AgentStatus Step(double minutes, params SessionReading[] s) => t.Update(AgentKind.Codex, true, false, s, null, now.AddMinutes(minutes));
    var first = Step(1, fast);
    Check(first.State == AgentState.Limited && first.ResetsAt == now.AddHours(2), "limit: state and reset time");
    Check(bell.Update(AgentKind.Codex, first, 5, now) == Alert.Limited && bell.Update(AgentKind.Codex, Step(30, fast), 5, now.AddMinutes(30)) == Alert.None, "limit: one alert");
    Check(Step(90).State == AgentState.Limited, "limit: outlives the session log");
    Check(Step(121, fast).State == AgentState.Idle, "limit: over at the reset time");
    t = new StatusTracker();
    Step(1, fast);
    Check(Step(20, fast, new SessionReading(SessionPhase.Busy, "x", "/b", now.AddMinutes(19))).State == AgentState.Busy, "limit: over when work goes on");
    Check(Step(21, fast).State == AgentState.Idle, "limit: and does not come back by itself");
    Check(OfficeSim.BubbleText(new(AgentState.Limited)) == "limit reached" && OfficeSim.BubbleText(new(AgentState.Limited) { ResetsAt = DateTime.UtcNow.AddHours(1) }).StartsWith("limit until "), "limit: bubble");
}

// ---- Pastimes: an hour of idling and limits in every corner
// More seeds: dotnet run --project tools/OfficeCheck -- 40
int seeds = args.Length > 0 ? int.Parse(args[0]) : 3;
foreach (int seed in Enumerable.Range(1, seeds))
foreach (var animal in Enum.GetValues<AnimalKind>())
foreach (var view in new OfficeView[] { new(false) })
{
    var sim = new OfficeSim(seed) { Pet = animal };
    sim.View = view;
    (double X0, double Y0, double X1, double Y1, string Name)[] furniture = [(4, 90, 16, 136, "sofa"), (37, 102, 53, 124, "table"), (1, 139, 15, 163, "kitchen"),
        (174, 3, 200, 25, "writing desk"), (203, 1, 219, 9, "bookcase"), (205, 28, 211, 34, "wastebasket"), (192, 113, 198, 135, "easel"), (22, 3, 66, 26, "desk 1"), (74, 3, 118, 26, "desk 2"), (126, 3, 170, 26, "desk 3")];
    foreach (var a in Enum.GetValues<AgentKind>()) sim.SetStatus(a, new(AgentState.Idle, null, "proj", LocalStudio.Covers(a) ? 1 : 2));
    var seen = new HashSet<(MiniPose, bool)>();
    var clash = new HashSet<string>();
    var cats = new HashSet<(AnimalPose, bool)>();
    (Animal Cat, bool Any) lastCat = (sim.Animal!, false);
    bool talked = false, napBubble = false, stroked = false, carried = false, walked = false;
    for (int i = 0; i < 36000; i++)
    {
        if (i == 24000) sim.SetStatus(AgentKind.Claude, new(AgentState.Limited));
        sim.Advance(.1);
        var all = sim.Minis();
        var cat = sim.Animal!;
        cats.Add((cat.Pose, cat.Z > 0));
        stroked |= cat.Happy;
        carried |= cat.Carries;
        if (cat.Leash is { } leash)
        {
            walked = true;
            if (Math.Abs(leash.X - cat.X) + Math.Abs(leash.Y - cat.Y) > 38) clash.Add("the leash is too long");
            if (!all.Exists(m => Math.Abs(m.X - leash.X) + Math.Abs(m.Y - leash.Y) < 6)) clash.Add("nobody holds the leash");
        }
        if (lastCat.Any && Math.Abs(cat.X - lastCat.Cat.X) + Math.Abs(cat.Y - lastCat.Cat.Y) > 9) clash.Add("the animal jumped too far");
        lastCat = (cat, true);
        if (cat.Z == 0) foreach (var f in furniture) if (cat.X > f.X0 && cat.X < f.X1 && cat.Y > f.Y0 && cat.Y < f.Y1) clash.Add($"cat in {f.Name}");
        foreach (var g in all.Where(m => m.Pose is MiniPose.Duel or MiniPose.Ball or MiniPose.HighFive))
            if (all.Count(m => m.Pose == g.Pose && m.Beat == g.Beat && m.Lead != g.Lead) != 1) clash.Add($"{g.Agent} plays {g.Pose} alone");
        if (all.Exists(m => m.Pose == MiniPose.Pet) && cat.Pose is AnimalPose.Walk or AnimalPose.Leap) clash.Add("strokes a cat that has left");
        foreach (var m in all)
        {
            seen.Add((m.Pose, m.Seated || m.Couch));
            talked |= m.Talk && m.Pose == MiniPose.Stand;
            napBubble |= m is { Couch: true, Pose: MiniPose.Sleep, Bubble: not null };
            foreach (var f in furniture) if (!m.Seated && m.X > f.X0 && m.X < f.X1 && m.Y > f.Y0 && m.Y < f.Y1) clash.Add($"{m.Agent} in {f.Name}");
            foreach (var n in all) if (n != m && m.Pose != MiniPose.Walk && n.Pose != MiniPose.Walk && Math.Abs(n.X - n.Y - m.X + m.Y) < 12 && Math.Abs(n.X + n.Y - m.X - m.Y) / 2 < 18) clash.Add($"{m.Agent} on {n.Agent} {m.Pose} {n.Pose}");
        }
        if (i % 500 == 0) art.Render(all, view, sim.Door, sim.Tick, animal: cat);
    }
    Check(clash.Count == 0, $"{view} seed {seed}: {string.Join(", ", clash)}");
    foreach (var want in new[] { (MiniPose.Stand, false), (MiniPose.Phone, false), (MiniPose.Phone, true), (MiniPose.Sit, true), (MiniPose.Coffee, false), (MiniPose.Stretch, false), (MiniPose.Gaze, false), (MiniPose.Sleep, true), (MiniPose.Game, true),
        (MiniPose.Dance, false), (MiniPose.Juggle, false), (MiniPose.Guitar, true), (MiniPose.Water, false), (MiniPose.Duel, false), (MiniPose.Ball, false), (MiniPose.HighFive, false), (MiniPose.Pet, false),
        (MiniPose.Notes, true), (MiniPose.Recite, false), (MiniPose.Sketch, false), (MiniPose.Snap, false), (MiniPose.Frame, false) })
        Check(seen.Contains(want), $"{view} seed {seed}: never saw {want}");
    foreach (var pose in new[] { MiniPose.Treat, MiniPose.Throw }) Check(seen.Contains((pose, false)) == (animal == AnimalKind.Dog), $"{view} seed {seed}: {pose} with the {animal}");
    foreach (var pose in Enum.GetValues<AnimalPose>().Where(p => p > AnimalPose.Sleep)) Check(cats.Contains((pose, false)) == (animal == AnimalKind.Dog), $"{view} seed {seed}: {animal} and {pose}");
    Check((carried && walked) == (animal == AnimalKind.Dog), $"{view} seed {seed}: {animal} fetches and goes for walks");
    foreach (var want in new[] { (AnimalPose.Sit, false), (AnimalPose.Walk, false), (AnimalPose.Sleep, false), (AnimalPose.Leap, true), (AnimalPose.Sit, true) })
        Check(cats.Contains(want) == (animal == AnimalKind.Cat || !want.Item2), $"{view} seed {seed}: {animal} and {want}");
    Check(stroked, $"{view} seed {seed}: the {animal} is stroked");
    Check(talked && !napBubble, $"{view}: chats, and sleeps without a bubble");
    sim.SetStatus(AgentKind.Claude, new(AgentState.Busy, "thinking"));
    sim.Advance(.1);
    Check(sim.Minis().Find(m => m.Agent == AgentKind.Claude && !m.Extra) is { Pose: MiniPose.Work, Seated: true }, $"{view}: wakes up when work resumes");
}

// ---- The cat makes room for work
{
    int asked = 0;
    for (int seed = 1; seed <= 12; seed++)
    {
        var sim = new OfficeSim(seed) { Pet = AnimalKind.Cat };
        AgentKind? desk = null;
        for (int i = 0; i < 12000 && desk is null; i++)
        {
            sim.Advance(.1);
            if (sim.Animal is { Z: > 13, Pose: not AnimalPose.Leap } c) desk = (AgentKind)(int)((c.X - 20) / 52);
        }
        if (desk is not { } agent) continue;
        asked++;
        sim.SetStatus(agent, new(AgentState.Busy, "thinking"));
        for (int i = 0; i < 12; i++) sim.Advance(.1);
        Check(sim.Animal!.Z == 0, $"seed {seed}: the cat leaves {agent}'s desk");
        for (int i = 0; i < 1500; i++) { sim.Advance(.1); if (sim.Animal! is { Z: > 0, Y: < 40 } && Math.Abs(sim.Animal.X - OfficeLayout.Seat(agent).X) < 10) { Check(false, $"seed {seed}: the cat is back on a busy desk"); break; } }
    }
    Check(asked > 0, "the cat was on a desk");
    var off = new OfficeSim(1) { Pet = AnimalKind.Cat };
    off.StrokePet();
    Check(off.Animal!.Happy, "a click strokes the cat");
    off.Pet = null;
    off.Advance(.1);
    Check(off.Animal is null, "the cat can be switched off");
}

// ---- The dog greets, and is let off the leash when work calls
{
    var sim = new OfficeSim(4) { Pet = AnimalKind.Dog };
    sim.SetStatus(AgentKind.Claude, new(AgentState.Busy));
    bool barked = false;
    for (int i = 0; i < 100; i++) { sim.Advance(.1); barked |= sim.Animal!.Pose == AnimalPose.Bark; }
    Check(barked, "the dog greets whoever comes in");
    int walks = 0;
    for (int seed = 1; seed <= 6; seed++)
    {
        sim = new OfficeSim(seed) { Pet = AnimalKind.Dog };
        sim.SetStatus(AgentKind.Codex, new(AgentState.Idle));
        for (int i = 0; i < 20000 && sim.Animal!.Leash is null; i++) sim.Advance(.1);
        if (sim.Animal!.Leash is null) continue;
        walks++;
        for (int i = 0; i < 20; i++) sim.Advance(.1);
        sim.SetStatus(AgentKind.Codex, new(AgentState.Busy, "thinking"));
        sim.Advance(.1);
        Check(sim.Animal!.Leash is null, $"seed {seed}: work ends the walk");
        for (int i = 0; i < 100; i++) sim.Advance(.1);
        Check(sim.Animal!.Pose != AnimalPose.Walk || sim.Minis()[0].Pose == MiniPose.Work, $"seed {seed}: the mini works and the dog is home");
    }
    Check(walks > 0, "somebody walks the dog");
}

// ---- Ollama and ComfyUI
{
    Check(OllamaReader.Port(null) == 11434 && OllamaReader.Port("0.0.0.0") == 11434 && OllamaReader.Port("127.0.0.1:5000") == 5000 && OllamaReader.Port("http://localhost:1234/") == 1234
        && OllamaReader.Port(":8080") == 8080 && OllamaReader.Port("::1") == 11434 && OllamaReader.Port("[::1]:99") == 99 && OllamaReader.Port("x:abc") == 11434, "ollama: port");
    var desktop = new DesktopState(new Dictionary<int, (int, string)>
    {
        [1] = (0, "explorer.exe"), [2] = (1, "ollama app.exe"), [3] = (2, "ollama.exe"), [4] = (3, "llama-server.exe"), [5] = (3, "ollama.exe"), [6] = (1, "cmd.exe"), [7] = (6, "ollama.exe"), [8] = (3, "conhost.exe"),
    }, []);
    Check(OllamaReader.Runners(desktop).Order().SequenceEqual([4, 5]), "ollama: only the server's own model processes count");

    var t = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
    string Page(double minutes, string name = "hf.co/me/llama3.2:latest") => JsonSerializer.Serialize(new { models = new[] { new { name, expires_at = t.AddMinutes(minutes).ToString("o") } } });
    const string Empty = """{"models":[]}""";
    HashSet<int> one = [4], none = [];
    TimeSpan Cpu(double s) => TimeSpan.FromSeconds(s);
    var reader = new OllamaReader();
    Check(reader.Read("<html>", default, none, t) is null && reader.Read("""{"error":"x"}""", default, none, t) is null, "ollama: another server on the port");
    Check(reader.Read(Empty, default, none, t) is { Phase: SessionPhase.Idle, Model: null }, "ollama: nothing loaded");
    Check(reader.Read(Empty, Cpu(1), one, t.AddSeconds(2)) is { Phase: SessionPhase.Busy, Detail: "loading model" }, "ollama: loads a model");
    Check(reader.Read(Page(5), Cpu(2), one, t.AddSeconds(4)) is { Phase: SessionPhase.Busy, Detail: "writing", Model: "llama3.2" }, "ollama: writes");
    Check(reader.Read(Page(5), Cpu(2.01), one, t.AddSeconds(8)) is { Phase: SessionPhase.Finished, Started: null }, "ollama: finished");
    Check(reader.Read(Page(5), Cpu(2.02), one, t.AddSeconds(10)) is { Phase: SessionPhase.Finished }, "ollama: a loaded model at rest is not work");
    Check(reader.Read(Page(7), Cpu(2.03), one, t.AddSeconds(12)) is { Phase: SessionPhase.Busy }, "ollama: a short answer between two looks");
    var docker = new OllamaReader();
    docker.Read(Page(5), default, none, t);
    Check(docker.Read(Page(5.03), default, none, t.AddSeconds(2)) is { Phase: SessionPhase.Busy }, "ollama: works without a process to look at");

    string Queue(params string[] nodes) => JsonSerializer.Serialize(new { queue_running = new object[] { new object[] { 3, "id", nodes.Select((n, i) => (n, i)).ToDictionary(p => p.i.ToString(), p => new { class_type = p.n, inputs = new { text = "SaveVideo secret prompt" } }), new { }, new[] { "9" } } }, queue_pending = Array.Empty<object>() });
    foreach (var (nodes, want) in new (string[], string)[]
    {
        (["CheckpointLoaderSimple", "CLIPTextEncode", "KSampler", "VAEDecode", "SaveImage"], ComfyReader.Painting),
        (["LoadImage", "VAEEncode", "KSampler", "SaveImage"], ComfyReader.Retouching),
        (["VAEEncodeForInpaint", "PreviewImage"], ComfyReader.Retouching),
        (["EmptyHunyuanLatentVideo", "KSampler", "SaveImage"], ComfyReader.Painting),
        (["LoadImage", "WanImageToVideo", "KSampler", "CreateVideo", "SaveVideo"], ComfyReader.Filming),
        (["EmptyLTXVLatentVideo", "SaveAnimatedWEBP"], ComfyReader.Filming),
        (["VHS_LoadVideo", "KSampler", "VHS_VideoCombine", "PreviewImage"], ComfyReader.Cutting),
        (["LoadVideo", "GetVideoComponents", "SaveVideo"], ComfyReader.Cutting),
        (["EmptyLatentAudio", "SaveAudio"], ComfyReader.Sound),
    })
        Check(ComfyReader.Describe(ComfyReader.Nodes(Queue(nodes))) == want, $"comfyui: {string.Join(' ', nodes)} is {want}");
    Check(ComfyReader.Nodes("[1").Count == 0 && ComfyReader.Nodes("""{"queue_running":[[1,"x"],3]}""").Count == 0, "comfyui: odd answers");
    Check(ComfyReader.Remaining("""{"exec_info":{"queue_remaining":2}}""") == 2 && ComfyReader.Remaining("""{"models":[]}""") is null && ComfyReader.Remaining("hi") is null, "comfyui: status page");

    // Through real requests, from start to finish.
    var web = new FakeWeb();
    bool app = false;
    using var studio = new LocalStudio(() => app ? new DesktopState(new Dictionary<int, (int, string)> { [9] = (1, "ComfyUI.exe") }, []) : desktop, _ => null, web);
    Check(await studio.AskOllama() is null && await studio.AskComfy() is null, "studio: nothing is running");
    Check(web.Asked.TrueForAll(u => u.StartsWith("http://127.0.0.1:")) && !web.Asked.Exists(u => u.Contains(":8000")), "studio: only this PC, and only the usual ports");
    web.Pages["http://127.0.0.1:11434/api/ps"] = Page(5);
    Check(await studio.AskOllama() is { Model: "llama3.2" }, "studio: finds ollama");
    web.Pages["http://127.0.0.1:8188/prompt"] = """{"exec_info":{"queue_remaining":0}}""";
    Check(await studio.AskComfy() is { Phase: SessionPhase.Idle }, "studio: finds comfyui");
    web.Pages["http://127.0.0.1:8188/prompt"] = """{"exec_info":{"queue_remaining":1}}""";
    web.Pages["http://127.0.0.1:8188/queue"] = Queue("LoadImage", "SaveImage");
    var job = await studio.AskComfy();
    Check(job is { Phase: SessionPhase.Busy, Detail: ComfyReader.Retouching }, "studio: comfyui edits a picture");
    web.Pages["http://127.0.0.1:8188/prompt"] = """{"exec_info":{"queue_remaining":0}}""";
    var follow = new StatusTracker();
    Check(follow.Update(AgentKind.ComfyUI, true, false, [job!], null, t) is { State: AgentState.Busy, Detail: ComfyReader.Retouching, Sessions: 1 }, "studio: busy");
    Check(follow.Update(AgentKind.ComfyUI, true, false, [(await studio.AskComfy())!], null, t.AddSeconds(2)) is { State: AgentState.Done }, "studio: done");
    Check(follow.Update(AgentKind.ComfyUI, true, false, [(await studio.AskComfy())!], null, t.AddSeconds(20)) is { State: AgentState.Idle }, "studio: idle again");
    Check(follow.Update(AgentKind.ComfyUI, false, false, [], null, t.AddSeconds(25)) is { State: AgentState.Absent }, "studio: gone");
    web.Pages.Clear();
    app = true;
    web.Pages["http://127.0.0.1:8000/prompt"] = """{"exec_info":{"queue_remaining":0}}""";
    Check(await studio.AskComfy() is not null && await studio.AskComfy() is not null, "studio: the desktop app's port");

    var sim = new OfficeSim(3);
    foreach (var (detail, pose) in new[] { (ComfyReader.Painting, MiniPose.Paint), (ComfyReader.Retouching, MiniPose.Retouch), (ComfyReader.Filming, MiniPose.Film), (ComfyReader.Cutting, MiniPose.Film) })
    {
        sim.SetStatus(AgentKind.ComfyUI, new(AgentState.Busy, detail));
        for (int i = 0; i < 120; i++) sim.Advance(.1);
        Check(sim.Minis()[0].Pose == pose && sim.Minis()[0].Bubble == detail, $"comfyui: {detail} is {pose}");
    }
}

// ---- Reactions
{
    var sim = new OfficeSim();
    sim.SetStatus(AgentKind.Claude, new(AgentState.Busy, "editing files", "proj"));
    for (int i = 0; i < 240; i++) sim.Advance(.05);
    sim.React(new(AgentKind.Claude, false, false));
    Check(sim.Minis()[0] is { Mood: Mood.Slump, Bubble: "tests failed", Plate: "proj" }, "reacts to failed tests");
    sim.SetStatus(AgentKind.Claude, new(AgentState.Waiting, "approve Bash"));
    Check(sim.Minis()[0] is { Mood: Mood.None, Bubble: "approve Bash" }, "a question comes before a reaction");
    sim.SetStatus(AgentKind.Claude, new(AgentState.Busy, "thinking"));
    for (int i = 0; i < 130; i++) sim.Advance(.05);
    Check(sim.Minis()[0] is { Mood: Mood.None, Bubble: "thinking" }, "the reaction ends");
}

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

/// <summary>Answers from a list of pages. Any other address refuses the connection.</summary>
sealed class FakeWeb : HttpMessageHandler
{
    public readonly Dictionary<string, string> Pages = [];
    public readonly List<string> Asked = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        string url = request.RequestUri!.ToString();
        Asked.Add(url);
        return Pages.TryGetValue(url, out var page) && request.Method == HttpMethod.Get
            ? Task.FromResult(new HttpResponseMessage { Content = new StringContent(page) })
            : Task.FromException<HttpResponseMessage>(new HttpRequestException("refused"));
    }
}
