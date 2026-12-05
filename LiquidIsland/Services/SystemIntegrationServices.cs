using System.Diagnostics;
using System.Drawing;
using System.IO.Pipes;
using System.Windows;
using System.Windows.Media;
using LiquidIsland.Configuration;
using LiquidIsland.Native;
using Microsoft.Win32;
using Windows.UI.ViewManagement;
using WinForms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace LiquidIsland.Services;

/// <summary>
/// Manages Light, Dark, and Auto (live Windows theme sync via UISettings) Liquid Glass resources.
/// </summary>
public sealed class ThemeService : IThemeService
{
    private readonly UISettings _uiSettings = new();
    private readonly ILogService _log;
    private AppSettings _lastSettings = new();
    private ResourceDictionary? _activeThemeDict;

    public event EventHandler<bool>? EffectiveThemeChanged;
    public bool IsDarkTheme { get; private set; } = true;

    public ThemeService(ILogService log)
    {
        _log = log;
        _uiSettings.ColorValuesChanged += OnSystemColorValuesChanged;
    }

    private void OnSystemColorValuesChanged(UISettings sender, object args)
    {
        if (_lastSettings.Theme == ThemePreference.Auto)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => ApplyTheme(_lastSettings));
        }
    }

    public void ApplyTheme(AppSettings settings)
    {
        _lastSettings = settings;
        bool useDark = settings.Theme switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => DetectWindowsDarkMode()
        };

        IsDarkTheme = useDark;
        string themeUri = useDark
            ? "pack://application:,,,/Themes/DarkGlassTheme.xaml"
            : "pack://application:,,,/Themes/LightGlassTheme.xaml";

        var merged = Application.Current.Resources.MergedDictionaries;
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            var src = merged[i].Source?.OriginalString;
            if (ReferenceEquals(merged[i], _activeThemeDict) ||
                (src is not null &&
                 (src.EndsWith("DarkGlassTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
                  src.EndsWith("LightGlassTheme.xaml", StringComparison.OrdinalIgnoreCase))))
            {
                merged.RemoveAt(i);
            }
        }

        _activeThemeDict = new ResourceDictionary { Source = new Uri(themeUri, UriKind.Absolute) };
        merged.Insert(0, _activeThemeDict);

        try
        {
            var accentColor = (MediaColor)ColorConverter.ConvertFromString(settings.AccentColorHex);
            Application.Current.Resources["GlassAccentColor"] = accentColor;
            Application.Current.Resources["GlassAccentBrush"] = new SolidColorBrush(accentColor);
            Application.Current.Resources["GlassAccentSoftBrush"] = new SolidColorBrush(
                MediaColor.FromArgb(46, accentColor.R, accentColor.G, accentColor.B));
        }
        catch (Exception ex)
        {
            _log.Warn("Theme", $"Invalid accent color '{settings.AccentColorHex}': {ex.Message}");
        }

        EffectiveThemeChanged?.Invoke(this, IsDarkTheme);
    }

    private static bool DetectWindowsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
                return val == 0;
        }
        catch { }
        return true;
    }

    public void Dispose()
    {
        _uiSettings.ColorValuesChanged -= OnSystemColorValuesChanged;
    }
}

/// <summary>
/// Native Windows system tray icon with minimal context menu, leak-free HICON handling,
/// and automatic icon recreation after Explorer restarts (TaskbarCreated).
/// </summary>
public sealed class TrayIconService : ITrayIconService
{
    private readonly ILogService _log;
    private WinForms.NotifyIcon? _notifyIcon;
    private WinForms.ContextMenuStrip? _menu;
    private WinForms.ToolStripMenuItem? _toggleVisibilityItem;
    private Icon? _generatedIcon;
    private bool _lastVisibleState = true;
    private bool _disposed;

    public event EventHandler? ToggleExpandRequested;
    public event EventHandler? ToggleVisibilityRequested;
    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayIconService(ILogService log)
    {
        _log = log;
    }

