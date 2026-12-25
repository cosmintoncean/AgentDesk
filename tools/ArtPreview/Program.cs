// Renders the office without Windows: dotnet run --project tools/ArtPreview -- <logo.png> <output folder>
using System.Buffers.Binary;
using System.IO.Compression;
using AgentDesk.Art;
using static AgentDesk.Art.AgentKind;

if (args.Length < 2) { Console.Error.WriteLine("usage: ArtPreview <logo.png> <output folder>"); return 1; }
var (logo, lw, lh) = Png.Read(args[0]);
string dir = args[1];
Directory.CreateDirectory(dir);
var art = new OfficeArt(logo, lw, lh);
const int W = OfficeArt.Width, H = OfficeArt.Height;

Mini Seat(AgentKind a, MiniPose pose, string text) { var s = OfficeLayout.Seat(a); return new(a, s.X, s.Y, s.Facing, pose) { Seated = true, Bubble = text }; }
Mini Idle(AgentKind a, string text, bool extra = false) { var s = OfficeLayout.Idle(a, extra); return new(a, s.X, s.Y, s.Facing, MiniPose.Stand) { Extra = extra, Bubble = text }; }

Mini[] busy = [Seat(Codex, MiniPose.Work, "editing files"), Seat(Claude, MiniPose.Wait, "?"), Seat(Grok, MiniPose.Done, "done")];
Mini[] idle = [Idle(Codex, "agentdesk") with { Badge = 2 }, Idle(Claude, "idle"), Idle(Grok, "my-website")];
Mini[] full = [Seat(Codex, MiniPose.Wait, "permission"), Seat(Claude, MiniPose.Work, "running command") with { Badge = 1 }, Idle(Grok, "idle"),
    Idle(Codex, "", true), Idle(Claude, "", true), Idle(Grok, "", true)];
var views = new (string Name, OfficeView View)[] { ("default", new(false)), ("flipx", new(true)) };
int bad = 0;
foreach (var (name, view) in views)
    foreach (var (scene, minis) in new[] { ("busy", busy), ("idle", idle), ("full", full), ("empty", Array.Empty<Mini>()) })
    {
        uint[] px = art.Render(minis, view, 0, 5);
        if (px.Any(p => p >> 24 is not (0 or 255))) { bad++; Console.WriteLine($"{name}/{scene}: partial alpha"); }
        Png.Write(Path.Combine(dir, $"{name}-{scene}.png"), px, W, H, 2);
        for (int i = 0; i < minis.Length; i++)
        {
            int area = 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (art.HitTest(x, y) == i) area++;
            if (area < 200) { bad++; Console.WriteLine($"{name}/{scene}: {minis[i].Agent} has only {area} clickable pixels"); }
        }
    }

// Times of day, seasons, moods, nameplates and the whiteboard.
Mini Plated(Mini m, string plate) => m with { Plate = plate };
Mini[] team = [Plated(Seat(Codex, MiniPose.Work, "tests passed") with { Mood = Mood.Cheer }, "agentdesk"), Plated(Seat(Claude, MiniPose.Work, "tests failed") with { Mood = Mood.Slump }, "my-site"),
    Plated(Seat(Grok, MiniPose.Wait, "approve bash 6m"), "x9"), Idle(Codex, "", true)];
BoardRow[] rows = [new(12, 8, 1), new(7, 23, 0), new(0, 0, 14)];
foreach (var (name, view) in views)
    foreach (var (when, around) in new[] { ("day", new Ambience(12, Season.None)), ("dawn", new Ambience(7, Season.None)), ("winter", new Ambience(22, Season.Winter)), ("halloween", new Ambience(18, Season.Halloween)) })
    {
        uint[] px = art.Render(team, view, 0, 5, around, rows);
        if (px.Any(p => p >> 24 is not (0 or 255))) { bad++; Console.WriteLine($"{name}/{when}: partial alpha"); }
        int board = 0;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (art.HitsBoard(x, y)) board++;
        if (board < 300) { bad++; Console.WriteLine($"{name}/{when}: whiteboard has only {board} clickable pixels"); }
        Png.Write(Path.Combine(dir, $"{name}-{when}.png"), px, W, H, 2);
    }

