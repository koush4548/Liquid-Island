using System.Media;
using LiquidIsland.Models;
using Microsoft.Win32;

namespace LiquidIsland.Services;

/// <summary>
/// Pomodoro / custom focus timer driven by UTC end timestamps (never tick-counting),
/// so sleep/hibernate/resume and CPU throttling never cause timer drift.
/// </summary>
public sealed class FocusTimerService : IFocusTimerService
{
    private readonly System.Timers.Timer _timer;
    private readonly object _sync = new();
    private readonly ILogService _log;

    private int _workMinutes = 25;
    private int _shortBreakMinutes = 5;
    private int _longBreakMinutes = 15;
    private bool _playSound = true;

    private FocusPhase _phase = FocusPhase.Idle;
    private TimeSpan _remaining = TimeSpan.FromMinutes(25);
    private TimeSpan _total = TimeSpan.FromMinutes(25);
    private DateTimeOffset? _phaseEndUtc;
    private bool _isRunning;
    private int _completedWorkSessions;
    private int _lastPublishedWholeSeconds = -1;
    private bool _disposed;

    public event EventHandler<FocusTimerSnapshot>? StateChanged;
    public event EventHandler<FocusPhase>? PhaseCompleted;

    public FocusTimerSnapshot Current
    {
        get
        {
            lock (_sync)
            {
                TimeSpan rem = GetEffectiveRemainingLocked();
                return new FocusTimerSnapshot(_phase, rem, _total, _isRunning, _completedWorkSessions);
            }
        }
    }

    public FocusTimerService(ILogService log)
    {
        _log = log;
        _timer = new System.Timers.Timer(500) { AutoReset = true };
        _timer.Elapsed += OnTick;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public void Configure(int workMinutes, int shortBreakMinutes, int longBreakMinutes, bool playSound)
    {
        bool shouldPublish = false;
        lock (_sync)
        {
            _workMinutes = Math.Clamp(workMinutes, 1, 180);
            _shortBreakMinutes = Math.Clamp(shortBreakMinutes, 1, 60);
            _longBreakMinutes = Math.Clamp(longBreakMinutes, 1, 90);
            _playSound = playSound;

            if (!_isRunning && _phase == FocusPhase.Idle)
            {
                _total = TimeSpan.FromMinutes(_workMinutes);
                _remaining = _total;
                _phaseEndUtc = null;
                _lastPublishedWholeSeconds = -1;
                shouldPublish = true;
            }
        }

        if (shouldPublish) Publish();
    }

    public void StartOrResume()
    {
        lock (_sync)
        {
            if (_disposed) return;

            if (_phase == FocusPhase.Idle)
            {
                _phase = FocusPhase.Work;
                _total = TimeSpan.FromMinutes(_workMinutes);
                _remaining = _total;
            }

            if (_remaining <= TimeSpan.Zero)
                _remaining = _total;

            _phaseEndUtc = DateTimeOffset.UtcNow + _remaining;
            _isRunning = true;
            _lastPublishedWholeSeconds = -1;
            _timer.Start();
        }

        Publish();
    }

    public void Pause()
    {
        lock (_sync)
        {
            if (!_isRunning) return;
            _remaining = GetEffectiveRemainingLocked();
            _phaseEndUtc = null;
            _isRunning = false;
            _timer.Stop();
            _lastPublishedWholeSeconds = -1;
        }

        Publish();
    }

    public void Reset()
    {
        lock (_sync)
        {
            _timer.Stop();
            _isRunning = false;
            _phase = FocusPhase.Idle;
            _total = TimeSpan.FromMinutes(_workMinutes);
            _remaining = _total;
            _phaseEndUtc = null;
            _lastPublishedWholeSeconds = -1;
        }

        Publish();
    }

    public void SkipPhase()
    {
        AdvancePhase(notifyCompletion: false);
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _log.Info("FocusTimer", "System resumed from sleep; reconciling UTC focus timer deadline.");
            ReconcileClock(forcePublish: true);
        }
    }

    private void OnTick(object? sender, System.Timers.ElapsedEventArgs e)
    {
        ReconcileClock(forcePublish: false);
    }

    private void ReconcileClock(bool forcePublish)
    {
        bool completed = false;
        bool shouldPublish = false;

        lock (_sync)
        {
            if (_disposed || !_isRunning || !_phaseEndUtc.HasValue)
                return;

            TimeSpan rem = _phaseEndUtc.Value - DateTimeOffset.UtcNow;
            if (rem <= TimeSpan.Zero)
            {
                _remaining = TimeSpan.Zero;
                completed = true;
            }
            else
            {
                _remaining = rem;
                int wholeSec = (int)Math.Ceiling(rem.TotalSeconds);
                if (forcePublish || wholeSec != _lastPublishedWholeSeconds)
                {
                    _lastPublishedWholeSeconds = wholeSec;
                    shouldPublish = true;
                }
            }
        }

        if (completed)
            AdvancePhase(notifyCompletion: true);
        else if (shouldPublish)
            Publish();
    }

    private void AdvancePhase(bool notifyCompletion)
    {
        FocusPhase finished;
        bool playSound;

        lock (_sync)
        {
            finished = _phase;
            if (finished == FocusPhase.Work)
            {
                _completedWorkSessions++;
                _phase = (_completedWorkSessions % 4 == 0) ? FocusPhase.LongBreak : FocusPhase.ShortBreak;
            }
            else
            {
                _phase = FocusPhase.Work;
            }

            int minutes = _phase switch
            {
                FocusPhase.Work => _workMinutes,
                FocusPhase.ShortBreak => _shortBreakMinutes,
                FocusPhase.LongBreak => _longBreakMinutes,
                _ => _workMinutes
            };

            _total = TimeSpan.FromMinutes(minutes);
            _remaining = _total;
            _phaseEndUtc = null;
            _isRunning = false;
            _lastPublishedWholeSeconds = -1;
            _timer.Stop();
            playSound = _playSound;
        }

        if (notifyCompletion)
        {
            if (playSound)
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
            PhaseCompleted?.Invoke(this, finished);
        }

        Publish();
    }

    private TimeSpan GetEffectiveRemainingLocked()
    {
        if (_isRunning && _phaseEndUtc.HasValue)
        {
            var rem = _phaseEndUtc.Value - DateTimeOffset.UtcNow;
            return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
        }
        return _remaining;
    }

    private void Publish() => StateChanged?.Invoke(this, Current);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _timer.Stop();
        _timer.Elapsed -= OnTick;
        _timer.Dispose();
    }
}
