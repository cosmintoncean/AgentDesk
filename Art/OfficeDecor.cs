namespace AgentDesk.Art;

// The parts of the office that change through the day: sky, whiteboard, nameplates, seasonal decorations and moods.
public sealed partial class OfficeArt
{
    private const uint Green = 0xFF2E9E5B, Red = 0xFFD9435A;
    private const byte BoardHit = 255;

    /// <summary>True when the last frame shows the whiteboard at this canvas pixel.</summary>
    public bool HitsBoard(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && hit[y * Width + x] == BoardHit;

    // ---- Windows ------------------------------------------------------------------------------------------

    private uint Sky(int x, int up)
    {
        // Rows count up from the sill. Each palette runs from the horizon to the top.
        uint[] sky = ambience.Hour switch
        {
            >= 6 and < 9 => [0xFFFFD9A0, 0xFFFFB9A8, 0xFFC9A6D8, 0xFF8FA8E0],
            >= 9 and < 17 => [0xFFD5EEFF, 0xFFB4DEFB, 0xFF93CBF6, 0xFF78B6EE],
            >= 17 and < 20 => [0xFFFFB27A, 0xFFF08F8C, 0xFFB377B8, 0xFF7F66BE],
            _ => [0xFF3B3B74, 0xFF2E2E62, 0xFF242452, 0xFF1C1B43],
        };
        bool snow = ambience.Season == Season.Winter;
        if (snow && Hash(x * 3, up * 5) % 19 == 0) return 0xFFFFFFFF;
        int house = 4 + Hash(x / 6, 3) % 8;
        if (up - 2 < house)
        {
            if (snow && up - 2 == house - 1) return 0xFFF4F7FF;
            bool pane = x % 3 == 1 && up % 3 == 1, day = ambience.Hour is >= 9 and < 17;
            if (pane && !day && Hash(x, up) % (ambience.Night ? 2 : 3) == 0) return 0xFFFFD98A;
            return ambience.Night ? 0xFF15142F : day ? (pane ? 0xFF6F7FAE : 0xFF8896C4) : 0xFF4A4378;
        }
        if (ambience.Night)
        {
            int mx = x - 100, my = up - 18;
            if (mx * mx + my * my <= 6 && (mx - 2) * (mx - 2) + (my - 1) * (my - 1) > 4) return 0xFFFFF3C4;
            if (up > 11 && Hash(x, up * 7) % 23 == 0) return 0xFFE8E6FF;
        }
        return sky[up < 9 ? 0 : up < 13 ? 1 : up < 18 ? 2 : 3];
    }

    // ---- Whiteboard ---------------------------------------------------------------------------------------

    private const int BoardY0 = 13, BoardY1 = 55, BoardZ0 = 18, BoardZ1 = 44;

    private void Whiteboard(IReadOnlyList<BoardRow> rows)
    {
        const int w = BoardY1 - BoardY0, h = BoardZ1 - BoardZ0;
        var ink = new uint[w * h];
        void Dots(int x, int y, uint c) { if (x >= 0 && y >= 0 && x < w && y < h) ink[y * w + x] = c; }
        for (int i = 0; i < rows.Count && i < 3; i++)
        {
            int y = 3 + i * 7;
            uint tint = Palette.Of((AgentKind)i).Accent;
            for (int yy = 0; yy < 5; yy++) for (int xx = 0; xx < 3; xx++) Dots(3 + xx, y + yy, Shade(tint, .85));
            Number(rows[i].Tasks, 9, y, Dark);
            // Tests: green for passed, red for failed.
            if (rows[i].Passed > 0) Number(rows[i].Passed, 21, y, Green);
            if (rows[i].Failed > 0) Number(rows[i].Failed, 32, y, Red);
        }
        void Number(int n, int x, int y, uint c) => TinyFont.Draw(Math.Min(n, 99).ToString(), x, y, (px, py) => Dots(px, py, c));

        hitId = BoardHit;
        FaceX(BoardY0, BoardY1, 0, BoardZ0, BoardZ1, (across, up) =>
        {
            if (across == 0 || across >= w - 1 || up == 0 || up >= h - 1) return 0xFFB9BCCB;
            uint c = ink[(h - 1 - up) * w + (view.FlipX ? w - 1 - across : across)];
            return c != 0 ? c : up + across > w ? 0xFFF7F8FC : 0xFFEDEFF6;
        }, .5f);
        Box(0, BoardY0 + 4, BoardZ0 - 2, 3, BoardY1 - 4, BoardZ0, 0xFFB9BCCB, true);
        hitId = 0;
    }

    // ---- Nameplates ---------------------------------------------------------------------------------------

    /// <summary>Project name at a desk: on a small stand beside the stool, or on the desk's back when that faces the viewer.</summary>
    private void Nameplate(AgentKind agent, string project)
    {
        int c = OfficeLayout.StationX(agent);
        int room = view.FlipY ? 40 : 33, x0 = view.FlipY ? c - 20 : c - 42;
        string text = TinyFont.Clip(project, room - 4);
        int w = TinyFont.Measure(text) + 4;
        x0 += view.FlipY ? (room - w) / 2 : room - w;
        double y = view.FlipY ? 3 : 46;
        var ink = new bool[w * 9];
        TinyFont.Draw(text, 2, 2, (px, py) => { if (px < w) ink[py * w + px] = true; });
        uint tint = Palette.Of(agent).Accent;
        int z = view.FlipY ? 1 : 2;
        if (!view.FlipY)
        {
            Box(x0, y - 1, z, x0 + w, y, z + 9, 0xFF3A3760);
            Box(x0 + 2, y - 1, 0, x0 + 4, y, z, Steel);
            Box(x0 + w - 4, y - 1, 0, x0 + w - 2, y, z, Steel);
        }
        PanelY(x0, x0 + w, y, !view.FlipY, z, z + 9, (across, up) =>
        {
            across = Math.Clamp(across, 0, w - 1);
            if (up == 0) return tint;
            return ink[(8 - up) * w + (view.FlipX ? w - 1 - across : across)] ? 0xFFFFFFFF : 0xFF2A2848;
        });
    }

    // ---- Seasons ------------------------------------------------------------------------------------------

    private void SeasonalFurniture()
    {
        if (ambience.Season == Season.Winter) Tree(170, 128);
        else Plant(172, 130, .8);
        if (ambience.Season == Season.Halloween) { Pumpkin(172, 112, 6); Pumpkin(163, 113, 4); }
    }

    private void Tree(int x, int y)
    {
        Shadow(x, y, 9, 9, true);
        Box(x - 4, y - 4, 0, x + 4, y + 4, 6, 0xFFB5523F);
        var (tx, ty) = Turn(x, y);
        double cx = OriginX + tx - ty, ground = OriginY + (tx + ty) / 2;
        for (int up = 6; up < 40; up++)
        {
            // Three tiers, each narrowing upwards.
            int tier = (up - 6) / 11, within = (up - 6) % 11;
            double half = Math.Max(1, 12 - tier * 3 - within * .7);
            for (int dx = (int)-half; dx <= half; dx++)
            {
                uint c = dx < -half * .3 ? Shade(Leaf, 1.05) : dx > half * .4 ? Shade(Leaf, .62) : Shade(Leaf, .82);
                if (within == 0) c = Shade(c, .8);
                int bauble = Hash(dx * 5, up * 3) % 17;
                if (bauble < 2 && Math.Abs(dx) < half - 1) c = bauble == 0 ? Orange : 0xFFE85D75;
                if (within >= 9 && dx < half * .3) c = 0xFFF4F7FF;
                Plot((int)(cx + dx), (int)(ground - up), (float)(tx + ty + up), c);
            }
        }
        foreach (var (dx, dy) in new[] { (0, 0), (-1, 0), (1, 0), (0, 1), (0, -1), (0, -2) })
            Plot((int)cx + dx, (int)(ground - 41) + dy, (float)(tx + ty + 41), 0xFFFFD23F);
    }

    private void Pumpkin(int x, int y, int r)
    {
        Shadow(x, y, r, r, true);
        var (tx, ty) = Turn(x, y);
        double cx = OriginX + tx - ty, cy = OriginY + (tx + ty) / 2 - r * .75;
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r - 1; dx <= r + 1; dx++)
            {
                double q = dx * dx / (double)((r + 1) * (r + 1)) + dy * dy / (r * r * .72);
                if (q > 1) continue;
                bool eye = r > 5 && dy is (-2 or -1) && Math.Abs(dx) is (2 or 3);
                bool mouth = r > 5 && (dy == 2 && Math.Abs(dx) <= 3 || dy == 1 && Math.Abs(dx) == 3);
                uint c = eye || mouth ? 0xFFFFE27A : dx % 3 == 0 ? 0xFFD96A1E : dx > r * .4 ? 0xFFDE7323 : 0xFFF58A2C;
                Plot((int)(cx + dx), (int)(cy + dy), (float)(tx + ty + 4 - dy), c);
            }
        Plot((int)cx, (int)(cy - r * .85), (float)(tx + ty + 12), 0xFF4B7A3A);
        Plot((int)cx, (int)(cy - r * .85) - 1, (float)(tx + ty + 12), 0xFF4B7A3A);
    }

