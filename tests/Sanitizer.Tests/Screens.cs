using System.Drawing;
using System.Drawing.Text;

namespace Sanitizer.Tests;

internal static class Screens
{
    /// <summary>
    /// Draws lines of text the way an app window would. Text between { and } is the secret; the
    /// returned box covers it, or the whole line when there is none.
    /// </summary>
    public static (Bitmap Image, RectangleF[] Boxes) Draw(string[] lines, string font = "Segoe UI", float pixels = 16, bool dark = false)
    {
        var image = new Bitmap(1100, (int)(lines.Length * pixels * 2) + 40);
        using var g = Graphics.FromImage(image);
        using var face = new Font(font, pixels, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(dark ? Color.FromArgb(212, 212, 212) : Color.FromArgb(30, 30, 30));
        using var format = new StringFormat(StringFormat.GenericTypographic);
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        g.Clear(dark ? Color.FromArgb(30, 30, 30) : Color.White);
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var boxes = new RectangleF[lines.Length];
        for (var i = 0; i < lines.Length; i++)
        {
            var at = new PointF(20, 20 + i * pixels * 2);
            var text = lines[i].Replace("{", "").Replace("}", "");
            var (start, end) = lines[i].Contains('{') ? (lines[i].IndexOf('{'), lines[i].IndexOf('}') - 1) : (0, text.Length);
            g.DrawString(text, face, ink, at, format);
            var left = Width(text[..start]);
            boxes[i] = new RectangleF(at.X + left, at.Y, Width(text[..end]) - left, g.MeasureString(text, face, 2000, format).Height);
        }
        return (image, boxes);

        float Width(string text) => text.Length == 0 ? 0 : g.MeasureString(text, face, 2000, format).Width;
    }
}
