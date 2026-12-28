using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S1 (audit B1, B4; port structure, no reference function): the session hands each player the battle queries with
/// the viewer fixed from the player's controller slots, and unit ownership comes from the battle's controller table for every faction.
/// </summary>
public sealed class BattleSessionQueryTests
{
    private const int FirstVehicle = BattleState.MaximumSoldierId;

    private static (CampaignState Campaign, BattleState Battle, CampaignSession Session) Playing()
    {
        var (campaign, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        Started(campaign);
        var battle = Battle(campaign);
        Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        Assert.IsType<BattleFirstTurnStarted>(Assert.Single(campaign.Execute(new StartFirstTurn()).Events));
        var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        session.UseCampaign(campaign);
        return (campaign, battle, session);
    }

    private static BattleUnit Alien(BattleState battle) => battle.Units.First(static unit => unit.Faction == BattleFaction.Hostile);

    [Fact]
    public void AQueryAnswersForTheFactionOfThePlayersOwnSlotOnly()
    {
        var (_, battle, session) = Playing();
        var alien = Alien(battle);
        alien.Controller = BattleController.Human(1);
        using var first = session.Attach(PlayerId.Local);
        using var second = session.Attach(new PlayerId(1));
        Assert.Equal(new BattleViewer(BattleFaction.Player, 0), first.Battle!.Viewer);
        Assert.Equal(new BattleViewer(BattleFaction.Hostile, 1), second.Battle!.Viewer);
        // Each overview is the one its faction sees: the hostile player's lists the alien, the local player's does not until it is spotted.
        battle.SetSpotted(alien, BattleFaction.Player, false);
        Assert.Contains(alien.Id, second.Battle.QueryBattle()!.Units.Select(static unit => unit.Id));
        Assert.DoesNotContain(alien.Id, first.Battle.QueryBattle()!.Units.Select(static unit => unit.Id));
        Assert.DoesNotContain(FirstVehicle, second.Battle.QueryBattle()!.Units.Where(static unit => unit.Faction == BattleFaction.Player).Select(static unit => unit.Id));
        Assert.NotNull(first.Battle.QuerySelection());
        Assert.Null(first.Battle.QueryUnitInfo(alien.Id));
    }

    [Fact]
    public void TheRevisionAloneIsTheOverviewsAndTheClientReadsTheBattleAgainOnlyWhenItMoved()
    {
        var (campaign, battle, session) = Playing();
        using var player = session.Attach(PlayerId.Local);
        var queries = player.Battle!;
        Assert.Equal(queries.QueryBattle()!.Revision, queries.QueryBattleRevision());
        Assert.Equal(battle.Revision, campaign.GetQuery<IBattleQuery>()!.QueryBattleRevision());
        var model = new BattleViewModel(player, queries);
        Assert.True(model.Refresh());
        var shown = model.Overview;
        Assert.False(model.Refresh());
        Assert.Same(shown, model.Overview);
        battle.MarkChanged();
        Assert.True(model.Refresh());
        Assert.Equal(battle.Revision, model.Overview!.Revision);
        using var stranger = session.Attach(new PlayerId(5));
        Assert.Null(stranger.Battle!.QueryBattleRevision());
    }

    /// <summary>The revision is answered for whom <see cref="BattleUnitControllers.ViewerOf"/> has a viewer, without the list that it makes: a unit under another side's mind control counts for the player who gets it back.</summary>
    [Fact]
    public void TheRevisionIsToldToAPlayerWithAUnitOfItsOwnOrOneThatAnotherSideHolds()
    {
        var (_, battle, session) = Playing();
        using var second = session.Attach(new PlayerId(1));
        var unit = battle.UnitById(FirstVehicle)!;
        var controller = unit.Controller;
        Check(false);
        unit.Controller = BattleController.Human(1);
        Check(true);
        // The aliens hold it, for the AI.
        (unit.Faction, unit.Controller, unit.HomeController) = (BattleFaction.Hostile, BattleController.Ai, BattleController.Human(1));
        Check(true);
        unit.HomeController = controller;
        Check(false);
        (unit.Faction, unit.Controller, unit.HomeController) = (BattleFaction.Player, BattleController.Human(1), null);
        Check(true);

        void Check(bool told) => Assert.Equal((told, told), (second.Battle!.QueryBattleRevision() is not null, second.Battle.Viewer is not null));
    }

    /// <summary>The saved selection and undo unit are the first slot's: the client of the second slot never takes up a unit that it cannot command.</summary>
    [Fact]
    public void TheClientOfASecondSlotSelectsOnlyItsOwnUnits()
    {
        var (_, battle, session) = Playing();
        const int secondVehicle = FirstVehicle + 1;
        var own = battle.UnitById(secondVehicle)!;
        own.Controller = BattleController.Human(1);
        using var first = session.Attach(PlayerId.Local);
        using var second = session.Attach(new PlayerId(1));
        var (host, guest) = (new BattleViewModel(first, first.Battle!), new BattleViewModel(second, second.Battle!));
        Assert.True(host.Select(FirstVehicle));
        guest.Refresh();
        Assert.Equal((FirstVehicle, (int?)null), (battle.SelectedUnitId, guest.SelectedUnitId));
        Assert.True(guest.Next());
        Assert.Equal(secondVehicle, guest.SelectedUnitId);
        // The rules' own choice at the first turn is another slot's unit: the client keeps its own.
        guest.FollowSelection(FirstVehicle);
        Assert.Equal(secondVehicle, guest.SelectedUnitId);
        // Its only unit skipped, it has none, and the button that follows is not sent for the other player's.
        Assert.True(guest.Skip());
        Assert.Null(guest.SelectedUnitId);
        own.DontReselect = false;
        battle.MarkChanged();
        Assert.True(guest.Next());
        Assert.Equal(secondVehicle, guest.SelectedUnitId);
        // What the first player skipped is that player's to take back.
        Assert.True(host.Skip());
        Assert.Equal(FirstVehicle, battle.UndoUnitId);
        Assert.Equal((true, false), (host.CanReselect, guest.CanReselect));
        Assert.Contains(BattleActionKind.ReselectSkippedUnit, host.Actions!.Actions);
        Assert.DoesNotContain(BattleActionKind.ReselectSkippedUnit, guest.Actions!.Actions);
        // A saved unit of the second slot (the first turn can choose one) is told to that slot alone.
        battle.SelectedUnitId = secondVehicle;
        Assert.Equal(((int?)null, (int?)secondVehicle), (first.Battle!.QuerySelection()!.SelectedUnitId, second.Battle!.QuerySelection()!.SelectedUnitId));
    }

    [Fact]
    public void APlayerWithNoSlotGetsNothingAndTheSessionsRefusal()
    {
        var (_, _, session) = Playing();
        using var stranger = session.Attach(new PlayerId(5));
        Assert.Null(stranger.Battle!.Viewer);
        Assert.Null(stranger.Battle.QueryBattle());
        Assert.Null(stranger.Battle.QuerySelection());
        Assert.Null(stranger.Battle.QueryLevel(0));
        Assert.Null(stranger.Battle.QueryInventory(FirstVehicle));
        Assert.Equal(BattleInventoryReasons.UnitUnavailable.Code, stranger.Battle.CheckInventoryMove(FirstVehicle, 1, "STR_BELT", 0, 0));
        Assert.Equal(SessionReasons.PlayerHasNoSlot, stranger.Battle.Refusal!.Code);
    }

    [Fact]
    public void AHostileUnitOwnedByASecondSlotIsCommandedByItAndRefusedToTheFirst()
    {
        var (_, battle, session) = Playing();
        var alien = Alien(battle);
        alien.Controller = BattleController.Human(1);
        using var first = session.Attach(PlayerId.Local);
        using var second = session.Attach(new PlayerId(1));
        Assert.Equal(new PlayerId(1), session.Controllers!.ControllerOf(alien.Id));
        Assert.Equal(PlayerId.Local, session.Controllers.ControllerOf(FirstVehicle));
        var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(first.Execute(new SelectUnit(alien.Id)).Events));
        Assert.Equal(SessionReasons.UnitNotControlled, refused.Code);
        // The second player's command passes the session (the rules may still answer for the battle's side on turn).
        Assert.DoesNotContain(second.Execute(new SelectUnit(alien.Id)).Events.OfType<CampaignActionBlocked>(),
            static blocked => blocked.Code.StartsWith("session.", StringComparison.Ordinal));
        var own = Assert.IsType<CampaignActionBlocked>(Assert.Single(second.Execute(new SelectUnit(FirstVehicle)).Events));
        Assert.Equal(SessionReasons.UnitNotControlled, own.Code);
    }

