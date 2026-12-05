using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using LiquidIsland.Configuration;
using Windows.ApplicationModel;

namespace LiquidIsland.Helpers;

/// <summary>
/// High-resolution native Windows app icon extractor with persistent disk caching.
/// Resolution pipeline:
/// 1) Explicit custom icon (.ico/.png/.jpg/.bmp or resource path + index via PrivateExtractIcons)
/// 2) .lnk custom icon location (IShellLinkW.GetIconLocation) for Chrome/Edge profiles &amp; custom shortcuts
/// 3) Packaged Store/MSIX apps: shell:AppsFolder\&lt;AUMID&gt; via IShellItemImageFactory (256px) -> WinRT AppInfo -> AppxManifest.xml best-scale logo
/// 4) Win32 .exe/.lnk: IShellItemImageFactory (256px) -> PrivateExtractIcons (256px) -> SHGetFileInfo fallback
/// 5) Persistent PNG disk cache in %LocalAppData%\LiquidIsland\icon-cache\ keyed by path + last-write-time + index
/// 6) Neutral glass first-letter fallback tile ONLY when extraction genuinely fails.
/// </summary>
public static class IconExtractor
{
    private const int TargetIconSize = 256;
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;

    [Flags]
    private enum SIIGBF : uint
    {
        ResizeToFit = 0x00000000,
        BiggerSizeOk = 0x00000001,
        MemoryOnly = 0x00000002,
        IconOnly = 0x00000004,
        ThumbnailOnly = 0x00000008,
        InCacheOnly = 0x00000010
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage([In, MarshalAs(UnmanagedType.Struct)] SIZE size, [In] SIIGBF flags, out IntPtr phbm);
    }

