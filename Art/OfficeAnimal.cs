namespace AgentDesk.Art;

public enum AnimalKind { Cat, Dog }

/// <summary>Everything after Sleep is for the dog only.</summary>
public enum AnimalPose { Sit, Walk, Leap, Sleep, Scratch, Roll, Spin, Bow, Chew, Bark, Howl, Beg }

/// <param name="Z">Height above the floor.</param>
public sealed record Animal(AnimalKind Kind, double X, double Y, double Z, Facing Facing, AnimalPose Pose)
{
    /// <summary>Hearts rise from it.</summary>
    public bool Happy { get; init; }
    /// <summary>Has the ball in its mouth.</summary>
    public bool Carries { get; init; }
    /// <summary>The thrown ball, with its height above the floor.</summary>
    public (double X, double Y, double Z)? Ball { get; init; }
    /// <summary>Where the mini stands who holds the leash.</summary>
    public (double X, double Y)? Leash { get; init; }
}

// The office cat and dog. All maps look to the viewer's right.
public sealed partial class OfficeArt
{
    private const byte AnimalHit = 254;

    // k/K coat, w white, e eye, p nose and ears.
    private static readonly string[] CatSit =
    [
        "....k....k..",
        "....kp..pk..",
        "....KKKKkk..",
        "...KKKkkkkk.",
        "...Kkekkekk.",
        "...kkkwpwkk.",
        "....kkwwwk..",
        "...KKkwwkk..",
        "..KKkkwwwk..",
        "..KkkkkwwK..",
        "..kkkkkwkK..",
        "..kkkkkwkk..",
        "..kkkwwkww..",
    ];

    private static readonly string[] CatWalk =
    [
        "...........k...k",
        "...........kp.pk",
        "...........KKKkk",
        "..........KKkkkk",
        "....KKKKKKKkekek",
        "...KKKKKKkkkkwpw",
        "...KkkkkkkkkwwwK",
        "...kkkkkkkkkkwk.",
        "...kkkkwwwwkkk..",
    ];

    private static readonly string[] CatSleep =
    [
        "..........k...k.",
        "....KKKKK.kp.pk.",
        "..KKKKKKKKKKKkk.",
        ".KKKkkkkkkkkkkkk",
        ".Kkkkkkkkkk-k-kk",
        "kkkkkkkkkkkkwpwk",
        "kkkkkkkkkkkkwwk.",
        ".kkwwwwwkkkkkk..",
    ];

    // A black shepherd: k/K coat, i inner ear, o/O eye, w white, n nose, r/R bandana.
    private static readonly string[] DogSit =
    [
        "..k......k....",
        "..kk....kk....",
        "..Kik..kik....",
        "..Kik..kik....",
        "..Kiikkkiik...",
        "..KKKKkkkkk...",
        "..KKkkkkkkk...",
        "..KkoOkkkoOk..",
        "..kkkkkkwkkk..",
        "..kkkkkkkwkkk.",
        "...kkkkkkwwnn.",
        "....kkkkkwwww.",
        "....rRrrRrr...",
        "...KKkrRrwk...",
        "..KKkkkrwwk...",
        "..KKkkkwwwk...",
        "..KKkkkkwwk...",
        "..Kkkkkkwkk...",
        "..kkkkkkkkk...",
        "..kkkkwwkww...",
    ];

    private static readonly string[] DogWalk =
    [
        "............k..k....",
        "............kk.kk...",
        "............Kikkk...",
        "............Kikkk...",
        "............KKkkkk..",
        "............KkkoOk..",
        "............kkkkkwnn",
        "...KKKKKKKKKrkkkkkkk",
        "..KKKKkkkkkkRrkwww..",
        "..KKkkkkkkkkkrRw....",
        "..Kkkkkkkkkkkkww....",
        "..kkkkkkkkkkkkw.....",
        "..kkk..kkkkkkk......",
    ];

    private static readonly string[] DogSleep =
    [
        "............k..k...",
        "............kk.kk..",
        "....KKKKKK..Kikkk..",
        "..KKKKKKKKK.Kikkkk.",
        ".KKKkkkkkkkKKkkkkk.",
        ".KKkkkkkkkkrkk--kkk",
        ".KkkkkkkkkkRrkkkwnn",
        "kkkkkkkkkkkrkkkkwww",
        "kkkkkkkwwkkkkkwwk..",
    ];

