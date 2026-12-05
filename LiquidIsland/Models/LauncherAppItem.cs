using System.Text.Json.Serialization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace LiquidIsland.Models;

public sealed partial class LauncherAppItem : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public string CustomIconPath { get; set; } = string.Empty;
    public int CustomIconIndex { get; set; }
    public string Category { get; set; } = "General";
    public bool IsPinned { get; set; }
    public bool SingleInstance { get; set; }
    public int SortOrder { get; set; }

    [ObservableProperty]
    [property: JsonIgnore]
    private ImageSource? _icon;

    [ObservableProperty]
    [property: JsonIgnore]
    private bool _isTargetValid = true;
}

public sealed record DiscoveredAppInfo(
    string Name,
    string TargetPath,
    string Arguments,
    string WorkingDirectory,
    string SourceShortcutPath,
    bool IsScriptHostWarning,
    string CustomIconPath = "",
    int CustomIconIndex = 0);

public sealed record LaunchResult(bool Success, string Message, bool RequiresConfirmation = false);