    /// <summary>Fairy lights along the top of both walls. Drawn every frame, since they twinkle.</summary>
    private void Lights(int tick)
    {
        if (ambience.Season == Season.None) return;
        uint[] bulbs = ambience.Season == Season.Winter ? [0xFFFF5A5F, 0xFFFFD23F, 0xFF4FD18B, 0xFF5AB4FF] : [Orange, 0xFFB46BFF];
        uint Bulb(int along, int up)
        {
            int slot = along / 9, at = along % 9, sag = at is 0 or 8 ? 0 : at is 1 or 2 or 6 or 7 ? 1 : 2, down = 5 - up;
            if (at is (4 or 5) && down is (3 or 4)) return (slot + tick / 5) % 3 == 0 ? Shade(bulbs[slot % bulbs.Length], .62) : bulbs[slot % bulbs.Length];
            return down == sag ? 0xFF35523F : 0;
        }
        FaceY(0, A, 0, Wall - 6, Wall, Bulb, .6f);
        FaceX(0, B, 0, Wall - 6, Wall, Bulb, .6f);
    }

    /// <summary>Hat for one mini. Head rows start at <paramref name="top"/> on the sprite.</summary>
    private void SantaHat(int top)
    {
        const uint red = 0xFFD8343F, dark = 0xFFA8242F;
        Fill(Mid - 5, top - 1, 11, 2, 0xFFF6F2F7);
        Fill(Mid - 4, top - 3, 9, 2, red);
        Fill(Mid - 3, top - 5, 7, 2, red);
        Fill(Mid - 4, top - 6, 4, 1, red);
        Fill(Mid + 3, top - 3, 2, 2, dark);
        Fill(Mid + 2, top - 5, 2, 2, dark);
        Fill(Mid - 6, top - 6, 2, 2, 0xFFFFFFFF);
    }

