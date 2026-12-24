namespace AgentDesk.Art;

// Dancing, juggling, music and the games two minis play together.
public sealed partial class OfficeArt
{
    /// <summary>Length of one round of rock, paper, scissors in ticks, and when the hands are shown.</summary>
    public const int DuelRound = 24, DuelShow = 12;
    /// <summary>Ticks for the ball to go over and come back.</summary>
    public const int BallRound = 24;

    private const uint Metal = 0xFF9FB4C8;

    /// <summary>Arms of the lively poses, on the sprite. The arm on the sprite's right is the one towards a partner.</summary>
    private void PlayArms(Mini m, int body, int tick, uint cloth, uint shade, uint deep, uint skin)
    {
        void Down(int x, uint c) { Fill(x, body + 1, 2, 7, c); Fill(x, body + 8, 2, 2, skin); }
        void Up(int x, uint c) { Fill(x, body - 6, 2, 9, c); Fill(x, body - 8, 2, 2, skin); }
        switch (m.Pose)
        {
            case MiniPose.Dance:
                bool left = (tick / 3 & 1) == 0;
                if (left) { Up(Mid - 8, cloth); Down(Mid + 6, shade); } else { Down(Mid - 7, cloth); Up(Mid + 7, shade); }
                break;
            case MiniPose.Juggle:
                int toss = tick / 3 & 1;
                Fill(Mid - 7, body + 1, 2, 5, cloth); Fill(Mid - 9, body + 4 + toss, 3, 2, skin);
                Fill(Mid + 6, body + 1, 2, 5, shade); Fill(Mid + 7, body + 5 - toss, 3, 2, skin);
                break;
            case MiniPose.Water when WaterHigh(m):
                Down(Mid - 7, cloth);
                Fill(Mid + 5, body, 3, 3, deep);
                Fill(Mid + 6, body - 3, 2, 4, shade);
                Fill(Mid + 7, body - 5, 2, 3, skin);
                break;
            case MiniPose.Duel or MiniPose.Ball or MiniPose.Water:
                Down(Mid - 7, cloth);
                int shake = m.Pose == MiniPose.Duel && m.Beat % DuelRound < DuelShow ? m.Beat / 2 & 1 : 0;
                Fill(Mid + 5, body + 3 + shake, 5, 3, shade);
                Fill(Mid + 10, body + 2 + shake, 3, 4, skin);
                break;
            case MiniPose.HighFive:
                Down(Mid - 7, cloth);
                bool clap = m.Beat >= 3;
                Fill(Mid + 5, body, 3, 3, deep);
                Fill(Mid + 6, body - 3, 3, 4, shade);
                Fill(Mid + 8, body - 6, 3, 4, shade);
                if (clap) Fill(Mid + 10, body - 8, 3, 3, shade);
                Fill(clap ? Mid + 12 : Mid + 9, clap ? body - 11 : body - 9, 2, 4, skin);
                break;
            case MiniPose.Treat:
            case MiniPose.Throw when m.Beat < 5:
                Down(Mid - 7, cloth);
                Up(Mid + 7, shade);
                break;
            case MiniPose.Throw:
                Down(Mid - 7, cloth);
                Fill(Mid + 5, body + 1, 5, 3, shade);
                Fill(Mid + 10, body, 3, 3, skin);
                break;
            case MiniPose.Pet:
                Down(Mid - 7, cloth);
                Fill(Mid + 5, body + 2, 4, 3, shade);
                Fill(Mid + 8 + (tick / 4 & 1), body + 3, 3, 2, skin);
                break;
        }
    }

    private bool WaterHigh(Mini m) => Turn(m.Facing) is Facing.MinusX or Facing.MinusY;

    private void Headphones(int top, uint tint)
    {
        if (ambience.Season != Season.Winter) { Fill(Mid - 4, top - 2, 9, 1, tint); Fill(Mid - 6, top - 1, 13, 1, tint); }
        Fill(Mid - 8, top + 5, 2, 5, tint);
        Fill(Mid + 7, top + 5, 2, 5, tint);
    }

