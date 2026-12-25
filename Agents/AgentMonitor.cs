using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>Polls processes and session logs. Call from one background thread at a time.</summary>
public sealed class AgentMonitor(HookBoard hooks, Func<DesktopState> look, LocalStudio? studio = null)
{
    private readonly SessionFolder claude = SessionFolder.Claude(), codex = SessionFolder.Codex();
    private readonly StatusTracker tracker = new();
    private readonly PresenceFinder presence = new();

    public Dictionary<AgentKind, AgentStatus> Poll(IReadOnlyDictionary<AgentKind, bool?> forced)
    {
        var desktop = look();
        var now = DateTime.UtcNow;
        // A CLI installed through npm runs under one of these names instead of its own.
        bool script = desktop.Processes.Values.Any(p => p.Name.ToLowerInvariant() is "node.exe" or "bun.exe");
        var result = new Dictionary<AgentKind, AgentStatus>();
        foreach (var agent in Enum.GetValues<AgentKind>())
        {
            if (LocalStudio.Covers(agent))
            {
                var made = studio?[agent];
                result[agent] = tracker.Update(agent, made is not null, false, made is null ? [] : [made], forced.GetValueOrDefault(agent), now);
                continue;
            }
            // Grok's log format is not documented, so without hooks it is only ever absent or idle.
            IReadOnlyList<SessionReading> logs = agent switch
            {
                AgentKind.Claude => claude.Read(now),
                AgentKind.Codex => codex.Read(now),
                _ => [],
            };
            var sessions = hooks.Merge(agent, logs, now);
            // An app closed to the tray, or a helper it left behind, only counts while it is working.
            bool running = presence.Find(agent, desktop, now) switch
            {
                Presence.Open => true,
                Presence.Background => sessions.Any(s => !s.Cloud && s.Phase is (SessionPhase.Busy or SessionPhase.Waiting)),
                _ => false,
            };
            result[agent] = tracker.Update(agent, running, script, sessions, forced.GetValueOrDefault(agent), now);
        }
        return result;
    }

    /// <remarks>Cursor became the Grok Build app in November 2026 and kept its file name. Windows has a CursorUIViewService of its own.</remarks>
    public static bool Matches(string processName, AgentKind agent) =>
        processName.Contains(agent.ToString(), StringComparison.OrdinalIgnoreCase)
        || agent == AgentKind.Grok && processName.Equals("Cursor.exe", StringComparison.OrdinalIgnoreCase);
}
