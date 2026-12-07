namespace CrispDock.Core;

public sealed class ShelfItem : IDisposable
{
    public string FullPath { get; init; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string OriginalName { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public bool IsTemporary { get; init; }
    public Bitmap? IconBitmap { get; set; }

    /// <summary>Optional temp/export path with custom/anonymized name used for drag-out.</summary>
    public string? ExportPath { get; set; }

    public string EffectivePath => !string.IsNullOrWhiteSpace(ExportPath) && (File.Exists(ExportPath) || Directory.Exists(ExportPath))
        ? ExportPath!
        : FullPath;

    public bool HasCustomName => !string.IsNullOrWhiteSpace(OriginalName)
        && !string.Equals(DisplayName, OriginalName, StringComparison.Ordinal);

    public string SizeLabel => FormatSize(SizeBytes);

    public static string FormatSize(long bytes)
    {
        if (bytes < 0) return "";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} {units[unit]}" : $"{value:0.#} {units[unit]}";
    }

    public void Dispose()
    {
        var bmp = IconBitmap;
        IconBitmap = null;
        bmp?.Dispose();
    }
}
