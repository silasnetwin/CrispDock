using System.Diagnostics;
using CrispDock.Core;
using CrispDock.Forms;
using CrispDock.Settings;

namespace CrispDock;

internal sealed class CrispDockContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly Form _menuOwner;
    private ShelfForm? _shelf;
    private readonly MouseHook _mouseHook;
    private readonly HotkeyManager _hotkeyManager;
    private readonly UpdateManager _updateManager;
    private AppSettings _settings;
    private SettingsForm? _settingsForm;
    private bool _exitRequested;
    private bool _updateCheckInFlight;
    private bool _gameModeEnabled;

    public CrispDockContext(AppSettings settings)
    {
        _settings = settings;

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
        _hotkeyManager.ShouldSuppress = ShouldSuppressHotkey;
        _hotkeyManager.HotkeyPressed += OnHotkeyPressed;

        _mouseHook = new MouseHook();
        _mouseHook.ShakeDetected += OnShakeDetected;

        _updateManager = new UpdateManager("silasnetwin", "CrispDock");
        _trayIcon.BalloonTipClicked += (_, _) =>
        {
            if (_updateManager.AvailableUpdate != null)
                InstallAvailableUpdateAsync();
        };

        ApplySettings(_settings, save: false);

        if (_settings.AutoUpdateEnabled)
            _ = CheckForUpdatesAsync(manual: false);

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

    private bool ShouldSuppressHotkey()
    {
        if (_gameModeEnabled) return true;
        if (_settings.SuppressHotkeyInFullscreen && FullscreenGuard.IsFullscreenGameActive()) return true;
        return false;
    }

    private void ShowNativeMenu()
    {
        const uint CMD_OPEN = 1;
        const uint CMD_UPDATE = 2;
        const uint CMD_SETTINGS = 3;
        const uint CMD_UNINSTALL = 4;
        const uint CMD_EXIT = 5;
        const uint CMD_GAMEMODE = 6;

        string hotkey = _settings.HotkeyEnabled ? $"\t{_settings.HotkeyDisplay}" : string.Empty;
        string updateLabel = _updateManager.AvailableUpdate != null
            ? $"Update installieren (v{_updateManager.AvailableUpdate.Version})..."
            : "Nach Updates suchen...";

        var selected = NativeTrayMenu.Show(_menuOwner.Handle,
            new NativeTrayMenu.MenuItem(CMD_OPEN, $"Shelf öffnen{hotkey}"),
            new NativeTrayMenu.MenuItem(CMD_GAMEMODE, "Spielmodus (Hotkeys pausieren)", Checked: _gameModeEnabled),
            new NativeTrayMenu.MenuItem(0, string.Empty, Separator: true),
            new NativeTrayMenu.MenuItem(CMD_UPDATE, updateLabel),
            new NativeTrayMenu.MenuItem(CMD_SETTINGS, "Einstellungen..."),
            new NativeTrayMenu.MenuItem(CMD_UNINSTALL, "Deinstallieren..."),
            new NativeTrayMenu.MenuItem(0, string.Empty, Separator: true),
            new NativeTrayMenu.MenuItem(CMD_EXIT, "Beenden")
        );

        switch (selected)
        {
            case CMD_OPEN: ShowShelfAtCursor(); break;
            case CMD_GAMEMODE: _gameModeEnabled = !_gameModeEnabled; break;
            case CMD_UPDATE:
                if (_updateManager.AvailableUpdate != null) InstallAvailableUpdateAsync();
                else _ = CheckForUpdatesAsync(manual: true);
                break;
            case CMD_SETTINGS: OpenSettings(); break;
            case CMD_UNINSTALL: UninstallApp(); break;
            case CMD_EXIT: ExitApp(); break;
        }
    }

    private void OnShakeDetected(Point screenPoint)
    {
        if (_exitRequested) return;
        if (!_settings.ShakeToOpenEnabled) return;
        _menuOwner.BeginInvoke(() => ShowShelfNear(screenPoint));
    }

    private void OnHotkeyPressed()
    {
        if (_exitRequested) return;
        if (!_settings.HotkeyEnabled) return;
        ShowShelfAtCursor();
    }

    private ShelfForm EnsureShelf()
    {
        if (_shelf != null && !_shelf.IsDisposed)
            return _shelf;

        _shelf = new ShelfForm(_settings);
        _shelf.FormClosed += (_, _) =>
        {
            try { _shelf?.Dispose(); } catch { }
            _shelf = null;
            if (!_exitRequested)
                MemoryTrim.ScheduleTrim();
        };
        _ = _shelf.Handle;
        return _shelf;
    }

    private void ShowShelfAtCursor()
    {
        if (_exitRequested) return;
        ShowShelfNear(Cursor.Position);
    }

    private void ShowShelfNear(Point screenPoint)
    {
        if (_exitRequested) return;
        var shelf = EnsureShelf();
        shelf.ShowNear(screenPoint);
    }

    private void OpenSettings()
    {
        if (_exitRequested) return;

        if (_settingsForm != null && !_settingsForm.IsDisposed)
        {
            _settingsForm.Activate();
            return;
        }

        _settingsForm = new SettingsForm(
            _settings,
            ApplySettingsFromUi,
            onCheckUpdates: () => _ = CheckForUpdatesAsync(manual: true),
            onUninstall: () => { _settingsForm?.Close(); UninstallApp(); },
            versionText: Application.ProductVersion);
        _settingsForm.FormClosed += (_, _) =>
        {
            try { _settingsForm?.Dispose(); } catch { }
            _settingsForm = null;
            MemoryTrim.ScheduleTrim();
        };
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void ApplySettings(AppSettings settings)
    {
        ApplySettings(settings, save: false, showFeedback: true);
    }

    private bool ApplySettingsFromUi(AppSettings settings)
    {
        return ApplySettings(settings, save: false, showFeedback: false);
    }

    private bool ApplySettings(AppSettings settings, bool save, bool showFeedback = false)
    {
        _settings = settings;
        Program.ApplyNativeMenuTheme(_settings.Theme);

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
        bool hotkeyOk = true;
        if (_settings.HotkeyEnabled)
        {
            hotkeyOk = _hotkeyManager.Register(_settings.HotkeyModifiers, _settings.HotkeyKey);
            if (!hotkeyOk && showFeedback)
            {
                _trayIcon.ShowBalloonTip(2500, "CrispDock",
                    "Der globale Hotkey konnte nicht registriert werden. Bitte in den Einstellungen einen anderen wählen.",
                    ToolTipIcon.Warning);
            }
        }

        if (_shelf != null && !_shelf.IsDisposed)
            _shelf.ApplySettings(_settings);

        if (save)
        {
            try { SettingsStore.Save(_settings); } catch { /* ignore */ }
        }

        return hotkeyOk;
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_exitRequested) return;
        if (_updateCheckInFlight) return;
        _updateCheckInFlight = true;
        try
        {
            if (manual)
            {
                _trayIcon.ShowBalloonTip(1500, "CrispDock", "Suche nach Updates...", ToolTipIcon.Info);
            }

            var update = await _updateManager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (_exitRequested) return;

            if (update != null)
            {
                _trayIcon.ShowBalloonTip(5000, "CrispDock",
                    $"Update verfügbar: v{update.Version}\nKlicke hier oder öffne das Tray-Menü, um es zu installieren.",
                    ToolTipIcon.Info);
            }
            else if (manual)
            {
                _trayIcon.ShowBalloonTip(2500, "CrispDock", $"Du hast bereits die neueste Version (v{Application.ProductVersion}).", ToolTipIcon.Info);
            }
        }
        catch (Exception ex)
        {
            if (manual && !_exitRequested)
            {
                _trayIcon.ShowBalloonTip(3000, "CrispDock", "Update-Prüfung fehlgeschlagen: " + ex.Message, ToolTipIcon.Warning);
            }
        }
        finally
        {
            _updateCheckInFlight = false;
        }
    }

    private async void InstallAvailableUpdateAsync()
    {
        if (_exitRequested) return;

        var update = _updateManager.AvailableUpdate;
        if (update == null)
        {
            await CheckForUpdatesAsync(manual: true);
            update = _updateManager.AvailableUpdate;
            if (update == null || _exitRequested) return;
        }

        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = update.ReleasePageUrl,
                    UseShellExecute = true
                });
            }
            catch { }
            return;
        }

        var confirm = MessageBox.Show(_menuOwner,
            $"CrispDock v{update.Version} ist verfügbar.\n\nJetzt herunterladen und installieren? CrispDock wird danach neu gestartet.",
            "CrispDock Update",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button1);

        if (confirm != DialogResult.Yes || _exitRequested) return;

        try
        {
            _trayIcon.ShowBalloonTip(2000, "CrispDock", "Update wird heruntergeladen...", ToolTipIcon.Info);
            string downloaded = await _updateManager.DownloadUpdateAsync(update).ConfigureAwait(false);
            if (_exitRequested) return;

            // Apply on UI thread context (ExitApp touches UI objects)
            _menuOwner.BeginInvoke(new Action(() =>
            {
                try
                {
                    UpdateManager.ApplyUpdateAndRestart(downloaded);
                    ExitApp();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(_menuOwner,
                        "Update konnte nicht installiert werden:\n\n" + ex.Message,
                        "CrispDock",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }));
        }
        catch (Exception ex)
        {
            if (_exitRequested) return;
            MessageBox.Show(_menuOwner,
                "Update konnte nicht heruntergeladen werden:\n\n" + ex.Message,
                "CrispDock",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void UninstallApp()
    {
        if (_exitRequested) return;

        bool removeData = false;
        try
        {
            var page = new TaskDialogPage
            {
                Caption = "CrispDock",
                Heading = "CrispDock deinstallieren?",
                Text = "Die Autostart-Registrierung wird entfernt. Optional können auch alle lokalen Daten gelöscht werden.",
                Icon = TaskDialogIcon.Warning,
                SizeToContent = true,
                Verification = new TaskDialogVerificationCheckBox("Alle lokalen Daten löschen (%AppData%\\CrispDock)")
                {
                    Checked = false
                }
            };

            var btnUninstall = new TaskDialogCommandLinkButton("Deinstallieren", "CrispDock beenden und vom System entfernen.");
            var btnCancel = new TaskDialogCommandLinkButton("Abbrechen");
            page.Buttons.Add(btnUninstall);
            page.Buttons.Add(btnCancel);
            page.DefaultButton = btnCancel;

            var result = TaskDialog.ShowDialog(_menuOwner.Handle, page);
            if (result != btnUninstall)
                return;

            removeData = page.Verification?.Checked == true;
        }
        catch
        {
            var confirm = MessageBox.Show(_menuOwner,
                "CrispDock deinstallieren?\n\nJa = deinstallieren und alle lokalen Daten löschen\nNein = nur deinstallieren\nAbbrechen = nichts tun",
                "CrispDock",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button3);

            if (confirm == DialogResult.Cancel) return;
            removeData = confirm == DialogResult.Yes;
        }

        // Remove autostart
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            key?.DeleteValue("CrispDock", throwOnMissingValue: false);
        }
        catch { }

        // Remove local data
        if (removeData)
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CrispDock");
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch { }
        }

        // Schedule self-delete of the running exe (best effort)
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/C ping 127.0.0.1 -n 3 > nul & del /f /q \"" + exe + "\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
                };
                System.Diagnostics.Process.Start(psi);
            }
        }
        catch { }

        ExitApp();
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
        try { DynamicPluginService.Instance.Dispose(); } catch { }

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
