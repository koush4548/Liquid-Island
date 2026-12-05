using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Configuration;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed class ModuleTabItem : ObservableObject
{
    public IslandModuleType Module { get; init; }
    public string Label { get; init; } = string.Empty;
    public string Glyph { get; init; } = string.Empty;
}

public sealed partial class IslandViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IMediaService _mediaService;
    private readonly IVolumeService _volumeService;
    private readonly INotificationService _notificationService;
    private readonly ISystemMonitorService _systemMonitorService;
    private readonly IFocusTimerService _focusTimerService;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _eventBannerTimer;

    private MediaPlaybackState _lastMediaState = MediaPlaybackState.Closed;
    private string _lastMediaTitle = string.Empty;

    public LauncherViewModel Launcher { get; }
    public MediaViewModel Media { get; }
    public AudioDisplayViewModel AudioDisplay { get; }
    public NotificationsViewModel Notifications { get; }
    public SystemMonitorViewModel SystemMonitor { get; }
    public FocusTimerViewModel FocusTimer { get; }
    public ClipboardViewModel Clipboard { get; }
    public QuickNotesViewModel QuickNotes { get; }
    public QuickSettingsViewModel QuickSettings { get; }
    public SettingsViewModel Settings { get; }

    public ObservableCollection<ModuleTabItem> EnabledTabs { get; } = new();

    [ObservableProperty] private IslandMode _mode = IslandMode.Compact;
    [ObservableProperty] private IslandModuleType _activeModule = IslandModuleType.Launcher;
    [ObservableProperty] private bool _isTemporarilyHidden;
    [ObservableProperty] private string _currentTimeText = DateTime.Now.ToString("HH:mm");
    [ObservableProperty] private string _batteryCompactText = string.Empty;
    [ObservableProperty] private bool _isCharging;
    [ObservableProperty] private string _telemetryCompactText = string.Empty;
    [ObservableProperty] private string _focusCompactText = string.Empty;
    [ObservableProperty] private bool _hasActiveFocusTimer;
    [ObservableProperty] private bool _hasUnreadNotifications;
    [ObservableProperty] private int _unreadNotificationCount;
    [ObservableProperty] private bool _hasActiveMedia;
    [ObservableProperty] private bool _isMediaPlaying;
    [ObservableProperty] private ImageSource? _compactMediaArtwork;
    [ObservableProperty] private string _compactMediaTitle = string.Empty;

    // Context-aware compact widget visibility (capped by MaxCompactWidgets)
    [ObservableProperty] private bool _showClockSlot = true;
    [ObservableProperty] private bool _showMediaSlot;
    [ObservableProperty] private bool _showFocusSlot;
    [ObservableProperty] private bool _showNotificationSlot;
    [ObservableProperty] private bool _showBatterySlot;
    [ObservableProperty] private bool _showTelemetrySlot;

    // Temporary Event Peek banner
    [ObservableProperty] private IslandEventBanner? _activeEventBanner;

    public event EventHandler<IslandMode>? ModeChanged;
    public event EventHandler? HideRequested;

    public IslandViewModel(
        ISettingsService settingsService,
        IMediaService mediaService,
        IVolumeService volumeService,
        INotificationService notificationService,
        ISystemMonitorService systemMonitorService,
        IFocusTimerService focusTimerService,
        LauncherViewModel launcher,
        MediaViewModel media,
        AudioDisplayViewModel audioDisplay,
        NotificationsViewModel notifications,
        SystemMonitorViewModel systemMonitor,
        FocusTimerViewModel focusTimer,
        ClipboardViewModel clipboard,
        QuickNotesViewModel quickNotes,
        QuickSettingsViewModel quickSettings,
        SettingsViewModel settings)
    {
        _settingsService = settingsService;
        _mediaService = mediaService;
        _volumeService = volumeService;
        _notificationService = notificationService;
        _systemMonitorService = systemMonitorService;
        _focusTimerService = focusTimerService;

        Launcher = launcher;
        Media = media;
        AudioDisplay = audioDisplay;
        Notifications = notifications;
        SystemMonitor = systemMonitor;
        FocusTimer = focusTimer;
        Clipboard = clipboard;
        QuickNotes = quickNotes;
        QuickSettings = quickSettings;
        Settings = settings;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _clockTimer.Tick += (_, _) => CurrentTimeText = DateTime.Now.ToString("HH:mm");
        _clockTimer.Start();

        _eventBannerTimer = new DispatcherTimer();
        _eventBannerTimer.Tick += OnEventBannerExpired;

        WireEvents();
        RebuildEnabledTabs();
        RecomputeCompactSlots();
    }

    private void WireEvents()
    {
        _settingsService.SettingsChanged += (_, _) => RunOnUi(() =>
        {
            RebuildEnabledTabs();
            RecomputeCompactSlots();
        });

        Media.CompactMediaVisibilityChanged += (_, _) => RunOnUi(RecomputeCompactSlots);

        _mediaService.ActiveSessionUpdated += (_, session) => RunOnUi(() =>
        {
            bool isLive = session is not null &&
                          session.PlaybackState is not MediaPlaybackState.Closed and not MediaPlaybackState.Stopped;
            HasActiveMedia = isLive;
            IsMediaPlaying = isLive && session!.PlaybackState == MediaPlaybackState.Playing;
            CompactMediaArtwork = isLive ? session!.Thumbnail : null;
            CompactMediaTitle = isLive ? (string.IsNullOrWhiteSpace(session!.Title) ? session.SourceAppName : session.Title) : string.Empty;

            if (isLive && session is not null)
            {
                string effectiveTitle = string.IsNullOrWhiteSpace(session.Title) ? session.SourceAppName : session.Title;
                bool stateFlipped = session.PlaybackState != _lastMediaState &&
                                    session.PlaybackState is MediaPlaybackState.Playing or MediaPlaybackState.Paused;
                bool trackChanged = !string.Equals(effectiveTitle, _lastMediaTitle, StringComparison.Ordinal) &&
                                    session.PlaybackState == MediaPlaybackState.Playing;

                if (stateFlipped || trackChanged)
                {
                    TriggerEventBanner(new IslandEventBanner(
                        Title: session.PlaybackState == MediaPlaybackState.Playing ? effectiveTitle : "Media Paused",
                        Subtitle: string.IsNullOrWhiteSpace(session.Artist) ? session.SourceAppName : session.Artist,
                        Glyph: session.PlaybackState == MediaPlaybackState.Playing ? "\uE768" : "\uE769"));
                }

                _lastMediaState = session.PlaybackState;
                _lastMediaTitle = effectiveTitle;
            }
            else
            {
                _lastMediaState = MediaPlaybackState.Closed;
                _lastMediaTitle = string.Empty;
            }

            RecomputeCompactSlots();
        });

        _volumeService.VolumeChanged += (_, args) => RunOnUi(() =>
        {
            if (args.IsExternalChange)
            {
                TriggerEventBanner(new IslandEventBanner(
                    Title: args.IsMuted ? "Audio Muted" : $"Volume {args.VolumePercent}%",
                    Subtitle: args.IsMuted ? "System output muted" : "Master output level",
                    Glyph: args.IsMuted ? "\uE74F" : "\uE767",
                    Duration: TimeSpan.FromSeconds(2.0)));
            }
        });

        _systemMonitorService.MetricsUpdated += (_, snap) => RunOnUi(() =>
        {
            BatteryCompactText = snap.HasBattery && snap.BatteryPercent.HasValue ? $"{snap.BatteryPercent}%" : string.Empty;
            IsCharging = snap.IsCharging;
            TelemetryCompactText = snap.GpuUsagePercent.HasValue
                ? $"CPU {snap.CpuUsagePercent:0}% · GPU {snap.GpuUsagePercent:0}%"
                : $"CPU {snap.CpuUsagePercent:0}% · RAM {snap.RamUsagePercent:0}%";
            RecomputeCompactSlots();
        });

        _systemMonitorService.PowerEventTriggered += (_, banner) => RunOnUi(() => TriggerEventBanner(banner));

        _notificationService.NotificationsUpdated += (_, _) => RunOnUi(() =>
        {
            UnreadNotificationCount = _notificationService.UnreadCount;
            HasUnreadNotifications = UnreadNotificationCount > 0;
            RecomputeCompactSlots();
        });

        _notificationService.NotificationReceived += (_, item) => RunOnUi(() =>
        {
            TriggerEventBanner(new IslandEventBanner(
                Title: item.Title,
                Subtitle: string.IsNullOrWhiteSpace(item.Body) ? item.AppName : item.Body,
                Glyph: "\uEA8F",
                Duration: TimeSpan.FromSeconds(3.5)));
        });

        _focusTimerService.StateChanged += (_, snap) => RunOnUi(() =>
        {
            HasActiveFocusTimer = snap.Phase != FocusPhase.Idle && (snap.IsRunning || snap.Remaining < snap.TotalDuration);
            FocusCompactText = $"{(int)snap.Remaining.TotalMinutes:00}:{snap.Remaining.Seconds:00}";
            RecomputeCompactSlots();
        });

        _focusTimerService.PhaseCompleted += (_, finishedPhase) => RunOnUi(() =>
        {
            string msg = finishedPhase == FocusPhase.Work ? "Focus session complete! Time for a break." : "Break finished — ready to focus.";
            _notificationService.PushAppNotification("Focus Timer", msg);
            TriggerEventBanner(new IslandEventBanner(
                Title: "Focus Timer Complete",
                Subtitle: msg,
                Glyph: "\uE916",
                AccentHex: "#6EE7B7",
                Duration: TimeSpan.FromSeconds(4.5)));
        });

        Launcher.AppLaunched += (_, appName) => RunOnUi(() =>
        {
            TriggerEventBanner(new IslandEventBanner(
                Title: $"Launching {appName}",
                Subtitle: "Started from Liquid Island",
                Glyph: "\uE8A7",
                Duration: TimeSpan.FromSeconds(2.2)));
        });
    }

    public async Task InitializeAsync()
    {
        await Task.WhenAll(
            Launcher.LoadAsync(),
            _mediaService.InitializeAsync(),
            _notificationService.InitializeAsync(),
            Clipboard.LoadAsync(),
            QuickNotes.LoadAsync(),
            QuickSettings.LoadAsync());

        _systemMonitorService.UpdateInterval(
            _settingsService.Current.TelemetryRefreshIntervalMs,
            _settingsService.Current.ResourceSavingMode);
        _systemMonitorService.Start();

        FocusTimer.SyncFromSettings();
    }

    /// <summary>
    /// Enforces a clean, priority-ordered compact pill that never crowds everything at once.
    /// Priority: Active Focus Timer -> Active Media -> Unread Dot -> Clock -> Battery -> Telemetry.
    /// </summary>
    private void RecomputeCompactSlots()
    {
        var s = _settingsService.Current;
        int budget = Math.Clamp(s.MaxCompactWidgets, 1, 5);
        int used = 0;

        bool clock = s.ShowCompactClock && used < budget;
        if (clock) used++;

        bool focus = s.ShowCompactFocusTimer && HasActiveFocusTimer && used < budget;
        if (focus) used++;

        bool media = s.ShowCompactMedia && s.ShowArtworkInCompact && Media.ShowCompactMediaIndicator && used < budget;
        if (media) used++;

        bool notif = s.ShowCompactNotificationDot && HasUnreadNotifications && used < budget;
        if (notif) used++;

        bool battery = s.ShowCompactBattery && !string.IsNullOrEmpty(BatteryCompactText) && used < budget;
        if (battery) used++;

        bool telemetry = s.ShowCompactSystemTelemetry && !string.IsNullOrEmpty(TelemetryCompactText) && used < budget;

        ShowFocusSlot = focus;
        ShowMediaSlot = media;
        ShowNotificationSlot = notif;
        ShowClockSlot = clock;
        ShowBatterySlot = battery;
        ShowTelemetrySlot = telemetry;
    }

    private void RebuildEnabledTabs()
    {
        var s = _settingsService.Current;
        EnabledTabs.Clear();

        if (s.EnableLauncherModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.Launcher, Label = "Apps", Glyph = "\uE71D" });
        if (s.EnableMediaModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.Media, Label = "Media", Glyph = "\uE8D6" });
        if (s.EnableAudioDisplayModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.AudioDisplay, Label = "Audio", Glyph = "\uE767" });
        if (s.EnableNotificationsModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.Notifications, Label = "Alerts", Glyph = "\uEA8F" });
        if (s.EnableSystemMonitorModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.SystemMonitor, Label = "System", Glyph = "\uE9D9" });
        if (s.EnableFocusTimerModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.FocusTimer, Label = "Focus", Glyph = "\uE916" });
        if (s.EnableClipboardModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.Clipboard, Label = "Clip", Glyph = "\uE77F" });
        if (s.EnableQuickNotesModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.QuickNotes, Label = "Notes", Glyph = "\uE70B" });
        if (s.EnableQuickSettingsModule) EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.QuickSettings, Label = "Quick", Glyph = "\uE90F" });

        EnabledTabs.Add(new ModuleTabItem { Module = IslandModuleType.Settings, Label = "Settings", Glyph = "\uE713" });

        if (!EnabledTabs.Any(t => t.Module == ActiveModule))
            ActiveModule = EnabledTabs[0].Module;
    }

    public void TriggerEventBanner(IslandEventBanner banner)
    {
        if (IsTemporarilyHidden || Mode == IslandMode.Expanded) return;

        ActiveEventBanner = banner;
        SetMode(IslandMode.EventPeek);
        _eventBannerTimer.Stop();
        _eventBannerTimer.Interval = banner.Duration ?? TimeSpan.FromSeconds(2.6);
        _eventBannerTimer.Start();
    }

    private void OnEventBannerExpired(object? sender, EventArgs e)
    {
        _eventBannerTimer.Stop();
        ActiveEventBanner = null;
        if (Mode == IslandMode.EventPeek)
            SetMode(IslandMode.Compact);
    }

    [RelayCommand]
    public void ToggleExpand()
    {
        if (Mode == IslandMode.Expanded)
            Collapse();
        else
            Expand(ActiveModule);
    }

    public void Expand(IslandModuleType module)
    {
        _eventBannerTimer.Stop();
        ActiveEventBanner = null;
        ActiveModule = module;
        SetMode(IslandMode.Expanded);

        if (module == IslandModuleType.Notifications)
            _notificationService.MarkAllRead();
        if (module == IslandModuleType.AudioDisplay)
            _ = AudioDisplay.RefreshBrightnessAsync();
    }

    [RelayCommand]
    public void Collapse()
    {
        _eventBannerTimer.Stop();
        ActiveEventBanner = null;
        SetMode(IslandMode.Compact);
    }

    [RelayCommand]
    public void SelectModule(IslandModuleType module)
    {
        ActiveModule = module;
        if (module == IslandModuleType.Notifications)
            _notificationService.MarkAllRead();
        if (module == IslandModuleType.AudioDisplay)
            _ = AudioDisplay.RefreshBrightnessAsync();
    }

    [RelayCommand]
    public void TemporaryHide()
    {
        Collapse();
        HideRequested?.Invoke(this, EventArgs.Empty);
    }

    private void SetMode(IslandMode mode)
    {
        if (Mode == mode) return;
        Mode = mode;
        ModeChanged?.Invoke(this, mode);
    }

    private static void RunOnUi(Action action)
    {
        var disp = Application.Current?.Dispatcher;
        if (disp is null || disp.CheckAccess()) action();
        else disp.BeginInvoke(action);
    }

    public void Dispose()
    {
        _clockTimer.Stop();
        _eventBannerTimer.Stop();
    }
}
