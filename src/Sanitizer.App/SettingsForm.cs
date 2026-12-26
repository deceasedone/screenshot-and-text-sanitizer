using Sanitizer.Core;

namespace Sanitizer.App;

internal sealed class SettingsForm : Form
{
    private static readonly (SecretKind[] Kinds, string Name)[] Choices =
    [
        ([SecretKind.ApiKey], "API keys"),
        ([SecretKind.Token], "Login tokens"),
        ([SecretKind.PrivateKey], "Private keys"),
        ([SecretKind.Password], "Passwords with a label (password: …)"),
        ([SecretKind.Card], "Payment cards"),
        ([SecretKind.Email], "Email addresses"),
        ([SecretKind.Phone], "Phone numbers"),
        ([SecretKind.Aadhaar], "Aadhaar"),
        ([SecretKind.Pan], "PAN"),
        ([SecretKind.Upi], "UPI"),
        ([SecretKind.Ifsc], "IFSC"),
    ];

    private readonly AppSettings _before;
    private readonly CheckedListBox _kinds = new() { CheckOnClick = true, IntegralHeight = false, Height = 226, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox _words = Lines();
    private readonly TextBox _apps = Lines();
    private readonly TextBox _shortcut = new() { ReadOnly = true, BackColor = SystemColors.Window };
    private readonly CheckBox _autostart = new() { Text = "Start with Windows", AutoSize = true };
    private readonly CheckBox _saved = new() { Text = "Also clean saved screenshot files (replaces the file, cannot be undone)", AutoSize = true };

    public AppSettings Result { get; private set; }

    public SettingsForm(AppSettings settings)
    {
        _before = Result = settings;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Clipboard Sanitizer settings";
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        foreach (var (kinds, name) in Choices) _kinds.Items.Add(name, !kinds.Any(settings.SwitchedOff.Contains));
        _words.Lines = [.. settings.CustomWords];
        _apps.Lines = [.. settings.IgnoredApps];
        _shortcut.Text = settings.RestoreShortcut;
        _autostart.Checked = settings.StartWithWindows;
        _saved.Checked = settings.CleanSavedScreenshots;
        _shortcut.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            if (e.KeyCode is Keys.ControlKey or Keys.Menu or Keys.ShiftKey) return;
            if (HotKey.Parse(new HotKey(e.KeyCode, e.Control, e.Alt, e.Shift).ToString()) is { } pressed) _shortcut.Text = pressed.ToString();
        };

        var save = new Button { Text = "Save", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) => Result = Collect();
        (AcceptButton, CancelButton) = (null, cancel);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 0) };
        buttons.Controls.AddRange([cancel, save]);

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16), Location = Point.Empty };
        Add("What to hide", _kinds);
        Add("Your own words to hide, one per line", _words);
        Add("Apps to ignore, one per line (program name, such as KeePassXC)", _apps);
        Add("Shortcut to bring back the original (click, then press the keys)", _shortcut);
        _autostart.Margin = new Padding(0, 14, 0, 0);
        layout.Controls.AddRange([_autostart, _saved, buttons]);
        _saved.Margin = new Padding(0, 4, 0, 0);
        Controls.Add(layout);
        ResumeLayout(true);

        void Add(string label, Control control)
        {
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, layout.Controls.Count == 0 ? 0 : 12, 0, 4) });
            control.Width = 440;
            control.Margin = Padding.Empty;
            control.AccessibleName = label;
            layout.Controls.Add(control);
        }
    }

    private AppSettings Collect() => _before with
    {
        SwitchedOff = [.. Choices.Where((_, i) => !_kinds.GetItemChecked(i)).SelectMany(c => c.Kinds)],
        CustomWords = Entries(_words),
        IgnoredApps = Entries(_apps),
        RestoreShortcut = _shortcut.Text,
        StartWithWindows = _autostart.Checked,
        CleanSavedScreenshots = _saved.Checked,
    };

    private static string[] Entries(TextBox box) => [.. box.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).Distinct()];
    private static TextBox Lines() => new() { Multiline = true, Height = 74, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
}
