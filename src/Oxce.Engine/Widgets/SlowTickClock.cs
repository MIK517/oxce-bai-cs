namespace Oxce.Engine.Widgets;

/// <summary>
/// Timer.cpp's <c>slowTick</c> and <c>Timer::gameSlowSpeed</c>: a millisecond clock running slower by the speed, which
/// the widgets' timers read through <see cref="ScreenContext.Clock"/>. It keeps four fractional bits as the reference
/// does, and its quirks: the first reading starts from the tick count unshifted, and the last tick is kept shifted in
/// 32 bits.
/// </summary>
public sealed class SlowTickClock
{
    private const int Accurate = 4;
    private readonly Func<uint> _ticks;
    private bool _started;
    private uint _oldTime;
    private ulong _falseTime;

    /// <param name="ticks">SDL_GetTicks: the milliseconds since start, wrapping at 32 bits.</param>
    public SlowTickClock(Func<uint> ticks) => _ticks = ticks ?? throw new ArgumentNullException(nameof(ticks));

    /// <summary>Timer::gameSlowSpeed: 1, or 5 and 15 after <see cref="CycleSlowSpeed"/>.</summary>
    public uint GameSlowSpeed { get; private set; } = 1;

    /// <summary>Screen::handle's Alt+F8 in debug mode: 1, 5, 15 and back to 1.</summary>
    public void CycleSlowSpeed() => GameSlowSpeed = GameSlowSpeed switch
    {
        1 => 5,
        5 => 15,
        _ => 1,
    };

    /// <summary>slowTick().</summary>
    public uint Now()
    {
        if (!_started)
        {
            // The function's statics, initialised at its first call.
            _started = true;
            _oldTime = _ticks();
            _falseTime = (ulong)_oldTime << Accurate;
        }
        var newTime = (ulong)_ticks() << Accurate;
        unchecked
        {
            _falseTime += (newTime - _oldTime) / GameSlowSpeed;
            _oldTime = (uint)newTime;
            return (uint)(_falseTime >> Accurate);
        }
    }
}
