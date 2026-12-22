using AgentDesk.Art;

namespace AgentDesk.Agents;

public enum AgentState { Absent, Idle, Busy, Waiting, Done }

/// <param name="Detail">Fixed activity text such as "editing files". Never prompt or reply text.</param>
/// <param name="Project">Project folder name, when known.</param>
/// <param name="Sessions">Number of recent sessions, at least 1 while present.</param>
public sealed record AgentStatus(AgentState State, string? Detail = null, string? Project = null, int Sessions = 1)
{
    /// <summary>Full project path, for the hover card and CI.</summary>
    public string? Folder { get; init; }
    /// <summary>When the current task began, while busy or waiting.</summary>
    public DateTime? TaskSince { get; init; }
    /// <summary>Whole minutes the agent has needed the user.</summary>
    public int WaitMinutes { get; init; }
    /// <summary>Whole minutes without any sign of life while busy. Zero until it is worth mentioning.</summary>
    public int QuietMinutes { get; init; }
    /// <summary>Reported by hooks rather than read from logs.</summary>
    public bool Live { get; init; }
}

/// <summary>Turns session readings into one state per agent, including the short Done state.</summary>
public sealed class StatusTracker
{
    public static readonly TimeSpan DoneTime = TimeSpan.FromSeconds(8), QuietAfter = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LiveWithoutProcess = TimeSpan.FromMinutes(2);

    private sealed class Memory
    {
        public AgentState Last = AgentState.Absent;
        public DateTime DoneUntil;
        public DateTime? TaskSince, WaitSince;
    }

    private readonly Dictionary<AgentKind, Memory> memory = [];

    /// <param name="forced">null: automatic. true: forced working. false: forced ready.</param>
    public AgentStatus Update(AgentKind agent, bool running, IReadOnlyList<SessionReading> sessions, bool? forced, DateTime now)
    {
        if (!memory.TryGetValue(agent, out var m)) memory[agent] = m = new Memory();
        // A waiting session matters most, then a busy one, then the newest.
        var lead = sessions.OrderBy(s => s.Phase switch { SessionPhase.Waiting => 0, SessionPhase.Busy => 1, _ => 2 })
            .ThenByDescending(s => s.Time).FirstOrDefault();
        // An npm-installed CLI runs as "node", so a session that is active right now also counts as running.
        bool live = sessions.Any(s => s.Live)
            || lead is { Phase: SessionPhase.Busy or SessionPhase.Waiting } && now - lead.Time < LiveWithoutProcess;

        AgentState state;
        if (forced is { } f) state = f ? AgentState.Busy : AgentState.Idle;
        else if (!running && !live) state = AgentState.Absent;
        else if (lead?.Phase == SessionPhase.Waiting) state = AgentState.Waiting;
        else if (lead?.Phase == SessionPhase.Busy) state = AgentState.Busy;
        else
        {
            if (lead?.Phase == SessionPhase.Finished && m.Last is AgentState.Busy or AgentState.Waiting) m.DoneUntil = now + DoneTime;
            state = lead?.Phase == SessionPhase.Finished && now < m.DoneUntil ? AgentState.Done : AgentState.Idle;
        }

        bool active = state is AgentState.Busy or AgentState.Waiting;
        m.TaskSince = active ? lead?.Started ?? m.TaskSince ?? now : null;
        m.WaitSince = state == AgentState.Waiting ? m.WaitSince ?? now : null;
        // Leaving a forced state is not the agent finishing.
        m.Last = forced is null ? state : AgentState.Idle;

        if (state == AgentState.Absent) return new(state);
        var quiet = state == AgentState.Busy && forced is null && lead is not null ? now - lead.Time : TimeSpan.Zero;
        string? detail = forced == true ? "working" : active ? lead?.Detail : null;
        return new(state, detail, lead?.Project, Math.Max(1, sessions.Count))
        {
            Folder = lead?.Folder,
            TaskSince = m.TaskSince,
            WaitMinutes = m.WaitSince is { } w ? (int)(now - w).TotalMinutes : 0,
            QuietMinutes = quiet >= QuietAfter ? (int)quiet.TotalMinutes : 0,
            Live = lead?.Live ?? false,
        };
    }
}

public enum Alert { None, NeedsYou, StillWaiting, GoneQuiet, Finished }

/// <summary>Decides when to interrupt the user: once when an agent starts waiting, then a few reminders.</summary>
public sealed class Attention
{
    private const int MaxReminders = 3;
    private static readonly TimeSpan LongTask = TimeSpan.FromMinutes(5);
    private readonly Dictionary<AgentKind, (AgentState State, int Reminders, bool Quiet, DateTime? Since)> seen = [];

    /// <param name="remindMinutes">Zero turns reminders off.</param>
    public Alert Update(AgentKind agent, AgentStatus status, int remindMinutes, DateTime now)
    {
        var last = seen.GetValueOrDefault(agent, (AgentState.Absent, 0, false, null));
        var alert = Alert.None;
        int reminders = 0;
        bool quiet = false;
        if (status.State == AgentState.Waiting)
        {
            reminders = last.State == AgentState.Waiting ? last.Reminders : 0;
            if (last.State != AgentState.Waiting) alert = Alert.NeedsYou;
            else if (remindMinutes > 0 && reminders < MaxReminders && status.WaitMinutes >= remindMinutes * (reminders + 1))
            {
                reminders++;
                alert = Alert.StillWaiting;
            }
        }
        else if (status.State == AgentState.Busy && status.QuietMinutes > 0)
        {
            quiet = true;
            if (!last.Quiet && remindMinutes > 0) alert = Alert.GoneQuiet;
        }
        else if (status.State == AgentState.Done && last.State != AgentState.Done && last.Since is { } since && now - since > LongTask)
            alert = Alert.Finished;
        seen[agent] = (status.State, reminders, quiet, status.TaskSince);
        return alert;
    }
}
