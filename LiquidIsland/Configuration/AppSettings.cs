using System.Text.Json.Serialization;
using LiquidIsland.Models;

namespace LiquidIsland.Configuration;

public enum ThemePreference
{
    Auto,
    Light,
    Dark
}

public enum AnimationQuality
{
    High,
    Balanced,
    Reduced
}

public sealed class AppSettings
{
    // Appearance (Default: neutral frosted glass, subtle blue-white reflections)
    public ThemePreference Theme { get; set; } = ThemePreference.Auto;
    public double GlassOpacity { get; set; } = 0.78;
    public double BlurIntensity { get; set; } = 0.85;
    public double ReflectionIntensity { get; set; } = 0.72;
    public double RefractionStrength { get; set; } = 0.014;
    public string AccentColorHex { get; set; } = "#7AB8FF";
    public double CompactCornerRadius { get; set; } = 22.0;
    public double ExpandedCornerRadius { get; set; } = 28.0;
    public double AnimationIntensity { get; set; } = 1.0;

    // Window & Behaviour
    public string PreferredMonitorDeviceName { get; set; } = string.Empty;
    public double OffsetX { get; set; } = 0.0;
    public double OffsetY { get; set; } = 6.0;
    public double CompactWidth { get; set; } = 280.0;
    public double CompactHeight { get; set; } = 40.0;
    public double ExpandedWidth { get; set; } = 540.0;
    public double ExpandedHeight { get; set; } = 390.0;
    public bool AlwaysOnTop { get; set; } = true;
    public bool AutoCollapseOnOutsideClick { get; set; } = true;
    public bool AutoHideOnMaximizedWindow { get; set; } = false;
    public bool HoverPeekEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;

    // Global Hotkey (Default: Ctrl + Alt + Space)
    public uint HotkeyModifiers { get; set; } = 0x0002 | 0x0001; // MOD_CONTROL | MOD_ALT
    public uint HotkeyVirtualKey { get; set; } = 0x20; // VK_SPACE
    public string HotkeyDisplayText { get; set; } = "Ctrl + Alt + Space";

    // Compact Mode Widgets (priority-ordered, never show everything at once)
    public int MaxCompactWidgets { get; set; } = 3;
    public bool ShowCompactClock { get; set; } = true;
    public bool ShowCompactBattery { get; set; } = true;
    public bool ShowCompactMedia { get; set; } = true;
    public bool ShowCompactNotificationDot { get; set; } = true;
    public bool ShowCompactFocusTimer { get; set; } = true;
    public bool ShowCompactSystemTelemetry { get; set; } = false;

    // Enabled Expanded Modules
    public bool EnableLauncherModule { get; set; } = true;
    public bool EnableMediaModule { get; set; } = true;
    public bool EnableAudioDisplayModule { get; set; } = true;
    public bool EnableNotificationsModule { get; set; } = true;
    public bool EnableSystemMonitorModule { get; set; } = true;
    public bool EnableFocusTimerModule { get; set; } = true;
    public bool EnableClipboardModule { get; set; } = true;
    public bool EnableQuickNotesModule { get; set; } = true;
    public bool EnableQuickSettingsModule { get; set; } = true;

    // Module-specific preferences
    public bool ClipboardMonitoringEnabled { get; set; } = true;
    public int ClipboardMaxItems { get; set; } = 40;
    public bool PersistClipboardLocally { get; set; } = true;
    public bool IgnoreSensitiveClipboardContent { get; set; } = true;

    public int FocusWorkMinutes { get; set; } = 25;
    public int FocusShortBreakMinutes { get; set; } = 5;
    public int FocusLongBreakMinutes { get; set; } = 15;
    public bool FocusPlaySoundOnComplete { get; set; } = true;

    // Now-Playing Media Artwork
    public bool ShowArtworkInCompact { get; set; } = true;
    public bool ShowArtworkGlow { get; set; } = true;
    public double ArtworkCornerRadius { get; set; } = 16.0;
    public bool PreferVideoThumbnails { get; set; } = true;
    public int ArtworkCacheSize { get; set; } = 20;

    // Performance
    public int TelemetryRefreshIntervalMs { get; set; } = 2000;
    public bool ResourceSavingMode { get; set; } = false;
    public AnimationQuality AnimationQuality { get; set; } = AnimationQuality.High;

    [JsonIgnore]
    public static string DataDirectory =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LiquidIsland");
}
