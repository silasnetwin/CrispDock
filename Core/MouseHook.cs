using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CrispDock.Core;

public sealed class MouseHook : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CURSORINFO pci);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadCursor(IntPtr hInstance, int lpCursorName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    private const int IDC_ARROW = 32512;
    private const int IDC_IBEAM = 32513;
    private const int CURSOR_SHOWING = 0x00000001;

    private readonly LowLevelMouseProc _proc;
    private IntPtr _hookId = IntPtr.Zero;
    private SynchronizationContext? _syncContext;
    private static readonly IntPtr ArrowCursorHandle = LoadCursor(IntPtr.Zero, IDC_ARROW);
    private static readonly IntPtr IBeamCursorHandle = LoadCursor(IntPtr.Zero, IDC_IBEAM);

    // Shake tracking
    private bool _leftDown;
    private bool _triggeredThisDrag;
    private int _lastDirection; // -1 left, +1 right, 0 none
    private int _directionChanges;
    private long _windowStartMs;
    private int _anchorX;

    // Configurable
    private int _requiredChanges = 4;
    private int _minDeltaPx = 20;
    private int _windowMs = 500;

    public event Action<Point>? ShakeDetected;

    public MouseHook()
    {
        _proc = HookCallback;
    }

    public bool IsInstalled => _hookId != IntPtr.Zero;

    public void UpdateSensitivity(int sensitivity)
    {
        // sensitivity 0..100 (0 very sensitive, 100 hard)
        sensitivity = Math.Clamp(sensitivity, 0, 100);
        _requiredChanges = 3 + (sensitivity / 25);          // 3..7
        _minDeltaPx = 12 + (sensitivity * 28 / 100);         // 12..40
        _windowMs = 600 - (sensitivity * 150 / 100);         // 600..450
    }

    public void Start()
    {
        if (_hookId != IntPtr.Zero) return;
        _syncContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule!;
        _hookId = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(curModule.ModuleName), 0);
    }

    public void Stop()
    {
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
        _syncContext = null;
        ResetTracking();
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }

    private void ResetTracking()
    {
        _leftDown = false;
        _triggeredThisDrag = false;
        _lastDirection = 0;
        _directionChanges = 0;
        _windowStartMs = 0;
        _anchorX = 0;
    }

    private void BeginDragTracking(int x)
    {
        _leftDown = true;
        _triggeredThisDrag = false;
        _lastDirection = 0;
        _directionChanges = 0;
        _windowStartMs = Environment.TickCount64;
        _anchorX = x;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _hookId != IntPtr.Zero)
        {
            int msg = (int)wParam;
            if (msg == WM_LBUTTONDOWN)
            {
                var hook = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                BeginDragTracking(hook.pt.X);
            }
            else if (msg == WM_LBUTTONUP)
            {
                ResetTracking();
            }
            else if (msg == WM_MOUSEMOVE && _leftDown && !_triggeredThisDrag)
            {
                var hook = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                TrackMove(hook.pt.X, hook.pt.Y);
            }
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private static bool IsFileDragActive()
    {
        // During a real shell/OLE file drag, Windows creates a drag-image window.
        // This catches Explorer file drags even when the cursor handle is the standard arrow.
        if (FindWindow("SysDragImage", null) != IntPtr.Zero)
            return true;

        // Fallback: if cursor is not the normal arrow/ibeam, treat as drag gesture.
        var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref ci))
            return false;
        if ((ci.flags & CURSOR_SHOWING) == 0)
            return false;
        if (ci.hCursor == ArrowCursorHandle || ci.hCursor == IBeamCursorHandle)
            return false;
        return true;
    }

    private void TrackMove(int x, int y)
    {
        long now = Environment.TickCount64;
        if (now - _windowStartMs > _windowMs)
        {
            // Reset window but keep current position as anchor.
            _windowStartMs = now;
            _directionChanges = 0;
            _lastDirection = 0;
            _anchorX = x;
            return;
        }

        int dxFromAnchor = x - _anchorX;
        if (Math.Abs(dxFromAnchor) < _minDeltaPx)
            return;

        int direction = dxFromAnchor > 0 ? 1 : -1;
        if (_lastDirection == 0)
        {
            _lastDirection = direction;
            _anchorX = x;
            return;
        }

        if (direction != _lastDirection)
        {
            _directionChanges++;
            _lastDirection = direction;
            _anchorX = x;

            if (_directionChanges >= _requiredChanges)
            {
                // Only open when shaking during an actual file drag (not a plain mouse click/drag).
                if (!IsFileDragActive())
                    return;

                _triggeredThisDrag = true;
                var handler = ShakeDetected;
                if (handler != null)
                {
                    var pt = new Point(x, y);
                    var ctx = _syncContext;
                    if (ctx != null)
                        ctx.Post(_ => handler(pt), null);
                    else
                        handler(pt);
                }
            }
        }
    }
}
