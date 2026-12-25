// Agent Desk office art. Pure C#: no WPF, no WinForms, no files. Output is a 432x252 BGRA buffer.
//
// World units are pixels. x runs down-right, y runs down-left, z runs up:
//     screenX = OriginX + x - y        screenY = OriginY + (x + y) / 2 - z
// Moving by (t, t, t) does not move a point on screen, so x + y + z is its depth.
//
// Callers always use the unflipped layout. OfficeView mirrors the picture for the left half of the screen.
namespace AgentDesk.Art;

/// <summary>The first three have a desk with a computer. Ollama has the typewriter and ComfyUI the easel.</summary>
public enum AgentKind { Codex, Claude, Grok, Ollama, ComfyUI }

/// <summary>
/// Stand, Phone, Coffee and Stretch turn to the viewer by themselves. Game, Phone and Sleep also work at the desk, and
/// Sit, Phone, Sleep, Guitar, Read and Notes on the sofa. Type is for the typewriter; Paint, Retouch and Film for the easel. Duel, Ball and HighFive need a partner at the other chat spot.
/// </summary>
public enum MiniPose { Stand, Walk, Work, Wait, Done, Game, Phone, Sleep, Sit, Coffee, Stretch, Gaze, Dance, Juggle, Guitar, Water, Pet, Treat, Throw, Duel, Ball, HighFive, Type, Paint, Retouch, Film, Read, Notes, Recite, Sketch, Snap, Frame }

/// <summary>Short reaction to a test or CI result.</summary>
public enum Mood { None, Cheer, Slump }

/// <summary>Direction in layout space. In the default view PlusX and PlusY face the viewer.</summary>
public enum Facing { PlusX, PlusY, MinusX, MinusY }

/// <summary>
/// FlipX mirrors the picture, for the left half of the screen. Logos and text are never mirrored.
/// </summary>
public readonly record struct OfficeView(bool FlipX);

public sealed record Mini(AgentKind Agent, double X, double Y, Facing Facing, MiniPose Pose)
{
    /// <summary>Sits on the station stool. Use the position from <see cref="OfficeLayout.Seat"/>.</summary>
    public bool Seated { get; init; }
    /// <summary>Sits on the sofa. Use a position from <see cref="OfficeLayout.Sofa"/>.</summary>
    public bool Couch { get; init; }
    /// <summary>Second mini of the same kind: same hoodie, hood up.</summary>
    public bool Extra { get; init; }
    public bool Blink { get; init; }
    public bool Talk { get; init; }
    /// <summary>Extra session count shown as +N. Zero hides the badge.</summary>
    public int Badge { get; init; }
    /// <summary>Bubble text. Null or empty hides the bubble.</summary>
    public string? Bubble { get; init; }
    public Mood Mood { get; init; }
    /// <summary>Project name for the nameplate at the desk. Only used while seated.</summary>
    public string? Plate { get; init; }
    /// <summary>Ticks since the game with a partner began, so that both move together.</summary>
    public int Beat { get; init; }
    /// <summary>Draws what the two partners share, such as the ball.</summary>
    public bool Lead { get; init; }
    /// <summary>0 rock, 1 paper, 2 scissors. null until the hands are shown.</summary>
    public int? Hand { get; init; }
}

public readonly record struct Spot(double X, double Y, Facing Facing);

public static class OfficeLayout
{
    public const int SizeX = 220, SizeY = 164, WallHeight = 50;
    public const int DoorY0 = 59, DoorY1 = 81, DoorHeight = 34;
    /// <summary>The clear aisle that joins the door to every spot.</summary>
    public const double AisleY = 70;

    /// <summary>Whoever has a desk with a computer.</summary>
    public static readonly AgentKind[] Desks = [AgentKind.Codex, AgentKind.Claude, AgentKind.Grok];

    internal static int StationX(AgentKind a) => 44 + 52 * (int)a;

    /// <summary>Where an agent works. The artist stands there.</summary>
    public static Spot Seat(AgentKind a) => a switch
    {
        AgentKind.Ollama => new(198, 36, Facing.PlusY),
        AgentKind.ComfyUI => new(212, 124, Facing.MinusX),
        _ => new(StationX(a), 36, Facing.MinusY),
    };

    public static Spot Idle(AgentKind a, bool extra = false) => (a, extra) switch
    {
        (AgentKind.Codex, false) => new(62, 90, Facing.PlusX),
        (AgentKind.Claude, false) => new(102, 98, Facing.PlusY),
        (AgentKind.Grok, false) => new(142, 94, Facing.PlusY),
        (AgentKind.Ollama, _) => new(168, 88, Facing.PlusX),
        (AgentKind.ComfyUI, _) => new(168, 118, Facing.PlusX),
        (AgentKind.Codex, true) => new(72, 128, Facing.PlusX),
        (AgentKind.Claude, true) => new(112, 132, Facing.PlusX),
        _ => new(174, 66, Facing.PlusY),
    };

    public static Spot Sofa(int seat) => new(21, seat == 0 ? 104 : 122, Facing.PlusX);

    public static Spot Coffee => new(162, 135, Facing.PlusY);

    /// <summary>Between two desks, in front of a window.</summary>
    public static Spot Window(bool second) => new(second ? 122 : 70, 32, Facing.MinusY);

    /// <summary>Beside the plant next to the desks.</summary>
    public static Spot Plant => new(14, 32, Facing.MinusY);

    public static Spot Whiteboard => new(14, 38, Facing.MinusX);

    /// <summary>Two spots for a chat, facing each other on screen.</summary>
    public static Spot Chat(bool second) => second ? new(77, 147, Facing.PlusY) : new(63, 161, Facing.PlusX);

    /// <summary>Just outside the door, hidden by the wall.</summary>
    public static Spot Outside => new(-16, AisleY, Facing.PlusX);

