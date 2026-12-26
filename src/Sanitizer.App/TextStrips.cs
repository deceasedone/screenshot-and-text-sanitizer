using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Sanitizer.Core;

namespace Sanitizer.App;

/// <summary>
/// Finds places that look like a line of text but were not read. Windows' recognition silently
/// drops lines it is unsure about, and those are often exactly the long keys that matter.
/// </summary>
internal static class TextStrips
{
    private const int EdgeContrast = 40;
    private const int MaxGap = 14;      // Wider gaps than this separate two strips.
    private const int MinHeight = 6, MaxHeight = 48;

    public static List<RectangleF> Unread(Bitmap image, IEnumerable<IReadOnlyList<TextLine>> readings)
    {
        var words = readings.SelectMany(r => r).SelectMany(l => l.Words).Select(w => w.Box).ToArray();
        var unread = new List<RectangleF>();
        foreach (var strip in Find(image))
        {
            var from = strip.Left;
            foreach (var word in words.Where(w => Overlap(w, strip) > 0.5f * Math.Min(w.Height, strip.Height)).OrderBy(w => w.Left))
            {
                AddGap(strip, from, word.Left);
                from = Math.Max(from, word.Right);
            }
            AddGap(strip, from, strip.Right);
        }
        return unread;

        void AddGap(RectangleF strip, float left, float right)
        {
            if (right - left >= Math.Max(40, strip.Height * 4)) unread.Add(RectangleF.FromLTRB(left, strip.Top, right, strip.Bottom));
        }
    }

    private static float Overlap(RectangleF a, RectangleF b) => Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);

    private static List<RectangleF> Find(Bitmap image)
    {
        int width = image.Width, height = image.Height;
        var data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var row = new byte[width * 4];
        var open = new List<Strip>();
        var done = new List<RectangleF>();
        try
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                foreach (var (left, right, edges) in Runs(row, width))
                {
                    var hits = open.Where(s => s.Left <= right && s.Right >= left).ToList();
                    var strip = hits.FirstOrDefault();
                    if (strip is null) open.Add(strip = new Strip { Left = left, Right = right, Top = y });
                    foreach (var other in hits.Skip(1))
                    {
                        strip.Join(other);
                        open.Remove(other);
                    }
                    strip.Join(new Strip { Left = left, Right = right, Top = y, Bottom = y, Edges = edges });
                }
                Close(y);
            }
            Close(int.MaxValue);
        }
        finally { image.UnlockBits(data); }
        return done;

        void Close(int y)
        {
            foreach (var strip in open.Where(s => y - s.Bottom > 1).ToArray())
            {
                open.Remove(strip);
                var box = RectangleF.FromLTRB(strip.Left, strip.Top, strip.Right + 1, strip.Bottom + 1);
                // Text has many strokes per row; pictures, borders and icons mostly fail one of these.
                if (box.Height is >= MinHeight and <= MaxHeight && box.Width >= box.Height * 4 && strip.Edges / (box.Width * box.Height) is > 0.08f and < 0.8f)
                    done.Add(box);
            }
        }
    }

    /// <summary>Stretches of one pixel row with frequent light/dark changes.</summary>
    private static IEnumerable<(int Left, int Right, int Edges)> Runs(byte[] row, int width)
    {
        int left = -1, last = 0, edges = 0;
        for (var x = 1; x < width; x++)
        {
            if (Math.Abs(Grey(row, x) - Grey(row, x - 1)) < EdgeContrast) continue;
            if (left >= 0 && x - last > MaxGap)
            {
                if (edges >= 3) yield return (left, last, edges);
                left = -1;
            }
            if (left < 0) (left, edges) = (x - 1, 0);
            last = x;
            edges++;
        }
        if (left >= 0 && edges >= 3) yield return (left, last, edges);
    }

    private static int Grey(byte[] row, int x) => (row[x * 4] * 29 + row[x * 4 + 1] * 150 + row[x * 4 + 2] * 77) >> 8;

    private sealed class Strip
    {
        public int Left, Right, Top, Bottom, Edges;

        public void Join(Strip other)
        {
            Left = Math.Min(Left, other.Left);
            Right = Math.Max(Right, other.Right);
            Top = Math.Min(Top, other.Top);
            Bottom = Math.Max(Bottom, other.Bottom);
            Edges += other.Edges;
        }
    }
}
