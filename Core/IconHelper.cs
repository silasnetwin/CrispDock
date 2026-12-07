using System.Runtime.InteropServices;

namespace CrispDock.Core;

public static class IconHelper
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_SMALLICON = 0x000000001;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_FILE = 0x00000080;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".ico"
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, out SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Bitmap? GetIconBitmap(string path, bool large = true)
    {
        try
        {
            int maxSize = large ? 64 : 32;

            // For image files, use an actual thumbnail preview as the icon.
            if (TryGetImageThumbnail(path, maxSize, out var thumb))
                return thumb;

            uint flags = SHGFI_ICON | (large ? SHGFI_LARGEICON : SHGFI_SMALLICON);
            uint attrs = 0;
            string target = path;

            if (!File.Exists(path) && !Directory.Exists(path))
            {
                // For not-yet-existing temp files, use extension-based lookup.
                flags |= SHGFI_USEFILEATTRIBUTES;
                attrs = FILE_ATTRIBUTE_FILE;
            }
            else if (Directory.Exists(path))
            {
                attrs = FILE_ATTRIBUTE_DIRECTORY;
            }
            else
            {
                attrs = FILE_ATTRIBUTE_FILE;
            }

            var result = SHGetFileInfo(target, attrs, out var shinfo, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
            if (result == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero)
                return ScaleToMaxSize(FallbackIcon(path), maxSize);

            try
            {
                using var icon = (Icon)Icon.FromHandle(shinfo.hIcon).Clone();
                Bitmap? raw = icon.ToBitmap();
                return ScaleToMaxSize(raw, maxSize); // ScaleToMaxSize disposes raw
            }
            finally
            {
                DestroyIcon(shinfo.hIcon);
            }
        }
        catch
        {
            return ScaleToMaxSize(FallbackIcon(path), large ? 64 : 32);
        }
    }


    private static bool TryGetImageThumbnail(string path, int size, out Bitmap? thumbnail)
    {
        thumbnail = null;
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            string ext = Path.GetExtension(path);
            if (string.IsNullOrWhiteSpace(ext) || !ImageExtensions.Contains(ext)) return false;
            if (ext.Equals(".ico", StringComparison.OrdinalIgnoreCase)) return false;

            var fi = new FileInfo(path);
            if (fi.Length <= 0 || fi.Length > 25 * 1024 * 1024) return false; // avoid huge images

            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var img = Image.FromStream(fs, useEmbeddedColorManagement: false, validateImageData: false);
            if (img.Width <= 0 || img.Height <= 0) return false;

            int target = Math.Clamp(size, 16, 64);
            double scale = Math.Min((double)target / img.Width, (double)target / img.Height);
            if (scale > 1) scale = 1; // never upscale
            int w = Math.Max(1, (int)Math.Round(img.Width * scale));
            int h = Math.Max(1, (int)Math.Round(img.Height * scale));

            var bmp = new Bitmap(target, target);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int x = (target - w) / 2;
                int y = (target - h) / 2;
                g.DrawImage(img, new Rectangle(x, y, w, h));
            }
            // source image disposed by using; only the small thumbnail remains
            thumbnail = bmp;
            return true;
        }
        catch
        {
            try { thumbnail?.Dispose(); } catch { }
            thumbnail = null;
            return false;
        }
    }
    private static Bitmap? FallbackIcon(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                using var icon = Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    Bitmap? bmp = icon.ToBitmap();
                    return ScaleToMaxSize(bmp, 64); // ScaleToMaxSize disposes bmp
                }
            }
        }
        catch
        {
            // ignore
        }

        try
        {
            Bitmap? bmp = SystemIcons.WinLogo.ToBitmap();
            return ScaleToMaxSize(bmp, 64); // ScaleToMaxSize disposes bmp
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap? ScaleToMaxSize(Bitmap? source, int maxSize)
    {
        if (source == null) return null;
        try
        {
            maxSize = Math.Clamp(maxSize, 16, 64);
            int w = source.Width;
            int h = source.Height;
            if (w <= 0 || h <= 0)
            {
                source.Dispose();
                return null;
            }

            if (w <= maxSize && h <= maxSize)
            {
                // Already within bounds (<= 64x64), keep as-is.
                return source;
            }

            double scale = Math.Min((double)maxSize / w, (double)maxSize / h);
            int nw = Math.Max(1, (int)Math.Round(w * scale));
            int nh = Math.Max(1, (int)Math.Round(h * scale));

            var bmp = new Bitmap(maxSize, maxSize);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int x = (maxSize - nw) / 2;
                int y = (maxSize - nh) / 2;
                g.DrawImage(source, new Rectangle(x, y, nw, nh));
            }
            source.Dispose();
            return bmp;
        }
        catch
        {
            try { source.Dispose(); } catch { }
            return null;
        }
    }
}
