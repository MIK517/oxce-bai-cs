using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>Shared setup and assertions for the strategic-world compatibility tests.</summary>
internal static class StrategicWorldTestSupport
{
    /// <summary>Every unit draw is the same value, so a birth inside a rectangle lands at a known interpolation of it.</summary>
    public sealed class FixedUnitRandom(double unit) : IStatefulRandomSource
    {
        public ulong State { get; private set; }
        public void Restore(ulong state) => State = state;
        public int NextExclusive(int maximum) { State++; return 0; }
        public uint NextUInt32() { State++; return 0; }
        public ulong NextUInt64() { State++; return 0; }
        public int NextInclusive(int minimum, int maximum) { State++; return minimum; }
        public double NextUnit() { State++; return unit; }
    }

    /// <summary>A birth drawn past a pole is folded as Target::setLatitude does: to the other side of the meridian.</summary>
    public static void AssertFoldedPastThePole(double longitude, double latitude, double drawnLongitudeDegrees, double drawnLatitudeDegrees)
    {
        Assert.InRange(drawnLatitudeDegrees, 90.0001, 180);
        Assert.Equal((180 - drawnLatitudeDegrees) * Math.PI / 180, latitude, 9);
        Assert.Equal(((drawnLongitudeDegrees + 180) % 360) * Math.PI / 180, longitude, 9);
    }

