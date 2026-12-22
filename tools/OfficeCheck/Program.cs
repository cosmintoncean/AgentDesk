// Checks agent states, session logs and mini movement without Windows: dotnet run --project tools/OfficeCheck
using System.Text.Json;
using AgentDesk.Agents;
using AgentDesk.Art;
using AgentDesk.Office;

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
AgentState State(bool running, bool? forced, double at, params SessionReading[] s) => tracker.Update(AgentKind.Claude, running, s, forced, now.AddSeconds(at)).State;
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

// ---- Movement, in every corner
var art = new OfficeArt([0xFFFFFFFF], 1, 1);
foreach (var view in new OfficeView[] { new(false, false), new(true, false), new(false, true), new(true, true) })
{
    var sim = new OfficeSim();
    sim.SetView(view);
    double doorX = view.FlipY ? OfficeLayout.SizeX : 0;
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
                    if ((p.X - doorX) * (m.X - doorX) < 0 && sim.Door < .7) Check(false, $"{view}: walked through a closed door");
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
        Check(Main(a) is { Seated: true, Pose: MiniPose.Work, Badge: 2, Bubble: "editing files" }, $"{view}: {a} works");
    Check(sim.Minis().Count(m => m is { Extra: true, Pose: MiniPose.Stand, Bubble: null }) == 3, $"{view}: extras in the office");
    Check(sim.Door == 0, $"{view}: door closed again");
    sim.SetView(view with { FlipY = !view.FlipY });
    Check(sim.Minis().TrueForAll(m => m.Pose != MiniPose.Walk), $"{view}: nobody gets up when the office turns");
    sim.SetView(view);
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
    sim.SetView(view with { FlipY = !view.FlipY });
    sim.SetView(view);
    sim.SetStatus(AgentKind.Claude, new(AgentState.Busy));
    Run(12);
    Check(Main(AgentKind.Claude) is { Seated: true, Bubble: "working" }, $"{view}: comes back");
    foreach (var a in Enum.GetValues<AgentKind>()) sim.SetStatus(a, new(AgentState.Absent));
    Run(14);
    Check(sim.Minis().Count == 0 && sim.Door == 0, $"{view}: everyone left");
    art.Render(sim.Minis(), sim.View, sim.Door, sim.Tick);
}

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
