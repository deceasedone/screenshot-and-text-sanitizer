using Microsoft.Win32;

namespace Sanitizer.App;

internal static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "ClipboardSanitizer";

    /// <summary>Also corrects the path when the program was moved.</summary>
    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (on) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
