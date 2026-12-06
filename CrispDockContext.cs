using CrispDock.Core;
using CrispDock.Forms;
using CrispDock.Settings;

namespace CrispDock;

internal sealed class CrispDockContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly Form _menuOwner;
    private readonly ShelfForm _shelf;
    private readonly MouseHook _mouseHook;
    private readonly HotkeyManager _hotkeyManager;
    private AppSettings _settings;
    private SettingsForm? _settingsForm;
    private bool _exitRequested;

    public CrispDockContext(AppSettings settings)
    {
        _settings = settings;

        _shelf = new ShelfForm(_settings);
        // Force handle creation so BeginInvoke works and the form is ready.
        _ = _shelf.Handle;

        _menuOwner = new Form
        {
            ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            Size = new Size(1, 1)
        };
        _ = _menuOwner.Handle;

        _trayIcon = new NotifyIcon
        {
            Text = "CrispDock",
            Icon = LoadAppIcon(),
            Visible = true
        };
        _trayIcon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                ShowNativeMenu();
        };
        _trayIcon.DoubleClick += (_, _) => ShowShelfAtCursor();

        _hotkeyManager = new HotkeyManager();
        _hotkeyManager.HotkeyPressed += OnHotkeyPressed;

        _mouseHook = new MouseHook();
        _mouseHook.ShakeDetected += OnShakeDetected;

        ApplySettings(_settings, save: false);

        // Ensure the app exits cleanly.
        Application.ApplicationExit += (_, _) => Cleanup();
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
            {
                using var icon = Icon.ExtractAssociatedIcon(exe);
                if (icon != null)
                    return new Icon(icon, SystemInformation.SmallIconSize);
            }
        }
        catch { }

        return SystemIcons.Application;
    }

    private void ShowNativeMenu()
    {
        const uint CMD_OPEN = 1;
        const uint CMD_SETTINGS = 2;
        const uint CMD_EXIT = 3;

        string hotkey = _settings.HotkeyEnabled ? $"\t{_settings.HotkeyDisplay}" : string.Empty;
        var selected = NativeTrayMenu.Show(_menuOwner.Handle,
            new NativeTrayMenu.MenuItem(CMD_OPEN, $"Shelf öffnen{hotkey}"),
            new NativeTrayMenu.MenuItem(0, string.Empty, Separator: true),
            new NativeTrayMenu.MenuItem(CMD_SETTINGS, "Einstellungen..."),
            new NativeTrayMenu.MenuItem(0, string.Empty, Separator: true),
            new NativeTrayMenu.MenuItem(CMD_EXIT, "Beenden")
        );

        switch (selected)
        {
            case CMD_OPEN: ShowShelfAtCursor(); break;
            case CMD_SETTINGS: OpenSettings(); break;
            case CMD_EXIT: ExitApp(); break;
        }
    }


    private void OnShakeDetected(Point screenPoint)
    {
        if (_exitRequested) return;
        if (!_settings.ShakeToOpenEnabled) return;
        _shelf.NotifyShake(screenPoint);
    }

    private void OnHotkeyPressed()
    {
        if (_exitRequested) return;
        if (!_settings.HotkeyEnabled) return;
        ShowShelfAtCursor();
    }

    private void ShowShelfAtCursor()
    {
        if (_exitRequested) return;
        _shelf.ShowNear(Cursor.Position);
    }

    private void OpenSettings()
    {
        if (_exitRequested) return;

        if (_settingsForm != null && !_settingsForm.IsDisposed)
        {
            _settingsForm.Activate();
            return;
        }

        _settingsForm = new SettingsForm(_settings, ApplySettings);
        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void ApplySettings(AppSettings settings)
    {
        ApplySettings(settings, save: false);
    }

    private void ApplySettings(AppSettings settings, bool save)
    {
        _settings = settings;

        // Hook
        _mouseHook.UpdateSensitivity(_settings.ShakeSensitivity);
        if (_settings.ShakeToOpenEnabled)
        {
            try { _mouseHook.Start(); } catch { /* ignore */ }
        }
        else
        {
            _mouseHook.Stop();
        }

        // Hotkey
        _hotkeyManager.Unregister();
        if (_settings.HotkeyEnabled)
        {
            bool ok = _hotkeyManager.Register(_settings.HotkeyModifiers, _settings.HotkeyKey);
            if (!ok)
            {
                // Don't spam on startup; only show if settings form triggered it.
                // We'll show a balloon tip for feedback.
                _trayIcon.ShowBalloonTip(2500, "CrispDock",
                    "Der globale Hotkey konnte nicht registriert werden. Bitte in den Einstellungen einen anderen wählen.",
                    ToolTipIcon.Warning);
            }
        }

        if (save)
        {
            try { SettingsStore.Save(_settings); } catch { /* ignore */ }
        }

        // menu is native Win32 popup (built on demand)
    }

    private void ExitApp()
    {
        if (_exitRequested) return;
        _exitRequested = true;
        Cleanup();
        _trayIcon.Visible = false;
        Application.Exit();
    }

    private void Cleanup()
    {
        try { _mouseHook.Dispose(); } catch { }
        try { _hotkeyManager.Dispose(); } catch { }

        try
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Close();
                _settingsForm.Dispose();
            }
        }
        catch { }

        try
        {
            if (_shelf != null && !_shelf.IsDisposed)
            {
                _shelf.ForceClose();
                _shelf.Dispose();
            }
        }
        catch { }

        try
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        catch { }

        try { _menuOwner.Dispose(); } catch { }
    }
}
