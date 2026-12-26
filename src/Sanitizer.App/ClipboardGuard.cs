using System.Text;
using Sanitizer.Core;

namespace Sanitizer.App;

/// <summary>Watches what lands on the clipboard and replaces it with a clean version.</summary>
internal sealed class ClipboardGuard(IClipboard clipboard, AppSettings settings, TimeProvider clock)
{
    private readonly OriginalVault _vault = new(clock);
    private Detector _detector = settings.CreateDetector();
    private AppSettings _settings = settings;
    private (HeldOriginal Held, uint Sequence)? _restored;
    private bool _working, _changedAgain;

    /// <summary>Title and detail for the small notice.</summary>
    public event Action<string, string>? Notice;

    /// <summary>Raised with the original after it was replaced, so it can be removed from Win+V history.</summary>
    public event Action<ClipboardContent>? Replaced;

    public Detector Detector => _detector;

    public void Apply(AppSettings settings)
    {
        _settings = settings;
        _detector = settings.CreateDetector();
    }

    public async Task ClipboardChangedAsync()
    {
        _changedAgain = true;
        if (_working) return;
        _working = true;
        try
        {
            while (_changedAgain)
            {
                _changedAgain = false;
                await CheckAsync();
            }
        }
        finally { _working = false; }
    }

    private async Task CheckAsync()
    {
        if (!_settings.Enabled) return;
        if (clipboard.Read() is not { } snapshot)
        {
            Notice?.Invoke("Not checked", "Another program is using the clipboard.");
            return;
        }
        var original = snapshot.Content;
        if (snapshot.Skip || original.IsEmpty || _settings.Ignores(clipboard.SourceApp)) return;

        (ClipboardContent? Clean, int Count, int Unread) result;
        var detector = _detector;
        try { result = await Task.Run(() => CleanAsync(original, detector)); }
        catch (Exception)
        {
            // The error itself could quote the content, so it is not shown or recorded.
            Notice?.Invoke("Not checked", original.Image is null ? "This text could not be checked. Look before you share it." : "This picture could not be checked. Look before you share it.");
            return;
        }

        if (result.Clean is null)
        {
            if (result.Unread > 0) Notice?.Invoke("Check this picture", UnreadText(result.Unread));
            return;
        }

        switch (clipboard.Write(result.Clean, snapshot.Sequence, secret: false, out _))
        {
            case WriteResult.ChangedMeanwhile:
                _changedAgain = true; // Something newer is there; check that instead.
                return;
            case WriteResult.Busy:
                Notice?.Invoke("Not cleaned", "Found something private, but another program is using the clipboard.");
                return;
        }

        _restored = null;
        _vault.Hold(original, result.Clean);
        Replaced?.Invoke(original);
        Notice?.Invoke(result.Count == 1 ? "1 item hidden" : $"{result.Count} items hidden",
            result.Unread > 0 ? UnreadText(result.Unread) : $"{_settings.RestoreShortcut} brings back the original for 60 seconds");
    }

    private static string UnreadText(int lines) =>
        (lines == 1 ? "1 line" : $"{lines} lines") + " could not be read. Look before you share it.";

    internal static async Task<(ClipboardContent? Clean, int Count, int Unread)> CleanAsync(ClipboardContent content, Detector detector)
    {
        if (!string.IsNullOrEmpty(content.Text))
        {
            var findings = detector.Find(content.Text);
            // Only plain text goes back: the formatted copies hold the same secret.
            if (findings.Count > 0) return (new ClipboardContent(TextSanitizer.Apply(content.Text, findings)), findings.Count, 0);

            // A key can hide in a link's address while the visible text is harmless.
            var hidden = content.Html is null ? 0 : detector.Find(Encoding.UTF8.GetString(content.Html)).Count(f => f.Kind is SecretKind.ApiKey or SecretKind.PrivateKey);
            if (hidden > 0) return (new ClipboardContent(content.Text), hidden, 0);
        }

        if (content.Image is null) return (null, 0, 0);
        var image = await ImageRedactor.CleanAsync(content.Image, detector).ConfigureAwait(false);
        return (image.Clean is null ? null : new ClipboardContent(content.Text, Image: image.Clean), image.Count, image.Unread);
    }

    public void RestoreOriginal()
    {
        if (_vault.Current is not { } held)
        {
            Notice?.Invoke("Nothing to restore", "Originals are kept for 60 seconds.");
            return;
        }
        if (clipboard.Write(held.Original, null, secret: true, out var sequence) != WriteResult.Done)
        {
            Notice?.Invoke("Not restored", "Another program is using the clipboard. Try again.");
            return;
        }
        _vault.KeepForFullTime();
        _restored = (held, sequence);
        Notice?.Invoke("Original restored", "It will be cleaned again in 60 seconds");
    }

    /// <summary>Call every second or so: drops an expired original, and cleans a restored one again.</summary>
    public void Tick()
    {
        if (_vault.Current is not null || _restored is not { } restored) return;
        // Leaves the clipboard alone if something else was copied since.
        if (clipboard.Write(restored.Held.Clean, restored.Sequence, secret: false, out _) != WriteResult.Busy) _restored = null;
    }
}
