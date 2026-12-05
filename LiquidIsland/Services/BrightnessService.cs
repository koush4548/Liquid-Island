using System.Management;
using LiquidIsland.Models;
using LiquidIsland.Native;

namespace LiquidIsland.Services;

/// <summary>
/// Controls real display brightness via WMI (internal laptop/panel) or DDC/CI via dxva2.dll (external monitor).
/// Never fabricates values; disposes all WMI ManagementObjects and reports clear hardware limitations.
/// </summary>
public sealed class BrightnessService : IBrightnessService
{
    private readonly ILogService _log;

    public BrightnessService(ILogService log)
    {
        _log = log;
    }

    public Task<BrightnessInfo> GetBrightnessAsync(IntPtr monitorHandle, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            // 1. Try DDC/CI on the target physical monitor first (handles external displays cleanly)
            if (DdcCiInterop.TryGetBrightness(monitorHandle, out int ddcPercent))
            {
                return new BrightnessInfo(true, ddcPercent, BrightnessControlMethod.DdcCiExternal, "Controlled via DDC/CI (External Monitor)");
            }

            // 2. Fall back to WMI for internal laptop/integrated panels
            if (TryGetWmiBrightness(out int wmiPercent))
            {
                return new BrightnessInfo(true, wmiPercent, BrightnessControlMethod.WmiInternal, "Controlled via WMI (Internal Display)");
            }

            return new BrightnessInfo(
                false,
                null,
                BrightnessControlMethod.None,
                "Hardware brightness unavailable on this display (enable DDC/CI in monitor OSD or use Windows Display Settings).");
        }, ct);
    }

    public Task<BrightnessInfo> SetBrightnessAsync(IntPtr monitorHandle, int percent, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            int clamped = Math.Clamp(percent, 0, 100);

            if (DdcCiInterop.TrySetBrightness(monitorHandle, clamped))
            {
                return new BrightnessInfo(true, clamped, BrightnessControlMethod.DdcCiExternal, "Controlled via DDC/CI (External Monitor)");
            }

            if (TrySetWmiBrightness((byte)clamped))
            {
                return new BrightnessInfo(true, clamped, BrightnessControlMethod.WmiInternal, "Controlled via WMI (Internal Display)");
            }

            _log.Info("Brightness", "Neither DDC/CI nor WMI accepted brightness change on current monitor.");
            return new BrightnessInfo(
                false,
                null,
                BrightnessControlMethod.None,
                "Display rejected brightness change. Use monitor hardware buttons or open Display Settings.");
        }, ct);
    }

    private bool TryGetWmiBrightness(out int percent)
    {
        percent = -1;
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\WMI"), new SelectQuery("WmiMonitorBrightness"));
            using var results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    if (obj["CurrentBrightness"] is byte b)
                    {
                        percent = b;
                        return true;
                    }
                }
            }
        }
        catch (ManagementException)
        {
            // Expected on desktop displays without an internal WMI backlight panel
        }
        catch (Exception ex)
        {
            _log.Warn("Brightness", $"WMI brightness query error: {ex.Message}");
        }
        return false;
    }

    private bool TrySetWmiBrightness(byte percent)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\WMI"), new SelectQuery("WmiMonitorBrightnessMethods"));
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    obj.InvokeMethod("WmiSetBrightness", new object[] { 1u, percent });
                    return true;
                }
            }
        }
        catch (ManagementException)
        {
            // Expected when WMI brightness class isn't exposed
        }
        catch (Exception ex)
        {
            _log.Warn("Brightness", $"WMI brightness set error: {ex.Message}");
        }
        return false;
    }
}
