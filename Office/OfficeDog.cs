using AgentDesk.Art;

namespace AgentDesk.Office;

// What only the dog does: tricks by itself, fetching, walks on the leash, and greeting whoever comes in.
public sealed partial class OfficePet
{
    /// <summary>Seconds from the wind-up to the throw, and from the throw to the ball on the floor.</summary>
    private const double WindUp = 0.6, Flight = 0.8;
    private const double RunSpeed = 62, LeashLength = 30;

    private static readonly (AnimalPose Pose, double Seconds)[] Tricks =
        [(AnimalPose.Scratch, 2.6), (AnimalPose.Roll, 4.5), (AnimalPose.Spin, 2.6), (AnimalPose.Bow, 2.4), (AnimalPose.Chew, 9), (AnimalPose.Bark, 1.6)];

    private sealed record Throw(Spot From, Spot To, double Start, int Left);

    private AnimalPose act = AnimalPose.Sit;
    private double actUntil;
    private Throw? toss;
    private bool sent, carries, leashed, trotting;
    private Spot holder;

    private bool Free => toss is null && !leashed;

    public bool Fetching => toss is not null;

    /// <summary>Ticks since the mini took aim, or null while nothing is being thrown.</summary>
    public int? Aim => toss is { } t && time - t.Start < WindUp + 0.5 ? (int)((time - t.Start) / 0.12) : null;

    /// <summary>Length of the wind-up in the ticks of <see cref="Aim"/>.</summary>
    public const int AimTicks = 5;

    /// <summary>Holds a pose for a moment. Only while the dog is awake and sits somewhere.</summary>
    /// <param name="facesMini">Whether it looks at the mini beside it.</param>
    public void Do(AnimalPose pose, double seconds, bool facesMini = false)
    {
        if (kind != AnimalKind.Dog || !Settled || asleep) return;
        (act, actUntil) = (pose, time + seconds);
        if (facesMini) facing = ToMini;
    }

    /// <summary>Toward a mini at <see cref="Beside"/>, in every view.</summary>
    private const Facing ToMini = Facing.PlusY;

    /// <summary>The user clicks: the cat purrs, and a dog that is awake shows a trick as well.</summary>
    public void Click()
    {
        Purr();
        var (pose, seconds) = Tricks[random.Next(4)];
        Do(pose, seconds);
    }

    public void Wake() => asleep = false;

    /// <summary>Plays fetch with the mini at <paramref name="from"/>, who throws twice.</summary>
    public void Fetch(Spot from, Func<Spot, bool> free)
    {
        if (!Settled) return;
        asleep = false;
        Toss(from, 2, free);
    }

    private void Toss(Spot from, int left, Func<Spot, bool> free)
    {
        var far = Places.Take(4).Select(p => p.Floor).Append(new(60, 70, Facing.PlusX)).Append(new(148, 70, Facing.PlusX))
            .Where(s => Math.Abs(s.X - x) + Math.Abs(s.Y - y) > 40).ToList();
        var good = far.Where(free).ToList();
        if (good.Count == 0) good = far;
        toss = new(from, good[random.Next(good.Count)], time, left);
        (sent, carries, act) = (false, false, AnimalPose.Bow);
        facing = ToMini;
        lastFree = free;
    }

    private Func<Spot, bool> lastFree = _ => true;

    private void PlayFetch(Throw t, double seconds)
    {
        double since = time - t.Start;
        if (path.Count > 0)
        {
            Walk(seconds * RunSpeed);
            return;
        }
        if (!sent)
        {
            if (since < WindUp) return;
            sent = true;
            path = OfficeLayout.Route(new(x, y, facing), t.To).Skip(1).ToList();
        }
        else if (!carries)
        {
            if (since < WindUp + Flight) return;
            carries = true;
            path = OfficeLayout.Route(new(x, y, facing), at.Floor).Skip(1).ToList();
        }
        else if (t.Left > 1)
        {
            Toss(t.From, t.Left - 1, lastFree);
        }
        else
        {
            (toss, carries) = (null, false);
            Settle();
            asleep = false;
            Purr();
        }
    }

    /// <summary>On the leash the dog follows in the mini's steps. Call with every step.</summary>
    public void Lead(Spot mini)
    {
        if (!leashed)
        {
            if (!Settled) return;
            (leashed, asleep) = (true, false);
            path = [mini with { Y = y }];
        }
        var last = path.Count > 0 ? path[^1] : new(x, y, facing);
        if (Math.Abs(last.X - mini.X) + Math.Abs(last.Y - mini.Y) > 0.01) path.Add(mini);
        holder = mini;
    }

    /// <summary>Takes the leash off. The dog goes back to its place.</summary>
    public void Release()
    {
        if (!leashed) return;
        leashed = trotting = false;
        next = at;
        path = OfficeLayout.Route(new(x, y, facing), at.Floor).Skip(1).ToList();
    }

    private void Follow(double seconds)
    {
        double length = 0, px = x, py = y;
        foreach (var p in path) { length += Math.Abs(p.X - px) + Math.Abs(p.Y - py); (px, py) = (p.X, p.Y); }
        trotting = length > LeashLength + 0.5;
        if (trotting) Walk(Math.Min(seconds * RunSpeed, length - LeashLength));
    }

    /// <summary>Somebody comes in: a dog that is awake runs to the door and barks.</summary>
    public void Greet(OfficeView view)
    {
        if (kind != AnimalKind.Dog || !Settled || asleep || z > 0) return;
        Leave(new(view.FlipY ? new(154, 58, Facing.PlusY) : new(26, 58, Facing.PlusY)));
        greeting = true;
    }

    private bool greeting;

    /// <summary>Sits, and every few seconds does something else.</summary>
    private void Amuse()
    {
        if (kind != AnimalKind.Dog || asleep || time < actUntil) return;
        if (act == AnimalPose.Sit)
        {
            (act, double seconds) = Tricks[random.Next(Tricks.Length)];
            actUntil = time + seconds;
            Stay(seconds);
        }
        else (act, actUntil) = (AnimalPose.Sit, time + 3 + random.Next(5));
    }

    /// <summary>The ball while it is in the air or on the floor.</summary>
    private Spot? Ball(out double height)
    {
        height = 0;
        if (toss is not { } t || carries) return null;
        // The throwing hand is up beside the head, on the side of the dog.
        double fly = Math.Clamp((time - t.Start - WindUp) / Flight, 0, 1), hx = t.From.X + 4, hy = t.From.Y - 4;
        height = 25 * (1 - fly) + 60 * fly * (1 - fly);
        return new(hx + (t.To.X - hx) * fly, hy + (t.To.Y - hy) * fly, Facing.PlusX);
    }
}
