namespace Sanitizer.App;

/// <summary>A key combination such as "Ctrl+Alt+Z".</summary>
internal readonly record struct HotKey(Keys Key, bool Ctrl, bool Alt, bool Shift)
{
    public uint Modifiers => (Alt ? 1u : 0) | (Ctrl ? 2u : 0) | (Shift ? 4u : 0) | 0x4000; // No repeat while held.

    public override string ToString() => (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Key;

    /// <summary>Needs Ctrl or Alt, so ordinary typing can never trigger it.</summary>
    public static HotKey? Parse(string text)
    {
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        bool Has(string name) => parts.SkipLast(1).Contains(name, StringComparer.OrdinalIgnoreCase);
        var known = parts.SkipLast(1).All(p => p.ToLowerInvariant() is "ctrl" or "alt" or "shift");
        return known && (Has("Ctrl") || Has("Alt")) && Enum.TryParse<Keys>(parts[^1], true, out var key) && key != Keys.None && !char.IsAsciiDigit(parts[^1][0])
            ? new HotKey(key, Has("Ctrl"), Has("Alt"), Has("Shift")) : null;
    }
}
