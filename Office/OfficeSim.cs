using AgentDesk.Agents;
using AgentDesk.Art;

namespace AgentDesk.Office;

/// <summary>Moves the minis between the door, their stations and the lounge. No UI and no clock of its own.</summary>
/// <param name="seed">Makes the idle minis' choices repeatable, for checks.</param>
public sealed class OfficeSim(int? seed = null)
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
        public Pastime Pastime;
        /// <summary>When the pastime ends. null until the mini has got there.</summary>
        public double? Until;
        public double IdleSince;
        public Spot Target;
        public bool Arrived => Path.Count == 0;
    }

    private enum Place { Outside, Lounge, Seat }

    private enum Pastime { Stand, Sofa, SofaPhone, Nap, Coffee, Window, Board, Chat, Phone, Stretch }

    private const double NapAfter = 600, LimitTurn = 40;
    private readonly Random random = seed is { } s ? new(s) : new();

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
            // Windows and the whiteboard stay on their walls, so whoever was looking at one goes back.
            if (outside || a.Goal == Place.Outside || a.Pastime is Pastime.Window or Pastime.Board or Pastime.Chat) Send(a, a.Goal);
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
        if (a.Goal != goal || a.Path.Count == 0 && a.Until is null) a.IdleSince = time;
        (a.Goal, a.Pastime, a.Until) = (goal, Pastime.Stand, null);
        var to = goal switch
        {
            Place.Outside => OfficeLayout.Outside(View),
            Place.Lounge => OfficeLayout.Idle(a.Agent, a.Extra),
            _ => OfficeLayout.Seat(a.Agent),
        };
        Head(a, to);
    }

    private static void Head(Actor a, Spot to)
    {
        a.Target = to;
        a.Path = OfficeLayout.Route(new(a.X, a.Y, a.Facing), to).Skip(1).ToList();
        if (a.Arrived) a.Facing = to.Facing;
    }

    // ---- Pastimes -----------------------------------------------------------------------------------------

    private void Relax(Actor a)
    {
        if (a.Goal != Place.Lounge || !a.Arrived) return;
        a.Until ??= time + a.Pastime switch
        {
            Pastime.Stretch => 3,
            Pastime.Nap => 120,
            Pastime.Stand => 8 + random.Next(12),
            Pastime.Chat => 16,
            _ => 22 + random.Next(20),
        };
        if (time < a.Until) return;

        // The second session's mini keeps its own spot, so that two of a kind stay easy to tell apart.
        if (a.Extra) { Begin(a, Pick(Pastime.Stand, Pastime.Phone, Pastime.Stretch), a.Target); return; }
        if (time - a.IdleSince > NapAfter && random.Next(2) == 0 && FreeSofa(a) is { } bed) { Begin(a, Pastime.Nap, bed); return; }
        // Something to do and a moment of standing about take turns.
        if (a.Pastime != Pastime.Stand && random.Next(3) == 0) { Begin(a, Pastime.Stand, OfficeLayout.Idle(a.Agent)); return; }
        var next = Pick(Pastime.Sofa, Pastime.SofaPhone, Pastime.Coffee, Pastime.Window, Pastime.Board, Pastime.Chat, Pastime.Phone, Pastime.Stretch);
        if (next == Pastime.Chat)
        {
            var friend = actors.Find(b => b != a && !b.Extra && b.Goal == Place.Lounge && b.Arrived && b.Pastime is not (Pastime.Nap or Pastime.Chat));
            Spot one = OfficeLayout.Chat(View, false), two = OfficeLayout.Chat(View, true);
            if (friend is null || actors.Exists(b => b != a && b != friend && (Near(b.Target, one) || Near(b.Target, two)))) next = Pastime.Phone;
            else
            {
                Begin(a, Pastime.Chat, one);
                Begin(friend, Pastime.Chat, two);
                return;
            }
        }
        bool second = random.Next(2) == 0;
        Spot? spot = next switch
        {
            Pastime.Sofa or Pastime.SofaPhone => FreeSofa(a),
            Pastime.Coffee => OfficeLayout.Coffee,
            // A nameplate stands in the way while its owner is at the desk.
            Pastime.Window => View.FlipY || !AtDesk(second ? AgentKind.Grok : AgentKind.Claude) ? OfficeLayout.Window(View, second) : null,
            Pastime.Board => View.FlipY || !AtDesk(AgentKind.Codex) ? OfficeLayout.Whiteboard(View) : null,
            _ => null,
        };
        if (spot is { } go && Free(a, go)) Begin(a, next, go);
        else Begin(a, next is Pastime.Stretch ? next : Pastime.Phone, a.Pastime is Pastime.Stand or Pastime.Phone or Pastime.Stretch ? a.Target : OfficeLayout.Idle(a.Agent));

        Pastime Pick(params Pastime[] choices) => choices[random.Next(choices.Length)];
    }

    private static void Begin(Actor a, Pastime pastime, Spot at)
    {
        (a.Pastime, a.Until) = (pastime, null);
        Head(a, at);
    }

    /// <summary>Two minis at these spots would cover each other on screen.</summary>
    private static bool Near(Spot a, Spot b) =>
        Math.Abs(a.X - a.Y - b.X + b.Y) < 13 && Math.Abs(a.X + a.Y - b.X - b.Y) / 2 < 20;

    private bool Free(Actor self, Spot at) => !actors.Exists(b => b != self && Near(b.Target, at));

    private bool AtDesk(AgentKind agent) => actors.Exists(b => b.Agent == agent && b.Goal == Place.Seat);

    private Spot? FreeSofa(Actor self)
    {
        for (int seat = 0; seat < 2; seat++)
            if (Free(self, OfficeLayout.Sofa(seat))) return OfficeLayout.Sofa(seat);
        return null;
    }

    private MiniPose Resting(Actor a) => a.Pastime switch
    {
        Pastime.Sofa => MiniPose.Sit,
        Pastime.SofaPhone or Pastime.Phone => MiniPose.Phone,
        Pastime.Nap => MiniPose.Sleep,
        Pastime.Coffee => MiniPose.Coffee,
        Pastime.Window or Pastime.Board => MiniPose.Gaze,
        Pastime.Stretch => MiniPose.Stretch,
        _ => MiniPose.Stand,
    };

    /// <summary>Out of usage: a game, the phone and a nap take turns.</summary>
    private MiniPose Limited(Actor a) => (((int)(time / LimitTurn) + (int)a.Agent) % 3) switch
    {
        0 => MiniPose.Game,
        1 => MiniPose.Phone,
        _ => MiniPose.Sleep,
    };

    public void Advance(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.25);
        time += seconds;
        foreach (var a in actors) Walk(a, seconds * Speed);
        foreach (var a in actors) Relax(a);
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
        var pose = !a.Arrived ? MiniPose.Walk : !seated ? Resting(a) : status.State switch
        {
            AgentState.Waiting => MiniPose.Wait,
            AgentState.Done => MiniPose.Done,
            AgentState.Limited => Limited(a),
            _ => MiniPose.Work,
        };
        // A question for the user always comes first.
        CheckResult? check = !a.Extra && a.Arrived && status.State != AgentState.Waiting && moods.TryGetValue(a.Agent, out var mood) && time < mood.Until ? mood.Check : null;
        return new Mini(a.Agent, a.X, a.Y, a.Facing, pose)
        {
            Seated = seated,
            Couch = a.Arrived && a.Goal == Place.Lounge && a.Pastime is (Pastime.Sofa or Pastime.SofaPhone or Pastime.Nap),
            Extra = a.Extra,
            Blink = (time + i * 1.7) % 4.3 < 0.13,
            Talk = seated && (time + i * 2.3) % 9 < 2 || a.Arrived && a.Pastime == Pastime.Chat && ((int)(time / 2) + (int)a.Agent) % 2 == 0,
            Badge = a.Extra ? 0 : Math.Max(0, status.Sessions - 1),
            Bubble = a.Extra || !a.Arrived || a.Pastime == Pastime.Nap ? null : check is null ? BubbleText(status) : $"{(check.Ci ? "ci" : "tests")} {(check.Passed ? "passed" : "failed")}",
            Mood = check is null ? Mood.None : check.Passed ? Mood.Cheer : Mood.Slump,
            Plate = seated && !a.Extra ? status.Project : null,
        };
    }).ToList();

    public static string BubbleText(AgentStatus status) => status.State switch
    {
        AgentState.Busy => (status.Detail ?? "working") + (status.QuietMinutes > 0 ? $" {status.QuietMinutes}m" : ""),
        AgentState.Waiting => (status.Detail ?? "?") + (status.WaitMinutes >= 2 ? $" {status.WaitMinutes}m" : ""),
        AgentState.Done => "done",
        AgentState.Limited => status.ResetsAt is { } at ? "limit until " + Clock(at) : "limit reached",
        _ => status.Project ?? "idle",
    };

    /// <summary>Local time of day, with the weekday when it is not within a day.</summary>
    public static string Clock(DateTime utc) => utc.ToLocalTime().ToString(utc - DateTime.UtcNow > TimeSpan.FromHours(23) ? "ddd HH:mm" : "HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}
