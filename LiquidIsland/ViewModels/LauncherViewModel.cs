using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Helpers;
using LiquidIsland.Models;
using LiquidIsland.Services;
using Microsoft.Win32;

namespace LiquidIsland.ViewModels;

public sealed partial class LauncherViewModel : ObservableObject
{
    private readonly ILauncherService _launcherService;
    private readonly List<LauncherAppItem> _allItems = new();

    public ObservableCollection<LauncherAppItem> FilteredItems { get; } = new();
    public ObservableCollection<string> Categories { get; } = new() { "All" };
    public ObservableCollection<DiscoveredAppInfo> DiscoveredApps { get; } = new();

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _selectedCategory = "All";
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isErrorStatus;

    // Inline editor panel state
    [ObservableProperty] private bool _isEditorOpen;
    [ObservableProperty] private LauncherAppItem? _editingItem;
    [ObservableProperty] private string _editName = string.Empty;
    [ObservableProperty] private string _editTargetPath = string.Empty;
    [ObservableProperty] private string _editArguments = string.Empty;
    [ObservableProperty] private string _editWorkingDirectory = string.Empty;
    [ObservableProperty] private string _editCustomIconPath = string.Empty;
    [ObservableProperty] private string _editCategory = "General";
    [ObservableProperty] private bool _editSingleInstance;

    // Discovered Start Menu apps picker state
    [ObservableProperty] private bool _isDiscoveryOpen;
    [ObservableProperty] private bool _isDiscovering;
    [ObservableProperty] private string _discoverySearch = string.Empty;
    private List<DiscoveredAppInfo> _allDiscovered = new();

    // Script host confirmation guard
    [ObservableProperty] private LauncherAppItem? _pendingConfirmItem;
    [ObservableProperty] private string _pendingConfirmMessage = string.Empty;

    public event EventHandler<string>? AppLaunched;

    public LauncherViewModel(ILauncherService launcherService)
    {
        _launcherService = launcherService;
    }

    partial void OnSearchQueryChanged(string value) => RefreshView();
    partial void OnSelectedCategoryChanged(string value) => RefreshView();
    partial void OnDiscoverySearchChanged(string value) => RefreshDiscoveryList();

    public async Task LoadAsync()
    {
        var loaded = await _launcherService.LoadAsync();
        _allItems.Clear();
        _allItems.AddRange(loaded);
        RefreshCategories();
        RefreshView();
    }

