using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Sanitizer.Core;

namespace Sanitizer.App;

/// <summary>Optional: cleans screenshots that Windows saves as files, replacing the file.</summary>
internal sealed class SavedScreenshotWatcher : IDisposable
{
    private static readonly Guid ScreenshotsFolder = new("b7bede81-df94-4682-a7d8-57a52620b86f");
    private readonly FileSystemWatcher _watcher;
    private readonly Func<Detector> _detector;
    private readonly Action<string, string> _notice;

    public SavedScreenshotWatcher(string folder, Func<Detector> detector, Action<string, string> notice)
    {
        (_detector, _notice) = (detector, notice);
        _watcher = new FileSystemWatcher(folder);
        _watcher.Created += (_, e) => _ = CleanAsync(e.FullPath);
        _watcher.Renamed += (_, e) => _ = CleanAsync(e.FullPath);
        _watcher.EnableRaisingEvents = true;
    }

    public static string? FindFolder()
    {
        try { return Native.SHGetKnownFolderPath(ScreenshotsFolder, 0, 0) is var path && Directory.Exists(path) ? path : null; }
        catch (Exception e) when (e is COMException or IOException) { return null; }
    }

    private async Task CleanAsync(string path)
    {
        var format = Path.GetExtension(path).ToLowerInvariant() switch { ".png" => ImageFormat.Png, ".jpg" or ".jpeg" => ImageFormat.Jpeg, _ => null };
        if (format is null) return;
        try
        {
            using var image = await OpenAsync(path);
            var result = await ImageRedactor.CleanAsync(image, _detector());
            if (result.Clean is not null)
            {
                using var stream = new MemoryStream();
                result.Clean.Save(stream, format);
                result.Clean.Dispose();
                await RetryAsync(async () => { await File.WriteAllBytesAsync(path, stream.ToArray()); return true; });
                _notice("Saved screenshot cleaned", result.Count == 1 ? "1 item hidden" : $"{result.Count} items hidden");
            }
            if (result.Unread > 0) _notice("Check the saved screenshot", "Some text could not be read. Look before you share it.");
        }
        catch (Exception) { _notice("Saved screenshot not checked", "Look at it before you share it."); }
    }

    private static Task<Bitmap> OpenAsync(string path) => RetryAsync(async () =>
    {
        using var stream = new MemoryStream(await File.ReadAllBytesAsync(path));
        using var image = Image.FromStream(stream); // Fails while the file is still being written.
        return new Bitmap(image);
    });

    private static async Task<T> RetryAsync<T>(Func<Task<T>> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await action(); }
            catch (Exception e) when (attempt < 12 && e is IOException or ArgumentException or UnauthorizedAccessException) { await Task.Delay(250); }
        }
    }

    public void Dispose() => _watcher.Dispose();
}
