using System.Runtime.InteropServices;

namespace CrispDock.Core;

public sealed class HotkeyManager : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int HotkeyId = 0xC0D1;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private bool _registered;

    public event Action? HotkeyPressed;

    /// <summary>Optional guard evaluated in the WM_HOTKEY handler (zero polling). Return true to ignore the hotkey.</summary>
    public Func<bool>? ShouldSuppress { get; set; }

    public HotkeyManager()
    {
        CreateHandle(new CreateParams());
    }

    public bool IsRegistered => _registered;

    public bool Register(uint modifiers, uint key)
    {
        Unregister();
        if (key == 0) return false;

        _registered = RegisterHotKey(Handle, HotkeyId, modifiers | MOD_NOREPEAT, key);
        if (!_registered)
        {
            // Try without MOD_NOREPEAT for older compat.
            _registered = RegisterHotKey(Handle, HotkeyId, modifiers, key);
        }
        return _registered;
    }

    public void Unregister()
    {
        if (_registered && Handle != IntPtr.Zero)
        {
            UnregisterHotKey(Handle, HotkeyId);
            _registered = false;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
        {
            try
            {
                if (ShouldSuppress?.Invoke() == true)
                    return;
                HotkeyPressed?.Invoke();
            }
            catch { /* swallow */ }
            return;
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        if (Handle != IntPtr.Zero)
            DestroyHandle();
        GC.SuppressFinalize(this);
    }
}
