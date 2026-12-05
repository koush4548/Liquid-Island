using System.Runtime.InteropServices;

namespace LiquidIsland.Native;

/// <summary>
/// Manages Windows 11 DWM attributes and SetWindowCompositionAttribute (WCA_ACCENT_POLICY)
/// for real desktop backdrop blur/acrylic sampling behind the floating island.
/// </summary>
public static class DwmInterop
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    private enum AccentState
    {
        ACCENT_DISABLED = 0,
        ACCENT_ENABLE_GRADIENT = 1,
        ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
        ACCENT_ENABLE_BLURBEHIND = 3,
        ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
        ACCENT_INVALID_STATE = 5
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public int AccentFlags;
        public uint GradientColor; // ABGR
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    private const int WCA_ACCENT_POLICY = 19;

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    /// <summary>
    /// Applies real Windows 11 backdrop blur/acrylic sampling on the window HWND.
    /// Note: On AllowsTransparency=True WPF windows, SetWindowCompositionAttribute renders
    /// desktop blur behind opaque/semi-transparent pixels; clipping is synchronized via
    /// ApplyRoundedBackdropRegion so blur stays neatly inside the pill/panel contour.
    /// </summary>
    public static void ApplyBackdropBlur(IntPtr hwnd, bool enabled, bool isDarkTheme, double blurIntensity, double glassOpacity)
    {
        if (hwnd == IntPtr.Zero) return;

        try
        {
            int darkVal = isDarkTheme ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));

            int cornerPref = DWMWCP_ROUND;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

            AccentPolicy accent;
            if (!enabled || blurIntensity <= 0.05)
            {
                accent = new AccentPolicy { AccentState = AccentState.ACCENT_DISABLED };
            }
            else
            {
                // Keep WCA tint subtle so WPF's LiquidGlassSurface controls the crisp liquid aesthetics
                byte alpha = (byte)Math.Clamp((int)(glassOpacity * blurIntensity * 140), 12, 165);
                byte r = isDarkTheme ? (byte)22 : (byte)242;
                byte g = isDarkTheme ? (byte)28 : (byte)247;
                byte b = isDarkTheme ? (byte)38 : (byte)255;
                uint abgr = ((uint)alpha << 24) | ((uint)b << 16) | ((uint)g << 8) | r;

                accent = new AccentPolicy
                {
                    AccentState = blurIntensity >= 0.45
                        ? AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND
                        : AccentState.ACCENT_ENABLE_BLURBEHIND,
                    AccentFlags = 0,
                    GradientColor = abgr,
                    AnimationId = 0
                };
            }

            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new WindowCompositionAttributeData
                {
                    Attribute = WCA_ACCENT_POLICY,
                    SizeOfData = size,
                    Data = ptr
                };
                _ = SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
        catch
        {
            // Safe fallback: WPF layered translucency continues functioning even if WCA is unavailable
        }
    }

    /// <summary>
    /// Updates the Win32 rounded window region so DWM acrylic blur conforms tightly to the island's
    /// animated rounded silhouette instead of bleeding into a rectangular bounding box.
    /// </summary>
    public static void UpdateRoundedRegion(IntPtr hwnd, int pixelWidth, int pixelHeight, int cornerRadiusPx, bool clipEnabled)
    {
        if (hwnd == IntPtr.Zero || pixelWidth <= 0 || pixelHeight <= 0) return;

        if (!clipEnabled)
        {
            Win32Native.SetWindowRgn(hwnd, IntPtr.Zero, true);
            return;
        }

        int diameter = Math.Max(4, cornerRadiusPx * 2);
        IntPtr rgn = Win32Native.CreateRoundRectRgn(0, 0, pixelWidth + 1, pixelHeight + 1, diameter, diameter);
        if (rgn != IntPtr.Zero)
        {
            // Ownership of rgn transfers to Windows when SetWindowRgn succeeds
            if (Win32Native.SetWindowRgn(hwnd, rgn, true) == 0)
            {
                Win32Native.DeleteObject(rgn);
            }
        }
    }
}