    private static readonly string[] DogHowl =
    [
        "..........nn..",
        "........kkwn..",
        "..kk...kkkww..",
        "..kikkkkkkw...",
        "...kiikoOww...",
        "...KKkkkkw....",
        "....KKkkkw....",
        "....rRrrRr....",
        "...KKkrRrwk...",
        "..KKkkkrwwk...",
        "..KKkkkwwwk...",
        "..KKkkkkwwk...",
        "..Kkkkkkwkk...",
        "..kkkkkkkkk...",
        "..kkkkwwkww...",
    ];

    private static readonly string[] DogRoll =
    [
        "....kkwwwwwwkkk.....",
        "..kkkkwwwwwwwkrkkk..",
        ".kkkkkkkwwwwkkRkkkwn",
        ".KkkkkkkkkkkkkrkoOww",
        ".KKkkkkkkkkkkkKkkkk.",
        "..KKKKKKKKKKK.kik.k.",
    ];

    private static readonly string[] DogBow =
    [
        "..KKKKk.............",
        ".KKkkkkkk...........",
        ".KkkkkkkkkkK.k..k...",
        ".kkkkkkkkkkkkkk.kk..",
        ".kkkkkkkkkkkkKikkk..",
        ".kkk.kkkkkkkkKikkkk.",
        ".kkk...kkkkkkKkkoOk.",
        ".kkk.....kkkkrkkkwnn",
        ".kkk......kkkRrkkkkw",
        ".www........kkkkwww.",
        "..............kkkkww",
    ];

