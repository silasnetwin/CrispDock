using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using CrispDock.Core;
using CrispDock.Settings;

namespace CrispDock.Forms;

public sealed class ShelfForm : Form
{
    // Win32 / DWM
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x2;

    private readonly List<ShelfItem> _items = new();
    private AppSettings _settings;
    private readonly HashSet<string> _ownedTempFiles = new(StringComparer.OrdinalIgnoreCase);

    // Theme (Apple-inspired light / existing dark)
    private enum UiThemeMode { Dark, Light }
    private static UiThemeMode _uiTheme = UiThemeMode.Dark;
    private static bool IsLight => _uiTheme == UiThemeMode.Light;

    private static UiThemeMode ResolveTheme(string? setting)
    {
        if (string.Equals(setting, "Light", StringComparison.OrdinalIgnoreCase)) return UiThemeMode.Light;
        if (string.Equals(setting, "System", StringComparison.OrdinalIgnoreCase))
            return IsWindowsLightMode() ? UiThemeMode.Light : UiThemeMode.Dark;
        return UiThemeMode.Dark;
    }

    private static bool IsWindowsLightMode()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int i) return i != 0;
        }
        catch { }
        return false;
    }

    private static Color Bg => IsLight ? Color.FromArgb(245, 245, 247) : Color.FromArgb(20, 24, 32);
    private static Color Border => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(42, 52, 71);
    private static Color CardBg => IsLight ? Color.White : Color.FromArgb(30, 37, 50);
    private static Color CardBorder => IsLight ? Color.FromArgb(215, 215, 220) : Color.FromArgb(46, 56, 77);
    private static Color CardHover => IsLight ? Color.FromArgb(242, 242, 245) : Color.FromArgb(38, 48, 66);
    private static Color Text1 => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(242, 246, 252);
    private static Color Text2 => IsLight ? Color.FromArgb(110, 110, 115) : Color.FromArgb(148, 160, 180);
    private static Color Cyan => IsLight ? Color.FromArgb(0, 122, 255) : Color.FromArgb(0, 229, 255);
    private static Color CyanSoft => IsLight ? Color.FromArgb(28, 0, 122, 255) : Color.FromArgb(40, 0, 229, 255);

    // Derived / extra theme colors
    private static Color HeaderSep => IsLight ? Color.FromArgb(220, 220, 225) : Color.FromArgb(36, 46, 62);
    private static Color PillBg => IsLight ? Color.FromArgb(232, 232, 237) : Color.FromArgb(34, 44, 60);
    private static Color PillBorder => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(55, 72, 95);
    private static Color PillText => IsLight ? Color.FromArgb(90, 90, 95) : Color.FromArgb(170, 190, 210);
    private static Color CloseHoverBg => IsLight ? Color.FromArgb(255, 232, 232) : Color.FromArgb(52, 40, 46);
    private static Color CloseHoverFg => IsLight ? Color.FromArgb(255, 69, 58) : Color.FromArgb(255, 120, 130);
    private static Color CloseFg => IsLight ? Color.FromArgb(130, 130, 135) : Color.FromArgb(150, 160, 175);
    private static Color DropActiveFill => IsLight ? Color.FromArgb(235, 245, 255) : Color.FromArgb(15, 41, 58);
    private static Color DropInactiveBorder => IsLight ? Color.FromArgb(200, 200, 205) : Color.FromArgb(51, 65, 85);
    private static Color DropMainText => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(225, 235, 245);
    private static Color DropSubText => IsLight ? Color.FromArgb(110, 110, 115) : Color.FromArgb(120, 136, 156);
    private static Color SecondaryBtnBg => IsLight ? Color.White : Color.FromArgb(34, 42, 56);
    private static Color SecondaryBtnHoverBg => IsLight ? Color.FromArgb(242, 242, 245) : Color.FromArgb(48, 58, 74);
    private static Color SecondaryBtnBorder => IsLight ? Color.FromArgb(210, 210, 215) : Color.FromArgb(60, 74, 96);
    private static Color SecondaryBtnText => IsLight ? Color.FromArgb(29, 29, 31) : Color.FromArgb(225, 232, 242);
    private static Color SecondaryBtnIcon => IsLight ? Color.FromArgb(90, 90, 95) : Color.FromArgb(170, 200, 225);
    private static Color ScrollIdle => IsLight ? Color.FromArgb(190, 190, 195) : Color.FromArgb(51, 65, 85);
    private static Color ScrollActive => Cyan;
    private static Color ActionGrad1 => IsLight ? Color.FromArgb(0, 122, 255) : Color.FromArgb(0, 170, 200);
    private static Color ActionGrad2 => IsLight ? Color.FromArgb(0, 100, 220) : Color.FromArgb(0, 120, 185);
    private static Color ActionGradHover1 => IsLight ? Color.FromArgb(10, 132, 255) : Color.FromArgb(0, 196, 225);
    private static Color ActionGradHover2 => IsLight ? Color.FromArgb(0, 110, 235) : Color.FromArgb(0, 140, 210);
    private static Color ActionBorder => IsLight ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(90, 255, 255, 255);
    private static Color ActionText => Color.White;
    private static Color ActionSubText => IsLight ? Color.FromArgb(230, 242, 255) : Color.FromArgb(210, 235, 245);
    private static Color RemoveHoverBg => IsLight ? Color.FromArgb(255, 236, 236) : Color.FromArgb(60, 46, 52);
    private static Color RemoveHoverFg => IsLight ? Color.FromArgb(255, 69, 58) : Color.FromArgb(255, 130, 140);
    private static Color RemoveFg => IsLight ? Color.FromArgb(140, 140, 145) : Color.FromArgb(130, 140, 155);

    // Header
    private readonly Panel _header;
    private readonly Panel _closeBtn;

    // Content
    private readonly Panel _contentHost;
    private readonly Panel _dropZone;
    private readonly Panel _itemsHost;

    // Bottom actions
    private readonly Panel _bottomPanel;
    private readonly Panel _dragAllButton;
    private Panel? _pluginCompressBtn;
    private Panel? _pluginPdfBtn;
    private bool _pluginCompressHover;
    private bool _pluginPdfHover;
    private readonly Panel _pluginsMenuBtn;
    private bool _pluginsMenuBtnHover;
    private List<DockPluginDefinition> _dynamicPlugins = new();
    private Action? _legacyPluginRuntimeChangedHandler;
    private const int PluginMenuRowHeight = 36;
    private static readonly HashSet<string> LegacyShelfPluginIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "crispdock-webp-convert",
        "crispdock-image-compressor-pdf",
        "crispdock-pdf-merge",
        "crispdock-base64-hash"
    };
    private readonly Panel _zipButton;
    private readonly Panel _clearButton;

    // Fade
    private System.Windows.Forms.Timer? _fadeTimer;
    private double _fadeProgress;
    private const int FadeDurationMs = 170;
    private const int FadeIntervalMs = 15;

    // Drag-out
    private bool _dragOutInProgress;
    private Point _dragStartScreen;
    private bool _dragStartPending;
    private ShelfItem? _dragStartItem; // null = all

    // Hover/drag state
    private bool _closeHover;
    private bool _dragAllHover;
    private bool _zipHover;
    private bool _clearHover;
    private bool _dropZoneDragActive;

    // Custom scroll
    private int _scrollOffset;
    private int _contentHeight;
    private bool _scrollThumbHover;
    private bool _scrollThumbDragging;
    private int _scrollDragStartY;
    private int _scrollDragStartOffset;
    private const int ScrollThumbWidth = 4;
    private const int ScrollMinThumbHeight = 24;


    public ShelfForm(AppSettings settings)
    {
        _settings = settings;
        _uiTheme = ResolveTheme(settings.Theme);

        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AllowDrop = true;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = Bg;
        ForeColor = Text1;
        ClientSize = new Size(320, 360);
        MinimumSize = new Size(320, 360);
        MaximumSize = new Size(320, 360);
        Opacity = 0;

        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);

        // Header
        _header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 48,
            BackColor = Bg,
            Padding = new Padding(0)
        };
        _header.Paint += Header_Paint;
        _header.MouseDown += Header_MouseDown;
        _header.Cursor = Cursors.SizeAll;

        _closeBtn = new Panel
        {
            Size = new Size(28, 28),
            Location = new Point(ClientSize.Width - 38, 10),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand
        };
        _closeBtn.Paint += CloseBtn_Paint;
        _closeBtn.MouseEnter += (_, _) => { _closeHover = true; _closeBtn.Invalidate(); };
        _closeBtn.MouseLeave += (_, _) => { _closeHover = false; _closeBtn.Invalidate(); };
        _closeBtn.Click += (_, _) => CloseShelf(userRequested: true);
        _header.Controls.Add(_closeBtn);

        // Content host
        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Bg,
            Padding = new Padding(16, 0, 16, 0)
        };

        _dropZone = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Bg,
            AllowDrop = true,
            Margin = new Padding(0)
        };
        _dropZone.Paint += DropZone_Paint;
        WireDragDrop(_dropZone);

        _itemsHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = false,
            BackColor = Bg,
            Visible = false
        };
        _itemsHost.Paint += ItemsHost_Paint;
        _itemsHost.MouseWheel += ItemsHost_MouseWheel;
        _itemsHost.MouseDown += ItemsHost_MouseDown;
        _itemsHost.MouseMove += ItemsHost_MouseMove;
        _itemsHost.MouseUp += ItemsHost_MouseUp;
        _itemsHost.MouseLeave += (_, _) => { if (_scrollThumbHover) { _scrollThumbHover = false; _itemsHost.Invalidate(); } };
        WireDragDrop(_itemsHost);

        _contentHost.Controls.Add(_itemsHost);
        _contentHost.Controls.Add(_dropZone);

        // Bottom actions
        _bottomPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 118,
            BackColor = Bg,
            Padding = Padding.Empty,
            Visible = false
        };

        _dragAllButton = new Panel
        {
            Location = new Point(16, 10),
            Size = new Size(288, 48),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            BackColor = Color.Transparent,
            Cursor = Cursors.SizeAll
        };
        _dragAllButton.Paint += DragAllButton_Paint;
        _dragAllButton.MouseEnter += (_, _) => { _dragAllHover = true; _dragAllButton.Invalidate(); };
        _dragAllButton.MouseLeave += (_, _) => { _dragAllHover = false; _dragAllButton.Invalidate(); };
        _dragAllButton.MouseDown += DragAll_MouseDown;
        _dragAllButton.MouseMove += DragAll_MouseMove;
        _dragAllButton.MouseUp += (_, _) => _dragStartPending = false;
        WireDragDrop(_dragAllButton);

        _zipButton = new Panel
        {
            Location = new Point(16, 66),
            Size = new Size(140, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand
        };
        _zipButton.Paint += ZipButton_Paint;
        _zipButton.MouseEnter += (_, _) => { _zipHover = true; _zipButton.Invalidate(); };
        _zipButton.MouseLeave += (_, _) => { _zipHover = false; _zipButton.Invalidate(); };
        _zipButton.Click += (_, _) => PackAsZip();

        _clearButton = new Panel
        {
            Location = new Point(164, 66),
            Size = new Size(140, 34),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand
        };
        _clearButton.Paint += ClearButton_Paint;
        _clearButton.MouseEnter += (_, _) => { _clearHover = true; _clearButton.Invalidate(); };
        _clearButton.MouseLeave += (_, _) => { _clearHover = false; _clearButton.Invalidate(); };
        _clearButton.Click += (_, _) => ClearItems(cleanupTemp: true);

        _bottomPanel.Controls.Add(_dragAllButton);
        _bottomPanel.Controls.Add(_zipButton);
        _bottomPanel.Controls.Add(_clearButton);

        _pluginCompressBtn = new Panel { Height = 30, Width = 140, BackColor = Color.Transparent, Cursor = Cursors.Hand, Visible = false };
        _pluginCompressBtn.Paint += (_, e) => DrawPluginActionButton(e.Graphics, _pluginCompressBtn!, "Bilder komprimieren", _pluginCompressHover);
        _pluginCompressBtn.MouseEnter += (_, _) => { _pluginCompressHover = true; _pluginCompressBtn!.Invalidate(); };
        _pluginCompressBtn.MouseLeave += (_, _) => { _pluginCompressHover = false; _pluginCompressBtn!.Invalidate(); };
        _pluginCompressBtn.Click += (_, _) => CompressShelfImages();

        _pluginPdfBtn = new Panel { Height = 30, Width = 120, BackColor = Color.Transparent, Cursor = Cursors.Hand, Visible = false };
        _pluginPdfBtn.Paint += (_, e) => DrawPluginActionButton(e.Graphics, _pluginPdfBtn!, "PDF zusammenfügen", _pluginPdfHover);
        _pluginPdfBtn.MouseEnter += (_, _) => { _pluginPdfHover = true; _pluginPdfBtn!.Invalidate(); };
        _pluginPdfBtn.MouseLeave += (_, _) => { _pluginPdfHover = false; _pluginPdfBtn!.Invalidate(); };
        _pluginPdfBtn.Click += (_, _) => MergeShelfToPdf();

        _bottomPanel.Controls.Add(_pluginCompressBtn);
        _bottomPanel.Controls.Add(_pluginPdfBtn);

        _pluginsMenuBtn = new Panel
        {
            Height = 30,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
            Visible = false
        };
        _pluginsMenuBtn.Paint += (_, e) => DrawPluginActionButton(e.Graphics, _pluginsMenuBtn, GetPluginsMenuLabel(), _pluginsMenuBtnHover);
        _pluginsMenuBtn.MouseEnter += (_, _) => { _pluginsMenuBtnHover = true; _pluginsMenuBtn.Invalidate(); };
        _pluginsMenuBtn.MouseLeave += (_, _) => { _pluginsMenuBtnHover = false; _pluginsMenuBtn.Invalidate(); };
        _pluginsMenuBtn.Click += (_, _) => ShowPluginsMenu(_pluginsMenuBtn);
        _bottomPanel.Controls.Add(_pluginsMenuBtn);

        Controls.Add(_contentHost);
        Controls.Add(_bottomPanel);
        Controls.Add(_header);

        _legacyPluginRuntimeChangedHandler = () => { try { BeginInvoke(new Action(UpdatePluginQuickActions)); } catch { } };
        CrispDockPluginRuntime.Changed += _legacyPluginRuntimeChangedHandler;
        DynamicPluginService.Instance.EnsureStarted();
        DynamicPluginService.Instance.Changed += DynamicPluginService_Changed;

        WireDragDrop(this);
        WireDragDrop(_contentHost);

        KeyDown += ShelfForm_KeyDown;
        UpdateEmptyState();
        UpdatePluginQuickActions();
        UpdateDynamicPluginActions();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_TOOLWINDOW = 0x00000080;
            const int WS_EX_TOPMOST = 0x00000008;
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmRoundCorners();
        LayoutBottomControls();
    }

    private void ApplyDwmRoundCorners()
    {
        try
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
            int pref = DWMWCP_ROUND;
            DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            int borderColor = IsLight ? 0x00D7D2D2 : 0x0047342A; // COLORREF 0x00BBGGRR
            DwmSetWindowAttribute(Handle, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
        }
        catch { }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        StartFadeIn();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _fadeTimer?.Stop();
        _fadeTimer?.Dispose();
        _fadeTimer = null;
        try { DynamicPluginService.Instance.Changed -= DynamicPluginService_Changed; } catch { }
        try
        {
            if (_legacyPluginRuntimeChangedHandler != null)
                CrispDockPluginRuntime.Changed -= _legacyPluginRuntimeChangedHandler;
        }
        catch { }
        _legacyPluginRuntimeChangedHandler = null;
        // Lazy host: release the watcher again when the shelf goes away (zero-UI-idle).
        try { DynamicPluginService.Instance.Dispose(); } catch { }
        base.OnFormClosed(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            CloseShelf(userRequested: true);
            return true;
        }

        if (keyData == (Keys.Control | Keys.V))
        {
            if (TryPasteFromClipboard())
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool TryPasteFromClipboard()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList();
                int added = 0;
                foreach (string? path in files)
                {
                    if (!string.IsNullOrWhiteSpace(path) && AddPathItem(path))
                        added++;
                }
                if (added > 0)
                {
                    RefreshItemsUi();
                    return true;
                }
            }

            if (Clipboard.ContainsImage())
            {
                var image = Clipboard.GetImage();
                if (image is Bitmap bmp)
                {
                    using (bmp)
                    {
                        if (AddBitmapItem(bmp))
                        {
                            RefreshItemsUi();
                            return true;
                        }
                    }
                }
                else if (image != null)
                {
                    using (image)
                    using (var bmp2 = new Bitmap(image))
                    {
                        if (AddBitmapItem(bmp2))
                        {
                            RefreshItemsUi();
                            return true;
                        }
                    }
                }
            }

            if (Clipboard.ContainsText())
            {
                string text = Clipboard.GetText();
                if (!string.IsNullOrWhiteSpace(text) && AddTextItem(text))
                {
                    RefreshItemsUi();
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Clipboard paste failed: " + ex);
        }

        return false;
    }

    private void Header_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        // Allow dragging the borderless window by its header.
        try
        {
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }
        catch { }
    }

    private void ShelfForm_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            CloseShelf(userRequested: true);
        }
    }


    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _uiTheme = ResolveTheme(settings.Theme);
        BackColor = Bg;
        _header.BackColor = Bg;
        _contentHost.BackColor = Bg;
        _dropZone.BackColor = Bg;
        _itemsHost.BackColor = Bg;
        _bottomPanel.BackColor = Bg;
        if (IsHandleCreated) ApplyDwmRoundCorners();
        RefreshItemsUi();
        Invalidate(true);
    }    public void ShowNear(Point screenPoint)
    {
        var screen = Screen.FromPoint(screenPoint);
        var wa = screen.WorkingArea;
        if (!IsHandleCreated) CreateControl();

        int x = screenPoint.X + 16;
        int y = screenPoint.Y + 16;
        if (x + Width > wa.Right) x = screenPoint.X - Width - 12;
        if (y + Height > wa.Bottom) y = screenPoint.Y - Height - 12;
        if (x < wa.Left) x = wa.Left + 8;
        if (y < wa.Top) y = wa.Top + 8;
        Location = new Point(x, y);

        if (!Visible)
        {
            Opacity = 0;
            Show();
        }
        TopMost = true;
        Activate();
        StartFadeIn();
    }

    public void NotifyShake(Point screenPoint)
    {
        if (InvokeRequired) { BeginInvoke(() => NotifyShake(screenPoint)); return; }
        ShowNear(screenPoint);
    }

    private void StartFadeIn()
    {
        _fadeProgress = 0;
        Opacity = 0;
        _fadeTimer?.Stop();
        _fadeTimer ??= new System.Windows.Forms.Timer { Interval = FadeIntervalMs };
        _fadeTimer.Tick -= FadeTimer_Tick;
        _fadeTimer.Tick += FadeTimer_Tick;
        _fadeTimer.Start();
    }

    private void FadeTimer_Tick(object? sender, EventArgs e)
    {
        _fadeProgress += (double)FadeIntervalMs / FadeDurationMs;
        if (_fadeProgress >= 1)
        {
            _fadeProgress = 1;
            _fadeTimer?.Stop();
            Opacity = 1;
            return;
        }
        double t = _fadeProgress;
        double eased = 1 - Math.Pow(1 - t, 3);
        Opacity = Math.Clamp(eased, 0, 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Border, 1);
        var rect = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        using var path = RoundedRect(rect, 10);
        e.Graphics.DrawPath(pen, path);
    }

    private void Header_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Small cyan dock icon
        DrawMiniDockIcon(g, new Rectangle(14, 14, 20, 20), Cyan);

        // Title
        using var titleFont = new Font("Segoe UI Semibold", 11.25f, FontStyle.Bold);
        using var titleBrush = new SolidBrush(Text1);
        g.DrawString("CrispDock", titleFont, titleBrush, new PointF(40, 12));

        // Pill badge
        string countText = _items.Count == 1 ? "1 Element" : $"{_items.Count} Elemente";
        using var badgeFont = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        var badgeSize = g.MeasureString(countText, badgeFont);
        int pillW = (int)badgeSize.Width + 16;
        int pillH = 20;
        int pillX = 126;
        int pillY = 14;
        var pillRect = new Rectangle(pillX, pillY, pillW, pillH);
        using (var pillPath = RoundedRect(pillRect, 10))
        using (var pillBg = new SolidBrush(PillBg))
        using (var pillPen = new Pen(PillBorder, 1))
        {
            g.FillPath(pillBg, pillPath);
            g.DrawPath(pillPen, pillPath);
        }
        using (var badgeBrush = new SolidBrush(PillText))
        {
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(countText, badgeFont, badgeBrush, pillRect, sf);
        }

        // subtle separator line
        using var sepPen = new Pen(HeaderSep, 1);
        g.DrawLine(sepPen, 12, _header.Height - 1, _header.Width - 12, _header.Height - 1);
    }

    private void CloseBtn_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, _closeBtn.Width - 1, _closeBtn.Height - 1);
        if (_closeHover)
        {
            using var bg = new SolidBrush(CloseHoverBg);
            using var path = RoundedRect(rect, 14);
            g.FillPath(bg, path);
        }

        using var pen = new Pen(_closeHover ? CloseHoverFg : CloseFg, 1.6f);
        int cx = _closeBtn.Width / 2;
        int cy = _closeBtn.Height / 2;
        int s = 4;
        g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
        g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
    }

    private void DropZone_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var rect = new Rectangle(6, 10, _dropZone.ClientSize.Width - 12, _dropZone.ClientSize.Height - 20);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        using (var path = RoundedRect(rect, 14))
        {
            if (_dropZoneDragActive)
            {
                using var fill = new SolidBrush(DropActiveFill);
                g.FillPath(fill, path);
            }

            using var pen = new Pen(_dropZoneDragActive ? Cyan : DropInactiveBorder, 1.6f);
            pen.DashStyle = DashStyle.Dash;
            pen.DashPattern = new float[] { 6f, 5f };
            g.DrawPath(pen, path);
        }

        // Upload icon
        int iconSize = 52;
        int iconX = rect.Left + (rect.Width - iconSize) / 2;
        int iconY = rect.Top + 56;
        DrawUploadIcon(g, new Rectangle(iconX, iconY, iconSize, iconSize), _dropZoneDragActive ? Cyan : (IsLight ? Color.FromArgb(0, 122, 255) : Color.FromArgb(0, 210, 235)));

        // Text
        using var mainFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        using var mainBrush = new SolidBrush(DropMainText);
        using var subBrush = new SolidBrush(DropSubText);

        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };
        var textRect = new RectangleF(rect.Left + 8, iconY + iconSize + 16, rect.Width - 16, 28);
        g.DrawString("Dateien hier ablegen", mainFont, mainBrush, textRect, sf);
        var subRect = new RectangleF(rect.Left + 8, iconY + iconSize + 40, rect.Width - 16, 22);
        g.DrawString("Bilder, Links oder Ordner – Strg+V zum Einfügen", subFont, subBrush, subRect, sf);

        if (_dropZoneDragActive)
        {
            using var hintBrush = new SolidBrush(IsLight ? Color.FromArgb(160, 0, 122, 255) : Color.FromArgb(140, 0, 229, 255));
            var hintRect = new RectangleF(rect.Left + 8, rect.Bottom - 34, rect.Width - 16, 20);
            g.DrawString("Loslassen zum Sammeln", subFont, hintBrush, hintRect, sf);
        }
    }

    private void DragAllButton_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var rect = new Rectangle(0, 0, _dragAllButton.Width - 1, _dragAllButton.Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        Color c1 = _dragAllHover ? ActionGradHover1 : ActionGrad1;
        Color c2 = _dragAllHover ? ActionGradHover2 : ActionGrad2;
        using (var path = RoundedRect(rect, 12))
        using (var brush = new LinearGradientBrush(rect, c1, c2, LinearGradientMode.Horizontal))
        {
            g.FillPath(brush, path);
            using var borderPen = new Pen(ActionBorder, 1);
            g.DrawPath(borderPen, path);
        }

        // Grip/drag icon
        DrawGripIcon(g, new Rectangle(14, (rect.Height - 18) / 2, 18, 18), Color.FromArgb(235, 255, 255, 255));

        using var font = new Font("Segoe UI Semibold", 11.25f, FontStyle.Bold);
        using var brushText = new SolidBrush(ActionText);
        g.DrawString("Alle ziehen", font, brushText, new PointF(40, 12));

        string subtitle = "Ziehen & ablegen";
        using var subFont = new Font("Segoe UI", 8f, FontStyle.Regular);
        using var subBrush = new SolidBrush(ActionSubText);
        var subSize = g.MeasureString(subtitle, subFont);
        float subX = rect.Width - subSize.Width - 14;
        if (subX > 150)
            g.DrawString(subtitle, subFont, subBrush, new PointF(subX, 16));
    }

    private void ZipButton_Paint(object? sender, PaintEventArgs e)
    {
        DrawSecondaryButton(g: e.Graphics, panel: _zipButton, text: "Als ZIP packen", hover: _zipHover, iconKind: "zip");
    }

    private void ClearButton_Paint(object? sender, PaintEventArgs e)
    {
        DrawSecondaryButton(g: e.Graphics, panel: _clearButton, text: "Leeren", hover: _clearHover, iconKind: "trash");
    }

    private void DrawSecondaryButton(Graphics g, Panel panel, string text, bool hover, string iconKind)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var rect = new Rectangle(0, 0, panel.Width - 1, panel.Height - 1);
        using (var path = RoundedRect(rect, 10))
        using (var bg = new SolidBrush(hover ? SecondaryBtnHoverBg : SecondaryBtnBg))
        using (var border = new Pen(SecondaryBtnBorder, 1))
        {
            g.FillPath(bg, path);
            g.DrawPath(border, path);
        }

        if (iconKind == "zip")
            DrawZipIcon(g, new Rectangle(10, (panel.Height - 16) / 2, 16, 16), SecondaryBtnIcon);
        else
            DrawTrashIcon(g, new Rectangle(12, (panel.Height - 16) / 2, 14, 16), SecondaryBtnIcon);

        using var font = new Font("Segoe UI", 9f, FontStyle.Regular);
        using var brush = new SolidBrush(SecondaryBtnText);
        var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        var textRect = new Rectangle(32, 0, panel.Width - 36, panel.Height);
        g.DrawString(text, font, brush, textRect, sf);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        if (d > bounds.Width) d = bounds.Width;
        if (d > bounds.Height) d = bounds.Height;
        var arc = new Rectangle(bounds.Location, new Size(d, d));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - d;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - d;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void DrawMiniDockIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);
        // tray
        int yBase = r.Bottom - 4;
        int left = r.Left + 2;
        int right = r.Right - 2;
        g.DrawLine(pen, left, yBase - 5, left, yBase);
        g.DrawLine(pen, left, yBase, right, yBase);
        g.DrawLine(pen, right, yBase, right, yBase - 5);
        // arrow down
        int cx = r.Left + r.Width / 2;
        int top = r.Top + 2;
        g.DrawLine(pen, cx, top, cx, yBase - 4);
        Point[] head = { new Point(cx - 3, yBase - 8), new Point(cx + 3, yBase - 8), new Point(cx, yBase - 4) };
        g.FillPolygon(brush, head);
    }

    private static void DrawUploadIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        int cx = r.Left + r.Width / 2;
        int top = r.Top + 6;
        int trayTop = r.Top + r.Height - 14;
        int bottom = r.Top + r.Height - 6;
        int left = r.Left + 8;
        int right = r.Right - 8;

        // arrow up
        g.DrawLine(pen, cx, trayTop - 2, cx, top + 8);
        g.DrawLine(pen, cx, top + 6, cx - 7, top + 14);
        g.DrawLine(pen, cx, top + 6, cx + 7, top + 14);

        // tray
        g.DrawLine(pen, left, trayTop, left, bottom);
        g.DrawLine(pen, left, bottom, right, bottom);
        g.DrawLine(pen, right, bottom, right, trayTop);
    }

    private static void DrawGripIcon(Graphics g, Rectangle r, Color color)
    {
        using var brush = new SolidBrush(color);
        int dot = 3;
        int gapX = 6;
        int gapY = 5;
        int startX = r.Left + 2;
        int startY = r.Top + 2;
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 2; col++)
            {
                g.FillEllipse(brush, startX + col * gapX, startY + row * gapY, dot, dot);
            }
        }
        // small arrow hint to the right
        using var pen = new Pen(color, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        int ax = r.Right - 1;
        int ay = r.Top + r.Height / 2;
        g.DrawLine(pen, ax - 5, ay, ax, ay);
        g.DrawLine(pen, ax - 2, ay - 2, ax, ay);
        g.DrawLine(pen, ax - 2, ay + 2, ax, ay);
    }

    private static void DrawZipIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.4f) { LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);
        // file box
        var box = new Rectangle(r.Left + 1, r.Top, r.Width - 2, r.Height);
        g.DrawRectangle(pen, box);
        // zipper
        int cx = r.Left + r.Width / 2;
        for (int i = 0; i < 4; i++)
        {
            int y = r.Top + 2 + i * 3;
            var seg = new Rectangle(cx - 1, y, 2, 2);
            g.FillRectangle(brush, seg);
        }
        // label tab
        g.DrawLine(pen, r.Left + 3, r.Bottom - 4, r.Right - 3, r.Bottom - 4);
    }

    private static void DrawTrashIcon(Graphics g, Rectangle r, Color color)
    {
        using var pen = new Pen(color, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        // lid
        g.DrawLine(pen, r.Left + 1, r.Top + 3, r.Right - 1, r.Top + 3);
        g.DrawLine(pen, r.Left + r.Width / 2 - 2, r.Top + 1, r.Left + r.Width / 2 + 2, r.Top + 1);
        // can
        Point[] body = {
            new Point(r.Left + 2, r.Top + 4),
            new Point(r.Right - 2, r.Top + 4),
            new Point(r.Right - 3, r.Bottom - 1),
            new Point(r.Left + 3, r.Bottom - 1)
        };
        g.DrawPolygon(pen, body);
        // lines
        int midX = r.Left + r.Width / 2;
        g.DrawLine(pen, midX, r.Top + 7, midX, r.Bottom - 4);
    }

    private void WireDragDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += Shelf_DragEnter;
        control.DragOver += Shelf_DragOver;
        control.DragDrop += Shelf_DragDrop;
        control.DragLeave += Shelf_DragLeave;
    }

    private void Shelf_DragEnter(object? sender, DragEventArgs e)
    {
        if (_dragOutInProgress) { e.Effect = DragDropEffects.None; return; }
        if (HasAcceptableData(e.Data))
        {
            e.Effect = DragDropEffects.Copy;
            SetDropZoneActive(true);
        }
        else
        {
            e.Effect = DragDropEffects.None;
            SetDropZoneActive(false);
        }
    }

    private void Shelf_DragOver(object? sender, DragEventArgs e)
    {
        if (_dragOutInProgress) { e.Effect = DragDropEffects.None; return; }
        bool ok = HasAcceptableData(e.Data);
        e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
        SetDropZoneActive(ok);
    }

    private void Shelf_DragLeave(object? sender, EventArgs e)
    {
        // Only clear when cursor is really outside the form.
        var pt = PointToClient(Cursor.Position);
        if (!ClientRectangle.Contains(pt))
            SetDropZoneActive(false);
    }

    private void Shelf_DragDrop(object? sender, DragEventArgs e)
    {
        SetDropZoneActive(false);
        if (_dragOutInProgress || e.Data == null) return;

        try
        {
            int added = 0;

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    foreach (var path in files)
                        if (AddPathItem(path)) added++;
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.Bitmap))
            {
                if (e.Data.GetData(DataFormats.Bitmap) is Bitmap bmp)
                {
                    if (AddBitmapItem(bmp)) added++;
                }
            }
            else if (TryGetImageFromDataObject(e.Data, out var pngBmp) && pngBmp != null)
            {
                using (pngBmp)
                {
                    if (AddBitmapItem(pngBmp)) added++;
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.UnicodeText) || e.Data.GetDataPresent(DataFormats.Text))
            {
                var text = e.Data.GetData(DataFormats.UnicodeText) as string
                           ?? e.Data.GetData(DataFormats.Text) as string;
                if (!string.IsNullOrWhiteSpace(text) && AddTextItem(text)) added++;
            }

            if (added > 0) RefreshItemsUi();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Drop failed: " + ex);
        }
    }

    private void SetDropZoneActive(bool active)
    {
        if (_dropZoneDragActive == active) return;
        _dropZoneDragActive = active;
        if (_dropZone.Visible) _dropZone.Invalidate();
    }

    private static bool HasAcceptableData(IDataObject? data)
    {
        if (data == null) return false;
        if (data.GetDataPresent(DataFormats.FileDrop)) return true;
        if (data.GetDataPresent(DataFormats.Bitmap)) return true;
        if (data.GetDataPresent(DataFormats.UnicodeText)) return true;
        if (data.GetDataPresent(DataFormats.Text)) return true;
        if (data.GetDataPresent("PNG") || data.GetDataPresent("image/png")) return true;
        return false;
    }

    private bool AddPathItem(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        path = Path.GetFullPath(path);
        if (!File.Exists(path) && !Directory.Exists(path)) return false;
        if (_items.Any(i => string.Equals(i.FullPath, path, StringComparison.OrdinalIgnoreCase)))
            return false;

        bool isDir = Directory.Exists(path);
        long size = 0;
        if (!isDir) { try { size = new FileInfo(path).Length; } catch { size = 0; } }

        string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(name)) name = path;

        _items.Add(new ShelfItem
        {
            FullPath = path,
            DisplayName = name,
            OriginalName = name,
            SizeBytes = isDir ? -1 : size,
            IsTemporary = false,
            IconBitmap = IconHelper.GetIconBitmap(path, large: true)
        });
        return true;
    }

    private bool AddBitmapItem(Bitmap bitmap)
    {
        try
        {
            string path = TempFileManager.CreateTempPath(".png", "Bild");
            bitmap.Save(path, ImageFormat.Png);
            _ownedTempFiles.Add(path);
            var dn = Path.GetFileName(path);
            _items.Add(new ShelfItem
            {
                FullPath = path,
                DisplayName = dn,
                OriginalName = dn,
                SizeBytes = new FileInfo(path).Length,
                IsTemporary = true,
                IconBitmap = IconHelper.GetIconBitmap(path, large: true)
            });
            return true;
        }
        catch (Exception ex) { Debug.WriteLine("Bitmap drop failed: " + ex); return false; }
    }

    private bool AddTextItem(string text)
    {
        try
        {
            string trimmed = text.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) return false;

            // If the text is a local path (or file:// URI), add it as a real file/folder item.
            if (TryResolveLocalPathFromText(trimmed, out var localPath))
                return AddPathItem(localPath);

            if (IsSingleUrl(trimmed, out var url, out var nameFromUrl))
            {
                string path = TempFileManager.CreateTempPath(".url", nameFromUrl);
                File.WriteAllText(path, "[InternetShortcut]" + Environment.NewLine + "URL=" + url + Environment.NewLine);
                _ownedTempFiles.Add(path);
                var dn2 = Path.GetFileName(path);
                _items.Add(new ShelfItem
                {
                    FullPath = path,
                    DisplayName = dn2,
                    OriginalName = dn2,
                    SizeBytes = new FileInfo(path).Length,
                    IsTemporary = true,
                    IconBitmap = IconHelper.GetIconBitmap(path, large: true)
                });
                return true;
            }
            else
            {
                string safeName = MakeNameFromText(trimmed);
                string path = TempFileManager.CreateTempPath(".txt", safeName);
                File.WriteAllText(path, trimmed + Environment.NewLine);
                _ownedTempFiles.Add(path);
                var dn2 = Path.GetFileName(path);
                _items.Add(new ShelfItem
                {
                    FullPath = path,
                    DisplayName = dn2,
                    OriginalName = dn2,
                    SizeBytes = new FileInfo(path).Length,
                    IsTemporary = true,
                    IconBitmap = IconHelper.GetIconBitmap(path, large: true)
                });
                return true;
            }
        }
        catch (Exception ex) { Debug.WriteLine("Text drop failed: " + ex); return false; }
    }

    private static bool TryResolveLocalPathFromText(string text, out string localPath)
    {
        localPath = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (text.Contains('\n') || text.Contains('\r')) return false;

        string candidate = text.Trim().Trim('"');

        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            candidate = uri.LocalPath;
        }

        // Avoid treating generic URLs as local paths.
        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri2) && !uri2.IsFile)
            return false;

        try
        {
            candidate = Path.GetFullPath(candidate);
        }
        catch
        {
            return false;
        }

        if (File.Exists(candidate) || Directory.Exists(candidate))
        {
            localPath = candidate;
            return true;
        }

        return false;
    }

    private static bool IsSingleUrl(string text, out string url, out string name)
    {
        url = string.Empty;
        name = "Link";
        if (text.Contains('\n') || text.Contains('\r')) return false;
        var candidate = text.Trim();
        if (candidate.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) candidate = "https://" + candidate;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        url = uri.ToString();
        try { var host = uri.Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase); name = string.IsNullOrWhiteSpace(host) ? "Link" : host; }
        catch { name = "Link"; }
        return true;
    }

    private static string MakeNameFromText(string text)
    {
        var firstLine = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None)[0].Trim();
        if (firstLine.Length > 40) firstLine = firstLine[..40].Trim();
        return string.IsNullOrWhiteSpace(firstLine) ? "Text" : firstLine;
    }

    private void RefreshItemsUi()
    {
        _itemsHost.SuspendLayout();
        var oldControls = _itemsHost.Controls.Cast<Control>().ToArray();
        _itemsHost.Controls.Clear();
        foreach (var c in oldControls) c.Dispose();

        _contentHeight = 0;
        int y = 2;
        foreach (var item in _items)
        {
            // width will be set by LayoutItemRows
            var row = CreateItemRow(item, 100);
            row.Tag = item;
            row.Location = new Point(2, y);
            _itemsHost.Controls.Add(row);
            y += row.Height + 8;
        }
        _contentHeight = y > 2 ? y - 6 : 0; // total content height

        ClampScrollOffset();
        LayoutItemRows();

        _itemsHost.ResumeLayout();
        UpdateEmptyState();
        _header.Invalidate();
        _itemsHost.Invalidate();
    }

    private void UpdateEmptyState()
    {
        bool hasItems = _items.Count > 0;
        _dropZone.Visible = !hasItems;
        _itemsHost.Visible = hasItems;
        _bottomPanel.Visible = hasItems; // hide bottom actions completely when empty
        if (hasItems) RecalculateBottomPanel();
        _header.Invalidate();
    }

    private int GetItemsViewportHeight() => Math.Max(0, _itemsHost.ClientSize.Height);

    private bool NeedsScrollBar() => _contentHeight > GetItemsViewportHeight() + 1;

    private int MaxScrollOffset() => Math.Max(0, _contentHeight - GetItemsViewportHeight());

    private void ClampScrollOffset()
    {
        _scrollOffset = Math.Clamp(_scrollOffset, 0, MaxScrollOffset());
    }

    private Rectangle GetScrollThumbRect()
    {
        int viewport = GetItemsViewportHeight();
        if (viewport <= 0 || _contentHeight <= viewport) return Rectangle.Empty;

        int trackHeight = Math.Max(0, viewport - 8);
        if (trackHeight <= 0) return Rectangle.Empty;

        int thumbHeight = Math.Max(ScrollMinThumbHeight, (int)Math.Round((double)viewport / _contentHeight * trackHeight));
        thumbHeight = Math.Min(trackHeight, thumbHeight);

        int maxScroll = MaxScrollOffset();
        int travel = Math.Max(1, trackHeight - thumbHeight);
        int thumbY = 4 + (maxScroll == 0 ? 0 : (int)Math.Round((double)_scrollOffset / maxScroll * travel));

        int x = _itemsHost.ClientSize.Width - ScrollThumbWidth - 3;
        return new Rectangle(x, thumbY, ScrollThumbWidth, thumbHeight);
    }

    private void LayoutItemRows()
    {
        bool needsScroll = NeedsScrollBar();
        int rightMargin = needsScroll ? 12 : 4;
        int rowWidth = Math.Max(120, _itemsHost.ClientSize.Width - rightMargin);
        int y = 2 - _scrollOffset;

        foreach (Control c in _itemsHost.Controls)
        {
            c.Location = new Point(2, y);
            c.Width = rowWidth;
            y += c.Height + 8;
        }
    }

    private void ItemsHost_Paint(object? sender, PaintEventArgs e)
    {
        if (!NeedsScrollBar()) return;
        var thumb = GetScrollThumbRect();
        if (thumb == Rectangle.Empty) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color color = _scrollThumbDragging || _scrollThumbHover
            ? ScrollActive
            : ScrollIdle;    // #334155
        using var brush = new SolidBrush(color);
        using var path = RoundedRect(thumb, 2);
        g.FillPath(brush, path);
    }

    private void ItemsHost_MouseWheel(object? sender, MouseEventArgs e)
    {
        ScrollItemsBy(-e.Delta);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_itemsHost.Visible && !_dropZone.Visible)
        {
            ScrollItemsBy(-e.Delta);
        }
    }

    private void ScrollItemsBy(int delta)
    {
        if (!NeedsScrollBar()) return;
        // delta is in wheel units; scale to pixels
        int step = SystemInformation.MouseWheelScrollLines;
        if (step <= 0) step = 3;
        int pixels = (int)Math.Round((delta / 120.0) * step * 24);
        if (pixels == 0) pixels = delta > 0 ? 24 : -24;
        _scrollOffset = Math.Clamp(_scrollOffset + pixels, 0, MaxScrollOffset());
        LayoutItemRows();
        _itemsHost.Invalidate();
    }

    private void ItemsHost_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !NeedsScrollBar()) return;
        var thumb = GetScrollThumbRect();
        if (thumb.Contains(e.Location))
        {
            _scrollThumbDragging = true;
            _scrollDragStartY = e.Y;
            _scrollDragStartOffset = _scrollOffset;
            _itemsHost.Capture = true;
            _itemsHost.Invalidate();
        }
    }

    private void ItemsHost_MouseMove(object? sender, MouseEventArgs e)
    {
        if (!NeedsScrollBar()) return;

        if (_scrollThumbDragging)
        {
            int viewport = GetItemsViewportHeight();
            int trackHeight = Math.Max(1, viewport - 8);
            int thumbHeight = GetScrollThumbRect().Height;
            int travel = Math.Max(1, trackHeight - thumbHeight);
            int dy = e.Y - _scrollDragStartY;
            int maxScroll = MaxScrollOffset();
            int newOffset = _scrollDragStartOffset + (int)Math.Round((double)dy / travel * maxScroll);
            _scrollOffset = Math.Clamp(newOffset, 0, maxScroll);
            LayoutItemRows();
            _itemsHost.Invalidate();
            return;
        }

        bool hover = GetScrollThumbRect().Contains(e.Location);
        if (hover != _scrollThumbHover)
        {
            _scrollThumbHover = hover;
            _itemsHost.Invalidate();
        }
    }

    private void ItemsHost_MouseUp(object? sender, MouseEventArgs e)
    {
        if (_scrollThumbDragging)
        {
            _scrollThumbDragging = false;
            _itemsHost.Capture = false;
            bool hover = GetScrollThumbRect().Contains(e.Location);
            if (_scrollThumbHover != hover) { _scrollThumbHover = hover; }
            _itemsHost.Invalidate();
        }
    }

    private Panel CreateItemRow(ShelfItem item, int width)
    {
        var row = new Panel
        {
            Height = 58,
            Width = width,
            BackColor = Bg,
            Margin = new Padding(0, 0, 0, 8),
            Cursor = Cursors.SizeAll,
            Tag = item
        };

        bool hovered = false;
        var removeBtn = new Panel
        {
            Size = new Size(24, 24),
            Location = new Point(width - 34, 17),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
            Tag = item
        };

        void setHover(bool on)
        {
            if (hovered == on) return;
            hovered = on;
            row.Invalidate();
        }

        row.Paint += (s, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Fill full rect with parent background first to avoid square corner bleed.
            g.Clear(Bg);

            var rect = new Rectangle(0, 0, row.Width - 1, row.Height - 1);
            using var path = RoundedRect(rect, 10);
            using var bg = new SolidBrush(hovered ? CardHover : CardBg);
            using var border = new Pen(CardBorder, 1);
            g.FillPath(bg, path);
            g.DrawPath(border, path);

            // Icon
            if (item.IconBitmap != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(item.IconBitmap, new Rectangle(10, 13, 32, 32));
            }

            // Name
            using var nameFont = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            using var nameBrush = new SolidBrush(Text1);
            var nameRect = new RectangleF(50, 10, row.Width - 86, 20);
            using var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(item.DisplayName, nameFont, nameBrush, nameRect, sf);

            // Size/type
            string meta = item.SizeBytes < 0 ? "Ordner" : item.SizeLabel;
            using var metaFont = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            using var metaBrush = new SolidBrush(Text2);
            g.DrawString(meta, metaFont, metaBrush, new RectangleF(50, 30, row.Width - 86, 18), sf);
        };

        bool removeHover = false;
        removeBtn.Paint += (s, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, removeBtn.Width - 1, removeBtn.Height - 1);
            if (removeHover)
            {
                using var bg = new SolidBrush(RemoveHoverBg);
                using var p = RoundedRect(r, 8);
                g.FillPath(bg, p);
            }
            using var pen = new Pen(removeHover ? RemoveHoverFg : RemoveFg, 1.5f);
            int cx = removeBtn.Width / 2;
            int cy = removeBtn.Height / 2;
            g.DrawLine(pen, cx - 4, cy - 4, cx + 4, cy + 4);
            g.DrawLine(pen, cx + 4, cy - 4, cx - 4, cy + 4);
        };
        removeBtn.MouseEnter += (_, _) => { removeHover = true; removeBtn.Invalidate(); };
        removeBtn.MouseLeave += (_, _) => { removeHover = false; removeBtn.Invalidate(); };
        removeBtn.Click += (_, _) => RemoveItem(item);

        // Hover tracking
        row.MouseEnter += (_, _) => setHover(true);
        row.MouseLeave += (_, _) => { var pt = row.PointToClient(Cursor.Position); if (!row.ClientRectangle.Contains(pt)) setHover(false); };
        removeBtn.MouseEnter += (_, _) => setHover(true);

        // Drag-out from row (but not when clicking remove)
        row.MouseDown += ItemRow_MouseDown;
        row.MouseMove += ItemRow_MouseMove;
        row.MouseUp += (s, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                _dragStartPending = false;
                ShowItemContextMenu(item, row.PointToScreen(e.Location));
                return;
            }
            _dragStartPending = false;
        };
        row.DoubleClick += (_, _) => { _dragStartPending = false; ShowItemPreview(item); };
        row.MouseWheel += ItemsHost_MouseWheel;
        removeBtn.MouseWheel += ItemsHost_MouseWheel;

        row.Controls.Add(removeBtn);
        return row;
    }

    private void DragAll_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _items.Count == 0) return;
        _dragStartPending = true;
        _dragStartItem = null;
        _dragStartScreen = Control.MousePosition;
    }

    private void DragAll_MouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragStartPending || e.Button != MouseButtons.Left || _items.Count == 0) return;
        var delta = Control.MousePosition - (Size)_dragStartScreen;
        if (Math.Abs(delta.X) < SystemInformation.DragSize.Width &&
            Math.Abs(delta.Y) < SystemInformation.DragSize.Height) return;
        _dragStartPending = false;
        BeginDragOut(null);
    }

    private void ItemRow_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var item = GetItemFromSender(sender);
        if (item == null) return;
        _dragStartPending = true;
        _dragStartItem = item;
        _dragStartScreen = Control.MousePosition;
    }

    private void ItemRow_MouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragStartPending || e.Button != MouseButtons.Left) return;
        var item = _dragStartItem;
        if (item == null) return;
        var delta = Control.MousePosition - (Size)_dragStartScreen;
        if (Math.Abs(delta.X) < SystemInformation.DragSize.Width &&
            Math.Abs(delta.Y) < SystemInformation.DragSize.Height) return;
        _dragStartPending = false;
        BeginDragOut(item);
    }

    private static ShelfItem? GetItemFromSender(object? sender)
    {
        if (sender is Control c && c.Tag is ShelfItem item) return item;
        return null;
    }

    private void BeginDragOut(ShelfItem? singleItem)
    {
        if (_dragOutInProgress) return;

        var paths = singleItem != null
            ? new[] { singleItem.EffectivePath }
            : _items.Select(i => i.EffectivePath).Where(p => File.Exists(p) || Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        if (paths.Length == 0)
        {
            int removed = RemoveMissingItems();
            string msg = removed > 0
                ? "Keine gültigen Dateien zum Ziehen gefunden. Fehlende Einträge wurden entfernt."
                : "Keine gültigen Dateien zum Ziehen gefunden.";
            MessageBox.Show(this, msg, "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            _dragOutInProgress = true;
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, true, paths);
            var effect = DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);
            if (effect != DragDropEffects.None && _settings.AutoCloseAfterDragOut)
            {
                BeginInvoke(() => CloseShelf(userRequested: false));
            }
        }
        catch (Exception ex) { Debug.WriteLine("DragOut failed: " + ex); }
        finally { _dragOutInProgress = false; }
    }

    private static string MakeSafeFileName(string name, string fallback = "Datei")
    {
        if (string.IsNullOrWhiteSpace(name)) name = fallback;
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(name)) name = fallback;
        if (name.Length > 120) name = name[..120];
        return name;
    }

    private static string MakeHashedName(string originalName)
    {
        string ext = Path.GetExtension(originalName);
        // Stable-looking short token (not reversible), keeps extension
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(6);
        string token = Convert.ToHexString(bytes).ToLowerInvariant();
        return $"file_{token}{ext}";
    }

    private void CleanupExportPath(ShelfItem item)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(item.ExportPath))
            {
                var p = item.ExportPath!;
                if (File.Exists(p))
                {
                    // only delete if it's in temp and owned by us
                    var temp = Path.GetTempPath();
                    if (p.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
                        File.Delete(p);
                }
                item.ExportPath = null;
            }
        }
        catch { item.ExportPath = null; }
    }

    private bool TryApplyExportName(ShelfItem item, string desiredName)
    {
        CleanupExportPath(item);
        desiredName = MakeSafeFileName(desiredName, string.IsNullOrWhiteSpace(item.OriginalName) ? "Datei" : item.OriginalName);
        item.DisplayName = desiredName;

        // Folders: display-only rename (no safe copy/drag-out rename)
        if (Directory.Exists(item.FullPath) && !File.Exists(item.FullPath))
        {
            RefreshItemsUi();
            return true;
        }

        if (!File.Exists(item.FullPath))
        {
            RefreshItemsUi();
            return false;
        }

        // If name is same as original, no export copy needed
        if (string.Equals(desiredName, Path.GetFileName(item.FullPath), StringComparison.Ordinal))
        {
            RefreshItemsUi();
            return true;
        }

        try
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "CrispDock", "renamed");
            Directory.CreateDirectory(tempDir);
            string ext = Path.GetExtension(desiredName);
            string baseName = Path.GetFileNameWithoutExtension(desiredName);
            string dest = Path.Combine(tempDir, baseName + ext);
            int n = 1;
            while (File.Exists(dest))
            {
                dest = Path.Combine(tempDir, $"{baseName}_{n}{ext}");
                n++;
            }
            File.Copy(item.FullPath, dest, overwrite: false);
            item.ExportPath = dest;
            RefreshItemsUi();
            return true;
        }
        catch
        {
            // Fallback: display rename only
            RefreshItemsUi();
            return false;
        }
    }

    private void PromptRenameItem(ShelfItem item)
    {
        using var form = new Form
        {
            Text = "CrispDock – Umbenennen",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(420, 150),
            BackColor = Bg,
            ForeColor = Text1
        };
        var lbl = new Label { Text = "Neuer Name:", AutoSize = true, Location = new Point(14, 16), ForeColor = Text2 };
        var tb = new TextBox { Text = item.DisplayName, Location = new Point(14, 40), Width = 390, BackColor = CardBg, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(248, 100), Width = 75, FlatStyle = FlatStyle.Flat, BackColor = SecondaryBtnBg, ForeColor = SecondaryBtnText };
        var cancel = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, Location = new Point(329, 100), Width = 75, FlatStyle = FlatStyle.Flat, BackColor = SecondaryBtnBg, ForeColor = SecondaryBtnText };
        ok.FlatAppearance.BorderColor = SecondaryBtnBorder;
        cancel.FlatAppearance.BorderColor = SecondaryBtnBorder;
        form.Controls.AddRange(new Control[] { lbl, tb, ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            var name = tb.Text?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(name))
                TryApplyExportName(item, name);
        }
    }

    private void ResetItemName(ShelfItem item)
    {
        CleanupExportPath(item);
        item.DisplayName = string.IsNullOrWhiteSpace(item.OriginalName) ? Path.GetFileName(item.FullPath) : item.OriginalName;
        RefreshItemsUi();
    }

    private void AnonymizeItemName(ShelfItem item)
    {
        TryApplyExportName(item, MakeHashedName(string.IsNullOrWhiteSpace(item.OriginalName) ? item.DisplayName : item.OriginalName));
    }


    private void ShowShelfStatus(string text)
    {
        try
        {
            _dragAllButton.Text = text;
            var t = new System.Windows.Forms.Timer { Interval = 1800 };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); try { _dragAllButton.Text = "Alle ziehen"; } catch { } };
            t.Start();
        }
        catch { }
    }

    private void CompressShelfImages()
    {
        try
        {
            var images = _items.Select(x => x.FullPath)
                .Where(p => File.Exists(p) && new[] { ".png", ".jpg", ".jpeg", ".bmp" }.Contains(Path.GetExtension(p).ToLowerInvariant()))
                .ToList();
            if (images.Count == 0) { ShowShelfStatus("Keine Bilder"); return; }
            var outs = CrispDockPluginRuntime.CompressImages(images);
            if (outs.Count > 0)
            {
                AddFilesFromPaths(outs.ToArray());
                ShowShelfStatus($"Komprimiert ({outs.Count}) ✓");
            }
            else
            {
                ShowShelfStatus("Keine Komprimierung");
            }
        }
        catch (Exception ex)
        {
            ShowShelfStatus("Fehler");
            try { MessageBox.Show(this, ex.Message, "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
        }
    }

    private void MergeShelfToPdf()
    {
        try
        {
            var images = _items.Select(x => x.FullPath)
                .Where(p => File.Exists(p) && new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" }.Contains(Path.GetExtension(p).ToLowerInvariant()))
                .ToList();
            if (images.Count == 0) { ShowShelfStatus("Keine Bilder"); return; }
            var outp = CrispDockPluginRuntime.MergeImagesToPdf(images);
            if (!string.IsNullOrWhiteSpace(outp))
            {
                AddFilesFromPaths(new[] { outp });
                ShowShelfStatus("PDF erstellt ✓");
            }
        }
        catch (Exception ex)
        {
            ShowShelfStatus("Fehler");
            try { MessageBox.Show(this, ex.Message, "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
        }
    }

    private void ShowItemContextMenu(ShelfItem item, Point screenPoint)
    {
        bool light = IsLight;
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = false,
            Padding = new Padding(4),
            BackColor = light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(22, 22, 24),
            ForeColor = light ? Color.FromArgb(28, 28, 30) : Color.FromArgb(245, 245, 247),
            Renderer = new ToolStripProfessionalRenderer(new DockPluginMenuColorTable(light))
        };

        var rename = new ToolStripMenuItem("Umbenennen...");
        rename.Click += (_, _) => PromptRenameItem(item);

        var anonymize = new ToolStripMenuItem("Namen anonymisieren (Hash)");
        anonymize.Click += (_, _) => AnonymizeItemName(item);

        var reset = new ToolStripMenuItem("Originalnamen wiederherstellen");
        reset.Click += (_, _) => ResetItemName(item);
        reset.Enabled = item.HasCustomName || !string.IsNullOrWhiteSpace(item.ExportPath);

        var copyName = new ToolStripMenuItem("Namen kopieren");
        copyName.Click += (_, _) => { try { Clipboard.SetText(item.DisplayName); } catch { } };

        var open = new ToolStripMenuItem("Öffnen");
        open.Click += (_, _) => { try { var p = item.FullPath; if (File.Exists(p) || Directory.Exists(p)) Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); } catch { } };

        var remove = new ToolStripMenuItem("Entfernen");
        remove.Click += (_, _) => RemoveItem(item);

        menu.Items.Add(rename);
        menu.Items.Add(anonymize);
        menu.Items.Add(reset);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(copyName);
        menu.Items.Add(open);

                // CrispSuite plugin actions
        try
        {
            CrispDockPluginRuntime.Reload();
            bool isImage = File.Exists(item.FullPath) && new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" }.Contains(Path.GetExtension(item.FullPath).ToLowerInvariant());
            bool hasImagesInShelf = _items.Any(x => File.Exists(x.FullPath) && new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" }.Contains(Path.GetExtension(x.FullPath).ToLowerInvariant()));

            if (CrispDockPluginRuntime.HasSmartCompressorPdf)
            {
                menu.Items.Add(new ToolStripSeparator());
                var compress = new ToolStripMenuItem("Bilder komprimieren (Web-Optimiert)".Replace("&", "&&"));
                compress.Enabled = hasImagesInShelf;
                compress.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(CompressShelfImages)); };
                menu.Items.Add(compress);

                var pdf = new ToolStripMenuItem("Zu einer PDF zusammenfügen".Replace("&", "&&"));
                pdf.Enabled = hasImagesInShelf;
                pdf.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(MergeShelfToPdf)); };
                menu.Items.Add(pdf);
            }
            else
            {
                if (CrispDockPluginRuntime.HasImageConverter && isImage)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    var toPng = new ToolStripMenuItem("Als PNG konvertieren (Plugin)".Replace("&", "&&"));
                    toPng.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(() => { var outp = CrispDockPluginRuntime.ConvertImage(item.FullPath, "png"); if (outp != null) { AddFilesFromPaths(new[] { outp }); ShowShelfStatus("Konvertiert"); } })); };
                    var toJpg = new ToolStripMenuItem("Als JPG konvertieren (Plugin)".Replace("&", "&&"));
                    toJpg.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(() => { var outp = CrispDockPluginRuntime.ConvertImage(item.FullPath, "jpg"); if (outp != null) { AddFilesFromPaths(new[] { outp }); ShowShelfStatus("Konvertiert"); } })); };
                    menu.Items.Add(toPng);
                    menu.Items.Add(toJpg);
                }
                if (CrispDockPluginRuntime.HasPdfMerger)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    var bundle = new ToolStripMenuItem("Alle Items als ZIP bündeln (Plugin)".Replace("&", "&&"));
                    bundle.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(() => { var outp = CrispDockPluginRuntime.MergeToZip(_items.Select(x => x.FullPath)); if (outp != null) { AddFilesFromPaths(new[] { outp }); ShowShelfStatus("ZIP erstellt"); } })); };
                    menu.Items.Add(bundle);
                    bool allImages = _items.Count > 0 && _items.All(x => File.Exists(x.FullPath) && new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" }.Contains(Path.GetExtension(x.FullPath).ToLowerInvariant()));
                    if (allImages)
                    {
                        var pdf = new ToolStripMenuItem("Alle Bilder als PDF zusammenfassen (Plugin)".Replace("&", "&&"));
                        pdf.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(() => { var outp = CrispDockPluginRuntime.MergeImagesToPdf(_items.Select(x => x.FullPath)); if (outp != null) { AddFilesFromPaths(new[] { outp }); ShowShelfStatus("PDF erstellt"); } })); };
                        menu.Items.Add(pdf);
                    }
                }
            }

            if (CrispDockPluginRuntime.HasHashBase64 && File.Exists(item.FullPath))
            {
                var hash = new ToolStripMenuItem("SHA256 + Base64 kopieren (Plugin)".Replace("&", "&&"));
                hash.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(() => { var sha = CrispDockPluginRuntime.CopyHashOrBase64(item.FullPath); if (sha != null) ShowShelfStatus("Hash kopiert"); })); };
                menu.Items.Add(hash);
            }
        }
        catch { }

        if (_dynamicPlugins.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            foreach (var plugin in _dynamicPlugins.GroupBy(p => (p.Id ?? p.Name ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                var captured = plugin;
                var label = string.IsNullOrWhiteSpace(captured.Name) ? (captured.Id ?? "Plugin") : captured.Name;
                var pluginItem = new ToolStripMenuItem(label.Replace("&", "&&"));
                pluginItem.Click += (_, _) => { if (IsDisposed || Disposing) return; BeginInvoke(new Action(() => { if (IsDisposed || Disposing) return; RunDynamicPlugin(captured); })); };
                menu.Items.Add(pluginItem);
            }
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(remove);
        foreach (ToolStripItem mi in menu.Items)
            if (mi is ToolStripMenuItem ts) ts.Text = ts.Text.Replace("&", "&&");
        menu.Closed += (_, _) => { try { BeginInvoke(new Action(() => { try { if (!menu.IsDisposed) menu.Dispose(); } catch { } })); } catch { try { if (!menu.IsDisposed) menu.Dispose(); } catch { } } };
        menu.Show(screenPoint);
    }

    private static readonly HashSet<string> TextPreviewExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".log", ".json", ".xml", ".csv", ".tsv", ".ini", ".cfg", ".conf",
        ".yml", ".yaml", ".toml", ".ps1", ".psm1", ".psd1", ".bat", ".cmd", ".sh", ".zsh", ".bash",
        ".cs", ".csx", ".js", ".mjs", ".ts", ".tsx", ".jsx", ".html", ".htm", ".css", ".scss", ".less",
        ".py", ".java", ".c", ".cpp", ".h", ".hpp", ".go", ".rs", ".rb", ".php", ".sql", ".vue", ".svelte",
        ".gitignore", ".gitattributes", ".editorconfig", ".env", ".url", ".lnk.txt", ".reg"
    };

    private static bool IsTextPreviewable(ShelfItem item)
    {
        if (Directory.Exists(item.FullPath)) return false;
        if (string.IsNullOrWhiteSpace(item.FullPath) || !File.Exists(item.FullPath)) return false;
        string ext = Path.GetExtension(item.FullPath);
        if (!string.IsNullOrEmpty(ext) && TextPreviewExtensions.Contains(ext)) return true;

        // Fallback: small unknown files that look like text
        try
        {
            var fi = new FileInfo(item.FullPath);
            if (fi.Length > 256 * 1024) return false;
            using var fs = File.OpenRead(item.FullPath);
            var buf = new byte[Math.Min(4096, (int)fi.Length)];
            int read = fs.Read(buf, 0, buf.Length);
            if (read <= 0) return true;
            int controls = 0;
            for (int i = 0; i < read; i++)
            {
                byte b = buf[i];
                if (b == 0) return false; // binary
                if (b < 32 && b != 9 && b != 10 && b != 13) controls++;
            }
            return controls <= read / 20;
        }
        catch { return false; }
    }

    private void ShowItemPreview(ShelfItem item)
    {
        if (item == null) return;

        // Folders: open in Explorer
        if (Directory.Exists(item.FullPath))
        {
            try { Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch { }
            return;
        }

        if (!IsTextPreviewable(item))
        {
            // Convenience: for non-text files, open normally
            try { if (File.Exists(item.FullPath)) Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch { }
            return;
        }

        string text;
        try
        {
            const int maxChars = 200_000;
            using var fs = new FileStream(item.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, detectEncodingFromByteOrderMarks: true);
            char[] buffer = new char[maxChars];
            int read = reader.ReadBlock(buffer, 0, buffer.Length);
            text = new string(buffer, 0, read);
            if (!reader.EndOfStream) text += "\r\n\r\n… (Vorschau gekürzt)";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Datei konnte nicht gelesen werden:\n\n" + ex.Message, "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ShowTextPreviewWindow(item.DisplayName, item.FullPath, text);
    }

    private void ShowTextPreviewWindow(string title, string path, string content)
    {
        var bg = Bg;
        var fg = Text1;
        var fg2 = Text2;
        var card = CardBg;
        var border = Border;

        var form = new Form
        {
            Text = "CrispDock – Vorschau",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.None,
            Size = new Size(760, 560),
            MinimumSize = new Size(460, 340),
            BackColor = bg,
            ForeColor = fg,
            ShowInTaskbar = false,
            KeyPreview = true

        };

        // Rounded corners/border (Win11 DWM)
        form.HandleCreated += (_, _) =>
        {
            try
            {
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
                int borderColor = IsLight ? 0x00D7D2D2 : 0x0047342A; // COLORREF 0x00BBGGRR
                DwmSetWindowAttribute(form.Handle, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
            }
            catch { }
        };
        form.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Border, 1);
            var rect = new Rectangle(0, 0, form.ClientSize.Width - 1, form.ClientSize.Height - 1);
            using var pathShape = RoundedRect(rect, 10);
            e.Graphics.DrawPath(pen, pathShape);
        };

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = bg,
            Padding = new Padding(16, 10, 16, 0)
        };
        header.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            DrawMiniDockIcon(g, new Rectangle(14, 14, 20, 20), Cyan);
            using var titleFont = new Font("Segoe UI Semibold", 11.25f, FontStyle.Bold);
            using var titleBrush = new SolidBrush(Text1);
            g.DrawString("Vorschau", titleFont, titleBrush, new PointF(40, 12));
            using var nameFont = new Font("Segoe UI", 9f, FontStyle.Regular);
            using var nameBrush = new SolidBrush(Text2);
            var nameRect = new RectangleF(40, 36, header.Width - 96, 20);
            using var sf = new StringFormat { Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(title, nameFont, nameBrush, nameRect, sf);
            using var sepPen = new Pen(HeaderSep, 1);
            g.DrawLine(sepPen, 12, header.Height - 1, header.Width - 12, header.Height - 1);
        };

        bool closeHover = false;
        var closeBtn = new Panel
        {
            Size = new Size(28, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand
        };
        closeBtn.Location = new Point(form.ClientSize.Width - 38, 10);
        closeBtn.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, closeBtn.Width - 1, closeBtn.Height - 1);
            if (closeHover)
            {
                using var bgBrush = new SolidBrush(CloseHoverBg);
                using var pth = RoundedRect(rect, 14);
                g.FillPath(bgBrush, pth);
            }
            using var pen = new Pen(closeHover ? CloseHoverFg : CloseFg, 1.6f);
            int cx = closeBtn.Width / 2; int cy = closeBtn.Height / 2; int s = 4;
            g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
            g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
        };
        closeBtn.MouseEnter += (_, _) => { closeHover = true; closeBtn.Invalidate(); };
        closeBtn.MouseLeave += (_, _) => { closeHover = false; closeBtn.Invalidate(); };
        closeBtn.Click += (_, _) => form.Close();
        header.Controls.Add(closeBtn);
        form.Resize += (_, _) => closeBtn.Left = form.ClientSize.Width - 38;

        // Drag window by header
        header.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            try { ReleaseCapture(); SendMessage(form.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero); } catch { }
        };

        var body = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = bg,
            Padding = new Padding(16, 12, 16, 12)
        };

        var textHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = card,
            Padding = new Padding(1)
        };
        textHost.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(CardBorder, 1);
            var rect = new Rectangle(0, 0, textHost.ClientSize.Width - 1, textHost.ClientSize.Height - 1);
            using var pth = RoundedRect(rect, 10);
            e.Graphics.DrawPath(pen, pth);
        };

        var box = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Dock = DockStyle.Fill,
            BackColor = card,
            ForeColor = fg,
            BorderStyle = BorderStyle.None,
            Font = new Font("Cascadia Mono", 9.5f, FontStyle.Regular),
            Text = content.Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
            HideSelection = false
        };
        try { _ = box.Font.Height; } catch { box.Font = new Font("Consolas", 9.5f, FontStyle.Regular); }

        var innerPad = new Panel { Dock = DockStyle.Fill, BackColor = card, Padding = new Padding(10) };
        innerPad.Controls.Add(box);
        textHost.Controls.Add(innerPad);
        body.Controls.Add(textHost);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 58,
            BackColor = bg,
            Padding = new Padding(16, 10, 16, 12)
        };
        footer.Paint += (_, e) =>
        {
            using var sepPen = new Pen(HeaderSep, 1);
            e.Graphics.DrawLine(sepPen, 12, 0, footer.Width - 12, 0);
        };

        var metaLabel = new Label
        {
            Text = path,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
            ForeColor = fg2,
            AutoSize = false,
            Location = new Point(16, 18),
            Height = 18,
            Width = 420,
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
        };

        Panel MakeButton(string text, bool primary)
        {
            var p = new Panel { Size = new Size(primary ? 118 : 100, 34), BackColor = Color.Transparent, Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            bool hover = false;
            p.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                var rect = new Rectangle(0, 0, p.Width - 1, p.Height - 1);
                using var pth = RoundedRect(rect, 10);
                if (primary)
                {
                    Color c1 = hover ? ActionGradHover1 : ActionGrad1;
                    Color c2 = hover ? ActionGradHover2 : ActionGrad2;
                    using var brush = new LinearGradientBrush(rect, c1, c2, LinearGradientMode.Horizontal);
                    g.FillPath(brush, pth);
                    using var bpen = new Pen(ActionBorder, 1);
                    g.DrawPath(bpen, pth);
                    using var f = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);
                    using var tb = new SolidBrush(ActionText);
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(text, f, tb, rect, sf);
                }
                else
                {
                    using var bgBrush = new SolidBrush(hover ? SecondaryBtnHoverBg : SecondaryBtnBg);
                    using var bpen = new Pen(SecondaryBtnBorder, 1);
                    g.FillPath(bgBrush, pth);
                    g.DrawPath(bpen, pth);
                    using var f = new Font("Segoe UI", 9f, FontStyle.Regular);
                    using var tb = new SolidBrush(SecondaryBtnText);
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(text, f, tb, rect, sf);
                }
            };
            p.MouseEnter += (_, _) => { hover = true; p.Invalidate(); };
            p.MouseLeave += (_, _) => { hover = false; p.Invalidate(); };
            return p;
        }

        var openBtn = MakeButton("Extern öffnen", primary: true);
        var closeAction = MakeButton("Schließen", primary: false);
        closeAction.Click += (_, _) => form.Close();
        openBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        };

        footer.Controls.Add(metaLabel);
        footer.Controls.Add(openBtn);
        footer.Controls.Add(closeAction);
        footer.Layout += (_, _) =>
        {
            closeAction.Location = new Point(footer.ClientSize.Width - closeAction.Width - 16, 10);
            openBtn.Location = new Point(closeAction.Left - openBtn.Width - 8, 10);
            metaLabel.Width = Math.Max(80, openBtn.Left - metaLabel.Left - 12);
        };

        form.Controls.Add(body);
        form.Controls.Add(footer);
        form.Controls.Add(header);

        form.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { form.Close(); e.Handled = true; }
        };

        form.Shown += (_, _) => { box.SelectionStart = 0; box.SelectionLength = 0; };
        form.Show(this);
    }

    private void PackAsZip()
    {
        if (_items.Count == 0) return;
        RemoveMissingItems();
        if (_items.Count == 0)
        {
            MessageBox.Show(this, "Keine gültigen Dateien zum Packen gefunden.", "CrispDock",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string? zipPath = null;
        try
        {
            string zipName = $"CrispDock_{DateTime.Now:yyyyMMdd_HHmmss}";
            zipPath = TempFileManager.CreateTempPath(".zip", zipName);
            if (File.Exists(zipPath)) File.Delete(zipPath);

            int addedEntries = 0;
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in _items)
                {
                    string source = item.EffectivePath;
                    string name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (string.IsNullOrWhiteSpace(name)) name = item.DisplayName;
                    if (Directory.Exists(source))
                    {
                        AddDirectoryToZip(archive, source, name, usedNames);
                        addedEntries++;
                    }
                    else if (File.Exists(source))
                    {
                        string entryName = MakeUniqueEntryName(name, usedNames);
                        archive.CreateEntryFromFile(source, entryName, CompressionLevel.Fastest);
                        addedEntries++;
                    }
                }
            }

            if (addedEntries == 0 || !File.Exists(zipPath))
            {
                try { if (zipPath != null && File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                MessageBox.Show(this, "Es gibt keine gültigen Dateien zum Packen.", "CrispDock",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            CleanupOwnedTempFilesExcept(null);
            foreach (var item in _items) { CleanupExportPath(item); item.Dispose(); }
            _items.Clear();
            _ownedTempFiles.Clear();

            _ownedTempFiles.Add(zipPath);
            var zipDn = Path.GetFileName(zipPath);
            _items.Add(new ShelfItem
            {
                FullPath = zipPath,
                DisplayName = zipDn,
                OriginalName = zipDn,
                SizeBytes = new FileInfo(zipPath).Length,
                IsTemporary = true,
                IconBitmap = IconHelper.GetIconBitmap(zipPath, large: true)
            });
            RefreshItemsUi();
        }
        catch (Exception ex)
        {
            try { if (zipPath != null && File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            Debug.WriteLine("ZIP packing failed: " + ex);
            MessageBox.Show(this, "Die ZIP-Datei konnte nicht erstellt werden.\n\n" + ex.Message,
                "CrispDock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void AddDirectoryToZip(ZipArchive archive, string sourceDir, string entryRoot, HashSet<string> usedNames)
    {
        var dirInfo = new DirectoryInfo(sourceDir);
        if (!dirInfo.Exists) return;
        string root = EnsureUniqueDirectoryRoot(entryRoot, usedNames);
        var files = dirInfo.GetFiles("*", SearchOption.AllDirectories);
        if (files.Length == 0) { archive.CreateEntry(root.TrimEnd('/') + "/"); return; }
        foreach (var file in files)
        {
            string relative = Path.GetRelativePath(dirInfo.FullName, file.FullName);
            string entryName = root + "/" + relative.Replace('\\', '/');
            try { archive.CreateEntryFromFile(file.FullName, entryName, CompressionLevel.Fastest); }
            catch { }
        }
    }

    private static string EnsureUniqueDirectoryRoot(string name, HashSet<string> usedNames)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "Ordner";
        string baseName = name;
        string candidate = baseName;
        int counter = 1;
        while (!usedNames.Add("dir::" + candidate.ToLowerInvariant())) { candidate = baseName + "_" + counter; counter++; }
        return candidate;
    }

    private static string MakeUniqueEntryName(string name, HashSet<string> usedNames)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "Datei";
        string baseName = Path.GetFileNameWithoutExtension(name);
        string ext = Path.GetExtension(name);
        string candidate = name;
        int counter = 1;
        while (!usedNames.Add("file::" + candidate.ToLowerInvariant())) { candidate = $"{baseName}_{counter}{ext}"; counter++; }
        return candidate;
    }

    private void RemoveItem(ShelfItem item)
    {
        if (!_items.Remove(item)) return;
        CleanupExportPath(item);
        if (item.IsTemporary && _ownedTempFiles.Contains(item.FullPath))
        {
            _ownedTempFiles.Remove(item.FullPath);
            TempFileManager.CleanupFiles(new[] { item.FullPath });
        }
        item.Dispose();
        RefreshItemsUi();
    }

    private int RemoveMissingItems()
    {
        var missing = _items.Where(i => !File.Exists(i.FullPath) && !Directory.Exists(i.FullPath)).ToList();
        if (missing.Count == 0) return 0;

        foreach (var item in missing)
        {
            if (!_items.Remove(item)) continue;
            if (item.IsTemporary && _ownedTempFiles.Contains(item.FullPath))
            {
                _ownedTempFiles.Remove(item.FullPath);
                TempFileManager.CleanupFiles(new[] { item.FullPath });
            }
            item.Dispose();
        }

        RefreshItemsUi();
        return missing.Count;
    }

    private void ClearItems(bool cleanupTemp)
    {
        var toCleanup = cleanupTemp
            ? _items.Where(i => i.IsTemporary && _ownedTempFiles.Contains(i.FullPath)).Select(i => i.FullPath).ToList()
            : new List<string>();
        foreach (var item in _items) { CleanupExportPath(item); item.Dispose(); }
        _items.Clear();
        if (cleanupTemp)
        {
            foreach (var p in toCleanup) _ownedTempFiles.Remove(p);
            TempFileManager.CleanupFiles(toCleanup);
        }
        RefreshItemsUi();
        MemoryTrim.ScheduleTrim();
    }

    private void CleanupOwnedTempFilesExcept(string? keepPath)
    {
        var toDelete = _ownedTempFiles.Where(p => keepPath == null || !string.Equals(p, keepPath, StringComparison.OrdinalIgnoreCase)).ToList();
        TempFileManager.CleanupFiles(toDelete);
        foreach (var p in toDelete) _ownedTempFiles.Remove(p);
    }

    private void CloseShelf(bool userRequested)
    {
        if (IsDisposed) return;
        // Real close/dispose for zero-idle memory footprint.
        try { Close(); } catch { }
    }

    private void UpdatePluginQuickActions()
    {
        bool show = CrispDockPluginRuntime.HasSmartCompressorPdf;
        if (_pluginCompressBtn != null) _pluginCompressBtn.Visible = show;
        if (_pluginPdfBtn != null) _pluginPdfBtn.Visible = show;
        RecalculateBottomPanel();
    }

    private void DynamicPluginService_Changed()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(new Action(UpdateDynamicPluginActions)); } catch { }
    }

    private void UpdateDynamicPluginActions()
    {
        if (IsDisposed) return;

        List<DockPluginDefinition> next;
        try
        {
            next = DynamicPluginService.Instance.Snapshot()
                .Where(p => !IsLegacyHandled(p.Id))
                .ToList();
        }
        catch
        {
            next = new List<DockPluginDefinition>();
        }

        _dynamicPlugins = next;
        if (_pluginsMenuBtn != null)
        {
            _pluginsMenuBtn.Visible = ShouldShowPluginsMenuButton();
            _pluginsMenuBtn.Invalidate();
        }
        RecalculateBottomPanel();
    }

    private static bool IsLegacyHandled(string? id)
        => !string.IsNullOrWhiteSpace(id) && LegacyShelfPluginIds.Contains(id);

    private bool ShouldShowPluginsMenuButton()
        => _dynamicPlugins.Count > 0 && _items.Count > 0;

    private string GetPluginsMenuLabel()
    {
        int count = _dynamicPlugins.Count;
        return count <= 0 ? "Plugins" : $"Plugins ({count})";
    }

    private void ShowPluginsMenu(Control anchor)
    {
        var plugins = _dynamicPlugins
            .GroupBy(p => (p.Id ?? p.Name ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        if (plugins.Count == 0) return;

        bool light = IsLight;
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = false,
            Padding = new Padding(4),
            BackColor = light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(22, 22, 24),
            ForeColor = light ? Color.FromArgb(28, 28, 30) : Color.FromArgb(245, 245, 247),
            Renderer = new ToolStripProfessionalRenderer(new DockPluginMenuColorTable(light))
        };

        foreach (var plugin in plugins)
        {
            var captured = plugin;
            var label = string.IsNullOrWhiteSpace(captured.Name) ? (captured.Id ?? "Plugin") : captured.Name;
            var item = new ToolStripMenuItem(label.Replace("&", "&&"))
            {
                ForeColor = light ? Color.FromArgb(28, 28, 30) : Color.FromArgb(245, 245, 247),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                Padding = new Padding(6, 2, 6, 2)
            };
            item.Click += (_, _) =>
            {
                if (IsDisposed || Disposing) return;
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || Disposing) return;
                    RunDynamicPlugin(captured);
                }));
            };
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) =>
        {
            try
            {
                BeginInvoke(new Action(() =>
                {
                    try { if (!menu.IsDisposed) menu.Dispose(); } catch { }
                }));
            }
            catch
            {
                try { if (!menu.IsDisposed) menu.Dispose(); } catch { }
            }
        };

        menu.Show(anchor, new Point(0, anchor.Height + 2));
    }

    private sealed class DockPluginMenuColorTable : ProfessionalColorTable
    {
        private readonly bool _light;
        public DockPluginMenuColorTable(bool light) { _light = light; UseSystemColors = false; }
        public override Color MenuBorder => _light ? Color.FromArgb(209, 209, 214) : Color.FromArgb(52, 52, 58);
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => _light ? Color.FromArgb(242, 242, 247) : Color.FromArgb(52, 52, 58);
        public override Color MenuItemSelectedGradientBegin => MenuItemSelected;
        public override Color MenuItemSelectedGradientEnd => MenuItemSelected;
        public override Color MenuItemPressedGradientBegin => MenuItemSelected;
        public override Color MenuItemPressedGradientEnd => MenuItemSelected;
        public override Color ToolStripDropDownBackground => _light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(22, 22, 24);
        public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
        public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
        public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
        public override Color SeparatorDark => _light ? Color.FromArgb(229, 229, 234) : Color.FromArgb(58, 58, 62);
        public override Color SeparatorLight => SeparatorDark;
    }

    private void RunDynamicPlugin(DockPluginDefinition plugin)
    {
        try
        {
            var files = _items
                .Select(i => i.EffectivePath)
                .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (files.Count == 0) return;

            var result = DynamicPluginService.Instance.Execute(plugin, files);
            if (!result.Success)
            {
                MessageBox.Show(this, result.Message, "CrispDock Plugin",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            try
            {
                MessageBox.Show(this, ex.Message, "CrispDock Plugin",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch { }
        }
    }

    private void RecalculateBottomPanel()
    {
        if (_bottomPanel == null) return;

        bool legacyVisible = _pluginCompressBtn?.Visible == true;
        bool pluginsVisible = ShouldShowPluginsMenuButton();
        if (_pluginsMenuBtn != null) _pluginsMenuBtn.Visible = pluginsVisible;

        int rows = (legacyVisible ? 1 : 0) + (pluginsVisible ? 1 : 0);
        _bottomPanel.Height = 118 + rows * PluginMenuRowHeight;
        LayoutBottomControls();
        _bottomPanel.Invalidate();
    }

    private void DrawPluginActionButton(Graphics g, Panel panel, string text, bool hover)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, panel.Width - 1, panel.Height - 1);
        using var b = new SolidBrush(hover ? SecondaryBtnHoverBg : SecondaryBtnBg);
        using var p = new Pen(SecondaryBtnBorder);
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        int rad = 8; int d = rad * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        g.FillPath(b, path);
        g.DrawPath(p, path);
        using var font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        TextRenderer.DrawText(g, text, font, r, SecondaryBtnText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void LayoutBottomControls()
    {
        if (_dragAllButton is null || _zipButton is null || _clearButton is null) return;

        int pad = 16;
        int contentWidth = Math.Max(120, this.ClientRectangle.Width - (pad * 2));
        int gap = 8;
        int btnWidth = (contentWidth - gap) / 2;
        int rightBtnWidth = contentWidth - btnWidth - gap; // ensures full fill with no rounding gap

        _dragAllButton.Location = new Point(pad, 10);
        _dragAllButton.Size = new Size(contentWidth, 48);

        _zipButton.Location = new Point(pad, 66);
        _zipButton.Size = new Size(btnWidth, 34);

        _clearButton.Location = new Point(pad + btnWidth + gap, 66);
        _clearButton.Size = new Size(rightBtnWidth, 34);

        int pluginTop = 108;
        bool legacyVisible = _pluginCompressBtn != null && _pluginPdfBtn != null && _pluginCompressBtn.Visible;
        if (legacyVisible)
        {
            int w = (contentWidth - gap) / 2;
            int rw = contentWidth - w - gap;
            _pluginCompressBtn!.Location = new Point(pad, pluginTop);
            _pluginCompressBtn.Size = new Size(w, 30);
            _pluginPdfBtn!.Location = new Point(pad + w + gap, pluginTop);
            _pluginPdfBtn.Size = new Size(rw, 30);
            pluginTop += PluginMenuRowHeight;
        }

        if (_pluginsMenuBtn != null)
        {
            bool show = ShouldShowPluginsMenuButton();
            _pluginsMenuBtn.Visible = show;
            if (show)
            {
                string label = GetPluginsMenuLabel();
                int w = Math.Max(120, TextRenderer.MeasureText(label, new Font("Segoe UI", 8.5f, FontStyle.Regular), new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width + 28);
                w = Math.Min(contentWidth, w);
                _pluginsMenuBtn.Location = new Point(pad, pluginTop);
                _pluginsMenuBtn.Size = new Size(w, 30);
                _pluginsMenuBtn.Invalidate();
            }
        }
    }


    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        if (_itemsHost is not null)
        {
            ClampScrollOffset();
            LayoutItemRows();
            _itemsHost.Invalidate();
        }
        if (_closeBtn is not null)
            _closeBtn.Left = ClientRectangle.Width - 38;

        LayoutBottomControls();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Zero-UI-Idle: always close for real so the form can be disposed and memory trimmed.
        try { _fadeTimer?.Stop(); } catch { }
        CleanupOwnedTempFilesExcept(null);
        foreach (var item in _items) { CleanupExportPath(item); item.Dispose(); }
        _items.Clear();
        base.OnFormClosing(e);
        MemoryTrim.ScheduleTrim();
    }

    public void ForceClose()
    {
        try { Close(); } catch { }
    }

    public void AddFilesFromPaths(string[] paths)
    {
        int added = 0;
        foreach (var p in paths) if (AddPathItem(p)) added++;
        if (added > 0) RefreshItemsUi();
    }

    private static bool TryGetImageFromDataObject(IDataObject data, out Bitmap? bitmap)
    {
        bitmap = null;
        try
        {
            string[] formats = ["PNG", "image/png", "System.Drawing.Bitmap"];
            foreach (var fmt in formats)
            {
                if (!data.GetDataPresent(fmt)) continue;
                var obj = data.GetData(fmt);
                if (obj is Bitmap b) { bitmap = (Bitmap)b.Clone(); return true; }
                if (obj is MemoryStream ms)
                {
                    var copy = new MemoryStream(ms.ToArray());
                    using var img = Image.FromStream(copy);
                    bitmap = new Bitmap(img);
                    return true;
                }
            }
        }
        catch { bitmap?.Dispose(); bitmap = null; }
        return false;
    }
}

