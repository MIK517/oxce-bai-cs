using Oxce.Engine.Widgets;

namespace Oxce.Engine.Battlescape;

/// <summary>What the buttons of <see cref="ExtendedBattlescapeLinksState"/> do in the battlescape below, once the window has closed. <paramref name="Last"/> is the debug mode with the option <c>debug</c>, else the view of all levels.</summary>
public sealed record BattlescapeLinks(Action TouchButtons, Action NightVision, Action PersonalLights, Action Brightness, Action TurnDiary, Action Briefing, Action Notes, Action Music, Action Last);

/// <summary><c>ExtendedBattlescapeLinksState</c>: the battlescape's keys as buttons. The text of the last one while the debug mode is on comes with that mode (Phase 8 branch 11).</summary>
public sealed class ExtendedBattlescapeLinksState : ExtendedLinksWindow
{
    /// <param name="context">The screen context.</param>
    /// <param name="links">What the buttons do.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    public ExtendedBattlescapeLinksState(ScreenContext context, BattlescapeLinks links, int depth)
        : base(context, depth, high: true)
    {
        ArgumentNullException.ThrowIfNull(links);
        TouchButtons = Link(0, "STR_TOGGLE_TOUCH_BUTTONS", links.TouchButtons);
        NightVision = Link(1, "STR_TOGGLE_NIGHT_VISION", links.NightVision);
        PersonalLights = Link(2, "STR_TOGGLE_PERSONAL_LIGHTING", links.PersonalLights);
        Brightness = Link(3, "STR_TOGGLE_BRIGHTNESS", links.Brightness);
        TurnDiary = Link(4, "STR_HIT_LOG", links.TurnDiary);
        Briefing = Link(5, "STR_BRIEFING", links.Briefing);
        Notes = Link(6, Context.Ui.ReplacesNotesLink ? "STR_NO_EXPERIENCE_YET" : "STR_NOTES", links.Notes);
        Music = Link(7, "STR_SELECT_MUSIC_TRACK", links.Music);
        Last = Link(8, Context.Ui.Debug ? "STR_TOGGLE_DEBUG_MODE" : "STR_MULTI_LEVEL_VIEW", links.Last);
    }

    public TextButton TouchButtons { get; }
    public TextButton NightVision { get; }
    public TextButton PersonalLights { get; }
    public TextButton Brightness { get; }
    public TextButton TurnDiary { get; }
    public TextButton Briefing { get; }
    public TextButton Notes { get; }
    public TextButton Music { get; }
    public TextButton Last { get; }
}