// Pastimes, and what an agent does at its limit.
Mini Rest(AgentKind a, Spot s, MiniPose pose, bool couch = false) => new(a, s.X, s.Y, s.Facing, pose) { Couch = couch, Bubble = pose == MiniPose.Sleep ? null : "idle" };
foreach (var (name, view) in views)
    foreach (var (scene, minis) in new[]
    {
        ("limit", new[] { Seat(Codex, MiniPose.Game, "limit until 21:49"), Seat(Claude, MiniPose.Phone, "limit until 18:00"), Seat(Grok, MiniPose.Sleep, "limit reached") }),
        ("rest1", [Rest(Codex, OfficeLayout.Sofa(0), MiniPose.Sit, true), Rest(Claude, OfficeLayout.Sofa(1), MiniPose.Sleep, true), Rest(Grok, OfficeLayout.Coffee, MiniPose.Coffee)]),
        ("rest2", [Rest(Codex, OfficeLayout.Window(true), MiniPose.Gaze), Rest(Claude, OfficeLayout.Whiteboard, MiniPose.Gaze), Idle(Grok, "idle") with { Pose = MiniPose.Stretch }]),
        ("rest3", [Rest(Codex, OfficeLayout.Chat(false), MiniPose.Stand) with { Talk = true }, Rest(Claude, OfficeLayout.Chat(true), MiniPose.Stand), Rest(Grok, OfficeLayout.Sofa(0), MiniPose.Phone, true)]),
    })
    {
        uint[] px = art.Render(minis, view, 0, 11, new Ambience(14, Season.None), rows);
        if (px.Any(p => p >> 24 is not (0 or 255))) { bad++; Console.WriteLine($"{name}/{scene}: partial alpha"); }
        for (int i = 0; i < minis.Length; i++)
        {
            int area = 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (art.HitTest(x, y) == i) area++;
            if (area < 200) { bad++; Console.WriteLine($"{name}/{scene}: {minis[i].Agent} has only {area} clickable pixels"); }
        }
        Png.Write(Path.Combine(dir, $"{name}-{scene}.png"), px, W, H, 2);
    }

