using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The reference's <c>InventoryState</c> without a base: the screen around <see cref="Inventory"/> before the first turn, where nothing costs anything and OK starts it, and over the battlescape. It shows the
/// host's view of one unit of the player's slot and sends commands; the host has the inventory open while the screen is (ADR 0056).
/// </summary>
/// <remarks>It is laid out in the base resolution of when it is made: whoever makes it calls <see cref="BattleScreens.OpenInfoScreen"/> first. The screen gives the resolution back when it closes.</remarks>
public sealed class InventoryState : ScreenState
{
    /// <summary>What a key or a button asks for that S8 brings.</summary>
    public const string TemplatesCode = "battle.inventory-templates-unsupported (Phase 8 branch 4 S8)";
    public const string ClearCode = "battle.inventory-clear-unsupported (Phase 8 branch 4 S8)";
    public const string AutoEquipCode = "battle.inventory-autoequip-unsupported (Phase 8 branch 4 S8)";
    public const string RenameCode = "battle.inventory-rename-unsupported (Phase 8 branch 4 S8)";
    public const string SearchCode = "battle.inventory-search-unsupported (Phase 8 branch 4 S8)";

    /// <summary>What S9 brings, and the soldier's diary of branch 8.</summary>
    public const string LayoutsCode = "battle.inventory-layouts-unsupported (Phase 8 branch 4 S9)";
    public const string LinksCode = "battle.inventory-links-unsupported (Phase 8 branch 4 S9, ExtendedInventoryLinksState)";
    public const string DiaryCode = "battle.soldier-diary-unsupported (Phase 8 branch 8, SoldierDiaryLightState)";

    private const string Category = "inventory";
    private const byte MiddleButton = 2, FirstThumbButton = 6, SecondThumbButton = 7;

    private readonly BattleUiContext _battle;
    private readonly BattleSprites _sprites;
    /// <summary>The battlescape that the inventory is open over, the reference's <c>_parent</c>; null before the first turn.</summary>
    private readonly BattlescapeState? _parent;
    private readonly bool _inBattle;
    private readonly byte _weightColor, _overweightColor;

    /// <summary>The unit that the host opened the battle's inventory for, which the close names, whichever of the slot's units is shown by then.</summary>
    private readonly int? _opened;

    /// <summary>The battle's revision that is shown.</summary>
    private long? _revision;
    private bool _shown, _closed, _finishPending;

    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="parent">The battlescape that the inventory opens over, whose animation goes on in it and whose camera follows the unit shown; null before the first turn.</param>
    public InventoryState(BattleUiContext battle, BattlescapeState? parent = null)
        : base((battle ?? throw new ArgumentNullException(nameof(battle))).Layer)
    {
        _battle = battle;
        _parent = parent;
        _inBattle = parent is not null;
        var content = battle.Content ?? throw new InvalidOperationException("The inventory needs the content it is drawn with.");
        _sprites = content.Sprites;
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
        UnitName = new Text(210, 17, 28, 6);
        TimeUnits = new Text(40, 9, 245, 24);
        Weight = new Text(70, 9, 245, 24);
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
        Add(UnitName, "textName", Category, Background);
        Add(TimeUnits, "textTUs", Category, Background);
        Add(Weight, "textWeight", Category, Background);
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
        Add(Items);
        // Room for the weight above.
        if (Context.Ui.MoreInventoryStats) TimeUnits.SetY(TimeUnits.Y + 8);
        CenterAllSurfaces();

        UnitName.SetBig();
        foreach (var text in new[] { UnitName, TimeUnits, Weight }) text.SetHighContrast(true);
        TimeUnits.SetVisible(_inBattle);
        Weight.SetVisible(Context.Ui.MoreInventoryStats);
        var weight = look.GetElement("weight");
        (_weightColor, _overweightColor) = (unchecked((byte)(weight.Color ?? int.MaxValue)), unchecked((byte)(weight.Color2 ?? int.MaxValue)));
        DrawOn(LinksButton, "oxceLinksInv");
        LinksButton.SetVisible(Context.Ui.ExtendedLinks);
        DrawOn(CreateTemplateButton, "InvCopy");
        DrawOn(ApplyTemplateButton, "InvPasteEmpty");
        CreateTemplateButton.SetVisible(!_inBattle);
        ApplyTemplateButton.SetVisible(!_inBattle);
        Hook();
        if (refused is not null) Items.ShowWarning(refused.Code);

        BattlescapeButton Button(string id, int width, int height, int x, int y)
        {
            var button = new BattlescapeButton(width, height, x, y);
            Add(button, id, Category, Background);
            return button;
        }

        void DrawOn(BattlescapeButton button, string image)
        {
            button.Buffer?.BlitShaded(_sprites.Panel(image), 0, 0, 0);
            button.InitSurfaces();
        }
    }

    /// <summary>The sections with their items.</summary>
    public Inventory Items { get; }

    public Surface Background { get; }

    /// <summary>The paperdoll.</summary>
    public Surface Soldier { get; }
    public Text UnitName { get; }
    public Text TimeUnits { get; }
    public Text Weight { get; }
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
    /// closes, as for a mission with just vehicles.
    /// </summary>
    public override void Init()
    {
        base.Init();
        if (_closed || FollowsFirstTurn()) return;
        if (ViewToShow() is not { } view)
        {
            Items.Show(null);
            Close();
            return;
        }
        _revision = _battle.Queries.QueryBattleRevision();
        Items.Show(view, firstPage: !_shown || _inBattle || view.Summoned);
        _shown = true;
        LinksButton.SetVisible(Context.Ui.ExtendedLinks);
        ShowUnit(view.UnitId);
        UpdateStats();
    }

