using System.Text;
using Sanitizer.App;

namespace Sanitizer.Tests;

public class ClipboardGuardTests
{
    private sealed class FakeClipboard : IClipboard
    {
        public ClipboardContent Content = new();
        public uint Sequence;
        public bool Skip, Secret, Busy;
        public Action? BeforeWrite;
        public string? SourceApp { get; set; } = "notepad";

        public void Copy(ClipboardContent content) => (Content, Sequence, Skip, Secret) = (content, Sequence + 1, false, false);
        public ClipboardSnapshot? Read() => Busy ? null : new(Content, Sequence, Skip);

        public WriteResult Write(ClipboardContent content, uint? expected, bool secret, out uint sequence)
        {
            BeforeWrite?.Invoke();
            BeforeWrite = null;
            sequence = Sequence;
            if (Busy) return WriteResult.Busy;
            if (expected is not null && expected != Sequence) return WriteResult.ChangedMeanwhile;
            (Content, Skip, Secret) = (content, true, secret);
            sequence = ++Sequence;
            return WriteResult.Done;
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly FakeClipboard _clipboard = new();
    private readonly Clock _clock = new();
    private readonly List<string> _notices = [];
    private static readonly string Secret = "key " + Fakes.GitHub;

    private ClipboardGuard Guard(AppSettings? settings = null)
    {
        var guard = new ClipboardGuard(_clipboard, settings ?? new AppSettings(), _clock);
        guard.Notice += (title, detail) => _notices.Add($"{title}: {detail}");
        return guard;
    }

    private async Task<ClipboardGuard> CopyAsync(ClipboardContent content, AppSettings? settings = null)
    {
        var guard = Guard(settings);
        _clipboard.Copy(content);
        await guard.ClipboardChangedAsync();
        return guard;
    }

    [Fact]
    public async Task Cleans_text_and_drops_the_formatted_copies()
    {
        await CopyAsync(new(Secret, Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(Secret)));
        Assert.Equal(new ClipboardContent("key [API_KEY]"), _clipboard.Content);
        Assert.Equal("1 item hidden: Ctrl+Alt+Z brings back the original for 60 seconds", Assert.Single(_notices));
    }

    [Fact]
    public async Task Drops_a_link_that_hides_a_key()
    {
        await CopyAsync(new("click here", Encoding.UTF8.GetBytes($"<a href=\"https://x.test/{Fakes.GitHub}\">click here</a>")));
        Assert.Equal(new ClipboardContent("click here"), _clipboard.Content);
    }

    [Fact]
    public async Task Leaves_harmless_content_exactly_as_it_was()
    {
        var content = new ClipboardContent("hello", [1, 2], [3]);
        await CopyAsync(content);
        Assert.Same(content, _clipboard.Content);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task Cleans_a_picture()
    {
        var (image, _) = Screens.Draw(["mail asha.rao@example.com"]);
        await CopyAsync(new(Image: image));
        Assert.True(!ReferenceEquals(image, _clipboard.Content.Image), string.Join(" | ", _notices));
        Assert.StartsWith("1 item hidden", Assert.Single(_notices));
    }

    [Fact]
    public async Task Never_overwrites_something_copied_in_the_meantime()
    {
        _clipboard.BeforeWrite = () => _clipboard.Copy(new("newer"));
        await CopyAsync(new(Secret));
        Assert.Equal("newer", _clipboard.Content.Text);
    }

    [Fact]
    public async Task Cleans_a_newer_secret_copied_in_the_meantime()
    {
        _clipboard.BeforeWrite = () => _clipboard.Copy(new("mail a@b.com"));
        await CopyAsync(new(Secret));
        Assert.Equal("mail [EMAIL]", _clipboard.Content.Text);
    }

    [Fact]
    public async Task Does_nothing_when_switched_off_or_the_app_is_ignored_or_the_content_is_private()
    {
        await CopyAsync(new(Secret), new AppSettings { Enabled = false });
        Assert.Equal(Secret, _clipboard.Content.Text);

        _clipboard.SourceApp = "KeePassXC";
        await CopyAsync(new(Secret));
        Assert.Equal(Secret, _clipboard.Content.Text);

        _clipboard.SourceApp = "notepad";
        _clipboard.Copy(new(Secret));
        _clipboard.Skip = true;
        await Guard().ClipboardChangedAsync();
        Assert.Equal(Secret, _clipboard.Content.Text);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task Restores_the_full_original_and_keeps_it_out_of_history()
    {
        var original = new ClipboardContent(Secret, [1], [2]);
        var guard = await CopyAsync(original);
        guard.RestoreOriginal();
        Assert.Same(original, _clipboard.Content);
        Assert.True(_clipboard.Secret);
    }

    [Fact]
    public async Task Forgets_the_original_after_a_minute()
    {
        var guard = await CopyAsync(new(Secret));
        _clock.Now += TimeSpan.FromSeconds(60);
        guard.RestoreOriginal();
        Assert.Equal("key [API_KEY]", _clipboard.Content.Text);
        Assert.StartsWith("Nothing to restore", _notices[^1]);
    }

    [Fact]
    public async Task Cleans_a_restored_original_again_after_a_minute()
    {
        var guard = await CopyAsync(new(Secret));
        _clock.Now += TimeSpan.FromSeconds(50);
        guard.RestoreOriginal();
        _clock.Now += TimeSpan.FromSeconds(59);
        guard.Tick();
        Assert.Equal(Secret, _clipboard.Content.Text);
        _clock.Now += TimeSpan.FromSeconds(1);
        guard.Tick();
        Assert.Equal("key [API_KEY]", _clipboard.Content.Text);
    }

    [Fact]
    public async Task Leaves_a_later_copy_alone_when_the_minute_is_up()
    {
        var guard = await CopyAsync(new(Secret));
        guard.RestoreOriginal();
        _clipboard.Copy(new("later"));
        _clock.Now += TimeSpan.FromSeconds(61);
        guard.Tick();
        Assert.Equal("later", _clipboard.Content.Text);
    }

    [Fact]
    public async Task Says_so_when_the_clipboard_cannot_be_checked()
    {
        _clipboard.Busy = true;
        await CopyAsync(new(Secret));
        Assert.StartsWith("Not checked", Assert.Single(_notices));
    }
}
