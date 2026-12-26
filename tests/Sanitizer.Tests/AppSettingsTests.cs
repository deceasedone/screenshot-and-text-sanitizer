using Sanitizer.App;
using Sanitizer.Core;

namespace Sanitizer.Tests;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sanitizer").FullName;
    private string File_ => Path.Combine(_folder, "nested", "settings.json");
    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Starts_with_the_agreed_defaults()
    {
        var settings = AppSettings.Load(File_);
        Assert.True(settings.Enabled);
        Assert.True(settings.StartWithWindows);
        Assert.False(settings.CleanSavedScreenshots);
        Assert.Equal("Ctrl+Alt+Z", settings.RestoreShortcut);
    }

    [Fact]
    public void Comes_back_as_saved()
    {
        new AppSettings { Enabled = false, CustomWords = ["Acme"], SwitchedOff = [SecretKind.Email], RestoreShortcut = "Ctrl+Shift+F8" }.Save(File_);
        var loaded = AppSettings.Load(File_);
        Assert.False(loaded.Enabled);
        Assert.Equal(["Acme"], loaded.CustomWords);
        Assert.Equal([SecretKind.Email], loaded.SwitchedOff);
        Assert.Equal("Ctrl+Shift+F8", loaded.RestoreShortcut);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"CustomWords\": null}")]
    [InlineData("{\"SwitchedOff\": [\"Nonsense\"]}")]
    public void A_damaged_file_gives_defaults_and_is_kept(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, content);
        Assert.True(AppSettings.Load(File_).Enabled);
        Assert.Equal(content, File.ReadAllText(File_ + ".damaged"));
    }

    [Theory]
    [InlineData("keepassxc", true)]
    [InlineData("Vault", true)]
    [InlineData("chrome", false)]
    [InlineData(null, false)]
    public void Ignored_apps_match_with_or_without_exe(string? app, bool ignored) =>
        Assert.Equal(ignored, new AppSettings { IgnoredApps = ["KeePassXC.exe", " vault "] }.Ignores(app));

    [Theory]
    [InlineData("Ctrl+Alt+Z", "Ctrl+Alt+Z")]
    [InlineData("alt + shift + f8", "Alt+Shift+F8")]
    [InlineData("Z", null)]
    [InlineData("Shift+Z", null)]
    [InlineData("Ctrl+", null)]
    [InlineData("Ctrl+Banana", null)]
    [InlineData("", null)]
    public void Reads_shortcuts(string text, string? expected) => Assert.Equal(expected, HotKey.Parse(text)?.ToString());
}