    /// <summary>Walk from one spot to another along the aisle. Straight segments, clear of furniture.</summary>
    public static IReadOnlyList<Spot> Route(Spot from, Spot to)
    {
        if (Math.Abs(from.X - to.X) + Math.Abs(from.Y - to.Y) < 0.01) return [to];
        var points = new List<Spot> { from };
        void Go(double x, double y)
        {
            var last = points[^1];
            if (Math.Abs(last.X - x) + Math.Abs(last.Y - y) < 0.01) return;
            points.Add(new(x, y, Heading(x - last.X, y - last.Y)));
        }
        // Stools stand between the seat and the desk only, so leaving a seat straight to the aisle is clear.
        // The sofa is reached from the gap between it and the coffee table.
        // The writer sits behind the typewriter, and gets there past the end of the last computer desk.
        const double gap = 30, side = 178;
        bool Study(Spot s) => s is { X: > side, Y: < 58 };
        bool Sofa(Spot s) => s is { X: < 24, Y: > 88 };
        if (Sofa(from)) Go(gap, from.Y);
        if (Study(from)) Go(side, from.Y);
        double x = Sofa(to) ? gap : Study(to) ? side : to.X;
        Go(points[^1].X, AisleY);
        Go(x, AisleY);
        Go(x, to.Y);
        Go(to.X, to.Y);
        points[^1] = to;
        return points;
    }

    public static Facing Heading(double dx, double dy) => Math.Abs(dx) >= Math.Abs(dy)
        ? dx >= 0 ? Facing.PlusX : Facing.MinusX
        : dy >= 0 ? Facing.PlusY : Facing.MinusY;
}

public sealed partial class OfficeArt
{
    public const int Width = 432, Height = 252;
    private const int OriginX = 188, OriginY = 55;
    private const int A = OfficeLayout.SizeX, B = OfficeLayout.SizeY, Wall = OfficeLayout.WallHeight;
    private const int SignW = 54, SignH = 26, SignY1 = 137, SignZ1 = 43;

    private readonly uint[] color = new uint[Width * Height];
    private readonly float[] depth = new float[Width * Height];
    private readonly byte[] hit = new byte[Width * Height];
    private readonly uint[] roomColor = new uint[Width * Height];
    private readonly float[] roomDepth = new float[Width * Height];
    private readonly uint[] sign = new uint[SignW * SignH];
    private (OfficeView View, int Door, Ambience Ambience)? cached;
    private OfficeView view;
    private Ambience ambience;
    private byte hitId;
    /// <summary>The tick of this frame, without the shift that keeps minis out of step.</summary>
    private int now;

    /// <param name="logo">Assets\comaapps-logo.png as 0xAARRGGBB, straight alpha, row by row. Any size.</param>
    public OfficeArt(uint[] logo, int logoWidth, int logoHeight) => FitLogo(logo, logoWidth, logoHeight);

    /// <summary>
    /// Draws one frame. <paramref name="door"/> runs from 0 (closed) to 1 (open); <paramref name="tick"/> counts
    /// animation steps of roughly 120 ms. The returned buffer is 0xAARRGGBB, which is WPF's Bgra32, with alpha
    /// 0 or 255 only. It is reused by the next call.
    /// </summary>
    public uint[] Render(IReadOnlyList<Mini> minis, OfficeView officeView, double door, int tick,
        Ambience surroundings = default, IReadOnlyList<BoardRow>? board = null, Animal? animal = null)
    {
        view = officeView;
        ambience = surroundings;
        now = tick;
        int doorStep = door < 0.2 ? 0 : door < 0.7 ? 1 : 2;
        if (cached != (view, doorStep, ambience))
        {
            DrawRoom(doorStep);
            color.CopyTo(roomColor, 0);
            depth.CopyTo(roomDepth, 0);
            cached = (view, doorStep, ambience);
        }
        roomColor.CopyTo(color, 0);
        roomDepth.CopyTo(depth, 0);
        Array.Clear(hit);
        Whiteboard(board ?? []);
        Lights(tick);

        foreach (AgentKind agent in OfficeLayout.Desks)
            Screen(agent, minis.FirstOrDefault(m => m.Agent == agent && m.Seated)?.Pose, tick);
        Typewriter(minis.Any(m => m.Pose == MiniPose.Type), tick);
        Picture(minis.FirstOrDefault(m => m.Pose is MiniPose.Paint or MiniPose.Retouch or MiniPose.Film)?.Pose, tick);
        foreach (var m in minis)
            if (m is { Seated: true, Extra: false } && OfficeLayout.Desks.Contains(m.Agent) && !string.IsNullOrWhiteSpace(m.Plate)) Nameplate(m.Agent, m.Plate.Trim());
        if (animal is not null) DrawAnimal(animal, tick);
        for (int i = 0; i < minis.Count; i++)
        {
            hitId = (byte)(i + 1);
            DrawMini(minis[i], tick + i * 3);
        }
        hitId = 0;
        DrawBubbles(minis);
        return color;
    }

    /// <summary>Index of the mini drawn at a canvas pixel in the last frame, or -1. Divide window pixels by 2 first.</summary>
    public int HitTest(int x, int y) =>
        x < 0 || y < 0 || x >= Width || y >= Height || hit[y * Width + x] >= AnimalHit ? -1 : hit[y * Width + x] - 1;

    // ---- Raster -------------------------------------------------------------------------------------------

    private delegate uint Paint(int across, int up);

    private void Plot(int px, int py, float d, uint c)
    {
        if (c == 0) return;
        if (view.FlipX) px = Width - 1 - px;
        if (px < 0 || py < 0 || px >= Width || py >= Height) return;
        int i = py * Width + px;
        if (d < depth[i]) return;
        depth[i] = d;
        color[i] = c;
        hit[i] = hitId;
    }

