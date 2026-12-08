using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using CrispDock.Settings;
using Microsoft.Win32;

namespace CrispDock.Forms;

public sealed class SettingsForm : Form
{
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;
    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

    private readonly AppSettings _settings;
    private readonly Func<AppSettings, bool> _apply;
    private readonly Action? _onCheckUpdates;
    private readonly Action? _onUninstall;
    private readonly string _versionText;

    private readonly ToggleSwitch _shakeEnabled;
    private readonly ModernSlider _sensitivity;
    private readonly ToggleSwitch _autoClose;
    private readonly ToggleSwitch _autoStart;
    private readonly ToggleSwitch _autoUpdate;
    private readonly ToggleSwitch _hotkeyEnabled;
    private readonly ToggleSwitch _suppressFullscreenToggle;
    private readonly HotkeyInputBox _hotkeyBox;
    private readonly RoundedButton _clearHotkeyBtn;
    private readonly SegmentedControl _themeControl;
    private readonly RoundedButton _saveBtn;
    private readonly RoundedButton _cancelBtn;
    private readonly LinkButtonFlat _updatesLink;
    private readonly LinkButtonFlat _uninstallLink;
    private readonly Label _versionLabel;

    private readonly Panel _header;
    private readonly CloseGlyphButton _closeBtn;
    private readonly Panel _footerSeparator;

    private uint _capturedModifiers;
    private uint _capturedKey;
    private string _capturedDisplay;

    private enum UiThemeMode { Dark, Light }
    private UiThemeMode _uiTheme = UiThemeMode.Dark;
    private bool IsLight => _uiTheme == UiThemeMode.Light;

    private Color Bg => IsLight ? Color.FromArgb(245, 245, 247) : Color.FromArgb(20, 24, 32);
    private Color Border => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(42, 52, 71);
    private Color Text1 => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(242, 246, 252);
    private Color Text2 => IsLight ? Color.FromArgb(110, 110, 115) : Color.FromArgb(148, 160, 180);
    private Color Text3 => IsLight ? Color.FromArgb(60, 60, 67) : Color.FromArgb(210, 210, 210);
    private Color Accent => IsLight ? Color.FromArgb(0, 122, 255) : Color.FromArgb(0, 229, 255);
    private Color AccentTextOn => IsLight ? Color.White : Color.FromArgb(9, 16, 23);
    private Color InputBg => IsLight ? Color.White : Color.FromArgb(34, 42, 56);
    private Color InputBorder => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(60, 74, 96);
    private Color BtnBg => IsLight ? Color.White : Color.FromArgb(34, 42, 56);
    private Color BtnFg => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(230, 230, 230);
    private Color BtnBorder => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(60, 74, 96);
    private Color HeaderSep => IsLight ? Color.FromArgb(220, 220, 225) : Color.FromArgb(36, 46, 62);

    public SettingsForm(AppSettings settings, Func<AppSettings, bool> apply, Action? onCheckUpdates = null, Action? onUninstall = null, string? versionText = null)
    {
        _settings = settings;
        _apply = apply;
        _onCheckUpdates = onCheckUpdates;
        _onUninstall = onUninstall;
        _versionText = CleanVersion(versionText ?? Application.ProductVersion);
        _capturedModifiers = settings.HotkeyModifiers;
        _capturedKey = settings.HotkeyKey;
        _capturedDisplay = settings.HotkeyDisplay;
        _uiTheme = ResolveTheme(settings.Theme);

        Text = "CrispDock - Einstellungen";
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 628);
        BackColor = Bg;
        ForeColor = Text1;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        KeyPreview = true;
        DoubleBuffered = true;
        Padding = new Padding(1);

