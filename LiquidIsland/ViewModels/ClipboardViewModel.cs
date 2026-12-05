using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class ClipboardViewModel : ObservableObject
{
    private readonly IClipboardService _clipboardService;
    private readonly ISettingsService _settingsService;

    public ObservableCollection<ClipboardEntry> FilteredEntries { get; } = new();

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _isMonitoringEnabled;
    [ObservableProperty] private string _statusText = string.Empty;

    public ClipboardViewModel(IClipboardService clipboardService, ISettingsService settingsService)
    {
        _clipboardService = clipboardService;
        _settingsService = settingsService;
        _isMonitoringEnabled = settingsService.Current.ClipboardMonitoringEnabled;

        _clipboardService.HistoryChanged += (_, _) => Refresh();
        _settingsService.SettingsChanged += (_, s) =>
        {
            IsMonitoringEnabled = s.ClipboardMonitoringEnabled;
            _clipboardService.ApplySettings(
                s.ClipboardMonitoringEnabled,
                s.ClipboardMaxItems,
                s.PersistClipboardLocally,
                s.IgnoreSensitiveClipboardContent);
        };
    }

    partial void OnSearchQueryChanged(string value) => Refresh();

    public async Task LoadAsync()
    {
        var s = _settingsService.Current;
        _clipboardService.ApplySettings(
            s.ClipboardMonitoringEnabled,
            s.ClipboardMaxItems,
            s.PersistClipboardLocally,
            s.IgnoreSensitiveClipboardContent);
        await _clipboardService.LoadAsync();
        Refresh();
    }

    private void Refresh()
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            string q = SearchQuery.Trim();
            FilteredEntries.Clear();
            foreach (var entry in _clipboardService.Entries)
            {
                if (string.IsNullOrEmpty(q) || entry.Text.Contains(q, StringComparison.OrdinalIgnoreCase))
                    FilteredEntries.Add(entry);
            }
        });
    }

    [RelayCommand]
    private async Task ToggleMonitoringAsync()
    {
        var s = _settingsService.Current;
        s.ClipboardMonitoringEnabled = !s.ClipboardMonitoringEnabled;
        IsMonitoringEnabled = s.ClipboardMonitoringEnabled;
        await _settingsService.SaveAsync();
        StatusText = IsMonitoringEnabled ? "Clipboard monitoring active (local only)." : "Clipboard monitoring paused.";
    }

    [RelayCommand]
    private void CopyItem(ClipboardEntry? entry)
    {
        if (entry is null) return;
        bool ok = _clipboardService.CopyToClipboard(entry);
        StatusText = ok ? "Copied back to clipboard." : "Clipboard is locked by another app — try again.";
    }

    [RelayCommand] private void TogglePin(ClipboardEntry? entry) { if (entry is not null) _clipboardService.TogglePin(entry.Id); }
    [RelayCommand] private void DeleteItem(ClipboardEntry? entry) { if (entry is not null) _clipboardService.Remove(entry.Id); }
    [RelayCommand] private void ClearUnpinned() { _clipboardService.ClearUnpinned(); StatusText = "Cleared unpinned items."; }
    [RelayCommand] private void ClearAll() { _clipboardService.ClearAll(); StatusText = "Cleared all clipboard history."; }
}
