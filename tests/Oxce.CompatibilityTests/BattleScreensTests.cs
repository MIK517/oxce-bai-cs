using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 3 S6: the battlescape screens on the application's stack, driven by scripted input over a generated battle
/// (no pixels are compared). The reference screens are <c>BriefingState</c>, <c>InventoryState</c> and <c>BattlescapeState</c>
/// (<c>src/Battlescape/*.cpp</c> at 4df3a5e); every decision shown comes from the rules' queries and commands.
/// </summary>
public sealed class BattleScreensTests
{
    private const uint Tab = 9, Enter = 13, Escape = 27, Right = 0x4000004f, Down = 0x40000051, PageUp = 0x4000004b;

    private static (CampaignState Campaign, BattleState Battle, BattleUiContext Context) Open(BattlePhase phase, string? rules = null)
    {
        var (campaign, _) = Requested(rules ?? Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        Started(campaign);
        var battle = Battle(campaign);
        if (phase >= BattlePhase.Inventory) campaign.Execute(new ConfirmBriefing());
        if (phase == BattlePhase.InProgress) campaign.Execute(new StartFirstTurn());
        var context = new BattleUiContext(campaign, BattlePlayerQueries.ForViewer(campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), ScreenHarness.BattleLayer());
        return (campaign, battle, context);
    }

    private static GameInputEvent Key(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, modifiers);

    private static GameInputEvent Click(float x, float y, byte button = 1) =>
        GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, button, 1);

