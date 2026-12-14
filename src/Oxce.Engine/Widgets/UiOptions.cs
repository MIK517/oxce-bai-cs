using Oxce.Core.Options;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The interface options the reference's widgets read live from <c>Options</c> at draw time: one instance per screen
/// context (<see cref="ScreenContext.Ui"/>), which the app sets from the user options and Ctrl+U toggles.
/// </summary>
public sealed class UiOptions
{
    /// <summary>Options::debugUi: every text draws its bounds.</summary>
    public bool DebugUi { get; set; }

    /// <summary>
    /// Where a change made from inside the game goes back to the options the app saves (the reference flips the global
    /// that <c>Options::save</c> writes), as the option's id and its text value; the app sets it.
    /// </summary>
    public Action<string, string>? OptionWritten { get; set; }

    /// <summary>Game::run's Ctrl+U: the option flipped and written back, so a later <see cref="Apply"/> keeps it.</summary>
    public void ToggleDebugUi()
    {
        DebugUi = !DebugUi;
        OptionWritten?.Invoke("debugUi", DebugUi ? "true" : "false");
    }

    /// <summary>Takes the options' values (<c>debugUi</c>) at start and after an options change.</summary>
    public void Apply(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        DebugUi = options.GetBool("debugUi");
    }
}
