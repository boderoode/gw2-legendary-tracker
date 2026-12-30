namespace Gw2LegendaryTracker.Core.Combat;

public sealed record HudIcon(string Slot, int X, int Y, int Size);

/// <summary>Locate the two five-icon rows from their dark dividers, independent of resolution.</summary>
public sealed record HudLayout(double Pitch, IReadOnlyList<HudIcon> Icons)
{
    // Keep a fixed anchor across minor divider noise. Never reuse missing slots.
    public HudLayout Stabilize(HudLayout? previous)
    {
        if (previous == null || Math.Abs(Pitch - previous.Pitch) > 1 || Icons.Count != previous.Icons.Count)
            return this;
        for (var i = 0; i < Icons.Count; i++)
        {
            var a = Icons[i];
            var b = previous.Icons[i];
            if (a.Slot != b.Slot || Math.Abs(a.X - b.X) > 3 || Math.Abs(a.Y - b.Y) > 3 ||
                Math.Abs(a.Size - b.Size) > 1) return this;
        }
        return previous;
    }

    public static HudLayout? Find(byte[] luminance, int width, int height, int maxProfessionSlots)
    {
        ArgumentNullException.ThrowIfNull(luminance);
        if (width < 400 || height < 80 || width > 2000 || height > 800 || luminance.Length != width * height) return null;
        var mid = width / 2;
        double best = 0, pitch = 0;
        int offset = 0;
        for (var unit = 34d; unit <= Math.Min(130, Math.Min((mid - 4) / 5.94, height / 1.45)); unit += .25)
        {
            var y = height - (int)Math.Round(.89 * unit);
            var radius = (int)Math.Round(.35 * unit);
            for (var shift = -2; shift <= 2; shift++)
            {
                double sum = 0;
                var hits = 0;
                for (int side = -1; side <= 1; side += 2)
                for (var i = 1; i < 5; i++)
                {
                    var x = mid + shift + side * (int)Math.Round((.9 + i) * unit);
                    var score = Divider(luminance, width, x, y, radius, Math.Max(3, (int)(unit * .12)));
                    if (score > 16) hits++;
                    sum += Math.Clamp(score, -10, 90);
                }
                if (hits < 6 || sum <= best) continue;
                best = sum;
                pitch = unit;
                offset = shift;
            }
        }
        if (best < 200) return null;
        var icons = new List<HudIcon>();
        var center = mid + offset;
        for (var i = 0; i < 10; i++)
        {
            var x = center + (i < 5 ? -1 : 1) * (int)Math.Round((1.4 + (i < 5 ? 4 - i : i - 5)) * pitch);
            var y = height - (int)Math.Round(.89 * pitch);
            var size = (int)Math.Round(.94 * pitch);
            icons.Add(new("1234567890"[i].ToString(), x - size / 2, y - size / 2, size));
        }
        if (maxProfessionSlots > 0) FindProfession(luminance, width, height, pitch, icons, Math.Min(7, maxProfessionSlots));
        return new(pitch, icons);
    }

    private static double Divider(byte[] data, int width, int x, int y, int radius, int spacing)
    {
        if (x < spacing || x + spacing >= width || y < radius || y + radius >= data.Length / width) return 0;
        var total = 0;
        for (var j = y - radius; j <= y + radius; j += 2)
        {
            var k = j * width + x;
            total += Math.Min(160, (data[k - spacing] + data[k + spacing]) / 2) - data[k];
        }
        return total / (radius + 1d);
    }

    private static void FindProfession(byte[] data, int width, int height, double pitch, List<HudIcon> icons, int count)
    {
        var size = (int)Math.Round(.62 * pitch);
        var y = height - (int)Math.Round(2.12 * pitch);
        if (y < size / 2) return;
        var first = icons[0].X + size / 2;
        var radius = (int)(size * .35);
        var spacing = Math.Max(3, size / 6);
        for (var i = 0; i < count; i++)
        {
            var expected = first + (int)Math.Round((.12 + i * .69) * pitch);
            var best = 0d;
            var center = 0;
            for (var x = expected - size / 5; x <= expected + size / 5; x++)
            {
                var left = Divider(data, width, x - size / 2, y, radius, spacing);
                var right = Divider(data, width, x + size / 2, y, radius, spacing);
                var edge = 0d;
                var top = y - size / 2;
                for (var v = Math.Max(0, top - 3); v <= top + 2; v++)
                {
                    var contrast = 0;
                    for (int u = x - radius; u <= x + radius; u++)
                        contrast += data[(v + spacing) * width + u] - data[v * width + u];
                    edge = Math.Max(edge, contrast / (2d * radius + 1));
                }
                var score = Math.Min(left, right) + (left + right) * .2 + edge * .3 - 3 * Math.Abs(x - expected);
                if (score > best) { best = score; center = x; }
            }
            if (best < 26 || center < size / 2 || center + size / 2 >= width) break;
            icons.Add(new($"F{i + 1}", center - size / 2, y - size / 2, size));
        }
    }
}
