using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CrispDock.Core;

internal static class MemoryTrim
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

    /// <summary>
    /// Schedules a one-shot GC + working-set trim after a short delay.
    /// Used when the shelf is hidden/cleared or settings are closed.
    /// </summary>
    public static void ScheduleTrim()
    {
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(250).ConfigureAwait(false); } catch { return; }

            try
            {
                GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                GC.WaitForPendingFinalizers();
            }
            catch { }

            try
            {
                using var p = Process.GetCurrentProcess();
                SetProcessWorkingSetSize(p.Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        });
    }
}
