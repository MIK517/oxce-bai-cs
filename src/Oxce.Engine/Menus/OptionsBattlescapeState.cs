using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>OptionsBattlescapeState</c>: the map's scrolling, the speeds, the path preview and the messages; stored until the battlescape is ported (Phase 8 branch 3), but for the death notifications.</summary>
public sealed class OptionsBattlescapeState : OptionsBaseState
{
    private const string PageCategory = "battlescapeMenu";

    // PathPreview's flags.
    private const int PathArrows = 1;
    private const int PathTimeUnits = 2;
    private const int PathEnergy = 4;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsBattlescapeState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth)
    {
        SetCategory(Battlescape);

        var edgeTitle = new Text(114, 9, 94, 8);
        EdgeScroll = new ComboBox(this, 104, 16, 94, 18);
        var dragTitle = new Text(114, 9, 206, 8);
        DragScroll = new ComboBox(this, 104, 16, 206, 18);
        var scrollTitle = new Text(114, 9, 94, 40);
        ScrollSpeed = new Slider(104, 16, 94, 50);
        var fireTitle = new Text(114, 9, 206, 40);
        FireSpeed = new Slider(104, 16, 206, 50);
        var playerTitle = new Text(114, 9, 94, 72);
        PlayerSpeed = new Slider(104, 16, 94, 82);
        var alienTitle = new Text(114, 9, 206, 72);
        AlienSpeed = new Slider(104, 16, 206, 82);

        var previewTitle = new Text(114, 9, 94, 100);
        Arrows = new ToggleTextButton(104, 16, 94, 110);
        TimeUnitCost = new ToggleTextButton(58, 16, 94, 128);
        EnergyCost = new ToggleTextButton(44, 16, 154, 128);

        var optionsTitle = new Text(114, 9, 206, 100);
        Tooltips = new ToggleTextButton(104, 16, 206, 110);
        Deaths = new ToggleTextButton(104, 16, 206, 128);

        Add(edgeTitle, "text", PageCategory);
        Add(dragTitle, "text", PageCategory);
        Add(scrollTitle, "text", PageCategory);
        Add(ScrollSpeed, "button", PageCategory);
        Add(fireTitle, "text", PageCategory);
        Add(FireSpeed, "button", PageCategory);
        Add(playerTitle, "text", PageCategory);
        Add(PlayerSpeed, "button", PageCategory);
        Add(alienTitle, "text", PageCategory);
        Add(AlienSpeed, "button", PageCategory);
        Add(previewTitle, "text", PageCategory);
        Add(Arrows, "button", PageCategory);
        Add(TimeUnitCost, "button", PageCategory);
        Add(EnergyCost, "button", PageCategory);
        Add(optionsTitle, "text", PageCategory);
        Add(Tooltips, "button", PageCategory);
        Add(Deaths, "button", PageCategory);
        Add(EdgeScroll, "button", PageCategory);
        Add(DragScroll, "button", PageCategory);

        CenterAllSurfaces();

        var draft = Application.Options.Draft;
        edgeTitle.SetText(Tr("STR_EDGE_SCROLL").Text);
        SetList(EdgeScroll, [Tr("STR_DISABLED").Text, Tr("STR_TRIGGER_SCROLL").Text, Tr("STR_AUTO_SCROLL").Text], draft.GetInt("battleEdgeScroll"),
            selected => Set("battleEdgeScroll", selected), "STR_EDGE_SCROLL_DESC");

        dragTitle.SetText(Tr("STR_DRAG_SCROLL").Text);
        SetDragScroll(DragScroll, "battleDragScrollButton");

        scrollTitle.SetText(Tr("STR_SCROLL_SPEED").Text);
        SetSlider(ScrollSpeed, "battleScrollSpeed", 2, 20, "STR_SCROLL_SPEED_BATTLE_DESC");
        fireTitle.SetText(Tr("STR_FIRE_SPEED").Text);
        SetSlider(FireSpeed, "battleFireSpeed", 1, 20, "STR_FIRE_SPEED_DESC");
        // A lower number is faster, so these two run backwards.
        playerTitle.SetText(Tr("STR_PLAYER_MOVEMENT_SPEED").Text);
        SetSlider(PlayerSpeed, "battleXcomSpeed", 40, 1, "STR_PLAYER_MOVEMENT_SPEED_DESC");
        alienTitle.SetText(Tr("STR_COMPUTER_MOVEMENT_SPEED").Text);
        SetSlider(AlienSpeed, "battleAlienSpeed", 40, 1, "STR_COMPUTER_MOVEMENT_SPEED_DESC");

        previewTitle.SetText(Tr("STR_PATH_PREVIEW").Text);
        (ToggleTextButton Button, int Flag, string Text)[] previews =
            [(Arrows, PathArrows, "STR_PATH_ARROWS"), (TimeUnitCost, PathTimeUnits, "STR_PATH_TIME_UNIT_COST"), (EnergyCost, PathEnergy, "STR_PATH_ENERGY_COST")];
        foreach (var (button, flag, text) in previews)
        {
            SetToggle(button, text, (draft.GetInt("battleNewPreviewPath") & flag) != 0);
            button.OnMouseClick(_ => Set("battleNewPreviewPath", previews.Where(static preview => preview.Button.IsPressed).Sum(static preview => preview.Flag)));
        }

        optionsTitle.SetText(Tr("STR_USER_INTERFACE_OPTIONS").Text);
        SetToggle(Tooltips, "STR_TOOLTIPS", "battleTooltips");
        SetToggle(Deaths, "STR_DEATH_NOTIFICATIONS", "battleNotifyDeath");
    }

    public ComboBox EdgeScroll { get; }

    public ComboBox DragScroll { get; }

    public Slider ScrollSpeed { get; }

    public Slider FireSpeed { get; }

    public Slider PlayerSpeed { get; }

    public Slider AlienSpeed { get; }

    public ToggleTextButton Arrows { get; }

    public ToggleTextButton TimeUnitCost { get; }

    public ToggleTextButton EnergyCost { get; }

    public ToggleTextButton Tooltips { get; }

    public ToggleTextButton Deaths { get; }
}
