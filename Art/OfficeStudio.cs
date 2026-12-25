namespace AgentDesk.Art;

// The writer's desk with its typewriter, the artist's easel, and what those two do there and in their free time.
public sealed partial class OfficeArt
{
    // ---- Writer -------------------------------------------------------------------------------------------

    /// <summary>One page: six typed lines, a moment of thought, the page comes out, a new one goes in.</summary>
    private const int LineTicks = 25, KeyTicks = 21, PageLines = 6, TypeTicks = LineTicks * PageLines, ThinkUntil = TypeTicks + 22, TossUntil = ThinkUntil + 14, PageTicks = TossUntil + 6;
    private const uint Paper = 0xFFFBF7EC, Walnut = 0xFF9C6644, Machine = 0xFF2F7D68;

    private void WritingDesk()
    {
        Shadow(187, 13, 13, 12, false);
        Shadow(187, 37, 8, 8, true);
        Box(175, 4, 0, 177, 6, 11, Shade(Walnut, .7));
        Box(175, 21, 0, 177, 23, 11, Shade(Walnut, .7));
        Box(189, 4, 0, 199, 23, 11, Shade(Walnut, .86));
        PanelY(189, 199, 23, 0, 11, (x, up) => up == 5 ? Shade(Walnut, .6) : up is 2 or 8 && x is > 3 and < 7 ? 0xFFFFD27A : 0);
        Box(174, 3, 11, 200, 25, 13, Walnut);
        // Typewriter: the body at the back, the keys on the writer's side.
        Box(181, 9, 13, 195, 15, 18, Machine);
        PanelY(181, 195, 15, 15, 18, (x, up) => up == 1 && x is > 3 and < 10 ? 0xFFFFE3A0 : 0);
        Box(181, 15, 13, 195, 21, 15, Shade(Machine, .8));
        Top(182, 16, 194, 20, 15, (x, y) => x % 3 == 2 ? 0 : White, .5f);
        // Chair: four legs, a cushion, and a back with two slats on the near side.
        foreach (var (x, y) in new[] { (180, 31), (192, 31), (180, 42), (192, 42) }) Box(x, y, 0, x + 2, y + 2, 5, Shade(Walnut, .7));
        Box(180, 31, 4, 194, 44, 5, Walnut);
        Box(181, 32, 5, 193, 42, 6, Machine);
        // Wastebasket.
        Shadow(208, 31, 4, 4, true);
        Box(205, 28, 0, 211, 34, 7, Steel);
        Top(206, 29, 210, 33, 7.1, (_, _) => 0xFF2B2A40, .3f);
    }

    /// <summary>The back of the writer's chair. It is in front of whoever sits there.</summary>
    private void ChairBack()
    {
        const float before = 14;
        FaceY(180, 194, 44, 5, 16, (x, up) => x is < 2 or > 11 || up is 4 or 5 or 9 or 10 ? up == 10 ? Shade(Walnut, 1.3) : Walnut : 0, before);
        FaceX(43, 44, 194, 5, 16, (_, _) => Shade(Walnut, .7), before);
    }

    /// <summary>Beside the writer: four shelves of books, and a globe on top.</summary>
    private void Bookcase()
    {
        Shadow(211, 6, 9, 8, false);
        Box(203, 1, 0, 219, 9, 38, Walnut);
        uint[] spines = [0xFFE85D75, 0xFFF1EDF3, Machine, 0xFFFFD27A, 0xFF4F9BE8, Orange, Violet, 0xFF6FD8AE];
        PanelY(203, 219, 9, 0, 38, (x, up) =>
        {
            int row = up / 9, at = up % 9;
            if (x is < 2 or > 13 || at < 2 || up > 35) return at == 1 || up == 36 ? Shade(Walnut, 1.15) : Walnut;
            int book = Hash(x / 2, row * 7 + 1);
            // A gap here and there, and books of different heights.
            if (book % 11 == 0 || at - 2 > 3 + book % 3) return Shade(Walnut, .45);
            return at == 4 && x % 2 == 0 ? Shade(spines[book % spines.Length], 1.2) : Shade(spines[book % spines.Length], x % 2 == 0 ? 1 : .82);
        });
        Box(205, 3, 38, 209, 7, 39, Dark);
        Box(204, 2, 39, 210, 8, 45, 0xFF4F9BE8);
        PanelY(204, 210, 8, 39, 45, (x, up) => (x + up * 2) % 5 < 2 ? Leaf : 0);
        for (int i = 0; i < 3; i++) Box(211 + i % 2, 2, 38 + i * 2, 217 + i % 2, 8, 40 + i * 2, spines[i * 2]);
    }

