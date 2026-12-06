using CrispDock.Core;
using CrispDock.Forms;
using CrispDock.Settings;

namespace CrispDock;

internal static class Program
{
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
        // Apply autostart state from settings (best effort, keeps registry in sync)
        try { SettingsForm.ApplyAutoStart(settings.AutoStartEnabled); } catch { /* ignore */ }

        using var context = new CrispDockContext(settings);
        Application.Run(context);
    }
}
