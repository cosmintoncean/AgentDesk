using System.Text;

namespace AgentDesk.Art;

/// <summary>Proportional 9-row pixel font for bubbles and badges. Upper case draws as lower case.</summary>
internal static class PixelFont
{
    // Glyph rows run top to bottom. Short letters start at row 2; rows 7 and 8 are descenders.
    private static readonly Dictionary<char, string[]> Glyphs = Load("""
        a 2 .##. ...# .### #..# .###
        b 0 #... #... ###. #..# #..# #..# ###.
        c 2 .## #.. #.. #.. .##
        d 0 ...# ...# .### #..# #..# #..# .###
        e 2 .##. #..# #### #... .###
        f 0 .## .#. ### .#. .#. .#. .#.
        g 2 .### #..# #..# #..# .### ...# .##.
        h 0 #... #... ###. #..# #..# #..# #..#
        i 0 # . # # # # #
        j 0 .# .. .# .# .# .# .# .# #.
        k 0 #... #... #..# #.#. ##.. #.#. #..#
        l 0 #. #. #. #. #. #. .#
        m 2 ##.#. #.#.# #.#.# #.#.# #.#.#
        n 2 ###. #..# #..# #..# #..#
        o 2 .##. #..# #..# #..# .##.
        p 2 ###. #..# #..# #..# ###. #... #...
        q 2 .### #..# #..# #..# .### ...# ...#
        r 2 #.# ##. #.. #.. #..
        s 2 .### #... .##. ...# ###.
        t 1 .#. ### .#. .#. .#. .##
        u 2 #..# #..# #..# #..# .###
        v 2 #...# #...# .#.#. .#.#. ..#..
        w 2 #.#.# #.#.# #.#.# #.#.# .#.#.
        x 2 #..# #..# .##. #..# #..#
        y 2 #..# #..# #..# #..# .### ...# .##.
        z 2 #### ...# .##. #... ####
        0 0 .##. #..# #..# #..# #..# #..# .##.
        1 0 .# ## .# .# .# .# .#
        2 0 .##. #..# ...# ..#. .#.. #... ####
        3 0 ###. ...# ...# .##. ...# ...# ###.
        4 0 ..#. .##. .##. #.#. #### ..#. ..#.
        5 0 #### #... ###. ...# ...# #..# .##.
        6 0 .##. #... #... ###. #..# #..# .##.
        7 0 #### ...# ..#. ..#. .#.. .#.. .#..
        8 0 .##. #..# #..# .##. #..# #..# .##.
        9 0 .##. #..# #..# .### ...# ...# .##.
        ? 0 .##. #..# ...# ..#. .#.. .... .#..
        ! 0 # # # # # . #
        . 6 #
        , 6 .# #.
        : 3 # . . #
        … 6 #.#.#
        - 4 ###
        _ 6 ####
        + 2 ..#.. ..#.. ##### ..#.. ..#..
        / 0 ..# ..# .#. .#. .#. #.. #..
        \ 0 #.. #.. .#. .#. .#. ..# ..#
        ' 0 # #
        ( 0 .# #. #. #. #. #. .#
        ) 0 #. .# .# .# .# .# #.
        & 0 .##.. #..#. #.#.. .#... #.#.# #..#. .##.#
        # 1 .#.#. ##### .#.#. .#.#. ##### .#.#.
        @ 1 .###. #...# #.### #.### #.... .###.
        """);

    private static Dictionary<char, string[]> Load(string table)
    {
        var glyphs = new Dictionary<char, string[]>();
        foreach (string line in table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = line.Split(' ');
            string blank = new('.', parts[2].Length);
            glyphs[parts[0][0]] = [.. Enumerable.Repeat(blank, parts[1][0] - '0'), .. parts[2..]];
        }
        return glyphs;
    }

    /// <summary>Folds accents and case; anything still unknown becomes a hyphen, so a folder name never fails.</summary>
    private static IEnumerable<string[]?> Shape(string text)
    {
        foreach (char raw in text.Normalize(NormalizationForm.FormD))
        {
            if (char.GetUnicodeCategory(raw) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(raw)) yield return null;
            else yield return Glyphs.GetValueOrDefault(char.ToLowerInvariant(raw)) ?? Glyphs['-'];
        }
    }

    public static int Measure(string text) => Math.Max(0, Shape(text).Sum(g => g is null ? 3 : g[0].Length + 1) - 1);

    public static string Clip(string text, int width)
    {
        if (Measure(text) <= width) return text;
        while (text.Length > 1 && Measure(text + "…") > width) text = text[..^1].TrimEnd();
        return text + "…";
    }

    public static void Draw(string text, int x, int y, Action<int, int> plot)
    {
        foreach (var g in Shape(text))
        {
            if (g is null) { x += 3; continue; }
            for (int row = 0; row < g.Length; row++)
                for (int col = 0; col < g[row].Length; col++)
                    if (g[row][col] == '#') plot(x + col, y + row);
            x += g[0].Length + 1;
        }
    }
}