    /// <summary>Another player's action may have changed what is shown.</summary>
    public override void Think()
    {
        base.Think();
        if (_closed || ReferenceEquals(Context.Screens?.Top, this) && FollowsFirstTurn()) return;
        if (!ReferenceEquals(Context.Screens?.Top, this) || _battle.Queries.Busy || _battle.Queries.QueryBattleRevision() is var revision && revision == _revision) return;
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
        if (action is { Kind: InterfaceActionKind.KeyDown, Key: >= '0' and <= '9' } && !_inBattle) Refuse(LayoutsCode);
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
        // keyInventoryArmor and keyInventoryAvatar do nothing without a base.
        Key(OkButton, () =>
        {
            // Not during the mission.
            if (!_inBattle) Refuse(LayoutsCode);
        }, "keyInventoryLoad", "keyInvSavePersonalEquipment", "keyInvLoadPersonalEquipment");
        Key(OkButton, () => Refuse(LayoutsCode), "keyInventorySave", "keyInvShowPersonalEquipment");
        Key(OkButton, () => Refuse(DiaryCode), "keyInventoryDiaryLight");
        OkButton.OnKeyboardRelease(_ => Refuse(SearchCode), Context.Keys["keyToggleQuickSearch"]);
        On(PreviousButton, () => SelectNext(backwards: true), "keyBattlePrevUnit");
        On(NextButton, () => SelectNext(backwards: false), "keyBattleNextUnit");
        On(UnloadButton, () =>
        {
            if (Items.Unload()) UpdateStats();
        });
        On(GroundButton, () => Items.ArrangeGround((Context.Modifiers & InputKeyModifiers.Shift) != 0 ? -1 : 1), "keyBattleRight");
        GroundButton.OnMouseClick(_ => Items.ArrangeGround(-1), InteractiveSurface.RightButton);
        Key(GroundButton, () => Items.ArrangeGround(-1), "keyBattleLeft");
        On(RankButton, () => Refuse(BattlescapeState.UnitStatsCode));
        ArmorButton.OnMouseClick(_ => Refuse(BattleViewModel.UfopaediaCode), MiddleButton);
        UnitName.OnMousePress(_ =>
        {
            // The name is no edit field then.
            if (!Context.Ui.LinksDisableTextEdit) Refuse(RenameCode);
        }, InteractiveSurface.LeftButton);
        On(CreateTemplateButton, () => Refuse(TemplatesCode), "keyInvCreateTemplate");
        On(ApplyTemplateButton, () => Refuse(TemplatesCode), "keyInvApplyTemplate");
        Key(ApplyTemplateButton, () => Refuse(ClearCode), "keyInvClear");
        Key(ApplyTemplateButton, () => Refuse(AutoEquipCode), "keyInvAutoEquip");
        // With an item held it is another way to the item's article.
        On(LinksButton, () => Items.ShowWarning(Items.HeldItem is null ? LinksCode : BattleViewModel.UfopaediaCode));
        // invClick, after the widget's own.
        Items.OnMouseClick(_ => UpdateStats(), 0);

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

    private BattleInventoryView? ViewToShow()
    {
        _battle.Model.Refresh();
        if (UnitId() is not { } unit) return null;
        if (_battle.Queries.QueryInventory(unit) is { } view) return view;
        // "Skip to the first unit with inventory."
        if (!_battle.Model.NextInventoryUnit(shown: unit) || UnitId() is not { } next) return null;
        _parent?.FollowInventory();
        return _battle.Queries.QueryInventory(next);
    }

    private void ShowUnit(int unitId)
    {
        Soldier.Buffer!.Clear();
        RankButton.Buffer!.Clear();
        var info = _battle.Queries.QueryUnitInfo(unitId);
        UnitName.SetText(info is null ? "" : info.NameId.Length != 0 ? Tr(info.NameId).Text : info.Name);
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

    /// <summary>InventoryState::updateStats, whose weight is without the item on the pointer. The lines of the soldier's other values are S8's.</summary>
    private void UpdateStats()
    {
        if (Items.View is not { } view) return;
        TimeUnits.SetText(Tr("STR_TIME_UNITS_SHORT").Arg(view.TimeUnits).Text);
        var weight = view.CarriedWeight(Items.HeldItem?.ItemId);
        Weight.SetText(Tr("STR_WEIGHT").Arg(weight).Arg(view.Strength).Text);
        Weight.SetSecondaryColor(weight > view.Strength ? _overweightColor : _weightColor);
    }

    /// <summary>InventoryState::btnPrevClick and btnNextClick: the slot's other units with an inventory.</summary>
    private void SelectNext(bool backwards)
    {
        if (_closed || Items.HeldItem is not null) return;
        // It fails for a unit that another player's action took out, whose inventory closes at the next step.
        if (_battle.Model.NextInventoryUnit(backwards, Items.View?.UnitId))
        {
            _parent?.FollowInventory();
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
        if (_inBattle)
        {
            _closed = true;
            // The host may have closed it already, which it answers with a refusal that says nothing to the player.
            if (_opened is { } unit) _battle.Commands.Execute(new CloseInventory(unit));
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
        ICampaignEvent[] heard = _battle.Feed is { } feed ? [.. feed.Take().Where(batch => !feed.IsOwn(batch)).SelectMany(static batch => batch.Events)] : [];
        if (BattleEnding.IsOver(heard))
        {
            _closed = true;
            _battle.Screens.CloseInfoScreen();
            _battle.Screens.Replace(BattleEnding.Next(_battle, heard)!);
            return true;
        }
        if (heard.OfType<BattleOutcomePending>().Any())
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
