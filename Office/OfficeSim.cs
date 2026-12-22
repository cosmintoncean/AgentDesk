using AgentDesk.Agents;
using AgentDesk.Art;

namespace AgentDesk.Office;

/// <summary>Moves the minis between the door, their stations and the lounge. No UI and no clock of its own.</summary>
public sealed class OfficeSim
{
    private const double Speed = 44, DoorReach = 30, DoorSpeed = 5, TickLength = 0.12, MoodTime = 6;

    private sealed class Actor(AgentKind agent, bool extra)
    {
        public readonly AgentKind Agent = agent;
        public readonly bool Extra = extra;
        public double X, Y;
        public Facing Facing;
        public Place Goal;
        public List<Spot> Path = [];
        public bool Arrived => Path.Count == 0;
    }

    private enum Place { Outside, Lounge, Seat }

    private readonly List<Actor> actors = [];
    private readonly Dictionary<AgentKind, AgentStatus> statuses = [];
    private readonly Dictionary<AgentKind, (CheckResult Check, double Until)> moods = [];
    private double time;

    public OfficeView View { get; private set; }
    public double Door { get; private set; }
    public int Tick => (int)(time / TickLength);

    /// <summary>Changes the corner view. The wall door is then at the other end of the layout, so routes through it are redone.</summary>
    public void SetView(OfficeView view)
    {
        bool doorMoved = view.FlipY != View.FlipY;
        View = view;
        if (!doorMoved) return;
        foreach (var a in actors)
        {
            bool outside = a.X is < 0 or > OfficeLayout.SizeX;
            if (outside) PutAt(a, OfficeLayout.Outside(view));
            // Everyone else keeps their place, which turns with the furniture.
            if (outside || a.Goal == Place.Outside) Send(a, a.Goal);
        }
    }

    public void SetStatus(AgentKind agent, AgentStatus status)
    {
        statuses[agent] = status;
        var goal = status.State switch
        {
            AgentState.Absent => Place.Outside,
            AgentState.Idle => Place.Lounge,
            _ => Place.Seat,
        };
        Want(agent, false, goal);
        Want(agent, true, status.State != AgentState.Absent && status.Sessions > 1 ? Place.Lounge : Place.Outside);
    }

    /// <summary>Shows a test or CI result for a few seconds.</summary>
    public void React(CheckResult check) => moods[check.Agent] = (check, time + MoodTime);

    private void Want(AgentKind agent, bool extra, Place goal)
    {
        var actor = actors.Find(a => a.Agent == agent && a.Extra == extra);
        if (actor is null)
        {
            if (goal == Place.Outside) return;
            actor = new Actor(agent, extra);
            PutAt(actor, OfficeLayout.Outside(View));
            actors.Add(actor);
        }
        else if (actor.Goal == goal) return;
        Send(actor, goal);
    }

    private static void PutAt(Actor a, Spot at) => (a.X, a.Y, a.Facing) = (at.X, at.Y, at.Facing);

    private void Send(Actor a, Place goal)
    {
        a.Goal = goal;
        var to = goal switch
        {
            Place.Outside => OfficeLayout.Outside(View),
            Place.Lounge => OfficeLayout.Idle(a.Agent, a.Extra),
            _ => OfficeLayout.Seat(a.Agent),
        };
        a.Path = OfficeLayout.Route(new(a.X, a.Y, a.Facing), to).Skip(1).ToList();
        if (a.Arrived) a.Facing = to.Facing;
    }

    public void Advance(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.25);
        time += seconds;
        foreach (var a in actors) Walk(a, seconds * Speed);
        actors.RemoveAll(a => a.Arrived && a.Goal == Place.Outside);

        double doorX = View.FlipY ? OfficeLayout.SizeX : 0;
        bool open = actors.Exists(a => Math.Abs(a.X - doorX) < DoorReach && Math.Abs(a.Y - OfficeLayout.AisleY) < 12 && !a.Arrived);
        Door = Math.Clamp(Door + (open ? 1 : -1) * seconds * DoorSpeed, 0, 1);
    }

    private void Walk(Actor a, double left)
    {
        double doorX = View.FlipY ? OfficeLayout.SizeX : 0;
        while (left > 0 && a.Path.Count > 0)
        {
            var next = a.Path[0];
            double dx = next.X - a.X, dy = next.Y - a.Y, far = Math.Abs(dx) + Math.Abs(dy);
            // Wait at the threshold until the door is open.
            if (Door < 0.7 && dx != 0 && (doorX - a.X) * Math.Sign(dx) is >= 0 and < 14) return;
            if (far <= left)
            {
                (a.X, a.Y) = (next.X, next.Y);
                a.Path.RemoveAt(0);
                left -= far;
                if (a.Arrived) a.Facing = next.Facing;
                continue;
            }
            // Routes only turn at right angles, so one of dx and dy is zero.
            a.X += Math.Sign(dx) * Math.Min(Math.Abs(dx), left);
            a.Y += Math.Sign(dy) * Math.Min(Math.Abs(dy), left);
            a.Facing = OfficeLayout.Heading(dx, dy);
            return;
        }
    }

    public List<Mini> Minis() => actors.Select((a, i) =>
    {
        var status = statuses[a.Agent];
        bool seated = a.Arrived && a.Goal == Place.Seat;
        var pose = !a.Arrived ? MiniPose.Walk : !seated ? MiniPose.Stand : status.State switch
        {
            AgentState.Waiting => MiniPose.Wait,
            AgentState.Done => MiniPose.Done,
            _ => MiniPose.Work,
        };
        // A question for the user always comes first.
        CheckResult? check = !a.Extra && a.Arrived && status.State != AgentState.Waiting && moods.TryGetValue(a.Agent, out var mood) && time < mood.Until ? mood.Check : null;
        return new Mini(a.Agent, a.X, a.Y, a.Facing, pose)
        {
            Seated = seated,
            Extra = a.Extra,
            Blink = (time + i * 1.7) % 4.3 < 0.13,
            Talk = seated && (time + i * 2.3) % 9 < 2,
            Badge = a.Extra ? 0 : Math.Max(0, status.Sessions - 1),
            Bubble = a.Extra || !a.Arrived ? null : check is null ? BubbleText(status) : $"{(check.Ci ? "ci" : "tests")} {(check.Passed ? "passed" : "failed")}",
            Mood = check is null ? Mood.None : check.Passed ? Mood.Cheer : Mood.Slump,
            Plate = seated && !a.Extra ? status.Project : null,
        };
    }).ToList();

    public static string BubbleText(AgentStatus status) => status.State switch
    {
        AgentState.Busy => (status.Detail ?? "working") + (status.QuietMinutes > 0 ? $" {status.QuietMinutes}m" : ""),
        AgentState.Waiting => (status.Detail ?? "?") + (status.WaitMinutes >= 2 ? $" {status.WaitMinutes}m" : ""),
        AgentState.Done => "done",
        _ => status.Project ?? "idle",
    };
}