    /// <summary>Drawn over the finished mini, like <see cref="DrawProps"/>. Positive x is the way the mini looks.</summary>
    private void PlayProps(Mini m, int cx, int chest, float near, bool mirror, int tick)
    {
        void Put(int x, int y, uint c, float up = 0) => Plot(cx + (mirror ? -x : x), chest + y, near + 20 + up, c);
        void Round(int x, int y, int r, Func<int, int, uint> paint)
        {
            for (int dy = -r - 1; dy <= r + 1; dy++)
                for (int dx = -r - 1; dx <= r + 1; dx++)
                {
                    int q = dx * dx + dy * dy;
                    if (q <= (r + 1) * (r + 1) + 1) Put(x + dx, y + dy, q > r * r + 1 ? Ink : paint(dx, dy), 30);
                }
        }
        uint tint = Palette.Of(m.Agent).Accent, skin = Palette.Of(m.Agent).Skin;
        switch (m.Pose)
        {
            case MiniPose.Dance: Notes(cx, chest - 8, near + 60, tick, tint); break;
            case MiniPose.Juggle:
                uint[] balls = [0xFFFF6F61, 0xFFFFD23F, 0xFF4FD18B];
                for (int i = 0; i < 3; i++)
                {
                    int at = tick + i * 6;
                    double t = at % 9 / 9.0;
                    int x = (int)Math.Round(((at / 9 & 1) == 0 ? 1 : -1) * (-9 + 18 * t)), y = (int)Math.Round(3 - 60 * t * (1 - t));
                    Round(x, y, 1, (_, _) => balls[i]);
                }
                break;
            case MiniPose.Guitar:
                for (int y = -4; y <= 4; y++)
                    for (int x = -5; x <= 5; x++)
                    {
                        // Two lobes with a waist between them.
                        double a = (x + 2) * (x + 2) / 9.0 + y * y / 16.0, b = (x - 3) * (x - 3) / 5.0 + y * y / 9.0;
                        if (Math.Min(a, b) > 1.35) continue;
                        Put(x + 1, y + 6, Math.Min(a, b) > .8 ? 0xFF6B3A1E : x is -1 or 0 && y is >= -1 and <= 1 ? Ink : 0xFFE29A4E);
                    }
                for (int i = 0; i < 8; i++)
                {
                    int y = 5 - i / 2;
                    Put(6 + i, y - 1, Ink); Put(6 + i, y, 0xFF8A5A36); Put(6 + i, y + 1, 0xFF8A5A36); Put(6 + i, y + 2, Ink);
                }
                for (int i = 0; i < 9; i++) Put(14 + i % 3, i / 3, 0xFF4A2A18);
                int fret = tick / 6 % 3, strum = tick / 2 & 1;
                Put(8 + fret, 3, skin); Put(9 + fret, 3, skin); Put(8 + fret, 4, skin); Put(9 + fret, 4, skin);
                for (int i = 0; i < 6; i++) Put(-1 + i % 3, 5 + strum * 2 + i / 3, skin);
                Notes(cx, chest - 8, near + 60, tick, tint);
                break;
            case MiniPose.Water:
                // Seen from behind, the plant is further back and so higher up in the picture.
                int px = WaterHigh(m) ? -3 : 0, py = WaterHigh(m) ? -8 : 0;
                bool pour = tick % 40 > 6;
                for (int y = 0; y < 6; y++) for (int x = 0; x < 7; x++) Put(px + 11 + x, py + y + 2, x is 0 or 6 || y is 0 or 5 ? Ink : x == 1 ? 0xFFD3E2EE : Metal, 30);
                for (int i = 0; i < 4; i++) { Put(px + 18 + i, py + 4 - i + (pour ? i : 0), Metal, 30); Put(px + 18 + i, py + 5 - i + (pour ? i : 0), Ink, 30); }
                if (pour)
                    for (int i = 0; i < 4; i++)
                    {
                        int fall = (tick + i * 2) % 8;
                        Put(px + 21 + i % 2 + fall / 4, py + 5 + fall, 0xFF6FB7FF, 30);
                        Put(px + 21 + i % 2 + fall / 4, py + 6 + fall, 0xFFA9D8FF, 30);
                    }
                break;
            case MiniPose.Treat:
                // A biscuit in the shape of a bone, held up high.
                for (int y = -1; y <= 3; y++) for (int x = -1; x <= 5; x++) if (!(x is -1 or 5 && y is -1 or 3)) Put(5 + x, y - 13, Ink, 28);
                for (int x = 0; x < 5; x++) { Put(5 + x, -12, 0xFFE8B06A, 30); if (x != 2) { Put(5 + x, -13, 0xFFFFD08A, 30); Put(5 + x, -11, 0xFFC98B45, 30); } }
                break;
            case MiniPose.Duel: if (m.Hand is { } hand) Sign(cx, chest - 30, near + 90, hand); break;
            case MiniPose.Ball when m.Lead:
                {
                    int at = m.Beat % BallRound, half = BallRound / 2;
                    double t = at < half ? at / (double)half : 2 - at / (double)half;
                    int x = (int)Math.Round(9 + 10 * t), y = (int)Math.Round(1 - 52 * t * (1 - t));
                    Round(x, y, 3, (dx, dy) => ((dx + dy + m.Beat) / 2 % 3) switch { 0 => 0xFFFF6F61, 1 or -1 => 0xFFFFFFFF, _ => 0xFF5AB4FF });
                }
                break;
            case MiniPose.HighFive when m.Lead && m.Beat is >= 3 and < 8:
                // Rays around the clap.
                foreach (var (dx, dy) in new[] { (0, -1), (-1, -1), (1, -1), (-1, 0), (1, 0) })
                    for (int k = 4; k < 7; k++) Put(14 + dx * k, -10 + dy * k, k + m.Beat > 10 ? 0xFFFFF3B0 : 0xFFFFD23F, 60);
                break;
        }
    }

