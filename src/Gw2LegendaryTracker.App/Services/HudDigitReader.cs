using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gw2LegendaryTracker.App.Services;

/// <summary>Recognize centered HUD digits from connected strokes. Images never leave the process.</summary>
internal sealed class HudDigitReader
{
    private sealed record Shape(int X, int Y, int Width, int Height, float[] Mask);
    private readonly List<(char Digit, Shape Shape)> _patterns = [];

    public HudDigitReader()
    {
        foreach (var face in new[] { "Arial", "Segoe UI", "Trebuchet MS" })
        foreach (var weight in new[] { FontWeights.Normal, FontWeights.Bold })
        foreach (var size in new[] { 14, 20 })
        foreach (var digit in "0123456789")
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                var label = new FormattedText(digit.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily(face), FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.White, 1);
                context.DrawText(label, new Point(4, 2));
            }
            var image = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            image.Render(visual);
            var pixels = new byte[32 * 32 * 4];
            image.CopyPixels(pixels, 128, 0);
            var mask = new bool[32 * 32];
            for (var i = 0; i < mask.Length; i++) mask[i] = pixels[4 * i + 3] > 100;
            var shape = Components(mask, 32, 32).MaxBy(s => s.Height);
            if (shape != null) _patterns.Add((digit, shape));
        }
    }

    private static IEnumerable<Shape> Components(bool[] mask, int width, int height)
    {
        var queue = new int[mask.Length];
        for (var i = 0; i < mask.Length; i++)
        {
            if (!mask[i]) continue;
            var left = i % width;
            var right = left;
            var top = i / width;
            var bottom = top;
            var count = 1;
            queue[0] = i;
            mask[i] = false;
            for (var j = 0; j < count; j++)
            {
                var x = queue[j] % width;
                var y = queue[j] / width;
                left = Math.Min(x, left);
                right = Math.Max(x, right);
                bottom = Math.Max(y, bottom);
                for (var v = Math.Max(0, y - 1); v <= Math.Min(height - 1, y + 1); v++)
                for (var u = Math.Max(0, x - 1); u <= Math.Min(width - 1, x + 1); u++)
                {
                    int n = v * width + u;
                    if (!mask[n]) continue;
                    mask[n] = false;
                    queue[count++] = n;
                }
            }
            if (count < 2) continue;
            var w = right - left + 1;
            var h = bottom - top + 1;
            var cells = new float[8 * 12];
            for (var n = 0; n < count; n++)
            {
                var x = queue[n] % width - left;
                var y = queue[n] / width - top;
                for (var v = y * 12 / h; v < (y + 1) * 12d / h; v++)
                for (var u = x * 8 / w; u < (x + 1) * 8d / w; u++)
                {
                    var dx = Math.Min((x + 1) * 8, (u + 1) * w) - Math.Max(x * 8, u * w);
                    var dy = Math.Min((y + 1) * 12, (v + 1) * h) - Math.Max(y * 12, v * h);
                    cells[v * 8 + u] += (float)(dx * dy) / (w * h);
                }
            }
            yield return new Shape(left, top, w, h, cells);
        }
    }

    private char? Match(Shape shape)
    {
        Span<float> errors = stackalloc float[10];
        errors.Fill(float.MaxValue);
        foreach (var (digit, sample) in _patterns)
        {
            var difference = (float)shape.Width / shape.Height - (float)sample.Width / sample.Height;
            var error = difference * difference * 20;
            for (var i = 0; i < shape.Mask.Length; i++)
            {
                var d = shape.Mask[i] - sample.Mask[i];
                error += d * d;
            }
            errors[digit - '0'] = Math.Min(errors[digit - '0'], error);
        }
        var best = 0;
        for (var i = 1; i < 10; i++) if (errors[i] < errors[best]) best = i;
        if (errors[best] > 11) return null;
        for (var i = 0; i < 10; i++) if (i != best && errors[i] < errors[best] + 0.6f) return null;
        return (char)('0' + best);
    }

    public string? Read(BitmapSource source)
    {
        var w = source.PixelWidth;
        var h = source.PixelHeight;
        if (w is < 16 or > 180 || h is < 16 or > 180) return null;
        var pixels = new byte[w * h * 4];
        new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, w * 4, 0);
        var mask = new bool[w * h];
        for (int i = 0; i < mask.Length; i++)
        {
            int b = pixels[i * 4], g = pixels[i * 4 + 1], r = pixels[i * 4 + 2];
            mask[i] = (r > 145 && g > 145 && b > 145) || (g > 175 && r < 160 && b < 165)
                || (b > 190 && g > 105 && g < 190 && r < 145);
        }
        var pieces = Components(mask, w, h).ToArray();
        var digits = pieces.Where(s => s.Height >= Math.Max(6, h * 0.17) && s.Height <= h * 0.59
            && Math.Abs(s.Y + s.Height / 2d - h / 2d) <= h * 0.13 && s.Width <= s.Height)
            .OrderBy(s => s.X).ToArray();
        if (digits.Length is < 1 or > 3) return null;
        var a = digits[0];
        var bEnd = digits[^1].X + digits[^1].Width;
        if (Math.Abs(a.X + bEnd - w) > w * 0.20) return null;
        var result = "";
        foreach (var digit in digits)
        {
            if (Math.Abs(digit.Height - a.Height) > 2 || Math.Abs(digit.Y - a.Y) > 2 || Match(digit) is not char value) return null;
            result += value;
        }
        if (digits.Length == 2 && pieces.Any(s => s.X >= a.X + a.Width && s.X + s.Width <= digits[1].X
            && s.Height < a.Height * 0.4 && Math.Abs(s.Y + s.Height - a.Y - a.Height) <= 2))
            result = result.Insert(1, ".");
        return result;
    }
}
