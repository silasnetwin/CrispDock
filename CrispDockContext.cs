using CrispDock.Core;
using CrispDock.Forms;
using CrispDock.Settings;

namespace CrispDock;

internal sealed class CrispDockContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _menu;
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

        _menu = BuildMenu();

        _trayIcon = new NotifyIcon
        {
            Text = "CrispDock",
            Icon = LoadAppIcon(),
            Visible = true,
            ContextMenuStrip = _menu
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

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            RenderMode = ToolStripRenderMode.System
        };

        menu.Items.Add(new ToolStripMenuItem("Shelf öffnen", null, (_, _) => ShowShelfAtCursor()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Einstellungen...", null, (_, _) => OpenSettings()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Beenden", null, (_, _) => ExitApp()));

        return menu;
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

        if (_trayIcon != null)
        {
            var oldMenu = _trayIcon.ContextMenuStrip;
            _trayIcon.ContextMenuStrip = BuildMenu();
            oldMenu?.Dispose();
        }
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

        try { _menu.Dispose(); } catch { }
    }
}
