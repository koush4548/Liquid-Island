using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LiquidIsland.Models;
using LiquidIsland.Services;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Media;

namespace LiquidIsland.Helpers;

/// <summary>
/// Converts a double corner-radius setting into a WPF CornerRadius (supports optional scale factor in parameter).
/// </summary>
public sealed class DoubleToCornerRadiusConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double radius = value is double d ? d : 14.0;
        if (parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double scale))
            radius *= scale;
        return new CornerRadius(Math.Max(0, radius));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Converts a Color (or nullable Color) into a frozen SolidColorBrush with optional alpha override via ConverterParameter (0..1).
/// </summary>
public sealed class ColorToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        Color color = value switch
        {
            Color c => c,
            _ => Color.FromRgb(122, 184, 255)
        };

        if (parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double alpha))
        {
            byte a = (byte)Math.Clamp((int)Math.Round(alpha * 255.0), 0, 255);
            color = Color.FromArgb(a, color.R, color.G, color.B);
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Selects appropriate image stretch mode: UniformToFill for thumbnails/placeholders, Uniform for crisp app icons.
/// </summary>
public sealed class ArtworkConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ArtworkSourceKind kind && kind == ArtworkSourceKind.SourceAppIcon)
            return Stretch.Uniform;

        return Stretch.UniformToFill;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Resolves friendly app names, media types (Audio / Video / Browser), and native source app icons from GSMTC AUMIDs.
