using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>OptionsGeoscapeState</c>: the globe's scrolling, the speeds and what it shows; stored until the geoscape is ported (Phase 8 branch 7).</summary>
public sealed class OptionsGeoscapeState : OptionsBaseState
{
    private const string PageCategory = "geoscapeMenu";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsGeoscapeState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth)
    {
        SetCategory(Geoscape);

        var dragTitle = new Text(114, 9, 206, 8);
        DragScroll = new ComboBox(this, 104, 16, 206, 18);
        var scrollTitle = new Text(114, 9, 94, 8);
        ScrollSpeed = new Slider(104, 16, 94, 18);
        var dogfightTitle = new Text(114, 9, 206, 40);
        DogfightSpeed = new Slider(104, 16, 206, 50);
        var clockTitle = new Text(114, 9, 94, 40);
        ClockSpeed = new Slider(104, 16, 94, 50);

        var globeTitle = new Text(114, 9, 94, 82);
        GlobeCountries = new ToggleTextButton(104, 16, 94, 92);
        GlobeRadars = new ToggleTextButton(104, 16, 94, 110);
        GlobePaths = new ToggleTextButton(104, 16, 94, 128);

        var optionsTitle = new Text(114, 9, 206, 82);
        ShowFunds = new ToggleTextButton(104, 16, 206, 92);

        Add(scrollTitle, "text", PageCategory);
        Add(ScrollSpeed, "button", PageCategory);
        Add(dogfightTitle, "text", PageCategory);
        Add(DogfightSpeed, "button", PageCategory);
        Add(clockTitle, "text", PageCategory);
        Add(ClockSpeed, "button", PageCategory);
        Add(globeTitle, "text", PageCategory);
        Add(GlobeCountries, "button", PageCategory);
        Add(GlobeRadars, "button", PageCategory);
        Add(GlobePaths, "button", PageCategory);
        Add(optionsTitle, "text", PageCategory);
        Add(ShowFunds, "button", PageCategory);
        Add(dragTitle, "text", PageCategory);
        Add(DragScroll, "button", PageCategory);

        CenterAllSurfaces();

        dragTitle.SetText(Tr("STR_DRAG_SCROLL").Text);
        SetDragScroll(DragScroll, "geoDragScrollButton");

        // A lower number is faster, so the sliders run backwards.
        scrollTitle.SetText(Tr("STR_SCROLL_SPEED").Text);
        SetSlider(ScrollSpeed, "geoScrollSpeed", 100, 10, "STR_SCROLL_SPEED_GEO_DESC");
        dogfightTitle.SetText(Tr("STR_DOGFIGHT_SPEED").Text);
        SetSlider(DogfightSpeed, "dogfightSpeed", 50, 20, "STR_DOGFIGHT_SPEED_DESC");
        clockTitle.SetText(Tr("STR_CLOCK_SPEED").Text);
        SetSlider(ClockSpeed, "geoClockSpeed", 250, 10, "STR_CLOCK_SPEED_DESC");

        globeTitle.SetText(Tr("STR_GLOBE_DETAILS").Text);
        SetToggle(GlobeCountries, "STR_GLOBE_COUNTRIES", "globeDetail");
        SetToggle(GlobeRadars, "STR_GLOBE_RADARS", "globeRadarLines");
        SetToggle(GlobePaths, "STR_GLOBE_FLIGHT_PATHS", "globeFlightPaths");

        optionsTitle.SetText(Tr("STR_USER_INTERFACE_OPTIONS").Text);
        SetToggle(ShowFunds, "STR_SHOW_FUNDS", "showFundsOnGeoscape");
    }

    public ComboBox DragScroll { get; }

    public Slider ScrollSpeed { get; }

    public Slider DogfightSpeed { get; }

    public Slider ClockSpeed { get; }

    public ToggleTextButton GlobeCountries { get; }

    public ToggleTextButton GlobeRadars { get; }

    public ToggleTextButton GlobePaths { get; }

    public ToggleTextButton ShowFunds { get; }
}
