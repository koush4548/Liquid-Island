using System.Windows;
using System.Windows.Threading;
using LiquidIsland.Configuration;
using LiquidIsland.Models;
using LiquidIsland.Services;
using LiquidIsland.ViewModels;
using LiquidIsland.Views;
using Microsoft.Extensions.DependencyInjection;

namespace LiquidIsland;

public partial class App : Application
{
    static App()
    {
        try
        {
            System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        }
        catch { }
    }

    private ServiceProvider? _serviceProvider;
    private ISingleInstanceService? _singleInstance;
    private ITrayIconService? _trayIcon;
    private ILogService? _log;
    private IslandWindow? _islandWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();
        _log = _serviceProvider.GetRequiredService<ILogService>();

        WireGlobalExceptionHandlers();

        // Enforce single instance cleanly; wake primary instance if already running
        _singleInstance = _serviceProvider.GetRequiredService<ISingleInstanceService>();
        if (!_singleInstance.AcquirePrimaryInstance())
        {
            _singleInstance.NotifyPrimaryInstanceAndExit();
            Shutdown(0);
            return;
        }

        var settingsService = _serviceProvider.GetRequiredService<ISettingsService>();
        var themeService = _serviceProvider.GetRequiredService<IThemeService>();
        themeService.ApplyTheme(settingsService.Current);

        var islandVm = _serviceProvider.GetRequiredService<IslandViewModel>();
        _islandWindow = _serviceProvider.GetRequiredService<IslandWindow>();
        _islandWindow.Show();

        _trayIcon = _serviceProvider.GetRequiredService<ITrayIconService>();
        _trayIcon.Initialize();
        _trayIcon.ToggleExpandRequested += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            _islandWindow.EnsureVisible();
            islandVm.ToggleExpand();
        });
        _trayIcon.ToggleVisibilityRequested += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            bool visible = _islandWindow.ToggleTemporaryHide();
            _trayIcon.UpdateVisibilityMenuText(visible);
        });
        _trayIcon.OpenSettingsRequested += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            _islandWindow.EnsureVisible();
            islandVm.Expand(IslandModuleType.Settings);
        });
        _trayIcon.ExitRequested += (_, _) => Dispatcher.BeginInvoke(Shutdown);

        _singleInstance.SecondInstanceActivated += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            _islandWindow.EnsureVisible();
            islandVm.Expand(islandVm.ActiveModule);
        });

        try
        {
            await islandVm.InitializeAsync();
        }
        catch (Exception ex)
        {
            _log.Error("App", "Unhandled error during startup initialization", ex);
        }
    }

    private void WireGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("UnhandledUI", "Caught unhandled WPF dispatcher exception", e.Exception);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _log?.Error("UnhandledDomain", $"AppDomain unhandled exception (IsTerminating={e.IsTerminating})", e.ExceptionObject as Exception);
        try { _serviceProvider?.GetService<QuickNotesViewModel>()?.FlushPendingSave(); } catch { }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _log?.Error("UnhandledTask", "Observed unobserved background task exception", e.Exception);
        e.SetObserved();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        // Configuration & System Services
        services.AddSingleton<ILogService, LogService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<ITrayIconService, TrayIconService>();
        services.AddSingleton<IStartupService, StartupService>();
        services.AddSingleton<ISingleInstanceService, SingleInstanceService>();

        // Feature Services
        services.AddSingleton<ILauncherService, LauncherService>();
        services.AddSingleton<IArtworkService, ArtworkService>();
        services.AddSingleton<IMediaService, MediaService>();
        services.AddSingleton<IVolumeService, VolumeService>();
        services.AddSingleton<IBrightnessService, BrightnessService>();
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<ISystemMonitorService, SystemMonitorService>();
        services.AddSingleton<IFocusTimerService, FocusTimerService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<INotesService, NotesService>();
        services.AddSingleton<IQuickSettingsService, QuickSettingsService>();

        // ViewModels
        services.AddSingleton<LauncherViewModel>();
        services.AddSingleton<MediaViewModel>();
        services.AddSingleton<AudioDisplayViewModel>();
        services.AddSingleton<NotificationsViewModel>();
        services.AddSingleton<SystemMonitorViewModel>();
        services.AddSingleton<FocusTimerViewModel>();
        services.AddSingleton<ClipboardViewModel>();
        services.AddSingleton<QuickNotesViewModel>();
        services.AddSingleton<QuickSettingsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<IslandViewModel>();

        // Main Window
        services.AddSingleton<IslandWindow>();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;

        try
        {
            _serviceProvider?.GetService<QuickNotesViewModel>()?.FlushPendingSave();
            _islandWindow?.Close();
            _trayIcon?.Dispose();
            _singleInstance?.Dispose();
            _serviceProvider?.Dispose();
        }
        catch (Exception ex)
        {
            _log?.Error("App", "Error during graceful shutdown", ex);
        }

        base.OnExit(e);
    }
}