// Play, and the cat.
Mini Pair(AgentKind a, bool second, MiniPose pose, int beat, int? hand = null)
{
    var s = OfficeLayout.Chat(second);
    return new(a, s.X, s.Y, s.Facing, pose) { Beat = beat, Lead = !second, Hand = hand, Bubble = pose == MiniPose.Duel ? null : "idle" };
}
Animal On(double x, double y, double z, Facing f, AnimalPose pose, bool happy = false) => new(AnimalKind.Cat, x, y, z, f, pose) { Happy = happy };
foreach (var (name, view) in views)
{
    const Facing kneel = Facing.PlusX;
    foreach (var (scene, minis, cat) in new (string, Mini[], Animal)[]
    {
        ("play1", [Pair(Codex, false, MiniPose.Duel, 14, 0), Pair(Claude, true, MiniPose.Duel, 14, 2), Idle(Grok, "idle") with { Pose = MiniPose.Dance }], On(95, 19, 13.5, Facing.PlusY, AnimalPose.Sit)),
        ("play2", [Pair(Codex, false, MiniPose.Ball, 4), Pair(Claude, true, MiniPose.Ball, 4), Idle(Grok, "idle") with { Pose = MiniPose.Juggle }], On(45, 109, 9, Facing.PlusX, AnimalPose.Sleep)),
        ("play3", [Pair(Codex, false, MiniPose.HighFive, 5), Pair(Claude, true, MiniPose.HighFive, 5), new(Grok, 142, 68, kneel, MiniPose.Pet)], On(150, 60, 0, Facing.PlusX, AnimalPose.Sit, true)),
        ("play4", [Rest(Codex, OfficeLayout.Sofa(0), MiniPose.Guitar, true), Rest(Claude, OfficeLayout.Plant, MiniPose.Water), Pair(Grok, true, MiniPose.Duel, 14, 1)], On(110, 70, 0, Facing.PlusX, AnimalPose.Walk)),
        ("dog1", [Idle(Codex, "idle"), Rest(Claude, OfficeLayout.Coffee, MiniPose.Coffee), new(Grok, 122, 126, kneel, MiniPose.Pet)], On(130, 118, 0, Facing.PlusX, AnimalPose.Sit, true) with { Kind = AnimalKind.Dog }),
        ("dog2", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "idle")], On(46, 80, 0, Facing.PlusX, AnimalPose.Sleep) with { Kind = AnimalKind.Dog }),
        ("trick-scratch", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Scratch) with { Kind = AnimalKind.Dog }),
        ("trick-roll", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Roll) with { Kind = AnimalKind.Dog }),
        ("trick-spin", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Spin) with { Kind = AnimalKind.Dog }),
        ("trick-bow", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Bow) with { Kind = AnimalKind.Dog }),
        ("trick-chew", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Chew) with { Kind = AnimalKind.Dog }),
        ("trick-bark", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Bark) with { Kind = AnimalKind.Dog }),
        ("trick-howl", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Howl) with { Kind = AnimalKind.Dog }),
        ("trick-beg", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Beg) with { Kind = AnimalKind.Dog }),
        ("dog5", [Idle(Codex, "idle"), Idle(Claude, "idle"), new(Grok, 142, 68, kneel, MiniPose.Treat)], On(150, 60, 0, Facing.PlusY, AnimalPose.Beg) with { Kind = AnimalKind.Dog }),
        ("dog6", [Idle(Codex, "idle"), Idle(Claude, "idle"), new(Grok, 142, 68, kneel, MiniPose.Throw)], On(100, 70, 0, Facing.MinusX, AnimalPose.Walk) with { Kind = AnimalKind.Dog, Ball = (120, 78, 20) }),
        ("dog7", [Idle(Codex, "idle"), Idle(Claude, "idle"), new(Grok, 138, 70, Facing.PlusX, MiniPose.Walk)], On(120, 70, 0, Facing.PlusX, AnimalPose.Walk) with { Kind = AnimalKind.Dog, Leash = (138, 70) }),
        ("dog8", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Walk) with { Kind = AnimalKind.Dog, Carries = true }),
        ("dog4", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "")], On(46, 58, 0, Facing.PlusX, AnimalPose.Sit) with { Kind = AnimalKind.Dog }),
        ("dog3", [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "idle")], On(132, 70, 0, Facing.PlusX, AnimalPose.Walk) with { Kind = AnimalKind.Dog }),
    })
    {
        uint[] px = art.Render(minis, view, 0, 17, new Ambience(14, Season.None), rows, cat);
        if (px.Any(p => p >> 24 is not (0 or 255))) { bad++; Console.WriteLine($"{name}/{scene}: partial alpha"); }
        int[] area = new int[4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (art.HitsAnimal(x, y)) area[3]++;
                else if (art.HitTest(x, y) is >= 0 and var i) area[i]++;
        for (int i = 0; i < 3; i++) if (area[i] < 200) { bad++; Console.WriteLine($"{name}/{scene}: {minis[i].Agent} has only {area[i]} clickable pixels"); }
        if (area[3] < 60) { bad++; Console.WriteLine($"{name}/{scene}: the cat has only {area[3]} clickable pixels"); }
        Png.Write(Path.Combine(dir, $"{name}-{scene}.png"), px, W, H, 2);
    }
}