    private static readonly Guid IidShellItemImageFactory = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(
        string szFileName,
        int nIconIndex,
        int cxIcon,
        int cyIcon,
        [Out] IntPtr[] phicon,
        [Out] uint[] piconid,
        uint nIcons,
        uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(IntPtr hObject);

    private static readonly string DiskCacheDir = Path.Combine(AppSettings.DataDirectory, "icon-cache");
    private static readonly ConcurrentDictionary<string, ImageSource> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

    public static Task<ImageSource> GetIconAsync(
        string targetPath,
        string? displayName = null,
        string? customIconPath = null,
        int customIconIndex = 0,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            return GetIcon(targetPath, displayName, customIconPath, customIconIndex);
        }, ct);
    }

    public static ImageSource GetIcon(
        string targetPath,
        string? displayName = null,
        string? customIconPath = null,
        int customIconIndex = 0)
    {
        ImageSource? extracted = TryExtractRealIcon(targetPath, customIconPath, customIconIndex);
        return extracted ?? CreateNeutralInitialFallback(displayName ?? GuessNameFromPath(targetPath));
    }

    /// <summary>
    /// Extracts a real app icon without synthesizing a fallback (returns null if unavailable).
    /// Used by Media artwork Step 2 so callers can fall through to Step 3 placeholder.
    /// </summary>
    public static ImageSource? TryExtractRealIcon(
        string targetPath,
        string? customIconPath = null,
        int customIconIndex = 0)
    {
        string normalizedTarget = Environment.ExpandEnvironmentVariables((targetPath ?? string.Empty).Trim().Trim('"'));
        string normalizedCustom = Environment.ExpandEnvironmentVariables((customIconPath ?? string.Empty).Trim().Trim('"'));

        // Handle .lnk custom icon location automatically when no explicit user override is set
        if (string.IsNullOrWhiteSpace(normalizedCustom) &&
            normalizedTarget.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(normalizedTarget))
        {
            var resolved = ShortcutResolver.Resolve(normalizedTarget);
            if (resolved is not null)
            {
                if (!string.IsNullOrWhiteSpace(resolved.IconLocationPath) && File.Exists(resolved.IconLocationPath))
                {
                    normalizedCustom = resolved.IconLocationPath;
                    customIconIndex = resolved.IconIndex;
                }
                else if (!string.IsNullOrWhiteSpace(resolved.TargetPath) && File.Exists(resolved.TargetPath))
                {
                    normalizedTarget = resolved.TargetPath;
                }
            }
        }

        string effectivePath = !string.IsNullOrWhiteSpace(normalizedCustom) && File.Exists(normalizedCustom)
            ? normalizedCustom
            : normalizedTarget;

        if (string.IsNullOrWhiteSpace(effectivePath))
            return null;

        long stampTicks = GetFileStampTicks(effectivePath);
        string cacheKey = $"{effectivePath}|{customIconIndex}|{stampTicks}";

        if (MemoryCache.TryGetValue(cacheKey, out var memCached))
            return memCached;

        string diskPath = GetDiskCachePath(cacheKey);
        BitmapSource? fromDisk = TryLoadBitmapFromFile(diskPath, TargetIconSize);
        if (fromDisk is not null)
        {
            MemoryCache[cacheKey] = fromDisk;
            return fromDisk;
        }

        BitmapSource? extracted = ExtractHighResBitmap(effectivePath, customIconIndex);
        if (extracted is null && !string.Equals(effectivePath, normalizedTarget, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(normalizedTarget))
        {
            extracted = ExtractHighResBitmap(normalizedTarget, 0);
        }

        if (extracted is not null)
        {
            TrySaveBitmapToDisk(extracted, diskPath);
            MemoryCache[cacheKey] = extracted;
            return extracted;
        }

        return null;
    }

    public static void Invalidate(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string normalized = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));

        foreach (string key in MemoryCache.Keys.ToList())
        {
            if (key.StartsWith(normalized + "|", StringComparison.OrdinalIgnoreCase))
            {
                MemoryCache.TryRemove(key, out _);
                string diskFile = GetDiskCachePath(key);
                try { if (File.Exists(diskFile)) File.Delete(diskFile); } catch { }
            }
        }
    }

    private static BitmapSource? ExtractHighResBitmap(string path, int iconIndex)
    {
        try
        {
            // 1. Packaged / Store app via shell:AppsFolder\<AUMID>
            if (path.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
            {
                string aumid = path[@"shell:AppsFolder\".Length..].Trim();
                return ExtractPackagedAppBitmap(aumid, path);
            }

            // 2. Direct image or .ico file
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (File.Exists(path) && ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".ico")
            {
                BitmapSource? direct = TryLoadBitmapFromFile(path, TargetIconSize);
                if (direct is not null) return direct;
            }

            // 3. Explicit resource index inside an .exe / .dll / .ico (e.g. from .lnk IconLocation)
            if (File.Exists(path) && iconIndex != 0)
            {
                BitmapSource? indexed = ExtractViaPrivateExtractIcons(path, iconIndex, TargetIconSize);
                if (indexed is not null) return indexed;
            }

            // 4. Highest-resolution Windows Shell icon (256x256 via IShellItemImageFactory)
            if (File.Exists(path))
            {
                BitmapSource? shellBmp = ExtractViaShellItemImageFactory(path, TargetIconSize);
                if (shellBmp is not null) return shellBmp;

                // 5. Fallback: PrivateExtractIcons at 256px (handles .exe/.dll cleanly even if shell cache misses)
                BitmapSource? extracted = ExtractViaPrivateExtractIcons(path, iconIndex, TargetIconSize);
                if (extracted is not null) return extracted;

                // 6. Final Win32 fallback: SHGetFileInfo
                return ExtractViaShGetFileInfo(path);
            }
        }
        catch
        {
            // Never crash on malformed PE/icon/shell items
        }

        return null;
    }

    private static BitmapSource? ExtractPackagedAppBitmap(string aumid, string shellPath)
    {
        // A) IShellItemImageFactory on shell:AppsFolder\<AUMID> gives exact Windows 11 Start-menu tile/logo at 256px
        BitmapSource? fromShell = ExtractViaShellItemImageFactory(shellPath, TargetIconSize);
        if (fromShell is not null)
            return fromShell;

        // B) WinRT AppInfo DisplayInfo.GetLogo
        try
        {
            var appInfo = AppInfo.GetFromAppUserModelId(aumid);
            if (appInfo is not null)
            {
                var logoRef = appInfo.DisplayInfo.GetLogo(new Windows.Foundation.Size(TargetIconSize, TargetIconSize));
                if (logoRef is not null)
                {
                    using var randomStream = logoRef.OpenReadAsync().AsTask().GetAwaiter().GetResult();
                    using var netStream = randomStream.AsStreamForRead();
                    using var ms = new MemoryStream();
                    netStream.CopyTo(ms);
                    if (ms.Length > 0)
                    {
                        ms.Position = 0;
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.DecodePixelWidth = TargetIconSize;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp;
                    }
                }

                // C) AppxManifest.xml fallback (Square150x150Logo / Square44x44Logo highest scale)
                string? installPath = appInfo.Package?.InstalledLocation?.Path;
                if (!string.IsNullOrWhiteSpace(installPath))
                {
                    BitmapSource? manifestLogo = TryLoadAppxManifestLogo(installPath);
                    if (manifestLogo is not null)
                        return manifestLogo;
                }
            }
        }
        catch
        {
            // Continue safely
        }

        return null;
    }

    private static BitmapSource? TryLoadAppxManifestLogo(string packageInstallPath)
    {
        try
        {
            string manifestPath = Path.Combine(packageInstallPath, "AppxManifest.xml");
            if (!File.Exists(manifestPath))
                return null;

            XDocument doc = XDocument.Load(manifestPath);
            var visualElements = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "VisualElements");
            if (visualElements is null) return null;

            string[] candidateAttrs = ["Square150x150Logo", "Square44x44Logo", "Logo"];
            foreach (string attrName in candidateAttrs)
            {
                string? relPath = visualElements.Attribute(attrName)?.Value;
                if (string.IsNullOrWhiteSpace(relPath)) continue;

                string fullBase = Path.Combine(packageInstallPath, relPath.Replace('/', '\\'));
                string? bestFile = FindBestScaleAsset(fullBase);
                if (!string.IsNullOrWhiteSpace(bestFile))
                {
                    BitmapSource? bmp = TryLoadBitmapFromFile(bestFile, TargetIconSize);
                    if (bmp is not null) return bmp;
                }
            }
        }
        catch
        {
            // Ignore malformed manifests
        }

        return null;
    }

    private static string? FindBestScaleAsset(string baseAssetPath)
    {
        string? dir = Path.GetDirectoryName(baseAssetPath);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return File.Exists(baseAssetPath) ? baseAssetPath : null;

        string stem = Path.GetFileNameWithoutExtension(baseAssetPath);
        string ext = Path.GetExtension(baseAssetPath);

        // Prefer unplated high-res targetsize or highest scale PNGs (e.g., .targetsize-256_altform-unplated.png, .scale-400.png, .scale-200.png)
        string[] preferredSuffixes =
        [
            ".targetsize-256_altform-unplated",
            ".targetsize-256",
            ".scale-400",
            ".scale-200",
            ".targetsize-96_altform-unplated",
            ".targetsize-96",
            ".scale-150",
            ".scale-125",
            ".scale-100",
            ""
        ];

        foreach (string suffix in preferredSuffixes)
        {
            string candidate = Path.Combine(dir, $"{stem}{suffix}{ext}");
            if (File.Exists(candidate))
                return candidate;
        }

        try
        {
            return Directory.EnumerateFiles(dir, $"{stem}*{ext}")
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
        }
        catch
        {
            return File.Exists(baseAssetPath) ? baseAssetPath : null;
        }
    }

    private static BitmapSource? ExtractViaShellItemImageFactory(string parsingName, int sizePx)
    {
        IShellItemImageFactory? factory = null;
        IntPtr hBitmap = IntPtr.Zero;
        try
        {
            int hr = SHCreateItemFromParsingName(parsingName, IntPtr.Zero, IidShellItemImageFactory, out factory);
            if (hr != 0 || factory is null)
                return null;

            var sz = new SIZE { cx = sizePx, cy = sizePx };
            hr = factory.GetImage(sz, SIIGBF.IconOnly | SIIGBF.BiggerSizeOk, out hBitmap);
            if (hr != 0 || hBitmap == IntPtr.Zero)
            {
                hr = factory.GetImage(sz, SIIGBF.ResizeToFit, out hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero)
                    return null;
            }

            BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hBitmap != IntPtr.Zero)
                DeleteObject(hBitmap);
            if (factory is not null)
                Marshal.FinalReleaseComObject(factory);
        }
    }

    private static BitmapSource? ExtractViaPrivateExtractIcons(string filePath, int iconIndex, int sizePx)
    {
        IntPtr[] icons = new IntPtr[1];
        uint[] ids = new uint[1];
        uint count = PrivateExtractIcons(filePath, iconIndex, sizePx, sizePx, icons, ids, 1, 0);
        if (count == 0 || icons[0] == IntPtr.Zero)
            return null;

        try
        {
            BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(
                icons[0],
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            DestroyIcon(icons[0]);
        }
    }

    private static BitmapSource? ExtractViaShGetFileInfo(string filePath)
    {
        var shfi = new SHFILEINFO();
        IntPtr result = SHGetFileInfo(filePath, 0, ref shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
        if (result == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
            return null;

        try
        {
            BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(
                shfi.hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            DestroyIcon(shfi.hIcon);
        }
    }

    private static BitmapSource? TryLoadBitmapFromFile(string filePath, int decodeWidth)
    {
        try
        {
            if (!File.Exists(filePath)) return null;

            byte[] bytes = File.ReadAllBytes(filePath);
            if (bytes.Length == 0) return null;

            using var ms = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = decodeWidth;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static void TrySaveBitmapToDisk(BitmapSource bitmap, string cachePath)
    {
        try
        {
            Directory.CreateDirectory(DiskCacheDir);
            string tempPath = cachePath + ".tmp";
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(fs);
            }
            File.Move(tempPath, cachePath, overwrite: true);
        }
        catch
        {
            // Cache write failures must never break icon display
        }
    }

    private static long GetFileStampTicks(string path)
    {
        try
        {
            if (File.Exists(path))
                return File.GetLastWriteTimeUtc(path).Ticks;
        }
        catch { }
        return 0;
    }

    private static string GetDiskCachePath(string cacheKey)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey.ToLowerInvariant()));
        string hex = Convert.ToHexString(hash)[..24];
        return Path.Combine(DiskCacheDir, hex + ".png");
    }

    private static string GuessNameFromPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "A";
        if (path.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
            return MediaArtworkHelper.FormatAppName(path[@"shell:AppsFolder\".Length..]);
        return Path.GetFileNameWithoutExtension(path);
    }

    /// <summary>
    /// Neutral frosted glass tile with the app's first letter — used ONLY when native extraction fails.
    /// </summary>
    public static ImageSource CreateNeutralInitialFallback(string appName)
    {
        char initial = 'A';
        foreach (char ch in appName ?? string.Empty)
        {
            if (char.IsLetterOrDigit(ch))
            {
                initial = char.ToUpperInvariant(ch);
                break;
            }
        }

        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            var rect = new Rect(0, 0, 128, 128);
            var bg = new LinearGradientBrush(
                Color.FromArgb(210, 62, 74, 92),
                Color.FromArgb(220, 34, 42, 54),
                new Point(0, 0),
                new Point(1, 1));
            bg.Freeze();
            dc.DrawRoundedRectangle(bg, null, rect, 28, 28);

            var rim = new Pen(new SolidColorBrush(Color.FromArgb(95, 226, 240, 255)), 2.5);
            rim.Freeze();
            dc.DrawRoundedRectangle(null, rim, new Rect(1.5, 1.5, 125, 125), 27, 27);

            var textBrush = new SolidColorBrush(Color.FromArgb(240, 242, 248, 255));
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
                58,
                textBrush,
                1.0);

            double x = (128.0 - formatted.Width) / 2.0;
            double y = (128.0 - formatted.Height) / 2.0;
            dc.DrawText(formatted, new Point(x, y));
        }

        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }
}