/// </summary>
public static class MediaArtworkHelper
{
    private static readonly ConcurrentDictionary<string, ImageSource?> AppIconCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, (string DisplayName, MediaContentKind Kind, string[] ExeCandidates)> KnownApps =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["spotify"] = ("Spotify", MediaContentKind.Audio, ["Spotify.exe"]),
            ["chrome"] = ("Google Chrome", MediaContentKind.Browser, ["chrome.exe"]),
            ["msedge"] = ("Microsoft Edge", MediaContentKind.Browser, ["msedge.exe"]),
            ["firefox"] = ("Firefox", MediaContentKind.Browser, ["firefox.exe"]),
            ["brave"] = ("Brave", MediaContentKind.Browser, ["brave.exe"]),
            ["opera"] = ("Opera", MediaContentKind.Browser, ["opera.exe"]),
            ["vivaldi"] = ("Vivaldi", MediaContentKind.Browser, ["vivaldi.exe"]),
            ["arc"] = ("Arc", MediaContentKind.Browser, ["Arc.exe"]),
            ["vlc"] = ("VLC media player", MediaContentKind.Video, ["vlc.exe"]),
            ["zunemusic"] = ("Windows Media Player", MediaContentKind.Audio, ["wmplayer.exe"]),
            ["wmplayer"] = ("Windows Media Player", MediaContentKind.Audio, ["wmplayer.exe"]),
            ["zunevideo"] = ("Movies & TV", MediaContentKind.Video, ["Video.UI.exe"]),
            ["applemusic"] = ("Apple Music", MediaContentKind.Audio, ["AppleMusic.exe"]),
            ["itunes"] = ("iTunes", MediaContentKind.Audio, ["iTunes.exe"]),
            ["foobar2000"] = ("foobar2000", MediaContentKind.Audio, ["foobar2000.exe"]),
            ["musicbee"] = ("MusicBee", MediaContentKind.Audio, ["MusicBee.exe"]),
            ["potplayer"] = ("PotPlayer", MediaContentKind.Video, ["PotPlayerMini64.exe", "PotPlayerMini.exe"]),
            ["mpv"] = ("mpv", MediaContentKind.Video, ["mpv.exe"]),
            ["mpc-hc"] = ("MPC-HC", MediaContentKind.Video, ["mpc-hc64.exe", "mpc-hc.exe"]),
            ["tidal"] = ("TIDAL", MediaContentKind.Audio, ["TIDAL.exe"])
        };

    public static string FormatAppName(string aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid))
            return "Media";

        foreach (var kvp in KnownApps)
        {
            if (aumid.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase))
                return kvp.Value.DisplayName;
        }

        string cleaned = aumid.Split('!')[0];
        int slash = cleaned.LastIndexOfAny(['\\', '/']);
        if (slash >= 0 && slash < cleaned.Length - 1)
            cleaned = cleaned[(slash + 1)..];

        if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned[..^4];

        int underscore = cleaned.IndexOf('_');
        if (underscore > 0)
            cleaned = cleaned[..underscore];

        int dot = cleaned.LastIndexOf('.');
        if (dot >= 0 && dot < cleaned.Length - 1)
            cleaned = cleaned[(dot + 1)..];

        return string.IsNullOrWhiteSpace(cleaned) ? "Media" : cleaned;
    }

    public static MediaContentKind DetectMediaKind(string aumid, MediaPlaybackType? playbackType)
    {
        if (!string.IsNullOrWhiteSpace(aumid))
        {
            foreach (var kvp in KnownApps)
            {
                if (aumid.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase))
                {
                    if (kvp.Value.Kind == MediaContentKind.Browser)
                        return MediaContentKind.Browser;
                    if (playbackType == MediaPlaybackType.Video)
                        return MediaContentKind.Video;
                    return kvp.Value.Kind;
                }
            }
        }

        return playbackType switch
        {
            MediaPlaybackType.Video => MediaContentKind.Video,
            MediaPlaybackType.Music => MediaContentKind.Audio,
            _ => MediaContentKind.Audio
        };
    }

    /// <summary>
    /// Step 2 of the fallback chain: resolves a frozen icon for the source app from its AUMID
    /// (supports packaged MSIX/UWP apps via WinRT AppInfo as well as Win32 executables).
    /// </summary>
    public static ImageSource? ResolveSourceAppIcon(string aumid, ILogService? log = null)
    {
        if (string.IsNullOrWhiteSpace(aumid))
            return null;

        return AppIconCache.GetOrAdd(aumid, key => ResolveSourceAppIconUncached(key, log));
    }

    private static ImageSource? ResolveSourceAppIconUncached(string aumid, ILogService? log)
    {
        // 1. Packaged MSIX / UWP app logo via shell:AppsFolder + AppInfo + AppxManifest (cached on disk)
        if (aumid.Contains('!'))
        {
            try
            {
                ImageSource? packagedIcon = IconExtractor.TryExtractRealIcon($@"shell:AppsFolder\{aumid}");
                if (packagedIcon is not null)
                    return packagedIcon;
            }
            catch (Exception ex)
            {
                log?.Info("Artwork", $"Packaged icon lookup skipped for '{aumid}': {ex.Message}");
            }
        }

        // 2. Win32 executable path resolution (direct path, App Paths registry, well-known paths, running process)
        string? exePath = ResolveExecutablePath(aumid);
        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            try
            {
                return IconExtractor.TryExtractRealIcon(exePath);
            }
            catch (Exception ex)
            {
                log?.Warn("Artwork", $"Icon extraction failed for '{exePath}': {ex.Message}");
            }
        }

        return null;
    }

    private static string? ResolveExecutablePath(string aumid)
    {
        // Direct file path
        if (File.Exists(aumid))
            return aumid;

        var candidateExes = new List<string>();
        foreach (var kvp in KnownApps)
        {
            if (aumid.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase))
            {
                candidateExes.AddRange(kvp.Value.ExeCandidates);
                break;
            }
        }

        string baseToken = aumid.Split('!')[0];
        if (baseToken.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            string fileName = Path.GetFileName(baseToken);
            if (!string.IsNullOrWhiteSpace(fileName) && !candidateExes.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                candidateExes.Add(fileName);
        }

        // Check Windows "App Paths" registry keys
        foreach (string exe in candidateExes)
        {
            string? regPath = TryReadAppPathRegistry(exe);
            if (!string.IsNullOrWhiteSpace(regPath) && File.Exists(regPath))
                return regPath;
        }

        // Check well-known install paths for popular media/browser apps
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        string[] knownLocations =
        [
            Path.Combine(appData, "Spotify", "Spotify.exe"),
            Path.Combine(localAppData, "Microsoft", "WindowsApps", "Spotify.exe"),
            Path.Combine(progFiles, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(progFilesX86, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(localAppData, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(progFilesX86, "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(progFiles, "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(progFiles, "VideoLAN", "VLC", "vlc.exe"),
            Path.Combine(progFilesX86, "VideoLAN", "VLC", "vlc.exe"),
            Path.Combine(progFiles, "Windows Media Player", "wmplayer.exe"),
            Path.Combine(progFilesX86, "Windows Media Player", "wmplayer.exe"),
            Path.Combine(progFiles, "Mozilla Firefox", "firefox.exe"),
            Path.Combine(progFiles, "BraveSoftware", "Brave-Browser", "Application", "brave.exe")
        ];

        foreach (string exe in candidateExes)
        {
            string? match = knownLocations.FirstOrDefault(p =>
                Path.GetFileName(p).Equals(exe, StringComparison.OrdinalIgnoreCase) && File.Exists(p));
            if (match is not null)
                return match;
        }

        // Fallback: inspect matching running process MainModule path
        foreach (string exe in candidateExes)
        {
            string procName = Path.GetFileNameWithoutExtension(exe);
            try
            {
                foreach (var proc in Process.GetProcessesByName(procName))
                {
                    using (proc)
                    {
                        try
                        {
                            string? path = proc.MainModule?.FileName;
                            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                                return path;
                        }
                        catch
                        {
                            // Elevated or protected process
                        }
                    }
                }
            }
            catch
            {
                // Ignore process enumeration errors
            }
        }

        return null;
    }

    private static string? TryReadAppPathRegistry(string exeName)
    {
        string subKey = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}";
        try
        {
            using var hkcu = Registry.CurrentUser.OpenSubKey(subKey);
            string? path = hkcu?.GetValue(null) as string;
            if (!string.IsNullOrWhiteSpace(path))
                return path.Trim('"');
        }
        catch { }

        try
        {
            using var hklm = Registry.LocalMachine.OpenSubKey(subKey);
            string? path = hklm?.GetValue(null) as string;
            if (!string.IsNullOrWhiteSpace(path))
                return path.Trim('"');
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Step 3 of the fallback chain: generates a frozen vector liquid-glass placeholder tile
    /// with a title-hash gradient, media-type glyph (music note / video / browser), and the title's first letter.
    /// </summary>
    public static (ImageSource Image, Color DominantColor) CreateGeneratedPlaceholder(
        string title,
        string sourceAppName,
        MediaContentKind mediaKind)
    {
        string seed = !string.IsNullOrWhiteSpace(title)
            ? title.Trim()
            : (!string.IsNullOrWhiteSpace(sourceAppName) ? sourceAppName.Trim() : "Liquid Island");

        uint hash = ComputeFnv1aHash(seed);
        double hue1 = hash % 360u;
        double hue2 = (hue1 + 38.0 + ((hash >> 8) % 28u)) % 360.0;

        Color c1 = HsvToColor(hue1, 0.62, 0.56);
        Color c2 = HsvToColor(hue2, 0.70, 0.34);
        Color vibrantAccent = HsvToColor(hue1, 0.68, 0.78);

        char initial = ExtractInitialLetter(seed);

        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            var bounds = new Rect(0, 0, 256, 256);

            // Base deterministic gradient
            var baseGradient = new LinearGradientBrush(c1, c2, new Point(0, 0), new Point(1, 1));
            baseGradient.Freeze();
            dc.DrawRectangle(baseGradient, null, bounds);

            // Soft liquid specular highlight blob
            var highlight = new RadialGradientBrush(
                Color.FromArgb(110, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255))
            {
                Center = new Point(0.24, 0.18),
                GradientOrigin = new Point(0.24, 0.18),
                RadiusX = 0.78,
                RadiusY = 0.65
            };
            highlight.Freeze();
            dc.DrawRectangle(highlight, null, bounds);

            // Subtle frosted bottom scrim for contrast
            var scrim = new LinearGradientBrush(
                Color.FromArgb(0, 10, 14, 24),
                Color.FromArgb(95, 10, 14, 24),
                new Point(0.5, 0.35),
                new Point(0.5, 1.0));
            scrim.Freeze();
            dc.DrawRectangle(scrim, null, bounds);

            // Media-type glyph in the top-right corner
            string glyphPathData = mediaKind switch
            {
                MediaContentKind.Video => "M 186,28 L 222,28 C 226,28 228,30 228,34 L 228,58 C 228,62 226,64 222,64 L 186,64 C 182,64 180,62 180,58 L 180,34 C 180,30 182,28 186,28 Z M 199,38 L 199,54 L 214,46 Z",
                MediaContentKind.Browser => "M 204,26 A 20,20 0 1 0 204.01,26 Z M 186,46 L 222,46 M 204,26 C 196,34 196,58 204,66 M 204,26 C 212,34 212,58 204,66",
                _ => "M 218,26 L 218,54 A 8,6 0 1 1 212,48 L 212,34 L 194,38 L 194,58 A 8,6 0 1 1 188,52 L 188,32 Z"
            };

            Geometry glyphGeometry = Geometry.Parse(glyphPathData);
            var glyphBrush = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255));
            glyphBrush.Freeze();
            var glyphPen = mediaKind == MediaContentKind.Browser
                ? new Pen(glyphBrush, 2.5)
                : null;
            glyphPen?.Freeze();

            dc.DrawGeometry(
                mediaKind == MediaContentKind.Browser ? null : glyphBrush,
                glyphPen,
                glyphGeometry);

            // Title first letter centered
            var textBrush = new SolidColorBrush(Color.FromArgb(238, 255, 255, 255));
            textBrush.Freeze();
            var formatted = new FormattedText(
                initial.ToString(),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(
                    new FontFamily("Segoe UI Variable Display, Segoe UI"),
                    FontStyles.Normal,
                    FontWeights.SemiBold,
                    FontStretches.Normal),
                104,
                textBrush,
                1.0);

            double x = (256.0 - formatted.Width) / 2.0;
            double y = (256.0 - formatted.Height) / 2.0 + 4.0;
            dc.DrawText(formatted, new Point(x, y));

            // Inner luminous glass rim
            var rimPen = new Pen(new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)), 2.0);
            rimPen.Freeze();
            dc.DrawRectangle(null, rimPen, new Rect(1, 1, 254, 254));
        }

        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return (image, vibrantAccent);
    }

    /// <summary>
    /// Downsamples artwork to 32x32, quantises pixel colours, and picks the most vibrant non-grey dominant colour.
    /// Returns null when the image is purely greyscale/monochrome so the UI can fall back to the theme accent.
    /// </summary>
    public static Color? ExtractDominantColor(BitmapSource source)
    {
        try
        {
            if (source.PixelWidth <= 0 || source.PixelHeight <= 0)
                return null;

            double scaleX = 32.0 / source.PixelWidth;
            double scaleY = 32.0 / source.PixelHeight;

            var scaled = new TransformedBitmap(source, new ScaleTransform(scaleX, scaleY));
            var bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);

            int width = bgra.PixelWidth;
            int height = bgra.PixelHeight;
            if (width <= 0 || height <= 0)
                return null;

            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            bgra.CopyPixels(pixels, stride, 0);

            // Quantise into 4-bit per channel buckets (4096 max buckets)
            var buckets = new Dictionary<int, (int Count, long SumR, long SumG, long SumB)>(128);

            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                byte a = pixels[i + 3];

                if (a < 140)
                    continue;

                RgbToHsv(r, g, b, out _, out double sat, out double val);

                // Skip near-grey, near-black, and near-white pixels
                if (sat < 0.18 || val < 0.15 || (val > 0.94 && sat < 0.28))
                    continue;

                int key = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4);
                if (buckets.TryGetValue(key, out var entry))
                {
                    buckets[key] = (entry.Count + 1, entry.SumR + r, entry.SumG + g, entry.SumB + b);
                }
                else
                {
                    buckets[key] = (1, r, g, b);
                }
            }

            if (buckets.Count == 0)
                return null;

            double bestScore = -1.0;
            Color? bestColor = null;

            foreach (var entry in buckets.Values)
            {
                byte avgR = (byte)(entry.SumR / entry.Count);
                byte avgG = (byte)(entry.SumG / entry.Count);
                byte avgB = (byte)(entry.SumB / entry.Count);

                RgbToHsv(avgR, avgG, avgB, out double hue, out double sat, out double val);

                // Vibrancy-weighted score favouring rich, non-muddy colours
                double valueFitness = 1.0 - Math.Abs(val - 0.62);
                double score = entry.Count * (0.35 + sat * 1.65) * Math.Max(0.25, valueFitness);

                if (score > bestScore)
                {
                    bestScore = score;
                    // Gently clamp saturation/value so the ambient glow always reads cleanly behind glass
                    double clampedSat = Math.Clamp(sat, 0.35, 0.85);
                    double clampedVal = Math.Clamp(val, 0.45, 0.86);
                    bestColor = HsvToColor(hue, clampedSat, clampedVal);
                }
            }

            return bestColor;
        }
        catch
        {
            return null;
        }
    }

    private static char ExtractInitialLetter(string text)
    {
        foreach (char ch in text)
        {
            if (char.IsLetterOrDigit(ch))
                return char.ToUpperInvariant(ch);
        }
        return 'M';
    }

    private static uint ComputeFnv1aHash(string input)
    {
        uint hash = 2166136261u;
        foreach (char c in input)
        {
            hash ^= c;
            hash *= 16777619u;
        }
        return hash;
    }

    private static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
    {
        double rd = r / 255.0;
        double gd = g / 255.0;
        double bd = b / 255.0;

        double max = Math.Max(rd, Math.Max(gd, bd));
        double min = Math.Min(rd, Math.Min(gd, bd));
        double delta = max - min;

        v = max;
        s = max <= 0.0001 ? 0.0 : delta / max;

        if (delta <= 0.0001)
        {
            h = 0.0;
            return;
        }

        if (max == rd)
            h = 60.0 * (((gd - bd) / delta) % 6.0);
        else if (max == gd)
            h = 60.0 * (((bd - rd) / delta) + 2.0);
        else
            h = 60.0 * (((rd - gd) / delta) + 4.0);

        if (h < 0) h += 360.0;
    }

    private static Color HsvToColor(double h, double s, double v)
    {
        double c = v * s;
        double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        double m = v - c;

        (double r1, double g1, double b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return Color.FromRgb(
            (byte)Math.Clamp((int)Math.Round((r1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp((int)Math.Round((g1 + m) * 255.0), 0, 255),
            (byte)Math.Clamp((int)Math.Round((b1 + m) * 255.0), 0, 255));
    }
}
