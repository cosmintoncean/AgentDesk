namespace AgentDesk.Art;

/// <summary>3x5 capitals for the nameplates and the whiteboard. Every glyph advances four pixels.</summary>
internal static class TinyFont
{
    // Five rows of three pixels, packed as octal digits from top to bottom: 4 is left, 2 is middle, 1 is right.
    private const string Table = "a25755 b65656 c34443 d65556 e74647 f74644 g34553 h55755 i72227 j11152 k55655 l44447 m57755 n65555 o25552 " +
        "p65644 q25573 r65655 s34216 t72222 u55557 v55552 w55775 x55255 y55222 z71247 " +
        "075557 126227 271747 371717 455711 574717 674757 771122 875757 975717 -00700 .00002 _00007";
    private static readonly Dictionary<char, string> Glyphs = Table.Split(' ').ToDictionary(g => g[0], g => g[1..]);

    public static int Measure(string text) => Math.Max(0, text.Length * 4 - 1);

    public static string Clip(string text, int width) => Measure(text) <= width ? text : text[..((width + 1) / 4)];

    public static void Draw(string text, int x, int y, Action<int, int> plot)
    {
        foreach (char c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                string rows = Glyphs.GetValueOrDefault(char.ToLowerInvariant(c)) ?? Glyphs['-'];
                for (int r = 0; r < 5; r++)
                    for (int b = 0; b < 3; b++)
                        if ((rows[r] - '0' & 4 >> b) != 0) plot(x + b, y + r);
            }
            x += 4;
        }
    }
}
