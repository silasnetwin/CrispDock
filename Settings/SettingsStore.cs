using System.Text.Json;

namespace CrispDock.Settings;

public static class SettingsStore
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CrispDock");

    private static readonly string FilePath = Path.Combine(Dir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings != null)
                {
                    settings.ShakeSensitivity = Math.Clamp(settings.ShakeSensitivity, 0, 100);
                    if (string.IsNullOrWhiteSpace(settings.HotkeyDisplay))
                        settings.HotkeyDisplay = "Ctrl + Shift + D";
                    if (settings.HotkeyKey > 0xFF)
                        settings.HotkeyKey = 0x44; // D
                    if (string.Equals(settings.Theme, "Light", StringComparison.OrdinalIgnoreCase))
                        settings.Theme = "Light";
                    else if (string.Equals(settings.Theme, "System", StringComparison.OrdinalIgnoreCase))
                        settings.Theme = "System";
                    else
                        settings.Theme = "Dark";
                    return settings;
                }
            }
        }
        catch
        {
            // Corrupt settings -> fall back to defaults.
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Dir);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(FilePath, json);
    }
}
