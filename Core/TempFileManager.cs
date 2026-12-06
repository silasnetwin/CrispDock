namespace CrispDock.Core;

public static class TempFileManager
{
    private static readonly object Gate = new();
    private static readonly string TempDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CrispDock", "temp");

    public static string CreateTempPath(string extensionWithDot, string? preferredName = null)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(TempDir);
            var baseName = SanitizeFileName(string.IsNullOrWhiteSpace(preferredName)
                ? "drop"
                : Path.GetFileNameWithoutExtension(preferredName));

            if (string.IsNullOrWhiteSpace(baseName))
                baseName = "drop";

            var ext = NormalizeExtension(extensionWithDot);
            var candidate = Path.Combine(TempDir, baseName + ext);
            int counter = 1;
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(TempDir, $"{baseName}_{counter}{ext}");
                counter++;
            }

            return candidate;
        }
    }

    public static void CleanupFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best-effort cleanup.
            }
        }
    }

    public static void CleanupStaleTempFiles()
    {
        try
        {
            if (!Directory.Exists(TempDir)) return;
            foreach (var file in Directory.EnumerateFiles(TempDir))
            {
                try { File.Delete(file); } catch { /* in use or locked */ }
            }
        }
        catch
        {
            // ignore
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        if (cleaned.Length > 80) cleaned = cleaned[..80].Trim();
        return cleaned;
    }

    private static string NormalizeExtension(string ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return ".bin";
        ext = ext.Trim();
        if (!ext.StartsWith('.')) ext = "." + ext;
        // keep it safe
        ext = new string(ext.Where(ch => char.IsLetterOrDigit(ch) || ch == '.').ToArray());
        if (string.IsNullOrWhiteSpace(ext) || ext == ".") return ".bin";
        return ext.ToLowerInvariant();
    }
}
