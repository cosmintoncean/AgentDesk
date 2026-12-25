using AgentDesk.Art;

namespace AgentDesk.Agents;

public enum AgentState { Absent, Idle, Busy, Waiting, Done, Limited }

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
    /// <summary>While limited: when work can go on (UTC), if the agent said so.</summary>
    public DateTime? ResetsAt { get; init; }
    /// <summary>Reported by hooks rather than read from logs.</summary>
    public bool Live { get; init; }
    public bool Cloud { get; init; }
    /// <summary>The loaded model, for a server on this PC.</summary>
    public string? Model { get; init; }
}

/// <summary>Turns session readings into one state per agent, including the short Done state.</summary>
public sealed class StatusTracker
{
    public static readonly TimeSpan DoneTime = TimeSpan.FromSeconds(8), QuietAfter = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LiveWithoutProcess = TimeSpan.FromMinutes(2), GoneAfter = TimeSpan.FromSeconds(2), CloudStay = TimeSpan.FromMinutes(1);

    private sealed class Memory
    {
        public AgentState Last = AgentState.Absent;
        public DateTime DoneUntil, ClosedAt;
        public DateTime? TaskSince, WaitSince, RunningAt;
        public (DateTime At, DateTime Until, bool Known)? Limit;
    }

    private readonly Dictionary<AgentKind, Memory> memory = [];

    /// <param name="running">A process with the agent's own name exists.</param>
    /// <param name="script">A process exists that could be the agent under another name, such as node.</param>
    /// <param name="forced">null: automatic. true: forced working. false: forced ready.</param>
    public AgentStatus Update(AgentKind agent, bool running, bool script, IReadOnlyList<SessionReading> sessions, bool? forced, DateTime now)
    {
        if (!memory.TryGetValue(agent, out var m)) memory[agent] = m = new Memory();
        // Once the agent's own process has gone, whatever its sessions said last no longer counts.
        if (running) m.RunningAt = now;
        else if (m.RunningAt is { } seen && now - seen > GoneAfter) (m.ClosedAt, m.RunningAt) = (now, null);
        if (!running) sessions = sessions.Where(s => s.Cloud || s.Time > m.ClosedAt).ToList();

        // A limit covers the whole account, so it ends at its reset time or when any session does work again.
        if (sessions.Where(s => s.Limit is not null).MaxBy(s => s.Time) is { Limit: { } limit } hit && !(m.Limit?.At >= hit.Time)) m.Limit = (hit.Time, limit.Until, limit.Known);
        if (m.Limit is { } l && (now >= l.Until || sessions.Any(s => s.Time > l.At && s.Phase is (SessionPhase.Busy or SessionPhase.Waiting)))) m.Limit = m.Limit.Value with { Until = DateTime.MinValue };
        bool limited = m.Limit is { } still && still.Until > now;

        // A waiting session matters most, then a busy one, then the newest.
        var lead = sessions.OrderBy(s => s.Phase switch { SessionPhase.Waiting => 0, SessionPhase.Busy => 1, _ => 2 })
            .ThenByDescending(s => s.Time).FirstOrDefault();
        bool live = script && sessions.Any(s => !s.Cloud && (s.Live || s.Phase is (SessionPhase.Busy or SessionPhase.Waiting) && now - s.Time < LiveWithoutProcess))
            // A cloud session brings its mini in, and lets it go soon after it ends.
            || sessions.Any(s => s.Cloud && (s.Phase is (SessionPhase.Busy or SessionPhase.Waiting) || now - s.Time < CloudStay));

        AgentState state;
        if (forced is { } f) state = f ? AgentState.Busy : AgentState.Idle;
        else if (!running && !live) state = AgentState.Absent;
        else if (limited) state = AgentState.Limited;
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
            ResetsAt = state == AgentState.Limited && m.Limit is { Known: true } r ? r.Until : null,
            Live = lead?.Live ?? false,
            Cloud = lead?.Cloud ?? false,
            Model = lead?.Model,
        };
    }
}

public enum Alert { None, NeedsYou, StillWaiting, GoneQuiet, Finished, Limited }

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
        else if (status.State == AgentState.Limited && last.State != AgentState.Limited) alert = Alert.Limited;
        seen[agent] = (status.State, reminders, quiet, status.TaskSince);
        return alert;
    }
}
