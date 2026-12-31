using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The reference's <c>InventoryState</c> without a base: the screen around <see cref="Inventory"/> before the first turn, where nothing costs anything and OK starts it, and over the battlescape. It shows the
/// host's view of one unit of the player's slot and sends commands; the host has the inventory open while the screen is (ADR 0056).
/// </summary>
/// <remarks>It is laid out in the base resolution of when it is made: whoever makes it calls <see cref="BattleScreens.OpenInfoScreen"/> first. The screen gives the resolution back when it closes.</remarks>
public sealed partial class InventoryState : ScreenState
{
    /// <summary>The soldier's diary of branch 8, and the notes of branch 10.</summary>
    public const string DiaryCode = "battle.soldier-diary-unsupported (Phase 8 branch 8, SoldierDiaryLightState)";
    public const string NotesCode = "battle.notes-unsupported (Phase 8 branch 10, NotesState)";

    private const string Category = "inventory";
    private const byte MiddleButton = 2, FirstThumbButton = 6, SecondThumbButton = 7;
    private const int LeftAlt = 0x400000E2, RightAlt = 0x400000E6;
    private static readonly string[] StatLineIds = ["textStatLine1", "textStatLine2", "textStatLine3", "textStatLine4"];

    private readonly BattleUiContext _battle;
    private readonly BattleSprites _sprites;
    /// <summary>The battlescape that the inventory is open over, the reference's <c>_parent</c>; null before the first turn.</summary>
    private readonly BattlescapeState? _parent;
    private readonly bool _inBattle;
    private readonly byte _weightColor, _overweightColor, _gridColor;
    private readonly RuntimeBattleLook _look;

    /// <summary>The layout that the first template button copied and the second puts on a unit (<c>_curInventoryTemplate</c>); empty for none.</summary>
    private IReadOnlyList<SoldierLayoutItem> _template = [];

    /// <summary>The name that the host has, or what the edit began with: a key that leaves it as it is sends nothing.</summary>
    private string _named = "";

    /// <summary>The unit that the host opened the battle's inventory for, which the close names, whichever of the slot's units is shown by then.</summary>
    private readonly int? _opened;

    /// <summary>The battle's revision that is shown.</summary>
    private long? _revision;
    private bool _shown, _closed, _finishPending;

    /// <summary>A state that a press opens thinks once before its first <see cref="Init"/>, as in the reference's loop: without a unit yet, which is none that is gone.</summary>
    private bool _begun;

    /// <summary>What was typed while the host ran another player's command is still to be sent.</summary>
    private bool _renameWaits;

