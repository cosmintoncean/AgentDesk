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
        /// <summary>The other one in a chat or a game.</summary>
        public Actor? Partner;
        public bool Lead;
        /// <summary>When the pastime started, and a random number that decides what happens in it.</summary>
        public double Began;
        public int Luck;
        public bool Arrived => Path.Count == 0;
    }

    private enum Place { Outside, Lounge, Seat }

    private enum Pastime { Stand, Sofa, SofaPhone, Nap, Coffee, Window, Board, Chat, Phone, Stretch, Dance, Juggle, Guitar, Water, Pet, Treat, Fetch, Walkies, Duel, Ball, HighFive, Read, Notes, Recite, Sketch, Snap, Frame }

    private const double NapAfter = 600, LimitTurn = 40;
    private readonly Random random = seed is { } s ? new(s) : new();

    private readonly List<Actor> actors = [];
    private readonly Dictionary<AgentKind, AgentStatus> statuses = [];
    private readonly Dictionary<AgentKind, (CheckResult Check, double Until)> moods = [];
    private double time;
    private OfficePet? pet;

    /// <summary>Only for the picture: the layout stays the same.</summary>
    public OfficeView View { get; set; }
    public double Door { get; private set; }
    /// <summary>The cat or dog as it looks now, or null without one.</summary>
    public Animal? Animal => pet?.Look(actors.Exists(a => a.Arrived && a.Pastime == Pastime.Guitar));
    /// <summary>Which animal lives in the office, if any.</summary>
    public AnimalKind? Pet
    {
        get => pet?.Kind;
        set { if (value != Pet) pet = value is { } kind ? new OfficePet(kind, random) : null; }
    }
    /// <summary>The user strokes the animal.</summary>
    public void StrokePet() => pet?.Click();
    public int Tick => (int)(time / TickLength);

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
            PutAt(actor, OfficeLayout.Outside);
            actors.Add(actor);
            pet?.Greet();
        }
        else if (actor.Goal == goal) return;
        Send(actor, goal);
    }

    private static void PutAt(Actor a, Spot at) => (a.X, a.Y, a.Facing) = (at.X, at.Y, at.Facing);

    private void Send(Actor a, Place goal)
    {
        if (a.Goal != goal || a.Path.Count == 0 && a.Until is null) a.IdleSince = time;
        (a.Goal, a.Pastime, a.Until) = (goal, Pastime.Stand, null);
        a.Partner = null;
        var to = goal switch
        {
            Place.Outside => OfficeLayout.Outside,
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
        if (a.Partner is { } other)
        {
            // Both start together, and one alone does not go on.
            if (other.Partner != a) a.Until = time;
            else if (!other.Arrived) return;
            else if (a.Until is null) Start(other);
        }
        bool begins = a.Until is null;
        if (begins) Start(a);
        if (a.Pastime is Pastime.Pet or Pastime.Treat or Pastime.Fetch or Pastime.Walkies && WithPet(a, begins)) return;
        if (time < a.Until) return;
        if (a.Pastime is Pastime.Duel or Pastime.Ball && a.Partner is { } friendly && friendly.Partner == a)
        {
            foreach (var b in new[] { a, friendly }) { b.Pastime = Pastime.HighFive; Start(b); }
            return;
        }
        Next(a);
    }

    /// <summary>One moment of a pastime with the animal. True when the mini has just set off on a walk.</summary>
    private bool WithPet(Actor a, bool begins)
    {
        if (a.Pastime == Pastime.Fetch && !begins)
        {
            if (pet is not { Fetching: true }) a.Until = time;
            return false;
        }
        if (a.Pastime == Pastime.Walkies && a.Lead)
        {
            // Back from the walk.
            pet?.Release();
            a.Until = time;
            return false;
        }
        if (!Beside(a)) { a.Until = time; return false; }
        switch (a.Pastime)
        {
            case Pastime.Pet:
                pet!.Purr(1);
                if (a.Luck % 2 == 0) pet.Do(AnimalPose.Roll, .3);
                break;
            case Pastime.Treat:
                pet!.Wake();
                if (time - a.Began < TreatTime) pet.Do(AnimalPose.Beg, .3, true);
                else { pet.Do(AnimalPose.Sit, .3); pet.Purr(1); }
                break;
            case Pastime.Fetch:
                pet!.Fetch(a.Target, OpenFloor);
                break;
            case Pastime.Walkies when time >= a.Until:
                a.Lead = true;
                double x = a.Target.X;
                // Up and down the aisle, clear of both doors.
                a.Path = [new(x, OfficeLayout.AisleY, Facing.MinusY), new(180, OfficeLayout.AisleY, Facing.PlusX), new(38, OfficeLayout.AisleY, Facing.MinusX),
                    new(x, OfficeLayout.AisleY, Facing.PlusX), a.Target];
                pet!.Lead(a.Target);
                return true;
        }
        return false;
    }

    private const double TreatTime = 3;

    private bool OpenFloor(Spot spot) => !actors.Exists(a => Near(a.Target, spot));

    private void Start(Actor a)
    {
        (a.Began, a.Luck) = (time, random.Next());
        // No dog sleeps through a song.
        if (a.Pastime == Pastime.Guitar && Pet == AnimalKind.Dog) pet?.Wake();
        a.Until = time + a.Pastime switch
        {
            Pastime.Stretch => 3,
            Pastime.Recite or Pastime.Snap or Pastime.Frame => 10 + random.Next(6),
            Pastime.Dance or Pastime.Juggle => 14,
            Pastime.Water or Pastime.Pet => 9,
            Pastime.Treat => 6,
            Pastime.Fetch => 60,
            Pastime.Walkies => 0.8,
            Pastime.Duel => 3 * OfficeArt.DuelRound * TickLength,
            Pastime.Ball => 5 * OfficeArt.BallRound * TickLength,
            Pastime.HighFive => 1.6,
            Pastime.Nap => 120,
            Pastime.Stand => 8 + random.Next(12),
            Pastime.Chat => 16,
            _ => 22 + random.Next(20),
        };
    }

    /// <summary>Whether the animal sits right in front of this mini.</summary>
    private bool Beside(Actor a) => pet?.Beside is { } spot && spot == a.Target;

    private void Next(Actor a)
    {
        // The second session's mini keeps its own spot, so that two of a kind stay easy to tell apart.
        if (a.Extra) { Begin(a, Pick(Pastime.Stand, Pastime.Phone, Pastime.Stretch), a.Target); return; }
        if (time - a.IdleSince > NapAfter && random.Next(5) == 0 && FreeSofa(a) is { } bed) { Begin(a, Pastime.Nap, bed); return; }
        // Something to do and a moment of standing about take turns.
        if (a.Pastime != Pastime.Stand && random.Next(3) == 0) { Begin(a, Pastime.Stand, OfficeLayout.Idle(a.Agent)); return; }
        // Nobody is ever quite off duty in the arts.
        if (LocalStudio.Covers(a.Agent) && random.Next(2) == 0)
        {
            var hobby = a.Agent == AgentKind.Ollama ? Pick(Pastime.Read, Pastime.Notes, Pastime.Recite) : Pick(Pastime.Sketch, Pastime.Snap, Pastime.Frame);
            Begin(a, hobby, hobby is Pastime.Read or Pastime.Notes && FreeSofa(a) is { } seat ? seat : OfficeLayout.Idle(a.Agent));
            return;
        }
        var next = Pick(Pastime.Sofa, Pastime.SofaPhone, Pastime.Coffee, Pastime.Window, Pastime.Board, Pastime.Chat, Pastime.Phone, Pastime.Stretch,
            Pastime.Dance, Pastime.Juggle, Pastime.Guitar, Pastime.Water, Pastime.Pet, Pastime.Duel, Pastime.Ball,
            // Twice, because it often takes two tries to find a friend with time.
            Pastime.Chat, Pastime.Duel, Pastime.Ball);
        // An animal within reach is hard to walk past.
        if (random.Next(5) < (Pet == AnimalKind.Dog ? 2 : 1) && pet?.Beside is { } beside && Free(a, beside))
            next = Pet == AnimalKind.Dog ? Pick(Pastime.Pet, Pastime.Treat, Pastime.Fetch, Pastime.Walkies) : Pastime.Pet;
        if (next is Pastime.Chat or Pastime.Duel or Pastime.Ball)
        {
            var friend = actors.Find(b => b != a && !b.Extra && b.Goal == Place.Lounge && b.Arrived && b.Pastime != Pastime.Nap && b.Partner is null);
            Spot one = OfficeLayout.Chat(false), two = OfficeLayout.Chat(true);
            if (friend is null || actors.Exists(b => b != a && b != friend && (Near(b.Target, one) || Near(b.Target, two)))) next = Pastime.Phone;
            else
            {
                Begin(a, next, one);
                Begin(friend, next, two);
                (a.Partner, a.Lead, friend.Partner, friend.Lead) = (friend, true, a, false);
                return;
            }
        }
        bool second = random.Next(2) == 0;
        Spot? spot = next switch
        {
            Pastime.Sofa or Pastime.SofaPhone or Pastime.Guitar => FreeSofa(a),
            Pastime.Coffee => OfficeLayout.Coffee,
            // A nameplate stands in the way while its owner is at the desk.
            Pastime.Window => !AtDesk(second ? AgentKind.Grok : AgentKind.Claude) ? OfficeLayout.Window(second) : null,
            Pastime.Water => !AtDesk(AgentKind.Codex) ? OfficeLayout.Plant : null,
            Pastime.Pet or Pastime.Treat or Pastime.Fetch or Pastime.Walkies => pet?.Beside,
            Pastime.Board => !AtDesk(AgentKind.Codex) ? OfficeLayout.Whiteboard : null,
            _ => null,
        };
        if (spot is { } go && Free(a, go))
        {
            Begin(a, next, go);
            if (next is Pastime.Pet or Pastime.Treat or Pastime.Fetch or Pastime.Walkies) pet!.Stay(30);
        }
        else Begin(a, next is Pastime.Stretch or Pastime.Dance or Pastime.Juggle ? next : Pastime.Phone, a.Pastime is Pastime.Stand or Pastime.Phone or Pastime.Stretch or Pastime.Dance or Pastime.Juggle ? a.Target : OfficeLayout.Idle(a.Agent));

        Pastime Pick(params Pastime[] choices) => choices[random.Next(choices.Length)];
    }

    private static void Begin(Actor a, Pastime pastime, Spot at)
    {
        (a.Pastime, a.Until) = (pastime, null);
        (a.Partner, a.Lead) = (null, false);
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
        Pastime.Read => MiniPose.Read,
        Pastime.Notes => MiniPose.Notes,
        Pastime.Recite => MiniPose.Recite,
        Pastime.Sketch => MiniPose.Sketch,
        Pastime.Snap => MiniPose.Snap,
        Pastime.Frame => MiniPose.Frame,
        Pastime.Dance => MiniPose.Dance,
        Pastime.Juggle => MiniPose.Juggle,
        Pastime.Guitar => MiniPose.Guitar,
        Pastime.Water => MiniPose.Water,
        Pastime.Pet when Beside(a) => MiniPose.Pet,
        Pastime.Treat when Beside(a) && a.Until is not null => time - a.Began < TreatTime ? MiniPose.Treat : MiniPose.Pet,
        Pastime.Fetch when pet?.Aim is not null => MiniPose.Throw,
        // Whoever is first waits for the other.
        Pastime.Duel when a.Until is not null => MiniPose.Duel,
        Pastime.Ball when a.Until is not null => MiniPose.Ball,
        Pastime.HighFive => MiniPose.HighFive,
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
        // Whoever is called away from a walk lets go of the leash.
        if (actors.Find(a => a is { Pastime: Pastime.Walkies, Lead: true, Goal: Place.Lounge }) is { } walker) pet?.Lead(new(walker.X, walker.Y, walker.Facing));
        else pet?.Release();
        pet?.Advance(seconds, AtDesk, OpenFloor);
        actors.RemoveAll(a => a.Arrived && a.Goal == Place.Outside);

        bool open = actors.Exists(a => Math.Abs(a.X) < DoorReach && Math.Abs(a.Y - OfficeLayout.AisleY) < 12 && !a.Arrived);
        Door = Math.Clamp(Door + (open ? 1 : -1) * seconds * DoorSpeed, 0, 1);
    }

    private void Walk(Actor a, double left)
    {
        while (left > 0 && a.Path.Count > 0)
        {
            var next = a.Path[0];
            double dx = next.X - a.X, dy = next.Y - a.Y, far = Math.Abs(dx) + Math.Abs(dy);
            // Wait at the threshold until the door is open.
            if (Door < 0.7 && dx != 0 && -a.X * Math.Sign(dx) is >= 0 and < 14) return;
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
            _ => a.Agent switch
            {
                AgentKind.Ollama => MiniPose.Type,
                AgentKind.ComfyUI => status.Detail switch { ComfyReader.Retouching => MiniPose.Retouch, ComfyReader.Filming or ComfyReader.Cutting => MiniPose.Film, _ => MiniPose.Paint },
                _ => MiniPose.Work,
            },
        };
        // A question for the user always comes first.
        CheckResult? check = !a.Extra && a.Arrived && status.State != AgentState.Waiting && moods.TryGetValue(a.Agent, out var mood) && time < mood.Until ? mood.Check : null;
        int beat = (int)((time - a.Began) / TickLength), round = beat / OfficeArt.DuelRound;
        return new Mini(a.Agent, a.X, a.Y, a.Facing, pose)
        {
            Seated = seated && a.Agent != AgentKind.ComfyUI,
            Couch = a.Arrived && a.Goal == Place.Lounge && a.Pastime is (Pastime.Sofa or Pastime.SofaPhone or Pastime.Nap or Pastime.Guitar or Pastime.Read or Pastime.Notes) && a.Target.X < 24,
            Extra = a.Extra,
            Blink = (time + i * 1.7) % 4.3 < 0.13,
            Talk = seated && (time + i * 2.3) % 9 < 2 || a.Arrived && a.Until is not null && a.Pastime == Pastime.Chat && ((int)(time / 2) + (int)a.Agent) % 2 == 0,
            Badge = a.Extra ? 0 : Math.Max(0, status.Sessions - 1),
            Bubble = a.Extra || !a.Arrived || a.Goal == Place.Lounge && (a.Pastime == Pastime.Nap || a.Pastime == Pastime.Duel && a.Until is not null) ? null : check is null ? BubbleText(status) : $"{(check.Ci ? "ci" : "tests")} {(check.Passed ? "passed" : "failed")}",
            Mood = check is null ? Mood.None : check.Passed ? Mood.Cheer : Mood.Slump,
            Beat = pose == MiniPose.Throw ? pet!.Aim ?? 0 : beat,
            Lead = a.Lead,
            Hand = pose == MiniPose.Duel && beat % OfficeArt.DuelRound >= OfficeArt.DuelShow ? (a.Luck >> 2 * round) % 3 : null,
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
