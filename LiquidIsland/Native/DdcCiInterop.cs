using System.Runtime.InteropServices;

namespace LiquidIsland.Native;

/// <summary>
/// DDC/CI external monitor brightness interop via Windows dxva2.dll.
/// </summary>
public static class DdcCiInterop
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

    public static bool TryGetBrightness(IntPtr hMonitor, out int percent)
    {
        percent = -1;
        if (hMonitor == IntPtr.Zero) return false;

        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
            return false;

        var monitors = new PHYSICAL_MONITOR[count];
        if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
            return false;

        try
        {
            foreach (var pm in monitors)
            {
                if (GetMonitorBrightness(pm.hPhysicalMonitor, out uint min, out uint current, out uint max) && max > min)
                {
                    percent = (int)Math.Round(((current - min) / (double)(max - min)) * 100.0);
                    return true;
                }
            }
            return false;
        }
        finally
        {
            DestroyPhysicalMonitors(count, monitors);
        }
    }

    public static bool TrySetBrightness(IntPtr hMonitor, int percent)
    {
        if (hMonitor == IntPtr.Zero) return false;
        percent = Math.Clamp(percent, 0, 100);

        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0)
            return false;

        var monitors = new PHYSICAL_MONITOR[count];
        if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
            return false;

        try
        {
            bool anySucceeded = false;
            foreach (var pm in monitors)
            {
                if (GetMonitorBrightness(pm.hPhysicalMonitor, out uint min, out _, out uint max) && max > min)
                {
                    uint target = (uint)Math.Round(min + (percent / 100.0) * (max - min));
                    if (SetMonitorBrightness(pm.hPhysicalMonitor, target))
                    {
                        anySucceeded = true;
                    }
                }
            }
            return anySucceeded;
        }
        finally
        {
            DestroyPhysicalMonitors(count, monitors);
        }
    }
}