    /// <summary>The screen came on top while the host ran another player's command and answered nothing: <see cref="Init"/> is still to be done.</summary>
    private bool _initWaits;

    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="parent">The battlescape that the inventory opens over, whose animation goes on in it and whose camera follows the unit shown; null before the first turn.</param>
    public InventoryState(BattleUiContext battle, BattlescapeState? parent = null)
        : base((battle ?? throw new ArgumentNullException(nameof(battle))).Layer)
    {
        _battle = battle;
        _parent = parent;
        _inBattle = parent is not null;
        var content = battle.Content ?? throw new InvalidOperationException("The inventory needs the content it is drawn with.");
        (_sprites, _look) = (content.Sprites, content.Look);
        // What was heard before this screen existed is in what the host answers now. Over the battlescape the feed is that one's.
        if (!_inBattle) battle.Feed?.Take();
        battle.Model.Refresh();
        var model = parent?.Map.Model ?? BattlePresentationModel.From(battle.Queries) ?? throw new InvalidOperationException("The inventory opens on a battle that the host answers for.");
        // Before the first turn there is nothing to open: StartFirstTurn is the close that settles.
        CampaignActionBlocked? refused = null;
        if (_inBattle && UnitId() is { } unit)
        {
            _opened = unit;
            refused = battle.Commands.Execute(new OpenInventory(unit)).Events.OfType<CampaignActionBlocked>().FirstOrDefault();
        }

        Background = new Surface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        Soldier = new Surface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        Place = new Text(70, 9, 65, 95);
        UnitName = new Text(210, 17, 28, 6);
        NameEdit = new TextEdit(this, 210, 17, 28, 6);
        TimeUnits = new Text(40, 9, 245, 24);
        Weight = new Text(70, 9, 245, 24);
        StatLines = [new Text(70, 9, 245, 32), new Text(70, 9, 245, 40), new Text(70, 9, 245, 48), new Text(70, 9, 245, 56)];
        ItemText = new Text(160, 9, 128, 140);
        AmmoText = new Text(66, 24, 254, 64);
        AmmoPicture = new Surface(BigItemSprite.HandCellsAcross * BigItemSprite.CellSize, BigItemSprite.HandCellsDown * BigItemSprite.CellSize, 272, 88);
        QuickSearch = new TextEdit(this, 40, 9, 244, 140);
        // The paperdoll: RuleInventory's PAPERDOLL_X and the others.
        ArmorButton = new BattlescapeButton(40, 70, 60, 65);
        RankButton = new BattlescapeButton(26, 23);

        // The battlescape, which the reference makes before the inventory, has changed the palettes by now.
        if (!_inBattle) _sprites.ChangePalettes(Context, model.EnviroEffectsId);
        SetStandardPalette("PAL_BATTLESCAPE");
        Add(Background);
        Background.Buffer!.BlitShaded(_sprites.Panel("TAC01.SCR"), 0, 0, 0);
        Add(ArmorButton, "buttonArmor", Category, Background);
        Add(Soldier);
        Add(QuickSearch, "textItem", Category);
        Add(UnitName, "textName", Category, Background);
        Add(NameEdit, "textName", Category, Background);
        Add(TimeUnits, "textTUs", Category, Background);
        Add(Weight, "textWeight", Category, Background);
        for (var line = 0; line < StatLines.Count; line++) Add(StatLines[line], StatLineIds[line], Category, Background);
        Add(ItemText, "textItem", Category, Background);
        Add(AmmoText, "textAmmo", Category, Background);
        OkButton = Button("buttonOK", 35, 22, 237, 1);
        PreviousButton = Button("buttonPrev", 23, 22, 273, 1);
        NextButton = Button("buttonNext", 23, 22, 297, 1);
        UnloadButton = Button("buttonUnload", 32, 25, 288, 32);
        GroundButton = Button("buttonGround", 32, 15, 289, 137);
        Add(RankButton, "rank", Category, Background);
        CreateTemplateButton = Button("buttonCreate", 32, 22, 288, 90);
        ApplyTemplateButton = Button("buttonApply", 32, 22, 288, 113);
        var look = Context.Content.GetInterface(Category);
        LinksButton = Button("buttonLinks", 23, 22, 213, look.TryGetElement("buttonLinks") is { TftdMode: true } ? 0 : 1);
        Items = new Inventory(Context, _sprites, content.Scripts, model, ScreenContext.OriginalWidth, ScreenContext.OriginalHeight)
        {
            Play = new InventoryPlay(battle.Commands, battle.Queries.QueryInventory, battle.Seedless) { PlaySound = cue => battle.PlaySound?.Invoke(cue), Dismissed = Close },
        };
        Add(AmmoPicture);
        Add(Items);
        Add(Place, "textSlot", Category, Background);
        // Room for the weight above.
        if (Context.Ui.MoreInventoryStats) TimeUnits.SetY(TimeUnits.Y + 8);
        CenterAllSurfaces();

        UnitName.SetBig();
        NameEdit.SetBig();
        AmmoText.SetAlign(TextHorizontalAlign.Center);
        foreach (var text in (Surface[])[Place, UnitName, NameEdit, TimeUnits, Weight, .. StatLines, ItemText, AmmoText, QuickSearch]) text.SetHighContrast(true);
        UnitName.SetVisible(Context.Ui.LinksDisableTextEdit);
        NameEdit.SetVisible(!Context.Ui.LinksDisableTextEdit);
        QuickSearch.SetVisible(Context.Ui.QuickSearchButton);
        TimeUnits.SetVisible(_inBattle);
        Weight.SetVisible(Context.Ui.MoreInventoryStats);
        foreach (var line in StatLines) line.SetVisible(Context.Ui.MoreInventoryStats && !_inBattle);
        _gridColor = unchecked((byte)(look.GetElement("grid").Color ?? int.MaxValue));
        var weight = look.GetElement("weight");
        (_weightColor, _overweightColor) = (unchecked((byte)(weight.Color ?? int.MaxValue)), unchecked((byte)(weight.Color2 ?? int.MaxValue)));
        DrawOn(LinksButton, "oxceLinksInv");
        LinksButton.SetVisible(Context.Ui.ExtendedLinks);
        ShowTemplateButtons(true);
        CreateTemplateButton.SetVisible(!_inBattle);
        ApplyTemplateButton.SetVisible(!_inBattle);
        Hook();
        HookPointer();
        if (refused is not null) Items.ShowWarning(refused.Code);

        BattlescapeButton Button(string id, int width, int height, int x, int y)
        {
            var button = new BattlescapeButton(width, height, x, y);
            Add(button, id, Category, Background);
            return button;
        }
    }