    [RelayCommand]
    private async Task AddAppViaPickerAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Application (.exe or .lnk)",
            Filter = "Applications & Shortcuts (*.exe;*.lnk)|*.exe;*.lnk",
            DereferenceLinks = false
        };

        if (dialog.ShowDialog() != true) return;

        var item = _launcherService.CreateFromFilePath(dialog.FileName);
        if (item is null)
        {
            SetStatus("Could not read the selected file.", isError: true);
            return;
        }

        item.SortOrder = _allItems.Count;
        _allItems.Add(item);
        await PersistAndRefreshAsync();
        SetStatus($"Added '{item.Name}' to launcher.", isError: false);
    }

    [RelayCommand]
    private async Task OpenDiscoveryAsync()
    {
        IsEditorOpen = false;
        IsDiscoveryOpen = true;
        IsDiscovering = true;
        DiscoveredApps.Clear();

        try
        {
            _allDiscovered = (await _launcherService.DiscoverInstalledAppsAsync()).ToList();
            RefreshDiscoveryList();
        }
        catch (Exception ex)
        {
            SetStatus($"Discovery failed: {ex.Message}", isError: true);
        }
        finally
        {
            IsDiscovering = false;
        }
    }

    [RelayCommand]
    private void CloseDiscovery() => IsDiscoveryOpen = false;

    [RelayCommand]
    private async Task AddDiscoveredAppAsync(DiscoveredAppInfo? info)
    {
        if (info is null) return;

        bool isPackaged = info.TargetPath.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase);
        var item = new LauncherAppItem
        {
            Name = info.Name,
            TargetPath = info.TargetPath,
            Arguments = info.Arguments,
            WorkingDirectory = isPackaged
                ? string.Empty
                : (string.IsNullOrWhiteSpace(info.WorkingDirectory)
                    ? (Path.GetDirectoryName(info.TargetPath) ?? string.Empty)
                    : info.WorkingDirectory),
            CustomIconPath = info.CustomIconPath,
            CustomIconIndex = info.CustomIconIndex,
            Category = "General",
            SortOrder = _allItems.Count,
            IsTargetValid = isPackaged || File.Exists(info.TargetPath)
        };

        _allItems.Add(item);
        await PersistAndRefreshAsync();
        SetStatus($"Added '{item.Name}'.", isError: false);

        item.Icon = await IconExtractor.GetIconAsync(
            item.TargetPath,
            item.Name,
            item.CustomIconPath,
            item.CustomIconIndex);
    }

    [RelayCommand]
    private void LaunchApp(LauncherAppItem? item)
    {
        if (item is null) return;
        var result = _launcherService.Launch(item, userConfirmedScriptHost: false);

        if (result.RequiresConfirmation)
        {
            PendingConfirmItem = item;
            PendingConfirmMessage = result.Message;
            return;
        }

        SetStatus(result.Message, isError: !result.Success);
        if (result.Success) AppLaunched?.Invoke(this, item.Name);
        else RefreshView();
    }

    [RelayCommand]
    private void ConfirmScriptHostLaunch()
    {
        if (PendingConfirmItem is null) return;
        var item = PendingConfirmItem;
        PendingConfirmItem = null;
        PendingConfirmMessage = string.Empty;

        var result = _launcherService.Launch(item, userConfirmedScriptHost: true);
        SetStatus(result.Message, isError: !result.Success);
        if (result.Success) AppLaunched?.Invoke(this, item.Name);
    }

    [RelayCommand]
    private void CancelScriptHostLaunch()
    {
        PendingConfirmItem = null;
        PendingConfirmMessage = string.Empty;
    }

    [RelayCommand]
    private void BeginEdit(LauncherAppItem? item)
    {
        if (item is null) return;
        IsDiscoveryOpen = false;
        EditingItem = item;
        EditName = item.Name;
        EditTargetPath = item.TargetPath;
        EditArguments = item.Arguments;
        EditWorkingDirectory = item.WorkingDirectory;
        EditCustomIconPath = item.CustomIconPath;
        EditCategory = string.IsNullOrWhiteSpace(item.Category) ? "General" : item.Category;
        EditSingleInstance = item.SingleInstance;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void BrowseCustomIcon()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Custom Icon",
            Filter = "Icons & Images (*.ico;*.png;*.jpg;*.exe)|*.ico;*.png;*.jpg;*.exe"
        };
        if (dialog.ShowDialog() == true)
            EditCustomIconPath = dialog.FileName;
    }

    [RelayCommand]
    private void BrowseEditTarget()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Target Executable",
            Filter = "Applications & Shortcuts (*.exe;*.lnk)|*.exe;*.lnk",
            DereferenceLinks = false
        };
        if (dialog.ShowDialog() == true)
            EditTargetPath = dialog.FileName;
    }

    [RelayCommand]
    private async Task SaveEditAsync()
    {
        if (EditingItem is null) return;
        if (string.IsNullOrWhiteSpace(EditName) || string.IsNullOrWhiteSpace(EditTargetPath))
        {
            SetStatus("App name and target path are required.", isError: true);
            return;
        }

        var targetItem = EditingItem;
        string prevCustomIcon = targetItem.CustomIconPath;

        targetItem.Name = EditName.Trim();
        targetItem.TargetPath = EditTargetPath.Trim();
        targetItem.Arguments = EditArguments.Trim();
        targetItem.WorkingDirectory = EditWorkingDirectory.Trim();
        targetItem.CustomIconPath = EditCustomIconPath.Trim();
        if (!string.Equals(prevCustomIcon, targetItem.CustomIconPath, StringComparison.OrdinalIgnoreCase))
            targetItem.CustomIconIndex = 0;
        targetItem.Category = string.IsNullOrWhiteSpace(EditCategory) ? "General" : EditCategory.Trim();
        targetItem.SingleInstance = EditSingleInstance;
        targetItem.IsTargetValid = _launcherService.ValidateTarget(targetItem);

        IconExtractor.Invalidate(targetItem.TargetPath);
        if (!string.IsNullOrWhiteSpace(targetItem.CustomIconPath))
            IconExtractor.Invalidate(targetItem.CustomIconPath);

        IsEditorOpen = false;
        EditingItem = null;
        await PersistAndRefreshAsync();
        SetStatus("Saved app changes.", isError: false);

        targetItem.Icon = await IconExtractor.GetIconAsync(
            targetItem.TargetPath,
            targetItem.Name,
            targetItem.CustomIconPath,
            targetItem.CustomIconIndex);
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditorOpen = false;
        EditingItem = null;
    }

    [RelayCommand]
    private async Task TogglePinAsync(LauncherAppItem? item)
    {
        if (item is null) return;
        item.IsPinned = !item.IsPinned;
        await PersistAndRefreshAsync();
    }

    [RelayCommand]
    private async Task MoveUpAsync(LauncherAppItem? item)
    {
        if (item is null) return;
        int idx = _allItems.IndexOf(item);
        if (idx <= 0) return;
        (_allItems[idx - 1], _allItems[idx]) = (_allItems[idx], _allItems[idx - 1]);
        ReindexSortOrder();
        await PersistAndRefreshAsync();
    }

    [RelayCommand]
    private async Task MoveDownAsync(LauncherAppItem? item)
    {
        if (item is null) return;
        int idx = _allItems.IndexOf(item);
        if (idx < 0 || idx >= _allItems.Count - 1) return;
        (_allItems[idx], _allItems[idx + 1]) = (_allItems[idx + 1], _allItems[idx]);
        ReindexSortOrder();
        await PersistAndRefreshAsync();
    }

    [RelayCommand]
    private async Task RemoveAppAsync(LauncherAppItem? item)
    {
        if (item is null) return;
        _allItems.Remove(item);
        ReindexSortOrder();
        await PersistAndRefreshAsync();
        SetStatus($"Removed '{item.Name}'.", isError: false);
    }

    private void ReindexSortOrder()
    {
        for (int i = 0; i < _allItems.Count; i++)
            _allItems[i].SortOrder = i;
    }

    private async Task PersistAndRefreshAsync()
    {
        await _launcherService.SaveAsync(_allItems);
        RefreshCategories();
        RefreshView();
    }

    private void RefreshCategories()
    {
        string current = SelectedCategory;
        var cats = _allItems
            .Select(i => string.IsNullOrWhiteSpace(i.Category) ? "General" : i.Category)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c)
            .ToList();

        Categories.Clear();
        Categories.Add("All");
        foreach (string c in cats) Categories.Add(c);

        SelectedCategory = Categories.Contains(current) ? current : "All";
    }

    private void RefreshView()
    {
        string q = SearchQuery.Trim();
        var filtered = _allItems
            .Where(i => SelectedCategory == "All" || string.Equals(i.Category, SelectedCategory, StringComparison.OrdinalIgnoreCase))
            .Where(i => string.IsNullOrEmpty(q) ||
                        i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        i.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.IsPinned)
            .ThenBy(i => i.SortOrder);

        FilteredItems.Clear();
        foreach (var item in filtered)
            FilteredItems.Add(item);
    }

    private void RefreshDiscoveryList()
    {
        string q = DiscoverySearch.Trim();
        DiscoveredApps.Clear();
        foreach (var app in _allDiscovered
                     .Where(a => string.IsNullOrEmpty(q) || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                     .Take(80))
        {
            DiscoveredApps.Add(app);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsErrorStatus = isError;
    }
}