        _header = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Bg };
        _header.Paint += (_, e) =>
        {
            e.Graphics.Clear(Bg);
            using var pen = new Pen(HeaderSep);
            e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        };
        _header.MouseDown += Header_MouseDown;

        var title = new Label
        {
            Text = "CrispDock",
            Font = new Font("Segoe UI Semibold", 13f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 16),
            BackColor = Color.Transparent
        };
        title.MouseDown += Header_MouseDown;

        var subtitle = new Label
        {
            Text = "Einstellungen",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            AutoSize = true,
            Location = new Point(0, 20),
            BackColor = Color.Transparent
        };
        subtitle.MouseDown += Header_MouseDown;

        _closeBtn = new CloseGlyphButton
        {
            Size = new Size(30, 30),
            Location = new Point(ClientSize.Width - 44, 14),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        _closeBtn.Click += (_, _) => Close();

        _header.Controls.Add(title);
        _header.Controls.Add(subtitle);
        _header.Controls.Add(_closeBtn);
        var titleWidth = TextRenderer.MeasureText(title.Text, title.Font).Width;
        subtitle.Location = new Point(title.Left + titleWidth + 2, 20);
        _closeBtn.BringToFront();

        int y = 78;
        _shakeEnabled = MakeToggle(new Point(24, y), settings.ShakeToOpenEnabled, "Shake-to-Open aktivieren (Maus schütteln beim Ziehen)");
        _shakeEnabled.CheckedChanged += (_, _) => UpdateSensitivityEnabled();
        y += 42;

        var sensLabel = MakeLabel("Empfindlichkeit", new Point(24, y), Text2, 9f);
        y += 26;
        _sensitivity = new ModernSlider
        {
            Location = new Point(24, y),
            Size = new Size(420, 48),
            Min = 0,
            Max = 100,
            Value = Math.Clamp(settings.ShakeSensitivity, 0, 100)
        };
        y += 64;

        _hotkeyEnabled = MakeToggle(new Point(24, y), settings.HotkeyEnabled, "Globalen Hotkey aktivieren");
        _hotkeyEnabled.CheckedChanged += (_, _) => UpdateHotkeyEnabled();
        y += 42;

        var hotkeyLabel = MakeLabel("Hotkey", new Point(24, y + 6), Text2, 9f);
        _hotkeyBox = new HotkeyInputBox
        {
            Location = new Point(90, y),
            Size = new Size(250, 36),
            TextValue = settings.HotkeyDisplay
        };
        _hotkeyBox.HotkeyCaptured += (mods, key, display) =>
        {
            _capturedModifiers = mods;
            _capturedKey = key;
            _capturedDisplay = display;
        };

        _clearHotkeyBtn = new RoundedButton
        {
            Text = "Zurücksetzen",
            Location = new Point(350, y),
            Size = new Size(118, 36)
        };
        _clearHotkeyBtn.Click += (_, _) =>
        {
            _capturedModifiers = 0x0002 | 0x0004;
            _capturedKey = 0x44;
            _capturedDisplay = "Ctrl + Shift + D";
            _hotkeyBox.TextValue = _capturedDisplay;
        };
        y += 56;

        _suppressFullscreenToggle = MakeToggle(new Point(24, y), settings.SuppressHotkeyInFullscreen, "Hotkeys in Vollbild-Spielen automatisch pausieren");
        y += 38;

        _autoClose = MakeToggle(new Point(24, y), settings.AutoCloseAfterDragOut, "Shelf nach Drag-Out automatisch schließen"); y += 38;
        _autoStart = MakeToggle(new Point(24, y), settings.AutoStartEnabled, "Mit Windows starten (Autostart)"); y += 38;
        _autoUpdate = MakeToggle(new Point(24, y), settings.AutoUpdateEnabled, "Automatisch nach Updates suchen"); y += 46;

        var themeLabel = MakeLabel("Darstellung", new Point(24, y + 6), Text2, 9f);
        _themeControl = new SegmentedControl
        {
            Location = new Point(120, y),
            Size = new Size(260, 34),
            Items = new[] { "Dunkel", "Hell", "System" },
            SelectedIndex = ThemeToIndex(settings.Theme)
        };
        _themeControl.SelectedIndexChanged += (_, _) => ApplyTheme(ResolveTheme(IndexToTheme(_themeControl.SelectedIndex)));
        y += 64;

        // Actions (left-aligned under main content column)
        int buttonsY = _themeControl.Bottom + 18;
        const int footerH = 36;
        _saveBtn = new RoundedButton
        {
            Text = "Speichern",
            Location = new Point(24, buttonsY),
            Size = new Size(96, footerH),
            IsPrimary = true
        };
        _saveBtn.Click += SaveBtn_Click;

        _cancelBtn = new RoundedButton
        {
            Text = "Abbrechen",
            Location = new Point(128, buttonsY),
            Size = new Size(96, footerH)
        };
        _cancelBtn.Click += (_, _) => Close();

        int separatorY = buttonsY + footerH + 20;
        _footerSeparator = new Panel
        {
            Location = new Point(0, separatorY),
            Size = new Size(ClientSize.Width, 1),
            Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            BackColor = IsLight ? Color.FromArgb(229, 229, 234) : Color.FromArgb(34, 41, 56)
        };

        int footerY = separatorY + 14;
        _versionLabel = MakeLabel($"CrispDock {_versionText}", new Point(24, footerY + 2), Text2, 8.75f);

        _updatesLink = new LinkButtonFlat
        {
            Text = "Nach Updates suchen",
            AutoSize = true
        };
        _updatesLink.Click += (_, _) => _onCheckUpdates?.Invoke();

        _uninstallLink = new LinkButtonFlat
        {
            Text = "Deinstallieren",
            AutoSize = true
        };
        _uninstallLink.Click += (_, _) => _onUninstall?.Invoke();

        Controls.Add(_header);
        Controls.Add(_shakeEnabled);
        Controls.Add(sensLabel);
        Controls.Add(_sensitivity);
        Controls.Add(_hotkeyEnabled);
        Controls.Add(hotkeyLabel);
        Controls.Add(_hotkeyBox);
        Controls.Add(_clearHotkeyBtn);
        Controls.Add(_suppressFullscreenToggle);
        Controls.Add(_autoClose);
        Controls.Add(_autoStart);
        Controls.Add(_autoUpdate);
        Controls.Add(themeLabel);
        Controls.Add(_themeControl);
        Controls.Add(_saveBtn);
        Controls.Add(_cancelBtn);
        Controls.Add(_footerSeparator);
        Controls.Add(_versionLabel);
        Controls.Add(_updatesLink);
        Controls.Add(_uninstallLink);

        UpdateSensitivityEnabled();
        UpdateHotkeyEnabled();
        LayoutFooterLinks();
        ApplyTheme(_uiTheme);
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int pref = DWMWCP_ROUND;
            DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
        }
        catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Border);
        e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutControls();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        LayoutControls();
    }

    private void LayoutControls()
    {
        if (_closeBtn == null || _header == null) return;
        _closeBtn.Size = new Size(30, 30);
        _closeBtn.Location = new Point(ClientSize.Width - 44, 14);
        _closeBtn.BringToFront();
        LayoutFooterLinks();
    }

    private void LayoutFooterLinks()
    {
        if (_footerSeparator == null || _updatesLink == null || _uninstallLink == null || _versionLabel == null) return;

        int footerY = _footerSeparator.Bottom + 14;
        _versionLabel.Location = new Point(24, footerY + 2);

        // Right-align links in footer row: [Nach Updates suchen] 16px [Deinstallieren]
        int rightEdge = ClientSize.Width - 24;
        int uninstallWidth = _uninstallLink.PreferredSize.Width;
        int updatesWidth = _updatesLink.PreferredSize.Width;
        _uninstallLink.Location = new Point(rightEdge - uninstallWidth, footerY);
        _updatesLink.Location = new Point(_uninstallLink.Left - 16 - updatesWidth, footerY);
    }

    private void Header_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static string CleanVersion(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return "v1.1.7";
        v = v.Trim();
        int plus = v.IndexOf('+');
        if (plus >= 0) v = v[..plus];
        if (!v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = "v" + v;
        return v;
    }

    private static UiThemeMode ResolveTheme(string? setting)
    {
        if (string.Equals(setting, "Light", StringComparison.OrdinalIgnoreCase)) return UiThemeMode.Light;
        if (string.Equals(setting, "System", StringComparison.OrdinalIgnoreCase))
            return IsWindowsLightMode() ? UiThemeMode.Light : UiThemeMode.Dark;
        return UiThemeMode.Dark;
    }

    private static bool IsWindowsLightMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int i) return i != 0;
        }
        catch { }
        return false;
    }

    private static int ThemeToIndex(string? theme)
    {
        if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase)) return 1;
        if (string.Equals(theme, "System", StringComparison.OrdinalIgnoreCase)) return 2;
        return 0;
    }

    private static string IndexToTheme(int index) => index switch
    {
        1 => "Light",
        2 => "System",
        _ => "Dark"
    };

    private ToggleSwitch MakeToggle(Point location, bool value, string text)
    {
        return new ToggleSwitch
        {
            Location = location,
            Checked = value,
            Text = text,
            AutoSize = true
        };
    }

    private Label MakeLabel(string text, Point location, Color color, float size)
    {
        return new Label
        {
            Text = text,
            Location = location,
            AutoSize = true,
            ForeColor = color,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", size, FontStyle.Regular)
        };
    }

    private void UpdateSensitivityEnabled()
    {
        _sensitivity.Enabled = _shakeEnabled.Checked;
        _sensitivity.Invalidate();
    }

    private void UpdateHotkeyEnabled()
    {
        bool enabled = _hotkeyEnabled.Checked;
        _hotkeyBox.Enabled = enabled;
        _clearHotkeyBtn.Enabled = enabled;
        _hotkeyBox.Invalidate();
        _clearHotkeyBtn.Invalidate();
    }

    private void ApplyTheme(UiThemeMode mode)
    {
        _uiTheme = mode;
        BackColor = Bg;
        ForeColor = Text1;
        _header.BackColor = Bg;
        _header.Invalidate();

        foreach (Control c in Controls)
            ApplyThemeToControl(c);

        _closeBtn.ApplyTheme(IsLight);
        _sensitivity.ApplyTheme(IsLight, Accent);
        _hotkeyBox.ApplyTheme(IsLight, InputBg, Text1, InputBorder, Accent);
        _themeControl.ApplyTheme(IsLight, Accent);
        _saveBtn.ApplyTheme(IsLight, primary: true, accent: Accent, accentText: AccentTextOn, bg: BtnBg, fg: BtnFg, border: BtnBorder);
        _cancelBtn.ApplyTheme(IsLight, primary: false, accent: Accent, accentText: AccentTextOn, bg: BtnBg, fg: BtnFg, border: BtnBorder);
        _clearHotkeyBtn.ApplyTheme(IsLight, primary: false, accent: Accent, accentText: AccentTextOn, bg: BtnBg, fg: BtnFg, border: BtnBorder);
        _shakeEnabled.ApplyTheme(IsLight, Accent);
        _hotkeyEnabled.ApplyTheme(IsLight, Accent);
        _suppressFullscreenToggle.ApplyTheme(IsLight, Accent);
        _autoClose.ApplyTheme(IsLight, Accent);
        _autoStart.ApplyTheme(IsLight, Accent);
        _autoUpdate.ApplyTheme(IsLight, Accent);
        _updatesLink.ApplyTheme(IsLight, Accent);
        _uninstallLink.ApplyTheme(IsLight, Accent);
        _footerSeparator.BackColor = IsLight ? Color.FromArgb(229, 229, 234) : Color.FromArgb(34, 41, 56);

        _versionLabel.ForeColor = Text2;
        Invalidate();
    }

    private void ApplyThemeToControl(Control c)
    {
        switch (c)
        {
            case Label lbl when lbl.Parent == _header:
                lbl.ForeColor = lbl.Font.Size >= 12f ? Text1 : Text2;
                lbl.BackColor = Color.Transparent;
                break;
            case Label lbl:
                if (lbl.Text == "Empfindlichkeit" || lbl.Text == "Hotkey" || lbl.Text == "Darstellung")
                    lbl.ForeColor = Text2;
                else if (lbl == _versionLabel)
                    lbl.ForeColor = Text2;
                else
                    lbl.ForeColor = Text2;
                lbl.BackColor = Color.Transparent;
                break;
            case Panel p when ReferenceEquals(p, _footerSeparator):
                p.BackColor = IsLight ? Color.FromArgb(229, 229, 234) : Color.FromArgb(34, 41, 56);
                break;
            case Panel p:
                p.BackColor = Bg;
                foreach (Control child in p.Controls) ApplyThemeToControl(child);
                break;
        }
    }

    private void SaveBtn_Click(object? sender, EventArgs e)
    {
        if (_hotkeyEnabled.Checked)
        {
            if (_capturedKey == 0)
            {
                MessageBox.Show(this,
                    "Bitte einen gültigen Hotkey festlegen oder den Hotkey deaktivieren.",
                    "CrispDock",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                _hotkeyBox.Focus();
                return;
            }
        }

        _settings.ShakeToOpenEnabled = _shakeEnabled.Checked;
        _settings.ShakeSensitivity = _sensitivity.Value;
        _settings.AutoCloseAfterDragOut = _autoClose.Checked;
        _settings.AutoStartEnabled = _autoStart.Checked;
        _settings.AutoUpdateEnabled = _autoUpdate.Checked;
        _settings.HotkeyEnabled = _hotkeyEnabled.Checked;
        _settings.SuppressHotkeyInFullscreen = _suppressFullscreenToggle.Checked;
        _settings.HotkeyModifiers = _capturedModifiers;
        _settings.HotkeyKey = _capturedKey;
        _settings.HotkeyDisplay = string.IsNullOrWhiteSpace(_capturedDisplay) ? _settings.HotkeyDisplay : _capturedDisplay;
        _settings.Theme = IndexToTheme(_themeControl.SelectedIndex);

        try { ApplyAutoStart(_settings.AutoStartEnabled); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Autostart konnte nicht gesetzt werden:\n\n" + ex.Message, "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        try { SettingsStore.Save(_settings); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Einstellungen konnten nicht gespeichert werden:\n\n" + ex.Message, "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        bool hotkeyOk = _apply(_settings);
        if (!hotkeyOk && _settings.HotkeyEnabled)
        {
            MessageBox.Show(this,
                "Der globale Hotkey konnte nicht registriert werden (möglicherweise belegt). Bitte in den Einstellungen einen anderen Hotkey wählen.",
                "CrispDock",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        Close();
    }

    public static void ApplyAutoStart(bool enabled)
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key = Registry.CurrentUser.OpenSubKey(runKey, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(runKey, writable: true);
        if (key == null) return;

        if (enabled)
        {
            string exe = Environment.ProcessPath ?? Application.ExecutablePath;
            key.SetValue("CrispDock", $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue("CrispDock", throwOnMissingValue: false);
        }
    }
}

internal sealed class ToggleSwitch : Control
{
    private bool _checked;
    private bool _hover;
    private bool _isLight;
    private Color _accent = Color.FromArgb(0, 229, 255);

    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        Size = new Size(260, 24);
        BackColor = Color.Transparent;
        TabStop = true;
    }

    public bool Checked
    {
        get => _checked;
        set { if (_checked == value) return; _checked = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); }
    }

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => base.Text; set { base.Text = value ?? string.Empty; Invalidate(); if (AutoSize) Size = PreferredSize; } }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var textSize = TextRenderer.MeasureText(string.IsNullOrEmpty(Text) ? " " : Text, Font);
        return new Size(36 + 10 + textSize.Width + 4, Math.Max(24, textSize.Height + 4));
    }

    public void ApplyTheme(bool isLight, Color accent)
    {
        _isLight = isLight;
        _accent = accent;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Space or Keys.Enter) { Checked = !Checked; e.Handled = true; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? ( _isLight ? Color.FromArgb(245,245,247) : Color.FromArgb(20,24,32)));

        int pillW = 36;
        int pillH = 20;
        int pillY = (Height - pillH) / 2;
        var pillRect = new Rectangle(0, pillY, pillW, pillH);

        Color offTrack = _isLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(62, 72, 88);
        Color offTrackHover = _isLight ? Color.FromArgb(190, 190, 198) : Color.FromArgb(78, 90, 108);
        Color onTrack = _accent;
        Color track = _checked ? onTrack : (_hover ? offTrackHover : offTrack);

        using (var path = Round(pillRect, pillH / 2))
        using (var b = new SolidBrush(track))
            g.FillPath(b, path);

        int knobSize = 14;
        int pad = 3;
        int knobX = _checked ? pillRect.Right - pad - knobSize : pillRect.Left + pad;
        int knobY = pillRect.Top + (pillH - knobSize) / 2;
        var knob = new Rectangle(knobX, knobY, knobSize, knobSize);
        Color knobColor = _checked
            ? (_isLight ? Color.White : Color.FromArgb(9, 16, 23))
            : (_isLight ? Color.White : Color.FromArgb(236, 240, 246));
        using (var b = new SolidBrush(knobColor))
            g.FillEllipse(b, knob);

        var textRect = new Rectangle(pillW + 10, 0, Math.Max(0, Width - pillW - 10), Height);
        Color textColor = Enabled
            ? (_isLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(236, 240, 246))
            : (_isLight ? Color.FromArgb(140, 140, 145) : Color.FromArgb(110, 120, 135));
        TextRenderer.DrawText(g, Text, Font, textRect, textColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    internal static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class SegmentedControl : Control
{
    private string[] _items = Array.Empty<string>();
    private int _selectedIndex;
    private int _hoverIndex = -1;
    private bool _isLight;
    private Color _accent = Color.FromArgb(0, 229, 255);

    public event EventHandler? SelectedIndexChanged;

    public SegmentedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        Size = new Size(240, 34);
        BackColor = Color.Transparent;
        TabStop = true;
    }

    public string[] Items { get => _items; set { _items = value ?? Array.Empty<string>(); Invalidate(); } }
    public int SelectedIndex
    {
        get => _selectedIndex;
        set { int v = Math.Clamp(value, 0, Math.Max(0, _items.Length - 1)); if (_selectedIndex == v) return; _selectedIndex = v; Invalidate(); SelectedIndexChanged?.Invoke(this, EventArgs.Empty); }
    }

    public void ApplyTheme(bool isLight, Color accent)
    {
        _isLight = isLight;
        _accent = accent;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverIndex = -1; Invalidate(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int idx = IndexAt(e.Location);
        if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int idx = IndexAt(e.Location);
        if (idx >= 0) SelectedIndex = idx;
    }

    private int IndexAt(Point p)
    {
        if (_items.Length == 0) return -1;
        if (p.X < 0 || p.X >= Width || p.Y < 0 || p.Y >= Height) return -1;
        int w = Width / _items.Length;
        int idx = Math.Min(_items.Length - 1, p.X / Math.Max(1, w));
        return idx;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? (_isLight ? Color.FromArgb(245,245,247) : Color.FromArgb(20,24,32)));

        if (_items.Length == 0) return;
        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        Color outerBg = _isLight ? Color.FromArgb(232, 232, 237) : Color.FromArgb(34, 42, 56);
        Color outerBorder = _isLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(60, 74, 96);
        using (var path = ToggleSwitch.Round(outer, 8))
        using (var b = new SolidBrush(outerBg))
        using (var p = new Pen(outerBorder))
        {
            g.FillPath(b, path);
            g.DrawPath(p, path);
        }

        int segW = Width / _items.Length;
        for (int i = 0; i < _items.Length; i++)
        {
            var rect = new Rectangle(i * segW + (i == 0 ? 2 : 1), 2, segW - (i == _items.Length - 1 ? 4 : 2), Height - 4);
            bool selected = i == _selectedIndex;
            bool hover = i == _hoverIndex && !selected;

            if (selected)
            {
                using var path = ToggleSwitch.Round(rect, 7);
                using var b = new SolidBrush(_accent);
                g.FillPath(b, path);
            }
            else if (hover)
            {
                using var path = ToggleSwitch.Round(rect, 7);
                using var b = new SolidBrush(_isLight ? Color.FromArgb(220, 220, 225) : Color.FromArgb(48, 58, 74));
                g.FillPath(b, path);
            }

            Color fg = selected
                ? (_isLight ? Color.White : Color.FromArgb(9, 16, 23))
                : (_isLight ? Color.FromArgb(60, 60, 67) : Color.FromArgb(210, 220, 235));
            using var font = new Font(Font.FontFamily, 9f, selected ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(g, _items[i], font, rect, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}

internal sealed class ModernSlider : Control
{
    private int _min;
    private int _max = 100;
    private int _value;
    private bool _hover;
    private bool _dragging;
    private bool _isLight;
    private Color _accent = Color.FromArgb(0, 229, 255);

    public event EventHandler? ValueChanged;

    public ModernSlider()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(360, 48);
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    public int Min { get => _min; set { _min = value; if (_max < _min) _max = _min; _value = Math.Clamp(_value, _min, _max); Invalidate(); } }
    public int Max { get => _max; set { _max = value; if (_max < _min) _min = _max; _value = Math.Clamp(_value, _min, _max); Invalidate(); } }
    public int Value
    {
        get => _value;
        set { int v = Math.Clamp(value, _min, _max); if (_value == v) return; _value = v; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty); }
    }

    public void ApplyTheme(bool isLight, Color accent)
    {
        _isLight = isLight;
        _accent = accent;
        Invalidate();
    }

    private Rectangle TrackRect
    {
        get
        {
            int left = 6;
            int rightPad = 54; // room for value pill
            int trackW = Math.Max(40, Width - left - rightPad);
            int trackY = 14;
            return new Rectangle(left, trackY, trackW, 6);
        }
    }

    private int ThumbX
    {
        get
        {
            var tr = TrackRect;
            float t = (_max == _min) ? 0f : (_value - _min) / (float)(_max - _min);
            return tr.Left + (int)Math.Round(t * tr.Width);
        }
    }

    private Rectangle ThumbRect
    {
        get
        {
            int d = 16;
            var tr = TrackRect;
            int cx = ThumbX;
            int cy = tr.Top + tr.Height / 2;
            return new Rectangle(cx - d / 2, cy - d / 2, d, d);
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (!_dragging) { _hover = false; Invalidate(); } }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        _dragging = true;
        SetValueFromX(e.X);
        Capture = true;
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetValueFromX(e.X);
        else
        {
            bool over = ThumbRect.InflateCopy(4).Contains(e.Location) || TrackRect.InflateCopy(4, 6).Contains(e.Location);
            if (over != _hover) { _hover = over; Invalidate(); }
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
            Invalidate();
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled) return;
        int step = (_max - _min) > 20 ? 2 : 1;
        Value += e.Delta > 0 ? step : -step;
    }

    protected override bool IsInputKey(Keys keyData)
    {
        if (keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        int step = (_max - _min) > 20 ? 2 : 1;
        if (e.KeyCode == Keys.Left) { Value -= step; e.Handled = true; }
        else if (e.KeyCode == Keys.Right) { Value += step; e.Handled = true; }
        else if (e.KeyCode == Keys.Home) { Value = _min; e.Handled = true; }
        else if (e.KeyCode == Keys.End) { Value = _max; e.Handled = true; }
    }

    private void SetValueFromX(int x)
    {
        var tr = TrackRect;
        if (tr.Width <= 0) return;
        float t = Math.Clamp((x - tr.Left) / (float)tr.Width, 0f, 1f);
        Value = _min + (int)Math.Round(t * (_max - _min));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? (_isLight ? Color.FromArgb(245,245,247) : Color.FromArgb(20,24,32)));

        var tr = TrackRect;
        int radius = 3;
        Color inactive = _isLight ? Color.FromArgb(229, 229, 234) : Color.FromArgb(38, 46, 61);
        Color active = Enabled ? _accent : (_isLight ? Color.FromArgb(180,180,185) : Color.FromArgb(90,100,115));

        // inactive track
        using (var path = ToggleSwitch.Round(tr, radius))
        using (var b = new SolidBrush(inactive))
            g.FillPath(b, path);

        // active track
        int fillW = Math.Clamp(ThumbX - tr.Left, 0, tr.Width);
        if (fillW > 0)
        {
            var fill = new Rectangle(tr.Left, tr.Top, fillW, tr.Height);
            using var path = ToggleSwitch.Round(fill, radius);
            using var b = new SolidBrush(active);
            g.FillPath(b, path);
        }

        // thumb hover ring
        var thumb = ThumbRect;
        if (Enabled && (_hover || _dragging || Focused))
        {
            var ring = thumb.InflateCopy(4);
            Color ringColor = Color.FromArgb(_dragging ? 45 : 28, _accent);
            using var b = new SolidBrush(ringColor);
            g.FillEllipse(b, ring);
        }

        // thumb
        Color thumbColor = Enabled ? (_isLight ? Color.White : Color.FromArgb(240, 244, 250)) : (_isLight ? Color.FromArgb(230,230,230) : Color.FromArgb(120,130,145));
        using (var b = new SolidBrush(thumbColor))
            g.FillEllipse(b, thumb);
        using (var p = new Pen(Color.FromArgb(_isLight ? 60 : 90, 0, 0, 0), 1f))
            g.DrawEllipse(p, thumb);

        // labels directly under track (4px gap)
        int labelY = tr.Bottom + 4;
        Color labelColor = _isLight ? Color.FromArgb(110, 110, 115) : Color.FromArgb(148, 160, 180);
        using (var f = new Font("Segoe UI", 8.25f, FontStyle.Regular))
        {
            TextRenderer.DrawText(g, "Leicht", f, new Point(tr.Left - 2, labelY), labelColor);
            var festSize = TextRenderer.MeasureText("Fest", f);
            TextRenderer.DrawText(g, "Fest", f, new Point(tr.Right - festSize.Width + 2, labelY), labelColor);
        }

        // value pill on the right
        string valueText = _value.ToString();
        using (var vf = new Font("Segoe UI Semibold", 8.75f, FontStyle.Bold))
        {
            var sz = TextRenderer.MeasureText(valueText, vf);
            int pillW = Math.Max(34, sz.Width + 14);
            int pillH = 22;
            var pill = new Rectangle(Width - pillW - 2, tr.Top + tr.Height / 2 - pillH / 2, pillW, pillH);
            Color pillBg = _isLight ? Color.FromArgb(232, 242, 255) : Color.FromArgb(28, 54, 72);
            Color pillFg = Enabled ? _accent : labelColor;
            using (var path = ToggleSwitch.Round(pill, pillH / 2))
            using (var b = new SolidBrush(pillBg))
                g.FillPath(b, path);
            TextRenderer.DrawText(g, valueText, vf, pill, pillFg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

internal static class RectExt
{
    public static Rectangle InflateCopy(this Rectangle r, int dx, int dy = int.MinValue)
    {
        if (dy == int.MinValue) dy = dx;
        var n = r;
        n.Inflate(dx, dy);
        return n;
    }
}

internal sealed class HotkeyInputBox : Control
{
    [DllImport("user32.dll")]
    private static extern bool HideCaret(IntPtr hWnd);
    private readonly TextBox _inner;
    private bool _isLight;
    private Color _bg = Color.FromArgb(34, 42, 56);
    private Color _fg = Color.FromArgb(242, 246, 252);
    private Color _border = Color.FromArgb(60, 74, 96);
    private Color _accent = Color.FromArgb(0, 229, 255);
    private bool _focused;

    public event Action<uint, uint, string>? HotkeyCaptured;

    public HotkeyInputBox()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        TabStop = true;

        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            TabStop = false,
            Location = new Point(12, 9),
            Width = 200
        };
        _inner.KeyDown += Inner_KeyDown;
        _inner.GotFocus += (_, _) => { _focused = true; Invalidate(); HideCaret(_inner.Handle); };
        _inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        _inner.MouseDown += (_, _) => { _inner.Focus(); HideCaret(_inner.Handle); };
        _inner.MouseUp += (_, _) => HideCaret(_inner.Handle);
        Controls.Add(_inner);

        Size = new Size(240, 36);
    }

    public string TextValue
    {
        get => _inner.Text;
        set => _inner.Text = value;
    }

    public void ApplyTheme(bool isLight, Color bg, Color fg, Color border, Color accent)
    {
        _isLight = isLight;
        _bg = bg;
        _fg = fg;
        _border = border;
        _accent = accent;
        _inner.BackColor = bg;
        _inner.ForeColor = fg;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); _inner.Focus(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _inner.Focus(); }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_inner == null) return;
        _inner.Location = new Point(12, (Height - _inner.PreferredHeight) / 2);
        _inner.Width = Math.Max(20, Width - 24);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? (_isLight ? Color.FromArgb(245,245,247) : Color.FromArgb(20,24,32)));
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = ToggleSwitch.Round(rect, 8))
        using (var b = new SolidBrush(_bg))
        using (var p = new Pen(_focused ? _accent : _border))
        {
            g.FillPath(b, path);
            g.DrawPath(p, path);
        }
    }

    private void Inner_KeyDown(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;

        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
            return;

        uint mods = 0;
        var parts = new List<string>();
        if (e.Control) { mods |= 0x0002; parts.Add("Ctrl"); }
        if (e.Shift) { mods |= 0x0004; parts.Add("Shift"); }
        if (e.Alt) { mods |= 0x0001; parts.Add("Alt"); }

        if (mods == 0)
        {
            _inner.Text = "Bitte mindestens Strg/Alt/Shift";
            return;
        }

        uint vk = (uint)e.KeyCode;
        string keyName = GetKeyDisplayName(e.KeyCode);
        parts.Add(keyName);

        string display = string.Join(" + ", parts);
        _inner.Text = display;
        HotkeyCaptured?.Invoke(mods, vk, display);
    }

    private static string GetKeyDisplayName(Keys key)
    {
        if (key >= Keys.D0 && key <= Keys.D9) return ((char)('0' + (key - Keys.D0))).ToString();
        if (key >= Keys.A && key <= Keys.Z) return key.ToString().ToUpperInvariant();
        if (key >= Keys.F1 && key <= Keys.F24) return key.ToString().ToUpperInvariant();
        return key switch
        {
            Keys.OemPeriod => ".",
            Keys.Oemcomma => ",",
            Keys.OemMinus => "-",
            Keys.Oemplus => "+",
            Keys.Space => "Space",
            Keys.Tab => "Tab",
            Keys.Enter => "Enter",
            Keys.Escape => "Esc",
            Keys.Insert => "Insert",
            Keys.Delete => "Delete",
            Keys.Home => "Home",
            Keys.End => "End",
            Keys.PageUp => "PageUp",
            Keys.PageDown => "PageDown",
            Keys.Left => "Left",
            Keys.Right => "Right",
            Keys.Up => "Up",
            Keys.Down => "Down",
            _ => key.ToString()
        };
    }
}

internal sealed class RoundedButton : Control
{
    private bool _hover;
    private bool _down;
    private bool _isLight;
    private bool _isPrimary;
    private Color _accent = Color.FromArgb(0, 229, 255);
    private Color _accentText = Color.FromArgb(9, 16, 23);
    private Color _bg = Color.FromArgb(34, 42, 56);
    private Color _fg = Color.FromArgb(230, 230, 230);
    private Color _border = Color.FromArgb(60, 74, 96);

    public RoundedButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(100, 36);
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        TabStop = true;
    }

    protected override bool ShowFocusCues => false;
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        using var path = ToggleSwitch.Round(new Rectangle(0, 0, Width, Height), 8);
        Region = new Region(path);
    }

    public bool IsPrimary { get => _isPrimary; set { _isPrimary = value; Invalidate(); } }
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => base.Text; set { base.Text = value ?? string.Empty; Invalidate(); } }

    public void ApplyTheme(bool isLight, bool primary, Color accent, Color accentText, Color bg, Color fg, Color border)
    {
        _isLight = isLight;
        _isPrimary = primary;
        _accent = accent;
        _accentText = accentText;
        _bg = bg;
        _fg = fg;
        _border = border;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (_down) { _down = false; Invalidate(); } }
    protected override void OnClick(EventArgs e) { base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? (_isLight ? Color.FromArgb(245,245,247) : Color.FromArgb(20,24,32)));
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill, text, border;
        if (_isPrimary)
        {
            fill = _down ? Blend(_accent, Color.Black, 0.12f) : (_hover ? Blend(_accent, Color.White, _isLight ? 0.08f : 0.10f) : _accent);
            text = _accentText;
            border = fill;
        }
        else
        {
            fill = _down ? Blend(_bg, _accent, 0.10f) : (_hover ? Blend(_bg, _accent, _isLight ? 0.05f : 0.08f) : _bg);
            text = _fg;
            border = _hover ? Blend(_border, _accent, 0.35f) : _border;
        }

        if (!Enabled)
        {
            fill = _isLight ? Color.FromArgb(235,235,238) : Color.FromArgb(40,46,58);
            text = _isLight ? Color.FromArgb(150,150,155) : Color.FromArgb(110,120,135);
            border = _isLight ? Color.FromArgb(220,220,225) : Color.FromArgb(55,65,80);
        }

        using (var path = ToggleSwitch.Round(rect, 8))
        using (var b = new SolidBrush(fill))
        using (var p = new Pen(border))
        {
            g.FillPath(b, path);
            g.DrawPath(p, path);
        }

        using var font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);
        TextRenderer.DrawText(g, Text, font, rect, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }
}

