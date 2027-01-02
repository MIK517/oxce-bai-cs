using System.Text.Json;
using Oxce.Core.Compatibility;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 1 S7 acceptance: deployment requests of the staged installation's saves generate battles headlessly
/// through <c>StartBattle</c>, with the installation's own terrain files. Every battle passes
/// <see cref="BattleState.Validate"/> and its fixed-seed structure is pinned: terrain, map script, size, the blocks per
/// 10x10 cell, units per faction (all placed) and route nodes. The Rosigma <c>Early.sav</c> terror landing is the
/// first acceptance scenario; the vanilla UFO and TFTD landings are staged by a headless player that sends a manned
/// craft to the first landed or crashed UFO or mission site it sees, and the base defenses by a retaliation UFO staged
/// to reach the save's first base. Malformed terrain files refuse the battle with the file's path and leave the request pending.
/// Phase 7 branch 2 S6: each acceptance battle, written by the battle save module, reloads with the same saved and derived
/// state and the same viewer overviews.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateBattleGenerationTests
{
    private static readonly string[] DoorsOpened = ["CULTA/FARM", "ISLAND/ISLAND_TERROR", "MSUNK/THREEBIG", "PORT/PORT_TERROR", "XBASE/XBASE", "XBASES/BASE_DRILL"];

    // The loaded save each campaign came from, which a loaded rewrite writes over.
    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CampaignState, OxceSaveDocument> Sources = [];

    // A day of a real mod costs too much with every five-second tick on a shadow (ADR 0058).
    public PrivateBattleGenerationTests() => CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;

    private static readonly (string Master, string AddOn, string Family)[] Families =
    [
        ("xcom1", "-", "vanilla-ufo"), ("xcom2", "-", "vanilla-tftd"), ("40k", "40k_ROSIGMA_edits", "modded/rosigma"),
    ];

    /// <summary>The fixed-seed structure of a generated battle; <c>Blocks</c> lists the block of each 10x10 cell, row by row.</summary>
    internal sealed record BattleShape(string Request, string Terrain, string Script, string Size, string Blocks, int Player,
        int Hostile, int Neutral, int Nodes);

    /// <summary>
    /// The first acceptance scenario's battle (<see cref="PrivateBattleGenerationRosigmaEarlyTests"/>, a class of its own so that its ten turns on a 60x60x8 map play beside the
    /// other battles).
    /// </summary>
    internal static void AssertRosigmaEarlyTerrorLandingGeneratesTheFirstAcceptanceBattle()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        WithFamily(installation, "modded/rosigma", loaded =>
        {
            var campaign = LoadSave(loaded, "modded/rosigma", "Early.sav");
            var (ticks, request, _) = RunToDeployment(campaign, dispatch: false);
            Assert.Equal(6290, ticks);
            Assert.NotNull(request);
            var battle = Start(campaign);
            Assert.Equal(new BattleShape("STR_TERROR_MISSION/STR_TERROR_MISSION/STR_SLAANESH_CULT_EARLY/MissionSite",
                "INDUSTRIALURBANDIO", "INDUSTRIALURBANDIO", "60x60x8",
                "INDUSTRIALURBANCULTROADRAILNS,IMPULSOR,INDUSTRIALURBANCULT34B,INDUSTRIALURBANCULT14,INDUSTRIALURBANCULT14,INDUSTRIALURBANCULT32E," +
                "INDUSTRIALURBANCULTROADRAILNS,IMPULSOR,INDUSTRIALURBANCULT05,INDUSTRIALURBANCULT30C,INDUSTRIALURBANCULT15,INDUSTRIALURBANCULT34," +
                "INDUSTRIALURBANCULTROADRAILNS,INDUSTRIALURBANCULT33B,INDUSTRIALURBANCULT12B,INDUSTRIALURBANCULT34,INDUSTRIALURBANCULT21,INDUSTRIALURBANCULT10A," +
                "INDUSTRIALURBANCULTROADRAILNS,INDUSTRIALURBANCULT33F,INDUSTRIALURBANCULT14,INDUSTRIALURBANCULTDIO19,INDUSTRIALURBANCULT32E,INDUSTRIALURBANCULT15," +
                "INDUSTRIALURBANCULTROADRAILNS,INDUSTRIALURBANCULT30C,INDUSTRIALURBANCULT14A,INDUSTRIALURBANCULT08,INDUSTRIALURBANCULT33,INDUSTRIALURBANCULT33F," +
                "INDUSTRIALURBANCULTROADRAILNS,INDUSTRIALURBANCULT09,INDUSTRIALURBANCULT34,INDUSTRIALURBANCULT09,INDUSTRIALURBANCULT04,INDUSTRIALURBANCULT10A",
                10, 22, 10, 397), Shape(request!, battle));
            // The ten soldiers on board, each of them on the map; the player sees its own side only.
            Assert.Equal(request!.Soldiers.Order(), battle.Units.Where(static unit => unit.SoldierId is not null).Select(static unit => unit.SoldierId!.Value).Order());
            Assert.Equal(10, campaign.GetQuery<IBattleQuery>()!.QueryBattle(BattleViewer.LocalPlayer)!.Units.Count);
            // The campaign holds for the battle, which can be saved from the start (Phase 7 branch 3).
            Assert.Null(campaign.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest());
            Assert.Equal(BattleHostReasons.BattleInProgress.Text, Blocked(campaign.Execute(new AdvanceCampaignTime(1))));
            Assert.Null(campaign.QuerySaveRefusal());
            AssertReloads(loaded, campaign, battle);
            // The first acceptance scenario's battle plays ten turns and is aborted (S11; the outcome itself is the ADR-recorded oracle's work, see the status doc's "Not done").
            Assert.Null(AssertPlaysOrIsRefusedAtTheBriefing(loaded, campaign, battle));
        });
    }

    /// <summary>
    /// The staged landings' pinned structure. Each landing plays in a class of its own (<see cref="PrivateBattleGenerationStagedTests"/>), so the landings play in parallel;
    /// <see cref="EveryStagedBattleHasAClassThatPlaysIt"/> checks that each of them has one.
    /// </summary>
    internal static readonly Dictionary<(string Family, string Save), BattleShape> StagedLandings = new()
    {
        // A farm landing: BARN object 7 has tile type 10, which nothing turns into (S7).
        [("vanilla-ufo", "Begining.sav")] = new("STR_UFO_GROUND_ASSAULT/STR_MEDIUM_SCOUT/STR_SECTOID/Ufo", "CULTA", "FARM", "40x40x4",
            "CULTA09,CULTA04,CULTA07,CULTA02,CULTA03,CULTA08,CULTA10,CULTA04,CULTA15,UFO_110,PLANE,CULTA11,CULTA13,CULTA18,PLANE,CULTA01",
            8, 4, 0, 56),
        [("vanilla-tftd", "Begining.sav")] = new("STR_ISLAND_TERROR/STR_ISLAND_TERROR/STR_GILLMAN/MissionSite", "ISLAND", "ISLAND_TERROR", "50x50x4",
            "ISLAND06,ISLAND06,ISLAND12,ISLAND08,ISLAND08,ISLAND06,ISLAND06,TRITON,ISLAND02,ISLAND02,ISLAND14,ISLAND14,TRITON,ISLAND02,ISLAND02," +
            "ISLAND10,ISLAND04,ISLAND04,ISLAND05,ISLAND05,ISLAND07,ISLAND04,ISLAND04,ISLAND05,ISLAND05", 8, 21, 12, 97),
        [("vanilla-tftd", "IronMode.sav")] = new("STR_UFO_GROUND_ASSAULT/STR_ESCORT/STR_GILLMAN/Ufo", "MSUNK", "THREEBIG", "50x50x4",
            "MSUNK12,MSUNK13,MSUNK07,MSUNK02,MSUNK02,MSUNK04,MSUNK04,TRITON,MSUNK02,MSUNK02,MSUNK04,MSUNK04,TRITON,MSUNK10,MSUNK10," +
            "UFO02,MSUNK07,MSUNK10,MSUNK05,MSUNK05,MSUNK13,MSUNK11,MSUNK13,MSUNK05,MSUNK05", 8, 7, 0, 141),
        [("vanilla-tftd", "Middle.sav")] = new("STR_PORT_TERROR/STR_PORT_TERROR/STR_GILLMAN/MissionSite", "PORT", "PORT_TERROR", "50x50x4",
            "PORT18,PORT18,PORT20,PORT20,PORT09,PORT18,PORT18,PORT20,PORT20,PORT03,PORT13,PORT17,PORT17,TRITON,PORT08," +
            "PORT11,PORT17,PORT17,TRITON,PORT02,PORT15,PORT11,PORT15,PORT12,PORT07", 2, 20, 16, 169),
        [("modded/rosigma", "Middle.sav")] = new("STR_UFO_GROUND_ASSAULT/STR_LARGE_SCOUT_BRIDGED_TOWERS/STR_TZEENTCH_MUTANT_CULT/Ufo",
            "PLAINSSAND", "PLAINS", "40x40x9",
            "PLAINS05,PLAINS07,PLAINS08,IMPULSOR,CH02BRIDGEDTOWERS,CH02BRIDGEDTOWERS,PLAINS08,IMPULSOR," +
            "CH02BRIDGEDTOWERS,CH02BRIDGEDTOWERS,PLAINS11,PLAINS11,PLAINS01,PLAINS06,PLAINS11,PLAINS11", 9, 16, 0, 76),
    };

    /// <summary>The staged base defenses' pinned structure, each played in a class of its own as the landings are.</summary>
    internal static readonly Dictionary<(string Family, string Save), BattleShape> StagedBaseDefenses = new()
    {
        [("vanilla-ufo", "Middle.sav")] = new("STR_BASE_DEFENSE//STR_SECTOID/Base", "XBASE", "XBASE", "60x60x2",
            "XBASE_16,XBASE_17,XBASE_16,XBASE_17,XBASE_16,XBASE_17,XBASE_18,XBASE_19,XBASE_18,XBASE_19,XBASE_18,XBASE_19,XBASE_00,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20," +
            "XBASE_01,XBASE_07,XBASE_02,XBASE_03,XBASE_04,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_20", 2, 16, 0, 111),
        [("vanilla-tftd", "IronMode.sav")] = new("STR_BASE_DEFENSE//STR_AQUATOID/Base", "XBASES", "BASE_DRILL", "60x60x4",
            "XBASES16,XBASES17,XBASES16,XBASES17,XBASES16,XBASES17,XBASES18,XBASES19,XBASES18,XBASES19,XBASES18,XBASES19,XBASES20,XBASES20,XBASES00,XBASES20,XBASES20,XBASES20," +
            "XBASES20,XBASES03,XBASES01,XBASES07,XBASES02,XBASES04,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20,XBASES20", 8, 25, 0, 132),
        [("modded/rosigma", "Early.sav")] = new("STR_BASE_DEFENSE//STR_TZEENTCH_MUTANT_CULT/Base", "XBASE", "XBASE", "60x60x4",
            "XBASE_16,XBASE_17,XBASE_16,XBASE_17,XBASE_16,XBASE_17,XBASE_18,XBASE_19,XBASE_18,XBASE_19,XBASE_18,XBASE_19,XBASE_16,XBASE_17,XBASE_00,XBASE_20,XBASE_20,XBASE_20," +
            "XBASE_18,XBASE_19,XBASE_01,XBASE_07,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_02,XBASE_03,XBASE_20,XBASE_20,XBASE_20,XBASE_20,XBASE_04,XBASE_20,XBASE_20,XBASE_20", 9, 31, 0, 616),
    };

    /// <summary>A staged landing of <see cref="StagedLandings"/> generates a validated battle with its pinned structure, reloads and plays.</summary>
    internal static void AssertStagedLanding(string family, string save) => AssertShape(StagedLandings, "private-battle-landings.json", (family, save), (loaded, key) =>
    {
        var campaign = LoadSave(loaded, key.Family, key.Save);
        var (_, request, stop) = RunToDeployment(campaign, dispatch: true);
        Assert.True(request is not null, $"{key.Family}/{key.Save} stopped without a deployment request: {stop}");
        return (campaign, request);
    });

    /// <summary>A staged base defense of <see cref="StagedBaseDefenses"/> generates a validated battle with its pinned structure, reloads and plays.</summary>
    internal static void AssertStagedBaseDefense(string family, string save) => AssertShape(StagedBaseDefenses, "private-battle-base-defenses.json", (family, save), (loaded, key) =>
    {
        var (campaign, request, events) = StageBaseAttack(loaded, LoadSave(loaded, key.Family, key.Save));
        Assert.True(request is not null, $"{key.Family}/{key.Save}: {string.Join(", ", events)}");
        return (campaign, request);
    });

    /// <summary>Every staged landing and base defense is played by exactly one class of <see cref="PrivateBattleGenerationStagedTests"/>, and every such class plays one of them.</summary>
    [Fact]
    public void EveryStagedBattleHasAClassThatPlaysIt()
    {
        var played = typeof(PrivateBattleGenerationStagedTests).Assembly.GetTypes()
            .Where(static type => type.IsSubclassOf(typeof(PrivateBattleGenerationStagedTests)) && !type.IsAbstract)
            .Select(static type => (PrivateBattleGenerationStagedTests)Activator.CreateInstance(type)!)
            .Select(static test => (test.BaseDefense, test.Family, test.Save))
            .Order().ToArray();
        var staged = StagedLandings.Keys.Select(static key => (false, key.Family, key.Save))
            .Concat(StagedBaseDefenses.Keys.Select(static key => (true, key.Family, key.Save))).Order().ToArray();
        Assert.Equal(staged, played);
    }

    /// <summary>
    /// Phase 7 branch 5 S11: none of branch 1's battles is a crashed UFO's, so the farm landing of UFO <c>Begining.sav</c> is staged as one: the landed UFO of the
    /// deployment request is crashed before the battle starts (the same site, the same deployment; the deployment request was made for the landing, so the battle keeps
    /// the landing's mission type, which the reference never pairs with a crashed UFO). The generator explodes the UFO's power sources (<c>explodePowerSources</c>) before the
    /// briefing. Every seed tried leaves no live alien, so the briefing ends in the aliens' crash (the outcome is recorded) and nothing is played, fired or
    /// reloaded; a seed that plays on would run the briefing and the first turn, as the other battles do (with no reload check: no reference save exists before the battlescape's
    /// constructor has finished the units a blast took out).
    /// </summary>
    [Fact]
    public void ACrashedUfoStagedFromTheCorpusGeneratesWithItsPowerSourcesExploded()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        WithFamily(installation, "vanilla-ufo", loaded =>
        {
            var landed = LoadSave(loaded, "vanilla-ufo", "Begining.sav");
            var (_, request, stop) = RunToDeployment(landed, dispatch: true);
            Assert.True(request is not null, $"The farm landing stopped without a deployment request: {stop}");
            var snapshot = landed.Capture();
            Assert.Contains(snapshot.World.Ufos, static ufo => ufo.Status == UfoStatus.Landed);
            var crashed = snapshot with
            {
                World = snapshot.World with { Ufos = [.. snapshot.World.Ufos.Select(static ufo => ufo.Status == UfoStatus.Landed ? ufo with { Status = UfoStatus.Crashed } : ufo)] },
            };
            // A blast of 180 to 250 in a radius of 10 takes the aliens beside it out, and a battle with no live alien is refused at the briefing (a ported rule, and the
            // outcome of every seed tried here for this farm): the briefing either ends in the crash for that or plays on.
            var generated = 0;
            var played = false;
            for (var seed = 17; seed < 25 && !played; seed++)
            {
                var campaign = CampaignState.Restore(crashed, loaded.Content, new SplitMix64RandomSource((ulong)seed));
                campaign.BattleTerrainFiles = loaded.Files;
                if (Sources.TryGetValue(landed, out var source)) Sources.AddOrUpdate(campaign, source);
                var battle = Start(campaign);
                // explodePowerSources: each source goes off at 75 percent with its own power and a radius of 10; the generated battle keeps the blasts it raised.
                var blasts = battle.Events.Of<BattleExploded>();
                if (blasts.Count == 0) continue;
                generated++;
                Assert.All(blasts, static blast => Assert.True(blast.Radius > 0 && blast.Power > 0));
                Assert.False(battle.HasPendingStates);
                // (No AssertReloads here: a unit a blast took out is the battlescape's to finish, so a reload before the briefing finishes it, as the reference's constructor
                // does, and the nodes it makes dangerous differ from the generated battle's. The briefing and first turn resolve it before the save.)
                var refusal = AssertPlaysOrIsRefusedAtTheBriefing(loaded, campaign, battle, " (crashed UFO)");
                Assert.True(refusal is null or AliensCrash, $"Seed {seed}: {refusal}");
                played = refusal is null;
            }
            Assert.True(generated > 0, "No seed exploded a power source.");
        });
    }

    /// <summary>
    /// handleBaseDefense's gate: TFTD <c>Middle.sav</c>'s two soldiers are on the Triton, which is out, and the base has no
    /// vehicles, so the attack destroys the base (BaseDestroyedState) and no battle starts.
    /// </summary>
    [Fact]
    public void AnUndefendedBaseIsDestroyedWithoutABattle()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        WithFamily(installation, "vanilla-tftd", loaded =>
        {
            var (campaign, request, events) = StageBaseAttack(loaded, LoadSave(loaded, "vanilla-tftd", "Middle.sav"));
            Assert.Null(request);
            Assert.Contains(events, static evt => evt is BaseDestroyed);
            Assert.Null(campaign.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest());
        });
    }



    [Fact]
    public void MalformedTerrainFilesRefuseTheBattleWithTheirPathAndLeaveTheRequestPending()
    {
        var installation = TestFixtures.RequirePrivateInstallation();
        WithFamily(installation, "modded/rosigma", loaded =>
        {
            // The files a good generation reads: a map block's MAP and RMP and a terrain data set's MCD.
            var good = LoadSave(loaded, "modded/rosigma", "Early.sav");
            RunToDeployment(good, dispatch: false);
            var reads = new RecordingFiles(loaded.Files);
            good.BattleTerrainFiles = reads;
            Start(good);
            var map = reads.Paths.First(static path => path.StartsWith("MAPS/", StringComparison.Ordinal));
            var block = map["MAPS/".Length..^".MAP".Length];
            var dataSet = reads.Paths.First(static path => path.StartsWith("TERRAIN/", StringComparison.Ordinal));
            foreach (var (path, change, reason) in new (string, Func<byte[], byte[]?>, string)[]
            {
                ($"ROUTES/{block}.RMP", static _ => null, $"Terrain file ROUTES/{block}.RMP is missing."),
                (dataSet, static _ => null, $"Terrain file {dataSet} is missing."),
                // A whole MAP twice as long as its block (the header is length, width, height), and one cut after its header.
                (map, static bytes => [(byte)(bytes[0] * 2), bytes[1], bytes[2], .. bytes.AsSpan(3), .. bytes.AsSpan(3)],
                    $"Map block is not of the size specified {map} is "),
                (map, static bytes => bytes[..3], $"Invalid MAP file: {map}:"),
            })
            {
                var campaign = LoadSave(loaded, "modded/rosigma", "Early.sav");
                RunToDeployment(campaign, dispatch: false);
                campaign.BattleTerrainFiles = new AlteredFiles(loaded.Files, path, change);
                var before = campaign.Capture();
                var events = campaign.Execute(new StartBattle()).Events;
                Assert.True(events is [CampaignActionBlocked], $"{path} did not refuse the battle ({reason}).");
                var blocked = (CampaignActionBlocked)events[0];
                Assert.Equal(BattleHostReasons.GenerationFailedCode, blocked.Code);
                Assert.StartsWith(reason, blocked.Reason, StringComparison.Ordinal);
                Assert.Equivalent(before, campaign.Capture(), strict: true);
                Assert.NotNull(campaign.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest());
            }
        });
    }

    private sealed class RecordingFiles(IBattleTerrainFiles inner) : IBattleTerrainFiles
    {
        public List<string> Paths { get; } = [];

        public ReadOnlyMemory<byte>? Read(string virtualPath)
        {
            Paths.Add(virtualPath);
            return inner.Read(virtualPath);
        }
    }

    private sealed class AlteredFiles(IBattleTerrainFiles inner, string path, Func<byte[], byte[]?> change) : IBattleTerrainFiles
    {
        public ReadOnlyMemory<byte>? Read(string virtualPath) => virtualPath != path ? inner.Read(virtualPath)
            : inner.Read(virtualPath) is { } data && change(data.ToArray()) is { } changed ? changed : (ReadOnlyMemory<byte>?)null;
    }

    internal sealed record LoadedFamily(RuntimeContent Content, OxceSaveLoadOptions Options, IBattleTerrainFiles Files);

    internal static void WithFamily(string installation, string family, Action<LoadedFamily> test, InputValidationMode mode = InputValidationMode.Strict)
    {
        var (master, addOn, _) = Families.Single(candidate => candidate.Family == family);
        var cacheDirectory = Directory.CreateTempSubdirectory("oxce-private-battle-cache-");
        try
        {
            var request = InstallationLoadRequest.ForMasterAndAddOn(installation, master, addOn, new("Extended", "8.6.1.0"), mode);
            var loaded = InstallationContentLoader.Load(request, new() { Cache = new() { DirectoryPath = cacheDirectory.FullName } },
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(loaded.IsSuccess, loaded.DescribeFailure());
            var options = new OxceSaveLoadOptions(request.MasterId, request.ActiveMods.ToHashSet(StringComparer.Ordinal),
                new YamlReadOptions { MaxBytes = 32 * 1024 * 1024, MaxNodes = 2_000_000 });
            test(new LoadedFamily(loaded.Content!, options, new VirtualBattleTerrainFiles(loaded.VirtualFiles!)));
        }
        finally { cacheDirectory.Delete(recursive: true); }
    }

    internal static CampaignState LoadSave(LoadedFamily loaded, string family, string save)
    {
        var file = TestFixtures.RepositoryPath("fixtures", "private", "saves", family, "early", save);
        var load = OxceSaveAdapter.LoadFile(file, loaded.Content, new SplitMix64RandomSource(17), loaded.Options);
        var campaign = load.Campaign;
        campaign.BattleTerrainFiles = loaded.Files;
        Sources.Add(campaign, load.Source);
        return campaign;
    }

    /// <summary>
    /// Phase 7 branch 2 S6 acceptance: the generated battle, at the first turn <c>startFirstTurn</c> would give it (the
    /// campaign saves no battle before it), written by the battle save module through the campaign's loaded rewrite,
    /// passes the conformance reader and reloads with the same saved state (as the load sets it: resetUnitTiles'
    /// visibility), the same derived deployment and the same overview for every viewer. <see cref="BattleOverview.Revision"/>
    /// is the port's change counter, which a restore counts from its own changes (the plan's "State the reference does not
    /// save"), so both sides set it to 0. Equivalence ignores the order of collections, so the module's writes of both
    /// snapshots are compared as text too (the order of units, items, nodes and every per-side or per-index list).
    /// </summary>
    internal static void AssertReloads(LoadedFamily loaded, CampaignState campaign, BattleState battle)
    {
        var snapshot = campaign.Capture();
        snapshot = snapshot with { Battle = snapshot.Battle! with { Turn = 1 } };
        var text = OxceSaveAdapter.EmitLoadedCampaign(snapshot, Sources.TryGetValue(campaign, out var source) ? source
            : throw new InvalidOperationException("The campaign was not loaded by LoadSave."));
        BattleSaveConformance.CheckSave(text);
        var reloaded = OxceSaveAdapter.Load(text, "battle.sav", loaded.Content, new SplitMix64RandomSource(17),
            loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign;
        var expected = BattleSaveUnitTests.SightFree(WithoutUnsavedSlotPositions(BattleSaveUnitTests.Loaded(snapshot.Battle!)));
        var actual = BattleSaveUnitTests.SightFree(reloaded.Capture().Battle!);
        Assert.Equivalent(expected, actual, strict: true);
        Assert.Equal(BattleSaveRootTests.Emit(OxceBattleSave.Write(expected)), BattleSaveRootTests.Emit(OxceBattleSave.Write(actual)));
        var restored = BattleScenario.Battle(reloaded);
        Assert.Equal(battle.DeploymentId, restored.DeploymentId);
        foreach (var faction in Enum.GetValues<BattleFaction>())
        {
            var viewer = new BattleViewer(faction);
            var before = battle.Overview(viewer);
            var after = restored.Overview(viewer);
            Assert.Equivalent(before with { Turn = 1, Revision = 0, Phase = BattlePhase.InProgress, Units = [] }, after with { Revision = 0, Units = [] }, strict: true);
            // The load's field of view spots units the generated battle's viewers had not seen: it only adds to the units they see.
            Assert.All(before.Units, unit => Assert.Contains(unit, after.Units));
        }
        Assert.Null(reloaded.QuerySaveRefusal());
    }

    /// <summary>What <see cref="AssertPlaysOrIsRefusedAtTheBriefing"/> returns for a battle whose aliens all died in the crash.</summary>
    private const string AliensCrash = "aliens-crash";

    /// <summary>
    /// Phase 7 branch 3 S7 acceptance: the generated battle passes the briefing, the pre-battle inventory and
    /// <c>startFirstTurn</c> through the screens on one stack, is shown in the battlescape for the local player, is saved
    /// (the first-turn restriction is retired) and reloaded into the battlescape directly. A client of another faction sees
    /// only its own side's units and the units its side spotted.
    /// </summary>
    internal static string? AssertPlaysOrIsRefusedAtTheBriefing(LoadedFamily loaded, CampaignState campaign, BattleState battle, string staged = "", int turns = 10)
    {
        var label = battle.TerrainId + "/" + battle.MapScriptId + staged;
        var context = Context(campaign, loaded.Options.ActiveMods.Contains("xcom2"));
        Assert.True(context.Open("Target", "Craft"));
        ScreenHarness.LayerTop<BriefingState>(context.Screens);
        Press(context.Screens, 13);
        // A refusal of a later branch (gravity, scripts) leaves the battle in its briefing with the code on the screen; it still saves and reloads into the briefing.
        // No live alien after the spawns ends the battle in the aliens' crash (the outcome is recorded and the crash window shows): the briefing holds, and the battle is not saved.
        if (battle.PendingOutcome is { Crash: true })
        {
            Assert.Equal(BattlePhase.Briefing, battle.Phase);
            Assert.IsType<AliensCrashState>(context.Screens.Top);
            Assert.NotNull(campaign.QuerySaveRefusal());
            // The crash is the outcome: the battle is finished (S9) like any other, with its debriefing checked.
            FinishTheBattle(loaded, label, campaign, battle);
            return AliensCrash;
        }
        if (ScreenHarness.IsLayerTop<InfoboxState>(context.Screens))
            return AssertRefusedAtTheBriefing(loaded, campaign, battle, ScreenHarness.LayerTop<InfoboxState>(context.Screens));
        Assert.Equal(BattlePhase.Inventory, battle.Phase);
        Press(context.Screens, 27);
        // The first turn's screen over the battlescape; a key closes it.
        ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Press(context.Screens, 27);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal((BattlePhase.InProgress, 1), (battle.Phase, battle.Turn));
        AssertShown(context, battle);
        AssertOtherSidesSeeOnlyTheirOwn(campaign, battle);
        // Phase 7 branch 4 S11: after the first turn a soldier leaves along a computed path, turns, kneels and stands, and a soldier opens a door
        // where one is in reach; only a refusal named by a later branch may stop the walk. Every viewer still sees only its own discoveries.
        var outcome = BattleAcceptanceDriver.Walk(context, battle);
        Assert.NotNull(outcome);
        Assert.True(outcome!.Refusal is null, "Every walk is refused: " + outcome.Refusal);
        Assert.True(outcome.Steps > 0 && outcome.To != outcome.From);
        Assert.True(outcome.Turned && outcome.KneltAndStood, $"The soldier turned {outcome.Turned} and knelt and stood {outcome.KneltAndStood}.");
        var door = BattleAcceptanceDriver.OpenDoor(context, battle);
        BattleAcceptanceDriver.Record(label, outcome, door);
        // A UFO door opens on each of the six maps today.
        if (staged.Length == 0 && DoorsOpened.Contains(label)) Assert.NotNull(door);
        // Phase 7 branch 5 S11: a soldier fires its weapon (at a spotted unit, or at a discovered tile when none is spotted) and throws a primed grenade
        // where the battle has one; the damage, deaths and destroyed terrain follow the rules and the battle still validates, saves and reloads.
        var hadFirearm = BattleAcceptanceCombat.HasFirearm(battle);
        var hadGrenade = BattleAcceptanceCombat.HasGrenade(battle);
        var fight = BattleAcceptanceCombat.Fight(label, context, campaign, battle);
        Assert.True(fight.Shot is not null || !hadFirearm, $"No soldier fired: {fight.ShotRefusal}");
        Assert.True(fight.Shot is null || fight.ShotCount > 0);
        // A grenade is thrown; only a refusal that names a later branch's rule (not the harness's own "no prime line" or "no discovered tile") excuses a battle that threw none.
        Assert.True(fight.Throw is not null || !hadGrenade || fight.ThrowRefusal is { } later && later.StartsWith("battle.", StringComparison.Ordinal) && later.EndsWith("-unsupported", StringComparison.Ordinal),
            $"{label}: a battle with a grenade threw none: {fight.ThrowRefusal}");
        battle.Validate();
        AssertOtherSidesSeeOnlyTheirOwn(campaign, battle);
        // The battle is saved as it is on turn 1 and reloads straight into the battlescape.
        Assert.Null(campaign.QuerySaveRefusal());
        var text = OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), Sources.TryGetValue(campaign, out var source) ? source
            : throw new InvalidOperationException("The campaign was not loaded by LoadSave."));
        BattleSaveConformance.CheckSave(text);
        var reloaded = OxceSaveAdapter.Load(text, "battle.sav", loaded.Content, new SplitMix64RandomSource(17),
            loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign;
        var restored = BattleScenario.Battle(reloaded);
        Assert.Equal((BattlePhase.InProgress, 1), (restored.Phase, restored.Turn));
        var again = Context(reloaded, loaded.Options.ActiveMods.Contains("xcom2"));
        Assert.True(again.Open());
        Assert.IsType<BattlescapeState>(again.Screens.Top);
        Assert.Equal(1, again.Screens.Count);
        AssertShown(again, restored);
        AssertOtherSidesSeeOnlyTheirOwn(reloaded, restored);
        // The reload computes the same lighting, field of view and spotting every viewer sees, and the battle still validates.
        restored.Validate();
        // Only a battle in which a shot, a throw or a blow was made may find tiles on a reload (the reference's reload runs a field of view from every unit at once, where a live blast's
        // updates only its radius); the strict check of branch 4's walk and door stays for the others, and the tiles found are recorded.
        var discovered = BattleAcceptanceDriver.AssertSameSight(campaign, reloaded, restored, mayDiscoverMore: fight.Shot is not null || fight.Throw is not null || fight.Strike is not null);
        BattleAcceptanceCombat.RecordReloadDiscovered(label, discovered);
        BattleAcceptanceDriver.Measure(label, reloaded, restored);
        foreach (var faction in Enum.GetValues<BattleFaction>())
        {
            // The load looks from every unit at once: it keeps what the viewers saw and may add what a walk past tired opponents did not show them.
            var kept = restored.Overview(new BattleViewer(faction)).Units;
            Assert.All(battle.Overview(new BattleViewer(faction)).Units, unit => Assert.Contains(unit, kept));
        }
        // Phase 7 branch 6 S28: the player ends turns (the AI plays the hostile side) until the outcome is pending or for ten turns; each turn validates, filters its events per viewer and
        // passes to the player; the battle saves and reloads at a player's turn and goes on; the hostile side as a second player slot gets the turn.
        var played = BattleAcceptanceTurns.Play(label, context, campaign, battle, turns: turns, reload: live =>
            OxceSaveAdapter.Load(OxceSaveAdapter.EmitLoadedCampaign(live.Capture(), Sources.TryGetValue(live, out var from) ? from : throw new InvalidOperationException("The campaign was not loaded by LoadSave.")), "turns.sav", loaded.Content, new SplitMix64RandomSource(17),
                loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign, secondSlot: true);
        Assert.True(played.Turns > 0 || played.Stopped is not null, $"{label}: no turn was played and none was refused.");
        // Phase 7 branch 7 S11: the battle is aborted when no outcome is pending and finished; the debriefing's state is checked and its save reads back.
        FinishTheBattle(loaded, label, campaign, battle);
        return null;
    }

    /// <summary>Finishes the played battle (aborting it when it has no outcome yet), writing and reading the saves with the family's content.</summary>
    internal static BattleAcceptanceFinish.Outcome FinishTheBattle(LoadedFamily loaded, string label, CampaignState campaign, BattleState battle) =>
        BattleAcceptanceFinish.Finish(label, campaign, battle,
            live => OxceSaveAdapter.EmitLoadedCampaign(live.Capture(), Sources.TryGetValue(live, out var from) ? from : throw new InvalidOperationException("The campaign was not loaded by LoadSave.")),
            text => OxceSaveAdapter.Load(text, "debriefed.sav", loaded.Content, new SplitMix64RandomSource(17), loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign);

    private static string AssertRefusedAtTheBriefing(LoadedFamily loaded, CampaignState campaign, BattleState battle, InfoboxState refusal)
    {
        // The briefing came back with the rules' code in an infobox (the reference has no refusal).
        var code = refusal.Text.Content;
        Assert.StartsWith("battle.", code, StringComparison.Ordinal);
        Assert.Equal(BattlePhase.Briefing, battle.Phase);
        AssertOtherSidesSeeOnlyTheirOwn(campaign, battle);
        Assert.Null(campaign.QuerySaveRefusal());
        var text = OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), Sources.TryGetValue(campaign, out var source) ? source
            : throw new InvalidOperationException("The campaign was not loaded by LoadSave."));
        // A save before the first turn is an intentional difference (ADR 0039): its turn is 0, so only the body's reading rules apply.
        // The header's turn, mission, target and craft or base still match the body's.
        var documents = YamlCompatibilityReader.Parse(text, "battle.sav",
            new YamlReadOptions { MaxBytes = 32 * 1024 * 1024, MaxNodes = 2_000_000 }).Documents;
        var header = (YamlMappingNode)documents[0].Root;
        var body = (YamlMappingNode)documents[1].Root;
        Assert.True(body.TryGet("battleGame", out var saved) && saved is YamlMappingNode);
        var savedBattle = (YamlMappingNode)saved!;
        BattleSaveConformance.Check(savedBattle);
        Assert.Equal(0, savedBattle.ReadInt32("turn", -1));
        Assert.Equal(0, header.ReadInt32("turn", -1));
        Assert.Equal((savedBattle.ReadString("missionType", ""), savedBattle.ReadString("strTarget", ""), savedBattle.ReadString("strCraftOrBase", "")),
            (header.ReadString("mission", ""), header.ReadString("target", ""), header.ReadString("craftOrBase", "")));
        var reloaded = OxceSaveAdapter.Load(text, "battle.sav", loaded.Content, new SplitMix64RandomSource(17),
            loaded.Options with { BattleTerrainFiles = loaded.Files }).Campaign;
        Assert.Equal(BattlePhase.Briefing, BattleScenario.Battle(reloaded).Phase);
        var again = Context(reloaded, loaded.Options.ActiveMods.Contains("xcom2"));
        Assert.True(again.Open("Target", "Craft"));
        ScreenHarness.LayerTop<BriefingState>(again.Screens);
        return code;
    }

    /// <summary>
    /// Phase 8 branch 3 S17: a generated battle passes its briefing, inventory and first turn's screen to <see cref="BattlescapeState"/> with the installation's own pictures; a soldier kneels by the
    /// panel's button and walks by a click, the turns go round once, and an abort ends in the debriefing.
    /// </summary>
    [Fact]
    public void AGeneratedBattleIsPlayedOnTheBattlescape()
    {
        WithFamily(TestFixtures.RequirePrivateInstallation(), "vanilla-ufo", loaded =>
        {
            var campaign = LoadSave(loaded, "vanilla-ufo", "Begining.sav");
            Assert.NotNull(RunToDeployment(campaign, dispatch: true).Request);
            var battle = Start(campaign);
            var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
            session.UseCampaign(campaign);
            using var local = session.Attach(PlayerId.Local);
            long now = 0;
            var content = loaded.Content;
            var context = new BattleUiContext(local, local.Battle!, ScreenHarness.BattleLayer(clock: () => now, content: content.Presentation))
            {
                Feed = new BattleSessionFeed(local),
                Content = new BattleScreenContent(new BattleSprites(content.Presentation, content.BattleLook, hairBleach: true),
                    new BattlePresentationScripts(campaign.ScriptTags, static warning => Assert.Fail(warning)), content.BattleLook, Tftd: false),
            };
            Assert.True(context.Open("Target", "Craft"));
            // Off the edges, which scroll the map.
            Move(100, 60);
            Press(context.Screens, 13);
            Press(context.Screens, 27);
            Press(context.Screens, 27);
            var screen = Assert.IsType<BattlescapeState>(context.Screens.Top);
            Finish();
            var soldier = battle.Units.Single(unit => unit.Id == screen.Map.Model.Screen.SelectedUnitId);
            Assert.Equal((BattleFaction.Player, soldier.Position), (soldier.Faction, screen.Map.Camera.CenterPosition));
            Assert.True(context.Layer.Screens!.Draw().Pixels.ToArray().Distinct().Count() > 50);
            Click(screen.KneelButton.X + 5, screen.KneelButton.Y + 5);
            Finish();
            Assert.True(soldier.Kneeled);
            var from = soldier.Position!.Value;
            // The first place on the screen from which a click takes the soldier somewhere.
            for (var place = 0; place < 40 && soldier.Position == from; place++)
            {
                Click(100 + place % 8 * 16, 40 + place / 8 * 14);
                Finish();
            }
            Assert.NotEqual(from, soldier.Position);
            Click(screen.EndTurnButton.X + 5, screen.EndTurnButton.Y + 5);
            for (var guard = 0; guard < 100_000 && (battle.Turn < 2 || context.Screens.Top != screen || screen.IsPlaying); guard++)
            {
                Tick();
                if (context.Screens.Top != screen) Press(context.Screens, 13);
            }
            Assert.Equal((2, BattleFaction.Player), (screen.Map.Model.Turn, screen.Map.Model.Side));
            Click(screen.AbortButton.X + 5, screen.AbortButton.Y + 5);
            var abort = Assert.IsType<AbortMissionState>(context.Screens.Top);
            Click(abort.Ok.X + 5, abort.Ok.Y + 5);
            Finish();
            Assert.IsType<DebriefingState>(context.Screens.Top);

            void Tick()
            {
                now += 16;
                context.Screens.Tick(TimeSpan.FromMilliseconds(16));
            }

            void Finish()
            {
                Tick();
                for (var guard = 0; guard < 5000 && screen.IsPlaying && context.Screens.Top == screen; guard++) Tick();
                Tick();
            }

            void Click(int x, int y)
            {
                Move(x, y);
                var press = ScreenHarness.LayerPress(context.Layer, x, y);
                context.Screens.HandleInput(press);
                context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
            }

            void Move(int x, int y)
            {
                var press = ScreenHarness.LayerPress(context.Layer, x, y);
                context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
            }
        });
    }

    /// <summary>
    /// The screens' context over a session, with the installation's own pictures: the commands go through the local player's handle, so unit commands are authorized against the
    /// battle's controllers as in the host (the session lives as long as the campaign it wraps).
    /// </summary>
    internal static BattleUiContext Context(CampaignState campaign, bool tftd = false)
    {
        var session = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        session.UseCampaign(campaign);
        var local = session.Attach(PlayerId.Local);
        var content = campaign.Content;
        return new(local, local.Battle!, ScreenHarness.BattleLayer(content: content.Presentation))
        {
            Feed = new BattleSessionFeed(local),
            Content = new BattleScreenContent(new BattleSprites(content.Presentation, content.BattleLook, hairBleach: true),
                new BattlePresentationScripts(campaign.ScriptTags, static warning => Assert.Fail(warning)), content.BattleLook, tftd),
        };
    }

    internal static void Press(BattleScreens screens, uint key) =>
        screens.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));

    /// <summary>The battlescape runs on ticks until it rests, and draws.</summary>
    internal static BattlescapeState AssertDrawn(BattleUiContext context)
    {
        var screen = Assert.IsType<BattlescapeState>(context.Screens.Top);
        BattleTestSupport.Run(context);
        Assert.False(screen.IsPlaying);
        Assert.True(context.Layer.Screens!.Draw().Pixels.ToArray().Distinct().Count() > 20);
        return screen;
    }

    /// <summary>The battlescape is drawn and answers the key of the next unit.</summary>
    private static void AssertShown(BattleUiContext context, BattleState battle)
    {
        var screen = AssertDrawn(context);
        Assert.NotNull(context.Model.SelectedUnitId);
        var selected = battle.Units.Single(unit => unit.Id == context.Model.SelectedUnitId);
        Assert.Equal((BattleFaction.Player, selected.Id), (selected.Faction, screen.Map.Model.Screen.SelectedUnitId));
        if (battle.Side == BattleFaction.Player && battle.Units.Count(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut) > 1)
        {
            // (A soldier the acceptance's fight lost to a reaction is out: the next unit is the only one left.)
            Press(context.Screens, 9);
            Assert.NotEqual(selected.Id, screen.Map.Model.Screen.SelectedUnitId);
        }
    }

    /// <summary>A viewer's tiles show a unit only when it is the viewer's side's, the side spotted it or, for X-COM's, its armor always shows it.</summary>
    internal static void AssertOtherSidesSeeOnlyTheirOwn(CampaignState campaign, BattleState battle)
    {
        var view = campaign.GetQuery<IBattleViewQuery>()!;
        foreach (var faction in Enum.GetValues<BattleFaction>())
        {
            var viewer = new BattleViewer(faction);
            bool Seen(BattleUnit unit) => unit.Faction == faction || (faction == BattleFaction.Player ? unit.IsVisibleToPlayer(battle.RequiredRules) : unit.IsSpottedBy(faction));
            for (var level = 0; level < battle.Height; level++)
                foreach (var tile in view.QueryLevel(viewer, level)!.Tiles.Where(static tile => tile.UnitId is not null))
                {
                    var unit = battle.Units.Single(candidate => candidate.Id == tile.UnitId);
                    Assert.True(Seen(unit), $"{faction} sees unit {unit.Id}, which it did not spot.");
                }
            Assert.All(campaign.GetQuery<IBattleQuery>()!.QueryBattle(viewer)!.Units, unit =>
                Assert.True(Seen(battle.Units.Single(candidate => candidate.Id == unit.Id))));
        }
    }

    /// <summary>
    /// A snapshot without the inventory positions the reference does not save: <c>BattleItem::save</c> writes
    /// <c>inventoryX</c> and <c>inventoryY</c> only in a grid slot ("for hands and ground it can be `0` for both"), so a
    /// load leaves the constructor's 0 for every item outside a grid slot (in a hand, on the ground, in no section), where
    /// the generator's layout gave a hand item its layout position.
    /// </summary>
    internal static BattleSnapshot WithoutUnsavedSlotPositions(BattleSnapshot snapshot)
    {
        static IReadOnlyList<BattleItemSnapshot> Items(IReadOnlyList<BattleItemSnapshot> items) =>
            [.. items.Select(static item => item.SlotIsGrid ? item : item with { SlotX = 0, SlotY = 0 })];
        return snapshot with
        {
            Items = Items(snapshot.Items),
            ItemsSpecial = Items(snapshot.ItemsSpecial),
            RecoverConditional = Items(snapshot.RecoverConditional),
            RecoverGuaranteed = Items(snapshot.RecoverGuaranteed),
        };
    }

    /// <summary>
    /// Stages the battle of <paramref name="key"/> with <paramref name="stage"/>, generates it, records its fixed-seed structure in the <paramref name="record"/> artifact
    /// (one entry per family and save, ordered) and compares it with the expected one; the battle reloads and plays through the briefing (none is refused there).
    /// </summary>
    private static void AssertShape(Dictionary<(string Family, string Save), BattleShape> expected, string record, (string Family, string Save) key,
        Func<LoadedFamily, (string Family, string Save), (CampaignState Campaign, CampaignDeploymentRequest Request)> stage)
    {
        Assert.True(expected.ContainsKey(key), $"{key.Family}/{key.Save} has no expected structure.");
        var installation = TestFixtures.RequirePrivateInstallation();
        BattleShape? measured = null;
        string? refused = null;
        WithFamily(installation, key.Family, loaded =>
        {
            var (campaign, request) = stage(loaded, key);
            var battle = Start(campaign);
            measured = Shape(request, battle);
            AssertReloads(loaded, campaign, battle);
            refused = AssertPlaysOrIsRefusedAtTheBriefing(loaded, campaign, battle);
        });
        var path = TestFixtures.RepositoryPath("artifacts", record);
        lock (BattleAcceptanceTurns.Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            BattleAcceptanceTurns.Merge(path, static () => new List<StagedShape>(), items =>
            {
                // Entries of battles no longer staged go with the rewrite, as the artifact once was rewritten whole.
                items.RemoveAll(item => (item.Family, item.Save) == key || !expected.ContainsKey((item.Family, item.Save)));
                items.Add(new StagedShape(key.Family, key.Save, measured!));
                return [.. items.OrderBy(static item => (item.Family, item.Save))];
            });
        }
        Assert.Equal(expected[key], measured);
        // Phase 7 branch 3 S7: a battle that does not play through is refused at the briefing by the named rule of a later branch; none of the staged battles is today.
        Assert.Null(refused);
    }

    /// <summary>An entry of the staged battles' structure artifacts.</summary>
    private sealed record StagedShape(string Family, string Save, BattleShape Shape);

    /// <summary>Starts the pending request's battle, which must not be refused, and checks it again.</summary>
    internal static BattleState Start(CampaignState campaign)
    {
        var events = campaign.Execute(new StartBattle()).Events;
        Assert.Equal("", events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Reason ?? "");
        Assert.IsType<BattleStarted>(Assert.Single(events));
        var battle = ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).Battle!;
        battle.Validate();
        // Every unit the generator kept is on the map, except a base defense's dummy that cannot stand on the first tile.
        Assert.All(battle.Units, static unit => Assert.True(unit.Position is not null || unit.SummonedPlayerUnit, $"Unit {unit.Id} is off the map."));
        return battle;
    }

    private static BattleShape Shape(CampaignDeploymentRequest request, BattleState battle)
    {
        var blocks = new List<string>();
        for (var y = 0; y < battle.Length / 10; y++)
            for (var x = 0; x < battle.Width / 10; x++) blocks.Add(battle.Map.BlockName(x, y));
        int Count(BattleFaction faction) => battle.Units.Count(unit => unit.Faction == faction);
        return new BattleShape($"{request.MissionType}/{request.DeploymentId}/{request.Race}/{request.Target.Kind}", battle.TerrainId,
            battle.MapScriptId, $"{battle.Width}x{battle.Length}x{battle.Height}", string.Join(",", blocks), Count(BattleFaction.Player),
            Count(BattleFaction.Hostile), Count(BattleFaction.Neutral), battle.Map.Nodes.Count);
    }

    private static string Blocked(CampaignCommandResult result) =>
        Assert.Single(result.Events.OfType<CampaignActionBlocked>()).Reason;

    /// <summary>
    /// A base attack staged on the save's first base: once the world has begun, a retaliation UFO of the content's first
    /// retaliation mission without missiles (its first wave's UFO, the save's first mission race) flies the retaliation assault run into
    /// the base, so <c>GeoscapeState::handleBaseDefense</c> raises the request itself (holding fire if the base has
    /// defenses). Returns the request, or null with the attack's events when no battle starts.
    /// </summary>
    internal static (CampaignState Campaign, CampaignDeploymentRequest? Request, IReadOnlyList<ICampaignEvent> Events) StageBaseAttack(
        LoadedFamily loaded, CampaignState campaign)
    {
        // A new game's month counter is -1 until the world begins (GeoscapeState::init).
        Assert.Empty(campaign.Execute(new EnterCampaignWorld()).Events.OfType<CampaignActionBlocked>());
        var rules = loaded.Content.RuntimeRules;
        var snapshot = campaign.Capture();
        var owner = snapshot.Bases[0];
        // A UFO that lands its troops: one with missiles damages or destroys the base instead.
        var mission = rules.AlienMissions.Rules.First(rule => rule.Value.Objective == RuntimeMissionObjective.Retaliation &&
            rules.Ufos.GetRequiredValue(rule.Value.Waves[0].UfoType).MissilePower == 0);
        var race = snapshot.World.Missions.Count != 0 ? snapshot.World.Missions[0].Race : rules.AlienRaces.Rules[0].Id;
        // The mission's region needs the zones the assault run uses; the UFO is already at the base.
        var run = rules.UfoTrajectories[rules.UfoTrajectories.GetRequired(RuntimeUfoTrajectoryRule.RetaliationAssaultRun)].Value;
        var zone = run.Waypoints.Max(static waypoint => waypoint.Zone);
        var region = rules.Regions.Rules.First(candidate => candidate.Value.MissionZones.Count > zone).Id;
        var missionId = snapshot.World.Missions.Select(static candidate => candidate.Id).DefaultIfEmpty(0).Max() + 1;
        var ufo = new UfoSnapshot(snapshot.World.Ufos.Select(static candidate => candidate.UniqueId).DefaultIfEmpty(0).Max() + 1,
            mission.Value.Waves[0].UfoType, missionId, RuntimeUfoTrajectoryRule.RetaliationAssaultRun, 0, owner.Longitude - 0.0001,
            owner.Latitude, UfoStatus.Flying, WorldAltitudes.High)
        {
            Id = snapshot.World.Ufos.Select(static candidate => candidate.Id).DefaultIfEmpty(0).Max() + 1,
            Speed = 1000,
            MissionWaveNumber = 0,
            Shield = 0,
            Destination = WorldTargetReference.ForWaypoint(0, new WorldPosition(owner.Longitude, owner.Latitude)),
        };
        var staged = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with
            {
                Missions = [.. snapshot.World.Missions,
                    new AlienMissionSnapshot(missionId, mission.Id, region, race, 1, 0, 1500, 1, -1)],
                Ufos = [.. snapshot.World.Ufos, ufo],
            },
        }, loaded.Content, new SplitMix64RandomSource(17));
        staged.BattleTerrainFiles = loaded.Files;
        if (Sources.TryGetValue(campaign, out var source)) Sources.AddOrUpdate(staged, source);
        var events = staged.Execute(new AdvanceCampaignTime(1)).Events;
        if (events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Reason == WorldCommandReasons.BaseDefenseOpen)
            events = staged.Execute(new ResolveBaseDefense(owner.Id, Fire: false)).Events;
        Assert.DoesNotContain(events, static evt => evt is CampaignActionBlocked);
        return (staged, events.OfType<DeploymentRequested>().SingleOrDefault()?.Request, events);
    }

    /// <summary>
    /// Runs at the one-day speed for up to 40 days to the first deployment request. The headless player acknowledges
    /// every window, disengages interceptions, holds fire at base defenses and answers Yes to landings; with
    /// <paramref name="dispatch"/> it also sends a manned craft to the first landed or crashed UFO or mission site in
    /// view while none is out. <paramref name="stage"/> sees the campaign before each dispatch and returns the one to go on with (a staging that replaces it by a restored copy); <paramref name="only"/> sends the craft to the first target of that kind.
    /// </summary>
    internal static (int Ticks, CampaignDeploymentRequest? Request, string? Stop) RunToDeployment(CampaignState campaign, bool dispatch, Func<CampaignState, CampaignState>? stage = null, WorldTargetKind? only = null)
    {
        const int Limit = 40 * 17280;
        var ticks = 0;
        while (ticks < Limit)
        {
            if (stage is not null) campaign = stage(campaign);
            if (dispatch) Dispatch(campaign, only);
            var result = campaign.Execute(new AdvanceCampaignTime(Math.Min(Limit - ticks, 1440)) { SelectedSpeed = CampaignTimeSpeed.OneDay });
            ticks += result.Events.OfType<CampaignTimeAdvanced>().SingleOrDefault()?.Summary.TickCount ?? 0;
            if (result.Events.OfType<DeploymentRequested>().FirstOrDefault() is { } requested) return (ticks, requested.Request, null);
            if (result.Events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Reason is not { } reason) continue;
            if (reason == CampaignState.MonthlyReportOpen) campaign.Execute(new AcknowledgeMonthlyReport());
            else if (reason == CampaignState.EventWindowOpen)
                while (campaign.GetQuery<ICampaignEventWindowQuery>()!.QueryEventWindows().Count != 0) campaign.Execute(new AcknowledgeCampaignEvent());
            else if (reason == WorldCommandReasons.LandingConfirmationsOpen)
            {
                foreach (var landing in campaign.GetQuery<ICampaignLandingQuery>()!.QueryLandingConfirmations())
                {
                    var answer = campaign.Execute(new AnswerLanding(landing.Confirmation, LandingAnswer.Yes)).Events;
                    if (answer.OfType<DeploymentRequested>().FirstOrDefault() is { } yes) return (ticks, yes.Request, null);
                }
            }
            else if (reason == WorldCommandReasons.BaseDefenseOpen)
            {
                var defense = campaign.GetQuery<ICampaignBaseDefenseQuery>()!.QueryBaseDefense()!;
                var events = campaign.Execute(new ResolveBaseDefense(defense.BaseId, Fire: false)).Events;
                if (events.OfType<DeploymentRequested>().FirstOrDefault() is { } attacked) return (ticks, attacked.Request, null);
            }
            else if (reason == WorldCommandReasons.InterceptionsOpen)
            {
                var interceptions = campaign.GetQuery<ICampaignInterceptionQuery>()!;
                foreach (var window in interceptions.QueryInterceptions())
                    if (window.AvailableModes.Contains(InterceptionMode.Disengage))
                        campaign.Execute(new SetInterceptionMode(window.Number, InterceptionMode.Disengage));
                for (var step = 0; step < 100_000 && interceptions.QueryInterceptions().Any(static window => !window.Minimized); step++)
                    campaign.Execute(new AdvanceInterceptions());
            }
            else return (ticks, null, reason);
        }
        return (ticks, null, "limit");
    }

    private static void Dispatch(CampaignState campaign, WorldTargetKind? only)
    {
        var world = campaign.GetQuery<ICampaignWorldQuery>()!.QueryWorld();
        if (world.Crafts.Any(static craft => craft.Destination is { Kind: not WorldTargetKind.Base })) return;
        var target = only is { } kind ? world.Targets.FirstOrDefault(target => target.Kind == kind) : world.Targets.FirstOrDefault(static target => target.Kind == WorldTargetKind.MissionSite ||
            target.Kind == WorldTargetKind.Ufo && target.Detected && target.Status is "Landed" or "Crashed");
        if (target is null) return;
        foreach (var craft in world.Crafts.Where(static craft => craft.Soldiers > 0 && craft.DispatchUnavailable is null))
            if (!campaign.Execute(new DispatchCraftToTarget(craft.BaseId, craft.TypeId, craft.Id, target.Reference)).Events
                .OfType<CampaignActionBlocked>().Any())
                return;
    }
}
