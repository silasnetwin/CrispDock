using System.Diagnostics;
using System.Runtime.InteropServices;
using CrispDock.Settings;
using Microsoft.Win32;

namespace CrispDock.Forms;

public sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly Action<AppSettings> _apply;

    private readonly CheckBox _shakeEnabled;
    private readonly TrackBar _sensitivity;
    private readonly Label _sensitivityValue;
    private readonly CheckBox _autoClose;
    private readonly CheckBox _autoStart;
    private readonly CheckBox _hotkeyEnabled;
    private readonly TextBox _hotkeyBox;
    private readonly Button _clearHotkeyBtn;
    private readonly Button _saveBtn;
    private readonly Button _cancelBtn;

    private uint _capturedModifiers;
    private uint _capturedKey;
    private string _capturedDisplay;

    public SettingsForm(AppSettings settings, Action<AppSettings> apply)
    {
        _settings = settings;
        _apply = apply;
        _capturedModifiers = settings.HotkeyModifiers;
        _capturedKey = settings.HotkeyKey;
        _capturedDisplay = settings.HotkeyDisplay;

        Text = "CrispDock – Einstellungen";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(470, 420);
        BackColor = Color.FromArgb(28, 28, 28);
        ForeColor = Color.FromArgb(243, 243, 243);
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        KeyPreview = true;

        var title = new Label
        {
            Text = "Einstellungen",
            Font = new Font("Segoe UI Semibold", 16f, FontStyle.Bold),
            ForeColor = Color.FromArgb(243, 243, 243),
            AutoSize = true,
            Location = new Point(20, 18)
        };

        var subtitle = new Label
        {
            Text = "CrispDock läuft im Hintergrund und reagiert auf Schütteln oder Hotkey.",
            Font = new Font("Segoe UI", 9f),
            ForeColor = Color.FromArgb(150, 150, 150),
            AutoSize = false,
            Size = new Size(420, 20),
            Location = new Point(22, 52)
        };

        // Shake section
        _shakeEnabled = MakeCheckBox("Shake-to-Open aktivieren (Maus schütteln beim Ziehen)", new Point(22, 90));
        _shakeEnabled.Checked = settings.ShakeToOpenEnabled;
        _shakeEnabled.CheckedChanged += (_, _) => UpdateSensitivityEnabled();

        var sensLabel = new Label
        {
            Text = "Empfindlichkeit:",
            AutoSize = true,
            Location = new Point(42, 126),
            ForeColor = Color.FromArgb(210, 210, 210)
        };

        var sensLow = new Label
        {
            Text = "Leicht",
            AutoSize = true,
            Location = new Point(42, 176),
            ForeColor = Color.FromArgb(130, 130, 130),
            Font = new Font("Segoe UI", 8.25f)
        };

        var sensHigh = new Label
        {
            Text = "Fest",
            AutoSize = true,
            Location = new Point(390, 176),
            ForeColor = Color.FromArgb(130, 130, 130),
            Font = new Font("Segoe UI", 8.25f)
        };

        _sensitivity = new TrackBar
        {
            Location = new Point(140, 118),
            Size = new Size(250, 45),
            Minimum = 0,
            Maximum = 100,
            TickFrequency = 10,
            SmallChange = 5,
            LargeChange = 10,
            Value = Math.Clamp(settings.ShakeSensitivity, 0, 100),
            BackColor = Color.FromArgb(28, 28, 28)
        };

        _sensitivityValue = new Label
        {
            Text = _sensitivity.Value.ToString(),
            AutoSize = true,
            Location = new Point(398, 126),
            ForeColor = Color.FromArgb(0, 190, 210),
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
        };
        _sensitivity.ValueChanged += (_, _) => _sensitivityValue.Text = _sensitivity.Value.ToString();

        // Hotkey section
        _hotkeyEnabled = MakeCheckBox("Globalen Hotkey aktivieren", new Point(22, 210));
        _hotkeyEnabled.Checked = settings.HotkeyEnabled;
        _hotkeyEnabled.CheckedChanged += (_, _) => UpdateHotkeyEnabled();

        var hotkeyLabel = new Label
        {
            Text = "Hotkey:",
            AutoSize = true,
            Location = new Point(42, 244),
            ForeColor = Color.FromArgb(210, 210, 210)
        };

        _hotkeyBox = new TextBox
        {
            Location = new Point(110, 240),
            Size = new Size(220, 28),
            ReadOnly = true,
            BackColor = Color.FromArgb(40, 40, 40),
            ForeColor = Color.FromArgb(243, 243, 243),
            BorderStyle = BorderStyle.FixedSingle,
            Text = settings.HotkeyDisplay
        };
        _hotkeyBox.KeyDown += HotkeyBox_KeyDown;

        _clearHotkeyBtn = new Button
        {
            Text = "Zurücksetzen",
            Location = new Point(340, 238),
            Size = new Size(100, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(45, 45, 45),
            ForeColor = Color.FromArgb(230, 230, 230)
        };
        _clearHotkeyBtn.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 70);
        _clearHotkeyBtn.Click += (_, _) =>
        {
            _capturedModifiers = 0x0002 | 0x0004; // Ctrl+Shift
            _capturedKey = 0x44; // D
            _capturedDisplay = "Ctrl + Shift + D";
            _hotkeyBox.Text = _capturedDisplay;
        };

        // Other options
        _autoClose = MakeCheckBox("Shelf nach Drag-Out automatisch schließen", new Point(22, 286));
        _autoClose.Checked = settings.AutoCloseAfterDragOut;

        _autoStart = MakeCheckBox("Mit Windows starten (Autostart)", new Point(22, 318));
        _autoStart.Checked = settings.AutoStartEnabled;

        // Buttons
        _saveBtn = new Button
        {
            Text = "Speichern",
            Location = new Point(250, 366),
            Size = new Size(100, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0, 120, 170),
            ForeColor = Color.White,
            DialogResult = DialogResult.None
        };
        _saveBtn.FlatAppearance.BorderSize = 0;
        _saveBtn.Click += SaveBtn_Click;

        _cancelBtn = new Button
        {
            Text = "Abbrechen",
            Location = new Point(358, 366),
            Size = new Size(90, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(45, 45, 45),
            ForeColor = Color.FromArgb(230, 230, 230),
            DialogResult = DialogResult.Cancel
        };
        _cancelBtn.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 70);

        Controls.Add(title);
        Controls.Add(subtitle);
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
        Controls.Add(_saveBtn);
        Controls.Add(_cancelBtn);

        AcceptButton = _saveBtn;
        CancelButton = _cancelBtn;

        UpdateSensitivityEnabled();
        UpdateHotkeyEnabled();
    }

    private static CheckBox MakeCheckBox(string text, Point location)
    {
        return new CheckBox
        {
            Text = text,
            AutoSize = true,
            Location = location,
            ForeColor = Color.FromArgb(230, 230, 230),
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

    private void HotkeyBox_KeyDown(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;

        // Ignore modifier-only keys
        if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey ||
            e.KeyCode == Keys.Menu || e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin)
        {
            return;
        }

        uint mods = 0;
        var parts = new List<string>();
        if (e.Control) { mods |= 0x0002; parts.Add("Ctrl"); }
        if (e.Shift) { mods |= 0x0004; parts.Add("Shift"); }
        if (e.Alt) { mods |= 0x0001; parts.Add("Alt"); }

        // Require at least one modifier to avoid stealing normal keys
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
        _settings.HotkeyEnabled = _hotkeyEnabled.Checked;
        _settings.HotkeyModifiers = _capturedModifiers;
        _settings.HotkeyKey = _capturedKey;
        _settings.HotkeyDisplay = string.IsNullOrWhiteSpace(_capturedDisplay) ? _settings.HotkeyDisplay : _capturedDisplay;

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
