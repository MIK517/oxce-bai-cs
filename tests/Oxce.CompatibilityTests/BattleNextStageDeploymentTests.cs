using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleNextStageTests;
using static Oxce.CompatibilityTests.BattleSightTests;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 7 S8b, the audit's closing tests: the aliens' facing toward the first unit, a stage that cannot place every soldier, the race from a mission site or an alien base, the alien custom
/// deployment's data and the civilians, the selection, the terrain's music and the light, the refusals the finish and the app's exit give, and the exit finishing a won multi-stage battle.
/// </summary>
public sealed class BattleNextStageDeploymentTests
{
    private const string Body = "    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n";

    private const string Data = "    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n";

    private const string FacingAlways = "\ndifficultyCoefficientOverrides:\n  aliensFacingCraftOdds: [100, 100, 100, 100, 100]\n";

    private const int Soldier = BattleState.MaximumSoldierId;

    private static Arena Stages(string extra = "", Func<string, string>? rules = null, Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, string mission = "ABORT_STAGE") =>
        Areas(mission, extraDeployments: extra, rules: rules, adjust: adjust);

    private static void Win(Arena arena)
    {
        (arena.Alien.Status, arena.Alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        Assert.True(arena.Battle.CloseFirstTurn());
    }

    private static BattleState Live(Arena arena) => arena.Campaign.GetQuery<IBattleQuery>() is CampaignBattles battles ? battles.Battle! : throw new InvalidOperationException();

    private static int Distance2d(BattlePosition from, BattlePosition to) => (int)Math.Ceiling(Math.Sqrt(BattleGeometry.HorizontalDistanceSquared(from, to)));

    private static BattleUnit[] NewAliens(BattleState copy, int oldest) =>
        [.. copy.Units.Where(unit => unit.Id > oldest && unit.OriginalFaction == BattleFaction.Hostile)];

    /// <summary>The aliens that face the craft with certainty (odds of 100) look at <paramref name="craft"/> from within 20 tiles of it.</summary>
    private static void AssertFacing(BattleUnit[] aliens, BattlePosition craft)
    {
        var near = aliens.Where(alien => Distance2d(alien.Position!.Value, craft) <= 20).ToArray();
        Assert.NotEmpty(near);
        foreach (var alien in near) Assert.Equal(BattleGeometry.DirectionTo(alien.Position!.Value, craft), alien.Direction);
    }

    [Fact]
    public void TheAliensFaceTheCraftTileWhenTheFirstUnitIsAnUnconsciousSoldierWhoseBodyCameAlong()
    {
        var arena = Stages(rules: static rules => rules + FacingAlways);
        var first = arena.Battle.Units[0];
        Assert.Equal(BattleFaction.Player, first.OriginalFaction);
        // The first unit lies knocked out in the field and his body goes on with the others; a second soldier is left to be placed.
        Xcom(arena, Soldier + 52, 11, 11);
        first.Position = null;
        first.SavedPosition = At(20, 20);
        first.Status = BattleUnitStatus.Unconscious;
        Floor(arena, 20, 20).CorpseUnitId = first.Id;
        (arena.Alien.Status, arena.Alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var oldest = arena.Battle.Units.Max(static unit => unit.Id);

        var (copy, _) = Run(arena);

        var pile = copy.CraftInventoryTile!.Value;
        Assert.Equal(pile, copy.UnitById(first.Id)!.SavedPosition);
        var aliens = NewAliens(copy, oldest);
        AssertFacing(aliens, pile);
        // The craft tile is not where the invalid position would have them look, so the test tells the two apart.
        Assert.Contains(aliens, alien => BattleGeometry.DirectionTo(alien.Position!.Value, pile) != BattleGeometry.DirectionTo(alien.Position!.Value, new BattlePosition(-1, -1, -1)));
    }

    [Fact]
    public void TheAliensFaceTheInvalidPositionWhenTheFirstUnitWentToTimeout()
    {
        var arena = Stages(rules: static rules => rules + FacingAlways);
        var first = arena.Battle.Units[0];
        // The first unit died and goes to timeout; a soldier is left to be placed.
        if (first.OriginalFaction == BattleFaction.Player) Xcom(arena, Soldier + 52, 11, 11);
        first.Status = BattleUnitStatus.Dead;
        (arena.Alien.Status, arena.Alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
        var oldest = arena.Battle.Units.Max(static unit => unit.Id);

        var (copy, _) = Run(arena);

        Assert.Null(copy.UnitById(first.Id)!.Position);
        AssertFacing(NewAliens(copy, oldest), new BattlePosition(-1, -1, -1));
    }

    [Fact]
    public void ASoldierThatCannotBePlacedMakesTheStageFailAndTheCountIsInTheText()
    {
        var arena = Stages();
        var huge = Xcom(arena, Soldier + 53, 11, 11);
        var stream = arena.Campaign.Random.State;

        // A unit as wide as the map stands on no node and has no place beside a friend (the friends are smaller).
        var failure = Assert.Throws<MapGenerationException>(() => Run(arena, prepare: copy => copy.UnitById(huge.Id)!.ArmorSize = 25));
        Assert.Equal("Map generator encountered an error: not all xcom units could be placed on the map. Placed: 1 of 2.", failure.Message);
        arena.Campaign.Random.Restore(stream);
    }

    private static MissionSiteSnapshot Site(CampaignSnapshot snapshot, string race, int id = 5) =>
        new(id, "MISSION_SCOUT", "ABORT_PLAIN", race, snapshot.World.Ufos[0].Longitude, snapshot.World.Ufos[0].Latitude, 3600) { Detected = true, InBattlescape = true };

    private static AlienBaseSnapshot AlienBase(CampaignSnapshot snapshot, string race) =>
        new(7, "ABORT_PLAIN", race, snapshot.World.Ufos[0].Longitude, snapshot.World.Ufos[0].Latitude) { Discovered = true, InBattlescape = true };

    private static string? RaceRefusal(Func<CampaignSnapshot, WorldSnapshot> world)
    {
        var arena = Stages(extra: "  - type: STAGE_NORACE\n" + Body + Data, adjust: snapshot => snapshot with { World = world(snapshot) });
        return BattleNextStage.Trial(arena.Campaign, arena.Battle, "STAGE_NORACE")?.Text;
    }

    [Fact]
    public void TheRaceComesFromTheFirstMissionSiteInTheBattlescapeEvenWithNoRaceThenFromTheAlienBase()
    {
        const string Unknown = "Map generator encountered an error: Unknown race: ";
        // A site with a race gives it; an alien base gives its own when there is no site.
        Assert.Null(RaceRefusal(static snapshot => snapshot.World with { MissionSites = [Site(snapshot, "RACE_TEST")] }));
        Assert.Null(RaceRefusal(static snapshot => snapshot.World with { AlienBases = [AlienBase(snapshot, "RACE_TEST")] }));
        // The site wins over the base, whatever the base's race.
        Assert.Null(RaceRefusal(static snapshot => snapshot.World with { MissionSites = [Site(snapshot, "RACE_TEST")], AlienBases = [AlienBase(snapshot, "NO_RACE")] }));
        // The first site in the battlescape is the only one asked, even when it has no race: the second site's is not read, and the base is.
        Assert.StartsWith(Unknown, RaceRefusal(static snapshot => snapshot.World with { MissionSites = [Site(snapshot, ""), Site(snapshot, "RACE_TEST", 6)] }), StringComparison.Ordinal);
        Assert.Null(RaceRefusal(static snapshot => snapshot.World with { MissionSites = [Site(snapshot, ""), Site(snapshot, "NO_RACE", 6)], AlienBases = [AlienBase(snapshot, "RACE_TEST")] }));
        // No site and no base: none.
        Assert.StartsWith(Unknown, RaceRefusal(static snapshot => snapshot.World), StringComparison.Ordinal);
    }

    private const string Custom = "  - type: CUSTOM_A\n    nextStage: CUSTOM_B\n  - type: CUSTOM_B\n    race: RACE_TEST\n    data: [{alienRank: 2, lowQty: 1, highQty: 1, itemSets: [[GUN, CLIP]]}]\n" +
        "  - type: CUSTOM_C\n    nextStage: CUSTOM_D\n  - type: CUSTOM_D\n";

    [Fact]
    public void TheAlienCustomDeploymentsNextStageIsDeployedWhenItHasDataAndTheStagesWhenItHasNone()
    {
        var arena = Stages(extra: Custom);
        var oldest = arena.Battle.Units.Max(static unit => unit.Id);

        // The next of the custom deployment has one alien: it replaces the stage's two.
        var (data, _) = Run(arena, prepare: static copy => copy.AlienCustomDeploy = "CUSTOM_A");
        Assert.Equal(("CUSTOM_B", 1), (data.ReinforcementsDeployment, NewAliens(data, oldest).Length));

        // The next has no data: the stage's own deployment is used.
        var (none, _) = Run(arena, prepare: static copy => copy.AlienCustomDeploy = "CUSTOM_C");
        Assert.Equal(("UFO_ALIENS", 2), (none.ReinforcementsDeployment, NewAliens(none, oldest).Length));

        // A custom deployment with no next stage leaves none, and the stage's is used.
        var (last, _) = Run(arena, prepare: static copy => copy.AlienCustomDeploy = "CUSTOM_B");
        Assert.Equal(("", "UFO_ALIENS", 2), (last.AlienCustomDeploy, last.ReinforcementsDeployment, NewAliens(last, oldest).Length));
    }

    private static string Civilians(string id, int rank, bool any = true) =>
        $"  - type: {id}\n{Body}    race: RACE_TEST\n    civilianSpawnNodeRank: {rank}\n{(any ? "    civiliansByType: {ALIEN: 1}\n" : "")}{Data}";

    [Fact]
    public void TheCiviliansAreDeployedBeforeTheAliensForAPositiveSpawnNodeRankAndAfterThemForNone()
    {
        var arena = Stages(extra: Civilians("STAGE_FIRST", 1) + Civilians("STAGE_LAST", 0) + Civilians("STAGE_NONE", 0, any: false));
        var oldest = arena.Battle.Units.Max(static unit => unit.Id);
        var start = arena.Campaign.Random.State;

        var (before, _) = Run(arena, stage: "STAGE_FIRST");
        // The civilian takes a unit ID whether or not it finds a place, so the aliens' first ID tells the order.
        var aliens = NewAliens(before, oldest);
        Assert.Equal(2, aliens.Length);
        Assert.Equal(oldest + 2, aliens.Min(static alien => alien.Id));

        arena.Campaign.Random.Restore(start);
        var (after, _) = Run(arena, stage: "STAGE_LAST");
        var withCivilian = arena.Campaign.Random.State;
        aliens = NewAliens(after, oldest);
        Assert.Equal(2, aliens.Length);
        Assert.Equal(oldest + 1, aliens.Min(static alien => alien.Id));
        // The civilian after the aliens draws too: the stage with none leaves the stream elsewhere.
        arena.Campaign.Random.Restore(start);
        Run(arena, stage: "STAGE_NONE");
        Assert.NotEqual(withCivilian, arena.Campaign.Random.State);
    }

    [Fact]
    public void WhenTheSelectedSoldierIsOutTheSelectionMovesToTheUnitThatWasPlaced()
    {
        var arena = Stages();
        // The only soldier of the old stage is knocked out; a unit with no soldier (a vehicle) is the one X-COM has left.
        var vehicle = Xcom(arena, Soldier + 54, 11, 11);
        arena.Soldier.Status = BattleUnitStatus.Unconscious;
        arena.Battle.SelectedUnitId = arena.Soldier.Id;

        var (copy, _) = Run(arena);

        Assert.NotNull(copy.UnitById(vehicle.Id)!.Position);
        Assert.Equal(vehicle.Id, copy.SelectedUnitId);
    }

    [Fact]
    public void TheTerrainsMusicIsUsedWhenTheStageHasNoneAndTheLightFollowsTheShade()
    {
        var arena = Stages(extra: "  - type: STAGE_SHADE\n" + Body + "    race: RACE_TEST\n    shade: 3\n" + Data, rules: static rules =>
            Replaced(rules, "  - name: TEST_TERRAIN\n", "  - name: TEST_TERRAIN\n    music: [TERRAIN_TRACK]\n"));

        var (copy, _) = Run(arena, stage: "STAGE_SHADE");

        Assert.Equal(("TERRAIN_TRACK", 3), (copy.Music, copy.GlobalShade));
        // The sun's light is 15 less the shade on a tile with no roof; the units' own light is not dimmer.
        var top = copy.Map.TileIndex(new BattlePosition(0, 0, 1));
        Assert.Equal(12, copy.Map.Light(top, BattleLightLayer.Ambient));
        // A deployment with no shade has the invalid -1 as its shade, which the reference copies as it is: the light is 16.
        var (dark, _) = Run(arena);
        Assert.Equal(-1, dark.GlobalShade);
        Assert.Equal(16, dark.Map.Light(top, BattleLightLayer.Ambient));
    }

    [Fact]
    public void WithoutTheTerrainFilesTheTrialAndTheFinishRefuseWithTheNamedCodeAndTheExitSavesNothingNew()
    {
        var arena = Stages();
        Win(arena);
        var real = arena.Campaign.BattleTerrainFiles;
        arena.Campaign.BattleTerrainFiles = null;
        try
        {
            Assert.Equal("battle.no-terrain-files", BattleNextStage.Trial(arena.Campaign, arena.Battle, "UFO_ALIENS")!.Code);
            Assert.Equal("battle.no-terrain-files", Refusal(arena.Campaign.Execute(new FinishBattle())));
            Assert.Equal(BattleHostReasons.NoTerrainFiles.Text, HostSaveGuard.FinishPendingBattle(arena.Campaign));
            Assert.Same(arena.Battle, Live(arena));
        }
        finally
        {
            arena.Campaign.BattleTerrainFiles = real;
        }
    }

    [Fact]
    public void AStateThePortCannotCarryRefusesTheFinishAsAGenerationFailureWithNothingChanged()
    {
        var arena = Stages();
        Win(arena);
        var real = arena.Campaign.BattleTerrainFiles!;
        var before = arena.Campaign.Capture();
        var stream = arena.Campaign.Random.State;
        arena.Campaign.BattleTerrainFiles = new BrokenFiles();
        try
        {
            var result = arena.Campaign.Execute(new FinishBattle());
            Assert.Equal("battle.generation-failed", Refusal(result));
            Assert.Contains("The next stage cannot be generated: broken terrain files", result.Events.OfType<CampaignActionBlocked>().Single().Reason, StringComparison.Ordinal);
        }
        finally
        {
            arena.Campaign.BattleTerrainFiles = real;
        }
        Assert.Equivalent(before, arena.Campaign.Capture(), strict: true);
        Assert.Equal(stream, arena.Campaign.Random.State);
        Assert.Same(arena.Battle, Live(arena));
    }

    [Fact]
    public void TheExitFinishesAWonMultiStageBattleIntoTheNextStagesBriefingAndTheSaveHoldsIt()
    {
        var arena = Stages();
        Win(arena);

        Assert.Null(HostSaveGuard.FinishPendingBattle(arena.Campaign));

        var next = Live(arena);
        Assert.NotSame(arena.Battle, next);
        Assert.Equal((BattlePhase.Briefing, "UFO_ALIENS"), (next.Phase, next.MissionType));
        var saved = arena.Campaign.Capture().Battle!;
        Assert.Equal(("UFO_ALIENS", 0), (saved.MissionType, saved.Turn));
        // Nothing is left to finish: a second exit has no outcome pending.
        Assert.Null(HostSaveGuard.FinishPendingBattle(arena.Campaign));
    }

    private sealed class BrokenFiles : IBattleTerrainFiles
    {
        public ReadOnlyMemory<byte>? Read(string virtualPath) => throw new InvalidOperationException("broken terrain files");
    }
}
