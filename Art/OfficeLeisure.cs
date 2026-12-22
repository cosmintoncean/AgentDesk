namespace AgentDesk.Art;

// What minis do when there is nothing to do: games, phones, coffee, stretching and naps.
public sealed partial class OfficeArt
{
    /// <summary>A small side-scroller: hills run past while a hero in the agent's colour jumps over blocks.</summary>
    private static uint GamePixel(int x, int up, int tick, uint tint)
    {
        int at = x + tick;
        if (up < 3) return at % 6 == 0 ? 0xFF5B3A24 : up == 2 ? 0xFF6FD66B : 0xFF8A5A36;
        // One block every 16 steps. The hero is in the air while it passes below.
        bool block = at % 16 < 3 && up < 6;
        int gap = (at - x + 6) % 16, jump = gap is >= 12 or <= 1 ? 4 : gap is 11 or 2 ? 2 : 0;
        if (x is >= 5 and < 8 && up - 3 - jump is >= 0 and < 4) return up - 3 - jump == 3 ? 0xFFF3C9A5 : tint;
        if (block) return up == 5 ? 0xFFFFD23F : 0xFFE08A2C;
        if (up == 9 && (at / 2 + 5) % 12 < 2) return 0xFFFFE27A;
        if (up is 11 or 12 && (x + tick / 3) % 15 < 4 + (up & 1)) return 0xFFFFFFFF;
        return 0xFF6EC3F4;
    }

    private void DrawStretch(int body, int tick, uint cloth, uint shade, uint deep, uint skin)
    {
        int reach = tick / 5 & 1;
        foreach (int side in new[] { -1, 1 })
        {
            int x = side < 0 ? Mid - 8 : Mid + 6;
            Fill(side < 0 ? Mid - 7 : Mid + 5, body + 1, 3, 3, deep);
            Fill(x, body - 8 - reach, 3, 11 + reach, side < 0 ? cloth : shade);
            Fill(x, body - 11 - reach, 3, 3, skin);
        }
    }

    /// <summary>Things held in the hand. Drawn over the finished mini; <paramref name="chest"/> is the first hoodie row.</summary>
    private void DrawProps(Mini m, int cx, int chest, float near, bool mirror, int tick)
    {
        void Put(int x, int y, uint c) => Plot(cx + (mirror ? -x : x), chest + y, near + 20, c);
        // Seen from behind, whatever is in the hands is hidden.
        if (m.Couch && Turn(m.Facing) is (Facing.MinusX or Facing.MinusY)) return;
        uint skin = Palette.Of(m.Agent).Skin;
        if (m.Pose == MiniPose.Phone)
        {
            uint[] feed = [0xFFFF8FA3, 0xFFFFD98A, 0xFF8FE3AE, 0xFF8FC7FF, 0xFFD7B8FF];
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 6; x++)
                {
                    bool edge = x is 0 or 5 || y is 0 or 7;
                    // Posts slide up a row at a time, with a pause to read each one.
                    int row = y + tick / 3, post = row / 4;
                    Put(x + 2, y, edge ? Ink : row % 4 == 3 ? 0xFFF7F5FF : feed[Hash(post, 31) % feed.Length]);
                }
            Put(1, 5, skin); Put(1, 6, skin); Put(8, 5, skin); Put(8, 6, skin); Put(8, 4 - (tick / 3 & 1), skin);
        }
        else if (m.Pose == MiniPose.Coffee)
        {
            // Every few seconds the mug goes up for a sip.
            int lift = tick / 8 % 5 == 0 ? 5 : 0;
            for (int y = 0; y < 5; y++) for (int x = 0; x < 5; x++) Put(x + 3, y + 3 - lift, x is 0 or 4 || y is 4 ? Ink : y == 0 ? 0xFF6B3F2A : White);
            Put(8, 4 - lift, Ink); Put(8, 6 - lift, Ink); Put(9, 5 - lift, Ink);
            Put(2, 5 - lift, skin); Put(2, 6 - lift, skin); Put(4, 8 - lift, skin); Put(5, 8 - lift, skin);
            if (lift == 0) { int sway = tick / 4 & 1; Put(5 + sway, 1, 0xFFE9E6F5); Put(6 - sway, -1, 0xFFD3CFE4); }
        }
    }

    private void DrawSnooze(int cx, int top, float near, int tick)
    {
        // Three letters rise and drift to the right, one after the other.
        for (int i = 0; i < 3; i++)
        {
            int age = (tick / 2 + i * 7) % 21, x = cx + 5 + age / 2 + (age / 4 & 1), y = top + 2 - age;
            if (age > 18) continue;
            foreach (bool outline in new[] { true, false })
                TinyFont.Draw("z", x, y, (px, py) =>
                {
                    if (!outline) { Plot(px, py, near + 81, 0xFFFFFFFF); return; }
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) Plot(px + dx, py + dy, near + 80, 0xFF4B4776);
                });
        }
    }
}
