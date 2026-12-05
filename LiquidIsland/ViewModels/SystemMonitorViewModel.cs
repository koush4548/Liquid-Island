using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class SystemMonitorViewModel : ObservableObject
{
    [ObservableProperty] private string _cpuText = "—";
    [ObservableProperty] private string _cpuTempText = "Unavailable";
    [ObservableProperty] private double _cpuPercent;

    [ObservableProperty] private string _gpuText = "Unavailable";
    [ObservableProperty] private string _gpuTempText = "Unavailable";
    [ObservableProperty] private string _gpuVramText = "Unavailable";
    [ObservableProperty] private string _gpuSourceText = "Unavailable";
    [ObservableProperty] private double _gpuPercent;

    [ObservableProperty] private string _ramText = "—";
    [ObservableProperty] private string _ramDetailText = "—";
    [ObservableProperty] private double _ramPercent;

    [ObservableProperty] private string _batteryText = "AC / Desktop";
    [ObservableProperty] private string _networkDownText = "0 KB/s";
    [ObservableProperty] private string _networkUpText = "0 KB/s";

    public SystemMonitorViewModel(ISystemMonitorService monitorService)
    {
        monitorService.MetricsUpdated += (_, snap) => Apply(snap);
        if (monitorService.Latest is not null)
            Apply(monitorService.Latest);
    }

    private void Apply(SystemMetricsSnapshot snap)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            CpuPercent = snap.CpuUsagePercent;
            CpuText = $"{snap.CpuUsagePercent:0.0}%";
            CpuTempText = snap.CpuTempCelsius.HasValue ? $"{snap.CpuTempCelsius:0}°C" : "Unavailable";

            GpuPercent = snap.GpuUsagePercent ?? 0;
            GpuText = snap.GpuUsagePercent.HasValue ? $"{snap.GpuUsagePercent:0.0}%" : "Unavailable";
            GpuTempText = snap.GpuTempCelsius.HasValue ? $"{snap.GpuTempCelsius:0}°C" : "Unavailable";
            GpuVramText = snap.GpuVramUsedGb.HasValue && snap.GpuVramTotalGb.HasValue
                ? $"{snap.GpuVramUsedGb:0.0} / {snap.GpuVramTotalGb:0.0} GB"
                : "Unavailable";
            GpuSourceText = snap.GpuSensorSource;

            RamPercent = snap.RamUsagePercent;
            RamText = $"{snap.RamUsagePercent:0}%";
            RamDetailText = $"{snap.RamUsedGb:0.0} / {snap.RamTotalGb:0.0} GB";

            BatteryText = snap.HasBattery && snap.BatteryPercent.HasValue
                ? $"{snap.BatteryPercent}% {(snap.IsCharging ? "(Charging)" : "(Battery)")}"
                : "No Battery (AC)";

            NetworkDownText = FormatRate(snap.NetworkDownKBps);
            NetworkUpText = FormatRate(snap.NetworkUpKBps);
        });
    }

    private static string FormatRate(double kbps) =>
        kbps >= 1024 ? $"{kbps / 1024.0:0.00} MB/s" : $"{kbps:0.0} KB/s";
}
