using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using LiquidIsland.Configuration;
using LiquidIsland.Helpers;
using LiquidIsland.Models;
using LiquidIsland.Native;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace LiquidIsland.Services;

/// <summary>
/// Full native app launcher service supporting .exe, .lnk, and packaged Store apps (shell:AppsFolder\&lt;AUMID&gt;).
/// Discovers installed apps from Start Menu shortcuts, App Paths registry, and Windows AppsFolder packages,
/// and loads 256px cached icons asynchronously without blocking UI startup.
/// </summary>
public sealed class LauncherService : ILauncherService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _storagePath = Path.Combine(AppSettings.DataDirectory, "launcher.json");
    private readonly ILogService _log;

    public LauncherService(ILogService log)
    {
        _log = log;
    }

    public async Task<IReadOnlyList<LauncherAppItem>> LoadAsync(CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(_storagePath))
                return Array.Empty<LauncherAppItem>();

            string json = await File.ReadAllTextAsync(_storagePath, ct).ConfigureAwait(false);
            var items = JsonSerializer.Deserialize<List<LauncherAppItem>>(json, JsonOptions) ?? new();

            var ordered = items
                .OrderByDescending(i => i.IsPinned)
                .ThenBy(i => i.SortOrder)
                .ToList();

            foreach (var item in ordered)
                item.IsTargetValid = ValidateTarget(item);

            // Hydrate high-res icons asynchronously off the UI thread so startup stays instantaneous
            _ = Task.Run(async () =>
            {
                foreach (var item in ordered)
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        var icon = await IconExtractor.GetIconAsync(
                            item.TargetPath,
                            item.Name,
                            item.CustomIconPath,
                            item.CustomIconIndex,
                            ct).ConfigureAwait(false);

                        var dispatcher = Application.Current?.Dispatcher;
                        if (dispatcher is not null)
                            _ = dispatcher.BeginInvoke(() => item.Icon = icon);
                        else
                            item.Icon = icon;
                    }
                    catch (Exception ex)
                    {
                        _log.Warn("Launcher", $"Async icon load failed for '{item.Name}': {ex.Message}");
                    }
                }
            }, ct);

            return ordered;
        }
        catch (Exception ex)
        {
            _log.Error("Launcher", "Failed loading launcher items", ex);
            return Array.Empty<LauncherAppItem>();
        }
    }

    public async Task SaveAsync(IEnumerable<LauncherAppItem> items, CancellationToken ct = default)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            string temp = _storagePath + ".tmp";
            string json = JsonSerializer.Serialize(items.ToList(), JsonOptions);
            await File.WriteAllTextAsync(temp, json, ct).ConfigureAwait(false);
            File.Move(temp, _storagePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.Error("Launcher", "Failed saving launcher items", ex);
        }
    }

    public async Task<IReadOnlyList<DiscoveredAppInfo>> DiscoverInstalledAppsAsync(CancellationToken ct = default)
    {
        return await Task.Run(async () =>
        {
            var results = new List<DiscoveredAppInfo>();
            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Start Menu shortcuts (.lnk) — preserves custom icon locations (e.g. Chrome/Edge profiles)
            DiscoverStartMenuShortcuts(results, seenTargets, ct);

            // 2. Windows App Paths Registry (HKCU + HKLM)
            DiscoverAppPathsRegistry(results, seenTargets, ct);

            // 3. Packaged Store / MSIX Apps (shell:AppsFolder\<AUMID>)
            await DiscoverPackagedAppsAsync(results, seenTargets, ct).ConfigureAwait(false);

            return (IReadOnlyList<DiscoveredAppInfo>)results
                .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, ct).ConfigureAwait(false);
    }

    private static void DiscoverStartMenuShortcuts(
        List<DiscoveredAppInfo> results,
        HashSet<string> seenTargets,
        CancellationToken ct)
    {
        string[] startMenuDirs =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
        ];

        foreach (string root in startMenuDirs)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

            IEnumerable<string> links;
            try
            {
                links = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories);
            }
            catch
            {
                continue;
            }

            foreach (string lnk in links)
            {
                ct.ThrowIfCancellationRequested();
                string name = Path.GetFileNameWithoutExtension(lnk);

                if (name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Readme", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Help", StringComparison.OrdinalIgnoreCase))
                    continue;

                var resolved = ShortcutResolver.Resolve(lnk);
                if (resolved is null || !File.Exists(resolved.TargetPath)) continue;
                if (!resolved.TargetPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                string dedupeKey = $"{resolved.TargetPath}|{resolved.Arguments}";
                if (!seenTargets.Add(dedupeKey)) continue;

                results.Add(new DiscoveredAppInfo(
                    Name: name,
                    TargetPath: resolved.TargetPath,
                    Arguments: resolved.Arguments,
                    WorkingDirectory: resolved.WorkingDirectory,
                    SourceShortcutPath: lnk,
                    IsScriptHostWarning: resolved.IsScriptHost,
                    CustomIconPath: resolved.IconLocationPath,
                    CustomIconIndex: resolved.IconIndex));
            }
        }
    }

    private static void DiscoverAppPathsRegistry(
        List<DiscoveredAppInfo> results,
        HashSet<string> seenTargets,
        CancellationToken ct)
    {
        const string subKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
        RegistryKey[] roots = [Registry.CurrentUser, Registry.LocalMachine];

        foreach (var root in roots)
        {
            try
            {
                using var baseKey = root.OpenSubKey(subKeyPath);
                if (baseKey is null) continue;

                foreach (string exeKeyName in baseKey.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        using var appKey = baseKey.OpenSubKey(exeKeyName);
                        string? rawPath = appKey?.GetValue(null) as string;
                        if (string.IsNullOrWhiteSpace(rawPath)) continue;

                        string target = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
                        if (!File.Exists(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string dedupeKey = $"{target}|";
                        if (!seenTargets.Add(dedupeKey)) continue;

                        string friendlyName = Path.GetFileNameWithoutExtension(target);
                        try
                        {
                            var vi = FileVersionInfo.GetVersionInfo(target);
                            if (!string.IsNullOrWhiteSpace(vi.FileDescription))
                                friendlyName = vi.FileDescription.Trim();
                            else if (!string.IsNullOrWhiteSpace(vi.ProductName))
                                friendlyName = vi.ProductName.Trim();
                        }
                        catch { }

                        results.Add(new DiscoveredAppInfo(
                            Name: friendlyName,
                            TargetPath: target,
                            Arguments: string.Empty,
                            WorkingDirectory: Path.GetDirectoryName(target) ?? string.Empty,
                            SourceShortcutPath: string.Empty,
                            IsScriptHostWarning: ShortcutResolver.IsScriptHostExecutable(target)));
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    private async Task DiscoverPackagedAppsAsync(
        List<DiscoveredAppInfo> results,
        HashSet<string> seenTargets,
        CancellationToken ct)
    {
        try
        {
            var pm = new PackageManager();
            var packages = pm.FindPackagesForUser(string.Empty);

            foreach (var pkg in packages)
            {
                ct.ThrowIfCancellationRequested();
                if (pkg.IsFramework || pkg.IsResourcePackage || pkg.IsOptional)
                    continue;

                try
                {
                    var entries = await pkg.GetAppListEntriesAsync().AsTask(ct).ConfigureAwait(false);
                    foreach (var entry in entries)
                    {
                        string aumid = entry.AppUserModelId;
                        string displayName = entry.DisplayInfo?.DisplayName?.Trim() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(aumid) || string.IsNullOrWhiteSpace(displayName))
                            continue;

                        string shellTarget = $@"shell:AppsFolder\{aumid}";
                        if (!seenTargets.Add(shellTarget))
                            continue;

                        results.Add(new DiscoveredAppInfo(
                            Name: displayName,
                            TargetPath: shellTarget,
                            Arguments: string.Empty,
                            WorkingDirectory: string.Empty,
                            SourceShortcutPath: shellTarget,
                            IsScriptHostWarning: false));
                    }
                }
                catch
                {
                    // Skip protected/system packages without app list entries
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warn("Launcher", $"Packaged app discovery skipped: {ex.Message}");
        }
    }

    public LauncherAppItem? CreateFromFilePath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        string trimmed = filePath.Trim().Trim('"');
        if (IsPackagedShellTarget(trimmed))
        {
            string aumid = trimmed[@"shell:AppsFolder\".Length..];
            var packagedItem = new LauncherAppItem
            {
                Name = MediaArtworkHelper.FormatAppName(aumid),
                TargetPath = trimmed,
                Category = "General",
                IsTargetValid = true
            };
            _ = HydrateIconAsync(packagedItem);
            return packagedItem;
        }

        if (!File.Exists(trimmed))
            return null;

        string ext = Path.GetExtension(trimmed).ToLowerInvariant();
        string targetPath = trimmed;
        string args = string.Empty;
        string workDir = Path.GetDirectoryName(trimmed) ?? string.Empty;
        string name = Path.GetFileNameWithoutExtension(trimmed);
        string customIconPath = string.Empty;
        int customIconIndex = 0;

        if (ext == ".lnk")
        {
            var resolved = ShortcutResolver.Resolve(trimmed);
            if (resolved is not null && File.Exists(resolved.TargetPath))
            {
                targetPath = resolved.TargetPath;
                args = resolved.Arguments;
                workDir = string.IsNullOrWhiteSpace(resolved.WorkingDirectory)
                    ? (Path.GetDirectoryName(resolved.TargetPath) ?? string.Empty)
                    : resolved.WorkingDirectory;

                if (!string.IsNullOrWhiteSpace(resolved.IconLocationPath) && File.Exists(resolved.IconLocationPath))
                {
                    customIconPath = resolved.IconLocationPath;
                    customIconIndex = resolved.IconIndex;
                }
            }
        }

        var item = new LauncherAppItem
        {
            Name = name,
            TargetPath = targetPath,
            Arguments = args,
            WorkingDirectory = workDir,
            CustomIconPath = customIconPath,
            CustomIconIndex = customIconIndex,
            Category = "General",
            IsTargetValid = File.Exists(targetPath)
        };

        _ = HydrateIconAsync(item);
        return item;
    }

    public bool ValidateTarget(LauncherAppItem item)
    {
        if (string.IsNullOrWhiteSpace(item.TargetPath)) return false;
        string expanded = Environment.ExpandEnvironmentVariables(item.TargetPath.Trim().Trim('"'));
        if (IsPackagedShellTarget(expanded))
            return expanded.Length > @"shell:AppsFolder\".Length;
        return File.Exists(expanded);
    }

    public LaunchResult Launch(LauncherAppItem item, bool userConfirmedScriptHost = false)
    {
        if (string.IsNullOrWhiteSpace(item.TargetPath))
            return new LaunchResult(false, "Target path is empty.");

        string expandedPath = Environment.ExpandEnvironmentVariables(item.TargetPath.Trim().Trim('"'));

        // Packaged Store / MSIX app target (shell:AppsFolder\<AUMID>)
        if (IsPackagedShellTarget(expandedPath))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = expandedPath,
                    UseShellExecute = true
                });
                item.IsTargetValid = true;
                return new LaunchResult(true, $"Launched {item.Name}");
            }
            catch (Exception ex)
            {
                _log.Error("Launcher", $"Failed launching packaged app '{item.Name}' ({expandedPath})", ex);
                return new LaunchResult(false, $"Failed to launch '{item.Name}': {ex.Message}");
            }
        }

        if (!File.Exists(expandedPath))
        {
            item.IsTargetValid = false;
            _log.Warn("Launcher", $"Missing launcher target: {expandedPath}");
            return new LaunchResult(false, $"Target file no longer exists: {expandedPath}");
        }

        string ext = Path.GetExtension(expandedPath).ToLowerInvariant();
        if (ext is not (".exe" or ".lnk"))
            return new LaunchResult(false, $"Unsupported target type '{ext}'. Only .exe, .lnk, and Store apps are allowed.");

        bool isScriptHost = ShortcutResolver.IsScriptHostExecutable(expandedPath);
        if (ext == ".lnk")
        {
            var resolved = ShortcutResolver.Resolve(expandedPath);
            if (resolved is not null && resolved.IsScriptHost)
                isScriptHost = true;
        }

        if (isScriptHost && !userConfirmedScriptHost)
        {
            return new LaunchResult(
                false,
                $"'{item.Name}' targets a Windows script/command host ({Path.GetFileName(expandedPath)}). Confirm launch?",
                RequiresConfirmation: true);
        }

        if (item.SingleInstance && ext == ".exe" && TryFocusExistingInstance(expandedPath))
        {
            return new LaunchResult(true, $"Switched to running instance of {item.Name}.");
        }

        try
        {
            string workDir = !string.IsNullOrWhiteSpace(item.WorkingDirectory) && Directory.Exists(item.WorkingDirectory)
                ? item.WorkingDirectory
                : (Path.GetDirectoryName(expandedPath) ?? string.Empty);

            var psi = new ProcessStartInfo
            {
                FileName = expandedPath,
                Arguments = item.Arguments ?? string.Empty,
                WorkingDirectory = workDir,
                UseShellExecute = ext == ".lnk"
            };

            Process.Start(psi);
            item.IsTargetValid = true;
            return new LaunchResult(true, $"Launched {item.Name}");
        }
        catch (Exception ex)
        {
            _log.Error("Launcher", $"Failed launching '{item.Name}' ({expandedPath})", ex);
            return new LaunchResult(false, $"Failed to launch '{item.Name}': {ex.Message}");
        }
    }

    private async Task HydrateIconAsync(LauncherAppItem item)
    {
        try
        {
            var icon = await IconExtractor.GetIconAsync(
                item.TargetPath,
                item.Name,
                item.CustomIconPath,
                item.CustomIconIndex).ConfigureAwait(false);

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is not null)
                _ = dispatcher.BeginInvoke(() => item.Icon = icon);
            else
                item.Icon = icon;
        }
        catch (Exception ex)
        {
            _log.Warn("Launcher", $"Icon extraction failed for '{item.Name}': {ex.Message}");
        }
    }

    private static bool IsPackagedShellTarget(string path) =>
        path.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase);

    private static bool TryFocusExistingInstance(string fullExePath)
    {
        try
        {
            string normalizedTarget = Path.GetFullPath(fullExePath);
            string procName = Path.GetFileNameWithoutExtension(normalizedTarget);

            foreach (var proc in Process.GetProcessesByName(procName))
            {
                using (proc)
                {
                    try
                    {
                        string? procPath = proc.MainModule?.FileName;
                        if (procPath is null || !string.Equals(Path.GetFullPath(procPath), normalizedTarget, StringComparison.OrdinalIgnoreCase))
                            continue;

                        IntPtr hwnd = proc.MainWindowHandle;
                        if (hwnd != IntPtr.Zero)
                        {
                            if (Win32Native.IsIconic(hwnd))
                                Win32Native.ShowWindow(hwnd, Win32Native.SW_RESTORE);
                            Win32Native.SetForegroundWindow(hwnd);
                            return true;
                        }
                    }
                    catch
                    {
                        // Access denied on elevated process
                    }
                }
            }
        }
        catch { }

        return false;
    }
}
