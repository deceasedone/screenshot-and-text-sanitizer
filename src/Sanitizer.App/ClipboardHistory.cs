using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using WinClipboard = Windows.ApplicationModel.DataTransfer.Clipboard;

namespace Sanitizer.App;

/// <summary>Removes a replaced original from the Win+V clipboard history.</summary>
internal static class ClipboardHistory
{
    // Windows adds the entry a moment after the copy, so look more than once.
    private static readonly int[] Waits = [100, 300, 800, 2000];
    private const int NewestOnly = 5;

    public static async Task<bool> RemoveAsync(ClipboardContent original)
    {
        var removed = false;
        foreach (var wait in Waits)
        {
            await Task.Delay(wait);
            try
            {
                if (!WinClipboard.IsHistoryEnabled()) return false;
                var history = await WinClipboard.GetHistoryItemsAsync();
                if (history.Status != ClipboardHistoryItemsResultStatus.Success) continue;
                foreach (var item in history.Items.Take(NewestOnly))
                    if (await MatchesAsync(item.Content, original)) removed |= WinClipboard.DeleteItemFromHistory(item);
                if (removed) return true;
            }
            catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { }
        }
        return removed;
    }

    private static async Task<bool> MatchesAsync(DataPackageView item, ClipboardContent original)
    {
        if (!string.IsNullOrEmpty(original.Text))
            return item.Contains(StandardDataFormats.Text) && Normal(await item.GetTextAsync()) == Normal(original.Text);
        if (original.Image is null || !item.Contains(StandardDataFormats.Bitmap)) return false;

        var reference = await item.GetBitmapAsync();
        using var source = await reference.OpenReadAsync();
        using var stream = source.AsStreamForRead();
        using var image = new Bitmap(stream);
        return SamePixels(image, original.Image);
    }

    private static string Normal(string text) => text.ReplaceLineEndings("\n");

    private static bool SamePixels(Bitmap a, Bitmap b)
    {
        if (a.Size != b.Size) return false;
        var area = new Rectangle(Point.Empty, a.Size);
        var first = a.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var second = b.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var (one, two) = (new byte[a.Width * 3], new byte[a.Width * 3]);
                for (var y = 0; y < a.Height; y++)
                {
                    Marshal.Copy(first.Scan0 + y * first.Stride, one, 0, one.Length);
                    Marshal.Copy(second.Scan0 + y * second.Stride, two, 0, two.Length);
                    if (!one.AsSpan().SequenceEqual(two)) return false;
                }
                return true;
            }
            finally { b.UnlockBits(second); }
        }
        finally { a.UnlockBits(first); }
    }
}
