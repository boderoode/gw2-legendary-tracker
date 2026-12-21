using System.Numerics;

namespace Gw2LegendaryTracker.Core.Combat;

// Nine-pixel Latin labels. Reject unsupported fonts, clipped glyphs and ambiguous shapes.
// Each row is a bit mask, most significant bit on the left.
public static class HudKeyLabels
{
    private static readonly (string Key, int Width, int[] Rows)[] Glyphs =
    [
        ("1", 3, [0,3,5,1,1,1,1,1,1]),
        ("2", 5, [30,19,1,2,2,4,8,24,31]),
        ("3", 5, [14,17,1,1,6,1,1,17,14]),
        ("4", 7, [4,4,12,20,4,36,127,4,4]),
        ("E", 5, [31,16,16,16,30,16,16,16,31]),
        ("R", 6, [62,33,33,35,62,36,34,33,33]),
        ("R", 7, [124,66,66,70,124,72,68,66,67]),
        ("S", 5, [15,16,16,24,12,3,1,1,30]),
        ("+", 5, [0,0,4,4,31,4,4,0,0]),
        ("T", 7, [127,8,8,8,8,8,8,8,8]),
        ("G", 7, [30,32,64,64,67,65,65,33,30]),
        ("Q", 7, [28,34,65,65,65,65,65,34,28]),
        ("M", 10, [132,132,132,462,330,298,306,307,513])
    ];

    public const int Width = 33;
    public const int Height = 16;

    public static string? Read(ReadOnlySpan<byte> bgra)
    {
        if (bgra.Length != Width * Height * 4) return null;
        Span<byte> white = stackalloc byte[Width * Height];
        for (var j = 0; j < white.Length; j++)
            white[j] = Math.Min(bgra[j * 4], Math.Min(bgra[j * 4 + 1], bgra[j * 4 + 2]));
        for (var y = 0; y <= 4; y++)
        {
            var key = Match(white, Width, Width / 2, y);
            if (key != null) return key;
        }
        return null;
    }

    private static string? Match(ReadOnlySpan<byte> data, int width, int center, int top)
    {
        Span<int> columns = stackalloc int[31];
        for (var x = 0; x < columns.Length; x++)
        {
            var bits = 0;
            for (var row = 0; row < 9; row++)
                if (data[(top + row) * width + center - 15 + x] > 170) bits |= 1 << row;
            columns[x] = bits;
        }
        var result = "";
        var left = -1;
        var right = 0;
        for (var x = 0; x < columns.Length;)
        {
            if (columns[x] == 0) { x++; continue; }
            var start = x;
            while (x < columns.Length && columns[x] != 0) x++;
            var length = x - start;
            if (x <= 5 || start >= 25 || (length < 4 && (x <= 10 || start >= 23))) continue;
            var glyph = Identify(columns.Slice(start, length));
            if (glyph == null) return null;
            if (glyph == "Q" && (x >= 31 || data[(top + 10) * width + center - 15 + x] < 150)) return null;
            if (left < 0) left = start;
            right = x - 1;
            result += glyph;
        }
        if (Math.Abs(left + right - 30) > 6) return null;
        return result switch
        {
            "M4" => result,
            { Length: 1 } when result is not "+" => result,
            { Length: 3 } when result.StartsWith("S+", StringComparison.Ordinal) && result[2] != '+' => result,
            _ => null
        };
    }

    private static string? Identify(ReadOnlySpan<int> columns)
    {
        foreach (var (key, width, rows) in Glyphs)
        {
            if (width != columns.Length) continue;
            var errors = 0;
            for (var y = 0; y < 9; y++)
            {
                var mask = 0;
                foreach (var col in columns) mask = (mask << 1) | ((col >> y) & 1);
                errors += BitOperations.PopCount((uint)(mask ^ rows[y]));
            }
            if (errors <= (key == "M" ? 6 : key is "1" or "+" ? 1 : 3)) return key;
        }
        return null;
    }
}