    /// <summary>Executes one native-backed read script in either detection caller across reload.</summary>
    public static void AssertDetectionReadScript(string code, bool fromCraft, string extraRules = "")
    {
        var parser = fromCraft ? "detectUfoFromCraft" : "detectUfoFromBase";
        var content = StrategicReadinessTestContent.Load(["strategic-world.rul"], $$"""
            {{extraRules}}
            ufos:
              - type: UFO_READ_SCRIPT
                speedMax: 2200
                damageMax: 50
                scripts:
                  {{parser}}: '{{code}}'
            """);
        var snapshot = CreateUfoTransitCampaign(content, new CampaignTime(1, 1, 1, 1999, 1, 29, 55), "UFO_READ_SCRIPT", 2200).Capture();
        if (fromCraft)
            snapshot = snapshot.WithCraft("SHIP", craft => craft with
            {
                Logistics = craft.Logistics! with { Status = "STR_OUT", Speed = 0, Destination = null },
            });
        var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(217));
        campaign = Reload(content, campaign, 217, "read-script-before.sav");
        AdvanceUnblocked(campaign, 1);
        Assert.True(Assert.Single(campaign.Capture().World.Ufos).Detected);
        Reload(content, campaign, 217, "read-script-after.sav");
    }

    /// <summary>A veteran logistics campaign with base Alpha placed at (0.2, 0.1) and month zero.</summary>
    public static CampaignSnapshot CreateSnapshot(RuntimeContent content, string name)
    {
        var campaign = TestFixtures.CreateLogisticsCampaign(content, name, CampaignDifficulty.Veteran);
        campaign.Execute(new PlaceStartingBase(0, "Alpha", 0.2, 0.1));
        return campaign.Capture() with { MonthsPassed = 0 };
    }

    /// <summary>One MISSION_LANDING mission with a landed UFO_SCOUT at the start of 1 January 1999.</summary>
    public static CampaignSnapshot CreateLifecycleSnapshot(RuntimeContent content)
    {
        var snapshot = CreateSnapshot(content, "World lifecycle");
        return snapshot with
        {
            RandomState = 17,
            Time = new CampaignTime(1, 1, 1, 1999, 1, 0, 0),
            World = snapshot.World with
            {
                Missions = [new AlienMissionSnapshot(4, "MISSION_LANDING", "REGION", "RACE_A", 1, 0, 1500, 1, -1)],
                Ufos = [new UfoSnapshot(9, "UFO_SCOUT", 4, "TRAJ_LANDING", 2,
                    Degrees(8), Degrees(2), UfoStatus.Landed, WorldAltitudes.Ground)
                {
                    Id = 3, MissionWaveNumber = 0, Shield = 0, SecondsRemaining = 10,
                    Destination = WorldTargetReference.ForWaypoint(0, new(Degrees(8.01), Degrees(2))),
                }],
            },
        };
    }

    /// <summary>One flying UFO at (0.4, 0.2) heading for its saved waypoint at (1.0, 0.6);
    /// the mission's next wave is the one after the UFO's own wave.</summary>
    public static CampaignState CreateUfoTransitCampaign(RuntimeContent content, CampaignTime time,
        string ufoRuleId = "UFO_HUNTER", int speed = 3200, string missionRuleId = "MISSION_SCOUT",
        string trajectoryId = "TRAJ_PATROL", int missionWaveNumber = 1)
    {
        var snapshot = CreateSnapshot(content, "UFO transit");
        var mission = new AlienMissionSnapshot(
            4, missionRuleId, "REGION", "RACE_A", missionWaveNumber + 1, 0, 1500, 1, -1);
        var ufo = new UfoSnapshot(9, ufoRuleId, 4, trajectoryId, 0,
            0.4, 0.2, UfoStatus.Flying, "STR_HIGH_UC")
        {
            Id = 3,
            Speed = speed,
            MissionWaveNumber = missionWaveNumber,
            Destination = new WorldTargetReference(WorldTargetKind.Waypoint,
                WorldTargetReference.WaypointType, 0, 1.0, 0.6),
        };
        return CampaignState.Restore(snapshot with
        {
            Time = time,
            World = snapshot.World with { Missions = [mission], Ufos = [ufo] },
        }, content, new SplitMix64RandomSource(40));
    }

    public static double Degrees(double value) => value * Math.PI / 180;

    /// <summary>Replaces every craft of <paramref name="ruleId"/> in the first base.</summary>
    public static CampaignSnapshot WithCraft(this CampaignSnapshot snapshot, string ruleId,
        Func<CraftSnapshot, CraftSnapshot> change)
    {
        var owner = snapshot.Bases[0];
        Assert.Contains(owner.Crafts, craft => craft.RuleId == ruleId);
        return snapshot with
        {
            Bases = [owner with
            {
                Crafts = [.. owner.Crafts.Select(craft => craft.RuleId == ruleId ? change(craft) : craft)],
            }, .. snapshot.Bases.Skip(1)],
        };
    }

    /// <summary>Adds a facility at the origin of the first base.</summary>
    public static CampaignSnapshot WithFacility(this CampaignSnapshot snapshot, string ruleId,
        int buildTime = 0, bool disabled = false)
    {
        var owner = snapshot.Bases[0];
        return snapshot with
        {
            Bases = [owner with
            {
                Facilities = [.. owner.Facilities, new FacilitySnapshot(ruleId, 1, 0, buildTime, 0, false, disabled, false)],
            }, .. snapshot.Bases.Skip(1)],
        };
    }

    public static CampaignSnapshot WithNextId(this CampaignSnapshot snapshot, string key, int value)
    {
        var ids = snapshot.NextIds.ToDictionary(static pair => pair.Key, static pair => pair.Value,
            StringComparer.Ordinal);
        ids[key] = value;
        return snapshot with { NextIds = ids };
    }

    /// <summary>Advances exactly one tick and asserts that it produced no notification.</summary>
    public static void AdvanceOne(CampaignState campaign) => Assert.Equal(1,
        Assert.IsType<CampaignTimeAdvanced>(Assert.Single(campaign.Execute(new AdvanceCampaignTime(1)).Events))
            .Summary.TickCount);

    /// <summary>The refusal of a number out of range in a tick, which plain checked arithmetic leaves without a name.</summary>
    public static string OutOfRange(string tick) => $"A number computed in {tick} exceeds the supported range.";

    /// <summary>The refusal of a new site or base whose number a site, a base, a craft or a mission of its marker's name holds.</summary>
    public static string IdentityHeld(string marker, int id) => $"A new {marker} identity {id} is already held by another target.";

    /// <summary>The next tick is refused with this one reason, with nothing changed or drawn, and the campaign can go on.</summary>
    public static void AssertTimeRefused(CampaignState campaign, string reason)
    {
        var before = campaign.Capture();
        var promoted = CampaignState.PromotedTicks;
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(0, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.Equal([reason], result.Events.OfType<CampaignActionBlocked>().Select(static e => e.Reason));
        Assert.Equivalent(before, campaign.Capture(), strict: true);
        Assert.Equal(before.RandomState, campaign.Random.State);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        Assert.Null(campaign.QueryFault());
    }

    /// <summary>How many transfers a tick has sent, by the counter that numbers them above all that are held.</summary>
    public static int QueuedTransfers(CampaignSnapshot before, CampaignSnapshot after)
    {
        var first = Math.Max(before.NextIds.GetValueOrDefault("oxcePortTransfer", 1),
            before.Bases.SelectMany(static owner => owner.Transfers).Select(static transfer => transfer.Id).DefaultIfEmpty().Max() + 1);
        return Math.Max(0, after.NextIds.GetValueOrDefault("oxcePortTransfer", 1) - first);
    }

    /// <summary>
    /// The next tick's draws decide whether it meets the limit: with some of 32 seeds it is refused with <paramref name="reason"/>,
    /// with the others it plays and leaves a state for which <paramref name="within"/> holds.
    /// </summary>
    public static void AssertTimeRefusedByItsDraws(RuntimeContent content, CampaignSnapshot initial, string reason, Func<CampaignSnapshot, bool> within)
    {
        var refused = 0;
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var snapshot = initial with { RandomState = seed };
            var campaign = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed));
            if (campaign.Execute(new AdvanceCampaignTime(1)).Events.OfType<CampaignActionBlocked>().Any())
            {
                AssertTimeRefused(CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed)), reason);
                refused++;
            }
            else Assert.True(within(campaign.Capture()));
        }
        Assert.InRange(refused, 1, 31);
    }

    /// <summary>Runs <paramref name="action"/> with ticks promoted from <paramref name="level"/> (ADR 0058, "The test switch and the staged mode").</summary>
    public static T PromotedFrom<T>(CampaignTimeTrigger level, Func<T> action)
    {
        var previous = CampaignState.PromotedFromInThisFlow.Value;
        CampaignState.PromotedFrom = level;
        try { return action(); }
        finally { CampaignState.PromotedFromInThisFlow.Value = previous; }
    }

    /// <summary>Runs <paramref name="action"/> with no tick on a shadow: the control of the copy (ADR 0058, the level "none").</summary>
    public static T Direct<T>(Func<T> action)
    {
        var promoted = CampaignState.PromotedTicks;
        var result = PromotedFrom(CampaignState.NeverPromoted, action);
        Assert.Equal(promoted, CampaignState.PromotedTicks);
        return result;
    }

    /// <inheritdoc cref="Direct{T}(Func{T})"/>
    public static void Direct(Action action) => Direct(() =>
    {
        action();
        return true;
    });

    /// <summary>
    /// Two runs ended in the same state: equal member by member, and with every list in the same order, which the reference
    /// thinks, moves and draws in and which xUnit's equivalence ignores. Only the order of a dictionary's keys is free.
    /// </summary>
    public static void AssertSameState(CampaignSnapshot expected, CampaignSnapshot actual)
    {
        Assert.Equivalent(expected, actual, strict: true);
        StagingVerification.AssertSame(expected, actual, "the run it is compared with");
    }

    /// <summary>The events by type and content, to compare two runs in order (xUnit's equivalence ignores the order of a list).</summary>
    public static IEnumerable<string> Described(IEnumerable<ICampaignEvent> events) =>
        events.Select(static e => e.GetType().Name + System.Text.Json.JsonSerializer.Serialize(e, e.GetType()));

    /// <summary>Advances <paramref name="ticks"/> ticks, resuming after pausing notifications.</summary>
    public static void AdvanceUnblocked(CampaignState campaign, int ticks)
    {
        while (ticks > 0)
        {
            var result = campaign.Execute(new AdvanceCampaignTime(ticks));
            Assert.Empty(result.Events.OfType<CampaignActionBlocked>());
            var advanced = Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount;
            Assert.InRange(advanced, 1, ticks);
            ticks -= advanced;
        }
    }

    /// <summary>
    /// Branch 5 S4: the tick where a craft and a UFO meet runs and opens an interception, which pauses
    /// time. This replaces the earlier atomic interception guard at the same tick.
    /// </summary>
    /// <summary>
    /// The control of a promoted wave (S15e): a tick the forecast proves plays the same on a shadow as in place. One campaign
    /// runs with every tick promoted, the other with none (ADR 0058); after each tick their captures are equal.
    /// </summary>
    public static void AssertShadowPlaysLikeThePlainTick(RuntimeContent content, CampaignSnapshot snapshot, ulong seed, int ticks)
    {
        var forced = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed));
        var plain = CampaignState.Restore(snapshot, content, new SplitMix64RandomSource(seed));
        for (var tick = 0; tick < ticks; tick++)
        {
            var promoted = CampaignState.PromotedTicks;
            Direct(() => plain.Execute(new AdvanceCampaignTime(1)));
            PromotedFrom(CampaignTimeTrigger.FiveSeconds, () => forced.Execute(new AdvanceCampaignTime(1)));
            Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
            AssertSameState(plain.Capture(), forced.Capture());
        }
    }

    /// <summary>The tick plays on a shadow (one promoted tick, S15e) and ends by starting an interception.</summary>
    public static InterceptionStarted AssertPromotedInterceptionStarts(CampaignState campaign, bool? ufoAttacking = null)
    {
        var promoted = CampaignState.PromotedTicks;
        var started = AssertInterceptionStarts(campaign, ufoAttacking);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        return started;
    }

    public static InterceptionStarted AssertInterceptionStarts(CampaignState campaign, bool? ufoAttacking = null)
    {
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.DoesNotContain(result.Events, static evt => evt is CampaignActionBlocked);
        var started = Assert.IsType<InterceptionStarted>(result.Events.First(static evt => evt is InterceptionStarted));
        if (ufoAttacking is { } attacking) Assert.Equal(attacking, started.UfoAttacking);
        return started;
    }

    /// <summary>
    /// Branch 5 S6: the tick where a craft that may land reaches its landing target runs and queues a
    /// landing confirmation, which pauses time. This replaces the earlier landing guard at the same tick.
    /// </summary>
    public static LandingConfirmationRequested AssertLandingRequested(CampaignState campaign)
    {
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.DoesNotContain(result.Events, static evt => evt is CampaignActionBlocked);
        return Assert.IsType<LandingConfirmationRequested>(result.Events.First(static evt => evt is LandingConfirmationRequested));
    }

    /// <summary>
    /// Branch 5: a newborn hunter-killer that may select and reach a craft in its birth tick no longer stops time;
    /// the tick runs, and any interception it opens is the hunter's attack.
    /// </summary>
    public static void AssertNewbornHuntRuns(CampaignState campaign)
    {
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.DoesNotContain(result.Events, static evt => evt is CampaignActionBlocked);
        var ufos = campaign.Capture().World.Ufos;
        foreach (var started in result.Events.OfType<InterceptionStarted>())
        {
            Assert.True(started.UfoAttacking);
            // The window belongs to a hunter that targets this craft (escorts join its fight).
            Assert.Contains(ufos, ufo => ufo.Hunting && ufo.Destination is { Kind: WorldTargetKind.Craft } target &&
                target.TypeId == started.CraftTypeId && target.Id == started.CraftId);
        }
    }

    /// <summary>
    /// Branch 6 S5: a due event's payload runs inside the tick (staged, ADR 0035), where time once refused because a
    /// forecast could not prove the event interrupted. The tick runs, and the events in <paramref name="popped"/> (when
    /// given) are exactly those whose windows it opened, in order; an empty list means research interrupted them.
    /// </summary>
    public static IReadOnlyList<ICampaignEvent> AssertEventTickRuns(CampaignState campaign, string[]? popped = null)
    {
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.DoesNotContain(result.Events, static e => e is CampaignActionBlocked);
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        var opened = result.Events.OfType<CampaignEventOpened>().Select(static e => e.Window.RuleId).ToArray();
        if (popped is not null) Assert.Equal(popped, opened);
        return result.Events;
    }

    /// <summary>
    /// Asserts that the next tick is refused with <paramref name="reason"/> and changes nothing.
    /// </summary>
    public static void AssertTimeBlocked(CampaignState campaign, string reason)
    {
        var before = campaign.Capture();
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.Equal(0, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.Equal(reason, Assert.IsType<CampaignActionBlocked>(result.Events[^1]).Reason);
        Assert.Equivalent(before, campaign.Capture(), strict: true);
    }

    /// <summary>
    /// Asserts that the next tick, which a forecast could not prove once (S14), runs on a shadow and is adopted: it advances,
    /// nothing blocks it, it leaves the state and the events of the same tick run directly on a campaign (ADR 0058), and the
    /// adopted campaign captures and restores to the same state. A second control strips what the forecast could not prove (the hunters, or
    /// what <paramref name="withoutMark"/> removes) and must leave the same funds, research and base stores.
    /// </summary>
    public static IReadOnlyList<ICampaignEvent> AssertTimePromoted(CampaignState campaign,
        Func<CampaignSnapshot, CampaignSnapshot>? withoutMark = null)
    {
        var promoted = CampaignState.PromotedTicks;
        var before = campaign.Capture();
        var direct = CampaignState.Restore(before, campaign.Content, new SplitMix64RandomSource(1));
        // What the production and the stocks did must be the same whether or not a hunter is there.
        var control = CampaignState.Restore(withoutMark is not null ? withoutMark(before) : before with
        {
            World = before.World with { Ufos = [.. before.World.Ufos.Select(static ufo => ufo with { HunterKiller = false, Hunting = false })] },
        }, campaign.Content, new SplitMix64RandomSource(1));
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.DoesNotContain(result.Events, static e => e is CampaignActionBlocked);
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        control.Execute(new AdvanceCampaignTime(1));
        var expected = control.Capture();
        var adopted = campaign.Capture();
        Assert.Equal(Described(Direct(() => direct.Execute(new AdvanceCampaignTime(1)).Events)), Described(result.Events));
        AssertSameState(direct.Capture(), adopted);
        Assert.Equivalent(expected.Funds, adopted.Funds, strict: true);
        Assert.Equivalent(expected.Incomes, adopted.Incomes, strict: true);
        Assert.Equivalent(expected.Expenditures, adopted.Expenditures, strict: true);
        Assert.Equivalent(expected.ResearchScores, adopted.ResearchScores, strict: true);
        Assert.Equivalent(expected.CompletedResearch, adopted.CompletedResearch, strict: true);
        Assert.Equivalent(expected.Bases.Select(static b => (b.Items, b.Transfers, b.Productions, b.Research)),
            adopted.Bases.Select(static b => (b.Items, b.Transfers, b.Productions, b.Research)), strict: true);
        var restored = CampaignState.Restore(adopted, campaign.Content, new SplitMix64RandomSource(1));
        Assert.Equivalent(adopted, restored.Capture(), strict: true);
        return result.Events;
    }

    /// <summary>
    /// Asserts that the next tick, whose newborn waves or escorts a forecast cannot follow (S15e), runs on a shadow and is adopted:
    /// it advances, nothing blocks it, the adopted campaign restores to the same state, and a tick later it plays like the
    /// restored copy. The shadow's execution is the same code the plain ticks run, so the tick is judged by its round trip.
    /// </summary>
    public static IReadOnlyList<ICampaignEvent> AssertWaveTickPromoted(CampaignState campaign)
    {
        var promoted = CampaignState.PromotedTicks;
        var result = campaign.Execute(new AdvanceCampaignTime(1));
        Assert.DoesNotContain(result.Events, static e => e is CampaignActionBlocked);
        Assert.Equal(1, Assert.IsType<CampaignTimeAdvanced>(result.Events[0]).Summary.TickCount);
        Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
        var adopted = campaign.Capture();
        var restored = CampaignState.Restore(adopted, campaign.Content, new SplitMix64RandomSource(1));
        Assert.Equivalent(adopted, restored.Capture(), strict: true);
        var next = campaign.Execute(new AdvanceCampaignTime(1)).Events;
        var nextRestored = restored.Execute(new AdvanceCampaignTime(1)).Events;
        Assert.Equal(next.Select(static e => e.GetType()), nextRestored.Select(static e => e.GetType()));
        Assert.Equivalent(campaign.Capture(), restored.Capture(), strict: true);
        return result.Events;
    }

    /// <summary>
    /// A tick whose daily research may or may not delete an alien base that a craft follows runs on a shadow (S17a). For each of
    /// 48 seeds the promoted tick is judged by its outcome: it advances as a promoted tick, reloads to the same state, and equals the
    /// same tick of a control whose research outcome is certain (the base code "CORE" always deletes, "" never does), which the
    /// forecast proves without a shadow. Both outcomes must occur, so a shadow that skipped the deletion of the followers, or the
    /// fuel, speed or escort result that follows from it, fails against the control of the outcome that happened.
    /// </summary>
    public static void AssertUncertainDeletionMatchesCertainOutcomes(CampaignSnapshot initial, Func<string, RuntimeContent> content,
        bool checkDestination = true)
    {
        var uncertain = content("BONUS");
        var controls = new Dictionary<bool, RuntimeContent> { [true] = content("CORE"), [false] = content("") };
        HashSet<bool> outcomes = [];
        for (ulong seed = 1; seed <= 48; seed++)
        {
            var snapshot = initial with { RandomState = seed };
            var promoted = CampaignState.PromotedTicks;
            var campaign = CampaignState.Restore(snapshot, uncertain, new SplitMix64RandomSource(seed));
            var result = campaign.Execute(new AdvanceCampaignTime(1));
            Assert.DoesNotContain(result.Events, static e => e is CampaignActionBlocked);
            Assert.Equal(promoted + 1, CampaignState.PromotedTicks);
            var after = campaign.Capture();
            var deleted = after.CompletedResearch.Contains("BONUS");
            outcomes.Add(deleted);
            // Target::~Target returns every follower of a deleted base to its own base; a surviving base keeps its followers (a craft that arrives in the tick has no destination). A craft whose low fuel sends it home in either outcome
            // (checkDestination false) is judged by the control alone.
            var followers = snapshot.Bases.SelectMany(static b => b.Crafts).Where(static c => c.Logistics?.Destination?.Kind == WorldTargetKind.AlienBase)
                .Select(static c => c.Id).ToArray();
            Assert.NotEmpty(followers);
            foreach (var id in checkDestination ? followers : [])
                Assert.Equal(!deleted, after.Bases.SelectMany(static b => b.Crafts).Single(c => c.Id == id).Logistics!.Destination?.Kind
                    == WorldTargetKind.AlienBase);
            var control = CampaignState.Restore(snapshot, controls[deleted], new SplitMix64RandomSource(seed));
            AdvanceUnblocked(control, 1);
            AssertSameState(control.Capture(), after);
            Assert.Equivalent(after, CampaignState.Restore(after, uncertain, new SplitMix64RandomSource(seed)).Capture(), strict: true);
        }
        Assert.Equal(2, outcomes.Count);
    }

    /// <summary>
    /// The state after a load: <c>Craft::load</c> gives each craft its destination anew, so that one whose speed is not the full one, which
    /// these tests set by hand, has it afterwards, and one that is not out takes off again. The same snapshot where no craft changes.
    /// </summary>
    public static CampaignSnapshot AsLoaded(RuntimeContent content, CampaignSnapshot snapshot)
    {
        var rules = content.RuntimeRules;
        var changed = false;
        var bases = snapshot.Bases.Select(owner => owner with { Crafts = [.. owner.Crafts.Select(Loaded)] }).ToArray();
        return changed ? snapshot with { Bases = bases } : snapshot;

        CraftSnapshot Loaded(CraftSnapshot craft)
        {
            if (craft.Logistics is not { Destination: { } destination } state ||
                !CraftLogistics.TryEffectiveSpeedMaximum(rules.Crafts[rules.Crafts.GetRequired(craft.RuleId)].Value, [.. state.Weapons], rules, out var maximum)) return craft;
            var last = destination.Kind == WorldTargetKind.Craft;
            var takeoff = state.Status != "STR_OUT" && (last || state.Takeoff == 0) ? 60 : state.Takeoff;
            var speed = state.InBattlescape && !last ? 0 : maximum;
            if (takeoff != state.Takeoff) state = state with { Takeoff = takeoff };
            if (speed != state.Speed) state = state with { Speed = speed, SpeedRadian = WorldGeometry.RadianSpeed(speed), SpeedLongitude = 0, SpeedLatitude = 0 };
            if (ReferenceEquals(state, craft.Logistics)) return craft;
            changed = true;
            return craft with { Logistics = state };
        }
    }

    /// <summary>Saves, reloads and asserts that the loaded campaign is equivalent.</summary>
    public static CampaignState Reload(RuntimeContent content, CampaignState campaign, ulong seed, string name)
    {
        var snapshot = campaign.Capture();
        var restored = TestFixtures.LoadLogisticsSave(OxceSaveAdapter.EmitNewCampaign(snapshot), content,
            seed, name).Campaign;
        Assert.Equivalent(AsLoaded(content, snapshot), restored.Capture(), strict: true);
        return restored;
    }

    /// <summary>Saves and reloads <paramref name="times"/> times; after each reload the campaign still equals <paramref name="expected"/>.</summary>
    public static CampaignState ReloadRepeatedly(RuntimeContent content, CampaignState campaign, ulong seed, string name, int times,
        CampaignSnapshot expected)
    {
        for (var pass = 0; pass < times; pass++)
        {
            campaign = Reload(content, campaign, seed, name);
            AssertSameState(AsLoaded(content, expected), campaign.Capture());
        }
        return campaign;
    }

    /// <summary>
    /// Advances a reloaded campaign and its never-saved control by the same ticks and requires the same state: the save
    /// kept everything later ticks read. The crafts of a control that a load changes take that change (<see cref="AsLoaded"/>) where they
    /// are; the rest of the control stays as it was played, as no capture may hide what a save loses.
    /// </summary>
    public static void AssertContinuesLike(CampaignState control, CampaignState campaign, int ticks)
    {
        var loaded = AsLoaded(control.Content, control.Capture()).Bases;
        for (var index = 0; index < loaded.Count; index++)
        {
            var crafts = control.BaseStates[index].Crafts;
            for (var craft = 0; craft < crafts.Count; craft++)
                if (crafts[craft].Logistics is { Destination: not null } state && loaded[index].Crafts[craft].Logistics is { } given)
                    crafts[craft] = crafts[craft] with
                    {
                        Logistics = state with
                        {
                            Takeoff = given.Takeoff,
                            Speed = given.Speed,
                            SpeedRadian = given.SpeedRadian,
                            SpeedLongitude = given.SpeedLongitude,
                            SpeedLatitude = given.SpeedLatitude,
                        },
                    };
        }
        AdvanceUnblocked(campaign, ticks);
        AdvanceUnblocked(control, ticks);
        AssertSameState(control.Capture(), campaign.Capture());
    }

    /// <summary>Checks one ordinary count-two birth, including its possible first airborne arrival.</summary>
    public static bool AssertSelectedNewbornArrival(RuntimeContent content, CampaignSnapshot initial,
        IStatefulRandomSource expectedRandom, IStatefulRandomSource actualRandom)
    {
        TestFixtures.LoadVerifiedManifest("strategic-world-lifecycle");
        expectedRandom.Restore(initial.RandomState);
        var mission = Assert.Single(initial.World.Missions);
        var rules = content.RuntimeRules;
        var rule = rules.AlienMissions[rules.AlienMissions.GetRequired(mission.RuleId)].Value;
        var wave = rule.Waves[0];
        Assert.Equal(2u, wave.UfoCount);
        var path = rules.UfoTrajectories[wave.Trajectory!.Value].Value;
        var region = rules.Regions[rules.Regions.GetRequired(mission.RegionId)].Value;
        var maximum = rules.Ufos[wave.Ufo!.Value].Value.StatsForRace(mission.Race).SpeedMaximum;
        var speed = path.Speed(0, maximum);
        var origin = WorldGeometry.RandomPoint(region, path.Zone(0), -1, expectedRandom);
        var destination = WorldGeometry.RandomPoint(region, path.Zone(1), -1, expectedRandom);
        WorldTrajectory.SpawnCountdown(checked((int)wave.SpawnTimer), expectedRandom);
        expectedRandom.NextInclusive(0, 99); // Base detection, including chance zero.
        var arrived = WorldGeometry.Distance(origin, destination) <= WorldGeometry.RadianSpeed(speed);
        var position = WorldGeometry.Move(origin, destination, WorldGeometry.RadianSpeed(speed));
        if (arrived)
        {
            _ = WorldGeometry.RandomPoint(region, path.Zone(1), -1, expectedRandom);
            destination = WorldGeometry.RandomPoint(region, path.Zone(1), -1, expectedRandom);
        }
        var campaign = CampaignState.Restore(initial, content, actualRandom);
        AdvanceUnblocked(campaign, 1);
        var after = campaign.Capture();
        var ufo = Assert.Single(after.World.Ufos);
        Assert.Equal(position, ufo.Position);
        Assert.Equal(destination, ufo.Destination!.Position);
        Assert.Equal(arrived ? 1 : 0, ufo.TrajectoryPoint);
        Assert.Equal(arrived ? path.Speed(1, maximum) : speed, ufo.Speed);
        Assert.Equal(expectedRandom.State, after.RandomState);
        for (var pass = 0; pass < 3; pass++)
        {
            campaign = Reload(content, campaign, initial.RandomState, "selected-newborn-arrival.sav");
            Assert.Equivalent(after, campaign.Capture(), strict: true);
        }
        return arrived;
    }

    /// <summary>Managed bytes allocated on this thread by <paramref name="action"/>.</summary>
    public static long AllocatedBytes(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
