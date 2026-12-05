using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace LiquidIsland.Native;

/// <summary>
/// Registers system-wide hotkeys via Win32 RegisterHotKey with explicit conflict reporting:
/// 1) Configurable expand/collapse hotkey (default Ctrl+Alt+Space)
/// 2) Dedicated Alt+Ctrl+I hotkey to enable/disable (show/hide) the Dynamic Island
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private const int ExpandHotkeyId = 0x4C49;        // 'LI'
    private const int ToggleEnableHotkeyId = 0x4C4A;  // 'LJ' (Alt+Ctrl+I)
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_I = 0x49;
    private const int ERROR_HOTKEY_ALREADY_REGISTERED = 1409;

    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _expandRegistered;
    private bool _toggleEnableRegistered;

    public bool IsExpandHotkeyRegistered => _expandRegistered;
    public bool IsToggleEnableHotkeyRegistered => _toggleEnableRegistered;
    public string LastConflictWarning { get; private set; } = string.Empty;

    public event EventHandler? HotkeyPressed;
    public event EventHandler? ToggleEnabledHotkeyPressed;

    public bool Attach(IntPtr hwnd, uint modifiers, uint virtualKey)
    {
        Detach();
        if (hwnd == IntPtr.Zero) return false;

        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);

        var warnings = new List<string>();

        _expandRegistered = Win32Native.RegisterHotKey(_hwnd, ExpandHotkeyId, modifiers | MOD_NOREPEAT, virtualKey);
        if (!_expandRegistered)
        {
            int err = Marshal.GetLastWin32Error();
            warnings.Add(err == ERROR_HOTKEY_ALREADY_REGISTERED
                ? "Expand hotkey is already in use by another app."
                : $"Expand hotkey failed (Win32 error {err}).");
        }

        _toggleEnableRegistered = Win32Native.RegisterHotKey(_hwnd, ToggleEnableHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_I);
        if (!_toggleEnableRegistered)
        {
            int err = Marshal.GetLastWin32Error();
            warnings.Add(err == ERROR_HOTKEY_ALREADY_REGISTERED
                ? "Alt+Ctrl+I is already registered by another app."
                : $"Alt+Ctrl+I failed (Win32 error {err}).");
        }

        LastConflictWarning = string.Join(" ", warnings);
        return _expandRegistered && _toggleEnableRegistered;
    }

    public bool UpdateHotkey(uint modifiers, uint virtualKey)
    {
        if (_hwnd == IntPtr.Zero) return false;

        if (_expandRegistered)
        {
            Win32Native.UnregisterHotKey(_hwnd, ExpandHotkeyId);
            _expandRegistered = false;
        }

        _expandRegistered = Win32Native.RegisterHotKey(_hwnd, ExpandHotkeyId, modifiers | MOD_NOREPEAT, virtualKey);
        if (!_expandRegistered)
        {
            int err = Marshal.GetLastWin32Error();
            LastConflictWarning = err == ERROR_HOTKEY_ALREADY_REGISTERED
                ? "Selected expand hotkey conflicts with another app — pick another preset."
                : $"Could not register expand hotkey (Win32 error {err}).";
        }
        else
        {
            LastConflictWarning = _toggleEnableRegistered
                ? string.Empty
                : "Alt+Ctrl+I is currently registered by another app.";
        }

        return _expandRegistered;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Native.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == ExpandHotkeyId)
            {
                HotkeyPressed?.Invoke(this, EventArgs.Empty);
                handled = true;
            }
            else if (id == ToggleEnableHotkeyId)
            {
                ToggleEnabledHotkeyPressed?.Invoke(this, EventArgs.Empty);
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Detach()
    {
        if (_hwnd != IntPtr.Zero)
        {
            if (_expandRegistered)
            {
                Win32Native.UnregisterHotKey(_hwnd, ExpandHotkeyId);
                _expandRegistered = false;
            }
            if (_toggleEnableRegistered)
            {
                Win32Native.UnregisterHotKey(_hwnd, ToggleEnableHotkeyId);
                _toggleEnableRegistered = false;
            }
        }
        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
    }

    public void Dispose() => Detach();
}
