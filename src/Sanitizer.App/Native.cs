using System.Runtime.InteropServices;

namespace Sanitizer.App;

internal static class Native
{
    public const int WM_CLIPBOARDUPDATE = 0x031D, WM_HOTKEY = 0x0312;
    public const uint CF_BITMAP = 2, CF_DIB = 8, CF_UNICODETEXT = 13;
    public const uint GMEM_MOVEABLE = 2;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

    [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(nint window);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(nint window);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool OpenClipboard(nint window);
    [DllImport("user32.dll")] public static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] public static extern bool EmptyClipboard();
    [DllImport("user32.dll")] public static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SetClipboardData(uint format, nint memory);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] public static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(nint icon);

    [DllImport("kernel32.dll")] public static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] public static extern nint GlobalFree(nint memory);
    [DllImport("kernel32.dll")] public static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32.dll")] public static extern nuint GlobalSize(nint memory);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    public static extern string SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid folder, uint flags, nint token);
}