    private void DrawOn(BattlescapeButton button, string image)
    {
        button.Buffer?.BlitShaded(_sprites.Panel(image), 0, 0, 0);
        button.InitSurfaces();
    }

    /// <summary>The sections with their items.</summary>
    public Inventory Items { get; }

    public Surface Background { get; }

    /// <summary>The paperdoll.</summary>
    public Surface Soldier { get; }

    /// <summary>The unit's place in its craft, with <c>oxceInventoryShowUnitSlot</c>.</summary>
    public Text Place { get; }

    /// <summary>The name with <c>oxceLinksDisableTextEdit</c>, else <see cref="NameEdit"/> shows it, which a press of a soldier's makes its name alone to be changed.</summary>
    public Text UnitName { get; }
    public TextEdit NameEdit { get; }
    public Text TimeUnits { get; }
    public Text Weight { get; }

    /// <summary>The four lines of the unit's values, before the battle and with <c>showMoreStatsInInventoryView</c>.</summary>
    public IReadOnlyList<Text> StatLines { get; }

    /// <summary>The text that the items on the ground are found by.</summary>
    public TextEdit QuickSearch { get; }
    public BattlescapeButton ArmorButton { get; }
    public BattlescapeButton OkButton { get; }
    public BattlescapeButton PreviousButton { get; }
    public BattlescapeButton NextButton { get; }
    public BattlescapeButton UnloadButton { get; }
    public BattlescapeButton GroundButton { get; }

    /// <summary>The rank's picture, which opens the unit's statistics.</summary>
    public BattlescapeButton RankButton { get; }
    public BattlescapeButton CreateTemplateButton { get; }
    public BattlescapeButton ApplyTemplateButton { get; }
    public BattlescapeButton LinksButton { get; }

    /// <summary>
    /// InventoryState::init, also after a window over it and for another unit: the unit, or the first that has an inventory, with its ground from the first page in a running battle. Without any the screen
    /// closes, as for a mission with just vehicles; but before the battle not while another player of the side has one, whose first turn it would begin: then the empty inventory waits for an OK, this player's
    /// or another's. While the host runs another player's command the screen stays as it is and does this afterwards.
    /// </summary>
    public override void Init()
    {
        base.Init();
        _begun = true;
        if (_closed) return;
        _initWaits = _battle.Queries.Busy;
        if (_initWaits || FollowsFirstTurn()) return;
        if (_renameWaits) Rename();
        LinksButton.SetVisible(Context.Ui.ExtendedLinks);
        if (ViewToShow() is not { } view)
        {
            Items.Show(null);
            if (_inBattle || !OthersEquip()) Close();
            return;
        }
        _revision = _battle.Queries.QueryBattleRevision();
        Items.Show(view, firstPage: !_shown || _inBattle || view.Summoned);
        _shown = true;
        ShowUnit(view);
        UpdateStats();
        // Coming from the load window, or by its number.
        if (_layoutToLoad is { } index)
        {
            _layoutToLoad = null;
            Change(unit => new LoadGlobalInventoryLayout(unit, index));
        }
        RefreshPointer();
    }

