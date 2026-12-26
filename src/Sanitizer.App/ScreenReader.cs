using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Sanitizer.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Sanitizer.App;

/// <summary>Reads text from an image with Windows' built-in recognition. Nothing leaves the PC.</summary>
internal static class ScreenReader
{
    private const float PreferredScale = 2f; // Screen text is small; enlarging it cuts misreads.

    // One recogniser refuses a second read while it is busy, so each read borrows its own.
    private static readonly ConcurrentBag<OcrEngine> Idle = [];
    private static readonly SemaphoreSlim Slots = new(Math.Clamp(Environment.ProcessorCount / 2, 1, 8));

    private static OcrEngine? Create() =>
        OcrEngine.AvailableRecognizerLanguages
            .Where(l => l.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase))
            .Select(OcrEngine.TryCreateFromLanguage)
            .FirstOrDefault(e => e is not null)
        ?? OcrEngine.TryCreateFromUserProfileLanguages();

    /// <exception cref="InvalidOperationException">Windows has no text recognition language installed.</exception>
    public static async Task<IReadOnlyList<TextLine>> ReadAsync(Bitmap image, float preferredScale = PreferredScale)
    {
        var scale = Math.Min(preferredScale, (float)OcrEngine.MaxImageDimension / Math.Max(image.Width, image.Height));

        using var input = ToSoftwareBitmap(image, scale);
        OcrResult result;
        await Slots.WaitAsync().ConfigureAwait(false);
        try
        {
            var engine = Idle.TryTake(out var idle) ? idle : Create() ?? throw new InvalidOperationException("Windows text recognition is not installed.");
            result = await engine.RecognizeAsync(input).AsTask().ConfigureAwait(false);
            Idle.Add(engine);
        }
        finally { Slots.Release(); }
        return [.. result.Lines.Select(line => new TextLine([.. line.Words.Select(word => new WordBox(word.Text, new RectangleF(
            (float)word.BoundingRect.X / scale, (float)word.BoundingRect.Y / scale,
            (float)word.BoundingRect.Width / scale, (float)word.BoundingRect.Height / scale)))]))];
    }

    private static SoftwareBitmap ToSoftwareBitmap(Bitmap image, float scale)
    {
        var size = new Size(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        using var scaled = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(image, new Rectangle(Point.Empty, size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
        }

        var data = scaled.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, size.Width, size.Height, BitmapAlphaMode.Premultiplied);
        }
        finally { scaled.UnlockBits(data); }
    }
}
