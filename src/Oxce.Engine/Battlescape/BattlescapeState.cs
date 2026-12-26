using System.Collections.Immutable;
using Oxce.Core.Graphics;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The reference's <c>BattlescapeState</c>: the battle's screen, with the <see cref="Map"/> and the panel over its bottom. It shows the client's model
/// (<see cref="BattlePresentationModel"/>) and what the host answers of the selected unit, and decides nothing.
/// </summary>
/// <remarks>With a <see cref="BattleUiContext"/> it is the screen the battle is played on; without one, for tests, it shows the model alone.</remarks>
public sealed partial class BattlescapeState : ScreenState
{
    /// <summary>VISIBLE_MAX: the buttons of the units in sight.</summary>
    public const int VisibleUnitCount = 10;

    /// <summary>DEFAULT_ANIM_SPEED: the milliseconds between two steps of the animation.</summary>
    public const int AnimationInterval = 100;

    private const string Category = "battlescape";
    private const int AmmoSlots = 4;
    private const int MedikitSlots = 3;
    private const int SpecialButtonWidth = 32;
    private const int SpecialButtonCount = 3;

    // The hack of the reference for the one transparent pixel of TFTD's panel.
    private const int HoleX = 46, HoleY = 44;
    private const byte HoleColor = 8;

    private readonly BattleSprites _sprites;
    private readonly BigItemSprite _bigItems;
    private readonly IBattlePlayerQueries _queries;
    private readonly WidgetGroup<BattlescapeButton> _reserve = new();
    private readonly WidgetTimer _animationTimer;
    private readonly Action _animate;
    private readonly BattleAnimator _animator;
    private readonly Action _tick;
    private readonly int[] _specialPositions = new int[SpecialButtonCount];
    private readonly byte _twoHandedRed, _twoHandedGreen, _tooltipColor, _medikitRed, _medikitGreen, _medikitBlue, _medikitOrange, _healthColor;
    private bool _firstInit = true;

    /// <summary>The option <c>oxceLinks</c> as the panel is drawn.</summary>
    private bool _links;
    private RuntimeLanguage? _language;

