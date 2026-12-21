using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Gw2LegendaryTracker.App.Services;

internal sealed class CombatTextReader
{
    private readonly OcrEngine? _engine = OcrEngine.TryCreateFromLanguage(new Language("en-US"));

    public bool Available => _engine is not null;

    public async Task<string[]> ReadAsync(BitmapSource source)
    {
        if (_engine is null)
        {
            throw new InvalidOperationException("English OCR unavailable.");
        }

        // Enlarge small chat fonts and remove transparency before local recognition.
        BitmapSource frame = source;
        if (source.PixelWidth * 2 <= OcrEngine.MaxImageDimension && source.PixelHeight * 2 <= OcrEngine.MaxImageDimension)
        {
            frame = new TransformedBitmap(source, new ScaleTransform(2, 2));
        }

        var mono = new FormatConvertedBitmap(frame, PixelFormats.Gray8, null, 0);
        var pixels = new byte[mono.PixelWidth * mono.PixelHeight];
        mono.CopyPixels(pixels, mono.PixelWidth, 0);
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Gray8, mono.PixelWidth, mono.PixelHeight);
        var result = await _engine.RecognizeAsync(bitmap);
        return result.Lines.Select(line => line.Text).ToArray();
    }
}
