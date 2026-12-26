using System.Text.Json;
using System.Text.Json.Serialization;
using Sanitizer.Core;

namespace Sanitizer.App;

internal sealed record AppSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipboardSanitizer", "settings.json");

    public bool Enabled { get; init; } = true;
    public bool StartWithWindows { get; init; } = true;
    public bool CleanSavedScreenshots { get; init; }
    public string RestoreShortcut { get; init; } = "Ctrl+Alt+Z";
    public IReadOnlyList<SecretKind> SwitchedOff { get; init; } = [];
    public IReadOnlyList<string> CustomWords { get; init; } = [];
    public IReadOnlyList<string> IgnoredApps { get; init; } = ["1Password", "Bitwarden", "KeePass", "KeePassXC", "Dashlane", "LastPass", "ProtonPass"];

    public Detector CreateDetector() => new(CustomWords, SwitchedOff);

    public bool Ignores(string? app) => app is not null && IgnoredApps.Any(ignored =>
        string.Equals(app, ignored.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ignored.Trim()[..^4] : ignored.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Falls back to the defaults, keeping a damaged file next to the new one.</summary>
    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json);
            if (loaded is { SwitchedOff: not null, CustomWords: not null, IgnoredApps: not null, RestoreShortcut: not null }) return loaded;
        }
        catch (JsonException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new AppSettings(); }

        try { File.Copy(path, path + ".damaged", overwrite: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new AppSettings();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Written in full first, so a crash cannot leave half a file.
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Json));
        File.Move(path + ".new", path, overwrite: true);
    }
}
