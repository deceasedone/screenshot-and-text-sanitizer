using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Sanitizer.App;

/// <summary>
/// The Windows clipboard. Uses the raw functions so that checking for a newer copy and writing
/// happen while the clipboard is held, with no gap in between.
/// </summary>
internal sealed class SystemClipboard(nint window) : IClipboard
{
    private static readonly uint Html = Native.RegisterClipboardFormat("HTML Format");
    private static readonly uint Rtf = Native.RegisterClipboardFormat("Rich Text Format");
    private static readonly uint Png = Native.RegisterClipboardFormat("PNG");
    private static readonly uint Ours = Native.RegisterClipboardFormat("ClipboardSanitizer.Processed");
    // Conventions that password managers and clipboard tools follow.
    private static readonly uint Exclude = Native.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint ViewerIgnore = Native.RegisterClipboardFormat("Clipboard Viewer Ignore");
    private static readonly uint InHistory = Native.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private static readonly uint InCloud = Native.RegisterClipboardFormat("CanUploadToCloudClipboard");

    public string? SourceApp
    {
        get
        {
            var source = Native.GetClipboardOwner();
            if (source == 0) source = Native.GetForegroundWindow();
            if (source == 0) return null;
            Native.GetWindowThreadProcessId(source, out var id);
            try { using var process = Process.GetProcessById((int)id); return process.ProcessName; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
        }
    }

    public ClipboardSnapshot? Read()
    {
        if (!Open()) return null;
        try
        {
            var skip = Has(Ours) || Has(Exclude) || Has(ViewerIgnore);
            var content = skip ? new ClipboardContent() : new ClipboardContent(ReadText(), ReadBytes(Html), ReadBytes(Rtf), ReadImage());
            // Taken last: reading can make the source program deliver its data, which counts as a change.
            return new ClipboardSnapshot(content, Native.GetClipboardSequenceNumber(), skip);
        }
        finally { Native.CloseClipboard(); }
    }

    public WriteResult Write(ClipboardContent content, uint? expected, bool secret, out uint sequence)
    {
        sequence = 0;
        if (!Open()) return WriteResult.Busy;
        try
        {
            if (expected is { } number && Native.GetClipboardSequenceNumber() != number) return WriteResult.ChangedMeanwhile;
            if (!Native.EmptyClipboard()) return WriteResult.Busy;

            Put(Ours, [1]);
            if (secret)
            {
                Put(Exclude, [1]);
                Put(InHistory, BitConverter.GetBytes(0));
                Put(InCloud, BitConverter.GetBytes(0));
            }
            if (content.Text is not null) Put(Native.CF_UNICODETEXT, Encoding.Unicode.GetBytes(content.Text + '\0'));
            if (content.Html is not null) Put(Html, content.Html);
            if (content.Rtf is not null) Put(Rtf, content.Rtf);
            if (content.Image is not null)
            {
                const int fileHeader = 14; // The clipboard wants a bitmap file without its file header.
                Put(Native.CF_DIB, Encode(content.Image, ImageFormat.Bmp)[fileHeader..]);
                Put(Png, Encode(content.Image, ImageFormat.Png));
            }
        }
        finally { Native.CloseClipboard(); }
        sequence = Native.GetClipboardSequenceNumber();
        return WriteResult.Done;
    }

    private bool Open()
    {
        // Other programs hold the clipboard for a few milliseconds at a time.
        for (var attempt = 0; attempt < 25; attempt++)
        {
            if (Native.OpenClipboard(window)) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    private static bool Has(uint format) => Native.IsClipboardFormatAvailable(format);

    private static byte[]? ReadBytes(uint format)
    {
        if (!Has(format)) return null;
        var memory = Native.GetClipboardData(format);
        if (memory == 0) return null;
        var source = Native.GlobalLock(memory);
        if (source == 0) return null;
        try
        {
            var bytes = new byte[(int)Native.GlobalSize(memory)];
            Marshal.Copy(source, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { Native.GlobalUnlock(memory); }
    }

    private static string? ReadText()
    {
        if (ReadBytes(Native.CF_UNICODETEXT) is not { } bytes) return null;
        var text = Encoding.Unicode.GetString(bytes);
        var end = text.IndexOf('\0');
        return end < 0 ? text : text[..end];
    }

    private static Bitmap? ReadImage()
    {
        if (Has(Native.CF_BITMAP) && Native.GetClipboardData(Native.CF_BITMAP) is var handle and not 0)
            return Image.FromHbitmap(handle);
        if (ReadBytes(Png) is not { } png) return null;
        using var stream = new MemoryStream(png);
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    private static byte[] Encode(Bitmap image, ImageFormat format)
    {
        using var stream = new MemoryStream();
        image.Save(stream, format);
        return stream.ToArray();
    }

    private static void Put(uint format, byte[] bytes)
    {
        var memory = Native.GlobalAlloc(Native.GMEM_MOVEABLE, (nuint)bytes.Length);
        if (memory == 0) throw new OutOfMemoryException();
        Marshal.Copy(bytes, 0, Native.GlobalLock(memory), bytes.Length);
        Native.GlobalUnlock(memory);
        // Windows owns the memory once this succeeds.
        if (Native.SetClipboardData(format, memory) == 0) Native.GlobalFree(memory);
    }
}
