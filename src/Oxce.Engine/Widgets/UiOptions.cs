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

    /// <summary>Options::mousewheelSpeed: the rows a text list scrolls by a wheel notch.</summary>
    public int MousewheelSpeed { get; set; } = 3;

    /// <summary>Options::changeValueByMouseWheel: non-zero keeps a text list's wheel off its arrow columns.</summary>
    public int ChangeValueByMouseWheel { get; set; }

    /// <summary>Options::dragScrollTimeTolerance: the milliseconds a drag-scroll press may last and still be a click.</summary>
    public int DragScrollTimeTolerance { get; set; } = 300;

    /// <summary>Options::dragScrollPixelTolerance: the pixels a drag-scroll press may move and still be a click.</summary>
    public int DragScrollPixelTolerance { get; set; } = 10;

    /// <summary>Options::geoDragScrollButton and battleDragScrollButton: the mouse button that drag-scrolls each map.</summary>
    public int GeoDragScrollButton { get; set; } = 2;

    public int BattleDragScrollButton { get; set; }

    /// <summary>Options::battleDragScrollInvert: the map moves against the pointer.</summary>
    public bool BattleDragScrollInvert { get; set; }

    /// <summary>Options::battleScrollSpeed: the pixels that the battle's map moves at each step of a scroll by the edge or the keys.</summary>
    public int BattleScrollSpeed { get; set; } = 8;

    /// <summary>Options::battleEdgeScroll (<see cref="Battlescape.BattleEdgeScroll"/>): what makes the screen's edge scroll the battle's map.</summary>
    public int BattleEdgeScroll { get; set; } = 2;

    /// <summary>Options::oxceFOW: 0 for no fog of war on the battle's map, 1 to darken what the side has not seen in this turn, 2 what it does not see now.</summary>
    public int BattleFogOfWar { get; set; }

    /// <summary>Options::oxceFOWColor: the colour of what the fog covers, a group of the palette counted from 1; 0 keeps the sprites' own.</summary>
    public int BattleFogOfWarColor { get; set; } = 1;

    /// <summary>Options::saveOrder: the order of the lists of saves (<see cref="Menus.SaveOrder"/>).</summary>
    public int SaveOrder { get; private set; } = 3;

    /// <summary>A click on a list's column: the order kept and written back, as the reference sets the global.</summary>
    public void SetSaveOrder(int order)
    {
        SaveOrder = order;
        OptionWritten?.Invoke("saveOrder", order.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Takes the options' values (<c>debugUi</c>, the wheel's, the scrolling's of the maps, the fog of war's and the saves' order) at start and after an options change.
    /// </summary>
    public void Apply(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        DebugUi = options.GetBool("debugUi");
        MousewheelSpeed = options.GetInt("mousewheelSpeed");
        ChangeValueByMouseWheel = options.GetInt("changeValueByMouseWheel");
        DragScrollTimeTolerance = options.GetInt("dragScrollTimeTolerance");
        DragScrollPixelTolerance = options.GetInt("dragScrollPixelTolerance");
        GeoDragScrollButton = options.GetInt("geoDragScrollButton");
        BattleDragScrollButton = options.GetInt("battleDragScrollButton");
        BattleDragScrollInvert = options.GetBool("battleDragScrollInvert");
        BattleScrollSpeed = options.GetInt("battleScrollSpeed");
        BattleEdgeScroll = options.GetInt("battleEdgeScroll");
        BattleFogOfWar = options.GetInt("oxceFOW");
        BattleFogOfWarColor = options.GetInt("oxceFOWColor");
        SaveOrder = options.GetInt("saveOrder");
    }
}