    private void DrawAnimal(Animal it, int tick)
    {
        Array.Clear(sprite);
        var f = Turn(it.Facing);
        bool mirror = f is Facing.PlusY or Facing.MinusX;
        bool dog = it.Kind == AnimalKind.Dog;
        // Chasing its tail, the dog keeps turning round.
        if (it.Pose == AnimalPose.Spin) mirror ^= (tick / 2 & 1) == 0;
        bool sits = it.Pose is AnimalPose.Sit or AnimalPose.Scratch or AnimalPose.Bark or AnimalPose.Howl or AnimalPose.Beg;
        var map = it.Pose switch
        {
            AnimalPose.Howl => DogHowl, AnimalPose.Roll => DogRoll, AnimalPose.Bow => DogBow,
            AnimalPose.Sleep or AnimalPose.Chew => dog ? DogSleep : CatSleep,
            _ => sits ? dog ? DogSit : CatSit : dog ? DogWalk : CatWalk,
        };
        int legs = it.Pose is AnimalPose.Walk or AnimalPose.Leap or AnimalPose.Spin ? dog ? 5 : 3 : it.Pose == AnimalPose.Beg ? 3 + (tick / 3 & 1) : 0, x0 = Mid - (dog && !sits ? 9 : 7), top = Foot - legs - map.Length;
        bool blink = tick % 37 == 0 || it.Happy && it.Pose is AnimalPose.Sit or AnimalPose.Roll || it.Pose is AnimalPose.Scratch or AnimalPose.Howl;
        uint coat = dog ? 0xFF2D2B35 : 0xFF3A374F, light = dog ? 0xFF4D4957 : 0xFF56526F;
        const uint white = 0xFFF7F3F8, pink = 0xFFF09AA6;
        for (int y = 0; y < map.Length; y++)
            for (int x = 0; x < map[y].Length; x++)
                Dot(x0 + x, top + y, map[y][x] switch
                {
                    'k' => coat, 'K' => light, 'i' => 0xFF9A6A5E, 'n' => 0xFF0E0D14, 'r' => 0xFFE0523E, 'R' => 0xFFFFB45C,
                    'o' => blink ? coat : 0xFFC97A2E, 'O' => blink ? coat : 0xFFF5BE6A, 'w' => white, 'p' => pink, '-' => it.Pose == AnimalPose.Chew ? 0xFFF5BE6A : dog ? 0xFF8D8796 : 0xFF9A96B8,
                    'e' => blink ? Ink : 0xFFFFD84A, _ => 0u,
                });

        if (dog) DogParts();
        else if (it.Pose == AnimalPose.Sit)
        {
            // The tip of the tail flicks now and then.
            int flick = tick / 3 % 9 is 0 or 2 ? 1 : 0;
            Fill(x0, Foot - 2, 3, 2, coat);
            Fill(x0 - 1, Foot - 5, 2, 4, coat);
            Fill(x0 - 1 - flick, Foot - 7, 2, 2, white);
        }
        else if (it.Pose == AnimalPose.Sleep) Fill(x0 + 1, Foot - 1, 8 + (tick / 12 & 1), 1, light);
        else
        {
            Fill(x0 + 2, top + 1, 2, 5, coat);
            Fill(x0 + 1, top - 1 + (tick / 2 & 1), 2, 2, white);
            int[] feet = it.Pose == AnimalPose.Leap ? [1, 3, 12, 14] : (tick & 3) switch { 0 => [3, 6, 10, 13], 2 => [4, 5, 11, 12], _ => [3, 5, 10, 12] };
            foreach (int x in feet) { Fill(x0 + x, Foot - 3, 1, 2, coat); Dot(x0 + x, Foot - 1, white); }
        }

        void DogParts()
        {
            // The tail wags in bursts, and all the time while somebody strokes the dog.
            int wag = it.Happy ? tick & 1 : tick / 24 % 3 == 0 ? tick / 2 & 1 : 0;
            if (it.Pose == AnimalPose.Sleep) { Fill(x0 + 1, Foot - 1, 6 + (tick / 12 & 1), 1, light); return; }
            if (it.Pose == AnimalPose.Chew)
            {
                // The bone moves with the jaw.
                int gnaw = tick / 2 & 1;
                Fill(x0 + 14, Foot - 2 + gnaw, 7, 1, white);
                Fill(x0 + 13, Foot - 3 + gnaw, 2, 3, white);
                Fill(x0 + 20, Foot - 3 + gnaw, 2, 3, white);
                Fill(x0 - 1, Foot - 3 - gnaw, 3, 2, light);
                return;
            }
            if (it.Pose == AnimalPose.Roll)
            {
                // Four paws in the air.
                int kick = tick / 2 & 1;
                foreach (var (x, up) in new[] { (4, 4 + kick), (7, 5 - kick), (11, 5 - kick), (14, 3 + kick) })
                {
                    Fill(x0 + x, top - up + 1, 2, up, coat);
                    Fill(x0 + x, top - up, 2, 1, white);
                }
                Fill(x0 - 1 - kick, Foot - 2, 3, 2, light);
                return;
            }
            if (it.Pose == AnimalPose.Bow)
            {
                // The tail stands up and wags.
                int up = tick & 1;
                Fill(x0 + 1 - up, top - 5, 2, 6, coat);
                Fill(x0 + 1 - up * 2, top - 7, 2, 2, light);
                return;
            }
            if (it.Pose == AnimalPose.Beg)
            {
                Fill(x0 + 3, Foot - legs, 8, legs, coat);
                Fill(x0 + 4, Foot - 1, 3, 1, white); Fill(x0 + 8, Foot - 1, 3, 1, white);
                // Front paws together.
                Fill(x0 + 9, top + 14 + (tick / 2 & 1), 4, 2, light);
                Fill(x0 + 12, top + 14 + (tick / 2 & 1), 2, 2, white);
            }
            if (it.Pose == AnimalPose.Scratch)
            {
                int beat = tick & 1;
                Fill(x0 + 1, Foot - 8, 2, 6, light);
                Fill(x0 + beat, Foot - 12, 2, 5, light);
                Fill(x0 + 1 + beat, Foot - 14, 2, 2, white);
            }
            if (it.Pose == AnimalPose.Bark && (tick / 3 & 1) == 0) Fill(x0 + 10, top + 12, 3, 2, 0xFFC8434F);
            if (sits)
            {
                // The long tail lies on the floor and sweeps up at the end.
                Fill(x0 - 1, Foot - 2, 4, 2, coat);
                Fill(x0 - 3, Foot - 3 - wag, 3, 2, coat);
                Fill(x0 - 4, Foot - 5 - wag * 2, 2, 3, light);
                if (it.Pose == AnimalPose.Sit && (it.Happy || tick / 30 % 3 == 1)) Fill(x0 + 9, top + 12, 2, 1 + (tick / 2 & 1), pink);
                return;
            }
            Fill(x0 + 1, top + 8, 2, 3, coat);
            Fill(x0 - 1 - (tick / 2 & 1), top + 10, 3, 2, coat);
            Fill(x0 - 2 - (tick / 2 & 1), top + 11, 2, 3, light);
            foreach (int x in (tick & 3) switch { 0 => new[] { 1, 5, 10, 14 }, 2 => [3, 4, 11, 12], _ => [2, 4, 10, 12] })
            {
                Fill(x0 + x, Foot - 5, 2, 4, coat);
                Fill(x0 + x, Foot - 1, 2, 1, white);
            }
        }

        if (it.Carries) { Fill(x0 + 17, top + 7, 3, 3, Tennis); Dot(x0 + 18, top + 7, 0xFFF4FFB8); }

        var (wx, wy) = Turn(it.X, it.Y);
        int sx = (int)Math.Round(OriginX + wx - wy), ground = (int)Math.Round(OriginY + (wx + wy) / 2), row = ground - (int)Math.Round(it.Z);
        float near = (float)(wx + wy + it.Z) + 5;
        if (it.Z == 0) MiniShadow(sx, ground, (float)(wx + wy));
        hitId = AnimalHit;
        for (int y = 0; y < SpriteH; y++)
            for (int x = 0; x < SpriteW; x++)
            {
                uint c = sprite[y * SpriteW + x];
                if (c == 0 && (Solid(x - 1, y) || Solid(x + 1, y) || Solid(x, y - 1) || Solid(x, y + 1))) c = Ink;
                if (c != 0) Plot(sx + (mirror ? Mid - x : x - Mid), row + y - Foot, near + Foot - y, c);
            }
        hitId = 0;
        if (it.Pose == AnimalPose.Sleep && !it.Happy) DrawSnooze(sx + (mirror ? -8 : dog ? 7 : 2), row - (dog ? 13 : 9), near, tick);
        if (it.Pose == AnimalPose.Howl) Notes(sx, row - 16, near + 60, tick, 0xFFFFB45C);
        if (it.Pose == AnimalPose.Bark && (tick / 3 & 1) == 0) Woof(sx + (mirror ? -13 : 13), row - 22, near + 60);
        if (it.Leash is { } holder) Leash(sx + (mirror ? -4 : 4), row - 10, near + 8, holder);
        if (it.Ball is { } ball) TennisBall(ball.X, ball.Y, ball.Z);
        if (it.Happy) Hearts(sx + (mirror ? -4 : 4), row - (dog ? 21 : 15), near + 60, tick);
    }

