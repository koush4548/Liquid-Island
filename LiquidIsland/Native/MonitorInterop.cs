using System.Runtime.InteropServices;
using LiquidIsland.Models;

namespace LiquidIsland.Native;

/// <summary>
/// Multi-monitor enumeration with Per-Monitor DPI scaling via shcore.dll and user32.dll.
/// </summary>
public static class MonitorInterop
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int MDT_EFFECTIVE_DPI = 0;
    private const uint MONITORINFOF_PRIMARY = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public Win32Native.RECT rcMonitor;
        public Win32Native.RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref Win32Native.RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        int index = 1;

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref Win32Native.RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(hMon, ref mi))
            {
                double dpiScale = 1.0;
                if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX > 0)
                {
                    dpiScale = dpiX / 96.0;
                }

                bool isPrimary = (mi.dwFlags & MONITORINFOF_PRIMARY) != 0;
                string label = $"Display {index} ({mi.rcMonitor.Width}×{mi.rcMonitor.Height}, {(int)(dpiScale * 100)}%)"
                               + (isPrimary ? " • Primary" : "");

                list.Add(new MonitorInfo(
                    Handle: hMon,
                    DeviceName: mi.szDevice,
                    DisplayName: label,
                    IsPrimary: isPrimary,
                    DpiScale: dpiScale,
                    BoundsLeftPx: mi.rcMonitor.Left,
                    BoundsTopPx: mi.rcMonitor.Top,
                    BoundsWidthPx: mi.rcMonitor.Width,
                    BoundsHeightPx: mi.rcMonitor.Height,
                    WorkTopPx: mi.rcWork.Top));
                index++;
            }
            return true;
        }, IntPtr.Zero);

        return list;
    }

    public static IntPtr GetMonitorHandleForWindow(IntPtr hwnd) =>
        hwnd == IntPtr.Zero ? IntPtr.Zero : MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);

    public static bool IsForegroundWindowMaximizedOnMonitor(IntPtr islandHwnd, IntPtr targetMonitor)
    {
        IntPtr fg = Win32Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == islandHwnd) return false;

        if (MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST) != targetMonitor)
            return false;

        var wp = new Win32Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Win32Native.WINDOWPLACEMENT>() };
        if (!Win32Native.GetWindowPlacement(fg, ref wp))
            return false;

        return wp.showCmd == Win32Native.SW_SHOWMAXIMIZED;
    }
}