    private void Notes(int cx, int y0, float near, int tick, uint tint)
    {
        string[] note = ["..xx", "..x.", "..x.", "xxx.", "xxx."];
        for (int i = 0; i < 2; i++)
        {
            int age = (tick / 2 + i * 9) % 18, side = i == 0 ? -1 : 1, x = cx + side * (11 + age / 4) - 2, y = y0 - age;
            if (age > 15) continue;
            foreach (bool outline in new[] { true, false })
                for (int r = 0; r < 5; r++)
                    for (int c = 0; c < 4; c++)
                    {
                        if (note[r][view.FlipX ? 3 - c : c] != 'x') continue;
                        if (!outline) { Plot(x + c, y + r, near + 1, i == 0 ? 0xFFFFFFFF : tint); continue; }
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) Plot(x + c + dx, y + r + dy, near, Ink);
                    }
        }
    }

    // g/G stone, w/l paper, s blade, r handle.
    private static readonly string[][] Signs =
    [
        [".........", "...ggg...", "..gGGgg..", ".gGGggggd", ".gGgggggd", ".gggggddd", "..gddddd.", "........."],
        ["..wwwww..", "..wllww..", "..wwwww..", "..wlllw..", "..wwwww..", "..wlllw..", "..wwwww..", "........."],
        [".s.....s.", ".ss...ss.", "..ss.ss..", "...sss...", "..rrsrr..", ".r.r.r.r.", ".rrr.rrr.", "........."],
    ];

    /// <summary>Rock, paper or scissors on a small white card above the head.</summary>
    private void Sign(int cx, int top, float near, int hand)
    {
        for (int y = 0; y < 14; y++)
            for (int x = 0; x < 15; x++)
            {
                int ex = Math.Min(x, 14 - x), ey = Math.Min(y, 13 - y);
                if (ex + ey < 2) continue;
                char c = x is >= 3 and < 12 && y is >= 3 and < 11 ? Signs[hand][y - 3][x - 3] : '.';
                uint paint = ex == 0 || ey == 0 || ex + ey == 2 ? Ink : c switch
                {
                    'g' => 0xFF8D93A8, 'G' => 0xFFB9BFD0, 'd' => 0xFF666B84, 'w' => 0xFFBFDDF7, 'l' => 0xFF5B86B8,
                    's' => 0xFF7C86A0, 'r' => Red, _ => 0xFFFBF8FF,
                };
                Plot(cx + x - 7, top + y, near, paint);
            }
        for (int t = 0; t < 2; t++) for (int s = -1 + t; s <= 1 - t; s++) Plot(cx + s, top + 13 + t, near + 1, 0xFFFBF8FF);
    }
}
