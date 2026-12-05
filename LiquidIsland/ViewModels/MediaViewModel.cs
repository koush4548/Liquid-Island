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

public sealed partial class MediaViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan CompactPausedGracePeriod = TimeSpan.FromMinutes(5);

    private readonly IMediaService _mediaService;
    private readonly ISettingsService _settingsService;
    private readonly DispatcherTimer _pausedExpiryTimer;
    private bool _disposed;

    public ObservableCollection<MediaSessionViewModel> Sessions { get; } = new();

    [ObservableProperty] private MediaSessionViewModel? _activeSession;
    [ObservableProperty] private bool _hasSession;
    [ObservableProperty] private bool _hasMultipleSessions;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private bool _showCompactMediaIndicator;

    // Visual & Settings-driven artwork properties
    [ObservableProperty] private Color _ambientGlowColor = Color.FromRgb(122, 184, 255);
    [ObservableProperty] private bool _showArtworkGlow = true;
    [ObservableProperty] private bool _showArtworkInCompact = true;
    [ObservableProperty] private double _artworkCornerRadius = 16.0;
    [ObservableProperty] private bool _enableArtworkAnimations = true;
    [ObservableProperty] private double _animationDurationScale = 1.0;

    public event EventHandler? CompactMediaVisibilityChanged;

    public MediaViewModel(IMediaService mediaService, ISettingsService settingsService)
    {
        _mediaService = mediaService;
        _settingsService = settingsService;

        _pausedExpiryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _pausedExpiryTimer.Tick += (_, _) => UpdateCompactVisibility();

        ApplySettings(_settingsService.Current);

        _settingsService.SettingsChanged += OnSettingsChanged;
        _mediaService.SessionsChanged += OnMediaServiceUpdated;
        _mediaService.ActiveSessionUpdated += OnMediaServiceUpdated;
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        RunOnUi(() =>
        {
            ApplySettings(settings);
            RefreshAmbientGlow();
            UpdateCompactVisibility();
        });
    }

    private void OnMediaServiceUpdated(object? sender, object? args)
    {
        RunOnUi(SyncFromService);
    }

    private void ApplySettings(AppSettings s)
    {
        ShowArtworkInCompact = s.ShowArtworkInCompact;
        ArtworkCornerRadius = Math.Clamp(s.ArtworkCornerRadius, 4.0, 28.0);
        EnableArtworkAnimations = !s.ResourceSavingMode &&
                                  s.AnimationQuality != AnimationQuality.Reduced &&
                                  s.AnimationIntensity > 0.05;
        AnimationDurationScale = s.AnimationIntensity > 0.05
            ? Math.Clamp(1.0 / s.AnimationIntensity, 0.55, 1.8)
            : 0.0;
        ShowArtworkGlow = s.ShowArtworkGlow && HasSession && !s.ResourceSavingMode;
    }

    private void SyncFromService()
    {
        if (_disposed) return;

        var snapshots = _mediaService.Sessions;
        var activeInfo = _mediaService.ActiveSession;
        string? activeId = activeInfo?.SessionId;

        // Reconcile existing SessionViewModels in-place so UI & crossfade animations stay smooth
        var existingById = Sessions.ToDictionary(vm => vm.SessionId, StringComparer.OrdinalIgnoreCase);
        var aliveIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < snapshots.Count; i++)
        {
            var info = snapshots[i];
            aliveIds.Add(info.SessionId);
            bool isSelected = string.Equals(info.SessionId, activeId, StringComparison.OrdinalIgnoreCase);

            if (existingById.TryGetValue(info.SessionId, out var vm))
            {
                vm.UpdateFrom(info, isSelected);
                int currentIdx = Sessions.IndexOf(vm);
                if (currentIdx >= 0 && currentIdx != i)
                    Sessions.Move(currentIdx, i);
            }
            else
            {
                Sessions.Insert(i, new MediaSessionViewModel(info, isSelected));
            }
        }

        for (int i = Sessions.Count - 1; i >= 0; i--)
        {
            if (!aliveIds.Contains(Sessions[i].SessionId))
                Sessions.RemoveAt(i);
        }

        ActiveSession = activeId is not null
            ? Sessions.FirstOrDefault(vm => string.Equals(vm.SessionId, activeId, StringComparison.OrdinalIgnoreCase))
            : null;

        bool isLiveSession = ActiveSession is not null &&
                             ActiveSession.PlaybackState is not MediaPlaybackState.Closed and not MediaPlaybackState.Stopped;

        HasSession = isLiveSession;
        HasMultipleSessions = Sessions.Count > 1;
        IsPlaying = isLiveSession && ActiveSession!.IsPlaying;
        IsPaused = isLiveSession && ActiveSession!.IsPaused;

        if (!isLiveSession && ActiveSession is not null)
            ActiveSession = null;

        ShowArtworkGlow = _settingsService.Current.ShowArtworkGlow && HasSession && !_settingsService.Current.ResourceSavingMode;
        RefreshAmbientGlow();
        UpdateCompactVisibility();
    }

    private void RefreshAmbientGlow()
    {
        Color fallback = ParseAccentColor(_settingsService.Current.AccentColorHex);
        AmbientGlowColor = ActiveSession?.DominantColor ?? fallback;
    }

    private void UpdateCompactVisibility()
    {
        bool shouldShow = false;
        if (HasSession && ActiveSession is not null && ShowArtworkInCompact)
        {
            if (ActiveSession.IsPlaying)
            {
                shouldShow = true;
                _pausedExpiryTimer.Stop();
            }
            else if (ActiveSession.IsPaused)
            {
                DateTimeOffset reference = ActiveSession.LastPausedUtc > DateTimeOffset.MinValue
                    ? ActiveSession.LastPausedUtc
                    : DateTimeOffset.UtcNow;

                bool pausedRecently = (DateTimeOffset.UtcNow - reference) <= CompactPausedGracePeriod;
                shouldShow = pausedRecently;

                if (pausedRecently && !_pausedExpiryTimer.IsEnabled)
                    _pausedExpiryTimer.Start();
                else if (!pausedRecently)
                    _pausedExpiryTimer.Stop();
            }
            else
            {
                _pausedExpiryTimer.Stop();
            }
        }
        else
        {
            _pausedExpiryTimer.Stop();
        }

        if (ShowCompactMediaIndicator != shouldShow)
        {
            ShowCompactMediaIndicator = shouldShow;
            CompactMediaVisibilityChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static Color ParseAccentColor(string hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return Color.FromRgb(122, 184, 255);
        }
    }

    [RelayCommand]
    private void SelectSession(MediaSessionViewModel? session)
    {
        if (session is null) return;
        _mediaService.SelectSession(session.SessionId);
    }

    [RelayCommand]
    private Task TogglePlayPauseAsync() => _mediaService.TogglePlayPauseAsync(ActiveSession?.SessionId);

    [RelayCommand]
    private Task NextAsync() => _mediaService.NextAsync(ActiveSession?.SessionId);

    [RelayCommand]
    private Task PreviousAsync() => _mediaService.PreviousAsync(ActiveSession?.SessionId);

    private static void RunOnUi(Action action)
    {
        var disp = Application.Current?.Dispatcher;
        if (disp is null || disp.CheckAccess()) action();
        else disp.BeginInvoke(action);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pausedExpiryTimer.Stop();
        _settingsService.SettingsChanged -= OnSettingsChanged;
        _mediaService.SessionsChanged -= OnMediaServiceUpdated;
        _mediaService.ActiveSessionUpdated -= OnMediaServiceUpdated;
    }
}
