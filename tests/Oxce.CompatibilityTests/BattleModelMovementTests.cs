using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleModelSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleWalkTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The movement of the battlescape client's view model (Phase 7 branch 4 S10). The queries (the previewed path with its time unit and energy markers and the
/// reachable tiles, <c>Pathfinding::refreshPath</c> and <c>findReachable</c>) and the commands of the tile click, the right click,
/// the kneel, up and down keys and the visible-unit buttons, on the walking arena of <see cref="BattleWalkTests"/>.
/// </summary>
public sealed class BattleModelMovementTests
{
    /// <summary>A change the rules announce by their revision (a selection of the unit already selected), so the client reads again.</summary>
    private static void Changed(Arena arena) => Assert.DoesNotContain(arena.Campaign.Execute(new SelectUnit(arena.Soldier.Id)).Events, static @event => @event is CampaignActionBlocked);

    private static IBattleViewQuery Queries(Arena arena) => arena.Campaign.GetQuery<IBattleViewQuery>()!;

    // ---- the path and reachable queries ----

    [Fact]
    public void ThePathQueryMarksEachStepWithTheTimeUnitsAndEnergyTheUnitWouldHaveLeft()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        var view = Queries(arena).QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10))!;
        Assert.Equal((3, 12, 6, ""), (view.Steps.Count, view.TimeUnitsCost, view.EnergyCost, view.NoPathReason));
        Assert.Equal([At(11, 10), At(12, 10), At(13, 10)], view.Steps.Select(static step => step.Position));
        Assert.Equal([soldier.TimeUnits - 4, soldier.TimeUnits - 8, soldier.TimeUnits - 12], view.Steps.Select(static step => step.TimeUnitsLeft));
        Assert.Equal([soldier.Energy - 2, soldier.Energy - 4, soldier.Energy - 6], view.Steps.Select(static step => step.EnergyLeft));
        Assert.All(view.Steps, static step => Assert.Equal(BattlePathMarker.Affordable, step.Marker));
        Assert.All(view.Steps, static step => Assert.Equal(2, step.Direction));
        // The query changes nothing: the walk it previewed takes exactly that path.
        var walked = Events(arena.Campaign.Execute(new WalkUnit(soldier.Id, At(13, 10))));
        Assert.Equal(view.TimeUnitsCost, End(walked).TimeUnitsSpent);
    }

    [Fact]
    public void AStepTheUnitCannotPayIsRedAndTheTimeUnitsLeftStopAtZero()
    {
        var arena = Make();
        arena.Soldier.TimeUnits = 6;
        var view = Queries(arena).QueryPath(BattleViewer.LocalPlayer, arena.Soldier.Id, At(13, 10))!;
        // The first step can be paid, but kneeling is reserved for (4 time units) and the step leaves only 2: yellow, as the reference's justChecking reserve.
        Assert.Equal([BattlePathMarker.ReservedTimeUnits, BattlePathMarker.Unaffordable, BattlePathMarker.Unaffordable], view.Steps.Select(static step => step.Marker));
        Assert.Equal([2, 0, 0], view.Steps.Select(static step => step.TimeUnitsLeft));
        Assert.Equal(12, view.TimeUnitsCost);
        arena.Soldier.TimeUnits = 100;
        arena.Soldier.Energy = 3;
        var tired = Queries(arena).QueryPath(BattleViewer.LocalPlayer, arena.Soldier.Id, At(13, 10))!;
        Assert.Equal([BattlePathMarker.Affordable, BattlePathMarker.Unaffordable, BattlePathMarker.Unaffordable], tired.Steps.Select(static step => step.Marker));
        Assert.Equal([1, 0, 0], tired.Steps.Select(static step => step.EnergyLeft));
    }

    [Fact]
    public void AStepThatKeepsTheUnitFromItsReservedTimeUnitsIsYellowAndWithoutAReserveTheAutoShotIsChecked()
    {
        foreach (var reserved in new[] { BattleActionType.None, BattleActionType.SnapShot })
        {
            var arena = Make();
            arena.Stand(arena.Alien, 12, 4, 6);
            arena.See();
            arena.Battle.KneelReserved = false;
            arena.Battle.TimeUnitsReserved = (int)reserved;
            // The soldier's gun has no auto shot, so the reserve falls back to its snap shot (20 percent of 60: 12). With 40 time units, eight steps of 4 leave 8, below it.
            arena.Soldier.TimeUnits = 40;
            var view = Queries(arena).QueryPath(BattleViewer.LocalPlayer, arena.Soldier.Id, At(18, 10))!;
            Assert.Equal(8, view.Steps.Count);
            Assert.Equal(BattlePathMarker.Affordable, view.Steps[6].Marker);
            Assert.Equal(BattlePathMarker.ReservedTimeUnits, view.Steps[7].Marker);
            Assert.Equal(40 - 32, view.Steps[7].TimeUnitsLeft);
        }
        // Nothing to reserve for: no weapon, so no step is yellow.
        var unarmed = Make();
        unarmed.Stand(unarmed.Alien, 12, 4, 6);
        unarmed.See();
        unarmed.Battle.KneelReserved = false;
        Assert.All(Queries(unarmed).QueryPath(BattleViewer.LocalPlayer, unarmed.Soldier.Id, At(18, 10))!.Steps, static step => Assert.Equal(BattlePathMarker.Affordable, step.Marker));
    }

    [Fact]
    public void TheKneelingUpAndTheTurnBeforeTheFirstStepArePartOfThePreviewedCost()
    {
        var kneeling = Make();
        kneeling.Soldier.Kneel(true);
        var stands = Queries(kneeling).QueryPath(BattleViewer.LocalPlayer, kneeling.Soldier.Id, At(11, 10))!;
        Assert.Equal(BattleUnit.KneelUpCost + 4, stands.TimeUnitsCost);
        Assert.Equal(kneeling.Soldier.TimeUnits - BattleUnit.KneelUpCost - 4, stands.Steps[0].TimeUnitsLeft);
        var turning = Make(suitExtra: "    turnCost: 2\n    turnBeforeFirstStep: true\n");
        var south = Queries(turning).QueryPath(BattleViewer.LocalPlayer, turning.Soldier.Id, At(12, 12))!;
        // One eighth from east to south east at 2, then two diagonal steps of 6.
        Assert.Equal(2 + 12, south.TimeUnitsCost);
        Assert.Equal(turning.Soldier.TimeUnits - 2 - 6, south.Steps[0].TimeUnitsLeft);
        var free = Make(suitExtra: "    turnCost: 2\n");
        Assert.Equal(12, Queries(free).QueryPath(BattleViewer.LocalPlayer, free.Soldier.Id, At(12, 12))!.TimeUnitsCost);
    }

    [Fact]
    public void ThePathQueryIsScopedToTheViewersUnitOnTurnAndToTilesTheViewerHasDiscovered()
    {
        var arena = Make();
        var query = Queries(arena);
        var soldier = arena.Soldier;
        // The viewer's side, its own unit, a tile on the map that it has discovered.
        Assert.Null(query.QueryPath(new BattleViewer(BattleFaction.Hostile), soldier.Id, At(13, 10)));
        Assert.Null(query.QueryPath(BattleViewer.LocalPlayer, arena.Alien.Id, At(13, 10)));
        Assert.Null(query.QueryPath(BattleViewer.LocalPlayer, 9999, At(13, 10)));
        Assert.Null(query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(-1, 10)));
        Assert.Null(query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10, 9)));
        // Of a route over tiles the viewer has not discovered it is told the steps before the first of them, what those cost, and where it goes on: not how long or dear the rest is.
        var whole = query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10))!;
        Assert.Equal((3, null), (whole.Steps.Count, whole.GoesOn));
        foreach (var unknown in new[] { 13, 12, 11 })
        {
            arena.Map.SetDiscovered(arena.Tile(unknown, 10), BattleTilePart.Floor, false, BattleFaction.Player);
            var part = query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10))!;
            var known = unknown - 11;
            Assert.Equal(whole.Steps.Take(known), part.Steps);
            Assert.Equal((At(13, 10), 4 * known, 2 * known, "", 2), (part.Target, part.TimeUnitsCost, part.EnergyCost, part.NoPathReason, part.GoesOn));
        }
        for (var x = 11; x <= 13; x++) arena.Map.SetDiscovered(arena.Tile(x, 10), BattleTilePart.Floor, true, BattleFaction.Player);
        Assert.Null(query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10))!.GoesOn);
        // Not X-COM's turn: nothing to preview.
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.Null(query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10)));
    }

    /// <summary>What a step of a large unit costs follows from all the tiles it stands on.</summary>
    [Fact]
    public void ThePathOfALargeUnitIsToldWhileAllItsTilesAreKnown()
    {
        var arena = Make();
        arena.Soldier.ArmorSize = 2;
        for (var tile = 0; tile < arena.Map.TileCount; tile++) arena.Map.SetDiscovered(tile, BattleTilePart.Floor, true, BattleFaction.Player);
        arena.Map.SetDiscovered(arena.Tile(13, 11), BattleTilePart.Floor, false, BattleFaction.Player);
        var path = Queries(arena).QueryPath(BattleViewer.LocalPlayer, arena.Soldier.Id, At(10, 13))!;
        Assert.Equal((3, null), (path.Steps.Count, path.GoesOn));
        path = Queries(arena).QueryPath(BattleViewer.LocalPlayer, arena.Soldier.Id, At(13, 10))!;
        Assert.Equal((At(11, 10), 2), (Assert.Single(path.Steps).Position, path.GoesOn));
    }

    [Fact]
    public void ThePreviewAndTheReachBehindTheQueriesAnswerWhatTheViewerDoesNotKnowAndTheQueriesDoNot()
    {
        // The reference oracle (S19b) compares the unfiltered preview and reach: the queries are those with the viewer's knowledge applied.
        var arena = Make();
        var query = Queries(arena);
        var soldier = arena.Soldier;
        var known = query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10))!;
        var onTheWay = arena.Tile(12, 10);
        arena.Map.SetDiscovered(onTheWay, BattleTilePart.Floor, false, BattleFaction.Player);
        Assert.Equal(known.Steps.Take(1), query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(13, 10))!.Steps);
        Assert.DoesNotContain(At(12, 10), query.QueryReachable(BattleViewer.LocalPlayer, soldier.Id)!.Tiles);
        var preview = arena.Battle.PathPreview(soldier, At(13, 10), BattleMoveType.Normal);
        Assert.Equal(known.Steps, preview.Steps);
        Assert.Equal((known.TimeUnitsCost, known.EnergyCost, known.NoPathReason), (preview.TimeUnitsCost, preview.EnergyCost, preview.NoPathReason));
        var reach = arena.Battle.ReachableOf(soldier)!;
        Assert.Contains(At(12, 10), reach.Nodes.Select(static node => node.Position));
        Assert.True(reach.Nodes.Count > query.QueryReachable(BattleViewer.LocalPlayer, soldier.Id)!.Tiles.Count);
        Assert.Empty(query.QueryReachable(BattleViewer.LocalPlayer, soldier.Id)!.Tiles.Except(reach.Nodes.Select(static node => node.Position)));
        Assert.Equal(0, reach.Nodes[0].Cost.Time);
        var still = Make(suitExtra: "    allowsMoving: false\n");
        Assert.Null(still.Battle.ReachableOf(still.Soldier));
    }

    [Fact]
    public void ANoPathViewNamesItsReasonAndAnArmorThatCannotMoveHasNone()
    {
        var arena = Make();
        var query = Queries(arena);
        var soldier = arena.Soldier;
        // The soldier's own tile is no walk.
        Assert.Equal(("battle.walk-no-path", 0), (query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(10, 10))!.NoPathReason, query.QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(10, 10))!.Steps.Count));
        var refused = Make(suitExtra: "    allowsRunning: false\n");
        // An armor that does not run walks: 4 per step.
        var walking = Queries(refused).QueryPath(BattleViewer.LocalPlayer, refused.Soldier.Id, At(13, 10), BattleMoveType.Run)!;
        Assert.Equal((BattleMoveType.Normal, 3, 12), (walking.Move, walking.Steps.Count, walking.TimeUnitsCost));
        Assert.Equal("battle.walk-move-not-allowed", Queries(refused).QueryPath(BattleViewer.LocalPlayer, refused.Soldier.Id, At(13, 10), (BattleMoveType)5)!.NoPathReason);
        var runner = Make(suitExtra: "    allowsRunning: true\n");
        var running = Queries(runner).QueryPath(BattleViewer.LocalPlayer, runner.Soldier.Id, At(13, 10), BattleMoveType.Run)!;
        // A run costs three quarters of the time units: 3 per step.
        Assert.Equal((3, 9), (running.Steps.Count, running.TimeUnitsCost));
        var still = Make(suitExtra: "    allowsMoving: false\n");
        Assert.Equal("battle.walk-not-allowed", Queries(still).QueryPath(BattleViewer.LocalPlayer, still.Soldier.Id, At(13, 10))!.NoPathReason);
        Assert.Null(Queries(still).QueryReachable(BattleViewer.LocalPlayer, still.Soldier.Id));
    }

    [Fact]
    public void AStrafeStepIsPreviewedWithTheExtraTimeUnitItsWalkPays()
    {
        // refreshPath prices the steps on the pathfinder that calculated the path, so the one-step strafe's extra time unit shows: the
        // soldier faces east and strafes south-east, a diagonal step of 6 and 1 for strafing.
        var arena = Make(suitExtra: "    allowsStrafing: true\n");
        var soldier = arena.Soldier;
        var view = Queries(arena).QueryPath(BattleViewer.LocalPlayer, soldier.Id, At(11, 11), BattleMoveType.Strafe)!;
        Assert.Equal((1, 7), (view.Steps.Count, view.TimeUnitsCost));
        var walked = Events(arena.Campaign.Execute(new WalkUnit(soldier.Id, At(11, 11), BattleMoveType.Strafe)));
        Assert.Equal(view.TimeUnitsCost, End(walked).TimeUnitsSpent);
    }

    [Fact]
    public void TheReachableTilesAreThoseWithinTheTimeUnitsAndEnergyAndTheViewerHasDiscovered()
    {
        var arena = Make();
        var soldier = arena.Soldier;
        soldier.TimeUnits = 8;
        var reachable = Queries(arena).QueryReachable(BattleViewer.LocalPlayer, soldier.Id)!;
        Assert.Equal(At(10, 10), reachable.Tiles[0]);
        Assert.Contains(At(12, 10), reachable.Tiles);
        Assert.DoesNotContain(At(13, 10), reachable.Tiles);
        // A diagonal step costs 6: one diagonal and no more.
        Assert.Contains(At(11, 11), reachable.Tiles);
        Assert.DoesNotContain(At(12, 12), reachable.Tiles);
        Assert.All(reachable.Tiles, tile => Assert.True(arena.Map.IsDiscovered(arena.Tile(tile.X, tile.Y, tile.Z), BattleTilePart.Floor, BattleFaction.Player)));
        // A tile the viewer has not discovered is left out, and so is everything for another side's viewer.
        arena.Map.SetDiscovered(arena.Tile(11, 10), BattleTilePart.Floor, false, BattleFaction.Player);
        Assert.DoesNotContain(At(11, 10), Queries(arena).QueryReachable(BattleViewer.LocalPlayer, soldier.Id)!.Tiles);
        Assert.Null(Queries(arena).QueryReachable(new BattleViewer(BattleFaction.Hostile), soldier.Id));
        Assert.Null(Queries(arena).QueryReachable(BattleViewer.LocalPlayer, arena.Alien.Id));
    }

    [Fact]
    public void TheLegalActionsListTurnKneelWalkAndUpAndDownWhereTheRulesWouldStartThem()
    {
        var arena = Make();
        var actions = Queries(arena).QueryLegalActions(BattleViewer.LocalPlayer, arena.Soldier.Id)!.Actions;
        Assert.Contains(BattleActionKind.Turn, actions);
        Assert.Contains(BattleActionKind.Kneel, actions);
        Assert.Contains(BattleActionKind.Walk, actions);
        // A walker with no ladder cannot go up, and there is no level below the ground.
        Assert.DoesNotContain(BattleActionKind.MoveUp, actions);
        Assert.DoesNotContain(BattleActionKind.MoveDown, actions);

        var flier = Make(flying: true);
        var flying = Queries(flier).QueryLegalActions(BattleViewer.LocalPlayer, flier.Soldier.Id)!.Actions;
        Assert.Contains(BattleActionKind.MoveUp, flying);
        Assert.DoesNotContain(BattleActionKind.MoveDown, flying);
        Events(flier.Campaign.Execute(new MoveUnitUpDown(flier.Soldier.Id, true)));
        var hovering = Queries(flier).QueryLegalActions(BattleViewer.LocalPlayer, flier.Soldier.Id)!.Actions;
        Assert.Contains(BattleActionKind.MoveDown, hovering);
        Assert.DoesNotContain(BattleActionKind.Kneel, hovering);

        var forbidden = Make(suitExtra: "    allowsKneeling: false\n    allowsMoving: false\n");
        var none = Queries(forbidden).QueryLegalActions(BattleViewer.LocalPlayer, forbidden.Soldier.Id)!.Actions;
        Assert.DoesNotContain(BattleActionKind.Kneel, none);
        Assert.DoesNotContain(BattleActionKind.Walk, none);
        Assert.Contains(BattleActionKind.Turn, none);
        // btnUnitUpClick looks at validateUpDown alone: an armor that does not move still lists up for a flier, and its kneeled soldier stands up on the command.
        var still = Make(flying: true, suitExtra: "    allowsMoving: false\n");
        still.Soldier.Kneeled = true;
        Assert.Contains(BattleActionKind.MoveUp, Queries(still).QueryLegalActions(BattleViewer.LocalPlayer, still.Soldier.Id)!.Actions);
        Assert.DoesNotContain(BattleActionKind.MoveDown, Queries(still).QueryLegalActions(BattleViewer.LocalPlayer, still.Soldier.Id)!.Actions);
        Events(still.Campaign.Execute(new MoveUnitUpDown(still.Soldier.Id, true)));
        Assert.False(still.Soldier.Kneeled);
        // Another side's turn lists none of them.
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.DoesNotContain(BattleActionKind.Walk, Queries(arena).QueryLegalActions(BattleViewer.LocalPlayer, arena.Soldier.Id)!.Actions);
    }

    [Fact]
    public void TheTilesTheViewerSeesCarryTheirShadeAndOnlyDiscoveredPartsAreListed()
    {
        var arena = Make();
        var level = Queries(arena).QueryLevel(BattleViewer.LocalPlayer, 0)!;
        Assert.NotEmpty(level.Tiles);
        foreach (var tile in level.Tiles)
        {
            Assert.Equal(arena.Battle.Field.TileShade(tile.Position), tile.Shade);
            var index = arena.Tile(tile.Position.X, tile.Position.Y);
            Assert.All(tile.Parts, part => Assert.True(arena.Map.IsDiscovered(index, part.Part, BattleFaction.Player)));
        }
        var hidden = arena.Tile(28, 28);
        arena.Map.SetDiscovered(hidden, BattleTilePart.Floor, false, BattleFaction.Player);
        Assert.DoesNotContain(Queries(arena).QueryLevel(BattleViewer.LocalPlayer, 0)!.Tiles.Where(static tile => tile.Position == At(28, 28)), static tile => tile.Parts.Any(static part => part.Part == BattleTilePart.Floor));
    }

    [Fact]
    public void TheSpotterWithTheMostTimeUnitsLeftIsSelectedAndNoSpotterIsRefused()
    {
        // A battle with several X-COM units: the craft carries two vehicles beside the soldiers.
        var (campaign, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        Started(campaign);
        campaign.Execute(new ConfirmBriefing());
        campaign.Execute(new StartFirstTurn());
        var battle = Battle(campaign);
        var selectable = campaign.GetQuery<IBattleViewQuery>()!.QuerySelection(BattleViewer.LocalPlayer)!.SelectableUnitIds;
        var withTimeUnits = selectable.Select(id => battle.UnitById(id)!).Where(static unit => unit.Stats.TimeUnits > 0).ToArray();
        Assert.True(withTimeUnits.Length >= 2, string.Join(',', selectable.Select(id => battle.UnitById(id)!.Stats.TimeUnits)));
        var (first, second) = (withTimeUnits[0], withTimeUnits[1]);
        var alien = battle.Units.First(static unit => unit.Faction == BattleFaction.Hostile);
        battle.SetSpotted(alien, BattleFaction.Player, true);
        foreach (var unit in battle.Units) unit.ClearVisibleUnits();
        // Only the first unit sees the alien: it is the spotter, whoever asks.
        first.AddToVisibleUnits(alien.Id);
        var chosen = campaign.Execute(new SelectSpotter(second.Id, alien.Id));
        Assert.Equal(new UnitSelected(first.Id, true), Assert.Single(chosen.Events));
        Assert.Equal(first.Id, battle.SelectedUnitId);
        // The second sees it too, with all its time units against a half: it is selected.
        second.AddToVisibleUnits(alien.Id);
        second.TimeUnits = second.Stats.TimeUnits;
        first.TimeUnits = first.Stats.TimeUnits / 2;
        Assert.Equal(new UnitSelected(second.Id, true), Assert.Single(campaign.Execute(new SelectSpotter(first.Id, alien.Id)).Events));
        // A tie keeps the order of the units.
        first.TimeUnits = first.Stats.TimeUnits;
        second.TimeUnits = second.Stats.TimeUnits;
        Assert.Equal(new UnitSelected(first.Id, true), Assert.Single(campaign.Execute(new SelectSpotter(second.Id, alien.Id)).Events));
        // An unknown unit, and a unit nobody sees.
        Assert.Equal("battle.selection-unit-unknown", ((CampaignActionBlocked)campaign.Execute(new SelectSpotter(first.Id, 9999)).Events[0]).Code);
        first.ClearVisibleUnits();
        second.ClearVisibleUnits();
        Assert.Equal("battle.selection-no-spotter", ((CampaignActionBlocked)campaign.Execute(new SelectSpotter(first.Id, alien.Id)).Events[0]).Code);
    }

    // ---- the commands ----

    [Fact]
    public void AWalkTellsItsSteps()
    {
        var arena = Make();
        var model = CampaignModel(arena);
        Assert.True(model.Walk(13, 10, ignoreSpottedEnemies: false));
        Assert.Equal(("", At(13, 10)), (model.Message, arena.Soldier.Position));
        Assert.Equal([At(11, 10), At(12, 10), At(13, 10)], model.LastEvents.OfType<UnitStepped>().Select(static step => step.To));
        var end = Assert.IsType<UnitWalkEnded>(model.LastEvents[^1]);
        Assert.Equal((BattleWalkStop.Arrived, 3, 12, 6), (end.Stop, end.Steps, end.TimeUnitsSpent, end.EnergySpent));
    }

    [Fact]
    public void ShiftWalksPastANewlySeenUnitWhereAPlainClickStopsAtIt()
    {
        foreach (var shift in new[] { false, true })
        {
            var arena = Make();
            arena.Stand(arena.Alien, 14, 8, 6);
            arena.Put(12, 9, 0, BattleTilePart.ObjectPart, Wall);
            arena.See();
            var model = CampaignModel(arena);
            model.Walk(16, 10, ignoreSpottedEnemies: shift);
            var end = Assert.IsType<UnitWalkEnded>(model.LastEvents[^1]);
            Assert.Equal(shift ? BattleWalkStop.Arrived : BattleWalkStop.SpottedUnits, end.Stop);
            Assert.Equal(shift, arena.Soldier.Position == At(16, 10));
        }
    }

    [Fact]
    public void AWalkTheRulesRefuseTellsTheirReasonAndChangesNothing()
    {
        var arena = Make();
        var model = CampaignModel(arena);
        arena.Soldier.TimeUnits = 2;
        var revision = arena.Battle.Revision;
        Assert.False(model.Walk(13, 10, ignoreSpottedEnemies: false));
        Assert.Equal("battle.walk-not-enough-time-units", model.Message);
        Assert.Empty(model.LastEvents);
        Assert.Equal((At(10, 10), revision), (arena.Soldier.Position!.Value, arena.Battle.Revision));
        // The unit's own tile is no walk either.
        Assert.False(model.Walk(10, 10, ignoreSpottedEnemies: false));
        Assert.Equal("battle.walk-no-path", model.Message);
    }

    [Fact]
    public void ATurnGoesTowardsTheTileAndOpensTheDoorTheUnitFaces()
    {
        var arena = Make();
        var model = CampaignModel(arena);
        Assert.True(model.Turn(10, 12));
        Assert.Equal(4, arena.Soldier.Direction);
        var turned = Assert.IsType<UnitTurned>(Assert.Single(Actions(model.LastEvents)));
        Assert.Equal((4, BattleTurnStop.Arrived), (turned.Direction, turned.Stop));
        // Facing east at a swinging door: the right click towards it opens it instead of turning.
        var doored = Make();
        doored.Put(11, 10, 0, BattleTilePart.WestWall, SwingDoorCost);
        doored.See();
        var doorModel = CampaignModel(doored);
        Assert.True(doorModel.Turn(12, 10));
        var opened = Assert.IsType<UnitTurned>(Assert.Single(Actions(doorModel.LastEvents)));
        Assert.Equal((BattleTurnStop.NoTurn, BattleDoorResult.Opened), (opened.Stop, opened.Door));
        Assert.Equal(OpenDoorPart, doored.Map.Part(doored.Tile(11, 10), BattleTilePart.NorthWall).Id);
        // Without time units a turn to where the unit looks is none, and another is refused.
        arena.Soldier.TimeUnits = 0;
        Assert.True(model.Turn(10, 12));
        Assert.Equal(BattleTurnStop.NoTurn, Assert.Single(model.LastEvents.OfType<UnitTurned>()).Stop);
        Assert.False(model.Turn(5, 5));
        Assert.Equal("battle.turn-not-enough-time-units", model.Message);
    }

    [Fact]
    public void KneelingAndStandingUpHaveTheirCostAndAnArmorThatCannotIsRefused()
    {
        var arena = Make();
        var model = CampaignModel(arena);
        var units = arena.Soldier.TimeUnits;
        Assert.True(model.Kneel());
        Assert.Equal((true, units - 4, true), (arena.Soldier.Kneeled, arena.Soldier.TimeUnits, model.SelectedUnit!.Kneeled));
        Assert.True(model.Kneel());
        Assert.Equal((false, units - 12, false), (arena.Soldier.Kneeled, arena.Soldier.TimeUnits, model.SelectedUnit!.Kneeled));

        var forbidden = Make(suitExtra: "    allowsKneeling: false\n");
        var forbiddenModel = CampaignModel(forbidden);
        Assert.False(forbiddenModel.Kneel());
        Assert.Equal("battle.kneel-not-allowed", forbiddenModel.Message);
        Assert.False(forbidden.Soldier.Kneeled);
    }

    [Fact]
    public void TheUnitFliesUpAndDown()
    {
        var arena = Make(flying: true);
        var model = CampaignModel(arena);
        Assert.True(model.MoveUpDown(up: true));
        Assert.Equal(At(10, 10, 1), arena.Soldier.Position);
        Assert.Equal(1, Assert.IsType<UnitStepped>(model.LastEvents[0]).To.Z);
        Assert.True(model.MoveUpDown(up: false));
        Assert.Equal(At(10, 10, 0), arena.Soldier.Position);
        Assert.False(model.MoveUpDown(up: false));
        Assert.Equal("battle.up-down-impossible", model.Message);
    }

    [Fact]
    public void TheBestSpotterOfAUnitInSightIsSelected()
    {
        var arena = Make();
        var model = CampaignModel(arena);
        Assert.Equal([arena.Alien.Id], model.SelectedUnit!.VisibleUnitIds);
        // The unit that sees it best, here the soldier, stays selected.
        Assert.True(model.SelectSpotter(arena.Alien.Id));
        Assert.Equal((arena.Soldier.Id, ""), (model.SelectedUnitId!.Value, model.Message));
    }
}
