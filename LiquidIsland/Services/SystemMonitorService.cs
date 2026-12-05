using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using LiquidIsland.Models;
using LiquidIsland.Native;

namespace LiquidIsland.Services;

/// <summary>
/// Low-overhead system telemetry service:
/// - CPU % via Win32 GetSystemTimes (zero WMI overhead)
/// - NVIDIA GPU % / VRAM / Temp via direct non-admin nvml.dll (works on RTX 2050 without elevation)
/// - CPU Temp (and GPU fallback) via LibreHardwareMonitorLib when sensor access permits, otherwise cleanly reports Unavailable
/// - RAM via GlobalMemoryStatusEx, Battery via GetSystemPowerStatus, Network via NetworkInterface delta
/// - Supports SetLowPowerMode(true) when the island is hidden/idle to keep idle CPU near 0%.
/// </summary>
public sealed class SystemMonitorService : ISystemMonitorService
{
    private readonly NvmlInterop _nvml = new();
    private readonly ILogService _log;
    private Computer? _lhmComputer;
    private bool _lhmEnabled;

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private int _intervalMs = 2000;
    private bool _resourceSaving;
    private volatile bool _lowPowerMode;

    private ulong _prevIdle, _prevKernel, _prevUser;
    private long _prevNetRecv, _prevNetSent;
    private DateTime _prevNetTime = DateTime.UtcNow;
    private bool? _lastChargingState;
    private bool _lowBatteryWarned;
    private bool _disposed;

    public event EventHandler<SystemMetricsSnapshot>? MetricsUpdated;
    public event EventHandler<IslandEventBanner>? PowerEventTriggered;
    public SystemMetricsSnapshot? Latest { get; private set; }

    public SystemMonitorService(ILogService log)
    {
        _log = log;
        ResetBaselines();
        TryInitializeLibreHardwareMonitor();
    }

    public void ResetBaselines()
    {
        if (Win32Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            _prevIdle = idle.ToUInt64();
            _prevKernel = kernel.ToUInt64();
            _prevUser = user.ToUInt64();
        }
        (_prevNetRecv, _prevNetSent) = ReadTotalNetworkBytes();
        _prevNetTime = DateTime.UtcNow;
    }

    public void SetLowPowerMode(bool lowPower)
    {
        _lowPowerMode = lowPower;
    }