    /// <param name="context">The application's context.</param>
    /// <param name="sprites">The battle's sprites.</param>
    /// <param name="scripts">The content's presentation scripts.</param>
    /// <param name="model">The battle as the player is shown it.</param>
    /// <param name="queries">The host's answers of the selected unit.</param>
    /// <param name="tftd">Whether the mod <c>xcom2</c> is active (<see cref="Map"/>).</param>
    public BattlescapeState(ScreenContext context, BattleSprites sprites, IBattlePresentationScripts scripts, BattlePresentationModel model, IBattlePlayerQueries queries, bool tftd)
        : base(context)
    {
        _sprites = sprites ?? throw new ArgumentNullException(nameof(sprites));
        _queries = queries ?? throw new ArgumentNullException(nameof(queries));
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(model);
        var (screenWidth, screenHeight) = (context.BaseWidth, context.BaseHeight);
        Map = new Map(context, sprites, scripts, model, tftd, screenWidth, screenHeight) { Queries = queries };
        _bigItems = new BigItemSprite(sprites, Map.Scripts);
        var (x, y) = (screenWidth / 2 - Map.IconWidth / 2, screenHeight - Map.IconHeight);

        (_twoHandedRed, _twoHandedGreen, _tooltipColor) = (Color("twoHandedRed"), Color("twoHandedGreen"), Color("textTooltip"));
        (_medikitRed, _medikitGreen, _medikitBlue, _medikitOrange) = (Group("medikitRed"), Group("medikitGreen"), Group("medikitBlue"), Group("medikitOrange"));

        Icons = new InteractiveSurface(Map.IconWidth, Map.IconHeight, x, y);
        LayerNumber = new NumberText(3, 5, x + 232, y + 6);
        Rank = new Surface(26, 23, x + 107, y + 33);
        RankTiny = new Surface(7, 7, x + 135, y + 33);
        UnitName = new Text(136, 10, x + 135, y + 32);
        var step = model.ManaBar ? 3 : 4;
        TimeUnits = new NumberText(15, 5, x + 136, y + 42);
        Energy = new NumberText(15, 5, x + 154, y + 42);
        Health = new NumberText(15, 5, x + 136, y + 50);
        Morale = new NumberText(15, 5, x + 154, y + 50);
        TimeUnitsBar = StatBar(0);
        EnergyBar = StatBar(1);
        HealthBar = StatBar(2);
        MoraleBar = StatBar(3);
        ManaBar = model.ManaBar ? StatBar(4) : null;
        Warning = new WarningMessage(224, 24, x + 48, y + 32, () => Context.Clock());
        Debug = new Text(300, 10, 20, 0);
        Tooltip = new Text(300, 10, x + 2, y - 10);

        ChangePalettes(model.EnviroEffectsId);
        SetPaletteByDepth(model.Depth);

        Add(Map);
        Add(Icons);
        DrawIcons();
        Panel(Rank, "rank");
        Panel(RankTiny, "rank");
        UnitUpButton = Button("buttonUnitUp", 32, 16, 48, 0, "STR_UNIT_LEVEL_ABOVE");
        UnitDownButton = Button("buttonUnitDown", 32, 16, 48, 16, "STR_UNIT_LEVEL_BELOW");
        MapUpButton = Button("buttonMapUp", 32, 16, 80, 0, "STR_VIEW_LEVEL_ABOVE");
        MapDownButton = Button("buttonMapDown", 32, 16, 80, 16, "STR_VIEW_LEVEL_BELOW");
        MinimapButton = Button("buttonShowMap", 32, 16, 112, 0, "STR_MINIMAP");
        KneelButton = Button("buttonKneel", 32, 16, 112, 16, "STR_KNEEL");
        InventoryButton = Button("buttonInventory", 32, 16, 144, 0, "STR_INVENTORY");
        CenterButton = Button("buttonCenter", 32, 16, 144, 16, "STR_CENTER_SELECTED_UNIT");
        NextUnitButton = Button("buttonNextSoldier", 32, 16, 176, 0, "STR_NEXT_UNIT");
        NextStopButton = Button("buttonNextStop", 32, 16, 176, 16, "STR_DESELECT_UNIT");
        LayersButton = Button("buttonShowLayers", 32, 16, 208, 0, LayersTooltip);
        Panel(LayerNumber, "numLayers");
        OptionsButton = Button("buttonHelp", 32, 16, 208, 16, "STR_OPTIONS");
        EndTurnButton = Button("buttonEndTurn", 32, 16, 240, 0, "STR_END_TURN", ShowTurnTooltip);
        AbortButton = Button("buttonAbort", 32, 16, 240, 16, "STR_ABORT_MISSION");
        StatsButton = new InteractiveSurface(164, 23, x + 107, y + 33);
        Panel(StatsButton, "buttonStats");
        Explain(StatsButton, "STR_UNIT_STATS");
        Panel(UnitName, "textName");
        HasAvatar = sprites.FindPanel("AvatarBackground") is not null;
        if (HasAvatar)
        {
            // The small rank stands before the name.
            RankTiny.SetX(UnitName.X);
            RankTiny.SetY(UnitName.Y + 1);
            UnitName.SetWidth(UnitName.Width - 8);
            UnitName.SetX(UnitName.X + 8);
        }
        Panel(TimeUnits, "numTUs");
        Panel(Energy, "numEnergy");
        Panel(Health, "numHealth");
        Panel(Morale, "numMorale");
        Panel(TimeUnitsBar, "barTUs");
        Panel(EnergyBar, "barEnergy");
        Panel(HealthBar, "barHealth");
        Panel(MoraleBar, "barMorale");
        if (ManaBar is not null) Panel(ManaBar, "barMana");
        ReserveNoneButton = Button("buttonReserveNone", 17, 11, 60, 33, "STR_DONT_RESERVE_TIME_UNITS");
        ReserveSnapButton = Button("buttonReserveSnap", 17, 11, 78, 33, "STR_RESERVE_TIME_UNITS_FOR_SNAP_SHOT");
        ReserveAimedButton = Button("buttonReserveAimed", 17, 11, 60, 45, "STR_RESERVE_TIME_UNITS_FOR_AIMED_SHOT");
        ReserveAutoButton = Button("buttonReserveAuto", 17, 11, 78, 45, "STR_RESERVE_TIME_UNITS_FOR_AUTO_SHOT");
        ReserveKneelButton = Button("buttonReserveKneel", 10, 23, 96, 33, "STR_RESERVE_TIME_UNITS_FOR_KNEEL");
        ZeroTimeUnitsButton = Button("buttonZeroTUs", 10, 23, 49, 33, "STR_EXPEND_ALL_TIME_UNITS");
        (LeftHand, RightHand) = (new HandPanel(this, x + 8, y, right: false), new HandPanel(this, x + 280, y, right: true));
        AddHands();
        for (var index = 0; index < VisibleUnitCount; index++) AddVisibleUnitButton(index);
        Panel(Warning, "warning");
        Add(Debug);
        Panel(Tooltip, "textTooltip");
        LaunchButton = Special(0, 0);
        PsiButton = Special(1, 25);
        SpecialButton = Special(1, 25);
        SkillsButton = Special(1, 25);
        Explain(SpecialButton, "STR_USE_SPECIAL_ITEM", surface => ShowItemTooltip(surface, _info?.SpecialIconItem?.ItemId));
        for (var index = 0; index < SpecialButtonCount; index++) _specialPositions[index] = screenWidth - SpecialButtonWidth * (index + 1);
        (CtrlButton, AltButton, ShiftButton, RightButton, MiddleButton) = (Touch(0), Touch(1), Touch(2), Touch(3), Touch(4));

        Map.Init();
        (_squadSightColor, _woundedColor, _passingOutColor) = (Color("squadsightUnits"), Color("woundedUnits"), Color("passingOutUnits"));
        StartVision(model.Vision);
        LayerNumber.SetColor(14);
        LayerNumber.SetValue(1);
        KneelButton.AllowToggleInversion();
        ReserveKneelButton.AllowToggleInversion();
        ZeroTimeUnitsButton.AllowClickInversion();
        var warning = Element("warning");
        Warning.SetColor(unchecked((byte)(warning.Color2 ?? int.MaxValue)));
        Warning.SetTextColor(unchecked((byte)(warning.Color ?? int.MaxValue)));
        UnitName.SetHighContrast(true);
        foreach (var bar in new[] { TimeUnitsBar, EnergyBar, HealthBar, MoraleBar, ManaBar }) bar?.SetScale(1.0);
        Debug.SetColor(8 * 16 & 0xff);
        Debug.SetHighContrast(true);
        Tooltip.SetHighContrast(true);
        _healthColor = HealthBar.Color;
        Icons.OnMouseIn(_ => Map.MouseOverIcons = true);
        Icons.OnMouseOut(_ => Map.MouseOverIcons = false);
        _animationTimer = new WidgetTimer(AnimationInterval, () => Context.Clock());
        _animate = Animate;
        _animator = new BattleAnimator(Map, Play);
        _tick = Tick;

        Bar StatBar(int row) => new(102, 3, x + 170, y + 41 + step * row);

        void Panel(Surface surface, string id) => Add(surface, id, Category, Icons);

        BattlescapeButton Button(string id, int width, int height, int left, int top, string tooltip, Action<InteractiveSurface>? show = null)
        {
            var button = new BattlescapeButton(width, height, x + left, y + top);
            Panel(button, id);
            Explain(button, tooltip, show);
            return button;
        }

        void AddHands()
        {
            Panel(LeftHand.Picture, "buttonLeftHand");
            Panel(RightHand.Picture, "buttonRightHand");
            for (var slot = 0; slot < AmmoSlots; slot++)
            {
                Panel(LeftHand.Ammo[slot], "numAmmoLeft");
                Panel(RightHand.Ammo[slot], "numAmmoRight");
            }
            for (var slot = 0; slot < MedikitSlots; slot++)
            {
                Panel(LeftHand.Medikit[slot], "numMedikitLeft");
                Panel(RightHand.Medikit[slot], "numMedikitRight");
            }
            Panel(LeftHand.TwoHanded, "numTwoHandedIndicatorLeft");
            Panel(RightHand.TwoHanded, "numTwoHandedIndicatorRight");
            Explain(LeftHand.Picture, "STR_USE_LEFT_HAND", surface => ShowItemTooltip(surface, HeldItem(right: false)));
            Explain(RightHand.Picture, "STR_USE_RIGHT_HAND", surface => ShowItemTooltip(surface, HeldItem(right: true)));
        }

        void AddVisibleUnitButton(int index)
        {
            if (Element("visibleUnits") is not { X: { } left, Y: { } top, Color: { } color }) throw new InvalidOperationException("The battlescape interface's visibleUnits element needs a position and a colour.");
            var button = new InteractiveSurface(15, 12, x + left, y + top - index * 13);
            // The number 10 is centred by two pixels.
            var number = new NumberText(15, 12, button.X + (index == VisibleUnitCount - 1 ? 4 : 6), button.Y + 4);
            Add(button);
            Add(number);
            number.SetColor(unchecked((byte)color));
            number.SetValue((uint)index + 1);
            button.SetVisible(false);
            number.SetVisible(false);
            // Its text says whom it stands for (ShowVisibleUnits).
            Explain(button, "");
            _visibleUnits.Add((button, number));
        }

        BattlescapeButton Special(int frame, int top)
        {
            var button = new BattlescapeButton(SpecialButtonWidth, 24, screenWidth - SpecialButtonWidth, top);
            button.SetVisible(false);
            Add(button);
            DrawOn(button, "SPICONS.DAT", frame);
            return button;
        }

        BattlescapeButton Touch(int index)
        {
            var button = new BattlescapeButton(32, 24, 2, 10 + 25 * index);
            Add(button);
            DrawOn(button, "Touch", 2 * index);
            var pressed = new Surface(button.Width, button.Height);
            DrawOn(pressed, "Touch", 2 * index + 1);
            button.InitSurfaces(pressed);
            button.AllowToggleInversion();
            button.SetVisible(false);
            return button;
        }

        RuntimeInterfaceElement Element(string id) => context.Content.GetInterface(Category).GetElement(id);

        byte Color(string id) => unchecked((byte)(Element(id).Color ?? int.MaxValue));

        // The medikit's colours are groups of the palette (Palette::blockOffset).
        byte Group(string id) => unchecked((byte)(Color(id) * 16));
    }

