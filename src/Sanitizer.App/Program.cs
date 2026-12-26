namespace Sanitizer.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var only = new Mutex(true, @"Local\ClipboardSanitizer", out var first);
        if (!first)
        {
            MessageBox.Show("Clipboard Sanitizer is already running. Look for the shield near the clock.", "Clipboard Sanitizer");
            return;
        }
        // A different settings file can be given, which is handy for trying things out.
        Application.Run(new TrayApp(args is ["--settings", var path] ? path : AppSettings.DefaultPath));
    }
}
