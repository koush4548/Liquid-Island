using System.Windows;
using LiquidIsland.Helpers;
using LiquidIsland.Models;
using Windows.Foundation;
using Windows.Media.Control;

namespace LiquidIsland.Services;

/// <summary>
/// Tracks ALL real Windows GlobalSystemMediaTransportControls (GSMTC) sessions with:
/// - Per-session event subscriptions cleanly unsubscribed &amp; disposed on session removal
/// - Debounced track-change metadata updates (no reload on playback position/timeline ticks)
/// - Finite thumbnail retry back-off (300ms, 800ms, 2s) for late browser/YouTube artwork
/// - Stale-result cancellation guards and most-recently-playing primary session selection
/// </summary>
public sealed class MediaService : IMediaService
{
    private static readonly int[] ThumbnailRetryDelaysMs = [300, 800, 2000];
    private const int TrackChangeDebounceMs = 120;

    private readonly IArtworkService _artworkService;
    private readonly ISettingsService _settingsService;
    private readonly ILogService _log;

    private readonly object _stateLock = new();
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly Dictionary<string, TrackedSession> _tracked = new(StringComparer.OrdinalIgnoreCase);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private string? _selectedSessionId;
    private bool _userPinnedSelection;
    private bool _preferVideoThumbnails;
    private bool _disposed;

    public event EventHandler? SessionsChanged;
    public event EventHandler<MediaSessionInfo?>? ActiveSessionUpdated;