// The writer at the typewriter and the artist at the easel, at work and off duty, with everyone else around.
Mini At(AgentKind a, MiniPose pose, string text) { var s = OfficeLayout.Seat(a); return new(a, s.X, s.Y, s.Facing, pose) { Seated = a != ComfyUI, Bubble = text }; }
foreach (var (name, view) in views)
    foreach (var (scene, moment, minis) in new[]
    {
        ("studio1", 60, new[] { Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "idle"), At(Ollama, MiniPose.Type, "writing"), At(ComfyUI, MiniPose.Paint, "painting") }),
        ("studio2", 160, [Seat(Codex, MiniPose.Work, "thinking"), Seat(Claude, MiniPose.Work, "thinking"), Seat(Grok, MiniPose.Work, "thinking"), At(Ollama, MiniPose.Type, "writing"), At(ComfyUI, MiniPose.Paint, "painting")]),
        ("studio3", 285, [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "idle"), At(Ollama, MiniPose.Type, "loading model"), At(ComfyUI, MiniPose.Retouch, "editing image")]),
        ("studio4", 374, [Idle(Codex, "", true), Idle(Claude, "", true), Idle(Grok, "", true), At(Ollama, MiniPose.Type, "writing"), At(ComfyUI, MiniPose.Film, "making video")]),
        ("studio5", 23, [Idle(Codex, "idle"), Idle(Claude, "idle"), Idle(Grok, "idle"), Idle(Ollama, "idle"), Idle(ComfyUI, "idle")]),
        ("hobby1", 40, [Idle(Ollama, "idle") with { Pose = MiniPose.Read }, Idle(ComfyUI, "idle") with { Pose = MiniPose.Sketch }]),
        ("hobby2", 100, [Idle(Ollama, "idle") with { Pose = MiniPose.Notes }, Idle(ComfyUI, "idle") with { Pose = MiniPose.Snap }]),
        ("hobby3", 82, [Idle(Ollama, "idle") with { Pose = MiniPose.Recite, Talk = true }, Idle(ComfyUI, "idle") with { Pose = MiniPose.Snap }]),
        ("hobby4", 5, [Rest(Ollama, OfficeLayout.Sofa(0), MiniPose.Read, true), Idle(ComfyUI, "idle") with { Pose = MiniPose.Frame }]),
        ("wrap", 5, [At(Ollama, MiniPose.Done, "done"), At(ComfyUI, MiniPose.Done, "done")]),
    })
    {
        uint[] px = art.Render(minis, view, 0, moment, new Ambience(14, Season.None), rows);
        if (px.Any(p => p >> 24 is not (0 or 255))) { bad++; Console.WriteLine($"{name}/{scene}: partial alpha"); }
        for (int i = 0; i < minis.Length; i++)
        {
            int area = 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (art.HitTest(x, y) == i) area++;
            if (area < 200) { bad++; Console.WriteLine($"{name}/{scene}: {minis[i].Agent} has only {area} clickable pixels"); }
        }
        Png.Write(Path.Combine(dir, $"{name}-{scene}.png"), px, W, H, 2);
    }

// Outside minis must be hidden by the wall, in every view.
foreach (var (name, view) in views)
{
    var o = OfficeLayout.Outside;
    art.Render([new Mini(Claude, o.X, o.Y, o.Facing, MiniPose.Stand)], view, 0, 0);
    int seen = 0;
    for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (art.HitTest(x, y) == 0) seen++;
    if (seen > 0) { bad++; Console.WriteLine($"{name}: absent mini shows {seen} pixels"); }
}

// Walk-in, work, wait, done, idle and leave, at 8 frames a second.
Directory.CreateDirectory(Path.Combine(dir, "anim"));
var anim = views[0].View;
var outside = OfficeLayout.Outside;
int frame = 0;
void Emit(Mini m, double door)
{
    Mini[] all = [m with { Blink = frame % 27 == 0 }, Seat(Codex, MiniPose.Work, "thinking"), Idle(Grok, "idle") with { Blink = frame % 31 == 4 }];
    Png.Write(Path.Combine(dir, "anim", $"{frame:000}.png"), art.Render(all, anim, door, frame), W, H, 2);
    frame++;
}
void Walk(Spot from, Spot to)
{
    var path = OfficeLayout.Route(from, to);
    for (int i = 1; i < path.Count; i++)
    {
        double dx = path[i].X - path[i - 1].X, dy = path[i].Y - path[i - 1].Y;
        int n = Math.Max(1, (int)Math.Ceiling((Math.Abs(dx) + Math.Abs(dy)) / 5));
        for (int k = 0; k < n; k++)
        {
            double x = path[i - 1].X + dx * k / n, y = path[i - 1].Y + dy * k / n;
            double door = Math.Clamp((30 - Math.Abs(x)) / 12, 0, 1);
            Emit(new Mini(Claude, x, y, OfficeLayout.Heading(dx, dy), MiniPose.Walk), door);
        }
    }
}
Walk(outside, OfficeLayout.Seat(Claude));
for (int i = 0; i < 20; i++) Emit(Seat(Claude, MiniPose.Work, "editing files"), 0);
for (int i = 0; i < 20; i++) Emit(Seat(Claude, MiniPose.Wait, "?") with { Talk = i > 10 }, 0);
for (int i = 0; i < 10; i++) Emit(Seat(Claude, MiniPose.Done, "done"), 0);
Walk(OfficeLayout.Seat(Claude), OfficeLayout.Idle(Claude));
for (int i = 0; i < 12; i++) Emit(Idle(Claude, "agentdesk"), 0);
Walk(OfficeLayout.Idle(Claude), outside);