    /// <summary>Multiplies what is on the floor. Call after the floor and before anything that stands on it.</summary>
    private void Shadow(double cx, double cy, double rx, double ry, bool round)
    {
        int r = (int)(rx + ry) + 2, sx = (int)(OriginX + cx - cy), sy = (int)(OriginY + (cx + cy) / 2);
        for (int py = sy - r; py <= sy + r; py++)
            for (int px = sx - r; px <= sx + r; px++)
            {
                double u = px + .5 - OriginX, v = py + .5 - OriginY, x = v + u / 2, y = v - u / 2;
                double ex = (x - cx) / rx, ey = (y - cy) / ry;
                if (round ? ex * ex + ey * ey > 1 : Math.Abs(ex) > 1 || Math.Abs(ey) > 1) continue;
                if (x < 0 || y < 0 || x >= A || y >= B) continue;
                int qx = view.FlipX ? Width - 1 - px : px;
                if (qx < 0 || py < 0 || qx >= Width || py >= Height) continue;
                int i = py * Width + qx;
                if (depth[i] <= x + y + .6) color[i] = Shade(color[i], .78);
            }
    }

    private void Box(double x0, double y0, double z0, double x1, double y1, double z1, uint c)
    {
        uint top = Shade(c, 1.12), rim = Shade(c, 1.3), left = c, right = Shade(c, .76);
        Top(x0, y0, x1, y1, z1, (a, b) => a >= x1 - x0 - 1 || b >= y1 - y0 - 1 ? rim : top);
        FaceY(x0, x1, y1, z0, z1, (_, _) => left);
        FaceX(y0, y1, x1, z0, z1, (_, _) => right);
    }

    private void Top(double x0, double y0, double x1, double y1, double z, Paint paint, float bias = 0)
    {
        for (int py = (int)(OriginY + (x0 + y0) / 2 - z) - 1; py <= OriginY + (x1 + y1) / 2 - z + 1; py++)
            for (int px = (int)(OriginX + x0 - y1) - 1; px <= OriginX + x1 - y0 + 1; px++)
            {
                double u = px + .5 - OriginX, s = 2 * (py + .5 - OriginY + z), x = (s + u) / 2, y = (s - u) / 2;
                if (x < x0 || x >= x1 || y < y0 || y >= y1) continue;
                Plot(px, py, (float)(x + y + z) + bias, paint((int)(x - x0), (int)(y - y0)));
            }
    }

    /// <summary>Face with normal +y. Across counts along +x, which is left to right on screen.</summary>
    private void FaceY(double x0, double x1, double y, double z0, double z1, Paint paint, float bias = 0)
    {
        for (int px = (int)(OriginX + x0 - y) - 1; px <= OriginX + x1 - y; px++)
        {
            double x = px + .5 - OriginX + y;
            if (x < x0 || x >= x1) continue;
            for (int py = (int)(OriginY + (x + y) / 2 - z1) - 1; py <= OriginY + (x + y) / 2 - z0 + 1; py++)
            {
                double z = (x + y) / 2 - (py + .5 - OriginY);
                if (z >= z0 && z < z1) Plot(px, py, (float)(x + y + z) + bias, paint((int)(x - x0), (int)(z - z0)));
            }
        }
    }

    /// <summary>Face with normal +x. Across counts along -y, which is left to right on screen.</summary>
    private void FaceX(double y0, double y1, double x, double z0, double z1, Paint paint, float bias = 0)
    {
        for (int px = (int)(OriginX + x - y1) - 1; px <= OriginX + x - y0 + 1; px++)
        {
            double y = x - (px + .5 - OriginX);
            if (y < y0 || y >= y1) continue;
            for (int py = (int)(OriginY + (x + y) / 2 - z1) - 1; py <= OriginY + (x + y) / 2 - z0 + 1; py++)
            {
                double z = (x + y) / 2 - (py + .5 - OriginY);
                if (z >= z0 && z < z1) Plot(px, py, (float)(x + y + z) + bias, paint((int)(y1 - y), (int)(z - z0)));
            }
        }
    }

    /// <summary>Decal on a furniture face that looks along y.</summary>
    private void PanelY(double x0, double x1, double y, double z0, double z1, Paint paint) => FaceY(x0, x1, y, z0, z1, paint, .5f);

    private static uint Shade(uint c, double k)
    {
        uint F(int s) => (uint)Math.Clamp((int)((c >> s & 255) * k + .5), 0, 255) << s;
        return (c & 0xFF000000) | F(16) | F(8) | F(0);
    }

