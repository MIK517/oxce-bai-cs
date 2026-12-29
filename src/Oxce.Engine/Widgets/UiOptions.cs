using Oxce.Core.Options;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The interface options the reference's widgets read live from <c>Options</c> at draw time: one instance per screen
/// context (<see cref="ScreenContext.Ui"/>), which the app sets from the user options and Ctrl+U toggles.
/// </summary>
public sealed class UiOptions
{
    /// <summary>How often <see cref="Apply"/> took options, for what a widget keeps of an answer that depends on them.</summary>
    public int Revision { get; private set; }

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

    /// <summary>Options::battleNewPreviewPath (<see cref="Battlescape.BattlePathPreview"/>): what the battle's map shows of a path; <c>traceAI</c> makes it the arrows and the time units (Map's constructor).</summary>
    public Battlescape.BattlePathPreview BattlePathPreview { get; set; }

    /// <summary>Whether <c>battleNewPreviewPath</c> asks for any of it, whatever <c>traceAI</c> says: a first click on the battle's map then shows the path, and a second walks.</summary>
    public bool PreviewsWalks { get; set; }

    /// <summary>Options::strafe: Ctrl and Alt with a click on the battle's map make a unit run, strafe or sneak, and turn a turret alone.</summary>
    public bool Strafe { get; set; }

    /// <summary>Options::battleConfirmFireMode: a first click marks the target, and a second on the same tile fires.</summary>
    public bool ConfirmFire { get; set; }

    /// <summary>Options::oxceBattleTouchButtonsEnabled: the battle shows the buttons that stand for keys and mouse buttons.</summary>
    public bool TouchButtons { get; private set; }

    /// <summary>Map's <c>_showInfoOnCursor</c>: Options::oxceShowAccuracyOnCrosshair, 1 for only with <c>battleUFOExtenderAccuracy</c>, 2 for always.</summary>
    public bool BattleCursorInfo { get; set; }

    /// <summary>Options::oxceDisableInfoOnThrowCursor.</summary>
    public bool BattleThrowCursorPlain { get; set; }

    /// <summary>Options::oxceSwapDontReselectActions: the left and the middle click of the battle's "next and stop" button in each other's place.</summary>
    public bool SwapSkipActions { get; set; }

    /// <summary>Options::oxceThumbButtons: the mouse's thumb buttons select the battle's next and last unit.</summary>
    public bool ThumbButtons { get; set; }

    /// <summary>Options::battleTooltips: the panel's buttons say what they do.</summary>
    public bool BattleTooltips { get; set; } = true;

    /// <summary>Options::oxceLinks: the panel's button for the levels shown opens the extended links.</summary>
    public bool ExtendedLinks { get; set; }

    /// <summary>Options::oxceLinksDisableTextEdit: the inventory's name is no edit field.</summary>
    public bool LinksDisableTextEdit { get; private set; }

    /// <summary>Options::oxceFatFingerLinks: the extended links' buttons are large, in two columns.</summary>
    public bool FatFingerLinks { get; private set; }

    /// <summary>Options::oxceReplaceNotesLink: the battle's extended links have the soldiers without experience in the notes' place.</summary>
    public bool ReplacesNotesLink { get; private set; }

    /// <summary>Options::debug.</summary>
    public bool Debug { get; private set; }

    /// <summary>Options::oxceMaxEquipmentLayoutTemplates: how many of the campaign's equipment layouts the windows list and the number keys reach.</summary>
    public int EquipmentLayoutsShown { get; private set; } = ModUserOptions.DefaultEquipmentLayoutTemplates;

    /// <summary>Options::oxcePersonalLayoutIncludingArmor: a soldier's personal layout is saved and shown with its armor.</summary>
    public bool PersonalLayoutWithArmor { get; private set; } = true;

    /// <summary>Options::oxceNightVisionColor: the colour of the battle's night vision, a group of the palette counted from 1.</summary>
    public int NightVisionColor { get; private set; } = 5;

    /// <summary>Options::oxceAutoNightVisionThreshold: a battle opens with the night vision when its shade is above this.</summary>
    public int AutoNightVisionThreshold { get; private set; } = 15;

    /// <summary>Options::oxcePlayBriefingMusicDuringEquipment: the battle's own music waits until the inventory before it is closed.</summary>
    public bool BriefingMusicDuringEquipment { get; private set; }

    /// <summary>Options::oxceShowBurningAsWounded: the battle's buttons for the wounded show those that burn too.</summary>
    public bool ShowBurningAsWounded { get; private set; }

    /// <summary>
    /// The quick mode of Ctrl and S in the battle, for the player's units and for the others'. The reference sets <c>battleXcomSpeed</c> and <c>battleAlienSpeed</c> to 1 and remembers what
    /// they were; here the options stay as the player set them, and are not saved with a 1.
    /// </summary>
    public bool QuickPlayer { get; set; }
    public bool QuickAliens { get; set; }

