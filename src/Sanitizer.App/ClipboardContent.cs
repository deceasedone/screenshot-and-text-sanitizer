namespace Sanitizer.App;

/// <summary>The parts of the clipboard this app handles.</summary>
internal sealed record ClipboardContent(string? Text = null, byte[]? Html = null, byte[]? Rtf = null, Bitmap? Image = null)
{
    public bool IsEmpty => string.IsNullOrEmpty(Text) && Image is null;
}

/// <param name="Sequence">Windows' change counter at the moment of reading.</param>
/// <param name="Skip">Written by this app, or marked private by a password manager.</param>
internal sealed record ClipboardSnapshot(ClipboardContent Content, uint Sequence, bool Skip);

internal enum WriteResult { Done, ChangedMeanwhile, Busy }

internal interface IClipboard
{
    /// <summary>Name of the program that put the current content there, without ".exe".</summary>
    string? SourceApp { get; }

    /// <summary>Null when another program is holding the clipboard.</summary>
    ClipboardSnapshot? Read();

    /// <summary>Replaces everything on the clipboard, unless it changed since <paramref name="expected"/>.</summary>
    /// <param name="secret">Ask Windows and clipboard managers not to record it.</param>
    WriteResult Write(ClipboardContent content, uint? expected, bool secret, out uint sequence);
}