var clock = System.Diagnostics.Stopwatch.StartNew();
for (int i = 0; i < 200; i++) art.Render(full, anim, 0, i);
Console.WriteLine($"{frame} animation frames, {clock.Elapsed.TotalMilliseconds / 200:0.00} ms per render, {bad} problems");
return bad == 0 ? 0 : 2;

/// <summary>Just enough PNG for 8-bit, non-interlaced images.</summary>
static class Png
{
    public static (uint[] Pixels, int Width, int Height) Read(string path)
    {
        byte[] f = File.ReadAllBytes(path);
        int w = 0, h = 0, type = 0;
        byte[] plte = [], trns = [];
        var idat = new MemoryStream();
        for (int p = 8; p + 8 <= f.Length;)
        {
            int n = BinaryPrimitives.ReadInt32BigEndian(f.AsSpan(p));
            var data = f.AsSpan(p + 8, n);
            switch (System.Text.Encoding.ASCII.GetString(f, p + 4, 4))
            {
                case "IHDR":
                    w = BinaryPrimitives.ReadInt32BigEndian(data); h = BinaryPrimitives.ReadInt32BigEndian(data[4..]); type = data[9];
                    if (data[8] != 8 || data[12] != 0) throw new NotSupportedException("Save the logo as an 8-bit, non-interlaced PNG.");
                    break;
                case "PLTE": plte = data.ToArray(); break;
                case "tRNS": trns = data.ToArray(); break;
                case "IDAT": idat.Write(data); break;
            }
            p += n + 12;
        }
        int bpp = type switch { 0 or 3 => 1, 4 => 2, 2 => 3, _ => 4 }, stride = w * bpp;
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        byte[] prev = new byte[stride], row = new byte[stride];
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
        {
            int filter = z.ReadByte();
            z.ReadExactly(row);
            for (int i = 0; i < stride; i++)
            {
                int a = i >= bpp ? row[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0, pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
                row[i] += (byte)(filter switch { 1 => a, 2 => b, 3 => (a + b) / 2, 4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c, _ => 0 });
            }
            for (int x = 0; x < w; x++)
            {
                int i = x * bpp, v = row[i];
                px[y * w + x] = type switch
                {
                    3 => Pack(v < trns.Length ? trns[v] : 255, plte[v * 3], plte[v * 3 + 1], plte[v * 3 + 2]),
                    0 => Pack(255, v, v, v),
                    4 => Pack(row[i + 1], v, v, v),
                    _ => Pack(type == 6 ? row[i + 3] : 255, v, row[i + 1], row[i + 2]),
                };
            }
            (prev, row) = (row, prev);
        }
        return (px, w, h);
        static uint Pack(int a, int r, int g, int b) => (uint)a << 24 | (uint)r << 16 | (uint)g << 8 | (uint)b;
    }

    public static void Write(string path, uint[] px, int w, int h, int scale)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
        {
            var row = new byte[1 + w * scale * 4];
            for (int y = 0; y < h * scale; y++)
            {
                for (int x = 0; x < w * scale; x++)
                {
                    uint c = px[y / scale * w + x / scale];
                    (row[1 + x * 4], row[2 + x * 4], row[3 + x * 4], row[4 + x * 4]) = ((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24));
                }
                z.Write(row);
            }
        }
        using var f = File.Create(path);
        f.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, w * scale);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), h * scale);
        head[8] = 8; head[9] = 6;
        Chunk("IHDR", head); Chunk("IDAT", raw.ToArray()); Chunk("IEND", []);
        void Chunk(string name, byte[] data)
        {
            byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(name), .. data];
            var n = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(n, data.Length); f.Write(n);
            f.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(n, Crc(body)); f.Write(n);
        }
    }

    private static uint Crc(byte[] data)
    {
        uint c = uint.MaxValue;
        foreach (byte b in data) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; }
        return ~c;
    }
}