    private const uint Tennis = 0xFFC6E03A;

    private void Woof(int cx, int y, float near)
    {
        const string text = "woof";
        int w = TinyFont.Measure(text), x0 = cx - w / 2;
        foreach (bool outline in new[] { true, false })
            TinyFont.Draw(text, 0, 0, (px, py) =>
            {
                // Plot mirrors the picture, so the letters are laid out backwards first.
                int x = x0 + (view.FlipX ? w - 1 - px : px);
                if (!outline) { Plot(x, y + py, near + 1, 0xFFFFFFFF); return; }
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) Plot(x + dx, y + py + dy, near, Ink);
            });
    }

    /// <summary>From the collar to the mini's hand, sagging a little.</summary>
    private void Leash(int x0, int y0, float near, (double X, double Y) holder)
    {
        var (hx, hy) = Turn(holder.X, holder.Y);
        int x1 = (int)Math.Round(OriginX + hx - hy), y1 = (int)Math.Round(OriginY + (hx + hy) / 2) - 8;
        // It ends behind the mini, as if held at the far side.
        float far = (float)(hx + hy) - 12;
        int steps = Math.Max(1, Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)) * 2);
        for (int i = 0; i <= steps; i++)
        {
            double t = i / (double)steps;
            Plot((int)Math.Round(x0 + (x1 - x0) * t), (int)Math.Round(y0 + (y1 - y0) * t + 12 * t * (1 - t)), (float)(near + (far - near) * t) + 8, 0xFFE0523E);
        }
    }

    private void TennisBall(double x, double y, double z)
    {
        var (wx, wy) = Turn(x, y);
        int sx = (int)Math.Round(OriginX + wx - wy), ground = (int)Math.Round(OriginY + (wx + wy) / 2), row = ground - 2 - (int)Math.Round(z);
        for (int dx = -2; dx <= 2; dx++)
        {
            int px = view.FlipX ? Width - 1 - sx - dx : sx + dx, i = (ground + 1) * Width + px;
            if (px >= 0 && px < Width && ground + 1 < Height && depth[i] <= wx + wy + 6) color[i] = Shade(color[i], .74);
        }
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int q = dx * dx + dy * dy;
                if (q <= 10) Plot(sx + dx, row + dy, (float)(wx + wy + z) + 14, q > 5 ? Ink : dx + dy == -1 ? 0xFFF4FFB8 : Tennis);
            }
    }

    private void Hearts(int cx, int bottom, float near, int tick)
    {
        string[] heart = [".o.o.", "oxoxo", "oxxxo", ".oxo.", "..o.."];
        for (int i = 0; i < 2; i++)
        {
            int age = (tick + i * 8) % 16, x = cx - 6 + i * 6 + (age / 4 & 1), y = bottom - age / 2 - 4;
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 5; c++)
                    if (heart[r][c] != '.') Plot(x + c, y + r, near + i, heart[r][c] == 'x' ? 0xFFFF6F91 : 0xFF7A2443);
        }
    }

    /// <summary>True when the last frame shows the cat or dog at this canvas pixel.</summary>
    public bool HitsAnimal(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && hit[y * Width + x] == AnimalHit;
}