    public void Initialize()
    {
        if (_disposed || _notifyIcon is not null) return;

        try
        {
            _generatedIcon = CreateTrayIcon();
            _menu = new WinForms.ContextMenuStrip();

            var expandItem = new WinForms.ToolStripMenuItem("Expand / Collapse Island");
            expandItem.Click += (_, _) => ToggleExpandRequested?.Invoke(this, EventArgs.Empty);

            _toggleVisibilityItem = new WinForms.ToolStripMenuItem(
                _lastVisibleState ? "Temporarily Hide Island" : "Show Island");
            _toggleVisibilityItem.Click += (_, _) => ToggleVisibilityRequested?.Invoke(this, EventArgs.Empty);

            var settingsItem = new WinForms.ToolStripMenuItem("Settings");
            settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

            var exitItem = new WinForms.ToolStripMenuItem("Exit Liquid Island");
            exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

            _menu.Items.Add(expandItem);
            _menu.Items.Add(_toggleVisibilityItem);
            _menu.Items.Add(new WinForms.ToolStripSeparator());
            _menu.Items.Add(settingsItem);
            _menu.Items.Add(exitItem);

            _notifyIcon = new WinForms.NotifyIcon
            {
                Icon = _generatedIcon,
                Text = "Liquid Island",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _notifyIcon.DoubleClick += (_, _) => ToggleExpandRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _log.Error("Tray", "Failed initializing system tray icon", ex);
        }
    }

    /// <summary>
    /// Recreates the NotifyIcon cleanly after explorer.exe restarts and broadcasts TaskbarCreated.
    /// </summary>
    public void RecreateIcon()
    {
        if (_disposed) return;
        _log.Info("Tray", "TaskbarCreated received — recreating system tray icon.");
        ReleaseIconOnly();
        Initialize();
    }

    public void UpdateVisibilityMenuText(bool isVisible)
    {
        _lastVisibleState = isVisible;
        if (_toggleVisibilityItem is not null)
            _toggleVisibilityItem.Text = isVisible ? "Temporarily Hide Island" : "Show Island";
    }

    private static Icon CreateTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            using var fill = new SolidBrush(System.Drawing.Color.FromArgb(235, 32, 42, 58));
            using var rim = new System.Drawing.Pen(System.Drawing.Color.FromArgb(240, 170, 215, 255), 2.2f);
            using var dot = new SolidBrush(System.Drawing.Color.FromArgb(255, 130, 195, 255));
            g.FillEllipse(fill, 2, 8, 28, 16);
            g.DrawEllipse(rim, 2, 8, 28, 16);
            g.FillEllipse(dot, 20, 13, 5, 5);
        }

        // Clone into a managed Icon and immediately destroy the raw GDI HICON so zero handles leak
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            Win32Native.DestroyIcon(hIcon);
        }
    }

    private void ReleaseIconOnly()
    {
        if (_notifyIcon is not null)
        {
            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch { }
            _notifyIcon = null;
        }
        _menu?.Dispose();
        _menu = null;
        _toggleVisibilityItem = null;
        _generatedIcon?.Dispose();
        _generatedIcon = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseIconOnly();
    }
}

/// <summary>
/// Manages standard-user Windows startup via HKCU Run key (no admin required).
/// </summary>
public sealed class StartupService : IStartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "LiquidIsland";
    private readonly ILogService _log;

    public StartupService(ILogService log)
    {
        _log = log;
    }

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch (Exception ex)
        {
            _log.Warn("Startup", $"Failed reading startup registry key: {ex.Message}");
            return false;
        }
    }

    public bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return false;

            if (enabled)
            {
                string? exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(exePath)) return false;
                key.SetValue(ValueName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Startup", "Failed updating Windows startup registry key", ex);
            return false;
        }
    }
}

/// <summary>
/// Enforces single-instance execution via named Mutex and wakes the running instance over a local named pipe.
/// </summary>
public sealed class SingleInstanceService : ISingleInstanceService
{
    private const string MutexName = @"Local\LiquidIsland_SingleInstance_Mutex_v1";
    private const string PipeName = "LiquidIsland_ActivationPipe_v1";

    private readonly ILogService _log;
    private Mutex? _mutex;
    private CancellationTokenSource? _pipeCts;

    public event EventHandler? SecondInstanceActivated;

    public SingleInstanceService(ILogService log)
    {
        _log = log;
    }

    public bool AcquirePrimaryInstance()
    {
        _mutex = new Mutex(initiallyOwned: true, name: MutexName, out bool createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
            return false;
        }

        _pipeCts = new CancellationTokenSource();
        _ = Task.Run(() => ListenForWakeSignalsAsync(_pipeCts.Token));
        return true;
    }

    public void NotifyPrimaryInstanceAndExit()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(500);
            client.WriteByte(1);
            client.Flush();
        }
        catch (Exception ex)
        {
            _log.Warn("SingleInstance", $"Could not signal primary instance: {ex.Message}");
        }
    }

    private async Task ListenForWakeSignalsAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                _ = server.ReadByte();
                SecondInstanceActivated?.Invoke(this, EventArgs.Empty);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                try { await Task.Delay(300, ct).ConfigureAwait(false); } catch { break; }
            }
        }
    }

    public void Dispose()
    {
        try { _pipeCts?.Cancel(); } catch { }
        _pipeCts?.Dispose();
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch { }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