    public Map Map { get; }

    /// <summary>The panel's picture, which the buttons are cut from.</summary>
    public InteractiveSurface Icons { get; }

    public BattlescapeButton UnitUpButton { get; }
    public BattlescapeButton UnitDownButton { get; }
    public BattlescapeButton MapUpButton { get; }
    public BattlescapeButton MapDownButton { get; }
    public BattlescapeButton MinimapButton { get; }
    public BattlescapeButton KneelButton { get; }
    public BattlescapeButton InventoryButton { get; }
    public BattlescapeButton CenterButton { get; }
    public BattlescapeButton NextUnitButton { get; }
    public BattlescapeButton NextStopButton { get; }
    public BattlescapeButton LayersButton { get; }
    public BattlescapeButton OptionsButton { get; }
    public BattlescapeButton EndTurnButton { get; }
    public BattlescapeButton AbortButton { get; }
    public BattlescapeButton ReserveNoneButton { get; }
    public BattlescapeButton ReserveSnapButton { get; }
    public BattlescapeButton ReserveAimedButton { get; }
    public BattlescapeButton ReserveAutoButton { get; }
    public BattlescapeButton ReserveKneelButton { get; }
    public BattlescapeButton ZeroTimeUnitsButton { get; }

    /// <summary>The unit's numbers, a click on which opens its information.</summary>
    public InteractiveSurface StatsButton { get; }

