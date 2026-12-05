using System.Windows.Media;
using LiquidIsland.Configuration;
using LiquidIsland.Models;
using Windows.Storage.Streams;

namespace LiquidIsland.Services;

public interface ILogService
{
    void Info(string category, string message);
    void Warn(string category, string message);
    void Error(string category, string message, Exception? exception = null);
}

public interface ISettingsService
{
    AppSettings Current { get; }
    event EventHandler<AppSettings>? SettingsChanged;
    Task SaveAsync(CancellationToken cancellationToken = default);
    Task ResetDefaultsAsync(CancellationToken cancellationToken = default);
}

public interface ILauncherService
{
    Task<IReadOnlyList<LauncherAppItem>> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(IEnumerable<LauncherAppItem> items, CancellationToken ct = default);
    Task<IReadOnlyList<DiscoveredAppInfo>> DiscoverInstalledAppsAsync(CancellationToken ct = default);
    LauncherAppItem? CreateFromFilePath(string filePath);
    LaunchResult Launch(LauncherAppItem item, bool userConfirmedScriptHost = false);
    bool ValidateTarget(LauncherAppItem item);
}

public interface IArtworkService
{
    Task<ArtworkResult> ResolveArtworkAsync(
        string sourceAppUserModelId,
        string sourceAppName,
        string title,
        string artist,
        string albumTitle,
        MediaContentKind mediaKind,
        IRandomAccessStreamReference? thumbnailReference,
        bool preferVideoThumbnails,
        CancellationToken cancellationToken = default);

    ImageSource? ResolveSourceAppIcon(string sourceAppUserModelId, string sourceAppName);
    void UpdateCacheCapacity(int maxEntries);
    void ClearCache();
}

public interface IMediaService : IDisposable
{
    event EventHandler? SessionsChanged;
    event EventHandler<MediaSessionInfo?>? ActiveSessionUpdated;
    IReadOnlyList<MediaSessionInfo> Sessions { get; }
    MediaSessionInfo? ActiveSession { get; }
    Task InitializeAsync();
    void SelectSession(string sessionId);
    Task TogglePlayPauseAsync(string? sessionId = null);
    Task NextAsync(string? sessionId = null);
    Task PreviousAsync(string? sessionId = null);
}

public interface IVolumeService : IDisposable
{
    event EventHandler<(int VolumePercent, bool IsMuted, bool IsExternalChange)>? VolumeChanged;
    bool IsAvailable { get; }
    int VolumePercent { get; }
    bool IsMuted { get; }
    void SetVolume(int percent);
    void StepVolume(int deltaPercent);
    void ToggleMute();
}

public interface IBrightnessService
{
    Task<BrightnessInfo> GetBrightnessAsync(IntPtr monitorHandle, CancellationToken ct = default);
    Task<BrightnessInfo> SetBrightnessAsync(IntPtr monitorHandle, int percent, CancellationToken ct = default);
}

public interface INotificationService : IDisposable
{
    event EventHandler? NotificationsUpdated;
    event EventHandler<NotificationItem>? NotificationReceived;
    string AccessStatusMessage { get; }
    bool IsNativeAccessGranted { get; }
    IReadOnlyList<NotificationItem> Notifications { get; }
    int UnreadCount { get; }
    Task InitializeAsync();
    Task RequestNativePermissionAsync();
    Task RefreshNativeAsync();
    void PushAppNotification(string title, string body, string appName = "Liquid Island");
    void MarkAllRead();
    void Remove(string id);
    void ClearAll();
}

public interface ISystemMonitorService : IDisposable
{
    event EventHandler<SystemMetricsSnapshot>? MetricsUpdated;
    event EventHandler<IslandEventBanner>? PowerEventTriggered;
    SystemMetricsSnapshot? Latest { get; }
    void Start();
    void Stop();
    void UpdateInterval(int intervalMs, bool resourceSaving);
    void SetLowPowerMode(bool lowPower);
    void ResetBaselines();
}

public interface IFocusTimerService : IDisposable
{
    event EventHandler<FocusTimerSnapshot>? StateChanged;
    event EventHandler<FocusPhase>? PhaseCompleted;
    FocusTimerSnapshot Current { get; }
    void Configure(int workMinutes, int shortBreakMinutes, int longBreakMinutes, bool playSound);
    void StartOrResume();
    void Pause();
    void Reset();
    void SkipPhase();
}

public interface IClipboardService : IDisposable
{
    event EventHandler? HistoryChanged;
    IReadOnlyList<ClipboardEntry> Entries { get; }
    void AttachWindow(IntPtr hwnd);
    void DetachWindow();
    void ApplySettings(bool monitoringEnabled, int maxItems, bool persistLocally, bool ignoreSensitive);
    Task LoadAsync();
    bool CopyToClipboard(ClipboardEntry entry);
    void TogglePin(Guid id);
    void Remove(Guid id);
    void ClearUnpinned();
    void ClearAll();
}

public interface INotesService
{
    Task<IReadOnlyList<QuickNoteItem>> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(IEnumerable<QuickNoteItem> notes, CancellationToken ct = default);
    void SaveBlocking(IEnumerable<QuickNoteItem> notes);
}

public interface IQuickSettingsService
{
    Task<IReadOnlyList<QuickSettingAction>> LoadAsync(CancellationToken ct = default);
    Task SaveCustomAsync(IEnumerable<QuickSettingAction> allActions, CancellationToken ct = default);
    (bool Success, string Message) Execute(QuickSettingAction action);
}

public interface IThemeService : IDisposable
{
    event EventHandler<bool>? EffectiveThemeChanged;
    bool IsDarkTheme { get; }
    void ApplyTheme(AppSettings settings);
}

public interface ITrayIconService : IDisposable
{
    event EventHandler? ToggleExpandRequested;
    event EventHandler? ToggleVisibilityRequested;
    event EventHandler? OpenSettingsRequested;
    event EventHandler? ExitRequested;
    void Initialize();
    void RecreateIcon();
    void UpdateVisibilityMenuText(bool isVisible);
}

public interface IStartupService
{
    bool IsEnabled();
    bool SetEnabled(bool enabled);
}

public interface ISingleInstanceService : IDisposable
{
    event EventHandler? SecondInstanceActivated;
    bool AcquirePrimaryInstance();
    void NotifyPrimaryInstanceAndExit();
}
