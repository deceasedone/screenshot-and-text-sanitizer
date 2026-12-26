namespace Sanitizer.App;

internal sealed record HeldOriginal(ClipboardContent Original, ClipboardContent Clean);

/// <summary>Keeps the last original in memory for a minute, and never anywhere else.</summary>
internal sealed class OriginalVault(TimeProvider clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private HeldOriginal? _held;
    private DateTimeOffset _expires;

    public HeldOriginal? Current
    {
        get
        {
            if (_held is not null && clock.GetUtcNow() >= _expires) _held = null;
            return _held;
        }
    }

    public void Hold(ClipboardContent original, ClipboardContent clean)
    {
        _held = new HeldOriginal(original, clean);
        KeepForFullTime();
    }

    public void KeepForFullTime() => _expires = clock.GetUtcNow() + Lifetime;
}
