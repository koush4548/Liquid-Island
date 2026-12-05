using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Configuration;
using LiquidIsland.Models;
using LiquidIsland.Native;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IThemeService _themeService;
    private readonly IStartupService _startupService;
    private readonly ISystemMonitorService _systemMonitorService;

    public ObservableCollection<MonitorInfo> Monitors { get; } = new();
    public IReadOnlyList<ThemePreference> ThemeOptions { get; } = Enum.GetValues<ThemePreference>();
    public IReadOnlyList<AnimationQuality> QualityOptions { get; } = Enum.GetValues<AnimationQuality>();
    public IReadOnlyList<string> AccentPresets { get; } =
    [
        "#7AB8FF", "#9AD8FF", "#A5B4FC", "#6EE7B7", "#FCD34D", "#FDA4AF", "#E2E8F0"
    ];

    public AppSettings Model => _settingsService.Current;

    [ObservableProperty] private MonitorInfo? _selectedMonitor;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public SettingsViewModel(
        ISettingsService settingsService,
        IThemeService themeService,
        IStartupService startupService,
        ISystemMonitorService systemMonitorService)
    {
        _settingsService = settingsService;
        _themeService = themeService;
        _startupService = startupService;
        _systemMonitorService = systemMonitorService;

        Model.StartWithWindows = _startupService.IsEnabled();
        RefreshMonitors();
    }

    public void SetHotkeyConflictWarning(string? warning)
    {
        if (!string.IsNullOrWhiteSpace(warning))
            StatusMessage = warning;
    }

    partial void OnSelectedMonitorChanged(MonitorInfo? value)
    {
        if (value is not null && Model.PreferredMonitorDeviceName != value.DeviceName)
        {
            Model.PreferredMonitorDeviceName = value.DeviceName;
            _ = SaveAndApplyAsync();
        }
    }

    [RelayCommand]
    public void RefreshMonitors()
    {
        Monitors.Clear();
        foreach (var m in MonitorInterop.GetMonitors())
            Monitors.Add(m);

        SelectedMonitor = Monitors.FirstOrDefault(m => m.DeviceName == Model.PreferredMonitorDeviceName)
                          ?? Monitors.FirstOrDefault(m => m.IsPrimary)
                          ?? Monitors.FirstOrDefault();
    }

    [RelayCommand]
    private async Task SelectAccentAsync(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return;
        Model.AccentColorHex = hex;
        OnPropertyChanged(nameof(Model));
        await SaveAndApplyAsync();
    }

    [RelayCommand]
    private async Task ApplyHotkeyPresetAsync(string? preset)
    {
        switch (preset)
        {
            case "Ctrl+Alt+Space":
                Model.HotkeyModifiers = 0x0002 | 0x0001; Model.HotkeyVirtualKey = 0x20; Model.HotkeyDisplayText = "Ctrl + Alt + Space"; break;
            case "Ctrl+Shift+Space":
                Model.HotkeyModifiers = 0x0002 | 0x0004; Model.HotkeyVirtualKey = 0x20; Model.HotkeyDisplayText = "Ctrl + Shift + Space"; break;
            case "Alt+Backquote":
                Model.HotkeyModifiers = 0x0001; Model.HotkeyVirtualKey = 0xC0; Model.HotkeyDisplayText = "Alt + `"; break;
        }
        OnPropertyChanged(nameof(Model));
        await SaveAndApplyAsync();
    }

    [RelayCommand]
    public async Task SaveAndApplyAsync()
    {
        bool startupOk = _startupService.SetEnabled(Model.StartWithWindows);
        _themeService.ApplyTheme(Model);
        _systemMonitorService.UpdateInterval(Model.TelemetryRefreshIntervalMs, Model.ResourceSavingMode);
        await _settingsService.SaveAsync();
        StatusMessage = startupOk
            ? $"Settings saved ({DateTime.Now:HH:mm:ss})"
            : "Settings saved, but Windows startup registry could not be updated.";
    }

    [RelayCommand]
    private async Task ResetDefaultsAsync()
    {
        await _settingsService.ResetDefaultsAsync();
        _startupService.SetEnabled(Model.StartWithWindows);
        _themeService.ApplyTheme(Model);
        _systemMonitorService.UpdateInterval(Model.TelemetryRefreshIntervalMs, Model.ResourceSavingMode);
        OnPropertyChanged(nameof(Model));
        RefreshMonitors();
        StatusMessage = "Restored default neutral Liquid Glass settings.";
    }
}