    /// <summary>The buttons of the screen's top right corner, hidden until they have a use.</summary>
    public BattlescapeButton LaunchButton { get; }
    public BattlescapeButton PsiButton { get; }
    public BattlescapeButton SpecialButton { get; }
    public BattlescapeButton SkillsButton { get; }

    /// <summary>The buttons of a touch screen (<c>toggleTouchButtons</c>), hidden.</summary>
    public BattlescapeButton CtrlButton { get; }
    public BattlescapeButton AltButton { get; }
    public BattlescapeButton ShiftButton { get; }
    public BattlescapeButton RightButton { get; }
    public BattlescapeButton MiddleButton { get; }

    /// <summary>The number of levels that the map shows.</summary>
    public NumberText LayerNumber { get; }

    public HandPanel LeftHand { get; }
    public HandPanel RightHand { get; }

    /// <summary>The rank's picture, or with <see cref="HasAvatar"/> the soldier's, and then the small rank before the name.</summary>
    public Surface Rank { get; }
    public Surface RankTiny { get; }
    public Text UnitName { get; }
    public NumberText TimeUnits { get; }
    public NumberText Energy { get; }
    public NumberText Health { get; }
    public NumberText Morale { get; }
    public Bar TimeUnitsBar { get; }
    public Bar EnergyBar { get; }
    public Bar HealthBar { get; }
    public Bar MoraleBar { get; }