    private static int Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (int)((h ^ (h >> 16)) & 0xFFFF);
        }
    }

    // ---- Room ---------------------------------------------------------------------------------------------

    private const uint WallL = 0xFF7C78A3, WallR = 0xFF8D89B5, Trim = 0xFFE9E1EE, Wood = 0xFFC8925E, Oak = 0xFFE0B384;
    private const uint Dark = 0xFF2B2A40, Steel = 0xFF565A78, White = 0xFFF1EDF3, Leaf = 0xFF4FA36C, Orange = 0xFFFF8A3D, Violet = 0xFF8B5CF6;

    private void DrawRoom(int doorStep)
    {
        Array.Clear(color);
        Array.Fill(depth, float.MinValue);
        hitId = 0;

        // Slab and plank floor.
        FaceY(-4, A, B, -4, 0, (_, up) => up == 3 ? 0xFF8A5F43 : 0xFF6E4937);
        FaceX(-4, B, A, -4, 0, (_, up) => up == 3 ? 0xFF74503A : 0xFF583A2F);
        Top(0, 0, A, B, 0, (x, y) =>
        {
            int row = y / 10, at = x + Hash(row, 7) % 48, plank = at / 48;
            if (y % 10 == 9 || at % 48 == 0) return Shade(Wood, .86);
            return Shade(Wood, .96 + Hash(row, plank) % 5 * .02);
        });

        DrawWalls(doorStep);

        // Rug, centred on the idle area. Its border uses the ComaApps colours.
        const int rugW = 116, rugH = 58;
        Top(32, 88, 32 + rugW, 88 + rugH, 0, (x, y) =>
        {
            int edge = Math.Min(Math.Min(x, rugW - 1 - x), Math.Min(y, rugH - 1 - y));
            return edge switch { 0 => 0xFF4B4470, 2 => x < rugW / 2 ? Orange : Violet, _ => (x / 6 + y / 6) % 2 == 0 ? 0xFF655C8F : 0xFF6B6296 };
        }, .3f);

        foreach (AgentKind a in OfficeLayout.Desks) Desk(a);
        Bookcase();
        WritingDesk();
        Easel();
        Sofa();
        CoffeeTable();
        Kitchenette();
        Plant(10, 12, 1.0);
        SeasonalFurniture();
    }

    private void DrawWalls(int doorStep)
    {
        const int d0 = OfficeLayout.DoorY0, d1 = OfficeLayout.DoorY1, dh = OfficeLayout.DoorHeight;
        const uint cap = 0xFFB9B4D6;
        Top(-4, -4, A, 0, Wall, (_, _) => cap);
        Top(-4, 0, 0, B, Wall, (_, _) => cap);
        FaceX(-4, 0, A, -4, Wall, (_, _) => 0xFF5C587F);
        FaceY(-4, 0, B, -4, Wall, (_, _) => 0xFF6A668F);

        // Left wall, with the doorway cut out of it.
        FaceX(0, B, 0, 0, Wall, (across, up) =>
        {
            int y = B - 1 - across;
            if (y >= d0 && y < d1 && up < dh) return 0;
            if (y >= d0 - 2 && y < d1 + 2 && up < dh + 2) return Trim;
            return WallPaint(WallL, up, y);
        });
        FaceX(d0, d1, 0, 0, dh, (_, up) => up < 6 ? 0xFFB98B63 : up < 7 ? 0xFFD9C7B4 : 0xFFFFE3B0, -500);
        DoorLeaf(doorStep);

        // Right wall.
        FaceY(0, A, 0, 0, Wall, (x, up) => WallPaint(WallR, up, x));
        Window(20, 46);
        Window(74, 46);
        Shelf(130, 164, 30);

        // ComaApps sign, sheared by the wall projection. Pixels are looked up mirrored when the picture is.
        FaceX(SignY1 - SignW - 1, SignY1 + 1, 0, SignZ1 - SignH - 1, SignZ1 + 1, (across, up) =>
        {
            if (across == 0 || across > SignW || up == 0 || up > SignH) return 0xFF3A3760;
            int u = view.FlipX ? SignW - across : across - 1;
            uint c = sign[(SignH - up) * SignW + u];
            return c != 0 ? c : 0xFF12111D;
        }, .5f);
    }

    private static uint WallPaint(uint c, int up, int along) =>
        up < 3 ? Trim : up == 3 ? Shade(c, .7) : up < 13 ? Shade(c, along % 12 == 0 ? .74 : .84) : up == 13 ? Shade(c, 1.12) : c;

    private void DoorLeaf(int step)
    {
        const int hinge = OfficeLayout.DoorY0, w = OfficeLayout.DoorY1 - OfficeLayout.DoorY0, h = OfficeLayout.DoorHeight;
        uint Panel(int along, int up, uint c)
        {
            if (along >= w - 4 && along < w - 2 && up is >= 14 and < 17) return 0xFFFFD27A;
            if (along < 1 || along >= w - 1 || up >= h - 1) return Shade(c, .8);
            bool inset = along >= 4 && along < w - 5 && (up is >= 4 and < 14 || up is >= 18 and < 30);
            return inset ? Shade(c, .88) : c;
        }
        if (step == 0) FaceX(hinge, hinge + w, 0, 0, h, (across, up) => Panel(w - 1 - across, up, 0xFFD9773F));
        else if (step == 2) FaceY(0, w, hinge, 0, h, (x, up) => Panel(x, up, 0xFFF08C4B), .5f);
        else
        {
            // Ajar: the leaf turned 25 degrees, one pixel column at a time.
            double sin = Math.Sin(25 * Math.PI / 180), cos = Math.Cos(25 * Math.PI / 180);
            for (int px = OriginX - hinge - w; px < OriginX - hinge; px++)
            {
                double s = (px + .5 - OriginX + hinge) / (sin - cos);
                if (s < 0 || s >= w) continue;
                double x = s * sin, y = hinge + s * cos;
                for (int up = 0; up < h; up++)
                    Plot(px, (int)Math.Floor(OriginY + (x + y) / 2 - up - .5), (float)(x + y + up), Panel((int)s, up, 0xFFE28144));
            }
        }
    }

    private void Window(int x0, int w)
    {
        FaceY(x0, x0 + w, 0, 20, 45, (x, up) =>
        {
            if (x < 2 || x >= w - 2 || up < 2 || up >= 23) return Trim;
            if (x == w / 2 || x == w / 2 - 1) return Trim;
            return Sky(x + x0, up);
        }, .4f);
        Box(x0 - 1, 0, 18, x0 + w + 1, 3, 20, ambience.Season == Season.Winter ? 0xFFFDFDFF : Trim);
    }

    private void Shelf(int x0, int x1, int z)
    {
        Box(x0, 0, z, x1, 7, z + 2, Oak);
        uint[] spines = [Orange, White, Violet, 0xFF4F9BE8, 0xFFE85D75, 0xFFFFD27A, Leaf];
        int x = x0 + 2;
        for (int i = 0; i < 7; i++)
        {
            int w = 2 + Hash(i, 5) % 2;
            Box(x, 1, z + 2, x + w, 6, z + 9 + Hash(i, 9) % 4, spines[i]);
            x += w;
        }
        Box(x1 - 8, 2, z + 2, x1 - 3, 6, z + 6, White);
        Box(x1 - 9, 1, z + 6, x1 - 2, 7, z + 11, Leaf);
    }

    private void Desk(AgentKind a)
    {
        int c = OfficeLayout.StationX(a);
        uint tint = Palette.Of(a).Accent;
        Shadow(c, 14, 23, 13, false);
        Shadow(c, 36, 8, 8, true);
        Box(c - 20, 4, 0, c - 18, 6, 11, Steel);
        Box(c - 20, 22, 0, c - 18, 24, 11, Steel);
        Box(c + 8, 4, 0, c + 20, 24, 11, White);
        PanelY(c + 9, c + 19, 24, 1, 10, (x, up) => up == 4 ? 0xFFB6B0C4 : up is 2 or 7 && x is > 2 and < 7 ? Steel : 0);
        Box(c - 22, 3, 11, c + 22, 26, 13, Oak);
        // Desk mat and keyboard.
        Box(c - 13, 13, 13, c + 11, 24, 13.5, tint);
        Box(c - 9, 16, 13, c + 5, 21, 15, White);
        Box(c + 7, 17, 13, c + 10, 20, 14.5, White);
        // Monitor.
        Box(c - 5, 6, 13, c + 5, 11, 14, Steel);
        Box(c - 1, 7, 14, c + 1, 9, 18, Steel);
        Box(c - 13, 7, 17, c + 13, 10, 33, Dark);
        // Mug.
        Box(c + 15, 17, 13, c + 19, 21, 18, tint);
        // Stool.
        Box(c - 5, 31, 0, c + 5, 41, 4, Shade(tint, .72));
        Box(c - 5, 31, 4, c + 5, 41, 6, tint);
    }

    private void Screen(AgentKind a, MiniPose? pose, int tick)
    {
        bool on = pose is not (null or MiniPose.Phone or MiniPose.Sleep);
        int c = OfficeLayout.StationX(a);
        uint tint = Palette.Of(a).Accent;
        PanelY(c - 12, c + 12, 10, 18, 32, (x, up) =>
        {
            if (!on) return x + up is 24 or 25 or 28 ? 0xFF41405F : 0xFF35344F;
            if (pose == MiniPose.Game) return GamePixel(x, up, tick, tint);
            int row = 13 - up;
            if (row == 0) return tint;
            if (row % 2 == 1 || x == 0 || x > 22) return 0xFF17172A;
            int line = row / 2 + tick / 4, indent = 1 + Hash(line, 1) % 3 * 2, len = 6 + Hash(line, 2) % 11;
            if (x < indent || x >= indent + len || (x - indent) % 6 == 5) return 0xFF17172A;
            int word = ((x - indent) / 6 + line) % 3;
            return word == 0 ? tint : word == 1 ? 0xFFD9DCEB : 0xFF7ED9A5;
        });
    }

    private void Sofa()
    {
        const uint c = 0xFFE07A5F;
        Shadow(16, 113, 14, 25, false);
        Box(4, 90, 2, 24, 136, 7, Shade(c, .82));
        Box(9, 95, 7, 24, 113, 10, c);
        Box(9, 113, 7, 24, 131, 10, c);
        Box(4, 90, 7, 9, 136, 17, c);
        Box(4, 90, 7, 24, 95, 13, c);
        Box(4, 131, 7, 24, 136, 13, c);
        Box(9, 97, 10, 13, 106, 17, 0xFFFFD27A);
        Box(9, 121, 10, 13, 130, 17, Violet);
    }

    private void CoffeeTable()
    {
        Shadow(45, 113, 9, 13, false);
        foreach (var (x, y) in new[] { (38, 103), (50, 103), (38, 121), (50, 121) }) Box(x, y, 0, x + 2, y + 2, 6, Steel);
        Box(37, 102, 6, 53, 124, 8, Oak);
        Box(41, 106, 8, 48, 112, 9, White);
        Box(42, 115, 8, 46, 119, 12, Orange);
    }

    private void Kitchenette()
    {
        Shadow(169, 152, 20, 10, false);
        Box(152, 145, 0, 186, 159, 13, White);
        PanelY(152, 186, 159, 0, 13, (x, up) => up < 2 ? Dark : x is 11 or 22 ? 0xFFB6B0C4 : up == 9 && x % 11 is > 3 and < 8 ? Steel : 0);
        Box(151, 144, 13, 187, 160, 15, 0xFF6D5A8E);
        Box(156, 147, 15, 166, 155, 26, Dark);
        PanelY(157, 165, 155, 16, 25, (x, up) => up == 7 ? (x is 1 or 3 ? Orange : 0xFF8D93A8) : up is > 0 and < 5 && x is > 1 and < 6 ? 0xFF0F0E19 : 0);
        Box(159, 155, 15, 162, 158, 18, White);
        Box(171, 149, 15, 174, 152, 19, Orange);
        Box(176, 149, 15, 179, 152, 19, 0xFF4F9BE8);
        Box(173, 154, 15, 176, 157, 19, Violet);
    }

    private void Plant(int x, int y, double k)
    {
        Shadow(x, y, 7, 7, true);
        Box(x - 5, y - 5, 0, x + 5, y + 5, 8, 0xFFF1E3D3);
        Box(x - 4, y - 4, 8, x + 4, y + 4, 8.5, 0xFF5B4036);
        // Leaves: rounded puffs, darkest first.
        (double X, double Y, double Z, double R)[] puffs = [(0, 0, 14, 7), (-4, 4, 17, 5), (4, -4, 17, 5), (0, 0, 22, 6), (3, 3, 13, 4)];
        var (tx, ty) = (x, y);
        foreach (var p in puffs)
        {
            double r = p.R * k, sx = OriginX + tx - ty + (p.X - p.Y), sy = OriginY + (tx + ty + p.X + p.Y) / 2 - 8 - (p.Z - 8) * k;
            for (int py = (int)(sy - r) - 1; py <= sy + r + 1; py++)
                for (int px = (int)(sx - r) - 1; px <= sx + r + 1; px++)
                {
                    double ex = px + .5 - sx, ey = py + .5 - sy, q = (ex * ex + ey * ey) / (r * r);
                    if (q > 1) continue;
                    double light = -ex - ey * 1.6;
                    uint c = q > .8 && light < 0 ? Shade(Leaf, .62) : light > r * .7 ? Shade(Leaf, 1.28) : light < -r * .5 ? Shade(Leaf, .8) : Leaf;
                    Plot(px, py, (float)(tx + ty + p.X + p.Y + p.Z), c);
                }
        }
    }

    /// <summary>Area-samples the logo into the sign once, then keeps hard-edged opaque pixels.</summary>
    private void FitLogo(uint[] src, int w, int h)
    {
        if (w <= 0 || h <= 0 || src.Length < w * h) throw new ArgumentException("Logo size does not match its pixels.");
        // Ignore transparent margins so the mark uses the whole sign.
        int l = w, t = h, r = -1, b = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (src[y * w + x] >> 24 > 24) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
        if (r < 0) return;
        double cw = r - l + 1, ch = b - t + 1, scale = Math.Max(cw / (SignW - 4), ch / (SignH - 4));
        int dw = Math.Max(1, (int)(cw / scale)), dh = Math.Max(1, (int)(ch / scale));
        for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
            {
                double sa = 0, sr = 0, sg = 0, sb = 0; int n = 0;
                int y1 = Math.Max((int)(t + y * scale) + 1, (int)(t + (y + 1) * scale)), x1 = Math.Max((int)(l + x * scale) + 1, (int)(l + (x + 1) * scale));
                for (int yy = (int)(t + y * scale); yy < y1 && yy <= b; yy++)
                    for (int xx = (int)(l + x * scale); xx < x1 && xx <= r; xx++, n++)
                    {
                        uint c = src[yy * w + xx]; double al = c >> 24;
                        sa += al; sr += (c >> 16 & 255) * al; sg += (c >> 8 & 255) * al; sb += (c & 255) * al;
                    }
                if (n == 0 || sa / n < 96) continue;
                sign[((SignH - dh) / 2 + y) * SignW + (SignW - dw) / 2 + x] =
                    0xFF000000 | (uint)(sr / sa) << 16 | (uint)(sg / sa) << 8 | (uint)(sb / sa);
            }
    }

    // ---- Minis --------------------------------------------------------------------------------------------

    private const int SpriteW = 40, SpriteH = 52, Mid = 19, Foot = 46;
    private readonly uint[] sprite = new uint[SpriteW * SpriteH];

    private void Dot(int x, int y, uint c)
    {
        if (c != 0 && x >= 0 && y >= 0 && x < SpriteW && y < SpriteH) sprite[y * SpriteW + x] = c;
    }

    private bool Solid(int x, int y) => x >= 0 && y >= 0 && x < SpriteW && y < SpriteH && sprite[y * SpriteW + x] != 0;

    private void Fill(int x0, int y0, int w, int h, uint c)
    {
        for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) Dot(x, y, c);
    }

    private void DrawMini(Mini m, int tick)
    {
        Array.Clear(sprite);
        var p = Palette.Of(m.Agent);
        Facing f = m.Facing;
        // Standing minis face the camera from every corner, and so does one who turns round with a phone.
        bool toViewer = m.Pose is MiniPose.Stand or MiniPose.Phone or MiniPose.Coffee or MiniPose.Stretch
            or MiniPose.Dance or MiniPose.Juggle or MiniPose.Pet or MiniPose.Treat or MiniPose.Throw or MiniPose.Duel or MiniPose.Ball or MiniPose.HighFive
            or MiniPose.Read or MiniPose.Notes or MiniPose.Recite or MiniPose.Sketch or MiniPose.Snap or MiniPose.Frame;
        if (toViewer && !m.Couch && f is (Facing.MinusX or Facing.MinusY)) f = (Facing)(((int)f + 2) % 4);
        bool towards = f is Facing.PlusX or Facing.PlusY;
        // Sprites are drawn looking to the viewer's right, then mirrored. Logos go on last, unmirrored.
        bool mirror = f is Facing.PlusY or Facing.MinusX;
        bool waiting = m.Pose == MiniPose.Wait, typing = m.Pose is MiniPose.Work or MiniPose.Game, stretch = m.Pose == MiniPose.Stretch, sits = m.Seated || m.Couch, asleep = m.Pose == MiniPose.Sleep;
        bool dance = m.Pose == MiniPose.Dance, kneel = m.Pose == MiniPose.Pet, lively = dance || kneel || m.Pose is MiniPose.Juggle or MiniPose.Treat or MiniPose.Throw or MiniPose.Duel or MiniPose.Ball or MiniPose.HighFive or MiniPose.Water;
        bool studio = m.Pose is MiniPose.Type or MiniPose.Paint or MiniPose.Retouch or MiniPose.Film or MiniPose.Recite or MiniPose.Snap or MiniPose.Frame;
        int step = m.Pose == MiniPose.Walk ? tick & 3 : dance ? (tick / 3 & 1) * 2 + 1 : 0;
        int bob = m.Pose == MiniPose.Walk ? step & 1 : dance ? (tick % 3 == 0 ? 0 : 1) : m.Pose == MiniPose.Done || m.Mood == Mood.Cheer ? (tick / 2) & 1 : 0;
        uint shade = Shade(p.Hoodie, .8), deep = Shade(p.Hoodie, .66), light = Shade(p.Hoodie, 1.12);

        // Legs. Row numbers count down the sprite; Foot is the first row below the shoes.
        int hip = sits ? Foot : kneel ? Foot - 3 : Foot - 5;
        if (sits)
        {
            Fill(Mid - 4, Foot - 1, 9, 2, p.Pants);
            if (towards) { Fill(Mid - 4, Foot + 1, 3, 3, p.Pants); Fill(Mid + 2, Foot + 1, 3, 3, p.Pants); Fill(Mid - 4, Foot + 4, 4, 1, p.Shoes); Fill(Mid + 2, Foot + 4, 4, 1, p.Shoes); }
        }
        else
        {
            Fill(Mid - 4, hip - 1, 9, 2, p.Pants);
            Leg(Mid - 4, step == 1 ? 2 : 0);
            Leg(Mid + 1, step == 3 ? 2 : 0);
        }
        void Leg(int x, int lift)
        {
            Fill(x, hip, 3, Foot - 1 - hip - lift, p.Pants);
            Fill(x, Foot - 1 - lift, towards ? 4 : 3, 1, p.Shoes);
        }

        // Hoodie.
        int body = hip - 10 - bob;
        Fill(Mid - 5, body, 11, 10, p.Hoodie);
        Fill(Mid + 5, body + 1, 1, 9, shade);
        Fill(Mid - 5, body + 9, 11, 1, shade);
        Arm(false);
        Arm(true);
        void Arm(bool right)
        {
            int x = right ? Mid + 6 : Mid - 7, inner = right ? Mid + 5 : Mid - 5;
            if (waiting && right || stretch || lively || studio) return;
            uint c = right ? shade : light;
            int swing = m.Pose == MiniPose.Walk ? (step == 1 ? 1 : step == 3 ? -1 : 0) * (right ? 1 : -1) : 0;
            if (typing)
            {
                int press = ((tick + (right ? 1 : 0)) & 1);
                Fill(x, body + 1, 2, 6, c);
                if (towards) { Fill(right ? Mid + 3 : Mid - 5, body + 8 + press, 3, 2, p.Skin); Fill(x, body + 7, 2, 2, c); }
                else Fill(x + (right ? 1 : 0), body + 4 + press, 1, 3, p.Skin);
            }
            else
            {
                Fill(x, body + 1 + (swing < 0 ? 1 : 0), 2, 7, c);
                Fill(x, body + 8 + swing, 2, 2, p.Skin);
            }
            Fill(inner, body + 2, 1, 6, deep);
        }

        // Head. Waiting always looks at the viewer, even when the body faces the desk.
        bool face = towards || waiting;
        string[] head = face ? (m.Extra ? Palette.HoodFront : p.Front) : m.Extra ? Palette.HoodBack : p.Back;
        // A failed test hangs the head a little.
        int top = body - head.Length + (asleep ? 4 : m.Mood == Mood.Slump || m.Pose == MiniPose.Phone ? 2 : 1);
        for (int y = 0; y < head.Length; y++)
            for (int x = 0; x < 13; x++)
            {
                uint c = head[y][x] switch
                {
                    'h' => p.Hair, 'H' => Shade(p.Hair, 1.35), 'd' => Shade(p.Hair, .75),
                    's' => p.Skin, 'S' => Shade(p.Skin, .82), 'b' => p.Blush, 'x' => p.Accent,
                    'c' => p.Hoodie, 'C' => light, 'q' => shade,
                    'e' => Ink, 'g' => 0xFFF6E3A8, _ => 0u,
                };
                if (head[y][x] == 'e' && (m.Blink || asleep)) c = y > 0 && head[y - 1][x] == 'e' ? Ink : p.Skin;
                Dot(Mid - 6 + x, top + y, c);
            }
        if (ambience.Season == Season.Winter) SantaHat(top);
        if (dance) Headphones(top, p.Accent);
        if (face)
        {
            uint mouth = 0xFF8C3B45;
            if (m.Talk && m.Pose is MiniPose.Work or MiniPose.Wait or MiniPose.Stand || m.Pose == MiniPose.Recite) Fill(Mid + 1, top + 9 + (tick / 2 & 1), 2, 2 - (tick / 2 & 1), mouth);
            else if (m.Pose is MiniPose.Done or MiniPose.HighFive or MiniPose.Dance or MiniPose.Pet or MiniPose.Treat or MiniPose.Throw) { Dot(Mid, top + 9, mouth); Dot(Mid + 3, top + 9, mouth); Fill(Mid + 1, top + 10, 2, 1, mouth); }
            else Fill(Mid + 1, top + 10, 2, 1, Shade(p.Skin, .62));
        }

        // Raised hand, waving slowly, clear of the hair.
        if (waiting)
        {
            int wave = tick / 3 & 1;
            Fill(Mid + 5, body + 1, 3, 3, shade);
            Fill(Mid + 7, body - 7, 3, 10, p.Hoodie);
            Fill(Mid + 9, body - 7, 1, 10, shade);
            Fill(Mid + 7, body - 8, 3, 1, deep);
            Fill(Mid + 7 + wave, body - 12, 3, 4, p.Skin);
            Dot(Mid + 6 + wave, body - 10, p.Skin);
            Dot(Mid + 7 + wave, body - 13, p.Skin);
            Dot(Mid + 9 + wave, body - 13, p.Skin);
        }

        if (lively) PlayArms(m, body, tick, p.Hoodie, shade, deep, p.Skin);
        if (studio) StudioArms(m, body, tick, p.Hoodie, shade, p.Skin);
        if (stretch) DrawStretch(body, tick, p.Hoodie, shade, deep, p.Skin);

        var (wx, wy) = (m.X, m.Y);
        int sx = (int)Math.Round(OriginX + wx - wy), ground = (int)Math.Round(OriginY + (wx + wy) / 2);
        if (!sits) MiniShadow(sx, ground, (float)(wx + wy));
        int baseRow = ground - (m.Couch ? 10 : m.Seated ? 6 : 0);
        float near = (float)(wx + wy) + 4 + (m.Couch ? 16 : m.Seated ? 6 : 0);

        // A dark outline one pixel wide keeps the mini readable on any furniture.
        for (int y = 0; y < SpriteH; y++)
            for (int x = 0; x < SpriteW; x++)
            {
                uint c = sprite[y * SpriteW + x];
                if (c == 0 && (Solid(x - 1, y) || Solid(x + 1, y) || Solid(x, y - 1) || Solid(x, y + 1))) c = Ink;
                if (c != 0) Plot(sx + (mirror ? Mid - x : x - Mid), baseRow + y - Foot, near + Foot - y, c);
            }

        // Logo on the chest, and as a back print, so the agent can be told apart from either side.
        for (int y = 0; y < 7; y++)
            for (int x = 0; x < 7; x++)
            {
                char mark = p.Logo[y][view.FlipX ? 6 - x : x];
                if (mark == '.') continue;
                int row = body + 2 + y;
                Plot(sx + x - 3, baseRow + row - Foot, near + Foot - row + .5f, mark == '1' ? p.LogoMain : p.LogoLight);
            }
        DrawProps(m, sx, baseRow + body - Foot, near + 8, mirror, tick);
        if (!m.Couch || towards) StudioProps(m, sx, baseRow + body - Foot, near + 8, mirror, tick);
        if (!m.Couch || towards) PlayProps(m, sx, baseRow + body - Foot, near + 8, mirror, tick);
        if (asleep) DrawSnooze(sx, baseRow + top - Foot, near, tick);
        DrawMood(m.Mood, sx, baseRow + top - Foot, near, tick);
    }

    private void MiniShadow(int sx, int sy, float d)
    {
        for (int y = -3; y <= 3; y++)
            for (int x = -8; x <= 8; x++)
            {
                if (x * x + y * y * 6 > 60) continue;
                int px = view.FlipX ? Width - 1 - sx - x : sx + x, py = sy + y;
                if (px < 0 || py < 0 || px >= Width || py >= Height) continue;
                int i = py * Width + px;
                // Floor and rug only: anything raised here has more depth than the ground does.
                if (depth[i] > d + 2 * y + 2) continue;
                if (color[i] != 0) color[i] = Shade(color[i], .74);
            }
    }

    private const uint Ink = 0xFF1B1830;

    // ---- Bubbles ------------------------------------------------------------------------------------------

    private void DrawBubbles(IReadOnlyList<Mini> minis)
    {
        var placed = new List<(int X, int Y, int W, int H)>();
        var order = Enumerable.Range(0, minis.Count).OrderBy(i => { var (x, y) = (minis[i].X, minis[i].Y); return x + y; });
        foreach (int i in order)
        {
            var m = minis[i];
            var (wx, wy) = (m.X, m.Y);
            int cx = (int)Math.Round(OriginX + wx - wy), top = (int)Math.Round(OriginY + (wx + wy) / 2) - 28;
            if (view.FlipX) cx = Width - 1 - cx;
            if (m.Mood == Mood.Slump) top -= 9; // Room for the cloud.
            hitId = (byte)(i + 1);
            if (m.Badge > 0) DrawBadge(cx, top, "+" + Math.Min(m.Badge, 99), Palette.Of(m.Agent).Accent);
            if (string.IsNullOrWhiteSpace(m.Bubble)) continue;

            string text = PixelFont.Clip(m.Bubble.Trim(), 92);
            int w = PixelFont.Measure(text) + 8, h = 13;
            // The bubble of the artist grows away from the easel.
            int aside = m.Pose is MiniPose.Paint or MiniPose.Retouch or MiniPose.Film ? (view.FlipX ? -1 : 1) * (w / 2 - 6) : 0;
            cx += aside;
            int x = Math.Clamp(cx - w / 2, 0, Width - w), y = Math.Max(0, top - h - 5);
            bool Clear(int ax, int ay) => placed.TrueForAll(r => ax >= r.X + r.W + 1 || ax + w + 1 <= r.X || ay >= r.Y + r.H + 1 || ay + h + 1 <= r.Y);
            // Slide sideways first, since that keeps the tail short, then move up.
            for (int lift = 0; lift < 60 && !Clear(x, y); lift += 2)
            {
                int ty = Math.Max(0, top - h - 5 - lift), found = -1;
                for (int s = 0; s <= w / 2 - 6 && found < 0; s++)
                {
                    int right = Math.Clamp(cx - w / 2 + s, 0, Width - w), left = Math.Clamp(cx - w / 2 - s, 0, Width - w);
                    if (Clear(right, ty)) found = right; else if (Clear(left, ty)) found = left;
                }
                if (found >= 0) (x, y) = (found, ty);
            }
            placed.Add((x, y, w, h));
            var (paper, ink) = m.Pose switch
            {
                MiniPose.Wait => (0xFFFFCB57u, 0xFF3B2408u),
                MiniPose.Done => (0xFF8FE3AEu, 0xFF0F3B25u),
                MiniPose.Game or MiniPose.Phone or MiniPose.Sleep when m.Seated => (0xFFCFC8E8u, 0xFF2B2A40u),
                _ => (0xFFFBF8FFu, 0xFF2B2A40u),
            };
            int tail = Math.Clamp(cx - aside, x + 4, x + w - 5);
            for (int yy = 0; yy < h; yy++)
                for (int xx = 0; xx < w; xx++)
                {
                    int ex = Math.Min(xx, w - 1 - xx), ey = Math.Min(yy, h - 1 - yy);
                    if (ex + ey < 2) continue;
                    Over(x + xx, y + yy, ex == 0 || ey == 0 || ex + ey == 2 ? Ink : paper);
                }
            for (int t = 0; t < 3; t++)
                for (int s = -3 + t; s <= 3 - t; s++)
                    Over(tail + s, y + h - 1 + t, Math.Abs(s) == 3 - t ? Ink : paper);
            Over(tail, y + h + 2, Ink);
            PixelFont.Draw(text, x + 4, y + 2, (px, py) => Over(px, py, ink));
        }
        hitId = 0;
    }

    private void DrawBadge(int cx, int top, string text, uint c)
    {
        int w = PixelFont.Measure(text) + 5, x = Math.Clamp(cx + 9, 0, Width - w), y = top + 14;
        for (int yy = 0; yy < 11; yy++)
            for (int xx = 0; xx < w; xx++)
            {
                bool edge = xx == 0 || yy == 0 || xx == w - 1 || yy == 10;
                if ((xx == 0 || xx == w - 1) && (yy == 0 || yy == 10)) continue;
                Over(x + xx, y + yy, edge ? Ink : c);
            }
        PixelFont.Draw(text, x + 3, y + 2, (px, py) => Over(px, py, Ink));
    }

    /// <summary>Writes straight to the finished picture: never mirrored, always on top.</summary>
    private void Over(int px, int py, uint c)
    {
        if (px < 0 || py < 0 || px >= Width || py >= Height) return;
        color[py * Width + px] = c;
        hit[py * Width + px] = hitId;
    }
}
