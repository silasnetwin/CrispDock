using System.Diagnostics;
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
    private readonly Action<AppSettings> _apply;

    private readonly CheckBox _shakeEnabled;
    private readonly TrackBar _sensitivity;
    private readonly Label _sensitivityValue;
    private readonly CheckBox _autoClose;
    private readonly CheckBox _autoStart;
    private readonly CheckBox _autoUpdate;
    private readonly CheckBox _hotkeyEnabled;
    private readonly TextBox _hotkeyBox;
    private readonly Button _clearHotkeyBtn;
    private readonly ComboBox _themeCombo;
    private readonly Button _saveBtn;
    private readonly Button _cancelBtn;

    private readonly Panel _header;
    private readonly Panel _closeBtn;
    private bool _closeHover;

    private uint _capturedModifiers;
    private uint _capturedKey;
    private string _capturedDisplay;

    // Theme
    private enum UiThemeMode { Dark, Light }
    private UiThemeMode _uiTheme = UiThemeMode.Dark;
    private bool IsLight => _uiTheme == UiThemeMode.Light;

    private Color Bg => IsLight ? Color.FromArgb(245, 245, 247) : Color.FromArgb(20, 24, 32);
    private Color Border => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(42, 52, 71);
    private Color Text1 => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(242, 246, 252);
    private Color Text2 => IsLight ? Color.FromArgb(110, 110, 115) : Color.FromArgb(148, 160, 180);
    private Color Text3 => IsLight ? Color.FromArgb(60, 60, 67) : Color.FromArgb(210, 210, 210);
    private Color Accent => IsLight ? Color.FromArgb(0, 122, 255) : Color.FromArgb(0, 229, 255);
    private Color InputBg => IsLight ? Color.White : Color.FromArgb(34, 42, 56);
    private Color InputFg => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(243, 243, 243);
    private Color BtnBg => IsLight ? Color.White : Color.FromArgb(34, 42, 56);
    private Color BtnFg => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(230, 230, 230);
    private Color BtnBorder => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(60, 74, 96);
    private Color HeaderSep => IsLight ? Color.FromArgb(220, 220, 225) : Color.FromArgb(36, 46, 62);
    private Color CloseHoverBg => IsLight ? Color.FromArgb(255, 232, 232) : Color.FromArgb(52, 40, 46);
    private Color CloseHoverFg => IsLight ? Color.FromArgb(255, 69, 58) : Color.FromArgb(255, 120, 130);
    private Color CloseFg => IsLight ? Color.FromArgb(130, 130, 135) : Color.FromArgb(150, 160, 175);

    public SettingsForm(AppSettings settings, Action<AppSettings> apply)
    {
        _settings = settings;
        _apply = apply;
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
        ClientSize = new Size(500, 520);
        BackColor = Bg;
        ForeColor = Text1;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        KeyPreview = true;
        DoubleBuffered = true;
        Padding = new Padding(1);

        _header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = Bg
        };
        _header.Paint += Header_Paint;
        _header.MouseDown += Header_MouseDown;

        var title = new Label
        {
            Text = "CrispDock",
            Font = new Font("Segoe UI Semibold", 12.5f, FontStyle.Bold),
            ForeColor = Text1,
            AutoSize = true,
            Location = new Point(18, 14),
            BackColor = Color.Transparent
        };
        title.MouseDown += Header_MouseDown;

        var subtitle = new Label
        {
            Text = "Einstellungen",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            ForeColor = Text2,
            AutoSize = true,
            Location = new Point(104, 17),
            BackColor = Color.Transparent
        };
        subtitle.MouseDown += Header_MouseDown;

        _closeBtn = new Panel
        {
            Size = new Size(40, 32),
            Location = new Point(ClientSize.Width - 46, 10),
            BackColor = Color.Transparent,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        _closeBtn.Paint += CloseBtn_Paint;
        _closeBtn.MouseEnter += (_, _) => { _closeHover = true; _closeBtn.Invalidate(); };
        _closeBtn.MouseLeave += (_, _) => { _closeHover = false; _closeBtn.Invalidate(); };
        _closeBtn.Click += (_, _) => Close();

        _header.Controls.Add(title);
        _header.Controls.Add(subtitle);
        _header.Controls.Add(_closeBtn);

        // Shake section
        _shakeEnabled = MakeCheckBox("Shake-to-Open aktivieren (Maus schütteln beim Ziehen)", new Point(24, 74));
        _shakeEnabled.Checked = settings.ShakeToOpenEnabled;
        _shakeEnabled.CheckedChanged += (_, _) => UpdateSensitivityEnabled();

        var sensLabel = new Label
        {
            Text = "Empfindlichkeit:",
            AutoSize = true,
            Location = new Point(44, 110),
            ForeColor = Text3,
            BackColor = Color.Transparent
        };

        var sensLow = new Label
        {
            Text = "Leicht",
            AutoSize = true,
            Location = new Point(44, 160),
            ForeColor = Text2,
            Font = new Font("Segoe UI", 8.25f),
            BackColor = Color.Transparent
        };

        var sensHigh = new Label
        {
            Text = "Fest",
            AutoSize = true,
            Location = new Point(418, 160),
            ForeColor = Text2,
            Font = new Font("Segoe UI", 8.25f),
            BackColor = Color.Transparent
        };

        _sensitivity = new TrackBar
        {
            Location = new Point(150, 102),
            Size = new Size(260, 45),
            Minimum = 0,
            Maximum = 100,
            TickFrequency = 10,
            SmallChange = 5,
            LargeChange = 10,
            Value = Math.Clamp(settings.ShakeSensitivity, 0, 100),
            BackColor = Bg
        };

        _sensitivityValue = new Label
        {
            Text = _sensitivity.Value.ToString(),
            AutoSize = true,
            Location = new Point(422, 110),
            ForeColor = Accent,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            BackColor = Color.Transparent
        };
        _sensitivity.ValueChanged += (_, _) => _sensitivityValue.Text = _sensitivity.Value.ToString();

        // Hotkey section
        _hotkeyEnabled = MakeCheckBox("Globalen Hotkey aktivieren", new Point(24, 194));
        _hotkeyEnabled.Checked = settings.HotkeyEnabled;
        _hotkeyEnabled.CheckedChanged += (_, _) => UpdateHotkeyEnabled();

        var hotkeyLabel = new Label
        {
            Text = "Hotkey:",
            AutoSize = true,
            Location = new Point(44, 228),
            ForeColor = Text3,
            BackColor = Color.Transparent
        };

        _hotkeyBox = new TextBox
        {
            Location = new Point(112, 224),
            Size = new Size(230, 28),
            ReadOnly = true,
            BackColor = InputBg,
            ForeColor = InputFg,
            BorderStyle = BorderStyle.FixedSingle,
            Text = settings.HotkeyDisplay
        };
        _hotkeyBox.KeyDown += HotkeyBox_KeyDown;

        _clearHotkeyBtn = new Button
        {
            Text = "Zurücksetzen",
            Location = new Point(352, 222),
            Size = new Size(110, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = BtnBg,
            ForeColor = BtnFg
        };
        _clearHotkeyBtn.FlatAppearance.BorderColor = BtnBorder;
        _clearHotkeyBtn.Click += (_, _) =>
        {
            _capturedModifiers = 0x0002 | 0x0004; // Ctrl+Shift
            _capturedKey = 0x44; // D
            _capturedDisplay = "Ctrl + Shift + D";
            _hotkeyBox.Text = _capturedDisplay;
        };

        // Other options
        _autoClose = MakeCheckBox("Shelf nach Drag-Out automatisch schließen", new Point(24, 270));
        _autoClose.Checked = settings.AutoCloseAfterDragOut;

        _autoStart = MakeCheckBox("Mit Windows starten (Autostart)", new Point(24, 302));
        _autoStart.Checked = settings.AutoStartEnabled;

        _autoUpdate = MakeCheckBox("Automatisch nach Updates suchen", new Point(24, 334));
        _autoUpdate.Checked = settings.AutoUpdateEnabled;

        var themeLabel = new Label
        {
            Text = "Darstellung:",
            AutoSize = true,
            Location = new Point(24, 374),
            ForeColor = Text3,
            BackColor = Color.Transparent
        };

        _themeCombo = new ComboBox
        {
            Location = new Point(112, 370),
            Size = new Size(170, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = InputBg,
            ForeColor = InputFg,
            FlatStyle = FlatStyle.Flat
        };
        _themeCombo.Items.Add("Dunkel");
        _themeCombo.Items.Add("Hell");
        _themeCombo.Items.Add("System");
        _themeCombo.SelectedIndex = ThemeToIndex(settings.Theme);
        _themeCombo.SelectedIndexChanged += (_, _) => ApplyTheme(ResolveTheme(IndexToTheme(_themeCombo.SelectedIndex)));

        // Buttons
        _saveBtn = new Button
        {
            Text = "Speichern",
            Location = new Point(278, 450),
            Size = new Size(100, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = Color.White
        };
        _saveBtn.FlatAppearance.BorderSize = 0;
        _saveBtn.Click += SaveBtn_Click;

        _cancelBtn = new Button
        {
            Text = "Abbrechen",
            Location = new Point(386, 450),
            Size = new Size(90, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = BtnBg,
            ForeColor = BtnFg
        };
        _cancelBtn.FlatAppearance.BorderColor = BtnBorder;
        _cancelBtn.Click += (_, _) => Close();

        Controls.Add(_header);
        Controls.Add(_shakeEnabled);
        Controls.Add(sensLabel);
        Controls.Add(_sensitivity);
        Controls.Add(sensLow);
        Controls.Add(sensHigh);
        Controls.Add(_sensitivityValue);
        Controls.Add(_hotkeyEnabled);
        Controls.Add(hotkeyLabel);
        Controls.Add(_hotkeyBox);
        Controls.Add(_clearHotkeyBtn);
        Controls.Add(_autoClose);
        Controls.Add(_autoStart);
        Controls.Add(_autoUpdate);
        Controls.Add(themeLabel);
        Controls.Add(_themeCombo);
        Controls.Add(_saveBtn);
        Controls.Add(_cancelBtn);

        AcceptButton = _saveBtn;
        CancelButton = _cancelBtn;

        UpdateSensitivityEnabled();
        UpdateHotkeyEnabled();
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

    private void Header_Paint(object? sender, PaintEventArgs e)
    {
        e.Graphics.Clear(Bg);
        using var pen = new Pen(HeaderSep);
        e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
    }

    private void Header_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    private void CloseBtn_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = _closeBtn.ClientRectangle;
        var bg = _closeHover ? CloseHoverBg : Color.Transparent;
        using (var b = new SolidBrush(bg))
            g.FillRectangle(b, rect);

        var c = _closeHover ? CloseHoverFg : CloseFg;
        using var pen = new Pen(c, 1.6f);
        int pad = 13;
        g.DrawLine(pen, pad, pad, rect.Width - pad, rect.Height - pad);
        g.DrawLine(pen, rect.Width - pad, pad, pad, rect.Height - pad);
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

    private static CheckBox MakeCheckBox(string text, Point location)
    {
        return new CheckBox
        {
            Text = text,
            AutoSize = true,
            Location = location,
            BackColor = Color.Transparent
        };
    }

    private void UpdateSensitivityEnabled()
    {
        bool enabled = _shakeEnabled.Checked;
        _sensitivity.Enabled = enabled;
        _sensitivityValue.Enabled = enabled;
    }

    private void UpdateHotkeyEnabled()
    {
        bool enabled = _hotkeyEnabled.Checked;
        _hotkeyBox.Enabled = enabled;
        _clearHotkeyBtn.Enabled = enabled;
    }

    private void ApplyTheme(UiThemeMode mode)
    {
        _uiTheme = mode;
        BackColor = Bg;
        ForeColor = Text1;
        _header.BackColor = Bg;
        _header.Invalidate();

        foreach (Control c in Controls)
            StyleControl(c);

        // make sure trackbar bg matches
        _sensitivity.BackColor = Bg;
        _sensitivityValue.ForeColor = Accent;
        Invalidate();
    }

    private void StyleControl(Control c)
    {
        switch (c)
        {
            case Button b when ReferenceEquals(b, _saveBtn):
                b.BackColor = Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                break;
            case Button b:
                b.BackColor = BtnBg;
                b.ForeColor = BtnFg;
                b.FlatAppearance.BorderColor = BtnBorder;
                break;
            case TextBox tb:
                tb.BackColor = InputBg;
                tb.ForeColor = InputFg;
                break;
            case ComboBox cb:
                cb.BackColor = InputBg;
                cb.ForeColor = InputFg;
                break;
            case CheckBox cb:
                cb.ForeColor = Text1;
                cb.BackColor = Color.Transparent;
                break;
            case TrackBar tb:
                tb.BackColor = Bg;
                break;
            case Panel p when ReferenceEquals(p, _closeBtn):
                p.BackColor = Color.Transparent;
                break;
            case Panel p:
                p.BackColor = Bg;
                foreach (Control child in p.Controls) StyleControl(child);
                break;
            case Label lbl:
                if (lbl.Font.Size >= 12f)
                    lbl.ForeColor = Text1;
                else if (lbl.Font.Size <= 8.5f)
                    lbl.ForeColor = Text2;
                else if (lbl.Text is "Empfindlichkeit:" or "Hotkey:" or "Darstellung:" or "Einstellungen")
                    lbl.ForeColor = lbl.Text == "Einstellungen" ? Text2 : Text3;
                else if (ReferenceEquals(lbl, _sensitivityValue))
                    lbl.ForeColor = Accent;
                else
                    lbl.ForeColor = Text2;
                lbl.BackColor = Color.Transparent;
                break;
        }
    }

    private void HotkeyBox_KeyDown(object? sender, KeyEventArgs e)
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
            _hotkeyBox.Text = "Bitte mindestens Strg/Alt/Shift verwenden";
            return;
        }

        uint vk = (uint)e.KeyCode;
        string keyName = GetKeyDisplayName(e.KeyCode);
        parts.Add(keyName);

        _capturedModifiers = mods;
        _capturedKey = vk;
        _capturedDisplay = string.Join(" + ", parts);
        _hotkeyBox.Text = _capturedDisplay;
    }

    private static string GetKeyDisplayName(Keys key)
    {
        if (key >= Keys.D0 && key <= Keys.D9)
            return ((char)('0' + (key - Keys.D0))).ToString();
        if (key >= Keys.A && key <= Keys.Z)
            return key.ToString().ToUpperInvariant();
        if (key >= Keys.F1 && key <= Keys.F24)
            return key.ToString().ToUpperInvariant();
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

            if (_capturedModifiers == 0)
            {
                var confirm = MessageBox.Show(this,
                    "Der gewählte Hotkey verwendet keinen Modifier (Strg/Alt/Shift/Win). Das kann normale Tastatureingaben blockieren.\n\nTrotzdem speichern?",
                    "CrispDock",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (confirm != DialogResult.Yes)
                {
                    _hotkeyBox.Focus();
                    return;
                }
            }
        }

        _settings.ShakeToOpenEnabled = _shakeEnabled.Checked;
        _settings.ShakeSensitivity = _sensitivity.Value;
        _settings.AutoCloseAfterDragOut = _autoClose.Checked;
        _settings.AutoStartEnabled = _autoStart.Checked;
        _settings.AutoUpdateEnabled = _autoUpdate.Checked;
        _settings.HotkeyEnabled = _hotkeyEnabled.Checked;
        _settings.HotkeyModifiers = _capturedModifiers;
        _settings.HotkeyKey = _capturedKey;
        _settings.HotkeyDisplay = string.IsNullOrWhiteSpace(_capturedDisplay) ? _settings.HotkeyDisplay : _capturedDisplay;
        _settings.Theme = IndexToTheme(_themeCombo.SelectedIndex);

        try
        {
            ApplyAutoStart(_settings.AutoStartEnabled);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Autostart konnte nicht gesetzt werden:\n\n" + ex.Message,
                "CrispDock",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        try
        {
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Einstellungen konnten nicht gespeichert werden:\n\n" + ex.Message,
                "CrispDock",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        _apply(_settings);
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
