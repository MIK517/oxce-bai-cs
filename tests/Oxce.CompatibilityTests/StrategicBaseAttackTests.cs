using System.Reflection;
using Oxce.Gameplay.Sessions;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Branch 5 S7: a retaliation assault UFO reaching the X-COM base. With defenses the base defense window
/// opens; firing or skipping it ends in a shot-down UFO or the defenders' battle request; without
/// defenses the battle is requested at once. A base without defenders is destroyed, and the last base's
/// loss ends the campaign.
/// </summary>
public sealed class StrategicBaseAttackTests
{
    private const string Defense = """
        facilities:
          - type: DEF_CANNON
            mapName: LOGISTICS
            defense: 2000
            hitRatio: 100
            ammoNeeded: 0
          - type: TEST_LIFT
            mapName: LOGISTICS
            lift: true
          - type: TEST_LAB
            mapName: LOGISTICS
            labs: 10
            missileAttraction: 0

        """;

    private static string Missiles(int power, int stopChance = 0) => $$"""

        ufos:
          - type: UFO_HUNTER
            missilePower: {{power}}
            missileStopChance: {{stopChance}}
            hitSound: 5

        """;

    // facilities: more entries for the Defense facility list; ufoRules: further top-level rules.
    private static (RuntimeContent Content, CampaignState Campaign, int BaseId) Create(bool defended, bool defenders = true, string ufoRules = "",
        IReadOnlyDictionary<string, int>? stores = null, string facilities = "", CampaignTime? time = null)
    {
        var content = stores is null
            ? StrategicReadinessTestContent.Load(["strategic-world.rul"], Defense + facilities + ufoRules)
            : StrategicReadinessTestContent.Load(["strategic-world.rul", "strategic-bases.rul"], Defense + facilities + VehicleAmmo + ufoRules);
        var snapshot = CreateSnapshot(content, "Base attack");
        var owner = snapshot.Bases[0];
        var position = new WorldPosition(owner.Longitude, owner.Latitude);
        var ufo = new UfoSnapshot(9, "UFO_HUNTER", 4, RuntimeTrajectory, 0, owner.Longitude - 0.0001, owner.Latitude,
            UfoStatus.Flying, WorldAltitudes.High)
        {
            Id = 3,
            Speed = 1000,
            MissionWaveNumber = 0,
            Shield = 0,
            Destination = WorldTargetReference.ForWaypoint(0, position),
        };
        owner = owner with
        {
            Facilities = defended
                ? [.. owner.Facilities, new FacilitySnapshot("DEF_CANNON", 5, 5, 0, 0, false, false, false)]
                : owner.Facilities,
            Soldiers = defenders ? owner.Soldiers : [],
            Items = stores is null ? owner.Items : new Dictionary<string, int>(owner.Items, StringComparer.Ordinal).Concat(stores)
                .GroupBy(static pair => pair.Key).ToDictionary(static group => group.Key, static group => group.Last().Value, StringComparer.Ordinal),
            Crafts = defenders ? owner.Crafts : [.. owner.Crafts.Select(craft => craft.Logistics is null ? craft
                : craft with { Logistics = craft.Logistics with { Vehicles = [] } })],
        };
        snapshot = snapshot with
        {
            Time = time ?? new CampaignTime(1, 1, 1, 1999, 1, 0, 5),
            Bases = [owner, .. snapshot.Bases.Skip(1)],
            World = snapshot.World with
            {
                Missions = [new AlienMissionSnapshot(4, "MISSION_RETALIATION", "REGION", "RACE_A", 1, 0, 1500, 1, -1)],
                Ufos = [ufo],
            },
        };
        return (content, CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11)), owner.Id);
    }

    [Fact]
    public void AHunterWhoseTargetItsFightDestroyedOverTheBaseAssaultsItAndHuntsNoMore()
    {
        var (content, campaign, baseId) = Create(defended: true);
        var start = campaign.Capture();
        var place = new WorldPosition(start.Bases[0].Longitude, start.Bases[0].Latitude);
        start = start.WithCraft("SHIP", craft => craft with
        {
            Logistics = craft.Logistics! with
            { Status = "STR_OUT", Fuel = 100, Damage = 100, Speed = 0, Longitude = place.Longitude, Latitude = place.Latitude, Destination = null },
        });
        var ship = start.Bases[0].Crafts.First(static craft => craft.RuleId == "SHIP");
        start = start with
        {
            World = start.World with
            {
                Ufos = [start.World.Ufos[0] with
                {
                    HunterKiller = true, Hunting = true, HuntMode = 1, OriginalWaypoint = place,
                    Destination = new(WorldTargetKind.Craft, "SHIP", ship.Id, place.Longitude, place.Latitude),
                }],
            },
        };
        campaign = CampaignState.Restore(start, content, new SplitMix64RandomSource(11));
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Empty(events.OfType<CampaignActionBlocked>());
        Assert.Equal(baseId, Assert.Single(events.OfType<BaseDefenseStarted>()).BaseId);
        var ufo = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal((false, 1), (ufo.Hunting, ufo.TrajectoryPoint));
    }

    private const string RuntimeTrajectory = "__RETALIATION_ASSAULT_RUN";

    private static ICampaignBaseDefenseQuery Query(CampaignState campaign) => campaign.GetQuery<ICampaignBaseDefenseQuery>()!;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAssaultFromOffTheGlobeStandsOnItAtItsBase(bool defended)
    {
        // Its last step ends at the base's own numbers (Phase 8 branch 6 S15).
        var (content, campaign, _) = Create(defended);
        var snapshot = campaign.Capture();
        var ufo = snapshot.World.Ufos[0];
        campaign = CampaignState.Restore(snapshot with
        {
            World = snapshot.World with { Ufos = [ufo with { Longitude = ufo.Longitude + Math.PI, Latitude = Math.PI - ufo.Latitude }] },
        }, content, new SplitMix64RandomSource(17));
        Assert.NotNull(campaign.Capture().World.Ufos[0].RawPoint);
        AdvanceUnblocked(campaign, 1);
        var arrived = campaign.Capture().World.Ufos[0];
        Assert.Equal((1, null), (arrived.TrajectoryPoint, arrived.RawPoint));
    }

    [Fact]
    public void APromotedTickThatOpensTheDefenseWindowAdoptsItWithTheParkedUfo()
    {
        // The window is not saved and parks its UFO without a destination, which a snapshot captures as an anonymous waypoint;
        // the campaign that adopts the shadow takes the live record back and the window with it (S15e).
        var (content, original, baseId) = Create(defended: true);
        var snapshot = original.Capture();
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        var promoted = CampaignState.PromotedTicks;

        // The UFO arrives at the base, which is an event of a five-second tick.
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var expected = Direct(() => control.Execute(new AdvanceCampaignTime(1)));

        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.DoesNotContain(result.Events, static e => e is CampaignActionBlocked);
        Assert.Single(result.Events.OfType<BaseDefenseStarted>());
        Assert.Equal(expected.Events.Select(static e => e.GetType()), result.Events.Select(static e => e.GetType()));
        Assert.Equivalent(Query(control).QueryBaseDefense(), Query(campaign).QueryBaseDefense(), strict: true);
        Assert.Equal(WorldCommandReasons.BaseDefenseOpen, campaign.QuerySaveRefusal());
        AssertTimeBlocked(campaign, WorldCommandReasons.BaseDefenseOpen);
        // Answering the window plays like the control's: the parked UFO is the live record, not the snapshot's waypoint.
        var answered = campaign.Execute(new ResolveBaseDefense(baseId, Fire: true)).Events;
        var expectedAnswer = control.Execute(new ResolveBaseDefense(baseId, Fire: true)).Events;
        Assert.Equal(expectedAnswer.Select(static e => e.GetType()), answered.Select(static e => e.GetType()));
        AssertSameState(control.Capture(), campaign.Capture());
        Assert.Equal(control.Random.State, campaign.Random.State);
    }

    [Fact]
    public void APromotedTickWhoseAssaultMeetsNoDefensesIsAdoptedLikeTheControl()
    {
        // The attack is over in the tick and leaves its destroyed UFO without a destination, which the shadow's validation takes.
        var (content, original, _) = Create(defended: false);
        var snapshot = original.Capture();
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        var control = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        var expected = Direct(() => control.Execute(new AdvanceCampaignTime(1)).Events);
        var promoted = CampaignState.PromotedTicks;

        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;

        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        Assert.Single(events.OfType<DeploymentRequested>());
        Assert.Equal(expected.Select(static e => e.ToString()), events.Select(static e => e.ToString()));
        AssertSameState(control.Capture(), campaign.Capture());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAssaultOnAnUnnamedBaseArrivesLikeOnANamedOne(bool defended)
    {
        // BaseAt skipped an unnamed base, so the arrival found no base and destroyed the UFO; the reference finds a base by its
        // coordinates and never reads its name (S15e).
        var (content, named, _) = Create(defended);
        var snapshot = named.Capture();
        var unnamed = CampaignState.Restore(snapshot with { Bases = [snapshot.Bases[0] with { Name = "" }, .. snapshot.Bases.Skip(1)] },
            content, new SplitMix64RandomSource(11));
        var expected = named.Execute(new AdvanceCampaignTime(1)).Events;
        var events = unnamed.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.DoesNotContain(events, static e => e is CampaignActionBlocked);
        Assert.Equal(expected.Select(static e => e.GetType()), events.Select(static e => e.GetType()));
        Assert.Equal(defended, events.Any(static e => e is BaseDefenseStarted));
        var capture = named.Capture();
        Assert.Equivalent(capture with { Bases = [capture.Bases[0] with { Name = "" }, .. capture.Bases.Skip(1)] }, unnamed.Capture(), strict: true);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(400)]
    public void AnAssaultWhoseBaseIsGoneFliesOnToAPlaceOnTheGlobe(int latitude)
    {
        // Two folds would bring a latitude of 400 degrees back; Target's setters fold once.
        var zones = string.Join(", ", Enumerable.Repeat($"[[8, 8, {latitude}, {latitude}]]", 6));
        var snapshot = Create(defended: false).Campaign.Capture();
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"],
            Defense + $"\nregions:\n  - {{type: REGION, missionZones: [{zones}]}}\n", extraRulesAfterOverlays: true);
        snapshot = snapshot with { Bases = [snapshot.Bases[0] with { Latitude = snapshot.Bases[0].Latitude + 0.05 }, .. snapshot.Bases.Skip(1)] };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        if (latitude > 270)
        {
            AssertTimeRefused(campaign, "A mission area can generate an invalid UFO waypoint.");
            return;
        }
        AdvanceUnblocked(campaign, 1);
        Assert.Single(campaign.Capture().World.Missions);
        Assert.DoesNotContain(campaign.Capture().World.Ufos, static ufo => ufo.Status == UfoStatus.Flying);
    }

    [Fact]
    public void AMonthlyReportOpenedInTheSameTickIsAnsweredBeforeTheBaseDefense()
    {
        // time1Month queues MonthlyReportState before time5Seconds queues BaseDefenseState; popups show in order.
        var (_, campaign, baseId) = Create(defended: true, time: new CampaignTime(1, 31, 1, 1999, 23, 59, 55));
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Single(result.Events.OfType<MonthlyReportReady>());
        Assert.Single(result.Events.OfType<BaseDefenseStarted>());

        AssertTimeBlocked(campaign, CampaignState.MonthlyReportOpen);
        Assert.Equal(CampaignState.MonthlyReportOpen, Assert.IsType<CampaignActionBlocked>(Assert.Single(
            campaign.Execute(new ResolveBaseDefense(baseId, Fire: true)).Events)).Reason);
        Assert.IsType<MonthlyReportAcknowledged>(Assert.Single(campaign.Execute(new AcknowledgeMonthlyReport()).Events));

        AssertTimeBlocked(campaign, WorldCommandReasons.BaseDefenseOpen);
        // D2: the window is not saved and has already parked the UFO, so the campaign cannot be saved under it.
        Assert.Equal(WorldCommandReasons.BaseDefenseOpen, campaign.QuerySaveRefusal());
        Assert.Null(campaign.CaptureForSave(out var refusal));
        Assert.Equal(WorldCommandReasons.BaseDefenseOpen, refusal);
        Assert.IsType<BaseDefenseResolved>(campaign.Execute(new ResolveBaseDefense(baseId, Fire: true)).Events[^1]);
        Assert.NotNull(campaign.CaptureForSave(out refusal));
        Assert.Null(refusal);
    }

    [Fact]
    public void ADefendedBaseOpensTheDefenseWindowAndItsCannonShootsTheUfoDown()
    {
        var (_, campaign, baseId) = Create(defended: true);
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.DoesNotContain(result.Events, static item => item is CampaignActionBlocked);
        Assert.Equal(new BaseDefenseStarted(baseId, 9, false), Assert.Single(result.Events.OfType<BaseDefenseStarted>()));
        Assert.Equal((1, 0), (Query(campaign).QueryBaseDefense()!.Defenses, Query(campaign).QueryBaseDefense()!.GravShields));
        var captured = campaign.Capture();
        var ufo = Assert.Single(captured.World.Ufos);
        Assert.Equal((false, (WorldTargetReference?)null, WorldAltitudes.Ground), (ufo.Detected, ufo.Destination, ufo.Altitude));
        // The next wave waits 30 * (48..448) seconds; the base remembers the retaliation mission.
        Assert.InRange(Assert.Single(captured.World.Missions).SpawnCountdown, 30 * 48, 30 * 448);
        Assert.Equal(4, captured.Bases[0].RetaliationMissionId);
        AssertTimeBlocked(campaign, WorldCommandReasons.BaseDefenseOpen);
        Assert.Equal(WorldCommandReasons.BaseDefenseOpen, Assert.IsType<CampaignActionBlocked>(Assert.Single(
            campaign.Execute(new RecallCraft(baseId, "SHIP", 1)).Events)).Reason);

        var resolved = campaign.Execute(new ResolveBaseDefense(baseId, Fire: true)).Events;
        Assert.Equal([new BaseDefenseFired(baseId, 0, "DEF_CANNON", BaseDefenseShotResult.Hit, 0, 0), new BaseDefenseResolved(baseId, 9, true, false)], resolved);
        Assert.Null(Query(campaign).QueryBaseDefense());
        Assert.Equal(UfoStatus.Destroyed, Assert.Single(campaign.Capture().World.Ufos).Status);
        AdvanceUnblocked(campaign, 1);
        Assert.Empty(campaign.Capture().World.Ufos);
    }

    /// <summary>
    /// The window's Start firing is heard in the time of BaseDefenseState's steps, though the host answers at once (Phase 8 branch 5 S13): the steps' order and times are the oracle's
    /// (<see cref="StrategicBaseDefenseOracleTests"/>). Skip firing is not heard, and what is left ends with another campaign.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void TheDefensesAreHeardInTheReferencesTime(bool fire, bool replaced)
    {
        var (content, campaign, _) = Create(defended: true, ufoRules: "\nconstants: [{ufoExplode: 7}]\n", facilities: "  - {type: DEF_CANNON, fireSound: 5, hitSound: 6}\n");
        campaign.Execute(new AdvanceCampaignTime(1));
        var (_, other, _) = Create(defended: false);
        var client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: () => CampaignUiSession.ForCampaign(other, other, other));
        using var audio = new AudioService(static () => null);
        audio.SetContent(null, content.Presentation.InterfaceSounds);
        var layer = ScreenHarness.BattleLayer();
        layer.Audio = audio;
        client.ShowOn(layer);
        client.Choose(fire ? 0 : 1);
        var heard = new List<(int At, int Sound)>();
        for (var time = 1; time <= 3_000; time++)
        {
            var before = audio.CuesLogged;
            client.Tick(TimeSpan.FromMilliseconds(1));
            if (audio.CuesLogged != before && audio.Cues[^1] is { Set: AudioService.GeoscapeSet } cue) heard.Add((time, cue.Index));
            if (replaced && time == 800)
            {
                while (client.Popups.Count != 0) client.Choose(0);
                client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, unchecked((uint)KeyBindings.Defaults["keyQuickLoad"]), InputKeyModifiers.None));
            }
        }
        Assert.Equal(!fire ? [] : replaced ? [(750, 5)] : [(750, 5), (1_166, 6), (1_416, 7), (1_666, 7), (1_916, 7)], heard);
    }

    /// <summary>The defenses of a second base begin their own time, whether the first ones are still heard, which then end, or over (Phase 8 branch 5 S13).</summary>
    [Theory]
    [InlineData(1_000, new[] { 750, 5, 1_750, 8, 2_166, 9 })]
    [InlineData(2_500, new[] { 750, 5, 1_166, 6, 1_416, 7, 1_666, 7, 1_916, 7, 3_250, 8, 3_666, 9 })]
    public void ASecondBasesDefensesAreHeardFromTheirOwnStart(int second, int[] expected)
    {
        var (content, campaign, _) = Create(defended: true, ufoRules: "\nconstants: [{ufoExplode: 7}]\n", facilities: "  - {type: DEF_CANNON, fireSound: 5, hitSound: 6}\n");
        campaign.Execute(new AdvanceCampaignTime(1));
        var client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
        using var audio = new AudioService(static () => null);
        audio.SetContent(null, content.Presentation.InterfaceSounds);
        var layer = ScreenHarness.BattleLayer();
        layer.Audio = audio;
        client.ShowOn(layer);
        client.Choose(0);
        var heard = new List<int>();
        for (var time = 1; time <= 5_000; time++)
        {
            var before = audio.CuesLogged;
            client.Tick(TimeSpan.FromMilliseconds(1));
            // Every cue of the tick, as the sounds of a time that is over would come together.
            foreach (var cue in audio.Cues.TakeLast((int)(audio.CuesLogged - before)))
            {
                if (cue is { Set: AudioService.GeoscapeSet, Bus: AudioBus.Effects }) heard.AddRange([time, cue.Index]);
            }
            if (time == second)
            {
                typeof(GeoscapeClient).GetMethod("Notify", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(client,
                    [new ICampaignEvent[] { new BaseDefenseFired(2, 0, "DEF_CANNON", BaseDefenseShotResult.Hit, 8, 9) }, false]);
            }
        }
        Assert.Equal(expected, heard);
    }

    [Fact]
    public void SkippingTheDefensesSendsTheUfoIntoTheDefendersBattle()
    {
        var (_, campaign, baseId) = Create(defended: true);
        campaign.Execute(new AdvanceCampaignTime(1));
        var resolved = campaign.Execute(new ResolveBaseDefense(baseId, Fire: false)).Events;
        Assert.Equal(new BaseDefenseResolved(baseId, 9, false, false), resolved[0]);
        var request = Assert.IsType<DeploymentRequested>(resolved[1]).Request;
        Assert.Equal(("STR_BASE_DEFENSE", "RACE_A", WorldTargetKind.Base, baseId, ""), (request.MissionType, request.Race, request.Target.Kind,
            request.BaseId, request.CraftTypeId));
        Assert.NotEmpty(request.Soldiers);
        Assert.Equal(UfoStatus.Destroyed, Assert.Single(campaign.Capture().World.Ufos).Status);
        AssertTimeBlocked(campaign, WorldCommandReasons.DeploymentRequestPending);
    }

    [Fact]
    public void AnUndefendedBaseGoesStraightToTheDefendersBattle()
    {
        var (content, campaign, baseId) = Create(defended: false);
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var request = Assert.IsType<DeploymentRequested>(Assert.Single(result.Events.OfType<DeploymentRequested>())).Request;
        Assert.Equal(("STR_BASE_DEFENSE", baseId), (request.MissionType, request.BaseId));
        Assert.Empty(result.Events.OfType<BaseDefenseStarted>());
        // The spent UFO has no destination, which Ufo::load turns into a waypoint, so compare the request only.
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(campaign.Capture()), content, 11, "base-defense.sav").Campaign;
        Assert.Equivalent(request, reloaded.GetQuery<ICampaignLandingQuery>()!.QueryDeploymentRequest(), strict: true);
    }

    [Fact]
    public void ABaseWithoutDefendersIsDestroyedAndLosingTheLastBaseEndsTheCampaign()
    {
        var (content, campaign, baseId) = Create(defended: false, defenders: false, ufoRules: "\nufos: [{type: UFO_HUNTER, hitSound: 4}]\n");
        var name = campaign.Capture().Bases[0].Name;
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(new BaseDestroyed(baseId, name) { Sound = 4 }, Assert.Single(result.Events.OfType<BaseDestroyed>()));
        var captured = campaign.Capture();
        Assert.Empty(captured.Bases);
        // BaseDestroyedState deletes the retaliation mission and its UFOs.
        Assert.Empty(captured.World.Missions);
        Assert.Empty(captured.World.Ufos);
        Assert.Equal(0, captured.Ending);

        // The next five-second tick finds no base: END_LOSE (D5), and the campaign accepts no more commands.
        var reloaded = Reload(content, campaign, 11, "base-lost.sav");
        // time5Seconds plays the defeat video (gameOver loseDefeat).
        Assert.Equal(new CampaignEnded(2) { Cutscene = "loseGame" }, Assert.Single(reloaded.Execute(new AdvanceCampaignTime(1)).Events.OfType<CampaignEnded>()));
        Assert.Equal(2, reloaded.Capture().Ending);
        Assert.Equal("This campaign has ended.", Assert.IsType<CampaignActionBlocked>(Assert.Single(
            reloaded.Execute(new AdvanceCampaignTime(1)).Events)).Reason);
    }

    [Fact]
    public void ASiteNamesNoUfoThatWentWithItsRetaliation()
    {
        // The site of a wave of the same mission waits with its UFO (respawnUfoAfterSiteDespawn). BaseDestroyedState deletes the
        // mission's UFOs; the reference's site keeps the pointer, and a load finds no UFO and clears it.
        var (content, campaign, _) = Create(defended: false, defenders: false);
        var snapshot = campaign.Capture();
        var (ufo, world) = (snapshot.World.Ufos[0], snapshot.World);
        var dormant = ufo with { UniqueId = 10, Id = 4, Status = UfoStatus.IgnoreMe, Longitude = 1, Latitude = 0.5, Destination = null, Speed = 0 };
        campaign = CampaignState.Restore(snapshot with
        {
            World = world with
            {
                Missions = [world.Missions[0] with { LiveUfos = 2 }],
                Ufos = [ufo, dormant],
                MissionSites = [new MissionSiteSnapshot(1, "MISSION_SITE", "SITE_DEPLOY", "RACE_A", 1, 0.5, 36000) { UfoUniqueId = 10 }],
            },
        }, content, new SplitMix64RandomSource(11));
        Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDestroyed>());
        var after = campaign.Capture().World;
        Assert.Empty(after.Ufos);
        Assert.Equal(0, Assert.Single(after.MissionSites).UfoUniqueId);
    }

    [Fact]
    public void ANuclearMissileDestroysAGarrisonedBase()
    {
        var (_, campaign, baseId) = Create(defended: false, ufoRules: Missiles(-1, stopChance: 100));
        var name = campaign.Capture().Bases[0].Name;
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Empty(result.Events.OfType<DeploymentRequested>());
        Assert.Equal(new BaseDestroyed(baseId, name, Missiles: true) { Sound = 5 }, Assert.Single(result.Events.OfType<BaseDestroyed>()));
        var captured = campaign.Capture();
        Assert.Empty(captured.Bases);
        // The retaliation mission went with the base, so the stop chance has nothing left to interrupt.
        Assert.Empty(captured.World.Missions);
        Assert.Empty(captured.World.Ufos);
    }

    [Theory]
    [InlineData(false)] // the window opens in the tick of the missile
    [InlineData(true)] // the craft's own, opened and minimized before the missile arrives: a window in which the UFO attacks cannot be minimized, and holds the clock
    public void AMissileThatDestroysABaseTakesTheWindowsOfItsMissionsUfosWithIt(bool open)
    {
        // The hunter is a UFO of the retaliation mission, which goes with the base; its craft is another base's and stays (finding A-2).
        var (content, created, baseId) = Create(defended: false, ufoRules: Missiles(-1));
        var snapshot = created.Capture();
        var missile = snapshot.World.Ufos[0];
        var first = snapshot.Bases[0];
        var ship = first.Crafts.First(static craft => craft.RuleId == "SHIP");
        ship = ship with
        {
            Logistics = ship.Logistics! with { Status = "STR_OUT", Fuel = 100, Speed = 0, Longitude = 0.8, Latitude = 0.3, Destination = null },
        };
        if (open)
            ship = ship with { Logistics = ship.Logistics! with { Speed = 6000, Destination = new(WorldTargetKind.Ufo, WorldTargetReference.UfoType, 4, 0.8, 0.3) { UniqueId = 10 } } };
        snapshot = snapshot with
        {
            Bases =
            [
                first with { Crafts = [], Soldiers = [] },
                first with { Id = baseId + 1, Name = "Beta", Longitude = 0.5, Latitude = -0.3, Crafts = [ship], Soldiers = [], Transfers = [] },
            ],
            World = snapshot.World with
            {
                Ufos = [missile with
                {
                    UniqueId = 10, Id = 4, RuleId = "UFO_SCOUT", TrajectoryId = "TRAJ_PATROL", Longitude = 0.8, Latitude = 0.3, Hunting = !open, OriginalWaypoint = new(1.0, 0.6), Detected = open,
                    Destination = open ? WorldTargetReference.ForWaypoint(0, new(1.0, 0.6)) : new(WorldTargetKind.Craft, "SHIP", ship.Id, 0.8, 0.3),
                }, open ? missile with { Longitude = first.Longitude - 0.002 } : missile],
            },
        };
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        if (open)
        {
            Assert.Empty(campaign.Execute(new MinimizeInterception(Assert.Single(events.OfType<InterceptionStarted>()).Interception)).Events);
            for (var tick = 0; tick < 20 && !events.OfType<BaseDestroyed>().Any(); tick++)
            {
                Assert.True(Assert.Single(campaign.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions()).Minimized);
                events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
            }
        }
        Assert.Equal(baseId, Assert.Single(events.OfType<BaseDestroyed>()).BaseId);
        Assert.Empty(events.OfType<InterceptionStarted>());
        Assert.Empty(campaign.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions());
        Assert.Empty(campaign.Capture().World.Ufos);
        var left = Assert.Single(Assert.Single(campaign.Capture().Bases).Crafts).Logistics!;
        // Target::~Target sends the craft that flew to the UFO home.
        Assert.Equal(("STR_OUT", open ? WorldTargetKind.Base : null), (left.Status, left.Destination?.Kind));
        AdvanceUnblocked(campaign, 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAssaultThatLandsAtItsBaseIsNoLostContact(bool defended)
    {
        // GeoscapeState::time5Seconds names UfoLostState only where the UFO is gone for another reason (finding B-9).
        var (content, campaign, _) = Create(defended);
        var snapshot = campaign.Capture();
        var ufo = snapshot.World.Ufos[0] with { Detected = true };
        var target = new WorldTargetReference(WorldTargetKind.Ufo, WorldTargetReference.UfoType, ufo.Id, ufo.Longitude, ufo.Latitude) { UniqueId = ufo.UniqueId };
        snapshot = (snapshot with { World = snapshot.World with { Ufos = [ufo] } }).WithCraft("SHIP", craft => craft with
        { Logistics = craft.Logistics! with { Status = "STR_OUT", Fuel = 100, Longitude = craft.Logistics.Longitude + 0.5, Destination = target } });
        var events = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11)).Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Equal(defended, events.OfType<BaseDefenseStarted>().Any());
        Assert.Equal(!defended, events.OfType<DeploymentRequested>().Any());
        Assert.Empty(events.OfType<UfoContactLost>());
    }

    [Theory]
    [InlineData(5, false)] // its own rounds: resetAmmoMissingReported
    [InlineData(0, true)] // nothing fired
    public void AFacilityThatFiresItsRoundsMayTellAgainThatTheyAreMissing(int ammo, bool told)
    {
        // Finding B-10.
        var (content, campaign, baseId) = Create(defended: false, facilities: """
              - type: DEF_SHELLS
                mapName: LOGISTICS
                defense: 1
                hitRatio: 0
                ammoMax: 5
                ammoNeeded: 5
                rearmRate: 1
                ammoItem: BULKY

            """);
        var snapshot = campaign.Capture();
        var owner = snapshot.Bases[0];
        campaign = CampaignState.Restore(snapshot with
        { Bases = [owner with { Facilities = [.. owner.Facilities, new("DEF_SHELLS", 3, 3, 0, ammo, true, false, false)] }, .. snapshot.Bases.Skip(1)] }, content, new SplitMix64RandomSource(11));
        campaign.Execute(new AdvanceCampaignTime(1));
        campaign.Execute(new ResolveBaseDefense(baseId, Fire: true));
        var after = campaign.Capture().Bases[0].Facilities.Single(static facility => facility.RuleId == "DEF_SHELLS");
        Assert.Equal((0, told), (after.Ammo, after.AmmoMissingReported));
    }

    [Fact]
    public void AMissileThatDestroysTheBaseOfACraftUnderAttackInTheSameTickLeavesNoWindow()
    {
        // The hunter comes first in the pass of the UFOs, so its window waits to open when the craft goes with its base. The
        // reference keeps a dangling pointer to the craft there.
        var (content, created, baseId) = Create(defended: false, ufoRules: Missiles(-1));
        var snapshot = created.Capture();
        var missile = snapshot.World.Ufos[0];
        snapshot = (snapshot with
        {
            World = snapshot.World with
            {
                Missions = [snapshot.World.Missions[0], new AlienMissionSnapshot(5, "MISSION_SCOUT", "REGION", "RACE_A", 1, 0, 1500, 1, -1)],
                Ufos = [missile with
                {
                    UniqueId = 10,
                    Id = 4,
                    RuleId = "UFO_SCOUT",
                    MissionId = 5,
                    TrajectoryId = "TRAJ_PATROL",
                    Longitude = 0.8,
                    Latitude = 0.3,
                    Hunting = true,
                    OriginalWaypoint = new(1.0, 0.6),
                    Destination = new(WorldTargetKind.Craft, "SHIP", 1, 0.8, 0.3),
                }, missile],
            },
        }).WithCraft("SHIP", static craft => craft with
        {
            Logistics = craft.Logistics! with { Status = "STR_OUT", Fuel = 100, Speed = 0, Longitude = 0.8, Latitude = 0.3, Destination = null },
        });
        CampaignState Restored(CampaignSnapshot state) => CampaignState.Restore(state, content, new SplitMix64RandomSource(11));
        // Without the missile the hunter's window opens in this tick.
        AssertInterceptionStarts(Restored(snapshot with { World = snapshot.World with { Ufos = [snapshot.World.Ufos[0]] } }), ufoAttacking: true);

        var campaign = Restored(snapshot);
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Equal(baseId, Assert.Single(events.OfType<BaseDestroyed>()).BaseId);
        Assert.Empty(events.OfType<InterceptionStarted>());
        Assert.Empty(campaign.GetQuery<ICampaignInterceptionQuery>()!.QueryInterceptions());
    }

    [Fact]
    public void MissilesDestroyTheHitFacilityAndTheCraftItsHangarHolds()
    {
        // Base::damageFacilities: the only facility (a two-craft store without craft slots, where the base view
        // places one craft) is hit; the next missile finds nothing destructible left.
        var (_, campaign, baseId) = Create(defended: false, ufoRules: Missiles(3));
        var before = campaign.Capture().Bases[0];
        var parked = before.Crafts.First(static craft => craft.Logistics?.Status != "STR_OUT");
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var damaged = Assert.Single(result.Events.OfType<BaseDamagedByMissiles>());
        Assert.Equal((baseId, before.Name, 5), (damaged.BaseId, damaged.Name, damaged.Sound));
        Assert.Equal([new DestroyedFacilityCount("STORES", 1)], damaged.Destroyed);
        var after = campaign.Capture();
        var owner = Assert.Single(after.Bases);
        Assert.Empty(owner.Facilities);
        Assert.DoesNotContain(owner.Crafts, craft => craft.RuleId == parked.RuleId && craft.Id == parked.Id);
        Assert.Equal(before.Crafts.Count - 1, owner.Crafts.Count);
        Assert.DoesNotContain(owner.Soldiers, soldier => soldier.Personal!.CraftType == parked.RuleId && soldier.Personal.CraftId == parked.Id);
        // The base survives, and its retaliation mission may strike again.
        Assert.Single(after.World.Missions);
        Assert.Empty(result.Events.OfType<BaseDestroyed>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCargoOfACraftThatMissilesDestroySaturatesAFullStock(bool defended)
    {
        // The window can be neither saved nor left, so its answer has no refusal for a stock; a tick without it plays the same.
        var (content, campaign, baseId) = Create(defended, ufoRules: Missiles(100));
        var snapshot = campaign.Capture();
        var owner = snapshot.Bases[0];
        snapshot = snapshot with
        {
            Bases = [owner with
            {
                Crafts = [.. owner.Crafts.Select(static craft => craft with { Logistics = craft.Logistics! with { Items = new Dictionary<string, int> { ["BULKY"] = 2, ["SUPPLY"] = 3 } } })],
                Items = new Dictionary<string, int> { ["BULKY"] = int.MaxValue - 1, ["SUPPLY"] = 1 },
            }, .. snapshot.Bases.Skip(1)],
        };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        var events = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        if (defended) events = campaign.Execute(new ResolveBaseDefense(baseId, Fire: false)).Events;
        Assert.Empty(events.OfType<CampaignActionBlocked>());
        Assert.Single(events.OfType<BaseDamagedByMissiles>());
        var after = campaign.Capture().Bases[0];
        var lost = owner.Crafts.Count - after.Crafts.Count;
        Assert.True(lost > 0);
        Assert.Equal((int.MaxValue, 1 + 3 * lost), (after.Items["BULKY"], after.Items["SUPPLY"]));
        Assert.Null(campaign.QueryFault());
    }

    [Fact]
    public void MissilesCutOffFacilitiesFromTheLiftAndThoseAreLostToo()
    {
        // The laboratory draws no missiles, but losing the stores between it and the lift disconnects it
        // (Base::destroyDisconnectedFacilities, without a mod destroyed facility).
        var (content, campaign, _) = Create(defended: false, ufoRules: Missiles(1));
        var snapshot = campaign.Capture();
        snapshot = snapshot with
        {
            Bases = [snapshot.Bases[0] with
            {
                Facilities = [new FacilitySnapshot("TEST_LIFT", 2, 2, 0, 0, false, false, false),
                    new FacilitySnapshot("STORES", 3, 2, 0, 0, false, false, false),
                    new FacilitySnapshot("TEST_LAB", 4, 2, 0, 0, false, false, false)],
            }, .. snapshot.Bases.Skip(1)],
        };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        var damaged = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDamagedByMissiles>());
        Assert.Equivalent(new[] { new DestroyedFacilityCount("STORES", 1), new DestroyedFacilityCount("TEST_LAB", 1) }, damaged.Destroyed);
        Assert.Equal(["TEST_LIFT"], campaign.Capture().Bases[0].Facilities.Select(static facility => facility.RuleId));
    }

    // A base hit by missiles worth power, its facilities and staff rebuilt by rebuild.
    private static (RuntimeContent Content, CampaignState Campaign, BaseSnapshot Before) Missiled(int power, string facilities,
        Func<BaseSnapshot, BaseSnapshot> rebuild, string rules = "")
    {
        var (content, campaign, _) = Create(defended: false, ufoRules: Missiles(power) + rules, facilities: facilities);
        var snapshot = campaign.Capture();
        var owner = rebuild(snapshot.Bases[0]);
        snapshot = snapshot with { Bases = [owner, .. snapshot.Bases.Skip(1)] };
        return (content, CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11)), owner);
    }

    private static FacilitySnapshot Built(string rule, int x, int y) => new(rule, x, y, 0, 0, false, false, false);

    [Fact]
    public void AHangarReplacedByItsDestroyedFormKeepsTheCraftsTheBaseViewPlacedInIt()
    {
        // Base::damageFacility moves the drawn crafts to the damaged hangar, so destroying the original loses none.
        // RuleBaseFacility::afterLoad: a one-craft hangar with three craft slots holds three crafts; the base view
        // stops placing at the first repeated slot.
        const string Hangars = """
              - type: TEST_HANGAR
                mapName: LOGISTICS
                crafts: 1
                craftSlots: [[-4, 0, 0], [4, 0, 0], [0, 4, 0]]
                destroyedFacility: TEST_HANGAR_RUINS
              - type: TEST_HANGAR_RUINS
                mapName: LOGISTICS
                crafts: 2
                craftSlots: [[0, 0, 0], [0, 0, 0]]
                missileAttraction: 0

            """;
        var (content, campaign, before) = Missiled(1, Hangars, owner => owner with
        {
            Facilities = [Built("TEST_LIFT", 2, 2), Built("TEST_HANGAR", 3, 2)],
        });
        var hangars = content.RuntimeRules.Facilities;
        var hangar = hangars[hangars.GetRequired("TEST_HANGAR")].Value;
        var ruins = hangars[hangars.GetRequired("TEST_HANGAR_RUINS")].Value;
        Assert.Equal((3, 3, 2, 1), (hangar.Crafts, hangar.DrawnCraftSlots, ruins.Crafts, ruins.DrawnCraftSlots));
        Assert.Contains(before.Crafts, static craft => craft.Logistics?.Status != "STR_OUT");

        var damaged = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDamagedByMissiles>());
        Assert.Equal([new DestroyedFacilityCount("TEST_HANGAR", 1)], damaged.Destroyed);
        var owner = campaign.Capture().Bases[0];
        Assert.Equal([("TEST_LIFT", 2, 2, 0), ("TEST_HANGAR_RUINS", 3, 2, 0)],
            owner.Facilities.Select(static facility => (facility.RuleId, facility.X, facility.Y, facility.BuildTime)));
        Assert.Equal(before.Crafts.Select(static craft => (craft.RuleId, craft.Id)), owner.Crafts.Select(static craft => (craft.RuleId, craft.Id)));
    }

    [Fact]
    public void TheModsDestroyedFacilityFillsEveryCellAndNothingIsCutOff()
    {
        // With a global destroyedFacility each cell of a hit 2x2 facility becomes rubble (spending four missile
        // points), and Base::damageFacilities skips the disconnected-facility pass.
        const string Big = """
              - type: TEST_BIG
                mapName: LOGISTICS
                size: 2
              - type: TEST_RUBBLE
                mapName: LOGISTICS
                missileAttraction: 0

            """;
        var (_, campaign, _) = Missiled(4, Big, owner => owner with
        {
            Facilities = [Built("TEST_LIFT", 0, 0), Built("TEST_BIG", 1, 0), Built("TEST_LAB", 3, 0)],
        }, rules: "destroyedFacility: TEST_RUBBLE\n");
        var damaged = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDamagedByMissiles>());
        Assert.Equal([new DestroyedFacilityCount("TEST_BIG", 1)], damaged.Destroyed);
        Assert.Equal([("TEST_LIFT", 0, 0), ("TEST_LAB", 3, 0), ("TEST_RUBBLE", 1, 0), ("TEST_RUBBLE", 1, 1), ("TEST_RUBBLE", 2, 0),
            ("TEST_RUBBLE", 2, 1)],
            campaign.Capture().Bases[0].Facilities.Select(static facility => (facility.RuleId, facility.X, facility.Y))
                .OrderBy(static facility => facility.RuleId == "TEST_RUBBLE").ThenBy(static facility => facility.X).ThenBy(static facility => facility.Y));
    }

    [Fact]
    public void DestroyedLabsWorkshopsAndGymsReleaseTheirScientistsEngineersAndTrainees()
    {
        // Base::destroyFacility: labs and workshops shed staff until the remaining space fits (research goes on;
        // a production keeps what is left), and gyms take soldiers out of training.
        const string Rooms = """
              - type: TEST_LAB_HIT
                mapName: LOGISTICS
                labs: 10
              - type: TEST_WORKSHOP
                mapName: LOGISTICS
                workshops: 10
                missileAttraction: 0
              - type: TEST_WORKSHOP_HIT
                mapName: LOGISTICS
                workshops: 10
              - type: TEST_GYM
                mapName: LOGISTICS
                trainingRooms: 2

            """;
        const string Manufacture = """
            manufacture:
              - {name: TEST_MAKE, category: STR_TEST, time: 100, producedItems: {SUPPLY: 1}}

            """;
        var (_, campaign, before) = Missiled(3, Rooms, owner => owner with
        {
            Facilities = [Built("TEST_LIFT", 0, 0), Built("TEST_LAB", 1, 0), Built("TEST_WORKSHOP", 2, 0),
                Built("TEST_LAB_HIT", 0, 1), Built("TEST_WORKSHOP_HIT", 1, 1), Built("TEST_GYM", 2, 1)],
            Research = [new ResearchProjectSnapshot("UNLOCK", 15, 0, 1000)],
            Productions = [new ProductionSnapshot("TEST_MAKE", 15, 0, 5, false, false, false, new Dictionary<string, int>())],
            Soldiers = [.. owner.Soldiers.Take(2).Select(static soldier => soldier with { Personal = soldier.Personal! with { Training = true } }),
                .. owner.Soldiers.Skip(2)],
        }, rules: Manufacture);
        Assert.Equal(2, before.Soldiers.Count(static soldier => soldier.Personal?.Training == true));

        var damaged = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDamagedByMissiles>());
        Assert.Equivalent(new[] { new DestroyedFacilityCount("TEST_LAB_HIT", 1), new DestroyedFacilityCount("TEST_WORKSHOP_HIT", 1),
            new DestroyedFacilityCount("TEST_GYM", 1) }, damaged.Destroyed, strict: true);
        var owner = campaign.Capture().Bases[0];
        Assert.Equal((10, before.Scientists + 5), (Assert.Single(owner.Research).Assigned, owner.Scientists));
        Assert.Equal((10, before.Engineers + 5), (Assert.Single(owner.Productions).Assigned, owner.Engineers));
        Assert.DoesNotContain(owner.Soldiers, static soldier => soldier.Personal?.Training == true);
    }

    [Theory]
    [InlineData(2, 12)]
    [InlineData(0, 0)]
    public void ALossLeavesStaffAndTraineesWhereTheRoomsLeftAreEnoughPastTheRange(int left, int staff)
    {
        const string Rooms = """
              - type: TEST_VAST
                mapName: LOGISTICS
                labs: 2000000000
                workshops: 2000000000
                trainingRooms: 2000000000
                psiLabs: 2000000000
                missileAttraction: 0
              - type: TEST_VAST_HIT
                mapName: LOGISTICS
                labs: 2000000000
                workshops: 2000000000
                trainingRooms: 2000000000
                psiLabs: 2000000000

            """;
        const string Manufacture = """
            manufacture:
              - {name: TEST_MAKE, category: STR_TEST, time: 100, producedItems: {SUPPLY: 1}}

            """;
        var (_, campaign, before) = Missiled(1, Rooms, owner => owner with
        {
            Facilities = [Built("TEST_LIFT", 1, 1), Built("TEST_VAST_HIT", 2, 1), .. Enumerable.Range(0, left).Select(static y => Built("TEST_VAST", 1, y * 2))],
            Research = [new ResearchProjectSnapshot("UNLOCK", 12, 0, 1000)],
            Productions = [new ProductionSnapshot("TEST_MAKE", 12, 0, 5, false, false, false, new Dictionary<string, int>())],
            Soldiers = [.. owner.Soldiers.Select(static soldier => soldier with { Personal = soldier.Personal! with { Training = true, PsiTraining = true } })],
        }, rules: Manufacture);

        var damaged = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDamagedByMissiles>());
        Assert.Equal([new DestroyedFacilityCount("TEST_VAST_HIT", 1)], damaged.Destroyed);
        var owner = campaign.Capture().Bases[0];
        Assert.Equal((staff, before.Scientists + 12 - staff), (Assert.Single(owner.Research).Assigned, owner.Scientists));
        // A production left without engineers is cancelled.
        Assert.Equal((staff, before.Engineers + 12 - staff), (owner.Productions.Sum(static production => production.Assigned), owner.Engineers));
        Assert.All(owner.Soldiers, soldier => Assert.Equal((left != 0, left != 0), (soldier.Personal!.Training, soldier.Personal.PsiTraining)));
    }

    [Fact]
    public void AnEmptyHangarsLossCancelsCraftProductionThatNoLongerFitsAndLostStorageDropsItemTransfers()
    {
        // No crafts are drawn in a hangar of another type: its productions of crafts beyond the remaining hangars
        // go (engineers return), and with the stores overfull the items in transit are lost; personnel transfers
        // stay while the quarters still fit.
        const string Rooms = """
              - type: TEST_HANGAR
                mapName: LOGISTICS
                crafts: 1
                hangarType: 7
              - type: TEST_STORE_HIT
                mapName: LOGISTICS
                storage: 10
              - type: TEST_WORKSHOP
                mapName: LOGISTICS
                workshops: 10
                missileAttraction: 0

            """;
        const string Crafts = """
            crafts:
              - type: TEST_CRAFT
                hangarType: 7
            manufacture:
              - {name: TEST_BUILD_CRAFT, category: STR_CRAFT, time: 100, producedItems: {TEST_CRAFT: 1}}

            """;
        var (_, campaign, before) = Missiled(2, Rooms, owner => owner with
        {
            Facilities = [Built("TEST_LIFT", 1, 1), Built("TEST_HANGAR", 2, 1), Built("TEST_WORKSHOP", 0, 1), Built("TEST_STORE_HIT", 1, 2)],
            Productions = [new ProductionSnapshot("TEST_BUILD_CRAFT", 6, 0, 1, false, false, false, new Dictionary<string, int>())],
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["SUPPLY"] = 3 },
            Transfers = [new TransferSnapshot(900, 5, CampaignTransferKind.Item, "SUPPLY", 2),
                new TransferSnapshot(901, 5, CampaignTransferKind.Engineer, "", 1)],
        }, rules: Crafts);

        var damaged = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDamagedByMissiles>());
        Assert.Equivalent(new[] { new DestroyedFacilityCount("TEST_HANGAR", 1), new DestroyedFacilityCount("TEST_STORE_HIT", 1) },
            damaged.Destroyed, strict: true);
        Assert.True(damaged.StoresOverfull);
        var owner = campaign.Capture().Bases[0];
        Assert.Empty(owner.Productions);
        Assert.Equal(before.Engineers + 6, owner.Engineers);
        Assert.Equal([901], owner.Transfers.Select(static transfer => transfer.Id));
        Assert.Equal(before.Crafts.Count, owner.Crafts.Count);
    }

    [Fact]
    public void TheCrewOfACraftLostOnItsWayToAnEmptyHangarArrivesWithoutIt()
    {
        // Base::damageFacility drops the craft's transfer alone. Its crew named a craft that is not there, which stopped the campaign at
        // the next copy; a load gives such a soldier no craft (Phase 8 branch 6 S19, finding R8-2).
        const string Rooms = """
              - type: TEST_HANGAR
                mapName: LOGISTICS
                crafts: 1
                hangarType: 7

            """;
        const string Crafts = """
            crafts:
              - type: TEST_CRAFT
                hangarType: 7

            """;
        var (_, campaign, before) = Missiled(1, Rooms, owner =>
        {
            var crew = owner.Soldiers[0] with { Personal = owner.Soldiers[0].Personal! with { CraftType = "TEST_CRAFT", CraftId = 31 } };
            return owner with
            {
                Facilities = [Built("TEST_LIFT", 1, 1), Built("TEST_HANGAR", 2, 1)],
                Soldiers = [.. owner.Soldiers.Skip(1)],
                Transfers =
                [
                    new TransferSnapshot(900, 1, CampaignTransferKind.Soldier, crew.RuleId, 1, crew),
                    new TransferSnapshot(901, 1, CampaignTransferKind.Craft, "TEST_CRAFT", 1, Craft: new CraftSnapshot("TEST_CRAFT", 31)
                    { Logistics = new CraftLogisticsState(0, 0, "STR_READY", [], new Dictionary<string, int>(), []) }),
                ],
            };
        }, rules: Crafts);

        Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<BaseDamagedByMissiles>());
        var left = Assert.Single(campaign.Capture().Bases[0].Transfers);
        Assert.Equal((900, "", 0), (left.Id, left.Soldier!.Personal!.CraftType, left.Soldier.Personal.CraftId));
        // Past the next copies, to the crew's arrival.
        for (var ticks = 0; ticks < 720;) ticks += Assert.IsType<CampaignTimeAdvanced>(campaign.Execute(new AdvanceCampaignTime(720 - ticks)).Events[0]).Summary.TickCount;
        var owner = campaign.Capture().Bases[0];
        Assert.Empty(owner.Transfers);
        Assert.Equal(before.Soldiers.Count + 1, owner.Soldiers.Count);
        Assert.Null(campaign.QueryFault());
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(50, true)]
    public void AWoundedSoldierDefendsTheBaseWhenFitEnoughForTheOption(int woundedDefendBaseIf, bool defends)
    {
        // Base::getAvailableSoldiers(true, true): an unassigned wounded soldier defends when Soldier::canDefendBase's
        // remaining health (30 - 3 recovery days - 9 missing = 60%) reaches oxceWoundedDefendBaseIf; with nobody else
        // the base falls.
        var (content, campaign, baseId) = Create(defended: false);
        var snapshot = campaign.Capture();
        var owner = snapshot.Bases[0];
        var soldier = owner.Soldiers[0] with
        {
            Personal = owner.Soldiers[0].Personal! with { CraftType = "", CraftId = 0, HealthMissing = 9, Recovery = 2.5f },
        };
        Assert.Equal(30, soldier.Personal!.CurrentStats["health"]);
        snapshot = snapshot with
        {
            Options = snapshot.Options with { WoundedDefendBaseIf = woundedDefendBaseIf },
            Bases = [owner with
            {
                Soldiers = [soldier],
                Crafts = [.. owner.Crafts.Select(static craft => craft.Logistics is null ? craft
                    : craft with { Logistics = craft.Logistics with { Vehicles = [] } })],
            }, .. snapshot.Bases.Skip(1)],
        };
        // The option survives a save.
        var reloaded = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot), content, 11, "wounded-defenders.sav").Campaign;
        Assert.Equal(woundedDefendBaseIf, reloaded.Options.WoundedDefendBaseIf);

        var events = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11)).Execute(new AdvanceCampaignTime(1)).Events;
        if (defends)
            Assert.Equal([soldier.Id], Assert.Single(events.OfType<DeploymentRequested>()).Request.Soldiers);
        else
            Assert.Equal(baseId, Assert.Single(events.OfType<BaseDestroyed>()).BaseId);
    }

    private const string InstantRetaliation = """

        alienMissions:
          - type: MISSION_INSTANT
            objective: 6
            spawnUfo: UFO_HUNTER
            raceWeights:
              0: {RACE_A: 1}
            waves:
              - {ufo: UFO_SCOUT, count: 1, trajectory: TRAJ_PATROL, timer: 0}

        """;

    // An instant retaliation due at the next half-hour, instead of the saved assault UFO.
    private static CampaignState CreateInstant(bool defended, string ufoRules = "")
    {
        var (content, campaign, _) = Create(defended, ufoRules: InstantRetaliation + ufoRules);
        var snapshot = campaign.Capture();
        snapshot = snapshot with
        {
            Time = new CampaignTime(1, 1, 1, 1999, 1, 29, 55),
            World = snapshot.World with
            {
                Missions = [new AlienMissionSnapshot(5, "MISSION_INSTANT", "REGION", "RACE_A", 0, 0, 30, 0, -1)],
                Ufos = [],
            },
        };
        return CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
    }

    [Fact]
    public void AnInstantRetaliationIsBornOverTheBaseAndOpensItsDefenseInTheSameTick()
    {
        var campaign = CreateInstant(defended: true);
        var owner = campaign.Capture().Bases[0];
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var started = Assert.Single(result.Events.OfType<BaseDefenseStarted>());
        Assert.Equal(owner.Id, started.BaseId);
        var ufo = Assert.Single(campaign.Capture().World.Ufos);
        Assert.Equal(("UFO_HUNTER", RuntimeTrajectory, 1, WorldAltitudes.Ground, owner.Longitude, owner.Latitude),
            (ufo.RuleId, ufo.TrajectoryId, ufo.TrajectoryPoint, ufo.Altitude, ufo.Longitude, ufo.Latitude));
        // The instant mission spawns one ship only; skipping the defenses spends it on the garrison's battle.
        var resolved = campaign.Execute(new ResolveBaseDefense(owner.Id, Fire: false)).Events;
        Assert.IsType<DeploymentRequested>(resolved[1]);
        Assert.True(Assert.Single(campaign.Capture().World.Missions).Interrupted);
    }

    [Fact]
    public void AnInstantRetaliationWithFacilityMissilesDamagesTheBaseInItsBirthTick()
    {
        var campaign = CreateInstant(defended: false, ufoRules: Missiles(3));
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.DoesNotContain(result.Events, static evt => evt is CampaignActionBlocked);
        Assert.Single(result.Events.OfType<BaseDamagedByMissiles>());
    }

    // Both test vehicles fire VEHICLE_AMMO and load two clips of it.
    private const string VehicleAmmo = """

        items:
          - type: VEHICLE_AMMO
            clipSize: 2
          - type: VEHICLE
            compatibleAmmo: [VEHICLE_AMMO]
            vehicleFixedAmmoSlot: 0
          - type: VEHICLE_B
            compatibleAmmo: [VEHICLE_AMMO]
            vehicleFixedAmmoSlot: 0

        """;

    [Fact]
    public void StoredVehiclesWithTheirClipsDefendAnUngarrisonedBase()
    {
        // Three clips load one vehicle of two; the stores themselves stay for battle generation to move.
        var stores = new Dictionary<string, int> { ["VEHICLE"] = 2, ["VEHICLE_AMMO"] = 3 };
        var (_, campaign, baseId) = Create(defended: false, defenders: false, stores: stores);
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        var request = Assert.Single(result.Events.OfType<DeploymentRequested>()).Request;
        Assert.Equal(("STR_BASE_DEFENSE", baseId), (request.MissionType, request.BaseId));
        Assert.Empty(request.Soldiers);
        Assert.Equal(["VEHICLE"], request.Vehicles);
        var items = campaign.Capture().Bases[0].Items;
        Assert.Equal((2, 3), (items["VEHICLE"], items["VEHICLE_AMMO"]));
    }

    [Fact]
    public void DefensesThatFireTheLastFreeRoundLeaveTheStoredVehiclesTheirs()
    {
        // Base::setupDefenses takes the vehicles and their clips out of the stores before a defense loads from what is left
        // (Phase 8 branch 6 S19, finding R9-1). Two vehicles take two clips each, and one clip is free for the one shot.
        const string Cannon = """
              - type: DEF_CANNON
                defense: 1
                hitRatio: 0
                ammoNeeded: 1
                ammoItem: VEHICLE_AMMO

            """;
        var stores = new Dictionary<string, int> { ["VEHICLE"] = 2, ["VEHICLE_AMMO"] = 5 };
        var (_, campaign, baseId) = Create(defended: true, defenders: false, stores: stores, facilities: Cannon);
        campaign.Execute(new AdvanceCampaignTime(1));
        var request = Assert.Single(campaign.Execute(new ResolveBaseDefense(baseId, Fire: true)).Events.OfType<DeploymentRequested>()).Request;
        Assert.Equal(["VEHICLE", "VEHICLE"], request.Vehicles);
        var items = campaign.Capture().Bases[0].Items;
        Assert.Equal((2, 4), (items["VEHICLE"], items.GetValueOrDefault("VEHICLE_AMMO")));
    }

    [Fact]
    public void StoredVehiclesCompetingForTooFewClipsAreServedInRuleOrder()
    {
        // Three clips load one vehicle: the first-loaded vehicle rule takes them (ADR 0034).
        var stores = new Dictionary<string, int> { ["VEHICLE"] = 1, ["VEHICLE_B"] = 1, ["VEHICLE_AMMO"] = 3 };
        var (_, campaign, _) = Create(defended: false, defenders: false, stores: stores);
        var request = Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<DeploymentRequested>()).Request;
        Assert.Equal(["VEHICLE"], request.Vehicles);
    }

    [Fact]
    public void TheGeoscapeOpensTheDefenseWindowAndStartFiringShootsTheUfoDown()
    {
        var (content, campaign, baseId) = Create(defended: true);
        var client = StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));
        client.Tick(SessionClock.GeoClock);
        var defense = Assert.Single(client.Popups);
        Assert.Equal(["STR_START_FIRING", "STR_SKIP_FIRING"], defense.Actions.Select(static action => action.Label));
        Assert.False(client.TimeCanRun);
        client.Choose(0);
        Assert.Equal(["STR_UFO_DESTROYED"], Assert.Single(client.Popups).Lines);
        Assert.Null(Query(campaign).QueryBaseDefense());
        client.Choose(0);
        Assert.True(client.TimeCanRun);
        Assert.Equal(baseId, campaign.Capture().Bases[0].Id);
    }

    private static GeoscapeClient Client(RuntimeContent content, CampaignState campaign) =>
        StrategicWorldGeoscapeScenarioTests.Client(content, CampaignUiSession.ForCampaign(campaign, campaign, campaign),
            save: static () => { }, load: static () => throw new InvalidOperationException("No save to load."));

    [Fact]
    public void SkippingTheDefensesInTheGeoscapeShowsTheBattleRequest()
    {
        var (content, campaign, _) = Create(defended: true);
        var client = Client(content, campaign);
        client.Tick(SessionClock.GeoClock);
        client.Choose(1);
        Assert.Equal("Start the battle", Assert.Single(client.Popups).Title);
        Assert.Equal("STR_BASE_DEFENSE", Assert.Single(client.Popups).Lines[0]);
    }

    [Fact]
    public void TheGeoscapeReportsTheLostBaseAndThenTheLostCampaign()
    {
        var (content, campaign, _) = Create(defended: false, defenders: false);
        var client = Client(content, campaign);
        client.Tick(SessionClock.GeoClock);
        Assert.Equal("STR_THE_ALIENS_HAVE_DESTROYED_THE_UNDEFENDED_BASE", Assert.Single(client.Popups).Title);
        client.Choose(0);
        // The next five-second tick finds no base: END_LOSE.
        client.Tick(SessionClock.GeoClock);
        Assert.Equal("The campaign is lost", Assert.Single(client.Popups).Title);
        Assert.Equal(2, campaign.Capture().Ending);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBriefingOfABaseDefenseEndsTheRetaliationTargetAndMarksAMultiUfoMissionInProgress(bool multiUfo)
    {
        // BriefingState's constructor (Phase 7 branch 3): the base with a retaliation mission is no target any more; a multi-UFO
        // retaliation remembers that more UFOs may be coming.
        var (content, campaign, baseId) = Create(defended: true, ufoRules: multiUfo ? "alienMissions:\n  - type: MISSION_RETALIATION\n    multiUfoRetaliation: true\n" : "");
        var snapshot = campaign.Capture();
        snapshot = snapshot with { Bases = [snapshot.Bases[0] with { RetaliationTarget = true, RetaliationMissionId = 4 }, .. snapshot.Bases.Skip(1)] };
        campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(11));
        campaign.Handlers.Operation<Oxce.Gameplay.Battles.ICampaignDeploymentHandOver>().BriefBaseDefense(baseId);
        var after = campaign.Capture();
        Assert.False(after.Bases[0].RetaliationTarget);
        Assert.Equal(multiUfo, Assert.Single(after.World.Missions).MultiUfoRetaliationInProgress);

        // A base without a retaliation mission keeps its flag, and an unknown base is ignored.
        var (otherContent, other, otherId) = Create(defended: true);
        var marked = other.Capture();
        marked = marked with { Bases = [marked.Bases[0] with { RetaliationTarget = true, RetaliationMissionId = 99 }, .. marked.Bases.Skip(1)], World = marked.World with { Missions = [], Ufos = [] } };
        other = CampaignState.Restore(marked, otherContent, new SplitMix64RandomSource(11));
        var handOver = other.Handlers.Operation<Oxce.Gameplay.Battles.ICampaignDeploymentHandOver>();
        handOver.BriefBaseDefense(otherId);
        handOver.BriefBaseDefense(otherId + 1000);
        Assert.True(other.Capture().Bases[0].RetaliationTarget);
    }

    [Fact]
    public void StaffThatALostFacilitySendsBackEndsAtTheRange()
    {
        // No limit holds the free and the assigned staff of a base together.
        const string More = """
              - {type: TEST_SHOP, mapName: LOGISTICS, workshops: 10}

            research: [{name: TEST_TOPIC, cost: 100}]
            manufacture: [{name: TEST_PRODUCT, time: 100, producedItems: {SUPPLY: 1}}]

            """;
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], Defense.TrimEnd() + "\n" + More);
        var snapshot = CreateSnapshot(content, "Freed staff");
        var campaign = CampaignState.Restore(snapshot with
        {
            Bases = [snapshot.Bases[0] with
            {
                Facilities = [Built("TEST_LIFT", 2, 2), Built("TEST_LAB", 3, 2), Built("TEST_SHOP", 2, 3)],
                Scientists = int.MaxValue - 2,
                Engineers = int.MaxValue - 2,
                Crafts = [], Soldiers = [], Transfers = [],
                Research = [new("TEST_TOPIC", 5, 0, 100)],
                Productions = [new("TEST_PRODUCT", 5, 0, 1, false, false, false, new Dictionary<string, int>())],
            }],
        }, content, new SplitMix64RandomSource(11));
        var owner = campaign.BaseStates[0];
        campaign.DamageDemolishedFacilities(owner, [owner.Facilities[1], owner.Facilities[2]], static _ => { });
        Assert.Equal((int.MaxValue, int.MaxValue), (owner.Scientists, owner.Engineers));
        AdvanceUnblocked(campaign, 1);
    }
}
