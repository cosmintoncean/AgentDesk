using AgentDesk.Art;

namespace AgentDesk.Agents;

public enum AgentState { Absent, Idle, Busy, Waiting, Done }

/// <param name="Detail">Fixed activity text such as "editing files". Never prompt or reply text.</param>
/// <param name="Project">Project folder name, when known.</param>
/// <param name="Sessions">Number of recent sessions, at least 1 while present.</param>
public sealed record AgentStatus(AgentState State, string? Detail = null, string? Project = null, int Sessions = 1);

/// <summary>Turns session readings into one state per agent, including the short Done state.</summary>
public sealed class StatusTracker
{
    public static readonly TimeSpan DoneTime = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LiveWithoutProcess = TimeSpan.FromMinutes(2);

    private readonly Dictionary<AgentKind, (AgentState Last, DateTime DoneUntil)> memory = [];

    /// <param name="forced">null: automatic. true: forced working. false: forced ready.</param>
    public AgentStatus Update(AgentKind agent, bool running, IReadOnlyList<SessionReading> sessions, bool? forced, DateTime now)
    {
        var (last, doneUntil) = memory.GetValueOrDefault(agent, (AgentState.Absent, DateTime.MinValue));
        // A waiting session matters most, then a busy one, then the newest.
        var lead = sessions.OrderBy(s => s.Phase switch { SessionPhase.Waiting => 0, SessionPhase.Busy => 1, _ => 2 })
            .ThenByDescending(s => s.Time).FirstOrDefault();
        // An npm-installed CLI runs as "node", so a session that is active right now also counts as running.
        bool live = lead is { Phase: SessionPhase.Busy or SessionPhase.Waiting } && now - lead.Time < LiveWithoutProcess;
        int count = Math.Max(1, sessions.Count);

        AgentStatus result;
        if (forced == true) result = new(AgentState.Busy, "working", lead?.Project, count);
        else if (forced == false) result = new(AgentState.Idle, null, lead?.Project, count);
        else if (!running && !live) result = new(AgentState.Absent);
        else if (lead?.Phase == SessionPhase.Waiting) result = new(AgentState.Waiting, lead.Detail, lead.Project, count);
        else if (lead?.Phase == SessionPhase.Busy) result = new(AgentState.Busy, lead.Detail, lead.Project, count);
        else
        {
            if (lead?.Phase == SessionPhase.Finished && last is AgentState.Busy or AgentState.Waiting) doneUntil = now + DoneTime;
            bool done = lead?.Phase == SessionPhase.Finished && now < doneUntil;
            result = new(done ? AgentState.Done : AgentState.Idle, null, lead?.Project, count);
        }
        // Leaving a forced state is not the agent finishing.
        memory[agent] = (forced is null ? result.State : AgentState.Idle, doneUntil);
        return result;
    }
}
