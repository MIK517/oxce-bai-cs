namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's <c>Timer</c> (Timer.cpp) as a widget uses it: a surface handler called at most once per
/// <see cref="Think"/> when the interval has passed on the clock (<c>slowTick</c>), the next interval counted from then.
/// </summary>
public sealed class WidgetTimer(int interval, Func<long> clock)
{
    private readonly Func<long> _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private long _frameSkipStart;

    /// <summary>Timer::setInterval: the time that has passed counts for the new one.</summary>
    public int Interval { get; set; } = interval;

    public bool IsRunning { get; private set; }

    public void Start()
    {
        _frameSkipStart = _clock();
        IsRunning = true;
    }

    public void Stop() => IsRunning = false;

    /// <summary>Timer::think with no state handler: the surface handler once, then the interval restarts now.</summary>
    public void Think(Action handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (!IsRunning || _clock() - _frameSkipStart < Interval) return;
        _frameSkipStart += Interval;
        handler();
        var start = _clock();
        if (start > _frameSkipStart) _frameSkipStart = start;
    }
}
