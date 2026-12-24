namespace AgentDesk.Art;

public enum CatPose { Sit, Walk, Leap, Sleep }

/// <param name="Z">Height above the floor.</param>
public sealed record Cat(double X, double Y, double Z, Facing Facing, CatPose Pose)
{
    /// <summary>Hearts rise from the cat.</summary>
    public bool Happy { get; init; }
}

// The office cat. All maps look to the viewer's right.
public sealed partial class OfficeArt
{
    private const byte CatHit = 254;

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

    private void DrawCat(Cat cat, int tick)
    {
        Array.Clear(sprite);
        var f = Turn(cat.Facing);
        bool mirror = f is Facing.PlusY or Facing.MinusX;
        var map = cat.Pose switch { CatPose.Sit => CatSit, CatPose.Sleep => CatSleep, _ => CatWalk };
        int legs = cat.Pose is CatPose.Walk or CatPose.Leap ? 3 : 0, x0 = Mid - 7, top = Foot - legs - map.Length;
        bool blink = tick % 37 == 0 || cat.Happy && cat.Pose == CatPose.Sit;
        const uint coat = 0xFF3A374F, light = 0xFF56526F, white = 0xFFF7F3F8, pink = 0xFFF09AA6;
        for (int y = 0; y < map.Length; y++)
            for (int x = 0; x < map[y].Length; x++)
                Dot(x0 + x, top + y, map[y][x] switch
                {
                    'k' => coat, 'K' => light, 'w' => white, 'p' => pink, '-' => 0xFF9A96B8,
                    'e' => blink ? Ink : 0xFFFFD84A, _ => 0u,
                });

        if (cat.Pose == CatPose.Sit)
        {
            // The tip of the tail flicks now and then.
            int flick = tick / 3 % 9 is 0 or 2 ? 1 : 0;
            Fill(x0, Foot - 2, 3, 2, coat);
            Fill(x0 - 1, Foot - 5, 2, 4, coat);
            Fill(x0 - 1 - flick, Foot - 7, 2, 2, white);
        }
        else if (cat.Pose == CatPose.Sleep) Fill(x0 + 1, Foot - 1, 8 + (tick / 12 & 1), 1, light);
        else
        {
            Fill(x0 + 2, top + 1, 2, 5, coat);
            Fill(x0 + 1, top - 1 + (tick / 2 & 1), 2, 2, white);
            int[] feet = cat.Pose == CatPose.Leap ? [1, 3, 12, 14] : (tick & 3) switch { 0 => [3, 6, 10, 13], 2 => [4, 5, 11, 12], _ => [3, 5, 10, 12] };
            foreach (int x in feet) { Fill(x0 + x, Foot - 3, 1, 2, coat); Dot(x0 + x, Foot - 1, white); }
        }

        var (wx, wy) = Turn(cat.X, cat.Y);
        int sx = (int)Math.Round(OriginX + wx - wy), ground = (int)Math.Round(OriginY + (wx + wy) / 2), row = ground - (int)Math.Round(cat.Z);
        float near = (float)(wx + wy + cat.Z) + 5;
        if (cat.Z == 0) MiniShadow(sx, ground, (float)(wx + wy));
        hitId = CatHit;
        for (int y = 0; y < SpriteH; y++)
            for (int x = 0; x < SpriteW; x++)
            {
                uint c = sprite[y * SpriteW + x];
                if (c == 0 && (Solid(x - 1, y) || Solid(x + 1, y) || Solid(x, y - 1) || Solid(x, y + 1))) c = Ink;
                if (c != 0) Plot(sx + (mirror ? Mid - x : x - Mid), row + y - Foot, near + Foot - y, c);
            }
        hitId = 0;
        if (cat.Pose == CatPose.Sleep && !cat.Happy) DrawSnooze(sx + (mirror ? -8 : 2), row - 9, near, tick);
        if (cat.Happy) Hearts(sx + (mirror ? -4 : 4), row - 15, near + 60, tick);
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

    /// <summary>True when the last frame shows the cat at this canvas pixel.</summary>
    public bool HitsCat(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && hit[y * Width + x] == CatHit;
}