    [Fact]
    public void AnAiUnitBelongsToNobodyAndACommandForItIsRefusedAsNoUnitToCommand()
    {
        var (_, battle, session) = Playing();
        var alien = Alien(battle);
        Assert.Null(session.Controllers!.ControllerOf(alien.Id));
        using var local = session.Attach(PlayerId.Local);
        var refused = Assert.IsType<CampaignActionBlocked>(Assert.Single(local.Execute(new SelectUnit(alien.Id)).Events));
        Assert.Equal(SessionReasons.UnitUnknown, refused.Code);
        Assert.DoesNotContain("does not exist", refused.Reason);
    }

    [Fact]
    public void AHandleOfAnUnwiredSessionHasNoBattleQueries()
    {
        var (campaign, _, _) = Playing();
        using var bare = new CampaignSession(campaign, campaign).Attach(PlayerId.Local);
        Assert.Null(bare.Battle);
        Assert.Null(bare.GetQuery<IBattleHostQueries>());
        Assert.Null(Oxce.Engine.CampaignUiSession.ForCampaign(campaign, bare, bare).Battle);
    }

    [Fact]
    public void AClientBuiltFromTheHandleReadsTheTypedQueriesAndItsOwnBattleThroughIt()
    {
        var (_, _, session) = Playing();
        using var local = session.Attach(PlayerId.Local);
        Assert.Same(local.Battle, Oxce.Engine.CampaignUiSession.ForCampaign(local, local, local).Battle);
        Assert.Equal(BattlePhase.InProgress, local.Battle!.QueryBattle()!.Phase);
        Assert.NotNull(local.GetQuery<ICampaignWorldQuery>());
        Assert.NotNull(local.GetQuery<ICampaignReadinessQuery>());
        Assert.NotNull(local.GetQuery<ICampaignResearchProductionQuery>());
    }

