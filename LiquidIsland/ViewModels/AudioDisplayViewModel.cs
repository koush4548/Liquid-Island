using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class AudioDisplayViewModel : ObservableObject
{
    private readonly IVolumeService _volumeService;
    private readonly IBrightnessService _brightnessService;
    private bool _suppressVolumeWrite;
    private bool _suppressBrightnessWrite;
    private IntPtr _currentMonitorHandle;

    [ObservableProperty] private bool _isVolumeAvailable;
    [ObservableProperty] private int _volumePercent;
    [ObservableProperty] private bool _isMuted;

    [ObservableProperty] private bool _isBrightnessSupported;
    [ObservableProperty] private int _brightnessPercent;
    [ObservableProperty] private string _brightnessStatusMessage = "Checking display brightness support...";

    public AudioDisplayViewModel(IVolumeService volumeService, IBrightnessService brightnessService)
    {
        _volumeService = volumeService;
        _brightnessService = brightnessService;

        IsVolumeAvailable = _volumeService.IsAvailable;
        _suppressVolumeWrite = true;
        VolumePercent = _volumeService.VolumePercent;
        IsMuted = _volumeService.IsMuted;
        _suppressVolumeWrite = false;

        _volumeService.VolumeChanged += (_, args) =>
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _suppressVolumeWrite = true;
                IsVolumeAvailable = _volumeService.IsAvailable;
                VolumePercent = args.VolumePercent;
                IsMuted = args.IsMuted;
                _suppressVolumeWrite = false;
            });
        };
    }

    public void SetCurrentMonitorHandle(IntPtr monitorHandle)
    {
        _currentMonitorHandle = monitorHandle;
    }

    partial void OnVolumePercentChanged(int value)
    {
        if (_suppressVolumeWrite) return;
        _volumeService.SetVolume(value);
    }

    partial void OnBrightnessPercentChanged(int value)
    {
        if (_suppressBrightnessWrite || !IsBrightnessSupported) return;
        _ = ApplyBrightnessAsync(value);
    }

    public async Task RefreshBrightnessAsync()
    {
        BrightnessInfo info = await _brightnessService.GetBrightnessAsync(_currentMonitorHandle);
        Application.Current?.Dispatcher.Invoke(() =>
        {
            _suppressBrightnessWrite = true;
            IsBrightnessSupported = info.IsSupported;
            if (info.CurrentPercent.HasValue)
                BrightnessPercent = info.CurrentPercent.Value;
            BrightnessStatusMessage = info.StatusMessage;
            _suppressBrightnessWrite = false;
        });
    }

    private async Task ApplyBrightnessAsync(int value)
    {
        BrightnessInfo info = await _brightnessService.SetBrightnessAsync(_currentMonitorHandle, value);
        Application.Current?.Dispatcher.Invoke(() =>
        {
            IsBrightnessSupported = info.IsSupported;
            BrightnessStatusMessage = info.StatusMessage;
        });
    }

    [RelayCommand] private void VolumeUp() => _volumeService.StepVolume(5);
    [RelayCommand] private void VolumeDown() => _volumeService.StepVolume(-5);
    [RelayCommand] private void ToggleMute() => _volumeService.ToggleMute();

    [RelayCommand]
    private void OpenDisplaySettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:display") { UseShellExecute = true }); } catch { }
    }

    [RelayCommand]
    private void OpenSoundSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); } catch { }
    }
}
