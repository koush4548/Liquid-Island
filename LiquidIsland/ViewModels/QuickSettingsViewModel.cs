using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class QuickSettingsViewModel : ObservableObject
{
    private readonly IQuickSettingsService _quickSettingsService;

    public ObservableCollection<QuickSettingAction> Actions { get; } = new();

    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isAddingCustom;
    [ObservableProperty] private string _customLabel = string.Empty;
    [ObservableProperty] private string _customTarget = "ms-settings:";

    public QuickSettingsViewModel(IQuickSettingsService quickSettingsService)
    {
        _quickSettingsService = quickSettingsService;
    }

    public async Task LoadAsync()
    {
        var items = await _quickSettingsService.LoadAsync();
        Actions.Clear();
        foreach (var item in items)
            Actions.Add(item);
    }

    [RelayCommand]
    private void RunAction(QuickSettingAction? action)
    {
        if (action is null) return;
        var (success, message) = _quickSettingsService.Execute(action);
        ErrorMessage = success ? string.Empty : message;
    }

    [RelayCommand]
    private void ToggleAddCustom()
    {
        ErrorMessage = string.Empty;
        IsAddingCustom = !IsAddingCustom;
    }

    [RelayCommand]
    private async Task AddCustomShortcutAsync()
    {
        string label = CustomLabel.Trim();
        string target = CustomTarget.Trim();

        if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(target))
        {
            ErrorMessage = "Enter both a short name and an ms-settings: URI or executable.";
            return;
        }

        Actions.Add(new QuickSettingAction
        {
            Label = label,
            Description = $"Open {target} (Windows page or utility)",
            TargetUriOrExe = target,
            Glyph = "\uE71B",
            IsCustom = true
        });

        await _quickSettingsService.SaveCustomAsync(Actions);
        CustomLabel = string.Empty;
        CustomTarget = "ms-settings:";
        IsAddingCustom = false;
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private async Task RemoveCustomShortcutAsync(QuickSettingAction? action)
    {
        if (action is null || !action.IsCustom) return;
        Actions.Remove(action);
        await _quickSettingsService.SaveCustomAsync(Actions);
        ErrorMessage = string.Empty;
    }
}