    /// <summary>The moving parts of the typewriter and the pile of finished pages.</summary>
    private void Typewriter(bool writing, int tick)
    {
        int page = tick / PageTicks, at = tick % PageTicks, line = Math.Min(at / LineTicks, PageLines - 1), key = at % LineTicks;
        // The carriage creeps along with every letter and flies back at the end of a line.
        int shift = !writing || at >= TypeTicks ? 0 : key < KeyTicks ? 3 - key * 6 / KeyTicks : -3 + (key - KeyTicks + 1) * 6 / (LineTicks - KeyTicks);
        Box(180 + shift, 10, 18, 196 + shift, 13, 20, Dark);
        Box(179 + shift, 11, 18.5, 180 + shift, 12, 19.5, Steel);
        Box(196 + shift, 11, 18.5, 197 + shift, 12, 19.5, Steel);
        int tall = !writing ? 4 : at < ThinkUntil ? 3 + line * 3 / 2 : at < TossUntil ? 0 : 2;
        if (tall > 0)
        {
            Box(183 + shift, 11, 20, 193 + shift, 12, 20 + tall, Paper);
            PanelY(183 + shift, 193 + shift, 12, 20, 20 + tall, (x, up) => writing && up % 2 == 0 && up < tall - 1 && x is > 0 and < 9 && Hash(up + page, x / 3) % 4 != 0 ? 0xFFB9B4C6 : 0);
        }
        // Every other page is good enough to keep.
        int kept = writing ? (page + (at >= TossUntil && page % 2 == 0 ? 2 : 1)) / 2 % 6 : 2;
        for (int i = 0; i < kept; i++) Box(175 + (i & 1) * .7, 14, 13 + i, 180, 22, 14 + i, i % 2 == 0 ? Paper : Shade(Paper, .93));
        if (!writing) return;
        if (key >= KeyTicks && at < TypeTicks)
        {
            var (sx, sy) = Screen(196, 12, 25);
            Label("ding", sx + 14, sy, 460, 0xFFFFE27A);
        }
        if (page % 2 == 1 && at >= ThinkUntil && at < TossUntil)
        {
            double t = (at - ThinkUntil) / (double)(TossUntil - ThinkUntil - 1), x = 192 + (208 - 192) * t, y = 36 + (31 - 36) * t, z = 20 * (1 - t) + 7 * t + 46 * t * (1 - t);
            var (sx, sy) = Screen(x, y, z);
            var (wx, wy) = (x, y);
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    if (dx * dx + dy * dy is <= 10 and var q) Plot(sx + dx, sy + dy, (float)(wx + wy + z) + 20, q > 5 ? Ink : Hash(dx, dy) % 3 == 0 ? 0xFFCFC9BC : Paper);
        }
    }

    private (int X, int Y) Screen(double x, double y, double z)
    {
        var (wx, wy) = (x, y);
        return ((int)Math.Round(OriginX + wx - wy), (int)Math.Round(OriginY + (wx + wy) / 2 - z));
    }

    // ---- Artist -------------------------------------------------------------------------------------------

    private const int Canvas = 20, StrokesTicks = 162, PictureTicks = StrokesTicks + 40;

    private void Easel()
    {
        Shadow(193, 124, 6, 9, false);
        const uint pine = 0xFFB9824F;
        Box(186, 123, 0, 188, 125, 9, Shade(pine, .7));
        Box(188, 123, 9, 190, 125, 18, Shade(pine, .7));
        Box(190, 123, 18, 192, 125, 28, Shade(pine, .7));
        Box(193, 116, 0, 195, 118, 11, pine);
        Box(193, 130, 0, 195, 132, 11, pine);
        Box(192, 113, 9, 198, 135, 11, pine);
        Box(192, 123, 31, 194, 125, 36, pine);
        Box(192, 114, 11, 195, 134, 31, 0xFFF4EFE4);
        // Paint pots on the floor.
        Box(198, 110, 0, 201, 113, 3, 0xFFE85D75);
        Box(202, 109, 0, 205, 112, 3, 0xFF4F9BE8);
        Box(199, 106, 0, 202, 109, 3, 0xFFFFD23F);
    }

