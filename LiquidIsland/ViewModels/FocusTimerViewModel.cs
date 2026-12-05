using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiquidIsland.Models;
using LiquidIsland.Services;

namespace LiquidIsland.ViewModels;

public sealed partial class FocusTimerViewModel : ObservableObject
{
    private readonly IFocusTimerService _timerService;
    private readonly ISettingsService _settingsService;

    [ObservableProperty] private string _timeDisplay = "25:00";
    [ObservableProperty] private string _phaseLabel = "Ready to Focus";
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private double _progressPercent;
    [ObservableProperty] private int _completedSessions;

    [ObservableProperty] private int _workMinutes = 25;
    [ObservableProperty] private int _shortBreakMinutes = 5;
    [ObservableProperty] private int _longBreakMinutes = 15;
    [ObservableProperty] private bool _playSound = true;

    public FocusTimerViewModel(IFocusTimerService timerService, ISettingsService settingsService)
    {
        _timerService = timerService;
        _settingsService = settingsService;
        _timerService.StateChanged += (_, snap) => Apply(snap);
        SyncFromSettings();
    }

    public void SyncFromSettings()
    {
        var s = _settingsService.Current;
        WorkMinutes = s.FocusWorkMinutes;
        ShortBreakMinutes = s.FocusShortBreakMinutes;
        LongBreakMinutes = s.FocusLongBreakMinutes;
        PlaySound = s.FocusPlaySoundOnComplete;
        _timerService.Configure(WorkMinutes, ShortBreakMinutes, LongBreakMinutes, PlaySound);
        Apply(_timerService.Current);
    }

    private void Apply(FocusTimerSnapshot snap)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            TimeDisplay = $"{(int)snap.Remaining.TotalMinutes:00}:{snap.Remaining.Seconds:00}";
            IsRunning = snap.IsRunning;
            CompletedSessions = snap.CompletedWorkSessions;
            PhaseLabel = snap.Phase switch
            {
                FocusPhase.Work => "Focus Session",
                FocusPhase.ShortBreak => "Short Break",
                FocusPhase.LongBreak => "Long Break",
                _ => "Ready to Focus"
            };
            ProgressPercent = snap.TotalDuration.TotalSeconds > 0
                ? Math.Clamp((1.0 - snap.Remaining.TotalSeconds / snap.TotalDuration.TotalSeconds) * 100.0, 0, 100)
                : 0;
        });
    }

    [RelayCommand]
    private void ToggleStartPause()
    {
        if (IsRunning) _timerService.Pause();
        else _timerService.StartOrResume();
    }

    [RelayCommand] private void Reset() => _timerService.Reset();
    [RelayCommand] private void SkipPhase() => _timerService.SkipPhase();

    [RelayCommand]
    private async Task ApplyPresetAsync(string? preset)
    {
        if (preset == "25-5") { WorkMinutes = 25; ShortBreakMinutes = 5; LongBreakMinutes = 15; }
        else if (preset == "50-10") { WorkMinutes = 50; ShortBreakMinutes = 10; LongBreakMinutes = 20; }
        else if (preset == "15-3") { WorkMinutes = 15; ShortBreakMinutes = 3; LongBreakMinutes = 10; }

        await ApplyCustomDurationsAsync();
    }

    [RelayCommand]
    private async Task ApplyCustomDurationsAsync()
    {
        var s = _settingsService.Current;
        s.FocusWorkMinutes = Math.Clamp(WorkMinutes, 1, 180);
        s.FocusShortBreakMinutes = Math.Clamp(ShortBreakMinutes, 1, 60);
        s.FocusLongBreakMinutes = Math.Clamp(LongBreakMinutes, 1, 90);
        s.FocusPlaySoundOnComplete = PlaySound;
        _timerService.Configure(s.FocusWorkMinutes, s.FocusShortBreakMinutes, s.FocusLongBreakMinutes, s.FocusPlaySoundOnComplete);
        await _settingsService.SaveAsync();
    }
}
