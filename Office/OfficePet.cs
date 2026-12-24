using AgentDesk.Art;

namespace AgentDesk.Office;

/// <summary>Moves the office cat or dog. Only the cat climbs onto the coffee table and desks nobody sits at.</summary>
public sealed partial class OfficePet(AnimalKind kind, Random random)
{
    private const double LeapTime = 0.45, SeatTop = 13.5;

    /// <param name="Floor">Where the cat stands before it jumps up, or where it settles when <paramref name="Up"/> is null.</param>
    /// <param name="Desk">Whose desk it is.</param>
    private sealed record Place(Spot Floor, Spot? Up = null, double Z = 0, AgentKind? Desk = null);

    private static readonly Place[] Places =
    [
        new(new(120, 84, Facing.PlusX)), new(new(46, 80, Facing.PlusX)), new(new(92, 112, Facing.PlusY)), new(new(166, 58, Facing.PlusY)),
        new(new(60, 109, Facing.MinusX), new(45, 109, Facing.PlusX), 9),
        .. Enum.GetValues<AgentKind>().Select(a => OfficeLayout.Seat(a).X).Select((x, i) =>
            new Place(new(x - 1, 48, Facing.MinusY), new(x - 1, 19, i == 1 ? Facing.PlusY : Facing.PlusX), SeatTop, (AgentKind)i)),
    ];

    private static readonly Place[] DogPlaces = [.. Places.Take(4), new(new(26, 58, Facing.PlusY)), new(new(132, 70, Facing.PlusX))];

    private Place[] Mine => kind == AnimalKind.Dog ? DogPlaces : Places;
    private double Speed => kind == AnimalKind.Dog ? 34 : 26;

    public AnimalKind Kind => kind;

    private Place at = Places[2];
    private Place? next;
    private List<Spot> path = [];
    private (Spot From, double Z0, Spot To, double Z1, double Start)? leap;
    private double x = Places[2].Floor.X, y = Places[2].Floor.Y, z, time, until = 12, happyUntil;
    private Facing facing = Places[2].Floor.Facing;
    private bool asleep;

    private bool Settled => Free && next is null && leap is null && path.Count == 0;

    /// <summary>Where a mini kneels to stroke the animal, or null while it is walking or out of reach.</summary>
    public Spot? Beside(OfficeView view) => Settled && at.Up is null && at.Floor.Y != OfficeLayout.AisleY
        ? new(at.Floor.X - 8, at.Floor.Y + 8, view.FlipY ? Facing.PlusY : Facing.PlusX) : null;

    /// <summary>Keeps the animal where it is for a while, because somebody is on the way to it.</summary>
    public void Stay(double seconds) => until = Math.Max(until, time + seconds);

    /// <summary>Hearts, for a stroke or a click.</summary>
    public void Purr(double seconds = 3) => happyUntil = Math.Max(happyUntil, time + seconds);

    /// <param name="taken">Whether an agent wants its desk.</param>
    /// <param name="free">Whether no mini stands in front of a spot.</param>
    public void Advance(double seconds, OfficeView view, Func<AgentKind, bool> taken, Func<Spot, bool> free)
    {
        time += seconds;
        if (leap is { } l)
        {
            double t = Math.Min(1, (time - l.Start) / LeapTime);
            (x, y) = (l.From.X + (l.To.X - l.From.X) * t, l.From.Y + (l.To.Y - l.From.Y) * t);
            z = l.Z0 + (l.Z1 - l.Z0) * t + 32 * t * (1 - t);
            facing = OfficeLayout.Heading(l.To.X - l.From.X, l.To.Y - l.From.Y);
            if (t < 1) return;
            (leap, z) = (null, l.Z1);
            if (next is null) Settle();
            else path = OfficeLayout.Route(new(x, y, facing), next.Floor).Skip(1).ToList();
            return;
        }
        if (toss is { } t2) { PlayFetch(t2, seconds); return; }
        if (leashed) { Follow(seconds); return; }
        // Back to work: the cat gives up the desk at once, and turns round on the way there.
        bool shooed = (next ?? at).Desk is { } desk && taken(desk);
        if (path.Count > 0)
        {
            if (shooed) { Leave(Pick()); return; }
            Walk(seconds * (greeting ? RunSpeed : Speed));
            if (path.Count > 0) return;
        }
        if (next is not null)
        {
            (at, next) = (next, null);
            if (at.Up is { } up && !shooed) leap = (new(x, y, facing), 0, up, at.Z, time);
            else Settle();
            return;
        }
        if (shooed || time >= until) Leave(Pick());
        else Amuse();

        // The screens are turned to the wall when the furniture is, and would hide the cat.
        Place Pick()
        {
            var good = Mine.Where(p => p != at && p != next && (p.Desk is { } d ? !view.FlipY && !taken(d) : free(p.Up ?? p.Floor))).ToList();
            return good.Count > 0 ? good[random.Next(good.Count)] : Places[random.Next(4)];
        }
    }

    private void Leave(Place to)
    {
        next = to;
        path = [];
        if (z > 0) leap = (new(x, y, facing), z, at.Floor, 0, time);
        else path = OfficeLayout.Route(new(x, y, facing), to.Floor).Skip(1).ToList();
    }

    private void Settle()
    {
        facing = (at.Up is { } up && z > 0 ? up : at.Floor).Facing;
        asleep = !greeting && random.Next(5) < 2;
        (act, actUntil) = greeting ? (AnimalPose.Bark, time + 2.4) : (AnimalPose.Sit, time + 2 + random.Next(5));
        greeting = false;
        until = time + (asleep ? 60 + random.Next(80) : 14 + random.Next(24));
    }

    private void Walk(double left)
    {
        while (left > 0 && path.Count > 0)
        {
            var to = path[0];
            double dx = to.X - x, dy = to.Y - y, far = Math.Abs(dx) + Math.Abs(dy);
            if (far <= left)
            {
                (x, y) = (to.X, to.Y);
                path.RemoveAt(0);
                left -= far;
                continue;
            }
            facing = OfficeLayout.Heading(dx, dy);
            x += Math.Sign(dx) * Math.Min(Math.Abs(dx), left);
            y += Math.Sign(dy) * Math.Min(Math.Abs(dy), left);
            return;
        }
    }

    /// <param name="music">Whether somebody plays the guitar, which makes the dog howl.</param>
    public Animal Look(bool music = false) => new(kind, x, y, z, facing, leap is not null ? AnimalPose.Leap : leashed ? trotting ? AnimalPose.Walk : AnimalPose.Sit : path.Count > 0 ? AnimalPose.Walk
        : asleep ? AnimalPose.Sleep : kind == AnimalKind.Cat ? AnimalPose.Sit
        : music && Free && act is not (AnimalPose.Beg or AnimalPose.Roll) && time % 7 < 4 ? AnimalPose.Howl : act)
    {
        Happy = time < happyUntil,
        Carries = carries,
        Ball = Ball(out double height) is { } b ? (b.X, b.Y, height) : null,
        Leash = leashed ? (holder.X, holder.Y) : null,
    };
}
