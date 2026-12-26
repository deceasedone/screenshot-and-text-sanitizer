using System.Drawing.Drawing2D;
using Sanitizer.Core;

namespace Sanitizer.App;

/// <summary>The tray icon, its menu, and the wiring between the parts.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private const int RestoreHotKey = 1;

    private readonly string _path;
    private readonly MessageWindow _window;
    private readonly ClipboardGuard _guard;
    private readonly NoticeForm _notice = new();
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _on = new("Protection on");
    private readonly ToolStripMenuItem _restore = new("Bring back original");
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly Icon _iconOn = DrawIcon(Color.FromArgb(46, 160, 90)), _iconOff = DrawIcon(Color.FromArgb(130, 130, 135));
    private AppSettings _settings;
    private SavedScreenshotWatcher? _watcher;
    private SettingsForm? _open;

    public TrayApp(string settingsPath)
    {
        _path = settingsPath;
        var firstRun = !File.Exists(_path);
        _settings = AppSettings.Load(_path);
        _ = _notice.Handle; // Created here so other threads can hand it messages.

        _window = new MessageWindow();
        _guard = new ClipboardGuard(new SystemClipboard(_window.Handle), _settings, TimeProvider.System);
        _guard.Notice += Show;
        _guard.Replaced += original => _ = ClipboardHistory.RemoveAsync(original);
        _window.ClipboardChanged += () => _ = _guard.ClipboardChangedAsync();
        _window.HotKeyPressed += _guard.RestoreOriginal;

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([_on, _restore, new ToolStripSeparator(), new ToolStripMenuItem("Settings…", null, (_, _) => OpenSettings()), new ToolStripSeparator(), new ToolStripMenuItem("Exit", null, (_, _) => ExitThread())]);
        _on.Click += (_, _) => Change(_settings with { Enabled = !_settings.Enabled });
        _restore.Click += (_, _) => _guard.RestoreOriginal();
        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => OpenSettings();
        _timer.Tick += (_, _) => _guard.Tick();
        _timer.Start();

        Apply();
        if (firstRun) TrySave();
        if (firstRun) Show("Protection is on", "Look for the shield near the clock to change settings");
        _ = Task.Run(WarmUpAsync);
    }

    private void Change(AppSettings settings)
    {
        _settings = settings;
        TrySave();
        Apply();
    }

    private void Apply()
    {
        _guard.Apply(_settings);
        _on.Checked = _settings.Enabled;
        _restore.ShortcutKeyDisplayString = _settings.RestoreShortcut;
        _tray.Icon = _settings.Enabled ? _iconOn : _iconOff;
        _tray.Text = _settings.Enabled ? "Clipboard Sanitizer: on" : "Clipboard Sanitizer: off";

        _watcher?.Dispose();
        _watcher = null;
        if (_settings is { Enabled: true, CleanSavedScreenshots: true })
        {
            if (SavedScreenshotWatcher.FindFolder() is { } folder) _watcher = new SavedScreenshotWatcher(folder, () => _guard.Detector, Show);
            else Show("Saved screenshots are not being cleaned", "The Screenshots folder was not found.");
        }

        if (!_window.SetHotKey(RestoreHotKey, HotKey.Parse(_settings.RestoreShortcut)))
            Show("Shortcut not available", $"{_settings.RestoreShortcut} is used by another program. Choose another in Settings.");
#if !DEBUG
        try { Autostart.Set(_settings.StartWithWindows); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { Show("Start with Windows not changed", "Windows did not allow it."); }
#endif
    }

    private void OpenSettings()
    {
        if (_open is not null) { _open.Activate(); return; }
        using (_open = new SettingsForm(_settings))
        {
            _open.Icon = _iconOn;
            // Protection may have been switched on or off from the menu while this was open.
            if (_open.ShowDialog() == DialogResult.OK) Change(_open.Result with { Enabled = _settings.Enabled });
        }
        _open = null;
    }

    private void TrySave()
    {
        try { _settings.Save(_path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Show("Settings not saved", "They will be lost when the program closes."); }
    }

    private void Show(string title, string detail)
    {
        if (_notice.IsDisposed) return;
        if (_notice.InvokeRequired) _notice.BeginInvoke(() => _notice.ShowNotice(title, detail));
        else _notice.ShowNotice(title, detail);
    }

    /// <summary>The first check is slow while things load; do it before the first real copy.</summary>
    private async Task WarmUpAsync()
    {
        try
        {
            _guard.Detector.Find("warm up");
            using var blank = new Bitmap(200, 60);
            await ImageRedactor.CleanAsync(blank, _guard.Detector);
        }
        catch (InvalidOperationException) { Show("Pictures cannot be checked", "Add the English language pack in Windows Settings. Copied text is still cleaned."); }
    }

    private static Icon DrawIcon(Color color)
    {
        using var image = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(image))
        using (var shield = new GraphicsPath())
        using (var fill = new SolidBrush(color))
        using (var tick = new Pen(Color.White, 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            shield.AddLines((PointF[])[new(16, 1), new(29, 6), new(29, 15)]);
            shield.AddBezier(29, 15, 29, 23, 23, 28, 16, 31);
            shield.AddBezier(16, 31, 9, 28, 3, 23, 3, 15);
            shield.AddLine(3, 6, 16, 1);
            g.FillPath(fill, shield);
            g.DrawLines(tick, (PointF[])[new(10, 16), new(14.5f, 20.5f), new(22.5f, 11.5f)]);
        }
        var handle = image.GetHicon();
        try { using var borrowed = Icon.FromHandle(handle); return (Icon)borrowed.Clone(); }
        finally { Native.DestroyIcon(handle); }
    }

    protected override void ExitThreadCore()
    {
        _tray.Visible = false;
        _timer.Dispose();
        _watcher?.Dispose();
        _window.Dispose();
        _tray.Dispose();
        _notice.Dispose();
        base.ExitThreadCore();
    }

    private sealed class MessageWindow : NativeWindow, IDisposable
    {
        public event Action? ClipboardChanged, HotKeyPressed;

        public MessageWindow()
        {
            CreateHandle(new CreateParams { Caption = "ClipboardSanitizer", Parent = -3 }); // Message-only window.
            if (!Native.AddClipboardFormatListener(Handle)) throw new System.ComponentModel.Win32Exception();
        }

        public bool SetHotKey(int id, HotKey? key)
        {
            Native.UnregisterHotKey(Handle, id);
            return key is { } value && Native.RegisterHotKey(Handle, id, value.Modifiers, (uint)value.Key);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == Native.WM_CLIPBOARDUPDATE) ClipboardChanged?.Invoke();
            else if (message.Msg == Native.WM_HOTKEY) HotKeyPressed?.Invoke();
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            Native.RemoveClipboardFormatListener(Handle);
            DestroyHandle();
        }
    }
}
