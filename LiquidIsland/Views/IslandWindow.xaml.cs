using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using LiquidIsland.Configuration;
using LiquidIsland.Helpers;
using LiquidIsland.Models;
using LiquidIsland.Native;
using LiquidIsland.Services;
using LiquidIsland.ViewModels;
using Microsoft.Win32;

namespace LiquidIsland.Views;

/// <summary>
/// Pure view-layer host responsible for Win32 tool-window flags, per-monitor DPI positioning,
/// spring-driven pill <-> panel morphing, DWM backdrop blur sync, global hotkey, click-outside collapse,
/// Explorer TaskbarCreated recovery, and Display/Power/Session system event resilience.
/// All business logic lives strictly in ViewModels and Services.
/// </summary>
public partial class IslandWindow : Window
{
    private readonly IslandViewModel _vm;
    private readonly ISettingsService _settingsService;
    private readonly IThemeService _themeService;
    private readonly IClipboardService _clipboardService;
    private readonly ISystemMonitorService _systemMonitorService;
    private readonly INotificationService _notificationService;
    private readonly ITrayIconService _trayIconService;
    private readonly ILogService _log;

    private readonly SpringAnimator _spring = new();
    private readonly GlobalHotkeyManager _hotkeyManager = new();
    private readonly GlobalMouseHook _mouseHook = new();
    private readonly DispatcherTimer _autoHideTimer;
    private readonly DispatcherTimer _hoverExpandTimer;
    private readonly DispatcherTimer _hoverCollapseTimer;

    private IntPtr _hwnd;
    private uint _taskbarCreatedMsg;
    private MonitorInfo? _activeMonitor;
    private bool _isPointerInside;
    private bool _temporarilyHiddenByUser;
    private bool _hiddenByMaximizedApp;

    private double _curWidth = 280;
    private double _curHeight = 40;
    private double _curRadius = 20;
    private double _curMouseX = 0.5;
    private double _curMouseY = 0.2;
    private double _curSheenPhase = -0.5;
    private double _curSheenOpacity;

