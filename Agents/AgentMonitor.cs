using System.Diagnostics;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>Polls processes and session logs. Call from one background thread at a time.</summary>
public sealed class AgentMonitor
{
    private readonly SessionFolder claude = SessionFolder.Claude(), codex = SessionFolder.Codex();
    private readonly StatusTracker tracker = new();

    public Dictionary<AgentKind, AgentStatus> Poll(IReadOnlyDictionary<AgentKind, bool?> forced)
    {
        var names = ProcessNames();
        var now = DateTime.UtcNow;
        var result = new Dictionary<AgentKind, AgentStatus>();
        foreach (var agent in Enum.GetValues<AgentKind>())
        {
            // Grok has no session log this app knows how to read, so it is only ever absent or idle by itself.
            IReadOnlyList<SessionReading> sessions = agent switch
            {
                AgentKind.Claude => claude.Read(now),
                AgentKind.Codex => codex.Read(now),
                _ => [],
            };
            bool running = names.Any(n => Matches(n, agent));
            result[agent] = tracker.Update(agent, running, sessions, forced.GetValueOrDefault(agent), now);
        }
        return result;
    }

    public static bool Matches(string processName, AgentKind agent) =>
        processName.Contains(agent.ToString(), StringComparison.OrdinalIgnoreCase);

    private static List<string> ProcessNames()
    {
        var names = new List<string>();
        foreach (var process in Process.GetProcesses())
            using (process)
                try { names.Add(process.ProcessName); }
                catch (InvalidOperationException) { /* It has just exited. */ }
        return names;
    }
}
