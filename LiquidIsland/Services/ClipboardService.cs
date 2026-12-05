using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using LiquidIsland.Configuration;
using LiquidIsland.Helpers;
using LiquidIsland.Models;
using LiquidIsland.Native;

namespace LiquidIsland.Services;

/// <summary>
/// Local-only Windows clipboard history service using AddClipboardFormatListener (WM_CLIPBOARDUPDATE).
/// Retries transient Win32 clipboard locks (CLIPBRD_E_CANT_OPEN) without crashing or dropping copies,
/// serializes disk writes safely, and filters sensitive credentials.
/// </summary>
public sealed class ClipboardService : IClipboardService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly int[] LockRetryDelaysMs = [35, 80, 160];

    private readonly string _storagePath = Path.Combine(AppSettings.DataDirectory, "clipboard.json");
    private readonly List<ClipboardEntry> _entries = new();
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly ILogService _log;

    private IntPtr _hwnd;
    private HwndSource? _source;
    private bool _listening;
    private bool _monitoringEnabled = true;
    private int _maxItems = 40;
    private bool _persistLocally = true;
    private bool _ignoreSensitive = true;
    private string? _suppressNextCaptureText;
    private bool _disposed;

    public event EventHandler? HistoryChanged;
    public IReadOnlyList<ClipboardEntry> Entries => _entries.ToList();

    public ClipboardService(ILogService log)
    {
        _log = log;
    }

    public void AttachWindow(IntPtr hwnd)
    {
        DetachWindow();
        if (hwnd == IntPtr.Zero || _disposed) return;

        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
        if (_monitoringEnabled)
        {
            _listening = Win32Native.AddClipboardFormatListener(_hwnd);
            if (!_listening)
                _log.Warn("Clipboard", "AddClipboardFormatListener failed on AttachWindow.");
        }
    }

    public void DetachWindow()
    {
        if (_listening && _hwnd != IntPtr.Zero)
        {
            Win32Native.RemoveClipboardFormatListener(_hwnd);
            _listening = false;
        }
        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
        _hwnd = IntPtr.Zero;
    }

    public void ApplySettings(bool monitoringEnabled, int maxItems, bool persistLocally, bool ignoreSensitive)
    {
        _monitoringEnabled = monitoringEnabled;
        _maxItems = Math.Clamp(maxItems, 5, 200);
        _persistLocally = persistLocally;
        _ignoreSensitive = ignoreSensitive;

        if (_hwnd != IntPtr.Zero)
        {
            if (_monitoringEnabled && !_listening)
                _listening = Win32Native.AddClipboardFormatListener(_hwnd);
            else if (!_monitoringEnabled && _listening)
            {
                Win32Native.RemoveClipboardFormatListener(_hwnd);
                _listening = false;
            }
        }

        TrimToLimit();
        if (!_persistLocally && File.Exists(_storagePath))
        {
            try { File.Delete(_storagePath); }
            catch (Exception ex) { _log.Warn("Clipboard", $"Could not delete local clipboard cache: {ex.Message}"); }
        }
        else
        {
            _ = SaveAsync();
        }
    }

    public async Task LoadAsync()
    {
        if (!_persistLocally || !File.Exists(_storagePath)) return;
        try
        {
            string json = await File.ReadAllTextAsync(_storagePath).ConfigureAwait(false);
            var loaded = JsonSerializer.Deserialize<List<ClipboardEntry>>(json, JsonOptions);
            if (loaded is not null)
            {
                _entries.Clear();
                _entries.AddRange(loaded.OrderByDescending(e => e.IsPinned).ThenByDescending(e => e.CapturedAt));
                TrimToLimit();
                HistoryChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            _log.Error("Clipboard", "Failed loading persisted clipboard history", ex);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Native.WM_CLIPBOARDUPDATE && _monitoringEnabled && !_disposed)
        {
            _ = CaptureWithRetryAsync();
        }
        return IntPtr.Zero;
    }

    private async Task CaptureWithRetryAsync()
    {
        for (int attempt = 0; attempt <= LockRetryDelaysMs.Length; attempt++)
        {
            if (_disposed || !_monitoringEnabled) return;

            try
            {
                if (!Clipboard.ContainsText()) return;
                if (_ignoreSensitive && SensitiveDataFilter.HasExcludedClipboardMetadata()) return;

                string text = Clipboard.GetText();
                ProcessCapturedText(text);
                return;
            }
            catch (COMException) when (attempt < LockRetryDelaysMs.Length)
            {
                // Another app temporarily holds the Win32 clipboard open — back off briefly on UI dispatcher
                await Task.Delay(LockRetryDelaysMs[attempt]);
            }
            catch (ExternalException) when (attempt < LockRetryDelaysMs.Length)
            {
                await Task.Delay(LockRetryDelaysMs[attempt]);
            }
            catch (Exception ex)
            {
                _log.Warn("Clipboard", $"Clipboard capture skipped after lock/error: {ex.Message}");
                return;
            }
        }
    }

    private void ProcessCapturedText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        if (_suppressNextCaptureText is not null && string.Equals(text, _suppressNextCaptureText, StringComparison.Ordinal))
        {
            _suppressNextCaptureText = null;
            return;
        }

        if (_ignoreSensitive && SensitiveDataFilter.LooksSensitive(text))
            return;

        if (text.Length > 20_000)
            text = text[..20_000];

        var existing = _entries.FirstOrDefault(e => string.Equals(e.Text, text, StringComparison.Ordinal));
        if (existing is not null)
        {
            existing.CapturedAt = DateTimeOffset.Now;
        }
        else
        {
            _entries.Insert(0, new ClipboardEntry
            {
                Text = text,
                CapturedAt = DateTimeOffset.Now
            });
        }

        SortAndTrim();
        _ = SaveAsync();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool CopyToClipboard(ClipboardEntry entry)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                _suppressNextCaptureText = entry.Text;
                Clipboard.SetDataObject(entry.Text, true);
                return true;
            }
            catch (COMException) when (attempt < 3)
            {
                Thread.Sleep(25 * (attempt + 1));
            }
            catch (Exception ex)
            {
                _log.Warn("Clipboard", $"Failed writing item to clipboard: {ex.Message}");
                return false;
            }
        }

        _log.Warn("Clipboard", "Clipboard remained locked while trying to copy item.");
        return false;
    }

    public void TogglePin(Guid id)
    {
        var item = _entries.FirstOrDefault(e => e.Id == id);
        if (item is null) return;
        item.IsPinned = !item.IsPinned;
        SortAndTrim();
        _ = SaveAsync();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(Guid id)
    {
        if (_entries.RemoveAll(e => e.Id == id) > 0)
        {
            _ = SaveAsync();
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ClearUnpinned()
    {
        _entries.RemoveAll(e => !e.IsPinned);
        _ = SaveAsync();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearAll()
    {
        _entries.Clear();
        _ = SaveAsync();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SortAndTrim()
    {
        var sorted = _entries.OrderByDescending(e => e.IsPinned).ThenByDescending(e => e.CapturedAt).ToList();
        _entries.Clear();
        _entries.AddRange(sorted);
        TrimToLimit();
    }

    private void TrimToLimit()
    {
        while (_entries.Count > _maxItems)
        {
            int idx = _entries.FindLastIndex(e => !e.IsPinned);
            if (idx < 0) break;
            _entries.RemoveAt(idx);
        }
    }

    private async Task SaveAsync()
    {
        if (!_persistLocally || _disposed) return;

        List<ClipboardEntry> snapshot = _entries.ToList();
        await _ioLock.WaitAsync().ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            string temp = _storagePath + ".tmp";
            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            await File.WriteAllTextAsync(temp, json).ConfigureAwait(false);
            File.Move(temp, _storagePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.Error("Clipboard", "Failed saving clipboard history", ex);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DetachWindow();
        _ioLock.Dispose();
    }
}
