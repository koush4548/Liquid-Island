using LiquidIsland.Models;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace LiquidIsland.Services;

/// <summary>
/// Integrates Windows UserNotificationListener for native OS toast notifications
/// while keeping Liquid Island's own app-generated notifications strictly separated.
/// Gracefully handles denied permissions, unpackaged Win32 identity constraints, and sleep/resume sync.
/// </summary>
public sealed class NotificationService : INotificationService
{
    private readonly ILogService _log;
    private readonly List<NotificationItem> _items = new();
    private readonly object _lock = new();
    private UserNotificationListener? _listener;
    private bool _disposed;

    public event EventHandler? NotificationsUpdated;
    public event EventHandler<NotificationItem>? NotificationReceived;

    public string AccessStatusMessage { get; private set; } = "Checking Windows notification access...";
    public bool IsNativeAccessGranted { get; private set; }

    public IReadOnlyList<NotificationItem> Notifications
    {
        get { lock (_lock) return _items.ToList(); }
    }

    public int UnreadCount
    {
        get { lock (_lock) return _items.Count(n => !n.IsRead); }
    }

    public NotificationService(ILogService log)
    {
        _log = log;
    }

    public async Task InitializeAsync()
    {
        await RequestNativePermissionAsync().ConfigureAwait(false);
    }

    public async Task RefreshNativeAsync()
    {
        if (IsNativeAccessGranted)
            await SyncNativeNotificationsAsync().ConfigureAwait(false);
    }

    public async Task RequestNativePermissionAsync()
    {
        try
        {
            _listener = UserNotificationListener.Current;
            var status = await _listener.RequestAccessAsync();

            switch (status)
            {
                case UserNotificationListenerAccessStatus.Allowed:
                    IsNativeAccessGranted = true;
                    AccessStatusMessage = "Connected to Windows Notification Center.";
                    _listener.NotificationChanged -= OnNativeNotificationChanged;
                    _listener.NotificationChanged += OnNativeNotificationChanged;
                    await SyncNativeNotificationsAsync().ConfigureAwait(false);
                    break;

                case UserNotificationListenerAccessStatus.Denied:
                    IsNativeAccessGranted = false;
                    AccessStatusMessage = "Permission denied. Enable Notification access in Windows Settings → Privacy & Security → Notifications.";
                    _log.Info("Notifications", "UserNotificationListener access denied by user/OS.");
                    break;

                default:
                    IsNativeAccessGranted = false;
                    AccessStatusMessage = "Windows Notification Listener access was not granted. Note: Windows requires MSIX package identity for full native listener access.";
                    break;
            }
        }
        catch (Exception ex)
        {
            IsNativeAccessGranted = false;
            AccessStatusMessage = $"Windows Notification Listener unavailable in unpackaged mode ({ex.GetType().Name}). Package as MSIX to enable native OS notifications; app-generated notifications still work.";
            _log.Info("Notifications", $"UserNotificationListener unavailable: {ex.Message}");
        }

        NotificationsUpdated?.Invoke(this, EventArgs.Empty);
    }

    private void OnNativeNotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        if (_disposed) return;
        _ = SyncNativeNotificationsAsync();
    }

    private async Task SyncNativeNotificationsAsync()
    {
        if (_listener is null || !IsNativeAccessGranted || _disposed) return;

        try
        {
            var nativeList = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            var newlyAdded = new List<NotificationItem>();

            lock (_lock)
            {
                var existingNativeIds = _items
                    .Where(i => i.SourceKind == NotificationSourceKind.WindowsNative && i.NativeNotificationId.HasValue)
                    .Select(i => i.NativeNotificationId!.Value)
                    .ToHashSet();

                foreach (var n in nativeList)
                {
                    if (existingNativeIds.Contains(n.Id)) continue;

                    string appName = n.AppInfo?.DisplayInfo?.DisplayName ?? "Windows";
                    var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                    var textElements = binding?.GetTextElements()?.Select(t => t.Text).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();

                    string title = textElements is { Count: > 0 } ? textElements[0] : appName;
                    string body = textElements is { Count: > 1 } ? string.Join(" — ", textElements.Skip(1)) : string.Empty;

                    var item = new NotificationItem
                    {
                        Id = $"win-{n.Id}",
                        NativeNotificationId = n.Id,
                        AppName = appName,
                        Title = title,
                        Body = body,
                        Timestamp = n.CreationTime,
                        SourceKind = NotificationSourceKind.WindowsNative,
                        IsRead = false
                    };

                    _items.Insert(0, item);
                    newlyAdded.Add(item);
                }

                if (_items.Count > 100)
                    _items.RemoveRange(100, _items.Count - 100);
            }

            foreach (var added in newlyAdded)
                NotificationReceived?.Invoke(this, added);

            NotificationsUpdated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _log.Warn("Notifications", $"Failed syncing native Windows notifications: {ex.Message}");
        }
    }

    public void PushAppNotification(string title, string body, string appName = "Liquid Island")
    {
        var item = new NotificationItem
        {
            AppName = appName,
            Title = title,
            Body = body,
            Timestamp = DateTimeOffset.Now,
            SourceKind = NotificationSourceKind.AppGenerated,
            IsRead = false
        };

        lock (_lock)
        {
            _items.Insert(0, item);
            if (_items.Count > 100)
                _items.RemoveRange(100, _items.Count - 100);
        }

        NotificationReceived?.Invoke(this, item);
        NotificationsUpdated?.Invoke(this, EventArgs.Empty);
    }

    public void MarkAllRead()
    {
        lock (_lock)
        {
            foreach (var item in _items) item.IsRead = true;
        }
        NotificationsUpdated?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(string id)
    {
        uint? nativeId = null;
        lock (_lock)
        {
            var found = _items.FirstOrDefault(i => i.Id == id);
            if (found is not null)
            {
                nativeId = found.NativeNotificationId;
                _items.Remove(found);
            }
        }

        if (nativeId.HasValue && IsNativeAccessGranted && _listener is not null)
        {
            try { _listener.RemoveNotification(nativeId.Value); }
            catch (Exception ex) { _log.Warn("Notifications", $"RemoveNotification failed: {ex.Message}"); }
        }

        NotificationsUpdated?.Invoke(this, EventArgs.Empty);
    }

    public void ClearAll()
    {
        lock (_lock) _items.Clear();
        if (IsNativeAccessGranted && _listener is not null)
        {
            try { _listener.ClearNotifications(); }
            catch (Exception ex) { _log.Warn("Notifications", $"ClearNotifications failed: {ex.Message}"); }
        }
        NotificationsUpdated?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_listener is not null)
        {
            try { _listener.NotificationChanged -= OnNativeNotificationChanged; } catch { }
        }
    }
}
