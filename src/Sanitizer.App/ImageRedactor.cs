using System.Drawing.Imaging;
using Sanitizer.Core;

namespace Sanitizer.App;

/// <param name="Clean">A blacked-out copy, or null when nothing was found.</param>
/// <param name="Count">Secrets covered.</param>
/// <param name="Unread">Lines that look like text but could not be read, so could not be checked.</param>
internal sealed record CleanedImage(Bitmap? Clean, int Count, int Unread);

internal static class ImageRedactor
{
    // At any one size, recognition skips some lines. Reading at three sizes catches what one misses.
    private static readonly float[] Scales = [1f, 2f, 3f];
    private const int MaxStrips = 60;
    private const int MaxSheetHeight = 2400;

    public static async Task<CleanedImage> CleanAsync(Bitmap source, Detector detector)
    {
        using var image = Flatten(source);
        var readings = await ReadWholeAsync(image).ConfigureAwait(false);

        var unread = TextStrips.Unread(image, readings);
        if (unread.Count > 0)
        {
            await foreach (var reading in ReadInPieces(image, unread.OrderByDescending(s => s.Width).Take(MaxStrips)).ConfigureAwait(false))
                readings.Add(reading);
            unread = TextStrips.Unread(image, readings);
        }

        var plan = ScreenshotPlanner.Plan(readings, detector);
        if (plan.Count == 0) return new CleanedImage(null, 0, unread.Count);

        var clean = Flatten(image);
        using var g = Graphics.FromImage(clean);
        foreach (var box in plan.Boxes) g.FillRectangle(Brushes.Black, Rectangle.Ceiling(box));
        return new CleanedImage(clean, plan.Count, unread.Count);
    }

    /// <summary>Reads at every size. Tall pictures are read in overlapping bands, side by side, to save time.</summary>
    private static async Task<List<IReadOnlyList<TextLine>>> ReadWholeAsync(Bitmap image)
    {
        const int band = 360, overlap = 60;
        var reads = new List<(float Scale, Task<IReadOnlyList<TextLine>> Lines)>();
        for (var top = 0; ; top += band)
        {
            var last = top + band + overlap >= image.Height;
            var area = new Rectangle(0, top, image.Width, last ? image.Height - top : band + overlap);
            // Lines in an overlap are read twice; each band keeps those nearer to it.
            var (keepFrom, keepTo) = (top == 0 ? float.MinValue : top + overlap / 2, last ? float.MaxValue : area.Bottom - overlap / 2);
            foreach (var scale in Scales)
            {
                var part = image.Clone(area, PixelFormat.Format32bppRgb); // One bitmap per thread.
                reads.Add((scale, Task.Run(async () =>
                {
                    using (part)
                    {
                        var lines = await ScreenReader.ReadAsync(part, scale).ConfigureAwait(false);
                        return (IReadOnlyList<TextLine>)[.. lines
                            .Select(l => new TextLine([.. l.Words.Select(w => w with { Box = w.Box with { Y = w.Box.Y + area.Y } })]))
                            .Where(l => l.Words.Average(w => w.Box.Y + w.Box.Height / 2) is var middle && middle >= keepFrom && middle < keepTo)];
                    }
                })));
            }
            if (last) break;
        }
        await Task.WhenAll(reads.Select(r => r.Lines)).ConfigureAwait(false);
        return [.. reads.GroupBy(r => r.Scale).Select(g => (IReadOnlyList<TextLine>)[.. g.SelectMany(r => r.Lines.Result)])];
    }

    /// <summary>
    /// Cuts strips into short overlapping pieces, stacks them on sheets and reads those. Recognition
    /// that rejects a whole line usually accepts part of it.
    /// </summary>
    private static async IAsyncEnumerable<IReadOnlyList<TextLine>> ReadInPieces(Bitmap image, IEnumerable<RectangleF> strips)
    {
        const int margin = 20;
        var pieces = strips.SelectMany(Cut).ToList();
        for (var first = 0; first < pieces.Count;)
        {
            var rows = new List<(RectangleF Piece, float Y)>();
            float y = 0;
            while (first < pieces.Count && (rows.Count == 0 || y + pieces[first].Height * 2 < MaxSheetHeight))
            {
                rows.Add((pieces[first], y));
                y += pieces[first++].Height * 2;
            }

            using var sheet = new Bitmap((int)rows.Max(r => r.Piece.Width) + 2 * margin, (int)Math.Ceiling(y), PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(sheet))
            {
                foreach (var (piece, top) in rows)
                {
                    using var background = new SolidBrush(image.GetPixel((int)piece.X, (int)piece.Y));
                    g.FillRectangle(background, 0, top, sheet.Width, piece.Height * 2);
                    g.DrawImage(image, new RectangleF(margin, top + piece.Height / 2, piece.Width, piece.Height), piece, GraphicsUnit.Pixel);
                }
            }

            foreach (var scale in (float[])[2f, 3f])
            {
                var reading = await ScreenReader.ReadAsync(sheet, scale).ConfigureAwait(false);
                yield return [.. reading.Select(line => new TextLine([.. line.Words.Select(word =>
                {
                    var (piece, top) = rows.Last(r => r.Y <= Math.Max(0, word.Box.Y + word.Box.Height / 2));
                    return word with { Box = word.Box with { X = piece.X + word.Box.X - margin, Y = piece.Y + word.Box.Y - top - piece.Height / 2 } };
                })]))];
            }
        }

        IEnumerable<RectangleF> Cut(RectangleF strip)
        {
            // A little extra around the strip, so letters at the edge are whole.
            strip = RectangleF.Intersect(RectangleF.Inflate(strip, strip.Height, 3), new RectangleF(0, 0, image.Width, image.Height));
            var width = Math.Min(strip.Width, strip.Height * 12);
            for (var x = strip.Left; ; x += strip.Height * 5)
            {
                var last = x + width >= strip.Right;
                yield return strip with { X = last ? strip.Right - width : x, Width = width };
                if (last) yield break;
            }
        }
    }

    private static Bitmap Flatten(Bitmap source)
    {
        var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(copy);
        g.Clear(Color.White);
        g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
        return copy;
    }
}
