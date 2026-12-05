using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LiquidIsland.Helpers;
using LiquidIsland.Models;
using Windows.Storage.Streams;

namespace LiquidIsland.Services;

/// <summary>
/// Resolves media artwork off the UI thread using a strict 3-step fallback chain:
/// 1) GSMTC session thumbnail -> 2) Source app icon -> 3) Deterministic glass placeholder.
/// Includes an LRU cache keyed by (appId + title + artist + album) and 32x32 dominant color extraction.
/// </summary>
public sealed class ArtworkService : IArtworkService
{
    private const int DecodeTargetPixelWidth = 256;
    private const long MaxThumbnailBytes = 20L * 1024 * 1024;

    private readonly ILogService _log;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, LinkedListNode<LruEntry>> _cacheMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<LruEntry> _lruList = new();
    private int _maxEntries;

    private sealed record LruEntry(string Key, ArtworkResult Result);

    public ArtworkService(ISettingsService settingsService, ILogService log)
    {
        _log = log;
        _maxEntries = Math.Clamp(settingsService.Current.ArtworkCacheSize, 5, 100);
        settingsService.SettingsChanged += (_, updated) => UpdateCacheCapacity(updated.ArtworkCacheSize);
    }

    public void UpdateCacheCapacity(int maxEntries)
    {
        lock (_cacheLock)
        {
            _maxEntries = Math.Clamp(maxEntries, 5, 100);
            EvictOverflowLocked();
        }
    }

    public void ClearCache()
    {
        lock (_cacheLock)
        {
            _cacheMap.Clear();
            _lruList.Clear();
        }
    }

    public ImageSource? ResolveSourceAppIcon(string sourceAppUserModelId, string sourceAppName)
    {
        return MediaArtworkHelper.ResolveSourceAppIcon(sourceAppUserModelId, _log);
    }

