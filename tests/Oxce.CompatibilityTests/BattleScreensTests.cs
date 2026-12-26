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
    private const uint Tab = 9, Enter = 13, Escape = 27, Right = 0x4000004f, Down = 0x40000051;

    private static (CampaignState Campaign, BattleState Battle, BattleUiContext Context) Open(BattlePhase phase, string? rules = null,
        Func<ICampaignCommandTarget, ICampaignCommandTarget>? wrap = null)
    {
        var (campaign, _) = Requested(rules ?? Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        Started(campaign);
        var battle = Battle(campaign);
        if (phase >= BattlePhase.Inventory) campaign.Execute(new ConfirmBriefing());
        if (phase == BattlePhase.InProgress) campaign.Execute(new StartFirstTurn());
        return (campaign, battle, BattleScreenMods.Context(campaign, wrap));
    }

    private static GameInputEvent Key(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None) =>
        GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, modifiers);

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
        Assert.IsType<BattlescapeState>(saved);
        Assert.Equal(BattlePhase.InProgress, battle.Phase);
        // The first turn's screen, which the briefing left under the inventory, shows over the battlescape; a key closes it.
        var first = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Equal(1, first.CurrentTurn);
        // BriefingState::btnOkClick's NextTurnState: X-COM's turn from ConfirmBriefing's events, with no condition and no wave in this battle.
        Assert.Equal((BattleFaction.Player, false, (BattleBriefing?)null), (first.Notice.Side, first.Notice.Reinforcements, first.Notice.ReinforcementBriefing));
        Assert.Empty(first.Notice.Environment);
        Assert.Null(context.FirstTurnNotice);
        Press(context.Screens, Escape);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
    }

    /// <summary>btnHelpClick where the host has no menus, as the developer commands.</summary>
    [Fact]
    public void TheOptionsKeyWithoutAMenuHostIsRefusedByName()
    {
        var (_, battle, context) = Open(BattlePhase.InProgress);
        Assert.Null(context.Menu);
        Assert.True(context.Open());
        context.Screens.Cycle();
        var screen = Assert.IsType<BattlescapeState>(context.Screens.Top);
        var revision = battle.Revision;
        Press(context.Screens, Escape);
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal((true, BattlescapeState.OptionsCode, revision), (screen.Warning.Visible, screen.Warning.Content, battle.Revision));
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
        var (_, _, context) = Open(BattlePhase.Briefing, wrap: static inner => new AddedEvents(inner,
            new EnvironmentalConditionApplied(BattleFaction.Neutral, "STR_GAS", 3), new ReinforcementsArrived(0, ScreenHarness.WaveBriefing, Alert: false)));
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
        Press(context.Screens, Escape);
        context.Screens.Cycle();
        var screen = Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal(second.Id, battle.SelectedUnitId);
        Assert.Equal((second.Id, second.Id), (context.Model.SelectedUnitId!.Value, screen.Map.Model.Screen.SelectedUnitId));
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
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
    }

    [Fact]
    public void ABattleThatIsAlreadyInProgressOpensTheBattlescapeDirectlyAndAnEmptyCampaignOpensNothing()
    {
        var (_, _, context) = Open(BattlePhase.InProgress);
        Assert.True(context.Open());
        Assert.IsType<BattlescapeState>(context.Screens.Top);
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
        var (_, battle, context) = Open(BattlePhase.Inventory);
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
        // The automatic equipment fills the freed place with the first of the equal items on the ground, not the one dropped last; the clearing puts all down.
        var ground = screen.Inventory!.Ground.Select(static item => item.ItemId).ToArray();
        var held = screen.Inventory!.Carried.Select(static item => item.ItemId).ToArray();
        Assert.NotEqual(carried.ItemId, ground[0]);
        foreach (var unit in battle.Units.Where(static unit => unit.SoldierId is not null)) unit.Stats = unit.Stats with { Strength = 50 };
        Press(context.Screens, 'a');
        Assert.Equal("", screen.Message);
        Assert.Equal([ground[0]], screen.Inventory!.Carried.Select(static item => item.ItemId).Except(held));
        Press(context.Screens, 'c');
        Assert.Equal("", screen.Message);
        Assert.Empty(screen.Inventory!.Carried);
        Assert.Equal(ground.Union(held).Order(), screen.Inventory!.Ground.Select(static item => item.ItemId).Order());
        // A feature of a later part is refused by the rules' name, and nothing changes.
        Press(context.Screens, 'e');
        Assert.Equal("battle.inventory-template-unsupported", screen.Message);
        Press(context.Screens, Tab, InputKeyModifiers.LeftShift);
        Assert.NotNull(screen.Inventory);
    }

    [Fact]
    public void TheInventoryOpensOverTheBattlescapeAndPoppingRevealsItAgain()
    {
        var (campaign, battle, context) = Open(BattlePhase.InProgress);
        // The first turn selected the vehicle on the craft inventory tile, which has no inventory: the map opens on the soldier.
        battle.SelectedUnitId = battle.Units.First(static unit => unit.SoldierId is not null).Id;
        context.Open();
        var map = Assert.IsType<BattlescapeState>(context.Screens.Top);
        Press(context.Screens, 'i');
        var inventory = Assert.IsType<BattleInventoryScreen>(context.Screens.Top);
        Assert.Same(map, context.Layer.Screens!.States[^2]);
        // Another player's command changes the battle while the inventory covers the map: the map reads it when revealed.
        var selected = battle.SelectedUnitId!.Value;
        Assert.NotEqual(0, map.Map.Model.Units[selected].Values!.TimeUnits);
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, campaign.Execute(new ClearTimeUnits(selected)).Events));
        Press(context.Screens, Escape);
        Assert.Same(map, context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
        BattleTestSupport.Run(context);
        Assert.Equal(0, map.Map.Model.Units[selected].Values!.TimeUnits);
        Assert.True(inventory.ExitRequested);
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
        var refusing = true;
        var sent = new List<ICampaignCommand>();
        var (_, battle, context) = Open(BattlePhase.Inventory, wrap: inner => new Refusing(inner, sent, () => refusing));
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
        var sent = new List<ICampaignCommand>();
        var (_, _, context) = Open(BattlePhase.Inventory, wrap: inner => new Recording(inner, sent));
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
        sent.Clear();
        var (_, _, plainContext) = Open(BattlePhase.Inventory, wrap: inner => new Recording(inner, sent));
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
