using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LiquidIsland.Models;

namespace LiquidIsland.ViewModels;

/// <summary>
/// Per-session ViewModel representing a single active Windows GSMTC media session.
/// Updates in-place to avoid visual flicker on timeline ticks and preserve artwork crossfade state.
/// </summary>
public sealed partial class MediaSessionViewModel : ObservableObject
{
    public string SessionId { get; }

    [ObservableProperty] private string _sourceAppName = string.Empty;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _artist = string.Empty;
    [ObservableProperty] private string _albumTitle = string.Empty;
    [ObservableProperty] private MediaPlaybackState _playbackState = MediaPlaybackState.Closed;
    [ObservableProperty] private MediaContentKind _mediaKind = MediaContentKind.Unknown;

    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _canPlay;
    [ObservableProperty] private bool _canPause;
    [ObservableProperty] private bool _canSkipNext;
    [ObservableProperty] private bool _canSkipPrevious;

    [ObservableProperty] private bool _hasTimeline;
    [ObservableProperty] private double _progressPercent;
    [ObservableProperty] private string _timelineText = string.Empty;

    [ObservableProperty] private ImageSource? _artwork;
    [ObservableProperty] private ArtworkSourceKind _artworkSourceKind = ArtworkSourceKind.None;
    [ObservableProperty] private ImageSource? _sourceAppIcon;
    [ObservableProperty] private bool _showSourceAppBadge;
    [ObservableProperty] private Color? _dominantColor;
    [ObservableProperty] private double _artworkOpacity = 1.0;

    public DateTimeOffset LastPlayedUtc { get; private set; } = DateTimeOffset.MinValue;
    public DateTimeOffset LastPausedUtc { get; private set; } = DateTimeOffset.MinValue;

    public string DisplayTitle => !string.IsNullOrWhiteSpace(Title)
        ? Title
        : (!string.IsNullOrWhiteSpace(SourceAppName) ? SourceAppName : "Active Media");

    public string DisplaySubtitle => !string.IsNullOrWhiteSpace(Artist)
        ? Artist
        : SourceAppName;

    public bool HasAlbum => !string.IsNullOrWhiteSpace(AlbumTitle);

    public MediaSessionViewModel(MediaSessionInfo info, bool isSelected)
    {
        SessionId = info.SessionId;
        UpdateFrom(info, isSelected);
    }

    public void UpdateFrom(MediaSessionInfo info, bool isSelected)
    {
        SourceAppName = info.SourceAppName;
        Title = info.Title;
        Artist = info.Artist;
        AlbumTitle = info.AlbumTitle;
        PlaybackState = info.PlaybackState;
        MediaKind = info.MediaKind;

        IsPlaying = info.PlaybackState == MediaPlaybackState.Playing;
        IsPaused = info.PlaybackState == MediaPlaybackState.Paused;
        IsSelected = isSelected;

        CanPlay = info.CanPlay;
        CanPause = info.CanPause;
        CanSkipNext = info.CanSkipNext;
        CanSkipPrevious = info.CanSkipPrevious;

        LastPlayedUtc = info.LastPlayedUtc;
        LastPausedUtc = info.LastPausedUtc;

        HasTimeline = info.HasTimeline && info.Duration.TotalSeconds > 0;
        if (HasTimeline)
        {
            ProgressPercent = Math.Clamp(info.Position.TotalSeconds / info.Duration.TotalSeconds * 100.0, 0.0, 100.0);
            TimelineText = $"{FormatTime(info.Position)} / {FormatTime(info.Duration)}";
        }
        else
        {
            ProgressPercent = 0;
            TimelineText = string.Empty;
        }

        // Only update Artwork when the underlying ImageSource reference actually changed
        if (!ReferenceEquals(Artwork, info.Thumbnail))
            Artwork = info.Thumbnail;

        ArtworkSourceKind = info.ArtworkSourceKind;

        if (!ReferenceEquals(SourceAppIcon, info.SourceAppIcon))
            SourceAppIcon = info.SourceAppIcon;

        ShowSourceAppBadge = info.ShowSourceAppBadge;
        DominantColor = info.DominantColor;

        // Slightly dim artwork while paused
        ArtworkOpacity = IsPaused ? 0.62 : 1.0;

        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(DisplaySubtitle));
        OnPropertyChanged(nameof(HasAlbum));
    }

    private static string FormatTime(TimeSpan ts) =>
        ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"m\:ss");
}