    /// <summary>Options::battleXcomSpeed and battleAlienSpeed, 1 in the quick mode: the milliseconds between two calls of the state that is played (<see cref="Battlescape.BattleAnimator"/>).</summary>
    public int PlayerSpeed => QuickPlayer ? QuickSpeed : _playerSpeed;
    public int AlienSpeed => QuickAliens ? QuickSpeed : _alienSpeed;

    /// <summary>Options::battleFireSpeed and battleThrownSpeed: the voxels that a shot and a throw fly between two frames (<see cref="Gameplay.Contracts.BattleProjectileLook.SpeedAt"/>).</summary>
    public int FireSpeed { get; private set; } = 6;
    public int ThrownSpeed { get; private set; }

    /// <summary>Options::battleSmoothCamera: the map glides along with a projectile that leaves the screen, where it else jumps by a whole screen.</summary>
    public bool SmoothCamera { get; private set; }

    /// <summary>Options::oxceDisableThinkingProgressBar: the hidden movement's message has no bar that tells how far the AI is.</summary>
    public bool HidesAiProgress { get; private set; }

    /// <summary>Options::oxceDisableInventoryTuCost: the inventory's labels do not tell what a move of the held item costs.</summary>
    public bool HidesInventoryCosts { get; private set; }

    /// <summary>Options::oxceSmartCtrlEquip: the inventory's Ctrl click looks for the section that is the cheapest to reach a hand from.</summary>
    public bool SmartCtrlEquip { get; private set; } = true;

    /// <summary>Options::oxceInventoryUnloadFixedWeapons: the inventory's unload button with nothing held unloads a built-in weapon in a hand.</summary>
    public bool UnloadsBuiltInWeapons { get; private set; }

    /// <summary>Options::showMoreStatsInInventoryView: the inventory shows what the unit carries against its strength.</summary>
    public bool MoreInventoryStats { get; private set; }

    /// <summary>Options::oxceInventoryShowUnitSlot: the inventory tells which of the craft's places the unit takes.</summary>
    public bool ShowsUnitSlot { get; private set; }

    /// <summary>Options::oxceInventorySplitScrollButton: the left half of the ground's button turns the pages back.</summary>
    public bool SplitScrollButton { get; private set; }

    /// <summary>Options::oxceInventoryDropItemOverPaperdoll: a click on the paperdoll drops the held item.</summary>
    public bool DropsOverPaperdoll { get; private set; }

    /// <summary>Options::oxceQuickSearchButton: a list's quick search is there from the start, not only after its key.</summary>
    public bool QuickSearchButton { get; private set; }

    /// <summary>Options::oxceDisableAlienInventory: the window with what a unit holds says that a mod has turned it off.</summary>
    public bool DisablesAlienInventory { get; private set; }

    /// <summary>Options::oxceDisableHitLog: the hit log's and the turn diary's keys say that a mod has turned them off.</summary>
    public bool DisablesHitLog { get; private set; }

    /// <summary>Options::isPasswordCorrect: the option <c>password</c> has the word of the reference's developers, with which the minimap shows the space outside the map without Alt, and hides it with Alt.</summary>
    public bool HasDebugPassword { get; private set; }

    internal const int QuickSpeed = 1;

    /// <summary>The port's option of what a press does while others play in a battle.</summary>
    public OthersPlayPress OthersPlayPress { get; private set; }
    private int _playerSpeed = 30, _alienSpeed = 30;

    /// <summary>Options::autoCombat: the AI plays the player's units in the battle (<see cref="Battlescape.AutoCombatSwitch"/>).</summary>
    public bool AutoCombat { get; private set; }

    /// <summary>The option as its key or a battle changed it: kept and written back, as the reference sets the global.</summary>
    public void SetAutoCombat(bool on)
    {
        if (AutoCombat == on) return;
        AutoCombat = on;
        OptionWritten?.Invoke("autoCombat", on ? "true" : "false");
    }

    /// <summary>Options::oxceEnableUnitResponseSounds: the units answer the player, where the rules have such sounds.</summary>
    public bool UnitResponses { get; private set; } = true;

    /// <summary>Ctrl and X in the battle: the option turned over and written back, as the reference sets the global.</summary>
    public void ToggleUnitResponses()
    {
        UnitResponses = !UnitResponses;
        OptionWritten?.Invoke("oxceEnableUnitResponseSounds", UnitResponses ? "true" : "false");
    }

    /// <summary>Options::saveOrder: the order of the lists of saves (<see cref="Menus.SaveOrder"/>).</summary>
    public int SaveOrder { get; private set; } = 3;

