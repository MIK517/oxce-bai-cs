using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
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
    private const uint Enter = 13, Escape = 27;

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
        var inventory = Assert.IsType<InventoryState>(context.Screens.Top);
        Assert.Equal(BattlePhase.Inventory, battle.Phase);
        Assert.NotNull(inventory.Items.View);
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
        Assert.IsType<InventoryState>(context.Screens.Top);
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
        var (_, battle, context) = Open(BattlePhase.Briefing, wrap: static inner => new RefusingTo<ConfirmBriefing>(inner));
        battle.Depth = 2;
        context.Open();
        ScreenHarness.LayerTop<BriefingState>(context.Screens);
        // The reference has no refusal: the briefing comes back with the code in an infobox.
        Press(context.Screens, Enter);
        var refused = ScreenHarness.LayerTop<InfoboxState>(context.Screens);
        Assert.Equal("battle.test-refusal", refused.Text.Content);
        Assert.Equal(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15], refused.Palette[15]);
        Assert.IsType<BriefingState>(context.Layer.Screens!.States[^2]);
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
        var inventory = Assert.IsType<InventoryState>(context.Screens.Top);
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
        Assert.DoesNotContain(inventory, context.Layer.Screens!.States);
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
        Assert.IsType<InventoryState>(context.Screens.Top);
    }

    [Fact]
    public void AFirstTurnThatTheRulesRefuseLeavesTheInventoryOpenWithTheCode()
    {
        var (_, battle, context) = Open(BattlePhase.Inventory, wrap: static inner => new RefusingTo<StartFirstTurn>(inner));
        context.Open();
        context.Screens.Cycle();
        var screen = Assert.IsType<InventoryState>(context.Screens.Top);
        Press(context.Screens, Escape);
        BattleTestSupport.Step(context);
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal(("battle.test-refusal", BattlePhase.Inventory), (screen.Items.Warning, battle.Phase));
    }

    private sealed class RefusingTo<TCommand>(ICampaignCommandTarget inner) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) =>
            command is TCommand ? new CampaignCommandResult([CampaignActionBlocked.From(new CampaignReason("battle.test-refusal", "No."))]) : inner.Execute(command);
    }

    /// <summary>What another player's command did, which this client hears.</summary>
    private static void OfAnother(CampaignState campaign, BattleUiContext context, ICampaignCommand command, params ICampaignEvent[] more) =>
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), command, [.. campaign.Execute(command).Events, .. more]));

    // ADR 0037: another player's first turn takes this client's open inventory along.
    [Fact]
    public void AnotherPlayersFirstTurnReplacesTheOpenInventoryByTheBattlescapeWithoutACommandOrASave()
    {
        var sent = new List<ICampaignCommand>();
        var (campaign, battle, context) = Open(BattlePhase.Briefing, wrap: inner => new Refusing(inner, sent, static () => false));
        var saves = 0;
        context.FirstTurnStarted = () => saves++;
        // Another player also started the battle, which this client knows by now.
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleStarted("STR_TEST", "STR_TEST")]));
        context.Open();
        Press(context.Screens, Enter);
        BattleTestSupport.Step(context);
        Assert.IsType<InventoryState>(context.Screens.Top);
        OfAnother(campaign, context, new StartFirstTurn());
        BattleTestSupport.Step(context);
        // The turn's screen that the briefing left shows, as after an own first turn.
        ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Null(context.FirstTurnNotice);
        Press(context.Screens, Escape);
        BattleTestSupport.Step(context);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal((1, 0, 0), (context.Screens.Count, saves, sent.OfType<StartFirstTurn>().Count()));
        Assert.Equal(battle.SelectedUnitId, context.Model.SelectedUnitId);
    }

    // ADR 0037: another player's OK of the briefing is this one's too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABriefingThatAnotherPlayerConfirmedOpensTheBattleWhereItIs(bool started)
    {
        var sent = new List<ICampaignCommand>();
        var (campaign, _, context) = Open(BattlePhase.Briefing, wrap: inner => new Refusing(inner, sent, static () => false));
        var saves = 0;
        context.FirstTurnStarted = () => saves++;
        // The battle's own beginning, which this client heard before it opened the briefing, is no next stage.
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleStarted("STR_TEST", "STR_TEST")]));
        context.Open();
        OfAnother(campaign, context, new ConfirmBriefing(), new EnvironmentalConditionApplied(BattleFaction.Neutral, "STR_GAS", 3));
        if (started) OfAnother(campaign, context, new StartFirstTurn());
        Press(context.Screens, Enter);
        if (!started)
        {
            Assert.IsType<InventoryState>(context.Screens.Top);
            // The conditions of the first turn came with the other player's confirmation.
            Assert.Equal("STR_GAS", Assert.Single(context.FirstTurnNotice!.Environment).Message);
            Press(context.Screens, Escape);
        }
        ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Null(context.FirstTurnNotice);
        Press(context.Screens, Escape);
        BattleTestSupport.Step(context);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal((1, started ? 0 : 1, started ? 0 : 1), (context.Screens.Count, saves, sent.OfType<StartFirstTurn>().Count()));
    }

    [Theory]
    [InlineData(2, BattleFaction.Player)]
    [InlineData(1, BattleFaction.Hostile)]
    public void ABriefingConfirmedInALaterTurnOpensTheBattlescapeWithoutTheFirstTurnsScreen(int turn, BattleFaction side)
    {
        var (campaign, battle, context) = Open(BattlePhase.Briefing);
        context.Open();
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        (battle.Turn, battle.Side) = (turn, side);
        battle.MarkChanged();
        Press(context.Screens, Enter);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Null(context.FirstTurnNotice);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ABattleThatEndedWhileTheBriefingWasReadLeadsToTheDebriefing(bool finished, bool refused)
    {
        var refusing = refused;
        var sent = new List<ICampaignCommand>();
        var (campaign, battle, context) = Open(BattlePhase.Briefing, wrap: inner => new Refusing(inner, sent, () => refusing));
        context.Open();
        OfAnother(campaign, context, new ConfirmBriefing());
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        OfAnother(campaign, context, new StartFirstTurn());
        Assert.NotNull(battle.PendingOutcome);
        if (finished) OfAnother(campaign, context, new FinishBattle());
        Press(context.Screens, Enter);
        if (refused)
        {
            Assert.Equal(BattleDebriefing.DebriefingRefusalCode, ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content);
            Press(context.Screens, Enter);
            ScreenHarness.LayerTop<BriefingState>(context.Screens);
            refusing = false;
            Press(context.Screens, Enter);
        }
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal((1, finished ? 0 : refused ? 2 : 1), (context.Screens.Count, sent.OfType<FinishBattle>().Count()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACrashThatAnotherPlayersConfirmationFoundShowsItsWindowAndTheOthersFinishLeadsOnFromIt(bool finished)
    {
        var (campaign, battle, context) = Open(BattlePhase.Briefing);
        context.Open();
        foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        OfAnother(campaign, context, new ConfirmBriefing());
        Assert.Equal(BattlePhase.Briefing, battle.Phase);
        Press(context.Screens, Enter);
        Assert.IsType<BattleCrashScreen>(context.Screens.Top);
        if (finished) OfAnother(campaign, context, new FinishBattle());
        Press(context.Screens, Enter);
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
    }

    /// <summary>What follows a finish that is no debriefing, heard with the inventory open: the next stage's briefing and the campaign's end; and a stage that the host does not show this player.</summary>
    [Fact]
    public void TheOpenInventoryGoesOnToTheNextStageAndToTheCampaignsEnd()
    {
        var (_, _, context) = Open(BattlePhase.Inventory);
        context.Open();
        Assert.IsType<InventoryState>(context.Screens.Top);
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new CampaignEnded(2) { Cutscene = "loseVideo" }]));
        BattleTestSupport.Step(context);
        Assert.IsType<BattleEndingScreen>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);

        // The stage's battle stands at its briefing by then.
        (_, var battle, context) = Open(BattlePhase.Inventory);
        context.Open();
        battle.Phase = BattlePhase.Briefing;
        battle.MarkChanged();
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleStarted("STR_TEST", "STR_TEST")]));
        BattleTestSupport.Step(context);
        ScreenHarness.LayerTop<BriefingState>(context.Screens);
        Assert.Equal(1, context.Screens.Count);

        (var campaign, battle, context) = Open(BattlePhase.Inventory);
        context.Open();
        var inventory = context.Screens.Top;
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        campaign.Execute(new StartFirstTurn());
        campaign.Execute(new FinishBattle());
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleStarted("STR_TEST", "STR_TEST")]));
        BattleTestSupport.Step(context);
        Assert.Same(inventory, context.Screens.Top);
    }

    /// <summary>The own events come back by the feed: only the player's next OK tries the finish again.</summary>
    [Fact]
    public void AnOwnRefusedFinishIsNotTriedAgainByItself()
    {
        var sent = new List<ICampaignCommand>();
        var (_, battle, context) = Open(BattlePhase.Inventory, wrap: inner => new Refusing(inner, sent, static () => true));
        context.Open();
        BattleTestSupport.Step(context);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        Press(context.Screens, Escape);
        for (var step = 0; step < 3; step++) BattleTestSupport.Step(context);
        Assert.IsType<InventoryState>(context.Screens.Top);
        Assert.Single(sent.OfType<FinishBattle>());
    }

    /// <summary>The way back from the fuse's window or an infobox over the inventory.</summary>
    [Fact]
    public void AnotherPlayersFirstTurnIsFollowedAlsoWhenTheInventoryComesBackToTheTop()
    {
        var (campaign, _, context) = Open(BattlePhase.Inventory);
        context.Open();
        BattleTestSupport.Step(context);
        var inventory = Assert.IsType<InventoryState>(context.Screens.Top);
        campaign.Execute(new StartFirstTurn());
        inventory.Init();
        Assert.IsType<BattlescapeState>(context.Screens.Top);
    }

    [Theory]
    [InlineData(2, BattleFaction.Player)]
    [InlineData(1, BattleFaction.Hostile)]
    public void ALaterTurnThanTheFirstOpensWithoutTheFirstTurnsScreen(int turn, BattleFaction side)
    {
        var (campaign, battle, context) = Open(BattlePhase.Briefing);
        context.Open();
        Press(context.Screens, Enter);
        BattleTestSupport.Step(context);
        Assert.NotNull(context.FirstTurnNotice);
        campaign.Execute(new StartFirstTurn());
        (battle.Turn, battle.Side) = (turn, side);
        battle.MarkChanged();
        BattleTestSupport.Step(context);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Null(context.FirstTurnNotice);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABattleThatEndsWithAnotherPlayersFirstTurnLeadsFromTheOpenInventoryToTheDebriefing(bool finished)
    {
        var sent = new List<ICampaignCommand>();
        var (campaign, battle, context) = Open(BattlePhase.Inventory, wrap: inner => new Refusing(inner, sent, static () => false));
        context.Open();
        BattleTestSupport.Step(context);
        Assert.IsType<InventoryState>(context.Screens.Top);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        OfAnother(campaign, context, new StartFirstTurn());
        Assert.NotNull(battle.PendingOutcome);
        if (finished) OfAnother(campaign, context, new FinishBattle());
        BattleTestSupport.Step(context);
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal((1, 0, finished ? 0 : 1), (context.Screens.Count, sent.OfType<StartFirstTurn>().Count(), sent.OfType<FinishBattle>().Count()));
    }

    [Fact]
    public void ARefusedFinishAfterAnotherPlayersFirstTurnKeepsTheInventoryAndIsTriedAgain()
    {
        var refusing = true;
        var sent = new List<ICampaignCommand>();
        var (campaign, battle, context) = Open(BattlePhase.Inventory, wrap: inner => new Refusing(inner, sent, () => refusing));
        context.Open();
        BattleTestSupport.Step(context);
        var inventory = Assert.IsType<InventoryState>(context.Screens.Top);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;
        OfAnother(campaign, context, new StartFirstTurn());
        BattleTestSupport.Step(context);
        BattleTestSupport.Step(context);
        Assert.Same(inventory, context.Screens.Top);
        Assert.Equal((BattleDebriefing.DebriefingRefusalCode, 1), (inventory.Items.Warning, sent.OfType<FinishBattle>().Count()));
        refusing = false;
        Press(context.Screens, Escape);
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
    }

    [Fact]
    public void ClosingThePreBattleInventoryWithNoLiveSoldiersFinishesTheBattleIntoTheDebriefing()
    {
        var (_, battle, context) = Open(BattlePhase.Inventory);
        context.Open();
        context.Screens.Cycle();
        Assert.IsType<InventoryState>(context.Screens.Top);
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
        context.Screens.Cycle();
        var inventory = Assert.IsType<InventoryState>(context.Screens.Top);
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player)) unit.Status = BattleUnitStatus.Dead;

        Press(context.Screens, Escape);
        Assert.NotNull(battle.PendingOutcome);
        Assert.Same(inventory, context.Screens.Top);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, inventory.Items.Warning);

        // The outcome is recorded and the battle takes no StartFirstTurn: the next close sends the finish again and shows its code, not battle.outcome-pending.
        Press(context.Screens, Escape);
        Assert.Same(inventory, context.Screens.Top);
        Assert.Equal(BattleDebriefing.DebriefingRefusalCode, inventory.Items.Warning);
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

    private sealed class NoCommands : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => new([]);
    }
}
