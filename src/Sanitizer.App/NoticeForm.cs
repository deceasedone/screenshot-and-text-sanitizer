namespace Sanitizer.App;

/// <summary>A small message above the taskbar. Never takes focus and stays out of screenshots.</summary>
internal sealed class NoticeForm : Form
{
    private readonly Label _title = new() { AutoSize = true, ForeColor = Color.White };
    private readonly Label _detail = new() { AutoSize = true, ForeColor = Color.FromArgb(190, 190, 195) };
    private readonly System.Windows.Forms.Timer _timer = new();

    public NoticeForm()
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(32, 32, 36);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16, 12, 16, 12);
        Font = new Font("Segoe UI", 9f);
        _title.Font = new Font("Segoe UI Semibold", 10.5f);
        _title.Margin = new Padding(0, 0, 0, 3);
        _detail.Margin = Padding.Empty;

        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Location = new Point(16, 12) };
        stack.Controls.AddRange([_title, _detail]);
        Controls.Add(stack);
        foreach (Control control in (Control[])[this, stack, _title, _detail]) control.Click += (_, _) => Hide();
        _timer.Tick += (_, _) => { _timer.Stop(); Hide(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var values = base.CreateParams;
            values.ExStyle |= 0x08000000 | 0x80 | 0x8; // No activation, tool window, always on top.
            return values;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
    }

    public void ShowNotice(string title, string detail)
    {
        (_title.Text, _detail.Text) = (title, detail);
        _ = Handle;
        PerformLayout();
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
        if (!Visible) Show();
        _timer.Stop();
        _timer.Interval = title.Contains("hidden") || title.Contains("restored") ? 3000 : 5000;
        _timer.Start();
    }
}