    /// <summary>The mana's bar; null in a battle without it (<see cref="BattlePresentationModel.ManaBar"/>).</summary>
    public Bar? ManaBar { get; }

    public WarningMessage Warning { get; }
    public Text Debug { get; }
    public Text Tooltip { get; }

    /// <summary>Whether a mod has the image <c>AvatarBackground</c>, over which the panel shows a soldier's face.</summary>
    public bool HasAvatar { get; }

    /// <summary>The buttons of the units in sight with their numbers, those of nobody hidden.</summary>
    public IReadOnlyList<(InteractiveSurface Button, NumberText Number)> VisibleUnits => _visibleUnits;

    private readonly List<(InteractiveSurface Button, NumberText Number)> _visibleUnits = [];

    /// <summary>BattlescapeState::init.</summary>
    public override void Init()
    {
        base.Init();
        // The options screens or an information screen may have changed the base resolution meanwhile.
        if ((Map.Width, Map.Height) != (Context.BaseWidth, Context.BaseHeight)) Fit(Context.BaseWidth, Context.BaseHeight, Map.Width, Map.Height);
        if (!ReferenceEquals(_language, Context.Language))
        {
            if (_language is not null) InitTexts();
            _language = Context.Language;
        }
        if (_links != Context.Ui.ExtendedLinks) ShowLinks();
        _animationTimer.Start();
        _animator.Start();
        Map.SetFocus(true);
        if (_firstInit)
        {
            foreach (var button in new[] { ReserveNoneButton, ReserveSnapButton, ReserveAimedButton, ReserveAutoButton }) button.SetGroup(_reserve);
            _firstInit = false;
            _opensTurn = _battle is not null;
        }
        RestartView();
        if (_battle is not null) Revealed();
        _shown = null;
        Refresh();
        Tooltip.SetText("");
    }

    /// <summary>BattlescapeState::think: the panel follows the battle, then the widgets' timers and the animation.</summary>
    public override void Think()
    {
        Play();
        // What follows the battle, or a window, may have come over it.
        if (_battle is not null && !IsTop) return;
        Refresh();
        base.Think();
        _animationTimer.Think(_animate);
    }

    /// <summary>BattlescapeState::animate.</summary>
    public void Animate()
    {
        Map.Animate(redraw: true);
        BlinkVisibleUnits();
        BlinkHealthBar();
        // The hands stay as they are while something flies.
        if (Map.Projectile is null) DrawHands();
    }

    /// <summary>
    /// BattlescapeState::resize: with a scale that divides the screen the base resolution changes, the panel stays in the middle of the bottom and the special buttons at the right; the
    /// touch buttons and the debug text stay where they are.
    /// </summary>
    public override void Resize(ref int deltaX, ref int deltaY)
    {
        var display = Context.Display ?? throw new InvalidOperationException("A window is resized with the application's display.");
        var (oldWidth, oldHeight) = (display.BaseWidth, display.BaseHeight);
        if (display.ResizedBattlescapeBase is not { } size)
        {
            (deltaX, deltaY) = (0, 0);
            return;
        }
        (display.BaseWidth, display.BaseHeight) = size;
        (deltaX, deltaY) = (size.Width - oldWidth, size.Height - oldHeight);
        Fit(size.Width, size.Height, oldWidth, oldHeight);
    }