    /// <summary>What is on the easel: a picture in progress, one that is being changed, or a film.</summary>
    private void Picture(MiniPose? pose, int tick)
    {
        int round = tick / PictureTicks, at = tick % PictureTicks;
        PanelX(114, 134, 195, 11, 31, (across, up) =>
        {
            int x = Math.Clamp(view.FlipX ? Canvas - 1 - across : across, 0, Canvas - 1);
            up = Math.Clamp(up, 0, Canvas - 1);
            if (pose == MiniPose.Film) return FilmPixel(x, up, tick);
            if (x is 0 or Canvas - 1 || up is 0 or Canvas - 1) return 0xFFFFFFFF;
            int subject = pose is MiniPose.Paint or MiniPose.Retouch ? round % 3 : 2;
            uint c = Painting(subject, x - 1, up - 1, 0);
            if (pose is not (MiniPose.Paint or MiniPose.Retouch) || Stroke(x - 1, up - 1) <= at * 2) return c;
            // Retouching gives an old photo its colours. Painting starts with a white canvas.
            if (pose == MiniPose.Paint) return Hash(x, up) % 9 == 0 ? 0xFFE6E0D4 : 0xFFF8F4EA;
            uint grey = (uint)(((c >> 16 & 255) * 3 + (c >> 8 & 255) * 5 + (c & 255) * 2) / 10);
            return 0xFF000000 | grey << 16 | grey << 8 | grey;
        });
    }

    /// <summary>When a pixel is painted: back and forth in strokes two rows high, from the top down.</summary>
    private static int Stroke(int x, int up)
    {
        int row = (17 - up) / 2;
        return row * 36 + ((row & 1) == 0 ? x : 17 - x) * 2;
    }

    /// <summary>Eighteen pixels square. 0: hills at sunset, 1: a boat, 2: the office dog.</summary>
    private static uint Painting(int subject, int x, int up, int pan)
    {
        int wx = x + pan;
        if (subject == 0)
        {
            int hill = 5 + (int)Math.Round(2.4 * Math.Sin(wx * .45)), far = 8 + (int)Math.Round(1.8 * Math.Sin(wx * .3 + 2)), sun = (x - 12) * (x - 12) + (up - 11) * (up - 11);
            if (up < hill) return up == hill - 1 ? 0xFF7CCB7A : 0xFF4FA36C;
            if (up < far) return 0xFF8A6BB8;
            return sun <= 7 ? 0xFFFFF0A8 : up < 11 ? 0xFFFFB36B : up < 14 ? 0xFFFF8C7A : 0xFFD9759B;
        }
        if (subject == 1)
        {
            if (up < 6) return (wx + up * 3) % 7 < 2 ? 0xFF8FD3F5 : 0xFF3F8FD0;
            if (up is 6 or 7 && x >= 5 - (up - 6) && x <= 12 + (up - 6)) return 0xFF8A4B32;
            if (x == 8 && up < 16) return 0xFF5B3A24;
            if (x > 8 && up is >= 9 and < 16 && x - 8 <= (16 - up)) return 0xFFFFFFFF;
            if (x < 8 && up is >= 9 and < 14 && 8 - x <= (14 - up)) return 0xFFFF6F61;
            return up > 13 && (wx + up) % 9 < 3 ? 0xFFFFFFFF : 0xFFBFE6FA;
        }
        string[] dog =
        [
            "..................", "....k.......k.....", "....kk.....kk.....", "....kik...kik.....", "....kiik.kiik.....", "....kkkkkkkkk.....",
            "...kkkkkkkkkkk....", "...kkokkwkkokk....", "...kkkkkwkkkkk....", "....kkkwwwkkk.....", "....kkkwnwkkk.....", ".....kkwwwkk......",
            "......kkwkk.......", "....rrRrrRrrr.....", "...kkkrRrrkkkk....", "..kkkkkwrwkkkkk...", "..kkkkkwwwkkkkk...", "..kkkkkwwwkkkkk...",
        ];
        return dog[17 - Math.Clamp(up, 0, 17)][Math.Clamp(x, 0, 17)] switch
        {
            'k' => 0xFF2D2B35, 'i' => 0xFF9A6A5E, 'o' => 0xFFF5BE6A, 'w' => 0xFFF7F3F8, 'n' => 0xFF0E0D14, 'r' => 0xFFE0523E, 'R' => 0xFFFFB45C,
            _ => (x + up) % 8 < 4 ? 0xFF7CC4C0 : 0xFF88CEC9,
        };
    }