    /// <summary>A click on a list's column: the order kept and written back, as the reference sets the global.</summary>
    public void SetSaveOrder(int order)
    {
        SaveOrder = order;
        OptionWritten?.Invoke("saveOrder", order.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The buttons shown or hidden from inside the battle: kept and written back, as the reference sets the global.</summary>
    public void SetTouchButtons(bool shown)
    {
        if (TouchButtons == shown) return;
        TouchButtons = shown;
        OptionWritten?.Invoke("oxceBattleTouchButtonsEnabled", shown ? "true" : "false");
    }

    /// <summary>
    /// Takes the options' values (<c>debugUi</c>, the wheel's, the scrolling's of the maps, the fog of war's, the battle cursor's, path's and panel's and the saves' order) at start and after an options change.
    /// </summary>
    public void Apply(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Revision++;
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
        BattlePathPreview = options.GetBool("traceAI") ? Battlescape.BattlePathPreview.Arrows | Battlescape.BattlePathPreview.TimeUnits : (Battlescape.BattlePathPreview)options.GetInt("battleNewPreviewPath");
        PreviewsWalks = options.GetInt("battleNewPreviewPath") != 0;
        Strafe = options.GetBool("strafe");
        ConfirmFire = options.GetBool("battleConfirmFireMode");
        TouchButtons = options.GetBool("oxceBattleTouchButtonsEnabled");
        BattleCursorInfo = options.GetInt("oxceShowAccuracyOnCrosshair") switch { 1 => options.GetBool("battleUFOExtenderAccuracy"), 2 => true, _ => false };
        BattleThrowCursorPlain = options.GetBool("oxceDisableInfoOnThrowCursor");
        SwapSkipActions = options.GetBool("oxceSwapDontReselectActions");
        ThumbButtons = options.GetBool("oxceThumbButtons");
        BattleTooltips = options.GetBool("battleTooltips");
        ExtendedLinks = options.GetBool("oxceLinks");
        LinksDisableTextEdit = options.GetBool("oxceLinksDisableTextEdit");
        FatFingerLinks = options.GetBool("oxceFatFingerLinks");
        ReplacesNotesLink = options.GetBool("oxceReplaceNotesLink");
        Debug = options.GetBool("debug");
        EquipmentLayoutsShown = ModUserOptions.EquipmentLayoutTemplates(options);
        PersonalLayoutWithArmor = options.GetBool("oxcePersonalLayoutIncludingArmor");
        NightVisionColor = options.GetInt("oxceNightVisionColor");
        AutoNightVisionThreshold = options.GetInt("oxceAutoNightVisionThreshold");
        BriefingMusicDuringEquipment = options.GetBool("oxcePlayBriefingMusicDuringEquipment");
        ShowBurningAsWounded = options.GetBool("oxceShowBurningAsWounded");
        (_playerSpeed, _alienSpeed) = (options.GetInt("battleXcomSpeed"), options.GetInt("battleAlienSpeed"));
        (FireSpeed, ThrownSpeed, SmoothCamera) = (options.GetInt("battleFireSpeed"), options.GetInt("battleThrownSpeed"), options.GetBool("battleSmoothCamera"));
        HidesAiProgress = options.GetBool("oxceDisableThinkingProgressBar");
        HidesInventoryCosts = options.GetBool("oxceDisableInventoryTuCost");
        SmartCtrlEquip = options.GetBool("oxceSmartCtrlEquip");
        MoreInventoryStats = options.GetBool("showMoreStatsInInventoryView");
        ShowsUnitSlot = options.GetBool("oxceInventoryShowUnitSlot");
        SplitScrollButton = options.GetBool("oxceInventorySplitScrollButton");
        DropsOverPaperdoll = options.GetBool("oxceInventoryDropItemOverPaperdoll");
        QuickSearchButton = options.GetBool("oxceQuickSearchButton");
        DisablesAlienInventory = options.GetBool("oxceDisableAlienInventory");
        DisablesHitLog = options.GetBool("oxceDisableHitLog");
        HasDebugPassword = IsDebugPassword(options.GetString("password"));
        UnloadsBuiltInWeapons = options.GetBool("oxceInventoryUnloadFixedWeapons");
        AutoCombat = options.GetBool("autoCombat");
        UnitResponses = options.GetBool("oxceEnableUnitResponseSounds");
        OthersPlayPress = (OthersPlayPress)options.GetInt(UserOptionCatalog.OthersPlayPressId);
        SaveOrder = options.GetInt("saveOrder");
    }

    /// <summary>Whether <paramref name="password"/> is the word of <paramref name="hash"/>, by default the only form in which the reference has its own. It guards nothing.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5351", Justification = "The reference's own hash.")]
    public static bool IsDebugPassword(string password, string hash = "52bd8e15118862c40fc0d6107e197f42") =>
        Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(password))) == hash;
}

/// <summary>What a press does while others play in a battle (<see cref="UserOptionCatalog.OthersPlayPressId"/>). Any other number is as none.</summary>
public enum OthersPlayPress
{
    /// <summary>Nothing, as in the reference.</summary>
    None = 0,

    /// <summary>What they still do in this turn moves at the greatest speed.</summary>
    SpeedUp = 1,

    /// <summary>What is still to be shown is done at once, up to the next window.</summary>
    Skip = 2,
}
