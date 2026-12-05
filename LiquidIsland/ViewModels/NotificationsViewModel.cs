using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class NotificationsViewModel : ObservableObject
{
    private readonly INotificationService _notificationService;

    public ObservableCollection<NotificationItem> WindowsNotifications { get; } = new();
    public ObservableCollection<NotificationItem> AppNotifications { get; } = new();

    [ObservableProperty] private string _accessStatusMessage = string.Empty;
    [ObservableProperty] private bool _isNativeAccessGranted;
    [ObservableProperty] private int _totalCount;

    public NotificationsViewModel(INotificationService notificationService)
    {
        _notificationService = notificationService;
        _notificationService.NotificationsUpdated += (_, _) => Sync();
        Sync();
    }

    private void Sync()
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            AccessStatusMessage = _notificationService.AccessStatusMessage;
            IsNativeAccessGranted = _notificationService.IsNativeAccessGranted;

            WindowsNotifications.Clear();
            AppNotifications.Clear();

            foreach (var n in _notificationService.Notifications)
            {
                if (n.SourceKind == NotificationSourceKind.WindowsNative)
                    WindowsNotifications.Add(n);
                else
                    AppNotifications.Add(n);
            }

            TotalCount = WindowsNotifications.Count + AppNotifications.Count;
        });
    }

    [RelayCommand] private Task RetryPermissionAsync() => _notificationService.RequestNativePermissionAsync();
    [RelayCommand] private void RemoveNotification(string? id) { if (id is not null) _notificationService.Remove(id); }
    [RelayCommand] private void ClearAll() => _notificationService.ClearAll();

    [RelayCommand]
    private void OpenNotificationSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true }); } catch { }
    }
}