    // ---- Moods --------------------------------------------------------------------------------------------

    /// <summary>Confetti for a pass, a small rain cloud for a failure. Offsets are from the middle of the head.</summary>
    private void DrawMood(Mood mood, int cx, int top, float near, int tick)
    {
        if (mood == Mood.Cheer)
        {
            uint[] paper = [Orange, 0xFFFFD23F, 0xFF4FD18B, 0xFF5AB4FF, 0xFFE85D75, Violet];
            for (int i = 0; i < 40; i++)
            {
                int fall = (Hash(i, 11) % 46 + tick * 2) % 46, sway = (tick + i) / 3 % 2;
                int x = cx - 25 + Hash(i, 12) % 51 + sway, y = top - 14 + fall;
                Plot(x, y, near + 60, paper[i % paper.Length]);
                Plot(x + 1, y, near + 60, paper[i % paper.Length]);
                if (i % 3 == 0) Plot(x, y + 1, near + 60, paper[i % paper.Length]);
            }
        }
        else if (mood == Mood.Slump)
        {
            for (int y = -4; y <= 3; y++)
                for (int x = -9; x <= 9; x++)
                {
                    bool puff = (x + 4) * (x + 4) + y * y * 2 <= 20 || (x - 3) * (x - 3) + (y + 1) * (y + 1) * 2 <= 26 || Math.Abs(x) <= 8 && y is (1 or 2);
                    if (puff) Plot(cx + x, top - 5 + y, near + 60, y >= 1 ? 0xFF6C7090 : 0xFF8E93B0);
                }
            for (int i = 0; i < 6; i++)
            {
                int y = top - 1 + (Hash(i, 21) + tick * 2) % 18;
                for (int k = 0; k < 3; k++) Plot(cx - 10 + i * 4, y + k, near + 60, 0xFF6FB7FF);
            }
        }
    }
}
