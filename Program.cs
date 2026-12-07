using CrispDock.Core;
using CrispDock.Forms;
using CrispDock.Settings;

namespace CrispDock;

internal static class Program
{
    internal static void ApplyNativeMenuTheme(string? themeSetting)
    {
        // Applies the effective app theme to native Win32 popup menus and stores it
        // so the tray menu uses it right before TrackPopupMenuEx (live on theme change).
        NativeTrayMenu.SetThemeMode(themeSetting);
    }

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, name: "CrispDock_SingleInstance", createdNew: out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("CrispDock läuft bereits im Hintergrund.", "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        TempFileManager.CleanupStaleTempFiles();

        var settings = SettingsStore.Load();
        ApplyNativeMenuTheme(settings.Theme);
        // Apply autostart state from settings (best effort, keeps registry in sync)
        try { SettingsForm.ApplyAutoStart(settings.AutoStartEnabled); } catch { /* ignore */ }

        CrispDockPluginRuntime.Start();
        using var context = new CrispDockContext(settings);
        Application.Run(context);
    }
}