    [Fact]
    public void AHandleHandsOutNoCampaignNoCommandTargetAndNoQueryThatTakesAViewer()
    {
        var (campaign, _, session) = Playing();
        using var local = session.Attach(PlayerId.Local);
        Assert.Null(local.GetQuery<CampaignState>());
        Assert.Null(local.GetQuery<ICampaignCommandTarget>());
        Assert.Null(local.GetQuery<IActorCommandTarget>());
        Assert.Null(local.GetQuery<IBattleHostQueries>());
        Assert.Null(local.GetQuery<IBattleControllerQuery>());
        Assert.Null(local.GetQuery<IBattleEventAudience>());
        Assert.Null(local.GetQuery<IBattleQuery>());
        Assert.Null(local.GetQuery<IBattleViewQuery>());
        Assert.Null(local.GetQuery<IBattleInventoryQuery>());
        Assert.Null(local.GetQuery<IBattleBriefingQuery>());
        // The campaign's own published queries are adapters, never the campaign.
        var provider = (ICampaignQueryProvider)campaign;
        Assert.Null(provider.GetQuery<CampaignState>());
        Assert.IsNotType<CampaignState>(provider.GetQuery<ICampaignReadinessQuery>());
        Assert.IsNotType<CampaignState>(provider.GetQuery<ICampaignResearchProductionQuery>());
        Assert.IsNotAssignableFrom<ICampaignCommandTarget>(local.GetQuery<ICampaignReadinessQuery>());
    }

    private sealed class Table(params BattleUnitController[] units) : IBattleControllerQuery
    {
        public List<BattleUnitController> Units { get; } = [.. units];

        public IReadOnlyList<BattleUnitController> QueryControllers() => Units.ToArray();

        public bool AnyController(Func<int, bool> isPlayers) => Units.Any(unit => isPlayers(unit.ControllerSlot) || unit.Home is { } home && isPlayers(home.Slot));
    }

    [Fact]
    public void TheViewerIsTheMajorityFactionOfThePlayersUnits()
    {
        var table = new Table(new(1, BattleFaction.Player, 0), new(2, BattleFaction.Hostile, 0), new(3, BattleFaction.Hostile, 0), new(4, BattleFaction.Player, -1));
        var controllers = new BattleUnitControllers(table);
        Assert.Equal(new BattleViewer(BattleFaction.Hostile, 0), controllers.ViewerOf(new PlayerId(0)));
        Assert.Null(controllers.ViewerOf(new PlayerId(1)));
    }