    public async Task<ArtworkResult> ResolveArtworkAsync(
        string sourceAppUserModelId,
        string sourceAppName,
        string title,
        string artist,
        string albumTitle,
        MediaContentKind mediaKind,
        IRandomAccessStreamReference? thumbnailReference,
        bool preferVideoThumbnails,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string cacheKey = BuildCacheKey(sourceAppUserModelId, title, artist, albumTitle, preferVideoThumbnails);
        bool allowThumbnail = thumbnailReference is not null &&
                              (preferVideoThumbnails || mediaKind == MediaContentKind.Audio);

        // Return cached real session thumbnail immediately; if only a fallback is cached and a thumbnail stream
        // has now arrived (e.g. YouTube retry), allow upgrading the cache entry.
        if (TryGetCached(cacheKey, out var cached) &&
            (cached.IsFromSessionThumbnail || !allowThumbnail))
        {
            return cached;
        }

        // Decode off the UI thread so WPF stays smooth
        return await Task.Run(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            ImageSource? sourceAppIcon = MediaArtworkHelper.ResolveSourceAppIcon(sourceAppUserModelId, _log);

            // STEP 1: GSMTC Session Thumbnail
            if (allowThumbnail && thumbnailReference is not null)
            {
                BitmapImage? decoded = await DecodeThumbnailStreamAsync(thumbnailReference, sourceAppName, cancellationToken)
                    .ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();

                if (decoded is not null)
                {
                    Color? dominant = MediaArtworkHelper.ExtractDominantColor(decoded);
                    var thumbResult = new ArtworkResult
                    {
                        Image = decoded,
                        SourceKind = ArtworkSourceKind.SessionThumbnail,
                        SourceAppBadgeIcon = sourceAppIcon,
                        DominantColor = dominant
                    };

                    PutCached(cacheKey, thumbResult);
                    return thumbResult;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            // STEP 2: Source App Icon resolved from SourceAppUserModelId
            if (sourceAppIcon is not null)
            {
                Color? dominantFromIcon = sourceAppIcon is BitmapSource bs
                    ? MediaArtworkHelper.ExtractDominantColor(bs)
                    : null;

                var appIconResult = new ArtworkResult
                {
                    Image = sourceAppIcon,
                    SourceKind = ArtworkSourceKind.SourceAppIcon,
                    SourceAppBadgeIcon = sourceAppIcon,
                    DominantColor = dominantFromIcon
                };

                PutCached(cacheKey, appIconResult);
                return appIconResult;
            }

            // STEP 3: Generated glass placeholder (media-type glyph + first letter + deterministic title-hash gradient)
            var (placeholderImage, placeholderColor) = MediaArtworkHelper.CreateGeneratedPlaceholder(
                title,
                sourceAppName,
                mediaKind);

            var placeholderResult = new ArtworkResult
            {
                Image = placeholderImage,
                SourceKind = ArtworkSourceKind.GeneratedPlaceholder,
                SourceAppBadgeIcon = null,
                DominantColor = placeholderColor
            };

            PutCached(cacheKey, placeholderResult);
            return placeholderResult;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<BitmapImage?> DecodeThumbnailStreamAsync(
        IRandomAccessStreamReference thumbnailRef,
        string sourceAppName,
        CancellationToken cancellationToken)
    {
        try
        {
            using IRandomAccessStreamWithContentType winrtStream =
                await thumbnailRef.OpenReadAsync().AsTask(cancellationToken).ConfigureAwait(false);

            if (winrtStream is null || winrtStream.Size == 0)
            {
                _log.Warn("Artwork", $"Empty GSMTC thumbnail stream from '{sourceAppName}'.");
                return null;
            }

            if (winrtStream.Size > (ulong)MaxThumbnailBytes)
            {
                _log.Warn("Artwork", $"Oversized GSMTC thumbnail ({winrtStream.Size} bytes) from '{sourceAppName}'; skipping.");
                return null;
            }

            using Stream netStream = winrtStream.AsStreamForRead();
            using var memoryStream = new MemoryStream((int)Math.Min(winrtStream.Size, int.MaxValue));
            await netStream.CopyToAsync(memoryStream, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            if (memoryStream.Length == 0)
                return null;

            memoryStream.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = DecodeTargetPixelWidth;
            bitmap.StreamSource = memoryStream;
            bitmap.EndInit();
            bitmap.Freeze();

            return bitmap;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException ex)
        {
            _log.Warn("Artwork", $"Access denied reading GSMTC thumbnail from '{sourceAppName}': {ex.Message}");
            return null;
        }
        catch (Exception ex)
        {
            _log.Error("Artwork", $"Corrupt or unreadable GSMTC thumbnail from '{sourceAppName}'", ex);
            return null;
        }
    }

    private static string BuildCacheKey(
        string appId,
        string title,
        string artist,
        string album,
        bool preferVideoThumbnails)
    {
        return $"{appId.Trim()}|{title.Trim()}|{artist.Trim()}|{album.Trim()}|{(preferVideoThumbnails ? "1" : "0")}";
    }

    private bool TryGetCached(string key, out ArtworkResult result)
    {
        lock (_cacheLock)
        {
            if (_cacheMap.TryGetValue(key, out var node))
            {
                _lruList.Remove(node);
                _lruList.AddFirst(node);
                result = node.Value.Result;
                return true;
            }
        }

        result = null!;
        return false;
    }

    private void PutCached(string key, ArtworkResult result)
    {
        lock (_cacheLock)
        {
            if (_cacheMap.TryGetValue(key, out var existing))
            {
                _lruList.Remove(existing);
                existing.Value = new LruEntry(key, result);
                _lruList.AddFirst(existing);
                return;
            }

            var node = new LinkedListNode<LruEntry>(new LruEntry(key, result));
            _lruList.AddFirst(node);
            _cacheMap[key] = node;
            EvictOverflowLocked();
        }
    }

    private void EvictOverflowLocked()
    {
        while (_lruList.Count > _maxEntries && _lruList.Last is not null)
        {
            var last = _lruList.Last;
            _lruList.RemoveLast();
            _cacheMap.Remove(last.Value.Key);
        }
    }
}