    public IslandWindow(
        IslandViewModel viewModel,
        ISettingsService settingsService,
        IThemeService themeService,
        IClipboardService clipboardService,
        ISystemMonitorService systemMonitorService,
        INotificationService notificationService,
        ITrayIconService trayIconService,
        ILogService log)
    {
        InitializeComponent();

        _vm = viewModel;
        _settingsService = settingsService;
        _themeService = themeService;
        _clipboardService = clipboardService;
        _systemMonitorService = systemMonitorService;
        _notificationService = notificationService;
        _trayIconService = trayIconService;
        _log = log;

        DataContext = _vm;

        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        _autoHideTimer.Tick += OnAutoHideCheckTick;

        _hoverExpandTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
        _hoverExpandTimer.Tick += OnHoverExpandTick;

        _hoverCollapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
        _hoverCollapseTimer.Tick += OnHoverCollapseTick;

        ConfigureSpringChannels();

        _vm.ModeChanged += OnViewModelModeChanged;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        _vm.HideRequested += (_, _) => ToggleTemporaryHide();
        _settingsService.SettingsChanged += (_, s) => Dispatcher.BeginInvoke(() => ApplySettings(s));
        _themeService.EffectiveThemeChanged += (_, _) => Dispatcher.BeginInvoke(RefreshGlassAndBackdrop);

        _hotkeyManager.HotkeyPressed += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (_temporarilyHiddenByUser)
            {
                EnsureVisible();
                _vm.Expand(_vm.ActiveModule);
            }
            else
            {
                _vm.ToggleExpand();
            }
        });

        // Dedicated Alt + Ctrl + I hotkey to enable/disable the Dynamic Island
        _hotkeyManager.ToggleEnabledHotkeyPressed += (_, _) => Dispatcher.BeginInvoke(() => ToggleTemporaryHide());

        _mouseHook.MouseDown += OnGlobalMouseDown;

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        SourceInitialized += OnSourceInitialized;
        Closing += OnWindowClosing;
    }

    private void ConfigureSpringChannels()
    {
        var s = _settingsService.Current;
        _spring.Configure("W", s.CompactWidth, v => _curWidth = Math.Max(140, v), stiffness: 390, damping: 27, epsilon: 0.25);
        _spring.Configure("H", s.CompactHeight, v => _curHeight = Math.Max(32, v), stiffness: 370, damping: 26, epsilon: 0.25);
        _spring.Configure("R", s.CompactCornerRadius, v => _curRadius = Math.Max(8, v), stiffness: 360, damping: 28, epsilon: 0.1);
        _spring.Configure("SX", 1.0, v => IslandScaleTransform.ScaleX = v, stiffness: 520, damping: 24, epsilon: 0.001);
        _spring.Configure("SY", 1.0, v => IslandScaleTransform.ScaleY = v, stiffness: 520, damping: 24, epsilon: 0.001);
        _spring.Configure("TX", 0.0, v => IslandTranslateTransform.X = v, stiffness: 260, damping: 24, epsilon: 0.05);
        _spring.Configure("TY", 0.0, v => IslandTranslateTransform.Y = v, stiffness: 260, damping: 24, epsilon: 0.05);
        _spring.Configure("MX", 0.5, v => _curMouseX = v, stiffness: 180, damping: 22, epsilon: 0.002);
        _spring.Configure("MY", 0.2, v => _curMouseY = v, stiffness: 180, damping: 22, epsilon: 0.002);
        _spring.Configure("SH", -0.5, v => _curSheenPhase = v, stiffness: 90, damping: 18, epsilon: 0.005);
        _spring.Configure("SHO", 0.0, v => _curSheenOpacity = v, stiffness: 120, damping: 20, epsilon: 0.005);

        _spring.FrameUpdated += (_, _) => ApplyGeometryFrame();
        _spring.Settled += (_, _) =>
        {
            _curSheenOpacity = 0;
            GlassSurface.ApplyAppearance(_settingsService.Current, _themeService.IsDarkTheme, _isPointerInside || _vm.Mode == IslandMode.Expanded);
        };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _taskbarCreatedMsg = Win32Native.RegisterWindowMessage("TaskbarCreated");

        int exStyle = Win32Native.GetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE);
        exStyle |= Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_NOACTIVATE;
        Win32Native.SetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE, exStyle);

        var source = HwndSource.FromHwnd(_hwnd);
        source?.AddHook(WndProc);

        var s = _settingsService.Current;
        if (!_hotkeyManager.Attach(_hwnd, s.HotkeyModifiers, s.HotkeyVirtualKey) &&
            !string.IsNullOrWhiteSpace(_hotkeyManager.LastConflictWarning))
        {
            _log.Warn("Hotkey", _hotkeyManager.LastConflictWarning);
            _vm.Settings.SetHotkeyConflictWarning(_hotkeyManager.LastConflictWarning);
        }

        _clipboardService.AttachWindow(_hwnd);

        ApplySettings(s);
        SyncModeVisibility(_vm.Mode);
        ApplyGeometryFrame();
        UpdateTelemetryPowerState();
        _autoHideTimer.Start();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _trayIconService.RecreateIcon();
                _trayIconService.UpdateVisibilityMenuText(!_temporarilyHiddenByUser);
            });
            return IntPtr.Zero;
        }

        if (msg == Win32Native.WM_MOUSEACTIVATE)
        {
            if (_vm.Mode != IslandMode.Expanded)
            {
                handled = true;
                return (IntPtr)Win32Native.MA_NOACTIVATE;
            }
            return (IntPtr)Win32Native.MA_ACTIVATE;
        }

        if (msg == Win32Native.WM_DPICHANGED)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ResolveTargetMonitor();
                ApplyGeometryFrame();
            });
        }

        return IntPtr.Zero;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _log.Info("Display", "Display configuration changed — refreshing monitors and DPI geometry.");
            _vm.Settings.RefreshMonitors();
            ResolveTargetMonitor();
            RefreshGlassAndBackdrop();
            ApplyGeometryFrame();
        });
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _log.Info("Power", "System resumed from sleep — refreshing telemetry baselines, monitors, and backdrop.");
                _systemMonitorService.ResetBaselines();
                _ = _notificationService.RefreshNativeAsync();
                ResolveTargetMonitor();
                RefreshGlassAndBackdrop();
                ApplyGeometryFrame();
            });
        }
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.RemoteConnect or SessionSwitchReason.ConsoleConnect)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _vm.Settings.RefreshMonitors();
                ResolveTargetMonitor();
                RefreshGlassAndBackdrop();
                ApplyGeometryFrame();
            });
        }
    }

    private void ApplySettings(AppSettings s)
    {
        Topmost = s.AlwaysOnTop;
        ResolveTargetMonitor();

        if (!_hotkeyManager.UpdateHotkey(s.HotkeyModifiers, s.HotkeyVirtualKey) &&
            !string.IsNullOrWhiteSpace(_hotkeyManager.LastConflictWarning))
        {
            _log.Warn("Hotkey", _hotkeyManager.LastConflictWarning);
            _vm.Settings.SetHotkeyConflictWarning(_hotkeyManager.LastConflictWarning);
        }

        RefreshGlassAndBackdrop();
        UpdateTelemetryPowerState();
        AnimateToMode(_vm.Mode, immediate: s.AnimationIntensity <= 0.05 || s.AnimationQuality == AnimationQuality.Reduced);
    }

    private void UpdateTelemetryPowerState()
    {
        var s = _settingsService.Current;
        bool isHidden = _temporarilyHiddenByUser || _hiddenByMaximizedApp || Visibility != Visibility.Visible;
        bool needsLiveTelemetry = !isHidden &&
            (_vm.Mode == IslandMode.Expanded && _vm.ActiveModule == IslandModuleType.SystemMonitor
             || s.ShowCompactSystemTelemetry);
        _systemMonitorService.SetLowPowerMode(!needsLiveTelemetry);
    }

    private void ResolveTargetMonitor()
    {
        var monitors = MonitorInterop.GetMonitors();
        _activeMonitor = monitors.FirstOrDefault(m => m.DeviceName == _settingsService.Current.PreferredMonitorDeviceName)
                         ?? monitors.FirstOrDefault(m => m.IsPrimary)
                         ?? monitors.FirstOrDefault();

        if (_activeMonitor is not null)
        {
            _vm.AudioDisplay.SetCurrentMonitorHandle(_activeMonitor.Handle);
        }
    }

    private void RefreshGlassAndBackdrop()
    {
        var s = _settingsService.Current;
        bool enableBackdrop = Visibility == Visibility.Visible && !s.ResourceSavingMode && s.BlurIntensity > 0.05;
        DwmInterop.ApplyBackdropBlur(_hwnd, enableBackdrop, _themeService.IsDarkTheme, s.BlurIntensity, s.GlassOpacity);
        GlassSurface.ApplyAppearance(s, _themeService.IsDarkTheme, _isPointerInside || _vm.Mode == IslandMode.Expanded || _spring.IsAnimating);
    }

    private void OnViewModelModeChanged(object? sender, IslandMode newMode)
    {
        Dispatcher.BeginInvoke(() =>
        {
            SyncModeVisibility(newMode);
            UpdateActivationStyle(newMode == IslandMode.Expanded);
            UpdateTelemetryPowerState();

            if (newMode == IslandMode.Expanded && _settingsService.Current.AutoCollapseOnOutsideClick)
                _mouseHook.Start();
            else
                _mouseHook.Stop();

            bool reduced = _settingsService.Current.AnimationIntensity <= 0.05 ||
                           _settingsService.Current.AnimationQuality == AnimationQuality.Reduced;
            AnimateToMode(newMode, immediate: reduced);
        });
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IslandViewModel.Mode))
            SyncModeVisibility(_vm.Mode);
        else if (e.PropertyName == nameof(IslandViewModel.ActiveModule))
            UpdateTelemetryPowerState();
    }

    private void SyncModeVisibility(IslandMode mode)
    {
        bool expanded = mode == IslandMode.Expanded;
        CompactView.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        ExpandedContainer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateActivationStyle(bool allowActivation)
    {
        if (_hwnd == IntPtr.Zero) return;
        int exStyle = Win32Native.GetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE);
        if (allowActivation)
            exStyle &= ~Win32Native.WS_EX_NOACTIVATE;
        else
            exStyle |= Win32Native.WS_EX_NOACTIVATE;

        Win32Native.SetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE, exStyle);
    }

    private void AnimateToMode(IslandMode mode, bool immediate)
    {
        var s = _settingsService.Current;
        double intensity = Math.Clamp(s.AnimationIntensity, 0.25, 1.5);
        double stiffnessScale = 0.75 + 0.35 * intensity;

        double targetW, targetH, targetR;
        switch (mode)
        {
            case IslandMode.Expanded:
                targetW = s.ExpandedWidth;
                targetH = s.ExpandedHeight;
                targetR = s.ExpandedCornerRadius;
                break;
            case IslandMode.EventPeek:
                targetW = Math.Max(s.CompactWidth + 76, 340);
                targetH = Math.Max(s.CompactHeight + 14, 54);
                targetR = Math.Min(targetH * 0.5, s.CompactCornerRadius + 4);
                break;
            default:
                targetW = s.CompactWidth;
                targetH = s.CompactHeight;
                targetR = Math.Min(s.CompactCornerRadius, s.CompactHeight * 0.5);
                break;
        }

        GlassSurface.ApplyAppearance(s, _themeService.IsDarkTheme, isActiveOrAnimating: true);

        _spring.SetTarget("W", targetW, stiffness: 380 * stiffnessScale, damping: 27, immediate: immediate);
        _spring.SetTarget("H", targetH, stiffness: 360 * stiffnessScale, damping: 26, immediate: immediate);
        _spring.SetTarget("R", targetR, stiffness: 340 * stiffnessScale, damping: 28, immediate: immediate);

        if (!immediate)
        {
            _spring.Impulse("SX", mode == IslandMode.Expanded ? 0.55 * intensity : -0.35 * intensity);
            _spring.Impulse("SY", mode == IslandMode.Expanded ? -0.35 * intensity : 0.35 * intensity);
            _spring.SetTarget("SX", 1.0);
            _spring.SetTarget("SY", 1.0);

            _spring.SetTarget("SH", -0.45, immediate: true);
            _spring.SetTarget("SHO", 0.9 * s.ReflectionIntensity, immediate: true);
            _spring.SetTarget("SH", 1.45, stiffness: 75, damping: 16);
            _spring.SetTarget("SHO", 0.0, stiffness: 55, damping: 18);
        }

        ApplyGeometryFrame();
    }

    private void ApplyGeometryFrame()
    {
        if (_activeMonitor is null) ResolveTargetMonitor();
        if (_activeMonitor is null) return;

        var s = _settingsService.Current;
        double dpi = Math.Max(0.75, _activeMonitor.DpiScale);

        double monLeftDip = _activeMonitor.BoundsLeftPx / dpi;
        double monTopDip = _activeMonitor.BoundsTopPx / dpi;
        double monWidthDip = _activeMonitor.BoundsWidthPx / dpi;

        Width = _curWidth;
        Height = _curHeight;
        GlassSurface.Width = _curWidth;
        GlassSurface.Height = _curHeight;
        GlassSurface.SurfaceCornerRadius = new CornerRadius(_curRadius);

        Left = monLeftDip + (monWidthDip - _curWidth) / 2.0 + s.OffsetX;
        Top = monTopDip + s.OffsetY;

        GlassSurface.UpdateLiquidOpticalUniforms(
            new Point(_curMouseX, _curMouseY),
            _curWidth,
            _curHeight,
            _curRadius,
            _curSheenPhase,
            _curSheenOpacity);

        bool clipDwm = !s.ResourceSavingMode && s.BlurIntensity > 0.05;
        DwmInterop.UpdateRoundedRegion(
            _hwnd,
            (int)Math.Round(_curWidth * dpi),
            (int)Math.Round(_curHeight * dpi),
            (int)Math.Round(_curRadius * dpi),
            clipDwm);
    }

    private void OnIslandMouseEnter(object sender, MouseEventArgs e)
    {
        _isPointerInside = true;
        _hoverCollapseTimer.Stop();

        var s = _settingsService.Current;
        GlassSurface.ApplyAppearance(s, _themeService.IsDarkTheme, isActiveOrAnimating: true);

        if (_vm.Mode != IslandMode.Expanded && !_temporarilyHiddenByUser)
        {
            _hoverExpandTimer.Stop();
            _hoverExpandTimer.Start();
        }
    }

    private void OnIslandMouseLeave(object sender, MouseEventArgs e)
    {
        _isPointerInside = false;
        _hoverExpandTimer.Stop();

        var s = _settingsService.Current;

        _spring.SetTarget("TX", 0, stiffness: 240, damping: 22);
        _spring.SetTarget("TY", 0, stiffness: 240, damping: 22);
        _spring.SetTarget("MX", 0.5, stiffness: 140, damping: 20);
        _spring.SetTarget("MY", 0.18, stiffness: 140, damping: 20);

        if (_vm.Mode == IslandMode.Expanded)
        {
            _hoverCollapseTimer.Stop();
            _hoverCollapseTimer.Start();
        }
        else if (_vm.Mode == IslandMode.Compact)
        {
            _spring.SetTarget("W", s.CompactWidth, stiffness: 360, damping: 26);
            _spring.SetTarget("H", s.CompactHeight, stiffness: 360, damping: 26);
        }
    }

    private void OnHoverExpandTick(object? sender, EventArgs e)
    {
        _hoverExpandTimer.Stop();
        if (_isPointerInside && !_temporarilyHiddenByUser && _vm.Mode != IslandMode.Expanded)
        {
            _vm.Expand(_vm.ActiveModule);
        }
    }

    private void OnHoverCollapseTick(object? sender, EventArgs e)
    {
        _hoverCollapseTimer.Stop();
        if (_isPointerInside || _vm.Mode != IslandMode.Expanded)
            return;

        if (Mouse.Captured is not null)
            return;

        if (_hwnd != IntPtr.Zero &&
            Win32Native.GetCursorPos(out var pt) &&
            Win32Native.GetWindowRect(_hwnd, out var rect))
        {
            bool stillInside = pt.X >= rect.Left && pt.X <= rect.Right && pt.Y >= rect.Top && pt.Y <= rect.Bottom;
            if (stillInside)
                return;
        }

        _vm.Collapse();
    }

    private void OnIslandMouseMove(object sender, MouseEventArgs e)
    {
        var s = _settingsService.Current;
        if (s.ResourceSavingMode || ActualWidth <= 1 || ActualHeight <= 1) return;

        Point pos = e.GetPosition(GlassSurface);
        double nx = Math.Clamp(pos.X / ActualWidth, 0, 1);
        double ny = Math.Clamp(pos.Y / ActualHeight, 0, 1);

        _spring.SetTarget("MX", nx, stiffness: 210, damping: 24);
        _spring.SetTarget("MY", ny, stiffness: 210, damping: 24);

        if (_vm.Mode != IslandMode.Expanded && s.AnimationQuality == AnimationQuality.High)
        {
            double pull = 2.6 * s.AnimationIntensity;
            _spring.SetTarget("TX", (nx - 0.5) * pull, stiffness: 260, damping: 22);
            _spring.SetTarget("TY", (ny - 0.5) * (pull * 0.65), stiffness: 260, damping: 22);
        }
    }

    private void OnIslandPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm.Mode != IslandMode.Expanded)
        {
            _spring.SetTarget("SX", 0.965, stiffness: 600, damping: 26);
            _spring.SetTarget("SY", 0.945, stiffness: 600, damping: 26);
        }
    }

    private void OnIslandPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_vm.Mode != IslandMode.Expanded)
        {
            _spring.SetTarget("SX", 1.0, stiffness: 460, damping: 22);
            _spring.SetTarget("SY", 1.0, stiffness: 460, damping: 22);
            _vm.Expand(_vm.ActiveModule);
        }
    }

    private void OnIslandKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _vm.Mode == IslandMode.Expanded)
        {
            _vm.Collapse();
            e.Handled = true;
        }
    }

    private void OnGlobalMouseDown(object? sender, Win32Native.POINT pt)
    {
        if (_vm.Mode != IslandMode.Expanded || !_settingsService.Current.AutoCollapseOnOutsideClick)
            return;

        if (Win32Native.GetWindowRect(_hwnd, out var rect))
        {
            bool inside = pt.X >= rect.Left && pt.X <= rect.Right && pt.Y >= rect.Top && pt.Y <= rect.Bottom;
            if (!inside)
            {
                Dispatcher.BeginInvoke(() => _vm.Collapse());
            }
        }
    }

    private void OnAutoHideCheckTick(object? sender, EventArgs e)
    {
        if (_temporarilyHiddenByUser) return;

        var s = _settingsService.Current;
        if (!s.AutoHideOnMaximizedWindow || _vm.Mode == IslandMode.Expanded || _activeMonitor is null)
        {
            if (_hiddenByMaximizedApp)
            {
                _hiddenByMaximizedApp = false;
                Visibility = Visibility.Visible;
                RefreshGlassAndBackdrop();
                UpdateTelemetryPowerState();
            }
            return;
        }

        bool maximized = MonitorInterop.IsForegroundWindowMaximizedOnMonitor(_hwnd, _activeMonitor.Handle);
        if (maximized && !_hiddenByMaximizedApp)
        {
            _hiddenByMaximizedApp = true;
            Visibility = Visibility.Hidden;
            DwmInterop.ApplyBackdropBlur(_hwnd, enabled: false, _themeService.IsDarkTheme, 0, 0);
            UpdateTelemetryPowerState();
        }
        else if (!maximized && _hiddenByMaximizedApp)
        {
            _hiddenByMaximizedApp = false;
            Visibility = Visibility.Visible;
            RefreshGlassAndBackdrop();
            UpdateTelemetryPowerState();
        }
    }

    public bool ToggleTemporaryHide()
    {
        _temporarilyHiddenByUser = !_temporarilyHiddenByUser;
        _vm.IsTemporarilyHidden = _temporarilyHiddenByUser;

        if (_temporarilyHiddenByUser)
        {
            _vm.Collapse();
            Visibility = Visibility.Hidden;
            _spring.Stop();
            DwmInterop.ApplyBackdropBlur(_hwnd, enabled: false, _themeService.IsDarkTheme, 0, 0);
            GlassSurface.ApplyAppearance(_settingsService.Current, _themeService.IsDarkTheme, isActiveOrAnimating: false);
            UpdateTelemetryPowerState();
            return false;
        }

        EnsureVisible();
        return true;
    }

    public void EnsureVisible()
    {
        _temporarilyHiddenByUser = false;
        _hiddenByMaximizedApp = false;
        _vm.IsTemporarilyHidden = false;
        Visibility = Visibility.Visible;
        RefreshGlassAndBackdrop();
        UpdateTelemetryPowerState();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;

        _autoHideTimer.Stop();
        _hoverExpandTimer.Stop();
        _hoverCollapseTimer.Stop();
        _spring.Dispose();
        _mouseHook.Dispose();
        _hotkeyManager.Dispose();
        _clipboardService.DetachWindow();
    }
}