    private static uint FilmPixel(int x, int up, int tick)
    {
        // Sprocket holes run along the top and bottom, and the scene changes every few seconds.
        if (up is < 3 or > 16) return up is 1 or 18 && (x + tick) % 4 < 2 ? 0xFFF1EDF3 : 0xFF17172A;
        if (x is 0 or Canvas - 1) return 0xFF17172A;
        int scene = tick / 60;
        if (tick % 60 < 2) return 0xFFFFFFFF;
        if (up == 3) return x <= tick % 60 / 3 ? 0xFFFF4D5E : 0xFF6A6690;
        return Painting(scene % 2, x - 1, up - 2, tick / 2);
    }

    /// <summary>Decal on a furniture face that looks along x.</summary>
    private void PanelX(double y0, double y1, double x, double z0, double z1, Paint paint) => FaceX(y0, y1, x, z0, z1, paint, .5f);

    // ---- The two of them ----------------------------------------------------------------------------------

    private static bool Thinks(int tick) => tick % PageTicks is >= TypeTicks and < ThinkUntil;
    private static bool Types(int tick) => tick % PageTicks < TypeTicks && tick % PageTicks % LineTicks < KeyTicks;

    /// <summary>Arms for writing, painting and filming, on the sprite.</summary>
    private void StudioArms(Mini m, int body, int tick, uint cloth, uint shade, uint skin)
    {
        void Down(int x, uint c) { Fill(x, body + 1, 2, 7, c); Fill(x, body + 8, 2, 2, skin); }
        void Bent(int x, uint c, int hand) { Fill(x, body + 1, 2, 5, c); Fill(hand, body + 5, 3, 2, skin); }
        switch (m.Pose)
        {
            case MiniPose.Type:
                // Seen from behind: only the outer edge of the hands shows.
                int beat = Types(now) ? tick & 1 : 0;
                Fill(Mid - 7, body + 1, 2, 6, cloth);
                Fill(Mid - 7, body + 4 + beat, 1, 3, skin);
                if (Thinks(now)) { Fill(Mid + 6, body - 2, 2, 6, shade); Fill(Mid + 6, body - 5 + (tick / 3 & 1), 2, 3, skin); }
                else if (now % PageTicks is >= ThinkUntil and < TossUntil) { Fill(Mid + 6, body - 5, 2, 8, shade); Fill(Mid + 6, body - 7, 2, 2, skin); }
                else { Fill(Mid + 6, body + 1, 2, 6, shade); Fill(Mid + 7, body + 5 - beat, 1, 3, skin); }
                break;
            case MiniPose.Paint or MiniPose.Retouch:
                Bent(Mid - 7, cloth, Mid - 9);
                int high = now % PictureTicks < StrokesTicks ? Math.Max(-4, 4 - (StrokesTicks - now % PictureTicks) / 18) : 5;
                Fill(Mid + 5, body + 2, 3, 3, shade);
                Fill(Mid + 7, body + Math.Min(2, high), 2, 3 + Math.Abs(high - 2), shade);
                Fill(Mid + 8 + (tick / 2 & 1), body + high, 2, 2, skin);
                break;
            case MiniPose.Film:
                Bent(Mid - 7, cloth, Mid - 6);
                Fill(Mid + 5, body, 3, 3, shade);
                Fill(Mid + 7, body - 3, 2, 4, shade);
                Fill(Mid + 7, body - 5, 2, 2, skin);
                break;
            case MiniPose.Recite:
                Fill(Mid - 8, body - 4 + (tick / 5 & 1), 2, 7 - (tick / 5 & 1), cloth);
                Fill(Mid - 9, body - 6 + (tick / 5 & 1), 2, 2, skin);
                Fill(Mid + 5, body + 2, 4, 2, shade);
                Fill(Mid + 8, body + 1, 2, 3, skin);
                break;
            case MiniPose.Snap or MiniPose.Frame:
                Fill(Mid - 7, body - 1, 2, 4, cloth);
                Fill(Mid + 6, body - 1, 2, 4, shade);
                break;
            default:
                Down(Mid - 7, cloth);
                Down(Mid + 6, shade);
                break;
        }
    }

