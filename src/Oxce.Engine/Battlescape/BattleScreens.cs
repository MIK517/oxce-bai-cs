using Oxce.Engine.Widgets;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The battle's screens on the application's stack (ADR 0055), above the geoscape's state: the presentation layer's states as they
/// are and each 640x400 screen in a <see cref="LegacyLoopState"/>. A state pushed here is initialised, and one revealed is told,
/// at the application's next cycle, as every other state is.
/// </summary>
/// <param name="layer">The application's screen context, whose compositor is the stack.</param>
public sealed class BattleScreens(ScreenContext layer)
{
    public ScreenContext Layer { get; } = layer ?? throw new ArgumentNullException(nameof(layer));

    private ScreenCompositor Compositor => Layer.Screens
        ?? throw new InvalidOperationException("The battle's screens need the application's stack (ScreenContext.Screens).");

    /// <summary>What is on top of the application's stack: a 640x400 screen itself, not the state it is in, or a state of the layer; null for an empty stack.</summary>
    public object? Top => Compositor.Top is LegacyLoopState legacy ? legacy.Client : Compositor.Top;

    public void Push(ScreenState state) => Compositor.Push(state);

    /// <param name="screen">The 640x400 screen.</param>
    /// <param name="closed">Runs once the screen asked to exit and has left the stack.</param>
    public void Push(IIndexedLoopClient screen, Action? closed = null)
    {
        var state = State(screen, closed);
        if (IsInfoScreen(screen)) OpenInfoScreen();
        Push(state);
    }

    /// <summary>The top state leaves and <paramref name="state"/> takes its place; what is below is not revealed.</summary>
    public void Replace(ScreenState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Compositor.Pop();
        Push(state);
    }

    public void Replace(IIndexedLoopClient screen) => Replace(State(screen));

    /// <summary>The state a 640x400 screen of the battle is on the stack as.</summary>
    internal LegacyLoopState State(IIndexedLoopClient screen, Action? closed = null) => new(Layer, screen)
    {
        Closed = () =>
        {
            if (IsInfoScreen(screen)) CloseInfoScreen();
            (screen as BattleScreenBase)?.LeftStack();
            closed?.Invoke();
        },
        // BattlescapeState::resize, whose state is on the stack from the inventory before the first turn on.
        ResizedBase = screen is BattlescapeClient or BattleInventoryScreen ? static display => display.ResizedBattlescapeBase : null,
    };

    private static bool IsInfoScreen(IIndexedLoopClient screen) =>
        screen is BattleInventoryScreen or BattleMedikitScreen or BattleScannerScreen or BattleMindProbeScreen;

    /// <summary>
    /// <c>maximizeInfoScreens</c> in the constructors of <c>InventoryState</c>, <c>MedikitState</c>, <c>ScannerState</c> and <c>UnitInfoState</c>:
    /// 320x200 while the screen is open.
    /// </summary>
    internal void OpenInfoScreen()
    {
        if (Maximizes) UseBase(static _ => (ScreenContext.OriginalWidth, ScreenContext.OriginalHeight));
    }

    /// <summary>The same option when such a screen goes: the battlescape's base resolution again.</summary>
    internal void CloseInfoScreen()
    {
        if (Maximizes) UseBattlescapeBase();
    }

    private bool Maximizes => Layer.Display?.Settings.MaximizeInfoScreens == true;

    /// <summary>The geoscape's base resolution, which the briefing, the crash window and the debriefing are shown at.</summary>
    internal void UseGeoscapeBase() => UseBase(static display => display.GeoscapeBase);

    /// <summary>The battlescape's base resolution (<c>battlescapeScale</c>).</summary>
    internal void UseBattlescapeBase() => UseBase(static display => display.BattlescapeBase);

    private void UseBase(Func<Display, (int Width, int Height)> resolution) => (Layer.Display
        ?? throw new InvalidOperationException("The battle changes the base resolution, which needs the application's display.")).UseBase(resolution);
}