    private void TryInitializeLibreHardwareMonitor()
    {
        try
        {
            var comp = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = !_nvml.IsAvailable,
                IsMemoryEnabled = false,
                IsMotherboardEnabled = false,
                IsNetworkEnabled = false,
                IsStorageEnabled = false,
                IsBatteryEnabled = false
            };
            comp.Open();
            _lhmComputer = comp;
            _lhmEnabled = true;
        }
        catch (Exception ex)
        {
            _log.Info("SystemMonitor", $"LibreHardwareMonitor unavailable without elevation ({ex.Message}); using NVML + Win32 telemetry.");
            _lhmEnabled = false;
        }
    }

    public void Start()
    {
        if (_disposed || _loopTask is not null) return;
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => PollLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
        _loopTask = null;
    }

    public void UpdateInterval(int intervalMs, bool resourceSaving)
    {
        _intervalMs = Math.Clamp(intervalMs, 1000, 15000);
        _resourceSaving = resourceSaving;
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var snapshot = SampleOnce(skipHeavySensors: _resourceSaving || _lowPowerMode);
                Latest = snapshot;
                MetricsUpdated?.Invoke(this, snapshot);
                CheckPowerEvents(snapshot);
            }
            catch (Exception ex)
            {
                _log.Warn("SystemMonitor", $"Telemetry poll error: {ex.Message}");
            }

            int delay = _lowPowerMode
                ? Math.Max(_intervalMs * 3, 6000)
                : (_resourceSaving ? Math.Max(_intervalMs * 2, 4000) : _intervalMs);

            try
            {
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private SystemMetricsSnapshot SampleOnce(bool skipHeavySensors)
    {
        double cpuPct = SampleCpuUsage();
        (double ramPct, double ramUsedGb, double ramTotalGb) = SampleRam();
        (bool hasBattery, int? batPct, bool isCharging) = SampleBattery();
        (double netDownKBps, double netUpKBps) = SampleNetwork();

        double? gpuLoad = null;
        double? gpuTemp = null;
        double? vramUsed = null;
        double? vramTotal = null;
        string gpuSource = "Unavailable";

        if (!skipHeavySensors && _nvml.TrySample(out double nvLoad, out double? nvTemp, out double? nvUsed, out double? nvTotal))
        {
            gpuLoad = nvLoad;
            gpuTemp = nvTemp;
            vramUsed = nvUsed;
            vramTotal = nvTotal;
            gpuSource = "NVIDIA NVML";
        }
        else if (skipHeavySensors && Latest is not null)
        {
            gpuLoad = Latest.GpuUsagePercent;
            gpuTemp = Latest.GpuTempCelsius;
            vramUsed = Latest.GpuVramUsedGb;
            vramTotal = Latest.GpuVramTotalGb;
            gpuSource = Latest.GpuSensorSource;
        }

        double? cpuTemp = null;
        if (!skipHeavySensors && _lhmEnabled && _lhmComputer is not null)
        {
            SampleLibreHardwareSensors(ref cpuTemp, ref gpuLoad, ref gpuTemp, ref gpuSource);
        }
        else if (skipHeavySensors && Latest is not null)
        {
            cpuTemp = Latest.CpuTempCelsius;
        }

        return new SystemMetricsSnapshot(
            CpuUsagePercent: Math.Round(cpuPct, 1),
            CpuTempCelsius: cpuTemp.HasValue ? Math.Round(cpuTemp.Value, 0) : null,
            GpuUsagePercent: gpuLoad.HasValue ? Math.Round(gpuLoad.Value, 1) : null,
            GpuTempCelsius: gpuTemp.HasValue ? Math.Round(gpuTemp.Value, 0) : null,
            GpuVramUsedGb: vramUsed.HasValue ? Math.Round(vramUsed.Value, 2) : null,
            GpuVramTotalGb: vramTotal.HasValue ? Math.Round(vramTotal.Value, 2) : null,
            GpuSensorSource: gpuSource,
            RamUsagePercent: Math.Round(ramPct, 1),
            RamUsedGb: Math.Round(ramUsedGb, 1),
            RamTotalGb: Math.Round(ramTotalGb, 1),
            HasBattery: hasBattery,
            BatteryPercent: batPct,
            IsCharging: isCharging,
            NetworkDownKBps: Math.Round(netDownKBps, 1),
            NetworkUpKBps: Math.Round(netUpKBps, 1),
            SampledAt: DateTimeOffset.Now);
    }

    private void SampleLibreHardwareSensors(ref double? cpuTemp, ref double? gpuLoad, ref double? gpuTemp, ref string gpuSource)
    {
        try
        {
            foreach (var hw in _lhmComputer!.Hardware)
            {
                hw.Update();
                if (hw.HardwareType == HardwareType.Cpu)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Temperature && s.Value.HasValue && s.Value.Value > 0)
                        {
                            if (s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                                s.Name.Contains("Core Average", StringComparison.OrdinalIgnoreCase) ||
                                !cpuTemp.HasValue)
                            {
                                cpuTemp = s.Value.Value;
                            }
                        }
                    }
                }
                else if ((hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel) && !gpuLoad.HasValue)
                {
                    foreach (var s in hw.Sensors)
                    {
                        if (s.SensorType == SensorType.Load && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase) && s.Value.HasValue)
                        {
                            gpuLoad = s.Value.Value;
                            gpuSource = "LibreHardwareMonitor";
                        }
                        else if (s.SensorType == SensorType.Temperature && s.Value.HasValue && !gpuTemp.HasValue)
                        {
                            gpuTemp = s.Value.Value;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warn("SystemMonitor", $"LHM sensor read skipped: {ex.Message}");
        }
    }

    private double SampleCpuUsage()
    {
        if (!Win32Native.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0;

        ulong idle = idleFt.ToUInt64();
        ulong kernel = kernelFt.ToUInt64();
        ulong user = userFt.ToUInt64();

        ulong dIdle = idle >= _prevIdle ? idle - _prevIdle : 0;
        ulong dKernel = kernel >= _prevKernel ? kernel - _prevKernel : 0;
        ulong dUser = user >= _prevUser ? user - _prevUser : 0;

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        ulong total = dKernel + dUser;
        if (total == 0) return 0;

        double busy = (double)(total - Math.Min(dIdle, total)) / total * 100.0;
        return Math.Clamp(busy, 0, 100);
    }

    private static (double Pct, double UsedGb, double TotalGb) SampleRam()
    {
        var mem = new Win32Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Win32Native.MEMORYSTATUSEX>() };
        if (!Win32Native.GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
            return (0, 0, 0);

        double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
        return (mem.dwMemoryLoad, usedGb, totalGb);
    }

    private static (bool HasBattery, int? Percent, bool IsCharging) SampleBattery()
    {
        if (!Win32Native.GetSystemPowerStatus(out var status))
            return (false, null, false);

        bool noBattery = (status.BatteryFlag & 128) != 0 || status.BatteryLifePercent == 255;
        if (noBattery) return (false, null, false);

        return (true, status.BatteryLifePercent, status.ACLineStatus == 1);
    }

    private (double DownKBps, double UpKBps) SampleNetwork()
    {
        var now = DateTime.UtcNow;
        double seconds = Math.Max((now - _prevNetTime).TotalSeconds, 0.25);
        (long recv, long sent) = ReadTotalNetworkBytes();

        double down = Math.Max(0, recv - _prevNetRecv) / 1024.0 / seconds;
        double up = Math.Max(0, sent - _prevNetSent) / 1024.0 / seconds;

        _prevNetRecv = recv;
        _prevNetSent = sent;
        _prevNetTime = now;
        return (down, up);
    }

    private static (long Received, long Sent) ReadTotalNetworkBytes()
    {
        long recv = 0, sent = 0;
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                var stats = nic.GetIPv4Statistics();
                recv += stats.BytesReceived;
                sent += stats.BytesSent;
            }
        }
        catch { }
        return (recv, sent);
    }

    private void CheckPowerEvents(SystemMetricsSnapshot snap)
    {
        if (!snap.HasBattery || !snap.BatteryPercent.HasValue) return;

        if (_lastChargingState.HasValue && _lastChargingState.Value != snap.IsCharging)
        {
            PowerEventTriggered?.Invoke(this, new IslandEventBanner(
                Title: snap.IsCharging ? "Charger Connected" : "On Battery Power",
                Subtitle: $"{snap.BatteryPercent}% remaining",
                Glyph: snap.IsCharging ? "\uE83E" : "\uE854",
                AccentHex: snap.IsCharging ? "#6EE7B7" : "#FCD34D"));
        }
        _lastChargingState = snap.IsCharging;

        if (!snap.IsCharging && snap.BatteryPercent.Value <= 15 && !_lowBatteryWarned)
        {
            _lowBatteryWarned = true;
            PowerEventTriggered?.Invoke(this, new IslandEventBanner(
                Title: "Low Battery",
                Subtitle: $"{snap.BatteryPercent}% — Connect charger soon",
                Glyph: "\uE851",
                AccentHex: "#F87171",
                Duration: TimeSpan.FromSeconds(4.5)));
        }
        else if (snap.BatteryPercent.Value > 20 || snap.IsCharging)
        {
            _lowBatteryWarned = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _nvml.Dispose();
        try { _lhmComputer?.Close(); } catch { }
    }
}