    private static void Press(BattleScreens screens, uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        screens.HandleInput(Key(key, modifiers));

    [Fact]
    public void TheBriefingLeadsThroughThePreBattleInventoryIntoTheBattlescape()
    {
        var (_, battle, context) = Open(BattlePhase.Briefing);
        Assert.True(context.Open());
        var briefing = ScreenHarness.LayerTop<BriefingState>(context.Screens);
        Assert.Equal(BattlePhase.Briefing, briefing.Briefing.Phase);
        Press(context.Screens, Enter);
        // Confirming the briefing replaced it with the inventory that is closed by the first turn.
        Assert.Equal(1, context.Screens.Count);
        var inventory = Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        Assert.Equal(BattlePhase.Inventory, battle.Phase);
        Assert.NotNull(inventory.Inventory);
        // BattlescapeState::init opens the turn-1 save over the battlescape once the turn's screen, which goes above it, has closed.
        object? saved = null;
        context.FirstTurnStarted = () => saved = context.Screens.Top;
        Press(context.Screens, Escape);
        Assert.IsType<BattlescapeClient>(saved);
        Assert.Equal(BattlePhase.InProgress, battle.Phase);
        // The first turn's screen, which the briefing left under the inventory, shows over the battlescape; a key closes it.
        var first = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Equal(1, first.CurrentTurn);
        // BriefingState::btnOkClick's NextTurnState: X-COM's turn from ConfirmBriefing's events, with no condition and no wave in this battle.
        Assert.Equal((BattleFaction.Player, false, (BattleBriefing?)null), (first.Notice.Side, first.Notice.Reinforcements, first.Notice.ReinforcementBriefing));
        Assert.Empty(first.Notice.Environment);
        Assert.Null(context.FirstTurnNotice);
        Press(context.Screens, Escape);
        Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
    }

    [Fact]
    public void TheBattlesScreensWithoutTheApplicationsStackOrDisplayAreRefusedByName()
    {
        var (campaign, _, shown) = Open(BattlePhase.InProgress);
        // A context of its own, on no application.
        var context = new BattleUiContext(campaign, shown.Queries, new ScreenContext(shown.Layer.Content, shown.Layer.Language));
        Assert.Contains("ScreenContext.Screens", Assert.Throws<InvalidOperationException>(() => context.Screens.Top).Message, StringComparison.Ordinal);
        // With a stack, but no window.
        var stack = new ScreenCompositor(context.Layer);
        Assert.Contains("application's display", Assert.Throws<InvalidOperationException>(() => context.Open()).Message, StringComparison.Ordinal);
        Assert.Empty(stack.States);
    }

    /// <summary>The campaign with events added to <see cref="ConfirmBriefing"/>'s result, as a battle with conditions and a wave would raise them.</summary>
    private sealed class AddedEvents(ICampaignCommandTarget inner, params ICampaignEvent[] added) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            var result = inner.Execute(command);
            return command is ConfirmBriefing ? new CampaignCommandResult([.. result.Events, .. added]) : result;
        }
    }

    [Fact]
    public void TheFirstTurnsScreenTakesTheConditionsAndTheWavesOfConfirmBriefingsEvents()
    {
        var (campaign, _, open) = Open(BattlePhase.Briefing);
        var context = new BattleUiContext(new AddedEvents(campaign,
                new EnvironmentalConditionApplied(BattleFaction.Neutral, "STR_GAS", 3), new ReinforcementsArrived(0, ScreenHarness.WaveBriefing, Alert: false)),
            BattlePlayerQueries.ForViewer(campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), open.Layer);
        Assert.True(context.Open());
        Press(context.Screens, Enter);
        Assert.Equal(new BattleEnvironmentLine(BattleFaction.Neutral, "STR_GAS", 3), Assert.Single(context.FirstTurnNotice!.Environment));
        // A wave at turn 0 with a briefing has no alert: only the "tell me more" button.
        Assert.Equal((false, ScreenHarness.WaveBriefing), (context.FirstTurnNotice.Reinforcements, context.FirstTurnNotice.ReinforcementBriefing));
    }

    [Fact]
    public void TheBattlescapeShowsTheUnitStartFirstTurnSelectedNotTheLastOneTheInventoryWalkStoppedOn()
    {
        // startFirstTurn selects the unit standing on the inventory tile once the units are put back on their tiles; with two
        // units on one tile the later one in the list stands there. The battlescape shows getSelectedUnit, not the client's walk.
        var (_, battle, context) = Open(BattlePhase.Inventory);
        // The soldier and a vehicle share a tile; the one later in the unit list is the one the reset leaves standing there.
        var pair = battle.Units.Where(static unit => unit.Faction == BattleFaction.Player).Take(2).ToArray();
        var (first, second) = (pair[0], pair[1]);
        second.Position = first.Position;
        battle.SelectedUnitId = first.Id;
        context.Open();
        Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        Assert.Equal(first.Id, context.Model.SelectedUnitId);
        Press(context.Screens, Escape);
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Assert.Equal(second.Id, battle.SelectedUnitId);
        Assert.Equal(second.Id, context.Model.SelectedUnitId);
        Assert.NotNull(screen);
    }

    [Fact]
    public void ABattleOfOnlyVehiclesClosesThePreBattleInventoryAtOnce()
    {
        // InventoryState::init: no unit with an inventory ("starting a mission with just vehicles") closes it with btnOkClick.
        var vehicles = Rules.Replace("- type: SUIT\n    movementType: 1",
            "- type: ARMOR\n    allowInv: false\n    movementType: 1\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]\n  - type: SUIT\n    allowInv: false\n    movementType: 1",
            StringComparison.Ordinal);
        Assert.NotEqual(Rules, vehicles);
        var (_, battle, context) = Open(BattlePhase.Briefing, vehicles);
        Assert.All(battle.Units.Where(static unit => unit.Faction == BattleFaction.Player), unit => Assert.False(battle.Rules!.BattleArmor(unit.ArmorId).HasInventory, unit.ArmorId));
        Assert.True(context.Open());
        Press(context.Screens, Enter);
        Assert.Equal(BattlePhase.InProgress, battle.Phase);
        Assert.Equal(1, battle.Turn);
        ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Press(context.Screens, Enter);
        Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
    }

    [Fact]
    public void ABattleThatIsAlreadyInProgressOpensTheBattlescapeDirectlyAndAnEmptyCampaignOpensNothing()
    {
        var (_, _, context) = Open(BattlePhase.InProgress);
        Assert.True(context.Open());
        Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var none = new BattleUiContext(new NoCommands(), BattlePlayerQueries.ForViewer(Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0)]).Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), ScreenHarness.BattleLayer());
        Assert.False(none.Open());
        Assert.Null(none.CreateScreen());
    }

    [Fact]
    public void TheBriefingRefusalStaysOnTheScreen()
    {
        var (campaign, battle, context) = Open(BattlePhase.Briefing);
        battle.Depth = 2;
        context.Open();
        ScreenHarness.LayerTop<BriefingState>(context.Screens);
        // Someone else already confirmed it: the rules refuse a second confirmation (the reference has none), and the briefing comes back with the code in an infobox.
        campaign.Execute(new ConfirmBriefing());
        Press(context.Screens, Enter);
        var refused = ScreenHarness.LayerTop<InfoboxState>(context.Screens);
        Assert.Equal("battle.not-in-briefing", refused.Text.Content);
        Assert.Equal(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15], refused.Palette[15]);
        Assert.IsType<BriefingState>(context.Layer.Screens!.States[^2]);
    }

    [Fact]
    public void ThePreBattleInventoryDropsItemsWalksSoldiersAndRefusesFeaturesByName()
    {
        var (_, _, context) = Open(BattlePhase.Inventory);
        context.Open();
        var screen = Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        var view = screen.Inventory!;
        var carried = view.Carried.First(static item => !item.Fixed);
        // Walk the cursor to the carried item and the ground section, then drop the item there.
        for (var i = 0; i < 20 && screen.CurrentItem?.ItemId != carried.ItemId; i++) Press(context.Screens, Down);
        Assert.Equal(carried.ItemId, screen.CurrentItem!.ItemId);
        for (var i = 0; i < 20 && screen.CurrentSlot?.Type != 2; i++) Press(context.Screens, Right);
        Assert.Equal(2, screen.CurrentSlot!.Type);
        Press(context.Screens, Enter);
        Assert.Equal("", screen.Message);
        Assert.Contains(screen.Inventory!.Ground, item => item.ItemId == carried.ItemId);
        // Ctrl click on the ground item.
        for (var i = 0; i < 40 && screen.CurrentItem?.ItemId != carried.ItemId; i++) Press(context.Screens, Down);
        Press(context.Screens, 'g');
        // The test rules define no cost for this move: the rules' refusal is shown and nothing moves.
        Assert.Equal("battle.inventory-cost-unknown", screen.Message);
        Assert.Contains(screen.Inventory!.Ground, item => item.ItemId == carried.ItemId);
        // A feature of a later part is refused by the rules' name, and nothing changes.
        Press(context.Screens, 'r');
        Assert.Equal("battle.inventory-rename-unsupported", screen.Message);
        Press(context.Screens, Tab, InputKeyModifiers.LeftShift);
        Assert.NotNull(screen.Inventory);
    }

    [Fact]
    public void TheBattlescapeSelectsSkipsChangesLevelAndShowsTheUnit()
    {
        var (_, battle, context) = Open(BattlePhase.InProgress);
        context.Open();
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var model = screen.Model;
        var first = model.SelectedUnitId;
        Assert.NotNull(first);
        var revision = screen.PresentationRevision;
        Press(context.Screens, Tab);
        Assert.NotEqual(first, model.SelectedUnitId);
        Assert.True(screen.PresentationRevision > revision);
        var second = model.SelectedUnitId;
        Press(context.Screens, 'k');
        Assert.Equal(second, model.Selection!.UndoUnitId);
        Press(context.Screens, 'r');
        Assert.Equal(second, model.SelectedUnitId);
        Press(context.Screens, 'k', InputKeyModifiers.LeftShift);
        Assert.Equal(second, model.Selection!.UndoUnitId);
        // The level keys stop at the map's levels; the panel reads the unit's bars.
        var level = model.Camera.ViewLevel;
        Press(context.Screens, PageUp);
        Assert.Equal(Math.Min(level + 1, battle.Height - 1), model.Camera.ViewLevel);
        Press(context.Screens, 'c');
        Assert.NotNull(model.SelectedUnit);
        Assert.Contains(BattleActionKind.SkipUnit, model.Actions!.Actions);
        Assert.Contains(screen.Frame.Pixels.ToArray(), pixel => pixel is >= BattleUiContext.Color.FloorShade and < BattleUiContext.Color.FloorShade + 16);
        // Every distinct terrain object without a sprite is listed once.
        Assert.NotEmpty(context.Diagnostics);
        Assert.All(context.Diagnostics, static note => Assert.StartsWith("missing sprite ", note));
    }

    [Fact]
    public void AClickOnAUnitSelectsItAndAClickOnATileWalksOrShowsTheRulesRefusal()
    {
        var (_, _, context) = Open(BattlePhase.InProgress);
        context.Open();
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var model = screen.Model;
        model.Camera.SetViewLevel(0);
        model.Refresh();
        var target = model.Level!.Tiles.First(tile => tile.UnitId is { } id && id != model.SelectedUnitId && model.Overview!.Units.Single(u => u.Id == id).Faction == BattleFaction.Player);
        var size = screen.TileSize;
        context.Screens.HandleInput(Click(target.Position.X * size + 1, target.Position.Y * size + 1));
        Assert.Equal(target.UnitId, model.SelectedUnitId);
        var empty = model.Level!.Tiles.First(tile => tile.UnitId is null);
        context.Screens.HandleInput(Click(empty.Position.X * size + 1, empty.Position.Y * size + 1));
        // The click is a walk now (branch 4): it ran, or the rules refused it with their own code.
        Assert.True(model.LastEvents.Count > 0 || screen.Message.StartsWith("battle.walk-", StringComparison.Ordinal), screen.Message);
        // A click outside the map area does nothing.
        var revision = screen.PresentationRevision;
        context.Screens.HandleInput(Click(MapEdge, 10));
        Assert.Equal(revision, screen.PresentationRevision);
    }

    private const int MapEdge = BattlescapeClient.MapWidth + 4;

    [Fact]
    public void TheButtonsOfLaterBranchesAreRefusedByTheirOwnersName()
    {
        var (_, battle, context) = Open(BattlePhase.InProgress);
        context.Open();
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var revision = battle.Revision;
        foreach (var (key, code, owner) in BattlescapeClient.LaterButtons)
        {
            Press(context.Screens, key);
            Assert.Equal($"{code} ({owner})", screen.Message);
        }
        Assert.Equal(revision, battle.Revision);
        // A refusal of the rules shows its code: it is the enemy's turn.
        battle.Side = BattleFaction.Hostile;
        Press(context.Screens, Tab);
        Assert.Equal("battle.selection-unavailable", screen.Message);
        Press(context.Screens, 'i');
        Assert.Equal("battle.inventory-unavailable", screen.Message);
    }

    [Fact]
    public void TheInventoryOpensOverTheBattlescapeAndPoppingRevealsItAgain()
    {
        var (campaign, battle, context) = Open(BattlePhase.InProgress);
        // The first turn selected the vehicle on the craft inventory tile, which has no inventory: the map opens on the soldier.
        battle.SelectedUnitId = battle.Units.First(static unit => unit.SoldierId is not null).Id;
        context.Open();
        var map = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Press(context.Screens, 'i');
        var inventory = Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        Assert.Same(map, Assert.IsType<LegacyLoopState>(context.Layer.Screens!.States[^2]).Client);
        // Another player's command changes the battle while the inventory covers the map: the map reads it when revealed.
        var before = map.PresentationRevision;
        campaign.Execute(new SelectNextUnit(map.Model.SelectedUnitId!.Value));
        Press(context.Screens, Escape);
        Assert.Same(map, context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
        Assert.True(map.PresentationRevision > before);
        Assert.True(inventory.ExitRequested);
    }

    [Fact]
    public void AChangeMadeElsewhereIsReadOnTheNextTick()
    {
        var (campaign, _, context) = Open(BattlePhase.InProgress);
        context.Open();
        context.Screens.Cycle();
        var map = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var before = map.PresentationRevision;
        context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(before, map.PresentationRevision);
        campaign.Execute(new SkipUnit(map.Model.SelectedUnitId!.Value));
        context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.True(map.PresentationRevision > before);
    }

    [Fact]
    public void TheBriefingKeepsTheNamesTheClientPassesAndEscapeConfirmsIt()
    {
        var (_, battle, context) = Open(BattlePhase.Briefing);
        Assert.True(context.Open("Landing site 7", "Craft SHIP-1"));
        var screen = ScreenHarness.LayerTop<BriefingState>(context.Screens);
        Assert.Equal(("Landing site 7", "Craft SHIP-1"), (screen.Briefing.TargetName, screen.Briefing.CraftOrBaseName));
        Assert.Equal(("Landing site 7", "Craft SHIP-1"), (screen.Target.Content, screen.Craft.Content));
        Assert.Equal("Craft SHIP-1", battle.CraftOrBaseName);
        Press(context.Screens, Escape);
        Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
    }

    [Fact]
    public void TheBattlescapeOpensOnTheSelectedUnitAndTheCameraFollowsTheCenterKeys()
    {
        var (_, battle, context) = Open(BattlePhase.InProgress);
        context.Open();
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var model = screen.Model;
        var position = battle.Units.Single(unit => unit.Id == model.SelectedUnitId).Position!.Value;
        Assert.Equal((position.X, position.Y, position.Z), (model.Camera.Center.X, model.Camera.Center.Y, model.Camera.ViewLevel));
        // The arrow keys scroll the camera one tile (up and left toward lower coordinates), the level stays.
        model.Camera.CenterOn(new BattlePosition(5, 5, 0));
        Press(context.Screens, 0x40000052);
        Assert.Equal((5, 4, 0), (model.Camera.Center.X, model.Camera.Center.Y, model.Camera.ViewLevel));
        Press(context.Screens, 0x40000050);
        Assert.Equal((4, 4), (model.Camera.Center.X, model.Camera.Center.Y));
        Press(context.Screens, 0x40000051);
        Press(context.Screens, 0x4000004f);
        Assert.Equal((5, 5, 0), (model.Camera.Center.X, model.Camera.Center.Y, model.Camera.ViewLevel));
        // Home and C center again after the camera moved; Ctrl-C toggles all layers.
        model.Camera.CenterOn(new BattlePosition(0, 0, 0));
        Press(context.Screens, 'c');
        Assert.Equal(position.X, model.Camera.Center.X);
        model.Camera.CenterOn(new BattlePosition(0, 0, 0));
        Press(context.Screens, 0x4000004a);
        Assert.Equal(position.Y, model.Camera.Center.Y);
        Press(context.Screens, 'c', InputKeyModifiers.LeftControl);
        Assert.True(model.Camera.ShowAllLayers);
        // The level buttons and the center button are silent no-ops when they cannot act.
        model.Camera.SetViewLevel(0);
        model.Refresh();
        Press(context.Screens, '[');
        Assert.Equal("", screen.Message);
        Press(context.Screens, ']');
        Assert.Equal(1, model.Camera.ViewLevel);
        Press(context.Screens, ']');
        Assert.Equal("", screen.Message);
        Press(context.Screens, 0x4000004e);
        Assert.Equal(0, model.Camera.ViewLevel);
    }

    [Fact]
    public void TheOtherInputsOfTheReferenceAreRefusedByTheirOwnersName()
    {
        var (_, battle, context) = Open(BattlePhase.InProgress);
        context.Open();
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        var revision = battle.Revision;
        Press(context.Screens, Escape);
        Assert.Equal(BattlescapeClient.OptionsCode, screen.Message);
        Press(context.Screens, 'b', InputKeyModifiers.LeftControl);
        Assert.Equal(BattlescapeClient.BriefingAgainCode, screen.Message);
        // The middle button over a unit is the alien inventory of Phase 8.
        var shown = screen.Model.Level!.Tiles.First(tile => tile.UnitId == screen.Model.SelectedUnitId).Position;
        context.Screens.HandleInput(Click(shown.X * screen.TileSize + 1, shown.Y * screen.TileSize + 1, 2));
        Assert.Equal(BattlescapeClient.AlienInventoryCode, screen.Message);
        Assert.Equal(revision, battle.Revision);
    }

    [Fact]
    public void AnIdleInventoryDoesNotRedrawAndAnUnacceptedDropOrFirstTurnShowsTheRulesCode()
    {
        var (campaign, _, context) = Open(BattlePhase.Inventory);
        context.Open();
        context.Screens.Cycle();
        var screen = Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        var revision = screen.PresentationRevision;
        for (var i = 0; i < 3; i++) context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.Equal(revision, screen.PresentationRevision);
        // Walking soldiers and the cursor keys keep a valid unit and cursor.
        var unit = screen.Inventory!.UnitId;
        Press(context.Screens, Tab);
        Press(context.Screens, Tab, InputKeyModifiers.LeftShift);
        Press(context.Screens, 0x40000052);
        Press(context.Screens, 0x40000050);
        Assert.Equal(unit, screen.Inventory!.UnitId);
        // Every section, tried in turn with the first carried item: whatever the rules refuse shows its code and moves nothing.
        var item = screen.Inventory.Carried.First(static carried => !carried.Fixed);
        for (var i = 0; i < 20 && screen.CurrentItem?.ItemId != item.ItemId; i++) Press(context.Screens, Down);
        var shown = new List<string>();
        for (var slot = 0; slot < screen.Inventory.Slots.Count; slot++)
        {
            Press(context.Screens, Enter);
            shown.Add(screen.Message);
            Press(context.Screens, Right);
        }
        Assert.All(shown, static message => Assert.True(message.Length == 0 || message.StartsWith("battle.inventory-", StringComparison.Ordinal)));
        // The first turn is refused by the rules (it already began): the inventory stays open with the code.
        campaign.Execute(new StartFirstTurn());
        Press(context.Screens, Escape);
        Assert.Same(screen, context.Screens.Top);
        Assert.NotEqual("", screen.Message);
    }

    [Fact]
    public void ASpriteProviderThatKnowsSomeObjectsLeavesDiagnosticsOnlyForTheOthers()
    {
        var (campaign, _, plain) = Open(BattlePhase.InProgress);
        plain.Open();
        var all = plain.Diagnostics.ToArray();
        Assert.NotEmpty(all);
        var known = all[0]["missing sprite ".Length..];
        var sprites = new Oxce.Rendering.IndexedSurface(2, 2);
        var context = new BattleUiContext(campaign, plain.Queries,
            ScreenHarness.BattleLayer(), sprites: (set, index) => $"{set}#{index}" == known ? sprites : null);
        context.Open();
        Assert.DoesNotContain(all[0], context.Diagnostics);
        Assert.Equal(all.Length - 1, context.Diagnostics.Count);
    }

    [Fact]
    public void ClosingThePreBattleInventoryWithNoLiveSoldiersFinishesTheBattleIntoTheDebriefing()
    {
        var (_, battle, context) = Open(BattlePhase.Inventory);
        context.Open();
        Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        Press(context.Screens, Escape);
        // NextTurnState::close finishes the battle (the rules record the outcome) and the client runs the debriefing at once.
        Assert.NotNull(battle.PendingOutcome);
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
    }

    [Fact]
    public void AFinishTheRulesRefuseAtThePreBattleInventorysCloseIsTriedAgainByTheNextCloseWithItsOwnCode()
    {
        var (campaign, battle, _) = Open(BattlePhase.Inventory);
        var refusing = true;
        var sent = new List<ICampaignCommand>();
        var context = new BattleUiContext(new Refusing(campaign, sent, () => refusing), BattlePlayerQueries.ForViewer(campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), ScreenHarness.BattleLayer());
        context.Open();
        var inventory = Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;

        Press(context.Screens, Escape);
        Assert.NotNull(battle.PendingOutcome);
        Assert.Same(inventory, context.Screens.Top);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, inventory.Message);

        // The outcome is recorded and the battle takes no StartFirstTurn: the next close sends the finish again and shows its code, not battle.outcome-pending.
        Press(context.Screens, Escape);
        Assert.Same(inventory, context.Screens.Top);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, inventory.Message);
        Assert.Single(sent.OfType<StartFirstTurn>());
        Assert.Equal(2, sent.OfType<FinishBattle>().Count());

        refusing = false;
        Press(context.Screens, Escape);
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal(3, sent.OfType<FinishBattle>().Count());
    }

    private sealed class Refusing(ICampaignCommandTarget inner, List<ICampaignCommand> sent, Func<bool> refuse) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            sent.Add(command);
            return command is FinishBattle && refuse()
                ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason(BattleDebriefing.DebriefingRefusalCode, "The debriefing is refused."))])
                : inner.Execute(command);
        }
    }

    private sealed class Recording(ICampaignCommandTarget inner, List<ICampaignCommand> sent) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            sent.Add(command);
            return inner.Execute(command);
        }
    }

    [Fact]
    public void TheInventoryScreenSendsTheShiftKeyAndTheFuseTurnsItsButtonsAndDropsNeed()
    {
        var (campaign, _, plain) = Open(BattlePhase.Inventory);
        var sent = new List<ICampaignCommand>();
        var context = new BattleUiContext(new Recording(campaign, sent), plain.Queries, ScreenHarness.BattleLayer());
        context.Open();
        var screen = Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        // The unload button is a plain click or a Shift click (the quick unload); the prime button sends the chosen turns, 0 to 23.
        context.Screens.HandleInput(Key('u'));
        context.Screens.HandleInput(Key('u', InputKeyModifiers.LeftShift));
        Assert.Equal([false, true], sent.OfType<UseInventoryFeature>().Select(static command => command.Shift));
        sent.Clear();
        context.Screens.HandleInput(Key('-'));
        Assert.Equal(0, screen.PrimeTurns);
        for (var i = 0; i < 30; i++) context.Screens.HandleInput(Key('+'));
        Assert.Equal(23, screen.PrimeTurns);
        for (var i = 0; i < 21; i++) context.Screens.HandleInput(Key('-'));
        context.Screens.HandleInput(Key('p'));
        Assert.Equal((InventoryFeature.Prime, 2), (sent.OfType<UseInventoryFeature>().Single().Feature, sent.OfType<UseInventoryFeature>().Single().Turns));
        // A drop with Shift carries it: whichever section accepts the first carried item gets a command with the flag, a plain drop one without.
        sent.Clear();
        for (var slot = 0; slot < screen.Inventory!.Slots.Count; slot++)
        {
            context.Screens.HandleInput(Key(Enter, InputKeyModifiers.LeftShift));
            context.Screens.HandleInput(Key(Right));
        }
        Assert.NotEmpty(sent.OfType<MoveInventoryItem>());
        Assert.All(sent.OfType<MoveInventoryItem>(), static command => Assert.True(command.Shift));
        // A plain drop carries no flag (on a fresh screen, since the drops above moved the items).
        var (plainCampaign, _, plainFixture) = Open(BattlePhase.Inventory);
        sent.Clear();
        var plainContext = new BattleUiContext(new Recording(plainCampaign, sent), plainFixture.Queries, ScreenHarness.BattleLayer());
        plainContext.Open();
        screen = Assert.IsType<BattleInventoryScreen>(plainContext.Screens.Top);
        for (var slot = 0; slot < screen.Inventory!.Slots.Count; slot++)
        {
            plainContext.Screens.HandleInput(Key(Enter));
            plainContext.Screens.HandleInput(Key(Right));
        }
        Assert.NotEmpty(sent.OfType<MoveInventoryItem>());
        Assert.All(sent.OfType<MoveInventoryItem>(), static command => Assert.False(command.Shift));
    }

    private sealed class NoCommands : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => new([]);
    }
}
