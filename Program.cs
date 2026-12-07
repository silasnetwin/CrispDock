using CrispDock.Core;
using CrispDock.Forms;
using CrispDock.Settings;

namespace CrispDock;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true)]
    private static extern int SetPreferredAppMode(int preferredAppMode);

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true)]
    private static extern void FlushMenuThemes();

    internal static void EnableNativeDarkMenus()
    {
        try
        {
            SetPreferredAppMode(2); // ForceDark
            FlushMenuThemes();
        }
        catch { }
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
        EnableNativeDarkMenus();
        TempFileManager.CleanupStaleTempFiles();

        var settings = SettingsStore.Load();
        // Apply autostart state from settings (best effort, keeps registry in sync)
        try { SettingsForm.ApplyAutoStart(settings.AutoStartEnabled); } catch { /* ignore */ }

        CrispDockPluginRuntime.Start();
        using var context = new CrispDockContext(settings);
        Application.Run(context);
    }
}

