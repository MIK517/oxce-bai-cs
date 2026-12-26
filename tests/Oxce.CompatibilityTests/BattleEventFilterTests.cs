using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S2 (audit B2; port structure, no reference function): the sink stamps each event, when it is raised, with the
/// factions that see each unit it names, and the session filters a committed batch for every client's viewer and for the sender's own
/// answer (ADR 0037, the plan's "Hidden information").
/// </summary>
public sealed class BattleEventFilterTests
{
    private const int FirstVehicle = BattleState.MaximumSoldierId;
    private static readonly PlayerId HostilePlayer = new(1);

    private sealed class Recorder : ISessionClient
    {
        public List<SessionEvents> Batches { get; } = [];

        public void OnEvents(SessionEvents batch) => Batches.Add(batch);
    }

    private static (CampaignState Campaign, BattleState Battle, CampaignSession Session, BattleUnit Alien) Playing()
    {
        var (campaign, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0), new("VEHICLE_B", 0)]);
        Started(campaign);
        var battle = Battle(campaign);
        Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        Assert.IsType<BattleFirstTurnStarted>(Assert.Single(campaign.Execute(new StartFirstTurn()).Events));
        var alien = battle.Units.First(static unit => unit.Faction == BattleFaction.Hostile);
        // A second slot owns the alien, so its player has a viewer of the hostile side; nobody has spotted anyone yet.
        alien.Controller = BattleController.Human(1);
        battle.SetSpotted(alien, BattleFaction.Player, false);
        battle.SetSpotted(Vehicle(battle), BattleFaction.Hostile, false);
        var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        session.UseCampaign(campaign);
        battle.Events.Clear();
        return (campaign, battle, session, alien);
    }

    /// <summary>What each of two viewers gets of events the battle raised (through the host's filter, as the session applies it).</summary>
    private static (IReadOnlyList<ICampaignEvent> Player, IReadOnlyList<ICampaignEvent> Hostile) Shown(CampaignState campaign, params ICampaignEvent[] events)
    {
        var host = ((ICampaignQueryProvider)campaign).GetQuery<IBattleHostQueries>()!;
        return (host.FilterEvents(events, static () => new BattleViewer(BattleFaction.Player)), host.FilterEvents(events, static () => new BattleViewer(BattleFaction.Hostile, 1)));
    }

    private static BattleUnit Vehicle(BattleState battle) => battle.Units.First(static unit => unit.Id == FirstVehicle);

    private static BattleUnit SecondVehicle(BattleState battle) => battle.Units.First(static unit => unit.Id == FirstVehicle + 1);

    [Fact]
    public void AMessageAScriptFlashedReachesTheXcomViewersOnly()
    {
        // The reference shows it on the one screen it has, X-COM's; it names no unit, so nothing else decides.
        var (campaign, battle, _, _) = Playing();
        var message = new BattleMessageFlashed("STR_KEY", [4, 5], true);
        battle.Events.Add(message);
        var (player, hostile) = Shown(campaign, message);
        Assert.Same(message, Assert.Single(player));
        Assert.Empty(hostile);
    }

    [Fact]
    public void AnEventAboutAnUnseenUnitIsDroppedAndOneAboutASeenUnitPasses()
    {
        var (campaign, battle, _, alien) = Playing();
        var died = new UnitDied(alien.Id, FirstVehicle);
        battle.Events.Add(died);
        var (player, hostile) = Shown(campaign, died);
        Assert.Empty(player);
        // The hostile side sees its alien die, but not the vehicle that killed it.
        Assert.Equal(new UnitDied(alien.Id, -1), Assert.Single(hostile));
        // Once spotted the player sees the next one; the earlier one keeps the stamp of the moment it was raised.
        battle.SetSpotted(alien, BattleFaction.Player, true);
        var ignited = new UnitIgnited(alien.Id, 2);
        battle.Events.Add(ignited);
        Assert.Empty(Shown(campaign, died).Player);
        Assert.Same(ignited, Assert.Single(Shown(campaign, ignited).Player));
    }

    [Fact]
    public void APanicIsShownToXcomForEveryUnitAndToAnotherSideForTheUnitsItSees()
    {
        var (campaign, battle, _, alien) = Playing();
        var panic = new UnitPanicked(alien.Id, false, true) { UnitType = "STR_ALIEN", Gender = 1, Position = alien.Position, SoundPlayed = true };
        battle.Events.Add(panic);
        // The hostile viewer owns the alien; the player has not seen it: its screen says which kind of unit panicked and where, as the reference's, but not which one, nor that it flees (ADR 0042).
        var (player, hostile) = Shown(campaign, panic);
        Assert.Equal(panic with { UnitId = -1, Flees = false, Seen = false }, Assert.Single(player));
        Assert.Same(panic, Assert.Single(hostile));
        battle.SetSpotted(alien, BattleFaction.Player, true);
        var seen = new UnitPanicked(alien.Id, true, false);
        battle.Events.Add(seen);
        Assert.Same(seen, Assert.Single(Shown(campaign, seen).Player));
    }

    [Fact]
    public void XcomsOwnSoldierKeepsItsIdInAPanicItsSideDoesNotSee()
    {
        var (campaign, battle, _, alien) = Playing();
        // A soldier (an event with no unit type) the aliens control and X-COM does not see: the name names it, so its ID tells nothing more.
        var panic = new UnitPanicked(alien.Id, true, true) { Name = "Ann" };
        battle.Events.Add(panic);
        Assert.Equal(panic with { Flees = false, Seen = false }, Assert.Single(Shown(campaign, panic).Player));
    }

    [Fact]
    public void TheHostileViewerGetsNeitherAnUnseenPanicNorAnyCasualtyNotice()
    {
        var (campaign, battle, _, _) = Playing();
        var vehicle = Vehicle(battle);
        battle.SetSpotted(vehicle, BattleFaction.Hostile, false);
        var panic = new UnitPanicked(vehicle.Id, false, false);
        battle.Events.Add(panic);
        var unseen = Shown(campaign, panic);
        Assert.Same(panic, Assert.Single(unseen.Player));
        Assert.Empty(unseen.Hostile);
        // The notice is X-COM's screen's, whoever sees or controls the unit.
        battle.SetSpotted(vehicle, BattleFaction.Hostile, true);
        var notice = new UnitCasualtyNoticed(vehicle.Id, BattleCasualtyNotice.Unconscious);
        battle.Events.Add(notice);
        var shown = Shown(campaign, notice);
        Assert.Same(notice, Assert.Single(shown.Player));
        Assert.Empty(shown.Hostile);
        var psi = new PsiAttackNoticed(vehicle.Id, BattlePsiNotice.AlienControl);
        battle.Events.Add(psi);
        shown = Shown(campaign, psi);
        Assert.Same(psi, Assert.Single(shown.Player));
        Assert.Empty(shown.Hostile);
    }

    [Fact]
    public void AnUnseenKillerOrAttackerIsBlankedAndTheEventKept()
    {
        var (campaign, battle, _, alien) = Playing();
        var hit = new UnitHit(FirstVehicle, alien.Id, 12, 30);
        var died = new UnitDied(FirstVehicle, alien.Id);
        var down = new UnitKnockedOut(FirstVehicle, alien.Id);
        battle.Events.Add(hit);
        battle.Events.Add(died);
        battle.Events.Add(down);
        var (player, hostile) = Shown(campaign, hit, died, down);
        Assert.Equal<ICampaignEvent>([new UnitHit(FirstVehicle, -1, 12, 30), new UnitDied(FirstVehicle, -1), new UnitKnockedOut(FirstVehicle, -1)], player);
        // The hostile side has not spotted the vehicle: it sees neither the hit nor the death of the vehicle, but that its alien hit something.
        Assert.Equal<ICampaignEvent>([new UnitHit(-1, alien.Id, -1, -1)], hostile);
    }

    /// <summary>The views of the three sides.</summary>
    private static ICampaignEvent?[] ToldTo(CampaignState campaign, BattleState battle, ICampaignEvent raised)
    {
        battle.Events.Add(raised);
        var host = ((ICampaignQueryProvider)campaign).GetQuery<IBattleHostQueries>()!;
        return [.. new[] { BattleFaction.Player, BattleFaction.Hostile, BattleFaction.Neutral }.Select(side => host.FilterEvents([raised], () => new BattleViewer(side)).SingleOrDefault())];
    }

    [Fact]
    public void AHitsSizeReachesTheAttackersSideAndWhoSeesTheUnitHit()
    {
        var (campaign, battle, _, alien) = Playing();
        // Neither side sees the other. X-COM is hit by an attacker it does not see: the size is there, which a hit without an attacker has not.
        var hit = new UnitHit(FirstVehicle, alien.Id, 12, 30) { Burn = 3, Size = BattleHitSize.Big };
        Assert.Equal([hit with { AttackerId = -1 }, new UnitHit(-1, alien.Id, -1, -1) { Size = BattleHitSize.Big }, null], ToldTo(campaign, battle, hit));
        var fire = new UnitHit(FirstVehicle, -1, 12, 30);
        Assert.Equal([fire, null, null], ToldTo(campaign, battle, fire));
        // A side that is no part of it is told when it sees the unit, and not when it sees the attacker alone.
        battle.SetSpotted(alien, BattleFaction.Neutral, true);
        Assert.Null(ToldTo(campaign, battle, hit with { })[2]);
        battle.SetSpotted(Vehicle(battle), BattleFaction.Neutral, true);
        Assert.Equal(hit with { HealthLost = -1, Health = -1 }, ToldTo(campaign, battle, hit with { })[2]);
        // The attacker's side sees the unit: all but its health.
        battle.SetSpotted(Vehicle(battle), BattleFaction.Hostile, true);
        Assert.Equal(hit with { HealthLost = -1, Health = -1 }, ToldTo(campaign, battle, hit with { })[1]);
    }

    [Fact]
    public void AReactionsBeginReachesBothSidesOfItAndWhoSeesTheReactor()
    {
        var (campaign, battle, _, alien) = Playing();
        var began = new ReactionFireBegan(alien.Id, FirstVehicle);
        // The side that is fired at does not see the reactor; the reactor's does not see the target here; the third sees neither.
        Assert.Equal([new ReactionFireBegan(-1, FirstVehicle), new ReactionFireBegan(alien.Id, -1), null], ToldTo(campaign, battle, began));
        // Seeing the target alone tells a side that is no part of it nothing; seeing the reactor does.
        battle.SetSpotted(Vehicle(battle), BattleFaction.Neutral, true);
        Assert.Null(ToldTo(campaign, battle, began with { })[2]);
        battle.SetSpotted(Vehicle(battle), BattleFaction.Neutral, false);
        battle.SetSpotted(alien, BattleFaction.Neutral, true);
        Assert.Equal(new ReactionFireBegan(alien.Id, -1), ToldTo(campaign, battle, began with { })[2]);
        // Everyone in sight.
        battle.SetSpotted(alien, BattleFaction.Player, true);
        battle.SetSpotted(Vehicle(battle), BattleFaction.Hostile, true);
        Assert.Equal([began, began], ToldTo(campaign, battle, began with { })[..2]);
    }

    [Fact]
    public void AShotByAnUnseenShooterKeepsItsTrajectoryAndLosesTheShooterAndItsItems()
    {
        // X-COM is on turn: Map::draw draws the whole flight for it. The hostile side, off its turn, gets the voxels over the tiles one of its units sees
        // when the shot is stamped, not over a tile it only explored.
        var (campaign, battle, _, alien) = Playing();
        BattlePosition[] path = [new(8, 8, 0), new(24, 8, 0), new(40, 8, 0)];
        HostileSeesOnly(battle, alien, new BattlePosition(2, 0, 0));
        battle.Map.SetLastExplored(battle.Map.TileIndex(new BattlePosition(1, 0, 0)), BattleFaction.Hostile, 1);
        var shot = new UnitFired(alien.Id, 40, 41, BattleAimKind.SnapShot, path, 4);
        battle.Events.Add(shot);
        var (player, hostile) = Shown(campaign, shot);
        var blanked = Assert.IsType<UnitFired>(Assert.Single(player));
        Assert.Equal((-1, -1, -1), (blanked.UnitId, blanked.ItemId, blanked.AmmoItemId));
        Assert.Equal(path, blanked.Trajectory);
        Assert.Equal((BattleAimKind.SnapShot, 4), (blanked.Kind, blanked.Impact));
        var own = Assert.IsType<UnitFired>(Assert.Single(hostile));
        Assert.Equal((alien.Id, 40, 41), (own.UnitId, own.ItemId, own.AmmoItemId));
        Assert.Equal([new BattlePosition(40, 8, 0)], own.Trajectory);
    }

    /// <summary>Every hostile unit forgets the tiles it saw, and <paramref name="watcher"/> sees <paramref name="tile"/> only.</summary>
    private static void HostileSeesOnly(BattleState battle, BattleUnit watcher, BattlePosition tile)
    {
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile)) battle.Field.ClearVisibleTiles(unit);
        Assert.True(watcher.AddVisibleTile(battle.Map.TileIndex(tile)));
    }

    [Fact]
    public void AnXcomShotFromAnExploredTileNoAlienSeesGivesTheHostileSideNoVoxelOverTheShootersTile()
    {
        // The hostile side explored the vehicle's tile and the next one earlier, but no alien sees them now: its client gets the shot without the shooter and
        // with only the voxels over the tile its alien sees, so the muzzle voxel does not give the hidden vehicle away (Map.cpp:333-341, a tile seen now).
        var (campaign, battle, _, alien) = Playing();
        var vehicle = Vehicle(battle);
        var at = vehicle.Position!.Value;
        var step = at.X + 2 < battle.Map.Width ? 1 : -1;
        BattlePosition[] tiles = [at, at with { X = at.X + step }, at with { X = at.X + 2 * step }];
        var path = tiles.Select(static tile => new BattlePosition(tile.X * 16 + 8, tile.Y * 16 + 8, tile.Z * 24 + 12)).ToArray();
        HostileSeesOnly(battle, alien, tiles[2]);
        foreach (var tile in tiles[..2])
        {
            battle.Map.SetLastExplored(battle.Map.TileIndex(tile), BattleFaction.Hostile, 1);
            battle.Map.SetDiscovered(battle.Map.TileIndex(tile), BattleTilePart.Floor, true, BattleFaction.Hostile);
        }
        Assert.False(vehicle.IsSpottedBy(BattleFaction.Hostile));
        var shot = new UnitFired(vehicle.Id, 50, 51, BattleAimKind.AimedShot, path, 4);
        battle.Events.Add(shot);
        var (player, hostile) = Shown(campaign, shot);
        // X-COM on its own turn draws the whole flight of its own shot.
        Assert.Same(shot, Assert.Single(player));
        var seen = Assert.IsType<UnitFired>(Assert.Single(hostile));
        Assert.Equal((-1, -1, -1, 4), (seen.UnitId, seen.ItemId, seen.AmmoItemId, seen.Impact));
        Assert.Equal([path[2]], seen.Trajectory);
    }

    [Fact]
    public void AnAiTurnShotByAnUnseenAlienGivesXcomOnlyTheVoxelsOverTilesItSees()
    {
        // Map.cpp:333-341: off X-COM's turn the projectile is drawn only while its tile is visible, so the hidden shooter's tile never reaches X-COM's client.
        var (campaign, battle, _, alien) = Playing();
        battle.Side = BattleFaction.Hostile;
        for (var tile = 0; tile < battle.Map.TileCount; tile++) battle.Map.SetVisibility(tile, 0);
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(2, 0, 0)), 1);
        BattlePosition[] path = [new(8, 8, 0), new(9, 8, 0), new(24, 8, 0), new(40, 8, 0), new(41, 8, 0)];
        var shot = new UnitFired(alien.Id, 40, 41, BattleAimKind.SnapShot, path, 4);
        battle.Events.Add(shot);
        var (player, hostile) = Shown(campaign, shot);
        var seen = Assert.IsType<UnitFired>(Assert.Single(player));
        Assert.Equal((-1, -1, -1, 4), (seen.UnitId, seen.ItemId, seen.AmmoItemId, seen.Impact));
        Assert.Equal([new BattlePosition(40, 8, 0), new BattlePosition(41, 8, 0)], seen.Trajectory);
        Assert.All(seen.Trajectory, voxel => Assert.True(battle.Map.IsVisible(battle.Map.TileIndex(BattleGeometry.TileOfVoxel(voxel)))));
        // The side on turn draws its own shot whole.
        Assert.Same(shot, Assert.Single(hostile));
        // Of what it does not see it is told how long it is, and nothing of whoever sees all.
        Assert.Equal([new BattleFlightGap(0, 3)], seen.Gaps);
        Assert.Empty(shot.Gaps);
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(2, 0, 0)), 0);
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(1, 0, 0)), 1);
        var between = shot with { };
        battle.Events.Add(between);
        Assert.Equal([new BattleFlightGap(0, 2), new BattleFlightGap(1, 2)], Assert.IsType<UnitFired>(Assert.Single(Shown(campaign, between).Player)).Gaps);
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(1, 0, 0)), 0);
        // A shot over no tile X-COM sees still sounds: the event stays, with no voxel.
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(2, 0, 0)), 0);
        var hidden = new UnitFired(alien.Id, 40, 41, BattleAimKind.SnapShot, path, 4);
        battle.Events.Add(hidden);
        Assert.Empty(Assert.IsType<UnitFired>(Assert.Single(Shown(campaign, hidden).Player)).Trajectory);
    }

    [Fact]
    public void AShotsLookAndVoxelsAreMaskedWithItsPathAndItsRollIsXcomsAndItsOwnSides()
    {
        var (campaign, battle, _, alien) = Playing();
        battle.Side = BattleFaction.Hostile;
        for (var tile = 0; tile < battle.Map.TileCount; tile++) battle.Map.SetVisibility(tile, 0);
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(2, 0, 0)), 1);
        BattlePosition[] path = [new(8, 8, 0), new(24, 8, 0), new(40, 8, 0)];
        BattleVoxelCover[] covers = [new(1, true, true), new(2, false, true), new(3, true, false)];
        var look = new BattleProjectileLook(35, "", 1, 2, 3, 4, 5, true, false, true);
        var roll = new BattleAccuracyRoll(null, 40, 50, 0, 12, BattleAccuracyOutcome.Hit);
        var shot = new UnitFired(alien.Id, 40, 41, BattleAimKind.SnapShot, path, 4) { Look = look, Covers = covers, FireSound = new BattleSound(9, 0), Roll = roll };
        battle.Events.Add(shot);
        var (player, hostile) = Shown(campaign, shot);
        Assert.Same(shot, Assert.Single(hostile));
        var seen = Assert.IsType<UnitFired>(Assert.Single(player));
        Assert.Equal((look, new BattleSound(9, 0), roll), (seen.Look, seen.FireSound, seen.Roll));
        Assert.Equal([path[2]], seen.Trajectory);
        Assert.Equal([covers[2]], seen.Covers);
        // Over no tile X-COM sees there is the sound alone, and the roll that the option writes on its screen.
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(2, 0, 0)), 0);
        var unseen = shot with { FireSound = new BattleSound(8, 0) };
        battle.Events.Add(unseen);
        var heard = Assert.IsType<UnitFired>(Assert.Single(Shown(campaign, unseen).Player));
        Assert.Equal((null, new BattleSound(8, 0), roll), (heard.Look, heard.FireSound, heard.Roll));
        Assert.Empty(heard.Covers);
        // Its time is told, without what flies.
        Assert.Equal((null, new BattleUnseenFlight(1, 2, false, false, true)), (seen.Unseen, heard.Unseen));
        Assert.Equal([new BattleFlightGap(0, 3)], heard.Gaps);
        var thrown = unseen with { Look = look with { ItemType = "GRENADE", Instant = true, CameraFollows = false } };
        battle.Events.Add(thrown);
        Assert.Equal(new BattleUnseenFlight(1, 2, true, true, false), Assert.IsType<UnitFired>(Assert.Single(Shown(campaign, thrown).Player)).Unseen);
        // X-COM's own roll is not another side's to know, whether or not that side sees the shooter.
        var own = shot with { UnitId = FirstVehicle };
        battle.SetSpotted(Vehicle(battle), BattleFaction.Hostile, true);
        battle.Events.Add(own);
        var told = Shown(campaign, own);
        Assert.Equal(roll, Assert.IsType<UnitFired>(Assert.Single(told.Player)).Roll);
        Assert.Equal((FirstVehicle, null), (Assert.IsType<UnitFired>(Assert.Single(told.Hostile)).UnitId, ((UnitFired)told.Hostile[0]).Roll));
    }

    [Fact]
    public void APelletIsShownWhereItsVoxelIsSeenWithoutAnUnseenShooter()
    {
        var (campaign, battle, _, alien) = Playing();
        battle.Side = BattleFaction.Hostile;
        for (var tile = 0; tile < battle.Map.TileCount; tile++) battle.Map.SetVisibility(tile, 0);
        battle.Map.SetVisibility(battle.Map.TileIndex(new BattlePosition(2, 0, 0)), 1);
        battle.Field.ClearVisibleTiles(alien);
        alien.AddVisibleTile(battle.Map.TileIndex(new BattlePosition(2, 0, 0)));
        var there = new UnitPelletLanded(alien.Id, 40, 41, new BattlePosition(40, 8, 3), 0, 26, 10);
        var elsewhere = there with { Voxel = new BattlePosition(8, 8, 3) };
        battle.Events.Add(there);
        battle.Events.Add(elsewhere);
        var (player, hostile) = Shown(campaign, there, elsewhere);
        Assert.Equal<ICampaignEvent>([there with { UnitId = -1, ItemId = -1, AmmoItemId = -1 }], player);
        // The side on turn too is told only of a hit on a tile it sees: the reference asks for the tile, whoever's turn it is.
        Assert.Equal<ICampaignEvent>([there], hostile);
        battle.SetSpotted(alien, BattleFaction.Player, true);
        var known = there with { Sprite = 27 };
        battle.Events.Add(known);
        Assert.Same(known, Assert.Single(Shown(campaign, known).Player));
        battle.Side = BattleFaction.Player;
        var own = there with { UnitId = FirstVehicle };
        var dark = own with { Voxel = new BattlePosition(8, 8, 3) };
        battle.Events.Add(own);
        battle.Events.Add(dark);
        Assert.Same(own, Assert.Single(Shown(campaign, own, dark).Player));
    }

    [Fact]
    public void TheUnitThatTheAiIsAtIsForWhoSeesItAndSoIsTheCamerasWayToIt()
    {
        var (campaign, battle, _, alien) = Playing();
        var unseen = new AiUnitSelected(alien.Id, BattleFaction.Hostile, 40, Centers: true);
        battle.Events.Add(unseen);
        var (player, hostile) = Shown(campaign, unseen);
        Assert.Equal(new AiUnitSelected(-1, BattleFaction.Hostile, 40), Assert.Single(player));
        Assert.Same(unseen, Assert.Single(hostile));
        battle.SetSpotted(alien, BattleFaction.Player, true);
        var seen = unseen with { };
        battle.Events.Add(seen);
        Assert.Same(seen, Assert.Single(Shown(campaign, seen).Player));
    }

    [Fact]
    public void AMeleeStrikeShowsTheSideTheViewerSeesAndOnlyTakesItsTimeWhenItSeesNeither()
    {
        var (campaign, battle, _, alien) = Playing();
        var voxel = new BattlePosition(8, 8, 0);
        var strike = new UnitMeleeAttacked(alien.Id, 50, FirstVehicle, voxel, 0, true);
        var terrain = new UnitMeleeAttacked(alien.Id, 50, -1, voxel, 3, false);
        battle.Events.Add(strike);
        battle.Events.Add(terrain);
        // (Its side does not see the tile of the strike.)
        Assert.Equal<ICampaignEvent>([new UnitMeleeAttacked(-1, -1, FirstVehicle, null, 0, true) { Time = new(1, 50) }, new BattleSoundHeard(null) { Time = new(1, 50) }], Shown(campaign, strike, terrain).Player);
        var target = new BattlePosition(1, 1, 0);
        var seenFirst = new UnitCloseQuartersFailed(alien.Id, FirstVehicle, target, 2, 4, 3);
        var seenSecond = new UnitCloseQuartersFailed(FirstVehicle, alien.Id, target, 2, 4, 3);
        battle.Events.Add(seenFirst);
        battle.Events.Add(seenSecond);
        // The unseen defender's time units and energy are not shown.
        Assert.Equal(new UnitCloseQuartersFailed(FirstVehicle, -1, target, 2, 0, 0), Assert.Single(Shown(campaign, seenFirst, seenSecond).Player));
    }

    [Fact]
    public void APsiAttackShowsTheSideTheViewerSeesAndIsDroppedWhenItSeesNeither()
    {
        var (campaign, battle, _, alien) = Playing();
        var seenTarget = new UnitPsiAttacked(alien.Id, 60, FirstVehicle, BattleAimKind.Panic, true);
        var seenAttacker = new UnitPsiAttacked(FirstVehicle, 61, alien.Id, BattleAimKind.MindControl, false);
        var neither = new UnitPsiAttacked(FirstVehicle, 62, FirstVehicle + 1, BattleAimKind.Panic, true);
        foreach (var raised in new[] { seenTarget, seenAttacker, neither }) battle.Events.Add(raised);
        // X-COM sees its own units only: the unseen alien attacker loses its ID and weapon, the unseen target is blanked, and a strike between two units it does not see is not shown.
        var (player, hostile) = Shown(campaign, seenTarget, seenAttacker);
        Assert.Equal<ICampaignEvent>([new UnitPsiAttacked(-1, -1, FirstVehicle, BattleAimKind.Panic, true), new UnitPsiAttacked(FirstVehicle, 61, -1, BattleAimKind.MindControl, false)], player);
        // The hostile side sees its own alien only: the unseen vehicle target is blanked, the unseen vehicle attacker loses its ID and weapon.
        Assert.Equal<ICampaignEvent>([seenTarget with { TargetUnitId = -1 }, seenAttacker with { UnitId = -1, ItemId = -1 }], hostile);
        Assert.Empty(Shown(campaign, neither).Hostile);
        Assert.Single(Shown(campaign, neither).Player);
    }

    [Fact]
    public void AMedikitUseIsDroppedForAnUnseenHealerAndBlanksAnUnseenTarget()
    {
        var (campaign, battle, _, alien) = Playing();
        var unseenHealer = new MedikitUsed(alien.Id, 70, FirstVehicle, BattleMedikitAction.Heal, 1, false, true);
        var unseenTarget = new MedikitUsed(FirstVehicle, 71, alien.Id, BattleMedikitAction.Stimulant, 1, true, false);
        battle.Events.Add(unseenHealer);
        battle.Events.Add(unseenTarget);
        var (player, hostile) = Shown(campaign, unseenHealer, unseenTarget);
        Assert.Equal<ICampaignEvent>([unseenTarget with { TargetUnitId = -1 }], player);
        // The hostile side's own healer shows with the unseen target blanked; the unseen healer's use is not shown.
        Assert.Equal<ICampaignEvent>([unseenHealer with { TargetUnitId = -1 }], hostile);
    }

    [Fact]
    public void AMedikitScreenIsTheUsersOwnSidesAndAViewerThatOnlySeesTheHealerNeverLearnsTheTargetsState()
    {
        var (campaign, battle, _, alien) = Playing();
        battle.SetSpotted(alien, BattleFaction.Player, true);
        var screen = new BattleMedikitView(FirstVehicle, "VEHICLE", 12, 40, 3, 55, 20, 60, [0, 1, 0, 0, 0, 0], 3, 2, 1);
        var byAlien = new MedikitUsed(alien.Id, 70, FirstVehicle, BattleMedikitAction.Heal, 1, false, true, screen);
        battle.Events.Add(byAlien);
        var (player, hostile) = Shown(campaign, byAlien);
        // The player sees the alien heal (its own vehicle target is shown) but not the vehicle's health, stun, morale or wounds; the alien's own side keeps the screen's view of what it healed.
        Assert.Equal<ICampaignEvent>([byAlien with { Screen = null }], player);
        Assert.Equal<ICampaignEvent>([byAlien with { TargetUnitId = -1 }], hostile);
        // A user's own side keeps the view of its target even when the target is an unseen unit of the other side.
        var byVehicle = new MedikitUsed(FirstVehicle, 71, alien.Id, BattleMedikitAction.Stimulant, 1, true, true, screen with { TargetUnitId = alien.Id });
        battle.Events.Add(byVehicle);
        Assert.Equal<ICampaignEvent>([byVehicle], Shown(campaign, byVehicle).Player);
    }

    [Fact]
    public void AMindControlIsDroppedForAnUnseenUnitAndBlanksAnUnseenController()
    {
        var (campaign, battle, _, alien) = Playing();
        var unseenUnit = new UnitMindControlled(alien.Id, FirstVehicle, BattleFaction.Player, 0);
        var unseenController = new UnitMindControlled(FirstVehicle, alien.Id, BattleFaction.Hostile, 1);
        battle.Events.Add(unseenUnit);
        battle.Events.Add(unseenController);
        var (player, hostile) = Shown(campaign, unseenUnit, unseenController);
        Assert.Equal<ICampaignEvent>([unseenController with { ControllerUnitId = -1 }], player);
        Assert.Equal<ICampaignEvent>([unseenUnit with { ControllerUnitId = -1 }], hostile);
    }

    [Fact]
    public void AnEventAboutAUnitsOwnStateReachesItsOwnFactionOnlyEvenWhenSpotted()
    {
        var (campaign, battle, _, alien) = Playing();
        battle.SetSpotted(Vehicle(battle), BattleFaction.Hostile, true);
        battle.SetSpotted(alien, BattleFaction.Player, true);
        ICampaignEvent[] own =
        [
            new UnitSelected(FirstVehicle, true), new UnitSkipped(FirstVehicle, -1, true), new TimeUnitReserveChanged(FirstVehicle, BattleReserveKind.None, false, true),
            new NameDisplayChanged(FirstVehicle, true), new UnitMarked(FirstVehicle, 1),
            new ItemPrimed(FirstVehicle, 9, 2), new UnitsSpotted(FirstVehicle, [alien.Id]), new ActiveHandChanged(FirstVehicle, true),
            new InventoryItemMoved(FirstVehicle, 9, "STR_RIGHT_HAND", "STR_BELT", 0, 0, 4),
        ];
        foreach (var raised in own) battle.Events.Add(raised);
        var (player, hostile) = Shown(campaign, own);
        Assert.Equal(own, player);
        Assert.Empty(hostile);
        // Seen movement of the same spotted unit is shown to the hostile side, without what it cost.
        var step = new UnitStepped(FirstVehicle, new BattlePosition(1, 1, 0), new BattlePosition(2, 1, 0), 2, 4, 3);
        battle.Events.Add(step);
        Assert.Equal(step with { TimeUnitsSpent = 0, EnergySpent = 0 }, Assert.Single(Shown(campaign, step).Hostile));
        Assert.Same(step, Assert.Single(Shown(campaign, step).Player));
    }

    [Fact]
    public void EventsThatNameNoUnitAndNonBattleEventsPassToEveryViewer()
    {
        var (campaign, battle, _, _) = Playing();
        ICampaignEvent[] open = [new BriefingOpened("A", "B"), new CampaignActionBlocked("no")];
        var (player, hostile) = Shown(campaign, open);
        Assert.Equal(open, player);
        Assert.Equal(open, hostile);
        // A viewer of no side sees no unit but still gets the rest.
        var host = ((ICampaignQueryProvider)campaign).GetQuery<IBattleHostQueries>()!;
        var mixed = new UnitIgnited(FirstVehicle, 1);
        battle.Events.Add(mixed);
        Assert.Equal(open, host.FilterEvents([.. open, mixed], static () => null));
    }

    [Fact]
    public void ACommandsOwnResultEventsAreStampedAndEveryBattleEventTypeHasARule()
    {
        var (campaign, _, session, _) = Playing();
        using var local = session.Attach(PlayerId.Local);
        var selected = local.Execute(new SelectUnit(FirstVehicle)).Events.OfType<UnitSelected>().Single();
        Assert.Empty(Shown(campaign, selected).Hostile);
        Assert.Same(selected, Assert.Single(Shown(campaign, selected).Player));
        var events = typeof(BattleState).Assembly.GetTypes()
            .Where(static type => (type.Namespace == typeof(BattleState).Namespace || (type.Namespace == typeof(UnitSelected).Namespace && type != typeof(ClockChanged))) && !type.IsAbstract && typeof(ICampaignEvent).IsAssignableFrom(type)).ToArray();
        Assert.NotEmpty(events);
        Assert.All(events, type => Assert.True(BattleEventAudience.Classified.Contains(type) || BattleEventAudience.Placed.Contains(type) || BattleEventAudience.UnitLess.Contains(type), $"{type.Name} has no audience rule"));
        Assert.Empty(BattleEventAudience.Classified.Intersect(BattleEventAudience.UnitLess));
        Assert.Empty(BattleEventAudience.Placed.Intersect(BattleEventAudience.UnitLess));
        Assert.Empty(BattleEventAudience.Placed.Intersect(BattleEventAudience.Classified));
    }

    [Fact]
    public void TheSessionFiltersEachClientsBatchAndKeepsTheSendersCommandFromTheOthers()
    {
        var (_, battle, session, _) = Playing();
        // A second slot of the first side, the hostile slot (the alien) and the sender.
        SecondVehicle(battle).Controller = BattleController.Human(2);
        var senderEars = new Recorder();
        var friendEars = new Recorder();
        var enemyEars = new Recorder();
        using var sender = session.Attach(PlayerId.Local, senderEars);
        using var friend = session.Attach(new PlayerId(2), friendEars);
        using var enemy = session.Attach(HostilePlayer, enemyEars);
        var command = new SelectUnit(FirstVehicle);
        var selected = sender.Execute(command).Events.OfType<UnitSelected>().Single();
        // The sender hears its own command with its events; the other player of the side hears the events only; the hostile side hears nothing.
        var own = Assert.Single(senderEars.Batches);
        Assert.Same(command, own.Command);
        Assert.Same(selected, Assert.Single(own.Events));
        var heard = Assert.Single(friendEars.Batches);
        Assert.Equal(PlayerId.Local, heard.Actor);
        Assert.Null(heard.Command);
        Assert.Same(selected, Assert.Single(heard.Events));
        Assert.Empty(enemyEars.Batches);
    }

    /// <summary>A command target that makes the battle raise a shot by the alien during the sender's command, as a reaction would.</summary>
    private sealed class ReactionTarget(BattleState battle, BattleUnit alien) : IActorCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command) => Execute(PlayerId.Local, command);

        public CampaignCommandResult Execute(PlayerId actor, ICampaignCommand command)
        {
            var shot = new UnitFired(alien.Id, 40, 41, BattleAimKind.SnapShot, [new BattlePosition(1, 1, 0)], 4);
            battle.Events.Add(shot);
            var selected = new UnitSelected(FirstVehicle, true);
            battle.Events.Stamp(selected);
            return new CampaignCommandResult([selected, shot]);
        }
    }

    [Fact]
    public void TheSendersOwnAnswerAndItsClientsBatchAreFilteredForItsViewer()
    {
        var (campaign, battle, _, alien) = Playing();
        var session = new CampaignSession(new ReactionTarget(battle, alien), campaign, static () => TimeSpan.Zero);
        session.UseCampaign(campaign);
        var ears = new Recorder();
        using var sender = session.Attach(PlayerId.Local, ears);
        var answered = sender.Execute(new SelectUnit(FirstVehicle));
        var fired = answered.Events.OfType<UnitFired>().Single();
        Assert.Equal((-1, -1, -1), (fired.UnitId, fired.ItemId, fired.AmmoItemId));
        Assert.Equal(2, answered.Events.Count);
        Assert.Equal(answered.Events, Assert.Single(ears.Batches).Events);
    }

    private static ICampaignEvent Single(IReadOnlyList<ICampaignEvent> events) => Assert.Single(events);

    /// <summary>A battle in which X-COM's side sees neither the alien nor the tile (3, 3).</summary>
    private static (CampaignState Campaign, BattleState Battle, BattleUnit Alien, BattlePosition Voxel) Unseen()
    {
        var (campaign, battle, _, alien) = Playing();
        var tile = battle.Map.TileIndex(new BattlePosition(3, 3, 0));
        battle.Map.SetVisibility(tile, 0);
        return (campaign, battle, alien, new BattlePosition(3 * 16 + 8, 3 * 16 + 8, 12));
    }

    private static readonly BattleImpactLook Look = new(BattleImpactKind.Hit, 1, 10, 50);
    private static readonly BattleSound First = new(5, 0);
    private static readonly BattleSound Second = new(6, 0);

    [Fact]
    public void WhatAViewerSeesNothingOfIsStillHeard()
    {
        var (campaign, battle, alien, voxel) = Unseen();
        ICampaignEvent[] all =
        [
            new UnitCollapsed(alien.Id) { Sound = First, Turns = 5, Frames = 4 }, new AttackLanded(alien.Id, 50, 51, voxel, Look, First),
            new UnitMeleeAttacked(alien.Id, 50, -1, voxel, 0, true) { Look = Look, Sound = First, HitSound = Second },
            new UnitMeleeAttacked(alien.Id, 50, -1, voxel, 0, true) { Look = Look, HitSound = Second },
            new UnitPsiAttacked(alien.Id, 50, alien.Id, BattleAimKind.Panic, true) { Voxel = voxel, Look = Look, Sound = First },
            new UnitWalkOpenedDoor(alien.Id, BattleDoorResult.Opened, 1, new BattlePosition(3, 3, 0), 4) { Sound = First },
            new UnitTurned(alien.Id, 2, 0, 4, BattleTurnStop.NoTurn, BattleDoorResult.Opened, 1, new BattlePosition(3, 3, 0)) { Sound = First },
            // A medikit is heard whoever uses it.
            new MedikitUsed(alien.Id, 50, alien.Id, BattleMedikitAction.Heal, 1, false, true) { Sound = First },
        ];
        foreach (var raised in all) battle.Events.Add(raised);
        var once = new BattleSoundHeard(First);
        BattleUnseenTime hits = new(10, 50);
        Assert.Equal<ICampaignEvent>([once with { Time = new(7, 100, 5) }, once with { Time = hits }, new BattleSoundHeard(First, Second) { Time = hits }, new BattleSoundHeard(null, Second) { Time = hits }, once with { Time = hits }, once, once, once],
            Shown(campaign, all).Player);
        // Without a sound its time is left, and nothing of what takes none that the side could tell from.
        ICampaignEvent[] silent = [new AttackLanded(alien.Id, 50, 51, voxel, null, null), new UnitMeleeAttacked(alien.Id, 50, -1, voxel, 0, true) { Look = Look }, new UnitCollapsed(alien.Id) { Instant = true },
            new UnitTurned(alien.Id, 2, 1, 1, BattleTurnStop.Arrived), new MedikitUsed(alien.Id, 50, alien.Id, BattleMedikitAction.Heal, 1, false, true), new UnitPsiAttacked(alien.Id, 50, alien.Id, BattleAimKind.Use, true),
            new ItemPrimed(alien.Id, 50, 1) { Sound = First }, new ItemUnprimed(alien.Id, 50) { Sound = First }];
        foreach (var raised in silent) battle.Events.Add(raised);
        Assert.Equal<ICampaignEvent>([new BattleSoundHeard(null) { Time = new(1, 50) }, new BattleSoundHeard(null) { Time = hits }, new BattleSoundHeard(null) { Time = new(3, 0, 0) }], Shown(campaign, silent).Player);
        // A sound without a unit is everyone's.
        battle.Events.Add(once);
        var (player, hostile) = Shown(campaign, once);
        Assert.Same(once, Assert.Single(player));
        Assert.Same(once, Assert.Single(hostile));
    }

    [Fact]
    public void AnImpactShowsWhereItsTileIsSeenAndNamesOnlyTheUnitsTheViewerSees()
    {
        var (campaign, battle, alien, voxel) = Unseen();
        var tile = battle.Map.TileIndex(new BattlePosition(3, 3, 0));
        var landed = new AttackLanded(alien.Id, 50, 51, voxel, Look, First);
        var strike = new UnitMeleeAttacked(alien.Id, 50, FirstVehicle, voxel, 0, true) { Look = Look, Sound = First };
        var psi = new UnitPsiAttacked(alien.Id, 60, FirstVehicle, BattleAimKind.Panic, true) { Voxel = voxel, Look = Look, Sound = First };
        var strangers = psi with { TargetUnitId = alien.Id };
        // The tile is not seen: a seen unit's part is told, without the place and the animation.
        battle.Events.Add(strike);
        battle.Events.Add(psi);
        BattleUnseenTime time = new(10, 50);
        Assert.Equal<ICampaignEvent>([strike with { UnitId = -1, ItemId = -1, Voxel = null, Look = null, Time = time }, psi with { UnitId = -1, ItemId = -1, Look = null, Voxel = null, Time = time }], Shown(campaign, strike, psi).Player);
        // It is seen: the animation shows, the unseen attacker stays unnamed.
        battle.Map.SetVisibility(tile, 1);
        ICampaignEvent[] all = [landed with { }, strike with { }, strangers];
        foreach (var raised in all) battle.Events.Add(raised);
        Assert.Equal<ICampaignEvent>([landed with { UnitId = -1, ItemId = -1, AmmoItemId = -1 }, strike with { UnitId = -1, ItemId = -1 }, strangers with { UnitId = -1, ItemId = -1, TargetUnitId = -1 }],
            Shown(campaign, all).Player);
    }

    [Fact]
    public void ATargetsHealthAndHealthLostReachItsOwnSideOnly()
    {
        var (campaign, battle, _, alien) = Playing();
        battle.SetSpotted(alien, BattleFaction.Player, true);
        battle.SetSpotted(Vehicle(battle), BattleFaction.Hostile, true);
        var onAlien = new UnitHit(alien.Id, FirstVehicle, 12, 30) { Burn = 3 };
        var onVehicle = new UnitHit(FirstVehicle, alien.Id, 7, 21);
        battle.Events.Add(onAlien);
        battle.Events.Add(onVehicle);
        var (player, hostile) = Shown(campaign, onAlien, onVehicle);
        Assert.Equal<ICampaignEvent>([new UnitHit(alien.Id, FirstVehicle, -1, -1) { Burn = 3 }, onVehicle], player);
        Assert.Equal<ICampaignEvent>([onAlien, new UnitHit(FirstVehicle, alien.Id, -1, -1)], hostile);
    }

    [Fact]
    public void AnAttackStopReasonIsItsOwnSidesAndAWalkOrTurnKeepsOnlyItsMovementForTheOtherSide()
    {
        var (campaign, battle, _, alien) = Playing();
        var vehicle = Vehicle(battle);
        battle.SetSpotted(vehicle, BattleFaction.Hostile, true);
        battle.SetSpotted(alien, BattleFaction.Player, true);
        var stopped = new UnitAttackStopped(FirstVehicle, 9, BattleAimKind.AimedShot, "STR_NO_AMMUNITION_LOADED");
        var end = new UnitWalkEnded(FirstVehicle, BattleWalkStop.NotEnoughTimeUnits, 2, 8, 4, new BattlePosition(3, 1, 0)) { Result = "STR_NOT_ENOUGH_TIME_UNITS" };
        var turn = new UnitTurned(FirstVehicle, 3, 2, 2, BattleTurnStop.ReservedTimeUnits) { Result = "STR_TIME_UNITS_RESERVED_FOR_AIMED_SHOT" };
        var step = new UnitStepped(FirstVehicle, new BattlePosition(1, 1, 0), new BattlePosition(2, 1, 0), 2, 4, 3);
        var walkTurn = new UnitWalkTurned(FirstVehicle, 3, 1);
        var door = new UnitWalkOpenedDoor(FirstVehicle, BattleDoorResult.None, 1, null, 4);
        var kneel = new UnitKneeled(FirstVehicle, true, 4);
        ICampaignEvent[] all = [stopped, step, walkTurn, door, turn, end, kneel];
        foreach (var raised in all) battle.Events.Add(raised);
        var (player, hostile) = Shown(campaign, all);
        // The vehicle's own side gets everything; the attack's stop reason is not told to the other side at all.
        Assert.Equal(all, player);
        Assert.Equal<ICampaignEvent>(
        [
            step with { TimeUnitsSpent = 0, EnergySpent = 0 }, walkTurn with { TimeUnitsSpent = 0 }, door with { TimeUnitsSpent = 0 },
            turn with { TimeUnitsSpent = 0, Stop = BattleTurnStop.Arrived, Result = "" },
            end with { Stop = BattleWalkStop.Arrived, Steps = 0, TimeUnitsSpent = 0, EnergySpent = 0, Result = "" }, kneel with { TimeUnitsSpent = 0 },
        ], hostile);
        // The alien's stop reason is the hostile side's only.
        var alienStopped = new UnitAttackStopped(alien.Id, 9, BattleAimKind.AimedShot, "STR_NO_LINE_OF_FIRE");
        battle.Events.Add(alienStopped);
        Assert.Empty(Shown(campaign, alienStopped).Player);
        Assert.Same(alienStopped, Single(Shown(campaign, alienStopped).Hostile));
    }

    [Fact]
    public void ABlastReachesEveryViewerAndAChangeOfTheMapTheSidesThatKnowItsPlace()
    {
        var (campaign, battle, _, _) = Playing();
        var tile = battle.Map.TileIndex(new BattlePosition(3, 3, 0));
        battle.Map.SetVisibility(tile, 0);
        battle.Map.SetDiscovered(tile, BattleTilePart.Floor, false, BattleFaction.Player);
        battle.Map.SetLastExplored(tile, BattleFaction.Hostile, 0);
        battle.Map.SetDiscovered(tile, BattleTilePart.Floor, false, BattleFaction.Hostile);
        var blast = new BattleExploded(new BattlePosition(3 * 16 + 8, 3 * 16 + 8, 12), 40, 4, false);
        var fire = new TileIgnited(new BattlePosition(3, 3, 0), 2);
        battle.Side = BattleFaction.Player;
        battle.Events.Add(blast);
        battle.Events.Add(fire);
        var (player, hostile) = Shown(campaign, blast, fire);
        // A blast on a tile neither side knows still reaches them (Map::draw shows every big explosion); the fire does not, on its own turn either (isDiscovered(O_FLOOR)).
        Assert.Equal<ICampaignEvent>([blast], player);
        Assert.Equal<ICampaignEvent>([blast], hostile);
        // On the other side's turn the blast on a tile the player has not discovered still reaches the player; its fire does not.
        battle.Side = BattleFaction.Hostile;
        var next = new BattleExploded(new BattlePosition(3 * 16 + 8, 3 * 16 + 8, 12), 20, 2, true);
        var nextFire = new TileIgnited(new BattlePosition(3, 3, 0), 1);
        battle.Events.Add(next);
        battle.Events.Add(nextFire);
        (player, hostile) = Shown(campaign, next, nextFire);
        Assert.Equal<ICampaignEvent>([next], player);
        Assert.Equal<ICampaignEvent>([next], hostile);
        // A fire on a tile whose floor the player discovered reaches it although no soldier sees the tile now (Map::draw draws smoke
        // and fire where isDiscovered(O_FLOOR)); one the hostile side has discovered reaches it on the player's turn.
        battle.Map.SetDiscovered(tile, BattleTilePart.Floor, true, BattleFaction.Player);
        var discoveredByPlayer = new TileIgnited(new BattlePosition(3, 3, 0), 2);
        battle.Events.Add(discoveredByPlayer);
        Assert.Same(discoveredByPlayer, Single(Shown(campaign, discoveredByPlayer).Player));
        battle.Side = BattleFaction.Player;
        battle.Map.SetDiscovered(tile, BattleTilePart.Floor, true, BattleFaction.Hostile);
        var discovered = new TileIgnited(new BattlePosition(3, 3, 0), 3);
        battle.Events.Add(discovered);
        Assert.Same(discovered, Single(Shown(campaign, discovered).Hostile));
        // Smoke goes with the floor; a part and a door with the part itself. X-COM knows the west wall alone here, and the hostile side, which explored the tile, all of it.
        foreach (var part in Enum.GetValues<BattleTilePart>())
        {
            battle.Map.SetDiscovered(tile, part, false, BattleFaction.Player);
            battle.Map.SetDiscovered(tile, part, false, BattleFaction.Hostile);
        }
        battle.Map.SetDiscovered(tile, BattleTilePart.WestWall, true, BattleFaction.Player);
        battle.Map.SetLastExplored(tile, BattleFaction.Hostile, 1);
        var at = new BattlePosition(3, 3, 0);
        ICampaignEvent[] changes =
        [
            new TileSmokeChanged(at, 3, 0), new TilePartChanged(at, BattleTilePart.WestWall, null), new TilePartChanged(at, BattleTilePart.NorthWall, null),
            new TilePartChanged(at, BattleTilePart.ObjectPart, null), new TileDoorChanged(at, BattleTilePart.WestWall, true, true), new TileDoorChanged(at, BattleTilePart.NorthWall, true, false),
            new TileItemsChanged(at, []),
        ];
        foreach (var change in changes) battle.Events.Add(change);
        (player, hostile) = Shown(campaign, changes);
        Assert.Equal<ICampaignEvent>([changes[1], changes[4]], player);
        Assert.Equal(changes, hostile);
    }

    [Fact]
    public void TheFirstTurnReachesEveryViewerWithTheSelectedUnitOfItsOwnSideOnly()
    {
        var (campaign, battle, _, _) = Playing();
        // (How many soldiers' layouts the closing inventory saved is X-COM's own too.)
        var started = new BattleFirstTurnStarted(FirstVehicle) { LayoutsSaved = 3 };
        var noUnit = new BattleFirstTurnStarted(-1);
        battle.Events.Add(started);
        battle.Events.Add(noUnit);
        var (player, hostile) = Shown(campaign, started, noUnit);
        Assert.Equal<ICampaignEvent>([started, noUnit], player);
        Assert.Equal<ICampaignEvent>([new BattleFirstTurnStarted(-1), noUnit], hostile);
        // X-COM's own viewer keeps the saved layouts when no unit is selected.
        var saved = new BattleFirstTurnStarted(-1) { LayoutsSaved = 2 };
        battle.Events.Add(saved);
        var (playerSaved, hostileSaved) = Shown(campaign, saved);
        Assert.Equal(saved, Assert.Single(playerSaved));
        Assert.Equal(new BattleFirstTurnStarted(-1), Assert.Single(hostileSaved));
    }

    [Fact]
    public void AConversionShowsTheUnitTheViewerSeesAndBlanksTheOther()
    {
        var (campaign, battle, _, alien) = Playing();
        var converted = new UnitConverted(FirstVehicle, alien.Id);
        battle.Events.Add(converted);
        var (player, hostile) = Shown(campaign, converted);
        Assert.Equal(new UnitConverted(FirstVehicle, -1), Single(player));
        Assert.Equal(new UnitConverted(-1, alien.Id), Single(hostile));
        var neither = new UnitConverted(999_990, 999_991);
        battle.Events.Add(neither);
        Assert.Empty(Shown(campaign, neither).Hostile);
    }

    [Fact]
    public void EveryOtherUnitEventHasItsAudienceChecked()
    {
        var (campaign, battle, _, alien) = Playing();
        var vehicle = Vehicle(battle);
        // The vehicle is seen by both sides: whole-event types pass to both; the own-state types only to the vehicle's side.
        battle.SetSpotted(vehicle, BattleFaction.Hostile, true);
        ICampaignEvent[] shared =
        [
            new UnitFell(FirstVehicle, new BattlePosition(1, 1, 1), new BattlePosition(1, 1, 0)), new UnitIgnited(FirstVehicle, 2),
            new UnitDied(FirstVehicle, -1), new UnitKnockedOut(FirstVehicle, -1), new UnitCollapsed(FirstVehicle) { Sound = First, Frames = 3, Burn = [2, 4, 6] },
        ];
        ICampaignEvent[] own =
        [
            new ItemUnprimed(FirstVehicle, 9), new InventoryAmmoLoaded(FirstVehicle, 9, 10, 0, -1, "", 4), new InventoryItemUnloaded(FirstVehicle, 9, 10, "STR_RIGHT_HAND", "STR_BELT", 4),
            new HandKeyStopped(FirstVehicle, "STR_NOT_ENOUGH_TIME_UNITS"), new HandForReactionsChanged(FirstVehicle, "STR_RIGHT_HAND", false, false), new UnitsSpotted(FirstVehicle, [alien.Id]),
            new InventoryCleared(FirstVehicle), new InventoryAutoEquipped(FirstVehicle), new InventoryLayoutApplied(FirstVehicle, true), new SoldierRenamed(FirstVehicle, 1, "Anna"),
            new GlobalInventoryLayoutSaved(FirstVehicle, 0), new PersonalInventoryLayoutSaved(FirstVehicle),
        ];
        foreach (var raised in shared.Concat(own)) battle.Events.Add(raised);
        var (player, hostile) = Shown(campaign, [.. shared, .. own]);
        Assert.Equal<ICampaignEvent>([.. shared, .. own], player);
        Assert.Equal(shared, hostile);
        // The alien is unseen by the player: its walk's turn, fall and kneel never reach the player.
        ICampaignEvent[] alienEvents = [new UnitFell(alien.Id, new BattlePosition(1, 1, 1), new BattlePosition(1, 1, 0)), new UnitKneeled(alien.Id, true, 4), new UnitWalkTurned(alien.Id, 1, 1)];
        foreach (var raised in alienEvents) battle.Events.Add(raised);
        Assert.Empty(Shown(campaign, alienEvents).Player);
        Assert.Equal(alienEvents, Shown(campaign, alienEvents).Hostile);
        // The briefing and the battle's start reach everyone.
        ICampaignEvent[] open = [new BattleStarted("M", "D"), new BriefingOpened("A", "B"), new BriefingConfirmed(1, 2)];
        var (openPlayer, openHostile) = Shown(campaign, open);
        Assert.Equal(open, openPlayer);
        Assert.Equal(open, openHostile);
    }

    [Fact]
    public void ABattleEventWithARuleAndNoStampIsDroppedForEveryViewer()
    {
        var (campaign, battle, _, alien) = Playing();
        var unstamped = new UnitDied(alien.Id, -1);
        var fire = new TileIgnited(new BattlePosition(3, 3, 0), 2);
        var (player, hostile) = Shown(campaign, unstamped, fire);
        Assert.Empty(player);
        Assert.Empty(hostile);
        // A stamp outlives the commands after it: what a viewer saw then is what it gets later, though it sees more now.
        var kept = new UnitDied(alien.Id, -1);
        battle.Events.Add(kept);
        battle.Events.Clear();
        battle.SetSpotted(alien, BattleFaction.Player, true);
        var later = new UnitDied(alien.Id, FirstVehicle);
        battle.Events.Add(later);
        var (keptPlayer, keptHostile) = Shown(campaign, kept, later);
        Assert.Equal(later, Assert.Single(keptPlayer));
        Assert.Equal<ICampaignEvent>([kept, later with { KillerId = -1 }], keptHostile);
        // With no battle in play nothing of the battle's is delivered, the rest still is.
        var (empty, _) = Requested(Rules, "UFO_CRAFTED", [new("VEHICLE", 0)]);
        var host = ((ICampaignQueryProvider)empty).GetQuery<IBattleHostQueries>()!;
        var open = new CampaignActionBlocked("no");
        Assert.Same(open, Assert.Single(host.FilterEvents([unstamped, fire, open], static () => new BattleViewer(BattleFaction.Player))));
        Assert.NotNull(battle);
    }

    [Fact]
    public void AnAlwaysVisibleArmorIsSeenByThePlayerAndANeutralViewerSeesOnlySpottedUnits()
    {
        var arena = BattleScenario.Flat(edit: static rules => Replaced(rules, "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n", "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    alwaysVisible: true\n"));
        var alien = arena.Alien;
        arena.Forget();
        Assert.False(alien.IsSpottedBy(BattleFaction.Player));
        var burning = new UnitIgnited(alien.Id, 2);
        var soldierBurning = new UnitIgnited(arena.Soldier.Id, 2);
        arena.Battle.Events.Add(burning);
        arena.Battle.Events.Add(soldierBurning);
        var host = ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!;
        // The player sees the alien without having spotted it; a neutral viewer sees neither unit.
        Assert.Same(burning, Single(host.FilterEvents([burning], static () => new BattleViewer(BattleFaction.Player))));
        Assert.Empty(host.FilterEvents([burning, soldierBurning], static () => new BattleViewer(BattleFaction.Neutral)));
        // Spotted by the neutral side, the alien shows to it.
        arena.Battle.SetSpotted(alien, BattleFaction.Neutral, true);
        var later = new UnitIgnited(alien.Id, 1);
        arena.Battle.Events.Add(later);
        Assert.Same(later, Single(host.FilterEvents([later], static () => new BattleViewer(BattleFaction.Neutral))));
    }

    /// <summary>A command target that raises a shot by the alien, as a reaction would, during a command of any sender.</summary>
    [Fact]
    public void OneHiddenShotReachesTwoClientsOfDifferentFactionsInDifferentForms()
    {
        var (campaign, battle, _, alien) = Playing();
        var session = new CampaignSession(new ReactionTarget(battle, alien), campaign, static () => TimeSpan.Zero);
        session.UseCampaign(campaign);
        var playerEars = new Recorder();
        var hostileEars = new Recorder();
        using var sender = session.Attach(PlayerId.Local, playerEars);
        using var enemy = session.Attach(HostilePlayer, hostileEars);
        sender.Execute(new SelectUnit(FirstVehicle));
        var forPlayer = Assert.IsType<UnitFired>(Assert.Single(playerEars.Batches).Events.OfType<UnitFired>().Single());
        var forHostile = Assert.IsType<UnitFired>(Assert.Single(Assert.Single(hostileEars.Batches).Events));
        Assert.Equal((-1, -1, -1), (forPlayer.UnitId, forPlayer.ItemId, forPlayer.AmmoItemId));
        Assert.Equal(alien.Id, forHostile.UnitId);
        // X-COM is on turn and draws the whole flight; the hostile side, off its turn, knows no tile of it.
        Assert.Equal([new BattlePosition(1, 1, 0)], forPlayer.Trajectory);
        Assert.Empty(forHostile.Trajectory);
        Assert.Null(Assert.Single(hostileEars.Batches).Command);
    }

    [Fact]
    public void AnUnseenWalkersStepsReachNeitherTheOtherFactionsClientNorItsQuery()
    {
        var arena = BattleScenario.Flat(distance: 12);
        var (soldier, alien) = (arena.Soldier, arena.Alien);
        alien.Controller = BattleController.Human(1);
        arena.Forget();
        arena.Stand(alien, 22, 10, 2);
        arena.Stand(soldier, 10, 10, 6);
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(arena.Campaign);
        var localEars = new Recorder();
        var hostileEars = new Recorder();
        using var local = session.Attach(PlayerId.Local, localEars);
        using var enemy = session.Attach(HostilePlayer, hostileEars);
        Assert.False(soldier.IsSpottedBy(BattleFaction.Hostile));
        var walked = local.Execute(new WalkUnit(soldier.Id, new BattlePosition(8, 10, 0)));
        Assert.Contains(walked.Events, static raised => raised is UnitStepped);
        Assert.False(soldier.IsSpottedBy(BattleFaction.Hostile));
        // The walker's own client heard the steps; the hostile client heard nothing about the soldier, and its overview lacks it.
        Assert.Contains(Assert.Single(localEars.Batches).Events, static raised => raised is UnitStepped);
        Assert.Empty(hostileEars.Batches);
        Assert.DoesNotContain(soldier.Id, enemy.Battle!.QueryBattle()!.Units.Select(static unit => unit.Id));
    }

    [Fact]
    public void ASingleLocalClientOfTheOnlySideHearsTheWholeBatchWithItsCommand()
    {
        var (_, _, session, _) = Playing();
        var ears = new Recorder();
        using var local = session.Attach(PlayerId.Local, ears);
        var command = new SelectUnit(FirstVehicle);
        var answered = local.Execute(command);
        var heard = Assert.Single(ears.Batches);
        Assert.Same(command, heard.Command);
        Assert.Same(answered.Events.Single(), Assert.Single(heard.Events));
    }
}
