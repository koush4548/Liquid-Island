namespace LiquidIsland.Models;

public enum IslandMode
{
    Compact,
    EventPeek,
    Expanded
}

public enum IslandModuleType
{
    Launcher,
    Media,
    AudioDisplay,
    Notifications,
    SystemMonitor,
    FocusTimer,
    Clipboard,
    QuickNotes,
    QuickSettings,
    Settings
}

public sealed record MonitorInfo(
    IntPtr Handle,
    string DeviceName,
    string DisplayName,
    bool IsPrimary,
    double DpiScale,
    int BoundsLeftPx,
    int BoundsTopPx,
    int BoundsWidthPx,
    int BoundsHeightPx,
    int WorkTopPx);

public sealed record IslandEventBanner(
    string Title,
    string Subtitle,
    string Glyph,
    string AccentHex = "#7AB8FF",
    TimeSpan? Duration = null);
