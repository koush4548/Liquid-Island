using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace LiquidIsland.Services;

/// <summary>
/// Real Windows CoreAudio default render endpoint volume service with live bidirectional OS sync.
/// Automatically rebinds when default audio output devices are plugged, unplugged, or switched.
/// </summary>
public sealed class VolumeService : IVolumeService, IMMNotificationClient
{
    private readonly ILogService _log;
    private readonly MMDeviceEnumerator? _enumerator;
    private MMDevice? _device;
    private readonly object _lock = new();
    private DateTime _lastInternalWriteUtc = DateTime.MinValue;
    private bool _disposed;

    public event EventHandler<(int VolumePercent, bool IsMuted, bool IsExternalChange)>? VolumeChanged;

    public bool IsAvailable
    {
        get { lock (_lock) return _device is not null; }
    }

    public int VolumePercent { get; private set; }
    public bool IsMuted { get; private set; }

    public VolumeService(ILogService log)
    {
        _log = log;
        try
        {
            _enumerator = new MMDeviceEnumerator();
            _enumerator.RegisterEndpointNotificationCallback(this);
            BindDefaultDevice();
        }
        catch (Exception ex)
        {
            _log.Error("Volume", "CoreAudio MMDeviceEnumerator initialization failed", ex);
            _device = null;
        }
    }

    private void BindDefaultDevice()
    {
        lock (_lock)
        {
            ReleaseDevice();
            if (_enumerator is null || _disposed) return;

            try
            {
                _device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var vol = _device.AudioEndpointVolume;
                VolumePercent = (int)Math.Round(vol.MasterVolumeLevelScalar * 100f);
                IsMuted = vol.Mute;
                vol.OnVolumeNotification += OnVolumeNotification;
            }
            catch (Exception ex)
            {
                _log.Warn("Volume", $"No active default audio render endpoint available: {ex.Message}");
                _device = null;
                VolumePercent = 0;
                IsMuted = true;
            }
        }
    }

    private void OnVolumeNotification(AudioVolumeNotificationData data)
    {
        int newVol = (int)Math.Round(data.MasterVolume * 100f);
        bool newMute = data.Muted;
        bool isExternal = (DateTime.UtcNow - _lastInternalWriteUtc).TotalMilliseconds > 250;

        VolumePercent = newVol;
        IsMuted = newMute;
        VolumeChanged?.Invoke(this, (newVol, newMute, isExternal));
    }

    public void SetVolume(int percent)
    {
        lock (_lock)
        {
            if (_device is null) return;
            try
            {
                int clamped = Math.Clamp(percent, 0, 100);
                _lastInternalWriteUtc = DateTime.UtcNow;
                _device.AudioEndpointVolume.MasterVolumeLevelScalar = clamped / 100f;
                if (clamped > 0 && _device.AudioEndpointVolume.Mute)
                    _device.AudioEndpointVolume.Mute = false;
                VolumePercent = clamped;
                IsMuted = _device.AudioEndpointVolume.Mute;
            }
            catch (Exception ex)
            {
                _log.Warn("Volume", $"SetVolume failed; rebinding audio endpoint: {ex.Message}");
                BindDefaultDevice();
            }
        }
    }

    public void StepVolume(int deltaPercent) => SetVolume(VolumePercent + deltaPercent);

    public void ToggleMute()
    {
        lock (_lock)
        {
            if (_device is null) return;
            try
            {
                _lastInternalWriteUtc = DateTime.UtcNow;
                _device.AudioEndpointVolume.Mute = !_device.AudioEndpointVolume.Mute;
                IsMuted = _device.AudioEndpointVolume.Mute;
            }
            catch (Exception ex)
            {
                _log.Warn("Volume", $"ToggleMute failed; rebinding audio endpoint: {ex.Message}");
                BindDefaultDevice();
            }
        }
    }

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia)
        {
            BindDefaultDevice();
            VolumeChanged?.Invoke(this, (VolumePercent, IsMuted, false));
        }
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState)
    {
        // Rebind if the active device was unplugged/disabled or a new device became available
        bool shouldRebind;
        lock (_lock)
            shouldRebind = _device is null || string.Equals(_device.ID, deviceId, StringComparison.OrdinalIgnoreCase);

        if (shouldRebind)
        {
            BindDefaultDevice();
            VolumeChanged?.Invoke(this, (VolumePercent, IsMuted, false));
        }
    }

    public void OnDeviceAdded(string pwstrDeviceId)
    {
        if (!IsAvailable)
        {
            BindDefaultDevice();
            VolumeChanged?.Invoke(this, (VolumePercent, IsMuted, false));
        }
    }

    public void OnDeviceRemoved(string deviceId) => OnDeviceStateChanged(deviceId, DeviceState.NotPresent);
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    private void ReleaseDevice()
    {
        if (_device is not null)
        {
            try { _device.AudioEndpointVolume.OnVolumeNotification -= OnVolumeNotification; } catch { }
            _device.Dispose();
            _device = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_lock)
        {
            ReleaseDevice();
            if (_enumerator is not null)
            {
                try { _enumerator.UnregisterEndpointNotificationCallback(this); } catch { }
                _enumerator.Dispose();
            }
        }
    }
}