    private void Fit(int width, int height, int oldWidth, int oldHeight)
    {
        var (deltaX, deltaY) = (width - oldWidth, height - oldHeight);
        Map.Resize(width, height, oldWidth, oldHeight);
        foreach (var surface in Surfaces)
        {
            if (surface == Map || surface == Debug || surface == CtrlButton || surface == AltButton || surface == ShiftButton || surface == RightButton || surface == MiddleButton) continue;
            if (surface == PsiButton || surface == LaunchButton || surface == SpecialButton || surface == SkillsButton)
            {
                surface.SetX(surface.X + deltaX);
                continue;
            }
            surface.SetX(surface.X + deltaX / 2);
            surface.SetY(surface.Y + deltaY);
        }
        for (var index = 0; index < _specialPositions.Length; index++) _specialPositions[index] += deltaX;
    }

    /// <summary>BattlescapeState::resetPalettes: the battle's end puts back the palettes that its environment changed.</summary>
    public void ResetPalettes() => Context.ResetPalettes();

    /// <summary>The palette transformations of the battle's enviro effects, one after the other: a palette that took another's colours passes them on. One that does not exist changes nothing.</summary>
    private void ChangePalettes(string enviroEffectsId)
    {
        var changed = new Dictionary<string, ImmutableArray<Rgba32>>(StringComparer.Ordinal);
        foreach (var (name, source) in _sprites.EnviroPalettes(enviroEffectsId))
        {
            if (Colors(name) is not { } old || Colors(source) is not { } taken) continue;
            // Palette::copyFrom: a longer palette keeps the rest of its colours.
            changed[name] = taken.Length >= old.Length ? taken : [.. taken, .. old.AsSpan()[taken.Length..]];
        }
        Context.ChangedPalettes = changed;

        ImmutableArray<Rgba32>? Colors(string name) => changed.TryGetValue(name, out var now) ? now : Context.Content.Palettes.TryGetValue(name, out var palette) ? palette.Colors : null;
    }

    /// <summary>The bottom of <c>ICONS.PCK</c>, with the reserve buttons of <c>TFTDReserve</c> and the button of the extended links where a mod has them.</summary>
    private void DrawIcons()
    {
        if (Icons.Buffer is not { } icons) return;
        var top = ScreenContext.OriginalHeight - Map.IconHeight;
        icons.BlitShaded(_sprites.Panel("ICONS.PCK"), 0, -top, 0);
        if (_sprites.FindPanel("TFTDReserve") is { } reserve) icons.BlitShaded(reserve, 48, 176 - top, 0);
        if (Context.Content.GetInterface(Category).GetElement("icons").TftdMode) Icons.SetPixel(HoleX, HoleY, HoleColor);
        _links = Context.Ui.ExtendedLinks;
        var links = _links ? _sprites.FindPanel("oxceLinks") : null;
        if (links is not null) icons.BlitShaded(links, 208, 0, 0);
        LayerNumber.SetVisible(links is null);
    }

    private string LayersTooltip => _links ? "STR_EXTENDED_LINKS" : "STR_MULTI_LEVEL_VIEW";

    /// <summary>The option of the extended links was switched over the battle: the reference's new BattlescapeState draws the panel and cuts the button anew.</summary>
    private void ShowLinks()
    {
        Icons.Buffer?.Clear();
        DrawIcons();
        LayersButton.Copy(Icons);
        LayersButton.InitSurfaces();
        LayersButton.Tooltip = LayersTooltip;
    }

    /// <summary>Draws a frame over what a surface has; one that the set lacks is the reference's null pointer.</summary>
    private void DrawOn(Surface surface, string set, int frame) => surface.Buffer?.BlitShaded(
        _sprites.Set(set).Frame(frame) ?? throw new InvalidOperationException($"Image {frame} missing in '{set}' for the battle's panel."), 0, 0, 0);
}
