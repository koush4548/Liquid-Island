using System.IO;
using System.Runtime.InteropServices;

namespace LiquidIsland.Native;

/// <summary>
/// Direct non-admin P/Invoke into NVIDIA NVML (nvml.dll) shipped with NVIDIA GeForce drivers.
/// Provides real RTX 2050 GPU utilization, VRAM usage, and core temperature without elevation.
/// </summary>
public sealed class NvmlInterop : IDisposable
{
    private const int NVML_SUCCESS = 0;
    private const int NVML_TEMPERATURE_GPU = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlInitDelegate();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlShutdownDelegate();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetHandleByIndexDelegate(uint index, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetUtilizationRatesDelegate(IntPtr device, out NvmlUtilization utilization);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetTemperatureDelegate(IntPtr device, int sensorType, out uint temp);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvmlDeviceGetMemoryInfoDelegate(IntPtr device, out NvmlMemory memory);

    private IntPtr _module;
    private IntPtr _device;
    private bool _initialized;
    private NvmlShutdownDelegate? _shutdown;
    private NvmlDeviceGetUtilizationRatesDelegate? _getUtilization;
    private NvmlDeviceGetTemperatureDelegate? _getTemp;
    private NvmlDeviceGetMemoryInfoDelegate? _getMemory;

    public bool IsAvailable => _initialized && _device != IntPtr.Zero;

    public NvmlInterop()
    {
        TryInitialize();
    }

    private void TryInitialize()
    {
        string[] candidatePaths =
        [
            "nvml.dll",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll")
        ];

        foreach (string path in candidatePaths)
        {
            if (NativeLibrary.TryLoad(path, out _module))
                break;
        }

        if (_module == IntPtr.Zero) return;

        try
        {
            var init = GetProc<NvmlInitDelegate>("nvmlInit_v2") ?? GetProc<NvmlInitDelegate>("nvmlInit");
            var getHandle = GetProc<NvmlDeviceGetHandleByIndexDelegate>("nvmlDeviceGetHandleByIndex_v2")
                            ?? GetProc<NvmlDeviceGetHandleByIndexDelegate>("nvmlDeviceGetHandleByIndex");
            _shutdown = GetProc<NvmlShutdownDelegate>("nvmlShutdown");
            _getUtilization = GetProc<NvmlDeviceGetUtilizationRatesDelegate>("nvmlDeviceGetUtilizationRates");
            _getTemp = GetProc<NvmlDeviceGetTemperatureDelegate>("nvmlDeviceGetTemperature");
            _getMemory = GetProc<NvmlDeviceGetMemoryInfoDelegate>("nvmlDeviceGetMemoryInfo");

            if (init is null || getHandle is null) return;

            if (init() == NVML_SUCCESS)
            {
                _initialized = true;
                if (getHandle(0, out _device) != NVML_SUCCESS)
                {
                    _device = IntPtr.Zero;
                }
            }
        }
        catch
        {
            Dispose();
        }
    }

    private T? GetProc<T>(string name) where T : Delegate
    {
        return NativeLibrary.TryGetExport(_module, name, out IntPtr addr)
            ? Marshal.GetDelegateForFunctionPointer<T>(addr)
            : null;
    }

    public bool TrySample(out double gpuLoadPercent, out double? temperatureCelsius, out double? vramUsedGb, out double? vramTotalGb)
    {
        gpuLoadPercent = 0;
        temperatureCelsius = null;
        vramUsedGb = null;
        vramTotalGb = null;

        if (!IsAvailable) return false;

        try
        {
            if (_getUtilization is not null && _getUtilization(_device, out var util) == NVML_SUCCESS)
            {
                gpuLoadPercent = util.Gpu;
            }
            else
            {
                return false;
            }

            if (_getTemp is not null && _getTemp(_device, NVML_TEMPERATURE_GPU, out uint temp) == NVML_SUCCESS)
            {
                temperatureCelsius = temp;
            }

            if (_getMemory is not null && _getMemory(_device, out var mem) == NVML_SUCCESS && mem.Total > 0)
            {
                vramUsedGb = mem.Used / (1024.0 * 1024.0 * 1024.0);
                vramTotalGb = mem.Total / (1024.0 * 1024.0 * 1024.0);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_initialized)
        {
            try { _shutdown?.Invoke(); } catch { }
            _initialized = false;
        }
        if (_module != IntPtr.Zero)
        {
            NativeLibrary.Free(_module);
            _module = IntPtr.Zero;
        }
        _device = IntPtr.Zero;
    }
}