    /// <summary>Another player's action may have changed what is shown. Only the top screen thinks, so no window is over this one here.</summary>
    public override void Think()
    {
        base.Think();
        if (!_begun || _closed || FollowsFirstTurn()) return;
        ShowAmmo();
        if (_renameWaits && !_battle.Queries.Busy) Rename();
        if (_initWaits)
        {
            if (!_battle.Queries.Busy) Init();
            return;
        }
        if (_battle.Queries.Busy || _battle.Queries.QueryBattleRevision() is var revision && revision == _revision) return;
        _revision = revision;
        if (Items.View is { } shown && _battle.Queries.QueryInventory(shown.UnitId) is { } view)
        {
            Items.Show(view);
            UpdateStats();
        }
        // The unit is out, or its side's turn is over: the host has closed the battle's inventory, or would refuse to go on from the unit.
        else if (_inBattle) Close();
    }

    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (action.Kind == InterfaceActionKind.KeyDown && !QuickSearch.IsFocused && !NameEdit.IsFocused)
        {
            if (action.Key is >= '0' and <= '9') UseNumberKey(action.Key, (action.Modifiers & InputKeyModifiers.Control) != 0);
            else ForgetNumberKey();
        }
        // The OK button's keys in the reference; here a press of Alt counts Alt as held, and a button's own keys want none held.
        if (Modal is null && action is { Kind: InterfaceActionKind.KeyDown or InterfaceActionKind.KeyUp, Key: LeftAlt or RightAlt } && (action.Modifiers & (InputKeyModifiers.Control | InputKeyModifiers.Shift)) == 0) ShowHovered();
        if (Context.Ui.ThumbButtons && action.Kind == InterfaceActionKind.MouseButtonDown && action.Button is FirstThumbButton or SecondThumbButton) SelectNext(backwards: action.Button == SecondThumbButton);
    }

    /// <summary>Before the first turn the battlescape, whose resize this is in the reference, is not there yet.</summary>
    public override void Resize(ref int deltaX, ref int deltaY)
    {
        if (!_inBattle) (deltaX, deltaY) = (Context.Display ?? throw new InvalidOperationException("A window is resized with the application's display.")).ResizeBattlescape();
        base.Resize(ref deltaX, ref deltaY);
    }

    private void Hook()
    {
        On(OkButton, Ok, "keyCancel", "keyBattleInventory");
        Key(OkButton, () => Refuse(BattleViewModel.UfopaediaCode), "keyGeoUfopedia");
        // Without a base the armor's key only drops the held item, as its button does, also where a section hides that; keyInventoryAvatar does nothing.
        Key(OkButton, DropOverPaperdoll, "keyInventoryArmor");
        Key(OkButton, OpenLoad, "keyInventoryLoad");
        Key(OkButton, OpenSave, "keyInventorySave");
        Key(OkButton, SavePersonal, "keyInvSavePersonalEquipment");
        Key(OkButton, LoadPersonal, "keyInvLoadPersonalEquipment");
        Key(OkButton, ShowPersonal, "keyInvShowPersonalEquipment");
        Key(OkButton, () => Refuse(DiaryCode), "keyInventoryDiaryLight");
        OkButton.OnKeyboardRelease(_ => ToggleQuickSearch(), Context.Keys["keyToggleQuickSearch"]);
        QuickSearch.OnEnter(_ => Items.SetSearch(QuickSearch.Content));
        On(PreviousButton, () => SelectNext(backwards: true), "keyBattlePrevUnit");
        On(NextButton, () => SelectNext(backwards: false), "keyBattleNextUnit");
        On(UnloadButton, () =>
        {
            if (!Items.Unload()) return;
            ClearItem();
            UpdateStats();
        });
        GroundButton.OnMouseClick(TurnGround);
        GroundButton.OnKeyboardPress(TurnGround, Context.Keys["keyBattleRight"]);
        GroundButton.OnMouseClick(_ => Items.ArrangeGround(-1), InteractiveSurface.RightButton);
        Key(GroundButton, () => Items.ArrangeGround(-1), "keyBattleLeft");
        On(RankButton, OpenStats);
        if (!_look.InventoryOverlapsPaperdoll)
        {
            ArmorButton.OnMouseClick(_ => Refuse(BattleViewModel.UfopaediaCode), MiddleButton);
            // Without a base it is only another way to drop an item.
            ArmorButton.OnMouseClick(_ => DropOverPaperdoll());
        }
        NameEdit.OnMousePress(BeginName);
        NameEdit.OnChange(_ => Rename());
        On(CreateTemplateButton, CopyTemplate, "keyInvCreateTemplate");
        On(ApplyTemplateButton, () => ChangeAndSound(unit => new ApplyInventoryLayout(unit, _template)), "keyInvApplyTemplate");
        Key(ApplyTemplateButton, () => ChangeAndSound(static unit => new ClearInventory(unit)), "keyInvClear");
        Key(ApplyTemplateButton, AutoEquip, "keyInvAutoEquip");
        On(LinksButton, OpenLinks);
        // invClick, after the widget's own.
        Items.OnMouseClick(_ =>
        {
            UpdateStats();
            ForgetNumberKey();
        }, 0);

        void On(BattlescapeButton button, Action press, params string[] keys)
        {
            button.OnMouseClick(_ => press());
            Key(button, press, keys);
        }

        void Key(BattlescapeButton button, Action press, params string[] keys)
        {
            foreach (var key in keys) button.OnKeyboardPress(_ => press(), Context.Keys[key]);
        }
    }

    /// <summary>InventoryState::btnGroundClickForward: with the option a click on the left half turns back, and so does the key, which is at no place, as in the reference.</summary>
    private void TurnGround(InterfaceAction action)
    {
        var back = (Context.Modifiers & InputKeyModifiers.Shift) != 0 || Context.Ui.SplitScrollButton && action.AbsoluteXMouse <= GroundButton.X + GroundButton.Width / 2.0;
        Items.ArrangeGround(back ? -1 : 1);
    }

    /// <summary>InventoryState::btnQuickSearchToggle.</summary>
    private void ToggleQuickSearch()
    {
        if (QuickSearch.Visible)
        {
            QuickSearch.SetText("");
            QuickSearch.SetVisible(false);
            Items.SetSearch("");
        }
        else
        {
            QuickSearch.SetVisible(true);
            QuickSearch.SetFocus(true);
        }
    }

    /// <summary>InventoryState::edtSoldierPress: the edit is not behind the links' button, which goes while the name is edited, and has a soldier's name without the stat string,
    /// which only the host knows: while it runs another player's command there is no edit, or the string would be the name's.</summary>
    private void BeginName(InterfaceAction action)
    {
        if (_renameWaits) Rename();
        // The press is the button's, which says nothing of the name.
        if (LinksButton.Visible && action.AbsoluteXMouse >= LinksButton.X)
        {
            NameEdit.SetFocus(false);
            return;
        }
        if (_battle.Queries.Busy)
        {
            NameEdit.SetFocus(false);
            Items.ShowWarning(SessionReasons.CommandRunning);
            return;
        }
        LinksButton.SetVisible(false);
        if (Items.View is { } view && _battle.Queries.QueryUnitInfo(view.UnitId)?.SoldierName is { } name) SetName(name);
    }

    private void SetName(string name)
    {
        (_named, _renameWaits) = (name, false);
        NameEdit.SetText(name);
    }

    /// <summary>InventoryState::edtSoldierChange: each key that changes the name changes the soldier's; any other unit keeps its own whatever is typed. What is typed while the host runs
    /// another player's command is sent after it.</summary>
    private void Rename()
    {
        _renameWaits = _battle.Queries.Busy;
        if (_renameWaits) return;
        if (NameEdit.Content == _named || Items.View is not { } view || _battle.Queries.QueryUnitInfo(view.UnitId)?.SoldierName is null) return;
        _named = NameEdit.Content;
        if (_battle.Commands.Execute(new RenameSoldier(view.UnitId, _named)).Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked) ShowRefusal(blocked);
    }

    /// <summary>InventoryState::btnCreateTemplateClick: what the unit carries now, which later changes of it do not touch.</summary>
    private void CopyTemplate()
    {
        if (Items.HeldItem is not null || Items.View is not { } view || _battle.Queries.QueryInventoryLayout(view.UnitId) is not { } layout) return;
        _template = layout;
        Items.SoundDrop();
        ShowTemplateButtons(true);
        RefreshPointer();
    }

    /// <summary>InventoryState::btnApplyTemplateClick, onClearInventory and onAutoequip.</summary>
    private void ChangeAndSound(Func<int, ICampaignCommand> command)
    {
        if (Change(command)) Items.SoundDrop();
    }

    private void AutoEquip() => ChangeAndSound(static unit => new AutoEquipInventory(unit));

    /// <summary>One command changes all that the unit carries.</summary>
    /// <returns>Whether the host did it.</returns>
    private bool Change(Func<int, ICampaignCommand> command)
    {
        if (Items.HeldItem is not null || Items.View is not { } view) return false;
        var events = _battle.Commands.Execute(command(view.UnitId)).Events;
        if (events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
        {
            ShowRefusal(blocked);
            return false;
        }
        if (events.OfType<InventoryLayoutApplied>().Any(static applied => applied.ItemsMissing)) Items.ShowWarning(Tr("STR_NOT_ENOUGH_ITEMS_FOR_TEMPLATE").Text);
        Items.Show(_battle.Queries.QueryInventory(view.UnitId), arrange: true);
        UpdateStats();
        RefreshPointer();
        return true;
    }

    /// <summary>InventoryState::btnArmorClick with an item held.</summary>
    private void DropOverPaperdoll()
    {
        if (Items.HeldItem is null || !Context.Ui.DropsOverPaperdoll || !Items.QuickDrop()) return;
        LeaveItem();
        UpdateStats();
        RefreshPointer();
    }

    private void ShowRefusal(CampaignActionBlocked blocked) => Items.ShowWarning(blocked.TextKey is { } key ? Tr(key).Text : blocked.Code);

    /// <summary>What the port does not have yet; as the reference, nothing while an item is held.</summary>
    private void Refuse(string code)
    {
        if (Items.HeldItem is null) Items.ShowWarning(code);
    }

    /// <summary>The unit that this client has selected. A second slot's client has none before the first turn: then the one shown, else the slot's first with an inventory.</summary>
    private int? UnitId()
    {
        var model = _battle.Model;
        if (model.SelectedUnitId is { } id) return id;
        if (_shown && Items.View is { } shown && _battle.Queries.QueryInventory(shown.UnitId) is not null) return shown.UnitId;
        return model.Overview?.Units.FirstOrDefault(unit => unit.Faction == model.Viewer.Faction && unit.ControllerSlot == model.Viewer.PlayerSlot && _battle.Queries.QueryInventory(unit.Id) is not null)?.Id;
    }

    /// <summary>Whether a unit of the side has an inventory, whoever commands it (<c>InventoryState::init</c> looks through all).</summary>
    private bool OthersEquip() =>
        _battle.Model.Overview is { } overview && overview.Units.Any(unit => unit.Faction == _battle.Model.Viewer.Faction && _battle.Queries.QueryInventory(unit.Id) is not null);

    private BattleInventoryView? ViewToShow()
    {
        _battle.Model.Refresh();
        if (UnitId() is not { } unit) return null;
        if (_battle.Queries.QueryInventory(unit) is { } view) return view;
        // "Skip to the first unit with inventory."
        if (!_battle.Model.NextInventoryUnit(shown: unit) || UnitId() is not { } next) return null;
        _parent?.FollowScreenAbove();
        return _battle.Queries.QueryInventory(next);
    }

    private void ShowUnit(BattleInventoryView view)
    {
        Soldier.Buffer!.Clear();
        RankButton.Buffer!.Clear();
        if (Context.Ui.ShowsUnitSlot) Place.SetText(Tr("STR_SLOT").Arg(view.Place.First).Arg(view.Place.Of).Text);
        var unitId = view.UnitId;
        var info = _battle.Queries.QueryUnitInfo(unitId);
        UnitName.SetText(info is null ? "" : NameOf(new(info.Name, info.NameId)));
        SetName(UnitName.Content);
        if (info is { Soldier: { } soldier })
        {
            if (_sprites.Set("SMOKE.PCK").Frame(_sprites.Soldier(soldier.SoldierType).RankSprite + soldier.Rank) is { } rank) RankButton.Buffer!.BlitShaded(rank, 0, 0, 0);
            foreach (var image in _sprites.SoldierImages(soldier.Armor, soldier)) Soldier.Buffer!.BlitShaded(image, 0, 0, 0);
        }
        else if (_battle.Model.Overview?.Units.FirstOrDefault(unit => unit.Id == unitId)?.Look is { } look && _sprites.UnitImage(look.ArmorId) is { } image)
        {
            Soldier.Buffer!.BlitShaded(image, 0, 0, 0);
        }
    }

    private string NameOf(BattleUnitNameView unit) => unit.NameId.Length != 0 ? Tr(unit.NameId).Text : unit.Name;

    /// <summary>InventoryState::updateStats, whose weight is without the item on the pointer.</summary>
    private void UpdateStats()
    {
        if (Items.View is not { } view) return;
        TimeUnits.SetText(Tr("STR_TIME_UNITS_SHORT").Arg(view.TimeUnits).Text);
        var weight = view.CarriedWeight(Items.HeldItem?.ItemId);
        Weight.SetText(Tr("STR_WEIGHT").Arg(weight).Arg(view.Strength).Text);
        Weight.SetSecondaryColor(weight > view.Strength ? _overweightColor : _weightColor);
        if (view.Stats is not { } stats) return;
        var look = Context.Content.GetInterface(Category);
        for (var index = 0; index < StatLines.Count; index++)
        {
            // Without its element a line stays as it is, empty.
            if (look.TryGetElement(StatLineIds[index]) is { } element) StatLines[index].SetText(StatLine(element.Custom, stats));
        }
    }

    /// <summary>updateStatLine: what the mod has a line show.</summary>
    private string StatLine(int kind, BattleInventoryStatsView stats) => kind switch
    {
        1 => Tr("STR_ACCURACY_SHORT").Arg(stats.Firing).Text,
        2 => Tr("STR_REACTIONS_SHORT").Arg(stats.Reactions).Text,
        3 when stats.ShowsPsiSkill => Tr("STR_PSIONIC_SKILL_SHORT").Arg(stats.PsiSkill).Text,
        4 when stats.ShowsPsiStrength => Tr("STR_PSIONIC_STRENGTH_SHORT").Arg(stats.PsiStrength).Text,
        11 => Tr("STR_FIRING_SHORT").Arg(stats.Firing).Text,
        12 => Tr("STR_THROWING_SHORT").Arg(stats.Throwing).Text,
        13 => Tr("STR_MELEE_SHORT").Arg(stats.Melee).Text,
        14 when stats.ShowsPsiStrength => Tr("STR_PSI_SHORT").Arg(stats.PsiStrength).Arg(Math.Max(0, stats.PsiSkill)).Text,
        _ => "",
    };

    /// <summary>InventoryState::btnRankClick.</summary>
    private void OpenStats()
    {
        if (Items.HeldItem is not null || Items.View is not { } view || _battle.Queries.QueryUnitStats(view.UnitId) is not { } stats) return;
        _battle.Screens.Push(new UnitInfoState(_battle, stats, backwards =>
        {
            // This screen shows the unit when it is on top again.
            if (!_battle.Model.NextInventoryUnit(backwards, stats.UnitId)) return null;
            _parent?.FollowScreenAbove();
            return UnitId();
        }, overInventory: true));
    }

    /// <summary>InventoryState::btnPrevClick and btnNextClick: the slot's other units with an inventory.</summary>
    private void SelectNext(bool backwards)
    {
        if (_closed || Items.HeldItem is not null) return;
        // It fails for a unit that another player's action took out, whose inventory closes at the next step.
        if (_battle.Model.NextInventoryUnit(backwards, Items.View?.UnitId))
        {
            _parent?.FollowScreenAbove();
            Init();
        }
        else if (_battle.Model.Message.Length != 0) Items.ShowWarning(_battle.Model.Message);
    }

    /// <summary>InventoryState::btnOkClick.</summary>
    private void Ok()
    {
        if (Items.HeldItem is null) Close();
    }

    private void Close()
    {
        if (_closed) return;
        if (_renameWaits) Rename();
        if (_inBattle)
        {
            // The host may have closed it already, which it answers with a refusal that says nothing to the player. While it runs another player's command it would not hear of the close, so the screen stays.
            if (_opened is { } unit && Refused(new CloseInventory(unit)) is { Code: SessionReasons.CommandRunning } running)
            {
                ShowRefusal(running);
                return;
            }
            _closed = true;
            PopState();
            _battle.Screens.CloseInfoScreen();
            return;
        }
        // NextTurnState::close ended the battle before it began (no live soldier or alien): the battle is finished at once (finishBattle). A finish the rules refuse leaves the outcome recorded, the battle
        // takes no StartFirstTurn any more (battle.outcome-pending), so the next close tries the finish again.
        IReadOnlyList<ICampaignEvent> events = [];
        if (!_finishPending)
        {
            events = _battle.Commands.Execute(new StartFirstTurn()).Events;
            if (events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
            {
                Items.ShowWarning(blocked.Code);
                return;
            }
            _finishPending = events.OfType<BattleOutcomePending>().Any();
        }
        // The reference's inventory is gone before the turn's screen, whose close may finish the battle.
        _battle.Screens.CloseInfoScreen();
        if (!_finishPending)
        {
            // NextTurnState::close sets the turn-1 autosave.
            StartBattle(events, saves: true);
        }
        else if (BattleEnding.Finish(_battle, out var refusal)) _closed = true;
        else
        {
            _battle.Screens.OpenInfoScreen();
            Items.ShowWarning(refusal);
        }
    }

    /// <summary>
    /// Another player has left the inventory before this one, which is no refusal to this player (ADR 0037): the screen goes on to the running battle, without a first turn or a save of its own, as
    /// <see cref="BattleUiContext.CreateBriefing"/> does. A battle that ended with it is finished as on the battlescape, and what another player's finish leads to is shown.
    /// </summary>
    /// <returns>Whether the screen is gone.</returns>
    private bool FollowsFirstTurn()
    {
        if (_inBattle || _battle.Queries.Busy) return false;
        var heard = _battle.HearOthers();
        // What follows has a base resolution of its own.
        if (heard.Count != 0 && BattleEnding.Next(_battle, heard) is { } next)
        {
            _closed = true;
            _battle.Screens.Replace(next);
            return true;
        }
        if (heard.Count != 0 && heard.OfType<BattleOutcomePending>().Any())
        {
            _finishPending = true;
            Close();
            return _closed;
        }
        _battle.Model.Refresh();
        if (_finishPending || _battle.Model.Overview is not { Phase: BattlePhase.InProgress } overview) return false;
        // The briefing's turn screen is the first turn's.
        if (overview is not { Turn: 1, Side: BattleFaction.Player }) _battle.FirstTurnNotice = null;
        StartBattle(heard, saves: false);
        return true;
    }

    private void StartBattle(IReadOnlyList<ICampaignEvent> events, bool saves)
    {
        _closed = true;
        // startFirstTurn reselects the unit standing on the inventory tile; the battlescape shows that one, not the last unit
        // the inventory walk stopped on.
        if (events.OfType<BattleFirstTurnStarted>().FirstOrDefault() is { } started) _battle.Model.FollowSelection(started.SelectedUnitId);
        _battle.Model.Refresh();
        _battle.Screens.Replace(_battle.CreateBattlescape());
        // The turn-1 autosave, which BattlescapeState::init opens: asked for before the turn's screen goes on top, the save is made when that has closed.
        if (saves) _battle.FirstTurnStarted?.Invoke();
        // The briefing's NextTurnState, under the inventory in the reference, shows once the inventory has closed.
        if (_battle.FirstTurnNotice is not { } notice) return;
        _battle.FirstTurnNotice = null;
        _battle.ShowNextTurn(notice);
    }
}