internal sealed class CloseGlyphButton : Control
{
    private bool _hover;
    private bool _isLight;

    public CloseGlyphButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(34, 28);
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
    }

    public void ApplyTheme(bool isLight) { _isLight = isLight; Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? (_isLight ? Color.FromArgb(245,245,247) : Color.FromArgb(20,24,32)));
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        Color bg = _hover ? Color.FromArgb(239, 68, 68) : Color.Transparent; // #EF4444
        Color fg = _hover ? Color.White : Color.FromArgb(148, 163, 184);      // #FFFFFF / #94A3B8
        if (bg != Color.Transparent)
        {
            using var path = ToggleSwitch.Round(rect, 8);
            using var b = new SolidBrush(bg);
            g.FillPath(b, path);
        }
        using var pen = new Pen(fg, 1.6f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        int cx = Width / 2;
        int cy = Height / 2;
        int s = 5;
        g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
        g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
    }
}

internal sealed class LinkButtonFlat : Control
{
    private bool _hover;
    private bool _isLight;
    private Color _accent = Color.FromArgb(0, 229, 255);

    public LinkButtonFlat()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        AutoSize = true;
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        Size = new Size(120, 22);
    }

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => base.Text; set { base.Text = value ?? string.Empty; Invalidate(); if (AutoSize) Size = PreferredSize; } }

    public void ApplyTheme(bool isLight, Color accent) { _isLight = isLight; _accent = accent; Invalidate(); }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var s = TextRenderer.MeasureText(Text, Font);
        return new Size(s.Width + 4, s.Height + 4);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? (_isLight ? Color.FromArgb(245,245,247) : Color.FromArgb(20,24,32)));
        Color c = _hover ? _accent : (_isLight ? Color.FromArgb(90, 90, 95) : Color.FromArgb(148, 160, 180));
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, c, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        if (_hover)
        {
            var sz = TextRenderer.MeasureText(Text, Font);
            using var pen = new Pen(Color.FromArgb(120, _accent));
            int y = Math.Min(Height - 2, sz.Height);
            g.DrawLine(pen, 0, y, Math.Min(sz.Width, Width), y);
        }
    }
}