    [Fact]
    public void ATieInTheFactionsGivesTheLowestFaction()
    {
        var controllers = new BattleUnitControllers(new Table(new(1, BattleFaction.Hostile, 0), new(2, BattleFaction.Player, 0)));
        Assert.Equal(new BattleViewer(BattleFaction.Player, 0), controllers.ViewerOf(new PlayerId(0)));
    }

    [Fact]
    public void APlayerWithTwoSlotsViewsFromItsLowestSlotInTheViewingFactionAndTheMapIsUsed()
    {
        var table = new Table(new(1, BattleFaction.Player, 3), new(2, BattleFaction.Player, 2), new(3, BattleFaction.Hostile, 1));
        var controllers = new BattleUnitControllers(table, static slot => new PlayerId(slot / 2));
        // Slots 2 and 3 are player 1, slot 1 is player 0.
        Assert.Equal(new BattleViewer(BattleFaction.Player, 2), controllers.ViewerOf(new PlayerId(1)));
        Assert.Equal(new BattleViewer(BattleFaction.Hostile, 1), controllers.ViewerOf(new PlayerId(0)));
        Assert.Equal(new PlayerId(1), controllers.ControllerOf(1));
        Assert.Null(controllers.ViewerOf(new PlayerId(2)));
    }

    [Fact]
    public void TheViewerIsReadAgainAfterAnOwnershipChange()
    {
        var table = new Table(new(1, BattleFaction.Player, 0), new(2, BattleFaction.Player, 0), new(3, BattleFaction.Hostile, -1));
        var controllers = new BattleUnitControllers(table);
        Assert.Equal(new BattleViewer(BattleFaction.Player, 0), controllers.ViewerOf(PlayerId.Local));
        // Two units go over to the hostile side: the majority moves.
        table.Units[0] = new(1, BattleFaction.Hostile, 0);
        table.Units[1] = new(2, BattleFaction.Hostile, 0);
        Assert.Equal(new BattleViewer(BattleFaction.Hostile, 0), controllers.ViewerOf(PlayerId.Local));
        table.Units.Clear();
        Assert.Null(controllers.ViewerOf(PlayerId.Local));
    }

    /// <summary>A held unit is its holder's to command, and still counts for the side that it goes back to.</summary>
    [Fact]
    public void AHeldUnitKeepsItsOwnPlayersViewAndIsCommandedByItsHolderAlone()
    {
        var (xcom, aliens) = (new PlayerId(0), new PlayerId(1));
        // The only soldier in the hands of the AI's aliens, or of a player's.
        var controllers = new BattleUnitControllers(new Table(new BattleUnitController(1, BattleFaction.Hostile, -1) { Home = (BattleFaction.Player, 0) }));
        Assert.Equal((new BattleViewer(BattleFaction.Player, 0), (PlayerId?)null), (controllers.ViewerOf(xcom), controllers.ControllerOf(1)));
        Assert.Null(controllers.ViewerOf(aliens));
        controllers = new(new Table(new BattleUnitController(1, BattleFaction.Hostile, 1) { Home = (BattleFaction.Player, 0) }, new(2, BattleFaction.Hostile, 1)));
        Assert.Equal((new BattleViewer(BattleFaction.Player, 0), new BattleViewer(BattleFaction.Hostile, 1), aliens), (controllers.ViewerOf(xcom), controllers.ViewerOf(aliens), controllers.ControllerOf(1)));
        // A second player's only alien in X-COM's, which two of the AI's that X-COM holds do not move to another side.
        controllers = new(new Table(new(1, BattleFaction.Player, 0), new BattleUnitController(2, BattleFaction.Player, 0) { Home = (BattleFaction.Hostile, 1) },
            new BattleUnitController(3, BattleFaction.Player, 0) { Home = (BattleFaction.Hostile, -1) }, new BattleUnitController(4, BattleFaction.Player, 0) { Home = (BattleFaction.Hostile, -1) }));
        Assert.Equal((new BattleViewer(BattleFaction.Player, 0), new BattleViewer(BattleFaction.Hostile, 1), xcom), (controllers.ViewerOf(xcom), controllers.ViewerOf(aliens), controllers.ControllerOf(2)));
        // One player with both sides counts it once, at home.
        controllers = new(new Table(new BattleUnitController(1, BattleFaction.Hostile, 1) { Home = (BattleFaction.Player, 0) }), static _ => new PlayerId(0));
        Assert.Equal(new BattleViewer(BattleFaction.Player, 0), controllers.ViewerOf(xcom));
    }

