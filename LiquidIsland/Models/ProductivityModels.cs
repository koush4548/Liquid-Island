namespace LiquidIsland.Models;

public enum NotificationSourceKind
{
    WindowsNative,
    AppGenerated
}

public sealed class NotificationItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public uint? NativeNotificationId { get; set; }
    public string AppName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
    public NotificationSourceKind SourceKind { get; set; }
    public bool IsRead { get; set; }
}

public enum FocusPhase
{
    Idle,
    Work,
    ShortBreak,
    LongBreak
}

public sealed record FocusTimerSnapshot(
    FocusPhase Phase,
    TimeSpan Remaining,
    TimeSpan TotalDuration,
    bool IsRunning,
    int CompletedWorkSessions);

public sealed class ClipboardEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = string.Empty;
    public string Preview => Text.Replace('\r', ' ').Replace('\n', ' ').Trim();
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.Now;
    public bool IsPinned { get; set; }
}

public sealed class QuickNoteItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "Untitled Note";
    public string Content { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}

public sealed class QuickSettingAction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Label { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string TargetUriOrExe { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string Glyph { get; set; } = "\uE713";
    public bool IsCustom { get; set; }
}
