namespace LiquidIsland.Models;

public sealed record SystemMetricsSnapshot(
    double CpuUsagePercent,
    double? CpuTempCelsius,
    double? GpuUsagePercent,
    double? GpuTempCelsius,
    double? GpuVramUsedGb,
    double? GpuVramTotalGb,
    string GpuSensorSource,
    double RamUsagePercent,
    double RamUsedGb,
    double RamTotalGb,
    bool HasBattery,
    int? BatteryPercent,
    bool IsCharging,
    double NetworkDownKBps,
    double NetworkUpKBps,
    DateTimeOffset SampledAt);

public enum BrightnessControlMethod
{
    None,
    WmiInternal,
    DdcCiExternal
}

public sealed record BrightnessInfo(
    bool IsSupported,
    int? CurrentPercent,
    BrightnessControlMethod Method,
    string StatusMessage);