    /// <summary>Drawn over the finished mini. Positive x is the way it looks.</summary>
    private void StudioProps(Mini m, int cx, int chest, float near, bool mirror, int tick)
    {
        void Put(int x, int y, uint c, float up = 0) => Plot(cx + (mirror ? -x : x), chest + y, near + 20 + up, c);
        void Block(int x, int y, int w, int h, uint c, float up = 0)
        {
            for (int dy = -1; dy <= h; dy++)
                for (int dx = -1; dx <= w; dx++)
                {
                    bool ex = dx == -1 || dx == w, ey = dy == -1 || dy == h;
                    if (!(ex && ey)) Put(x + dx, y + dy, ex || ey ? Ink : c, up);
                }
        }
        var look = Palette.Of(m.Agent);
        uint skin = look.Skin;
        switch (m.Pose)
        {
            case MiniPose.Type when Thinks(now):
                // Three dots, one after the other.
                for (int i = 0; i <= now % PageTicks % 12 / 4; i++) Block(-12 - i * 4, -9 - i, 2, 2, 0xFFFFFFFF, 20);
                break;
            case MiniPose.Paint or MiniPose.Retouch:
                int at = now % PictureTicks, high = at < StrokesTicks ? Math.Max(-4, 4 - (StrokesTicks - at) / 18) : 5, dab = tick / 2 & 1;
                uint[] paints = [0xFFE85D75, 0xFF4F9BE8, 0xFFFFD23F, 0xFF4FD18B];
                for (int i = 0; i < 4; i++) Put(10 + dab + i, high - i / 2, i == 3 ? paints[now / 24 % 4] : 0xFFB9824F, 4);
                // The palette, with its blobs of paint.
                Block(-13, 4, 6, 4, 0xFFD9A066);
                for (int i = 0; i < 4; i++) Put(-13 + i % 3 * 2 + i / 3, 4 + i % 2 * 2, paints[i], 1);
                break;
            case MiniPose.Film:
                // A film camera on the shoulder: two reels, a lens and a red light.
                Block(3, -8, 8, 5, 0xFF3A3950, 6);
                Block(11, -7, 3, 3, Steel, 6);
                foreach (int x in new[] { 3, 8 }) { Block(x, -13, 3, 3, 0xFF6A6690, 6); Put(x + (tick / 2 & 1) * 2, -13 + (tick / 2 & 1) * 2, White, 7); Put(x + 1, -12, Ink, 7); }
                if (tick / 4 % 2 == 0) { Put(4, -7, 0xFFFF4D5E, 7); Put(5, -7, 0xFFFF4D5E, 7); }
                break;
            case MiniPose.Read:
                int leaf = tick % 36;
                Block(-1, 2, 5, 6, look.Accent); Block(5, 2, 5, 6, look.Accent);
                for (int y = 0; y < 5; y++) for (int x = 0; x < 11; x++) Put(-1 + x, 1 + y, x == 5 ? 0xFFCFC7B8 : y % 2 == 1 && x is not (0 or 10 or 4 or 6) ? 0xFFC9C2D4 : Paper, 1);
                if (leaf < 6) for (int y = 0; y < 5; y++) for (int x = 0; x < 2; x++) Put(8 - leaf * 2 + x, y - (leaf is 2 or 3 ? 1 : 0), 0xFFFFFFFF, 2);
                Put(-2, 6, skin, 2); Put(-2, 7, skin, 2); Put(10, 6, skin, 2); Put(10, 7, skin, 2);
                break;
            case MiniPose.Notes:
                int written = tick / 2 % 28, idea = tick % 112;
                Block(0, 1, 7, 8, Paper);
                for (int x = 0; x < 7; x++) Put(x, 1, look.Accent, 1);
                for (int i = 0; i < written; i++) if (i % 7 is > 0 and < 6 && Hash(i, 3) % 5 != 0) Put(i % 7, 3 + i / 7 * 2 - (i / 7 == 3 ? 1 : 0), 0xFF6A6690, 1);
                int px = 1 + written % 7, py = 3 + Math.Min(written / 7 * 2, 5);
                for (int i = 0; i < 4; i++) Put(px + i, py - i, i == 3 ? 0xFFF08CA0 : 0xFFFFC23D, 3);
                Put(px + 3, py - 1, skin, 3); Put(px + 4, py - 1, skin, 3); Put(-1, 6, skin, 2); Put(-1, 7, skin, 2);
                if (idea > 88)
                {
                    // An idea.
                    Block(12, -14, 4, 4, 0xFFFFE27A, 20); Put(13, -9, Steel, 21); Put(14, -9, Steel, 21); Put(13, -13, 0xFFFFFFFF, 21);
                    if (tick % 4 < 2) foreach (var (x, y) in new[] { (9, -12), (18, -12), (10, -17), (17, -17) }) Put(x, y, 0xFFFFC23D, 21);
                }
                break;
            case MiniPose.Recite:
                Block(8, -3, 6, 8, Paper);
                for (int y = 0; y < 3; y++) for (int x = 0; x < 4 - y % 2; x++) Put(9 + x, -2 + y * 2, 0xFFA9A3BC, 1);
                int word = tick % 20;
                if (word < 14) Label("bla", cx + (mirror ? -18 : 18), chest - 8 - word / 3, near + 60, 0xFFFFFFFF);
                break;
            case MiniPose.Sketch:
                int drawn = tick % 150 * 2;
                Block(-2, 1, 11, 9, Paper);
                for (int y = 0; y < 9; y++) for (int x = 0; x < 11; x++) if (y * 11 + x < drawn && Painting(2, 3 + x, 16 - y, 0) is 0xFF2D2B35 or 0xFF0E0D14) Put(-2 + x, 1 + y, 0xFF55516E, 1);
                int sx = drawn % 9, sy = Math.Min(drawn / 11, 8);
                for (int i = 0; i < 4; i++) Put(sx + i, 1 + sy - i, i == 3 ? 0xFFF08CA0 : 0xFFFF8A3D, 3);
                Put(sx + 3, sy, skin, 3); Put(sx + 4, sy, skin, 3); Put(-3, 6, skin, 2); Put(-3, 7, skin, 2);
                break;
            case MiniPose.Snap:
                Block(-1, -6, 9, 5, 0xFF3A3950, 6);
                for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++) Put(2 + x, -5 + y, x == 1 && y == 1 ? 0xFFBFE6FA : 0xFF8D93A8, 7);
                Put(6, -6, 0xFFFFE27A, 7);
                Put(-2, -3, skin, 8); Put(-2, -2, skin, 8); Put(8, -3, skin, 8); Put(8, -2, skin, 8);
                if (tick % 28 < 3) for (int i = -6; i <= 6; i++) { Put(7 + i, -7, i is > -4 and < 4 ? 0xFFFFFFFF : 0xFFFFF0A8, 30); Put(7, -7 + i, i is > -4 and < 4 ? 0xFFFFFFFF : 0xFFFFF0A8, 30); if (Math.Abs(i) < 4) { Put(7 + i, -7 + i, 0xFFFFFFFF, 30); Put(7 + i, -7 - i, 0xFFFFFFFF, 30); } }
                break;
            case MiniPose.Frame:
                // Two hands make a picture frame, now wide and now narrow.
                int wide = tick / 14 & 1;
                foreach (int side in new[] { -1, 1 })
                {
                    int x = 3 + side * (8 + wide), y = side < 0 ? -4 : -10;
                    Block(x, -10, 2, 7, skin, 7);
                    Block(side < 0 ? x + 2 : x - 4, y, 4, 1, skin, 7);
                    Put(side < 0 ? x + 1 : x - 1, y, skin, 8); Put(side < 0 ? x + 2 : x, y, skin, 8);
                }
                break;
        }
    }

    /// <summary>Small outlined word in the picture. It reads the right way round in every view.</summary>
    private void Label(string text, int cx, int y, float near, uint c)
    {
        int w = TinyFont.Measure(text), x0 = cx - w / 2;
        foreach (bool outline in new[] { true, false })
            TinyFont.Draw(text, 0, 0, (px, py) =>
            {
                // Plot mirrors the picture, so the letters are laid out backwards first.
                int x = x0 + (view.FlipX ? w - 1 - px : px);
                if (!outline) { Plot(x, y + py, near + 1, c); return; }
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) Plot(x + dx, y + py + dy, near, Ink);
            });
    }
}
