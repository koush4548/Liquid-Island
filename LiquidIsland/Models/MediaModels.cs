using System.Windows.Media;

namespace LiquidIsland.Models;

public enum MediaPlaybackState
{
    Closed,
    Opened,
    Changing,
    Stopped,
    Playing,
    Paused
}

public enum ArtworkSourceKind
{
    None,
    SessionThumbnail,
    SourceAppIcon,
    GeneratedPlaceholder
}

public enum MediaContentKind
{
    Unknown,
    Audio,
    Video,
    Browser
}

public sealed class ArtworkResult
{
    public ImageSource? Image { get; init; }
    public ArtworkSourceKind SourceKind { get; init; } = ArtworkSourceKind.None;
    public ImageSource? SourceAppBadgeIcon { get; init; }
    public Color? DominantColor { get; init; }
    public bool IsFromSessionThumbnail => SourceKind == ArtworkSourceKind.SessionThumbnail && Image is not null;
}

public sealed class MediaSessionInfo
{
    public string SessionId { get; init; } = string.Empty;
    public string SourceAppUserModelId { get; init; } = string.Empty;
    public string SourceAppName { get; init; } = string.Empty;
    public MediaContentKind MediaKind { get; init; } = MediaContentKind.Unknown;
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public string AlbumTitle { get; init; } = string.Empty;
    public MediaPlaybackState PlaybackState { get; init; } = MediaPlaybackState.Closed;
    public bool CanPlay { get; init; }
    public bool CanPause { get; init; }
    public bool CanSkipNext { get; init; }
    public bool CanSkipPrevious { get; init; }
    public TimeSpan Position { get; init; }
    public TimeSpan Duration { get; init; }
    public bool HasTimeline { get; init; }
    public DateTimeOffset LastPlayedUtc { get; init; } = DateTimeOffset.MinValue;
    public DateTimeOffset LastPausedUtc { get; init; } = DateTimeOffset.MinValue;
    public string MetadataKey { get; init; } = string.Empty;

    // Artwork & Dominant Color
    public ImageSource? Thumbnail { get; init; }
    public ArtworkSourceKind ArtworkSourceKind { get; init; } = ArtworkSourceKind.None;
    public ImageSource? SourceAppIcon { get; init; }
    public bool ShowSourceAppBadge { get; init; }
    public Color? DominantColor { get; init; }
}
