namespace AgentDesk.Art;

public enum AnimalKind { Cat, Dog }

public enum AnimalPose { Sit, Walk, Leap, Sleep }

/// <param name="Z">Height above the floor.</param>
public sealed record Animal(AnimalKind Kind, double X, double Y, double Z, Facing Facing, AnimalPose Pose)
{
    /// <summary>Hearts rise from it.</summary>
    public bool Happy { get; init; }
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

    // B/b patches, w white, e eye, n nose, r collar.
    private static readonly string[] DogSit =
    [
        "....BBwwbb..",
        "...BBBwwbbb.",
        "..BBBBwwbbbb",
        "..bbBewwebbb",
        "..bb.wwww.bb",
        "..bb.wnnw.bb",
        "..b..wwww..b",
        "....rrrrrr..",
        "...BBwwwww..",
        "..BBBwwwww..",
        "..BBBwwwww..",
        "..bbbwwwww..",
        "..bbbwwbww..",
        "..bbwwwbwww.",
    ];

    private static readonly string[] DogWalk =
    [
        "..........BBBw...",
        ".........BBBwww..",
        ".........bbewwwn.",
        ".........bb.wwwww",
        "...BBBBBBbrrwww..",
        "..BBBBwwwwrrw....",
        "..BBBwwwwwwww....",
        "..bbwwwwwwwww....",
        "..bbwwwwwwww.....",
    ];

    private static readonly string[] DogSleep =
    [
        "...........BBw...",
        "....BBBBB.BBBww..",
        "..BBBBBBBrbb--ww.",
        ".BBBBwwwwrbbwwwwn",
        ".bbbwwwwwwbbwwww.",
        "bbbwwwwwwwwwwww..",
        ".bwwwwwwwwwwwwww.",
    ];

    private void DrawAnimal(Animal it, int tick)
    {
        Array.Clear(sprite);
        var f = Turn(it.Facing);
        bool mirror = f is Facing.PlusY or Facing.MinusX;
        bool dog = it.Kind == AnimalKind.Dog;
        var map = it.Pose switch { AnimalPose.Sit => dog ? DogSit : CatSit, AnimalPose.Sleep => dog ? DogSleep : CatSleep, _ => dog ? DogWalk : CatWalk };
        int legs = it.Pose is AnimalPose.Walk or AnimalPose.Leap ? 3 : 0, x0 = Mid - 7, top = Foot - legs - map.Length;
        bool blink = tick % 37 == 0 || it.Happy && it.Pose == AnimalPose.Sit;
        uint coat = dog ? 0xFF8A5230 : 0xFF3A374F, light = dog ? 0xFFA9683E : 0xFF56526F;
        const uint white = 0xFFF7F3F8, pink = 0xFFF09AA6;
        for (int y = 0; y < map.Length; y++)
            for (int x = 0; x < map[y].Length; x++)
                Dot(x0 + x, top + y, map[y][x] switch
                {
                    'k' or 'b' => coat, 'K' or 'B' => light, 'n' => Ink, 'r' => Red, 'w' => white, 'p' => pink, '-' => dog ? Ink : 0xFF9A96B8,
                    'e' => dog ? blink ? coat : Ink : blink ? Ink : 0xFFFFD84A, _ => 0u,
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
            if (it.Pose == AnimalPose.Sleep) { Fill(x0 + 1, Foot - 1, 7 + (tick / 12 & 1), 1, light); return; }
            if (it.Pose == AnimalPose.Sit)
            {
                Fill(x0, Foot - 3 - wag, 2, 2, coat);
                Fill(x0 - 1 - wag, Foot - 5 - wag, 2, 2, white);
                if (it.Happy || tick / 30 % 3 == 1) Fill(x0 + 7, top + 6, 2, 2 + (tick / 2 & 1), pink);
                return;
            }
            Fill(x0 + 1, top + 3, 2, 3, coat);
            Fill(x0 - (tick / 2 & 1), top + 1, 2, 2, white);
            foreach (int x in (tick & 3) switch { 0 => new[] { 2, 6, 9, 12 }, 2 => [3, 4, 10, 11], _ => [2, 4, 9, 11] }) Fill(x0 + x, Foot - 3, 1, 3, white);
        }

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
        if (it.Pose == AnimalPose.Sleep && !it.Happy) DrawSnooze(sx + (mirror ? -8 : dog ? 5 : 2), row - (dog ? 11 : 9), near, tick);
        if (it.Happy) Hearts(sx + (mirror ? -4 : 4), row - 15, near + 60, tick);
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
