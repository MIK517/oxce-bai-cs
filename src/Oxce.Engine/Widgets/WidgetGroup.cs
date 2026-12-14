namespace Oxce.Engine.Widgets;

/// <summary>
/// The pointer a screen hands its grouped buttons (<c>TextButton **</c>, <c>ImageButton **</c>,
/// <c>BattlescapeButton **</c>): the group's selected button, which the screen sets first and a left press on a
/// grouped button moves to that button.
/// </summary>
public sealed class WidgetGroup<T>
    where T : class
{
    public T? Selected { get; set; }
}
