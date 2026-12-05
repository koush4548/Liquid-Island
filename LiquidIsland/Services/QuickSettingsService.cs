using System.Diagnostics;
using System.IO;
using System.Text.Json;
using LiquidIsland.Configuration;
using LiquidIsland.Models;

namespace LiquidIsland.Services;

/// <summary>
/// Opens real Windows 11 settings pages (ms-settings: URIs) and system tools via ShellExecute.
/// Never implies a hardware toggle was changed — only opens the corresponding Windows page or utility.
/// </summary>
public sealed class QuickSettingsService : IQuickSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _customPath = Path.Combine(AppSettings.DataDirectory, "quick_shortcuts.json");
    private readonly ILogService _log;

    private static readonly List<QuickSettingAction> BuiltInActions =
    [
        new() { Label = "Wi-Fi", Description = "Open Windows Wi-Fi settings page", TargetUriOrExe = "ms-settings:network-wifi", Glyph = "\uE701" },
        new() { Label = "Bluetooth", Description = "Open Windows Bluetooth & devices page", TargetUriOrExe = "ms-settings:bluetooth", Glyph = "\uE702" },
        new() { Label = "Sound", Description = "Open Windows Sound & output devices page", TargetUriOrExe = "ms-settings:sound", Glyph = "\uE767" },
        new() { Label = "Display", Description = "Open Windows Display & HDR settings page", TargetUriOrExe = "ms-settings:display", Glyph = "\uE7F4" },
        new() { Label = "Settings", Description = "Open Windows Settings home", TargetUriOrExe = "ms-settings:", Glyph = "\uE713" },
        new() { Label = "Files", Description = "Open File Explorer", TargetUriOrExe = "explorer.exe", Glyph = "\uE8B7" },
        new() { Label = "Task Manager", Description = "Open Windows Task Manager", TargetUriOrExe = "taskmgr.exe", Glyph = "\uE9D9" },
        new() { Label = "Calculator", Description = "Open Windows Calculator", TargetUriOrExe = "calc.exe", Glyph = "\uE8EF" },
        new() { Label = "Calendar", Description = "Open Windows Date & Time settings page", TargetUriOrExe = "ms-settings:dateandtime", Glyph = "\uE787" },
        new() { Label = "Snip", Description = "Open Windows Snipping Tool capture", TargetUriOrExe = "ms-screenclip:", Glyph = "\uE7A8" }
    ];

    public QuickSettingsService(ILogService log)
    {
        _log = log;
    }

    public async Task<IReadOnlyList<QuickSettingAction>> LoadAsync(CancellationToken ct = default)
    {
        var result = BuiltInActions
            .Select(a => new QuickSettingAction
            {
                Id = a.Id,
                Label = a.Label,
                Description = a.Description,
                TargetUriOrExe = a.TargetUriOrExe,
                Arguments = a.Arguments,
                Glyph = a.Glyph,
                IsCustom = false
            })
            .ToList();

        try
        {
            if (File.Exists(_customPath))
            {
                string json = await File.ReadAllTextAsync(_customPath, ct).ConfigureAwait(false);
                var custom = JsonSerializer.Deserialize<List<QuickSettingAction>>(json, JsonOptions);
                if (custom is not null)
                {
                    foreach (var c in custom)
                    {
                        c.IsCustom = true;
                        if (string.IsNullOrWhiteSpace(c.Description))
                            c.Description = $"Open {c.TargetUriOrExe}";
                    }
                    result.AddRange(custom);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Error("QuickSettings", "Failed loading custom quick shortcuts", ex);
        }

        return result;
    }

    public async Task SaveCustomAsync(IEnumerable<QuickSettingAction> allActions, CancellationToken ct = default)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            var customOnly = allActions.Where(a => a.IsCustom).ToList();
            string temp = _customPath + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(customOnly, JsonOptions), ct).ConfigureAwait(false);
            File.Move(temp, _customPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.Error("QuickSettings", "Failed saving custom quick shortcuts", ex);
        }
    }

    public (bool Success, string Message) Execute(QuickSettingAction action)
    {
        if (string.IsNullOrWhiteSpace(action.TargetUriOrExe))
            return (false, "Shortcut target is empty.");

        string target = action.TargetUriOrExe.Trim();

        // Allow ms-settings:, ms-screenclip:, standard Windows utilities, or existing local paths
        bool isAllowedUri = target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("ms-screenclip:", StringComparison.OrdinalIgnoreCase) ||
                            target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);

        bool isKnownSystemExe = target.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) ||
                                target.Equals("taskmgr.exe", StringComparison.OrdinalIgnoreCase) ||
                                target.Equals("calc.exe", StringComparison.OrdinalIgnoreCase) ||
                                target.Equals("notepad.exe", StringComparison.OrdinalIgnoreCase) ||
                                target.Equals("mspaint.exe", StringComparison.OrdinalIgnoreCase) ||
                                target.Equals("SnippingTool.exe", StringComparison.OrdinalIgnoreCase);

        if (!isAllowedUri && !isKnownSystemExe && !File.Exists(target))
        {
            string msg = $"Target not found or unsupported: {target}";
            _log.Warn("QuickSettings", msg);
            return (false, msg);
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                Arguments = action.Arguments ?? string.Empty,
                UseShellExecute = true
            });
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            _log.Error("QuickSettings", $"Failed to open '{action.Label}' ({target})", ex);
            return (false, $"Couldn't open {action.Label}: {ex.Message}");
        }
    }
}