    public IReadOnlyList<MediaSessionInfo> Sessions
    {
        get
        {
            lock (_stateLock)
            {
                return _tracked.Values
                    .Select(t => t.Info)
                    .OrderByDescending(s => s.PlaybackState == MediaPlaybackState.Playing)
                    .ThenByDescending(s => s.LastPlayedUtc)
                    .ThenBy(s => s.SourceAppName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
    }

    public MediaSessionInfo? ActiveSession
    {
        get
        {
            lock (_stateLock)
            {
                return ResolvePrimarySessionLocked()?.Info;
            }
        }
    }

    public MediaService(
        IArtworkService artworkService,
        ISettingsService settingsService,
        ILogService log)
    {
        _artworkService = artworkService;
        _settingsService = settingsService;
        _log = log;
        _preferVideoThumbnails = settingsService.Current.PreferVideoThumbnails;
        _settingsService.SettingsChanged += OnSettingsChanged;
    }

    public async Task InitializeAsync()
    {
        if (_disposed) return;

        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.SessionsChanged += OnManagerSessionsChanged;
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            await SyncSessionsListAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Warn("Media", $"GSMTC initialization unavailable: {ex.Message}");
        }
    }

    private void OnSettingsChanged(object? sender, Configuration.AppSettings updated)
    {
        if (_disposed) return;

        bool prefChanged = updated.PreferVideoThumbnails != _preferVideoThumbnails;
        _preferVideoThumbnails = updated.PreferVideoThumbnails;

        if (prefChanged)
        {
            List<TrackedSession> snapshot;
            lock (_stateLock)
                snapshot = _tracked.Values.ToList();

            foreach (var tracked in snapshot)
                _ = RefreshMetadataAndArtworkAsync(tracked, forceArtworkReload: true);
        }
    }

    private void OnManagerSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args)
    {
        _ = SyncSessionsListAsync();
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        if (_disposed) return;

        try
        {
            var current = sender.GetCurrentSession();
            if (current is not null)
            {
                lock (_stateLock)
                {
                    var match = _tracked.Values.FirstOrDefault(t => ReferenceEquals(t.NativeSession, current))
                                ?? _tracked.Values.FirstOrDefault(t =>
                                    string.Equals(t.SourceAppUserModelId, current.SourceAppUserModelId, StringComparison.OrdinalIgnoreCase));

                    if (match is not null && !_userPinnedSelection)
                    {
                        _selectedSessionId = match.SessionId;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warn("Media", $"CurrentSessionChanged handling error: {ex.Message}");
        }

        _ = SyncSessionsListAsync();
    }

    public void SelectSession(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return;

        lock (_stateLock)
        {
            if (!_tracked.ContainsKey(sessionId)) return;
            _selectedSessionId = sessionId;
            _userPinnedSelection = true;
        }

        RaiseStateChanged(sessionsListChanged: false);
    }

    public async Task TogglePlayPauseAsync(string? sessionId = null)
    {
        var native = GetNativeSession(sessionId);
        if (native is null) return;
        try { await native.TryTogglePlayPauseAsync(); }
        catch (Exception ex) { _log.Warn("Media", $"TryTogglePlayPauseAsync failed: {ex.Message}"); }
    }

    public async Task NextAsync(string? sessionId = null)
    {
        var native = GetNativeSession(sessionId);
        if (native is null) return;
        try { await native.TrySkipNextAsync(); }
        catch (Exception ex) { _log.Warn("Media", $"TrySkipNextAsync failed: {ex.Message}"); }
    }

    public async Task PreviousAsync(string? sessionId = null)
    {
        var native = GetNativeSession(sessionId);
        if (native is null) return;
        try { await native.TrySkipPreviousAsync(); }
        catch (Exception ex) { _log.Warn("Media", $"TrySkipPreviousAsync failed: {ex.Message}"); }
    }

    private GlobalSystemMediaTransportControlsSession? GetNativeSession(string? sessionId)
    {
        lock (_stateLock)
        {
            if (!string.IsNullOrWhiteSpace(sessionId) && _tracked.TryGetValue(sessionId, out var explicitSession))
                return explicitSession.NativeSession;

            return ResolvePrimarySessionLocked()?.NativeSession;
        }
    }

    private async Task SyncSessionsListAsync()
    {
        if (_disposed || _manager is null) return;

        await _syncLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var nativeList = _manager.GetSessions();
            var newlyAdded = new List<TrackedSession>();
            var removed = new List<TrackedSession>();

            lock (_stateLock)
            {
                // Identify active native sessions still alive
                var aliveKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var usedAumidCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                foreach (var native in nativeList)
                {
                    var existing = _tracked.Values.FirstOrDefault(t => ReferenceEquals(t.NativeSession, native));
                    if (existing is not null)
                    {
                        aliveKeys.Add(existing.SessionId);
                        continue;
                    }

                    string aumid = native.SourceAppUserModelId ?? string.Empty;
                    usedAumidCounts.TryGetValue(aumid, out int count);
                    usedAumidCounts[aumid] = count + 1;

                    string sessionId = _tracked.ContainsKey(aumid) || count > 0
                        ? $"{aumid}#{Guid.NewGuid():N}"
                        : (string.IsNullOrWhiteSpace(aumid) ? $"unknown#{Guid.NewGuid():N}" : aumid);

                    var tracked = CreateTrackedSession(sessionId, native);
                    _tracked[sessionId] = tracked;
                    aliveKeys.Add(sessionId);
                    newlyAdded.Add(tracked);
                }

                foreach (string existingId in _tracked.Keys.ToList())
                {
                    if (!aliveKeys.Contains(existingId))
                    {
                        removed.Add(_tracked[existingId]);
                        _tracked.Remove(existingId);
                    }
                }

                if (_selectedSessionId is not null && !_tracked.ContainsKey(_selectedSessionId))
                {
                    _selectedSessionId = null;
                    _userPinnedSelection = false;
                }
            }

            foreach (var old in removed)
                old.Dispose();

            foreach (var added in newlyAdded)
            {
                ReadPlaybackAndTimelineInto(added);
                _ = RefreshMetadataAndArtworkAsync(added, forceArtworkReload: true);
            }

            RaiseStateChanged(sessionsListChanged: true);
        }
        catch (Exception ex)
        {
            _log.Error("Media", "Failed syncing GSMTC session list", ex);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private TrackedSession CreateTrackedSession(
        string sessionId,
        GlobalSystemMediaTransportControlsSession native)
    {
        string aumid = native.SourceAppUserModelId ?? string.Empty;
        string appName = MediaArtworkHelper.FormatAppName(aumid);
        var initialIcon = _artworkService.ResolveSourceAppIcon(aumid, appName);

        var tracked = new TrackedSession(sessionId, aumid, appName, native)
        {
            Info = new MediaSessionInfo
            {
                SessionId = sessionId,
                SourceAppUserModelId = aumid,
                SourceAppName = appName,
                SourceAppIcon = initialIcon,
                PlaybackState = MediaPlaybackState.Opened
            }
        };

        tracked.MediaPropsHandler = (s, _) => ScheduleDebouncedMetadataRefresh(tracked);
        tracked.PlaybackHandler = (s, _) => HandlePlaybackInfoChanged(tracked);
        tracked.TimelineHandler = (s, _) => HandleTimelinePropertiesChanged(tracked);

        native.MediaPropertiesChanged += tracked.MediaPropsHandler;
        native.PlaybackInfoChanged += tracked.PlaybackHandler;
        native.TimelinePropertiesChanged += tracked.TimelineHandler;

        return tracked;
    }

    private void ScheduleDebouncedMetadataRefresh(TrackedSession tracked)
    {
        if (_disposed || tracked.IsDisposed) return;

        CancellationToken token = tracked.ResetDebounceToken();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TrackChangeDebounceMs, token).ConfigureAwait(false);
                if (!token.IsCancellationRequested && !_disposed && !tracked.IsDisposed)
                {
                    await RefreshMetadataAndArtworkAsync(tracked, forceArtworkReload: false).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Debounced by rapid track skip
            }
            catch (Exception ex)
            {
                _log.Error("Media", $"Debounced metadata refresh error for '{tracked.SourceAppName}'", ex);
            }
        }, token);
    }

    private void HandlePlaybackInfoChanged(TrackedSession tracked)
    {
        if (_disposed || tracked.IsDisposed) return;

        bool becamePlaying;
        bool stateChanged;

        lock (_stateLock)
        {
            if (!_tracked.ContainsKey(tracked.SessionId)) return;

            var prevState = tracked.Info.PlaybackState;
            ReadPlaybackAndTimelineInto(tracked);
            var nextState = tracked.Info.PlaybackState;

            stateChanged = prevState != nextState;
            becamePlaying = nextState == MediaPlaybackState.Playing && prevState != MediaPlaybackState.Playing;

            // Most recently playing session automatically becomes primary
            if (becamePlaying)
            {
                _selectedSessionId = tracked.SessionId;
                _userPinnedSelection = false;
            }
            else if (nextState is MediaPlaybackState.Closed or MediaPlaybackState.Stopped &&
                     string.Equals(_selectedSessionId, tracked.SessionId, StringComparison.OrdinalIgnoreCase))
            {
                _userPinnedSelection = false;
            }
        }

        // If playback started on a session whose metadata hasn't been loaded yet, refresh metadata once
        if (becamePlaying && string.IsNullOrWhiteSpace(tracked.Info.MetadataKey))
            _ = RefreshMetadataAndArtworkAsync(tracked, forceArtworkReload: false);

        RaiseStateChanged(sessionsListChanged: stateChanged);
    }

    /// <summary>
    /// Handles playback position / duration ticks ONLY — never reloads or touches artwork.
    /// </summary>
    private void HandleTimelinePropertiesChanged(TrackedSession tracked)
    {
        if (_disposed || tracked.IsDisposed) return;

        bool isActive;
        lock (_stateLock)
        {
            if (!_tracked.ContainsKey(tracked.SessionId)) return;

            try
            {
                var timeline = tracked.NativeSession.GetTimelineProperties();
                bool hasTimeline = timeline is not null && timeline.EndTime > TimeSpan.Zero;
                TimeSpan position = hasTimeline ? timeline!.Position : TimeSpan.Zero;
                TimeSpan duration = hasTimeline ? timeline!.EndTime : TimeSpan.Zero;

                tracked.Info = CloneWithTimeline(tracked.Info, position, duration, hasTimeline);
            }
            catch (Exception ex)
            {
                _log.Warn("Media", $"Timeline read error for '{tracked.SourceAppName}': {ex.Message}");
                return;
            }

            isActive = string.Equals(ResolvePrimarySessionLocked()?.SessionId, tracked.SessionId, StringComparison.OrdinalIgnoreCase);
        }

        if (isActive)
            RaiseStateChanged(sessionsListChanged: false);
    }

    private void ReadPlaybackAndTimelineInto(TrackedSession tracked)
    {
        try
        {
            var playback = tracked.NativeSession.GetPlaybackInfo();
            var timeline = tracked.NativeSession.GetTimelineProperties();

            var state = MapPlaybackState(playback?.PlaybackStatus);
            var controls = playback?.Controls;
            bool hasTimeline = timeline is not null && timeline.EndTime > TimeSpan.Zero;

            DateTimeOffset now = DateTimeOffset.UtcNow;
            DateTimeOffset lastPlayed = state == MediaPlaybackState.Playing ? now : tracked.Info.LastPlayedUtc;
            DateTimeOffset lastPaused = state == MediaPlaybackState.Paused ? now : tracked.Info.LastPausedUtc;

            var kind = MediaArtworkHelper.DetectMediaKind(tracked.SourceAppUserModelId, playback?.PlaybackType);

            tracked.Info = new MediaSessionInfo
            {
                SessionId = tracked.SessionId,
                SourceAppUserModelId = tracked.SourceAppUserModelId,
                SourceAppName = tracked.SourceAppName,
                MediaKind = kind,
                Title = tracked.Info.Title,
                Artist = tracked.Info.Artist,
                AlbumTitle = tracked.Info.AlbumTitle,
                PlaybackState = state,
                CanPlay = controls?.IsPlayEnabled ?? false,
                CanPause = controls?.IsPauseEnabled ?? false,
                CanSkipNext = controls?.IsNextEnabled ?? false,
                CanSkipPrevious = controls?.IsPreviousEnabled ?? false,
                Position = hasTimeline ? timeline!.Position : TimeSpan.Zero,
                Duration = hasTimeline ? timeline!.EndTime : TimeSpan.Zero,
                HasTimeline = hasTimeline,
                LastPlayedUtc = lastPlayed,
                LastPausedUtc = lastPaused,
                MetadataKey = tracked.Info.MetadataKey,
                Thumbnail = tracked.Info.Thumbnail,
                ArtworkSourceKind = tracked.Info.ArtworkSourceKind,
                SourceAppIcon = tracked.Info.SourceAppIcon,
                ShowSourceAppBadge = tracked.Info.ShowSourceAppBadge,
                DominantColor = tracked.Info.DominantColor
            };
        }
        catch (Exception ex)
        {
            _log.Warn("Media", $"Playback info read failed for '{tracked.SourceAppName}': {ex.Message}");
        }
    }

    private async Task RefreshMetadataAndArtworkAsync(TrackedSession tracked, bool forceArtworkReload)
    {
        if (_disposed || tracked.IsDisposed) return;

        GlobalSystemMediaTransportControlsSessionMediaProperties? props;
        try
        {
            props = await tracked.NativeSession.TryGetMediaPropertiesAsync();
        }
        catch (Exception ex)
        {
            _log.Warn("Media", $"TryGetMediaPropertiesAsync failed for '{tracked.SourceAppName}': {ex.Message}");
            return;
        }

        if (_disposed || tracked.IsDisposed) return;

        string title = props?.Title?.Trim() ?? string.Empty;
        string artist = props?.Artist?.Trim() ?? string.Empty;
        string album = props?.AlbumTitle?.Trim() ?? string.Empty;
        string metadataKey = $"{tracked.SourceAppUserModelId}|{title}|{artist}|{album}";

        bool metadataChanged;
        MediaContentKind mediaKind;

        lock (_stateLock)
        {
            if (!_tracked.ContainsKey(tracked.SessionId)) return;

            metadataChanged = !string.Equals(tracked.Info.MetadataKey, metadataKey, StringComparison.Ordinal);
            var playback = SafeGetPlaybackInfo(tracked.NativeSession);
            mediaKind = MediaArtworkHelper.DetectMediaKind(tracked.SourceAppUserModelId, playback?.PlaybackType);

            tracked.Info = new MediaSessionInfo
            {
                SessionId = tracked.Info.SessionId,
                SourceAppUserModelId = tracked.Info.SourceAppUserModelId,
                SourceAppName = tracked.Info.SourceAppName,
                MediaKind = mediaKind,
                Title = title,
                Artist = artist,
                AlbumTitle = album,
                PlaybackState = tracked.Info.PlaybackState,
                CanPlay = tracked.Info.CanPlay,
                CanPause = tracked.Info.CanPause,
                CanSkipNext = tracked.Info.CanSkipNext,
                CanSkipPrevious = tracked.Info.CanSkipPrevious,
                Position = tracked.Info.Position,
                Duration = tracked.Info.Duration,
                HasTimeline = tracked.Info.HasTimeline,
                LastPlayedUtc = tracked.Info.LastPlayedUtc,
                LastPausedUtc = tracked.Info.LastPausedUtc,
                MetadataKey = metadataKey,
                Thumbnail = tracked.Info.Thumbnail,
                ArtworkSourceKind = tracked.Info.ArtworkSourceKind,
                SourceAppIcon = tracked.Info.SourceAppIcon,
                ShowSourceAppBadge = tracked.Info.ShowSourceAppBadge,
                DominantColor = tracked.Info.DominantColor
            };
        }

        RaiseStateChanged(sessionsListChanged: true);

        bool needsArtwork = forceArtworkReload ||
                            metadataChanged ||
                            tracked.Info.Thumbnail is null ||
                            (props?.Thumbnail is not null && tracked.Info.ArtworkSourceKind != ArtworkSourceKind.SessionThumbnail);

        if (!needsArtwork)
            return;

        // Cancel any stale artwork decode / retry loop for the previous track
        CancellationToken artworkCt = tracked.ResetArtworkToken();

        try
        {
            await ResolveWithFiniteRetryAsync(
                tracked,
                expectedMetadataKey: metadataKey,
                title,
                artist,
                album,
                mediaKind,
                initialThumbRef: props?.Thumbnail,
                artworkCt).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected when track changes rapidly or session closes
        }
        catch (Exception ex)
        {
            _log.Error("Artwork", $"Unexpected artwork pipeline error for '{tracked.SourceAppName}'", ex);
        }
    }

    /// <summary>
    /// Resolves artwork immediately (showing fallback without flicker if thumbnail is null),
    /// then retries late-arriving browser/YouTube thumbnails with short back-off (300ms, 800ms, 2s) and stops.
    /// </summary>
    private async Task ResolveWithFiniteRetryAsync(
        TrackedSession tracked,
        string expectedMetadataKey,
        string title,
        string artist,
        string album,
        MediaContentKind mediaKind,
        Windows.Storage.Streams.IRandomAccessStreamReference? initialThumbRef,
        CancellationToken ct)
    {
        bool preferVideo = _preferVideoThumbnails;

        var firstResult = await _artworkService.ResolveArtworkAsync(
            tracked.SourceAppUserModelId,
            tracked.SourceAppName,
            title,
            artist,
            album,
            mediaKind,
            initialThumbRef,
            preferVideo,
            ct).ConfigureAwait(false);

        // Stale-result guard: discard if track changed or session closed while decoding
        if (!TryApplyArtworkIfCurrent(tracked, expectedMetadataKey, firstResult, ct))
            return;

        // Stop immediately if we got a real session thumbnail or user disabled video thumbnails for this media kind
        if (firstResult.IsFromSessionThumbnail || (!preferVideo && mediaKind != MediaContentKind.Audio))
            return;

        // Finite back-off retry for late-arriving thumbnails (browsers/YouTube/podcasts)
        foreach (int delayMs in ThumbnailRetryDelaysMs)
        {
            await Task.Delay(delayMs, ct).ConfigureAwait(false);
            if (_disposed || tracked.IsDisposed || ct.IsCancellationRequested)
                return;

            GlobalSystemMediaTransportControlsSessionMediaProperties? retryProps;
            try
            {
                retryProps = await tracked.NativeSession.TryGetMediaPropertiesAsync();
            }
            catch (Exception ex)
            {
                _log.Warn("Artwork", $"Retry metadata read failed for '{tracked.SourceAppName}': {ex.Message}");
                return;
            }

            if (ct.IsCancellationRequested)
                return;

            string currentKey = $"{tracked.SourceAppUserModelId}|{retryProps?.Title?.Trim() ?? string.Empty}|{retryProps?.Artist?.Trim() ?? string.Empty}|{retryProps?.AlbumTitle?.Trim() ?? string.Empty}";
            if (!string.Equals(currentKey, expectedMetadataKey, StringComparison.Ordinal))
                return; // Track changed while waiting — discard silently

            if (retryProps?.Thumbnail is null)
                continue;

            var retryResult = await _artworkService.ResolveArtworkAsync(
                tracked.SourceAppUserModelId,
                tracked.SourceAppName,
                title,
                artist,
                album,
                mediaKind,
                retryProps.Thumbnail,
                preferVideo,
                ct).ConfigureAwait(false);

            if (!TryApplyArtworkIfCurrent(tracked, expectedMetadataKey, retryResult, ct))
                return;

            if (retryResult.IsFromSessionThumbnail)
                return; // Success — stop retrying
        }
    }

    private bool TryApplyArtworkIfCurrent(
        TrackedSession tracked,
        string expectedMetadataKey,
        ArtworkResult result,
        CancellationToken ct)
    {
        if (ct.IsCancellationRequested || _disposed || tracked.IsDisposed)
            return false;

        lock (_stateLock)
        {
            if (!_tracked.ContainsKey(tracked.SessionId))
                return false;

            // Discard stale result if track changed during async decode
            if (!string.Equals(tracked.Info.MetadataKey, expectedMetadataKey, StringComparison.Ordinal))
                return false;

            tracked.Info = new MediaSessionInfo
            {
                SessionId = tracked.Info.SessionId,
                SourceAppUserModelId = tracked.Info.SourceAppUserModelId,
                SourceAppName = tracked.Info.SourceAppName,
                MediaKind = tracked.Info.MediaKind,
                Title = tracked.Info.Title,
                Artist = tracked.Info.Artist,
                AlbumTitle = tracked.Info.AlbumTitle,
                PlaybackState = tracked.Info.PlaybackState,
                CanPlay = tracked.Info.CanPlay,
                CanPause = tracked.Info.CanPause,
                CanSkipNext = tracked.Info.CanSkipNext,
                CanSkipPrevious = tracked.Info.CanSkipPrevious,
                Position = tracked.Info.Position,
                Duration = tracked.Info.Duration,
                HasTimeline = tracked.Info.HasTimeline,
                LastPlayedUtc = tracked.Info.LastPlayedUtc,
                LastPausedUtc = tracked.Info.LastPausedUtc,
                MetadataKey = tracked.Info.MetadataKey,
                Thumbnail = result.Image,
                ArtworkSourceKind = result.SourceKind,
                SourceAppIcon = result.SourceAppBadgeIcon ?? tracked.Info.SourceAppIcon,
                ShowSourceAppBadge = result.IsFromSessionThumbnail && result.SourceAppBadgeIcon is not null,
                DominantColor = result.DominantColor
            };
        }

        RaiseStateChanged(sessionsListChanged: true);
        return true;
    }

    private TrackedSession? ResolvePrimarySessionLocked()
    {
        if (_tracked.Count == 0)
            return null;

        if (_userPinnedSelection &&
            _selectedSessionId is not null &&
            _tracked.TryGetValue(_selectedSessionId, out var pinned) &&
            pinned.Info.PlaybackState is not MediaPlaybackState.Closed)
        {
            return pinned;
        }

        // Prefer most recently playing session
        var mostRecentlyPlaying = _tracked.Values
            .Where(t => t.Info.PlaybackState == MediaPlaybackState.Playing)
            .OrderByDescending(t => t.Info.LastPlayedUtc)
            .FirstOrDefault();

        if (mostRecentlyPlaying is not null)
        {
            _selectedSessionId = mostRecentlyPlaying.SessionId;
            return mostRecentlyPlaying;
        }

        if (_selectedSessionId is not null && _tracked.TryGetValue(_selectedSessionId, out var selected))
            return selected;

        // Otherwise pick most recently paused / active session
        var fallback = _tracked.Values
            .Where(t => t.Info.PlaybackState is not MediaPlaybackState.Closed and not MediaPlaybackState.Stopped)
            .OrderByDescending(t => t.Info.LastPausedUtc > t.Info.LastPlayedUtc ? t.Info.LastPausedUtc : t.Info.LastPlayedUtc)
            .FirstOrDefault()
            ?? _tracked.Values.FirstOrDefault();

        _selectedSessionId = fallback?.SessionId;
        return fallback;
    }

    private void RaiseStateChanged(bool sessionsListChanged)
    {
        if (_disposed) return;

        MediaSessionInfo? active = ActiveSession;
        void Dispatch()
        {
            if (_disposed) return;
            if (sessionsListChanged)
                SessionsChanged?.Invoke(this, EventArgs.Empty);
            ActiveSessionUpdated?.Invoke(this, active);
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            Dispatch();
        else
            dispatcher.BeginInvoke(Dispatch);
    }

    private static GlobalSystemMediaTransportControlsSessionPlaybackInfo? SafeGetPlaybackInfo(
        GlobalSystemMediaTransportControlsSession session)
    {
        try { return session.GetPlaybackInfo(); }
        catch { return null; }
    }

    private static MediaPlaybackState MapPlaybackState(GlobalSystemMediaTransportControlsSessionPlaybackStatus? status) =>
        status switch
        {
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => MediaPlaybackState.Playing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => MediaPlaybackState.Paused,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => MediaPlaybackState.Stopped,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing => MediaPlaybackState.Changing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Opened => MediaPlaybackState.Opened,
            _ => MediaPlaybackState.Closed
        };

    private static MediaSessionInfo CloneWithTimeline(
        MediaSessionInfo src,
        TimeSpan position,
        TimeSpan duration,
        bool hasTimeline) =>
        new()
        {
            SessionId = src.SessionId,
            SourceAppUserModelId = src.SourceAppUserModelId,
            SourceAppName = src.SourceAppName,
            MediaKind = src.MediaKind,
            Title = src.Title,
            Artist = src.Artist,
            AlbumTitle = src.AlbumTitle,
            PlaybackState = src.PlaybackState,
            CanPlay = src.CanPlay,
            CanPause = src.CanPause,
            CanSkipNext = src.CanSkipNext,
            CanSkipPrevious = src.CanSkipPrevious,
            Position = position,
            Duration = duration,
            HasTimeline = hasTimeline,
            LastPlayedUtc = src.LastPlayedUtc,
            LastPausedUtc = src.LastPausedUtc,
            MetadataKey = src.MetadataKey,
            Thumbnail = src.Thumbnail,
            ArtworkSourceKind = src.ArtworkSourceKind,
            SourceAppIcon = src.SourceAppIcon,
            ShowSourceAppBadge = src.ShowSourceAppBadge,
            DominantColor = src.DominantColor
        };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _settingsService.SettingsChanged -= OnSettingsChanged;

        if (_manager is not null)
        {
            try
            {
                _manager.SessionsChanged -= OnManagerSessionsChanged;
                _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            }
            catch { }
        }

        List<TrackedSession> toDispose;
        lock (_stateLock)
        {
            toDispose = _tracked.Values.ToList();
            _tracked.Clear();
        }

        foreach (var tracked in toDispose)
            tracked.Dispose();

        _syncLock.Dispose();
    }

    private sealed class TrackedSession : IDisposable
    {
        private readonly object _ctsLock = new();
        private CancellationTokenSource? _artworkCts;
        private CancellationTokenSource? _debounceCts;

        public string SessionId { get; }
        public string SourceAppUserModelId { get; }
        public string SourceAppName { get; }
        public GlobalSystemMediaTransportControlsSession NativeSession { get; }
        public MediaSessionInfo Info { get; set; } = new();
        public bool IsDisposed { get; private set; }

        public TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs>? MediaPropsHandler { get; set; }
        public TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs>? PlaybackHandler { get; set; }
        public TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs>? TimelineHandler { get; set; }

        public TrackedSession(
            string sessionId,
            string aumid,
            string appName,
            GlobalSystemMediaTransportControlsSession nativeSession)
        {
            SessionId = sessionId;
            SourceAppUserModelId = aumid;
            SourceAppName = appName;
            NativeSession = nativeSession;
        }

        public CancellationToken ResetArtworkToken()
        {
            lock (_ctsLock)
            {
                if (IsDisposed) return new CancellationToken(canceled: true);
                try { _artworkCts?.Cancel(); } catch { }
                _artworkCts?.Dispose();
                _artworkCts = new CancellationTokenSource();
                return _artworkCts.Token;
            }
        }

        public CancellationToken ResetDebounceToken()
        {
            lock (_ctsLock)
            {
                if (IsDisposed) return new CancellationToken(canceled: true);
                try { _debounceCts?.Cancel(); } catch { }
                _debounceCts?.Dispose();
                _debounceCts = new CancellationTokenSource();
                return _debounceCts.Token;
            }
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            lock (_ctsLock)
            {
                try { _debounceCts?.Cancel(); } catch { }
                _debounceCts?.Dispose();
                _debounceCts = null;

                try { _artworkCts?.Cancel(); } catch { }
                _artworkCts?.Dispose();
                _artworkCts = null;
            }

            try
            {
                if (MediaPropsHandler is not null) NativeSession.MediaPropertiesChanged -= MediaPropsHandler;
                if (PlaybackHandler is not null) NativeSession.PlaybackInfoChanged -= PlaybackHandler;
                if (TimelineHandler is not null) NativeSession.TimelinePropertiesChanged -= TimelineHandler;
            }
            catch
            {
                // Native COM session may already be torn down
            }
        }
    }
}