    [Fact]
    public void TheSessionPassesItsSlotMapToTheViewerAndARewireReachesEarlierHandles()
    {
        var (campaign, _, session) = Playing();
        using var local = session.Attach(PlayerId.Local);
        using var mapped = session.Attach(new PlayerId(10));
        Assert.Equal(new BattleViewer(BattleFaction.Player, 0), local.Battle!.Viewer);
        Assert.Null(mapped.Battle!.Viewer);
        session.UseCampaign(campaign, static slot => new PlayerId(slot + 10));
        Assert.Null(local.Battle!.Viewer);
        Assert.Equal(new BattleViewer(BattleFaction.Player, 0), mapped.Battle!.Viewer);
        Assert.Equal(new PlayerId(10), session.Controllers!.ControllerOf(FirstVehicle));
    }

    [Fact]
    public void RewiringWithoutABattleCapabilityKeepsTheOwnershipACallerSet()
    {
        var (campaign, _, session) = Playing();
        var own = new BattleUnitControllers(new Table());
        session.Controllers = own;
        session.UseCampaign(new NoBattle(campaign));
        Assert.Same(own, session.Controllers);
    }

    private sealed class NoBattle(ICampaignQueryProvider inner) : ICampaignQueryProvider
    {
        public TQuery? GetQuery<TQuery>() where TQuery : class => typeof(IBattleControllerQuery).IsAssignableFrom(typeof(TQuery)) ? null : inner.GetQuery<TQuery>();
    }

    [Fact]
    public void ThePlayersRefusalIsNullWithNoBattleAndForAPlayerWithAViewer()
    {
        var (unstarted, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0)]);
        var empty = new CampaignSession(unstarted, unstarted, static () => TimeSpan.Zero);
        empty.UseCampaign(unstarted);
        using var noBattle = empty.Attach(PlayerId.Local);
        Assert.Null(noBattle.Battle!.Viewer);
        Assert.Null(noBattle.Battle.Refusal);
        var (_, _, session) = Playing();
        using var local = session.Attach(PlayerId.Local);
        Assert.Null(local.Battle!.Refusal);
    }

    [Fact]
    public void TheBriefingIsAnsweredOnlyToAPlayerWithASlot()
    {
        var (campaign, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0)]);
        Started(campaign);
        var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        session.UseCampaign(campaign);
        using var local = session.Attach(PlayerId.Local);
        using var stranger = session.Attach(new PlayerId(5));
        Assert.Null(stranger.Battle!.QueryBriefing());
        Assert.NotNull(local.Battle!.QueryBriefing());
    }

    [Fact]
    public void TheEngineAssemblyHoldsNoCampaignState()
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        var offenders = typeof(Oxce.Engine.CampaignUiSession).Assembly.GetTypes().SelectMany(type => type.GetMembers(all).Select(member => (type, member)))
            .Where(entry => MemberTypes(entry.member).Any(static type => Mentions(type, typeof(CampaignState)))).Select(static entry => entry.type.Name + "." + entry.member.Name).ToArray();
        Assert.Empty(offenders);
    }

    /// <summary>Whether <paramref name="type"/> is, or wraps (array element, generic argument), <paramref name="target"/>.</summary>
    private static bool Mentions(Type type, Type target) => type == target ||
        (type.HasElementType && type.GetElementType() is { } element && Mentions(element, target)) ||
        (type.IsGenericType && type.GetGenericArguments().Any(argument => Mentions(argument, target)));

    private static IEnumerable<Type> MemberTypes(System.Reflection.MemberInfo member) => member switch
    {
        System.Reflection.FieldInfo field => [field.FieldType],
        System.Reflection.PropertyInfo property => [property.PropertyType],
        System.Reflection.MethodBase method => method.GetParameters().Select(static parameter => parameter.ParameterType).Concat(method is System.Reflection.MethodInfo info ? [info.ReturnType] : []),
        _ => [],
    };
}
