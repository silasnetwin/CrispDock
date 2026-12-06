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
                return FallbackIcon(path);

            try
            {
                using var icon = (Icon)Icon.FromHandle(shinfo.hIcon).Clone();
                return icon.ToBitmap();
            }
            finally
            {
                DestroyIcon(shinfo.hIcon);
            }
        }
        catch
        {
            return FallbackIcon(path);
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
                    return icon.ToBitmap();
            }
        }
        catch
        {
            // ignore
        }

        try
        {
            return SystemIcons.WinLogo.ToBitmap();
        }
        catch
        {
            return null;
        }
    }
}
