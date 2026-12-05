using System.Diagnostics;
using System.Windows.Media;

namespace LiquidIsland.Helpers;

/// <summary>
/// Frame-driven Hooke's law damped spring solver for organic iOS-style pill <-> panel morphing.
/// Automatically unsubscribes from CompositionTarget.Rendering when all springs settle -> 0% idle cost.
/// </summary>
public sealed class SpringAnimator : IDisposable
{
    private sealed class SpringChannel
    {
        public double Value;
        public double Velocity;
        public double Target;
        public double Stiffness;
        public double Damping;
        public double Epsilon;
        public Action<double> Apply = default!;
    }

    private readonly Dictionary<string, SpringChannel> _channels = new();
    private readonly Stopwatch _clock = new();
    private double _lastSeconds;
    private bool _isRunning;
    private bool _disposed;

    public event EventHandler? FrameUpdated;
    public event EventHandler? Settled;

    public bool IsAnimating => _isRunning;

    public void Configure(string key, double initialValue, Action<double> apply, double stiffness = 360, double damping = 28, double epsilon = 0.08)
    {
        _channels[key] = new SpringChannel
        {
            Value = initialValue,
            Target = initialValue,
            Velocity = 0,
            Stiffness = stiffness,
            Damping = damping,
            Epsilon = epsilon,
            Apply = apply
        };
        apply(initialValue);
    }

    public void SetTarget(string key, double target, double? stiffness = null, double? damping = null, bool immediate = false)
    {
        if (_disposed || !_channels.TryGetValue(key, out var ch)) return;

        if (stiffness.HasValue) ch.Stiffness = stiffness.Value;
        if (damping.HasValue) ch.Damping = damping.Value;
        ch.Target = target;

        if (immediate)
        {
            ch.Value = target;
            ch.Velocity = 0;
            ch.Apply(target);
            FrameUpdated?.Invoke(this, EventArgs.Empty);
            return;
        }

        EnsureRunning();
    }

    public void Impulse(string key, double velocityDelta)
    {
        if (_disposed || !_channels.TryGetValue(key, out var ch)) return;
        ch.Velocity += velocityDelta;
        EnsureRunning();
    }

    public double GetCurrent(string key) => _channels.TryGetValue(key, out var ch) ? ch.Value : 0;

    private void EnsureRunning()
    {
        if (_isRunning || _disposed) return;
        _isRunning = true;
        _clock.Restart();
        _lastSeconds = 0;
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastSeconds, 0.001, 0.033); // Cap dt at 33ms to prevent instability on frame drops
        _lastSeconds = now;

        bool anyActive = false;

        foreach (var ch in _channels.Values)
        {
            double displacement = ch.Value - ch.Target;
            if (Math.Abs(displacement) <= ch.Epsilon && Math.Abs(ch.Velocity) <= ch.Epsilon)
            {
                if (ch.Value != ch.Target)
                {
                    ch.Value = ch.Target;
                    ch.Velocity = 0;
                    ch.Apply(ch.Value);
                }
                continue;
            }

            // Semi-implicit Euler integration of damped harmonic oscillator
            double force = -ch.Stiffness * displacement - ch.Damping * ch.Velocity;
            ch.Velocity += force * dt;
            ch.Value += ch.Velocity * dt;
            ch.Apply(ch.Value);
            anyActive = true;
        }

        FrameUpdated?.Invoke(this, EventArgs.Empty);

        if (!anyActive)
        {
            Stop();
            Settled?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Stop()
    {
        if (!_isRunning) return;
        CompositionTarget.Rendering -= OnRendering;
        _clock.Stop();
        _isRunning = false;
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _channels.Clear();
    }
}
