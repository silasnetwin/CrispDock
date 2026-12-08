using System.Text.Json.Serialization;

namespace CrispDock.Settings;

public sealed class AppSettings
{
    public bool ShakeToOpenEnabled { get; set; } = true;

    /// <summary>
    /// 0 = very sensitive, 100 = very hard. Maps to required direction changes and movement threshold.
    /// Default 40.
    /// </summary>
    public int ShakeSensitivity { get; set; } = 40;

    public bool AutoCloseAfterDragOut { get; set; } = true;

    public bool HotkeyEnabled { get; set; } = true;

    /// <summary>Suppress global hotkey while a fullscreen app/game or presentation is active.</summary>
    public bool SuppressHotkeyInFullscreen { get; set; } = true;

    /// <summary>Modifier flags for RegisterHotKey (MOD_CONTROL, MOD_SHIFT, MOD_ALT, MOD_WIN).</summary>
    public uint HotkeyModifiers { get; set; } = 0x0002 | 0x0004; // MOD_CONTROL | MOD_SHIFT

    /// <summary>Virtual key code for RegisterHotKey.</summary>
    public uint HotkeyKey { get; set; } = 0x44; // D

    public string HotkeyDisplay { get; set; } = "Ctrl + Shift + D";

    public bool AutoStartEnabled { get; set; } = false;

    /// <summary>"Dark" or "Light"</summary>
    public string Theme { get; set; } = "Dark";

    /// <summary>Automatically check for updates on startup.</summary>
    public bool AutoUpdateEnabled { get; set; } = true;
}
