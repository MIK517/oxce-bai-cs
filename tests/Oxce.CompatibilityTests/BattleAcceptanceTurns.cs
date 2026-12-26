using System.Diagnostics;
using System.Text.Json;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S28: the scripted turns of the acceptance battles. The player ends turns (the <c>EndTurn</c> command, with the AI playing the hostile side) until the
/// battle's outcome is pending or for a number of turns. Each turn the battle validates, each viewer's filtered events and sight hold only what its side may know, the turn passes to the
/// player's next one, the end turn's events heard by the player's side, and the battle saves and reloads at a player's turn and goes on as the live one does, event for
/// event. A battle whose hostile side is a second player slot hands the turn to that slot. Refusals are the named ones of later branches. The cost of each AI turn is recorded in the
/// performance baselines.
/// </summary>
internal static class BattleAcceptanceTurns
{
    /// <summary>
    /// What the turns did, counted from the events the rules raised (not as one viewer saw them) and from the units' state. <c>Ended</c> says why the turns stopped before the number asked (the outcome pending and how the battle stood); <c>ReloadedAt</c> the turn indexes at which the battle was saved and loaded again and played the same turn as the live one did.
    /// </summary>
    internal sealed record Outcome(int Turns, string? Stopped, string? Ended, int AiUnits, int HostileSteps, int HostileShots, int HostileThrows, int HostileMelee, int PsiAttacks, int Panics,
        int Ignitions, int Deaths, int Reinforcements, int Screens, int BleedingUnits, int Recovered, int[] ReloadedAt, string? SecondSlot);

    /// <summary>The cost of the end turn command, with the AI's turn in it, in microseconds in the build that ran (<c>Build</c>): the first turn, the median and the slowest of the turns played.</summary>
    internal sealed record Timing(string Label, string Build, string Size, int Tiles, int Units, int AiUnits, int Turns, double FirstUs, double MedianUs, double MaxUs, double[] TurnUs) : ILabelledTiming;

    /// <summary>Whether a battle is saved and loaded again at the player's turn of this index: every turn in a Release build, the first and the fourth in a Debug one.</summary>
    private static bool ReloadsAt(int turn) =>
#if DEBUG
        // Each reload plays its turn a second time, and a Debug build plays an AI turn in seconds to minutes: two turns are checked there.
        turn is 0 or 3;
#else
        // The plan's "on each turn": the battle saves and reloads at every one of the player's turns.
        true;
#endif

    internal static readonly object Gate = new();

    /// <summary>A timing artifact's entry: one per label and build.</summary>
    internal interface ILabelledTiming
    {
        string Label { get; }

        string Build { get; }
    }

#if DEBUG
    /// <summary>The build that ran, for the timings.</summary>
    internal const string Build = "Debug";
#else
    /// <summary>The build that ran, for the timings.</summary>
    internal const string Build = "Release";
#endif

    /// <summary>Adds the timing to the artifact, replacing the entry of its label and build; the entries stay ordered by label then build.</summary>
    internal static void RecordTiming<T>(string path, T timing) where T : ILabelledTiming => Merge(path, static () => new List<T>(), items =>
    {
        items.RemoveAll(existing => existing.Label == timing.Label && existing.Build == timing.Build);
        items.Add(timing);
        return [.. items.OrderBy(static item => item.Label, StringComparer.Ordinal).ThenBy(static item => item.Build, StringComparer.Ordinal)];
    });

    /// <summary>Sets the outcome of the label in the artifact, which stays ordered by label.</summary>
    internal static void RecordOutcome<T>(string path, string label, T outcome) => Merge(path, static () => new Dictionary<string, T>(), items =>
    {
        items[label] = outcome;
        return items.OrderBy(static item => item.Key, StringComparer.Ordinal).ToDictionary();
    });

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions Compact = new() { IncludeFields = true };

    /// <summary>
    /// Ends up to <paramref name="turns"/> turns of the player. <paramref name="reload"/> writes the campaign as a save and loads it again (null skips the reload). A battle that has
    /// not the player's turn in progress is left as it is.
    /// </summary>
    internal static Outcome Play(string label, BattleUiContext context, CampaignState campaign, BattleState battle, int turns, Func<CampaignState, CampaignState>? reload, bool secondSlot)
    {
        var host = campaign.GetQuery<IBattleHostQueries>()!;
        var aiUnits = battle.Units.Count(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Ai);
        var microseconds = new List<double>();
        var (steps, shots, throws, melee, psi, panics, ignitions, deaths, reinforcements, screens, played) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        int bleeding = 0, recovered = 0;
        var reloadedAt = new List<int>();
        string? stopped = null, second = null;
        for (var turn = 0; turn < turns && Playing(battle); turn++)
        {
            var soldier = battle.Units.FirstOrDefault(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Player);
            if (soldier is null) break;
            var seenBefore = Seen(battle);
            var unconscious = battle.Units.Where(static unit => unit.Status == BattleUnitStatus.Unconscious).Select(static unit => unit.Id).ToHashSet();
            var number = battle.Turn;
            // The battle as a save and a load make it: the reload is of the player's turn, the one the host saves at. A saved battle holds what the reference saves (the tiles that are not void,
            // the units with their AI's state, the random generator's state) and nothing that a turn's play caches or leaves in a tile or a unit the save drops, so the live battle forgets those
            // first (ForgetWhatTheSaveDrops): then it and its reload play the turn alike.
            CampaignState? clone = null;
            BattleState? cloneBattle = null;
            IReadOnlyList<ICampaignEvent>? cloneEvents = null;
            string? cloneRefusal = null;
            if (reload is not null && ReloadsAt(turn))
            {
                Assert.Null(campaign.QuerySaveRefusal());
                ForgetWhatTheSaveDrops(battle);
                clone = reload(campaign);
                cloneBattle = BattleScenario.Battle(clone);
                Assert.Equal((BattleFaction.Player, battle.Turn, BattlePhase.InProgress), (cloneBattle.Side, cloneBattle.Turn, cloneBattle.Phase));
                cloneBattle.Validate(placement: false);
                BattleAcceptanceDriver.AssertSameSight(campaign, clone, cloneBattle, mayDiscoverMore: true, where: $"{label}, turn {turn} (battle turn {battle.Turn}): ");
                PrivateBattleGenerationTests.AssertOtherSidesSeeOnlyTheirOwn(clone, cloneBattle);
                reloadedAt.Add(turn);
                // The hostile side as a second player slot, on a load of its own (the turn it hands over and gives back needs no AI turn): the first turn of every battle.
                if (secondSlot && turn == 0)
                {
                    var fork = reload(campaign);
                    second = SecondSlot(BattleScenario.Battle(fork), fork);
                }
                // The reloaded battle plays the same turn first (its events and its state are compared below, with the live battle's).
                var cloneSoldier = cloneBattle.Units.First(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Player);
                var cloneResult = clone.Execute(new EndTurn(cloneSoldier.Id));
                // A turn the reload is refused is refused to the live battle as well (below), with the same code.
                cloneRefusal = cloneResult.Events.OfType<CampaignActionBlocked>().FirstOrDefault()?.Code;
                cloneEvents = cloneRefusal is null ? cloneResult.Events : null;
            }
            var model = new BattleSideModel(battle, BattleFaction.Player);
            var start = Stopwatch.GetTimestamp();
            var result = campaign.Execute(new EndTurn(soldier.Id));
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            if (result.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
            {
                // A refusal of the turn is a later branch's rule (a script the host lacks, the debriefing), never the rules' own.
                // A battle that faulted is the rules' own failure, never a later branch's.
                Assert.True(blocked.Code != "battle.faulted", label + ": " + (campaign.GetQuery<IBattleQuery>() as CampaignBattles)?.Runtime?.Fault);
                BattleAcceptanceDriver.RequireLaterBranch(blocked.Code);
                if (clone is not null) Assert.Equal(cloneRefusal, blocked.Code);
                stopped = blocked.Code;
                break;
            }
            if (clone is not null) Assert.Null(cloneRefusal);
            played++;
            microseconds.Add(Math.Round(elapsed, 1));
            if (cloneBattle is not null) AssertContinuesAlike(label, turn, battle, campaign, result.Events, cloneBattle, clone!, cloneEvents!);
            Assert.True(battle.PendingOutcome is not null || (battle.Side, battle.Turn) == (BattleFaction.Player, number + 1), $"{label}: the turn passed to {battle.Side} {battle.Turn}.");
            battle.Validate(placement: false);
            PrivateBattleGenerationTests.AssertOtherSidesSeeOnlyTheirOwn(campaign, battle);
            AssertFiltered(battle, host, result.Events, seenBefore);
            model.Apply(campaign, result.Events);
            model.AssertIsTheView($"{label}, turn index {turn}: ");
            // The client has a side's screen to show, or the battle's end.
            Assert.Contains(host.FilterEvents(result.Events, static () => BattleViewer.LocalPlayer), static raised => raised is NextTurnScreenPushed or BattleOutcomePending);
            foreach (var raised in result.Events)
                switch (raised)
                {
                    case UnitStepped { UnitId: var id } when Hostile(battle, id): steps++; break;
                    case UnitFired { UnitId: var id, Kind: BattleAimKind.Throw } when Hostile(battle, id): throws++; break;
                    case UnitFired { UnitId: var id } when Hostile(battle, id): shots++; break;
                    case UnitMeleeAttacked { UnitId: var id } when Hostile(battle, id): melee++; break;
                    case UnitPsiAttacked { UnitId: var id } when Hostile(battle, id): psi++; break;
                    case UnitPanicked: panics++; break;
                    case UnitIgnited: ignitions++; break;
                    case UnitDied: deaths++; break;
                    case ReinforcementsArrived: reinforcements++; break;
                    case NextTurnScreenPushed: screens++; break;
                }
            bleeding += battle.Units.Count(static unit => !unit.IsOut && unit.FatalWounds.Sum() > 0);
            recovered += battle.Units.Count(unit => unconscious.Contains(unit.Id) && unit.Status != BattleUnitStatus.Unconscious && !unit.IsOut);
            context.Model.Refresh();
        }
        // The AI's units act where the rules and their items say: with an AI side alive over several turns, some unit of it walked, shot, threw, struck or used psi.
        Assert.True(played < 2 || aiUnits == 0 || steps + shots + throws + melee + psi > 0, $"{label}: {aiUnits} AI units did nothing in {played} turns.");
        // A generated battle with a live alien and a soldier to end its turn hands the turn over and gets it back, or is refused for a later branch's reason.
        if (secondSlot && reload is not null && aiUnits > 0 && reloadedAt.Count > 0)
            Assert.True(second is "handed over and back" || second is not null && second.EndsWith("-unsupported", StringComparison.Ordinal), $"{label}: the second slot's turn ended as {second ?? "nothing"}.");
        // Why the turns stopped before the number asked: the outcome the end check made pending, or how the battle stood.
        string? tally = null;
        if (stopped is null && played < turns)
            tally = $"{(battle.PendingOutcome is null ? "no outcome pending" : "outcome pending")}, {battle.Side} side, {battle.Phase}, turn {battle.Turn}, " +
                $"{battle.Units.Count(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut)} soldiers and {battle.Units.Count(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut)} aliens alive, " +
                $"{battle.Units.Count(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Player)} under the player";
        var outcome = new Outcome(played, stopped, tally, aiUnits, steps, shots, throws, melee, psi, panics, ignitions, deaths, reinforcements, screens, bleeding, recovered, [.. reloadedAt], second);
        Record(label, outcome, battle, microseconds);
        return outcome;
    }

    private static bool Playing(BattleState battle) => battle.Side == BattleFaction.Player && battle.Phase == BattlePhase.InProgress && battle.PendingOutcome is null;

    private static bool Hostile(BattleState battle, int id) => battle.Units.FirstOrDefault(unit => unit.Id == id) is { Faction: BattleFaction.Hostile };

    /// <summary>
    /// What the reference's save leaves out, which a battle that has been played holds and its reload does not: a tile with no part, smoke or item (<c>Tile::isVoid</c>) is not saved, so
    /// the turn it was last explored and what of it was discovered are lost with it (the AI's <c>scoreVisibleTiles</c> reads the turn); the AI's tile sight and a unit's reachable tiles
    /// are caches (<c>_visibilityCache</c>, <c>getReachablePositions</c>) a load does not restore. With these forgotten the live battle and its reload end a turn in the same state, which
    /// <see cref="AssertContinuesAlike"/> checks; with them kept an alien on a map whose tiles above the ground are void walks elsewhere (TFTD <c>battlescape 2.sav</c>, found by the
    /// state difference between the live battle and its reload, then by playing both with this step in and out).
    /// </summary>
    internal static void ForgetWhatTheSaveDrops(BattleState battle)
    {
        var saved = battle.Capture().Tiles.Select(static tile => tile.Index).ToHashSet();
        for (var tile = 0; tile < battle.Map.TileCount; tile++)
        {
            if (saved.Contains(tile)) continue;
            foreach (var faction in new[] { BattleFaction.Player, BattleFaction.Hostile, BattleFaction.Neutral }) battle.Map.SetLastExplored(tile, faction, 0);
            foreach (var part in new[] { BattleTilePart.Floor, BattleTilePart.WestWall, BattleTilePart.NorthWall }) battle.Map.RestoreDiscovered(tile, part, false);
        }
        // The items on a tile lie in the order they arrived; a load adds them in the saved list's order, a corpse swapping places with the tile's first item (Tile::addItem).
        foreach (var tile in battle.Items.Where(static item => item.Tile is not null).Select(static item => item.Tile!.Value).Distinct().ToList())
        {
            var lying = battle.ItemsOnTile(tile).Select(static item => item.Id).ToHashSet();
            var order = new List<BattleItem>();
            foreach (var item in battle.Items.Where(item => lying.Contains(item.Id)))
            {
                order.Add(item);
                if (item.CorpseUnitId is not null && order.Count > 1) (order[0], order[^1]) = (order[^1], order[0]);
            }
            foreach (var item in order) item.ArrivalOrder = battle.NextArrival();
        }
        // The sun's shading under a roof that burned away is as the end of turn left it (it recomputes from the fire layer up, BattlescapeGame::endTurn), which a load recomputes from the
        // ambient layer (BattleLightingTests.ARoofThatBurnsAwayLeavesTheSunShadingUntilTheAmbientLayerIsRecomputed; Rosigma's battlescape 2.sav).
        // Only the ambient layer may differ, and only by the 2 a roof's shading takes (brighter after the relight); the fire, item and unit layers must already be what a load computes.
        var layers = Enum.GetValues<BattleLightLayer>();
        var live = new int[battle.Map.TileCount, layers.Length];
        for (var tile = 0; tile < battle.Map.TileCount; tile++)
            foreach (var layer in layers) live[tile, (int)layer] = battle.Map.Light(tile, layer);
        battle.Field.CalculateLighting(BattleLightLayer.Ambient, null, 0, true);
        for (var tile = 0; tile < battle.Map.TileCount; tile++)
            foreach (var layer in layers)
            {
                var difference = battle.Map.Light(tile, layer) - live[tile, (int)layer];
                Assert.True(layer == BattleLightLayer.Ambient ? difference is 0 or 2 : difference == 0,
                    $"The live battle's {layer} light of tile {tile} differs from a recomputation by {difference}.");
            }
        battle.Field.ResetVisibilityCache();
        foreach (var unit in battle.Units)
        {
            unit.ReachablePositions = new(BattlePositionOrder.Instance);
            unit.PositionOfUpdate = new(-1, -1, -1);
            unit.MaxTimeUnitsOfUpdate = false;
            unit.RanOutOfTimeUnits = false;
            // The AI module of a loaded unit is a new one, made from the saved AI and the unit's time units now (AIModule::AIModule, AIModule::load): what the classic AI remembered
            // from its last think is gone and _tuWhenChecking is the time units it has at the reload point. Only a unit not of the player's side that is neither dead nor ignored gets one
            // (SavedBattleGame::load, BattleState.RestoreUnits); any other loses the module it had, as the load leaves it none.
            if (unit.Faction == BattleFaction.Player || unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe) unit.Ai = null;
            else if (unit.Ai is { } ai)
            {
                unit.Ai = new BattleAiState(unit.OriginalFaction, unit.TimeUnits, ai.FromNode)
                {
                    ToNode = ai.ToNode,
                    Mode = ai.Mode,
                    WeaponPickedUp = ai.WeaponPickedUp,
                    TargetFaction = ai.TargetFaction,
                };
                unit.Ai.WasHitBy.AddRange(ai.WasHitBy);
            }
        }
    }

    /// <summary>
    /// The reloaded battle played the turn the live one did: the same events in the same order, the same state of every unit and the same state of the random generator (so the same
    /// draws), and it is as valid.
    /// </summary>
    private static void AssertContinuesAlike(string label, int turn, BattleState live, CampaignState liveCampaign, IReadOnlyList<ICampaignEvent> liveEvents, BattleState reloaded, CampaignState reloadedCampaign,
        IReadOnlyList<ICampaignEvent> reloadedEvents)
    {
        Assert.Equal((live.Side, live.Turn, live.PendingOutcome is null), (reloaded.Side, reloaded.Turn, reloaded.PendingOutcome is null));
        reloaded.Validate(placement: false);
        // What a side sees changed is left out: a load works the light and the sight out anew, where the live battle's may be older (the sun under a roof that burned away), so the
        // same turn changes other tiles, and with them the items and units a side comes to know (their values are compared as state below). Each is compared with its own battle's view (BattleSideModel).
        liveEvents = [.. liveEvents.Where(static raised => raised is not (BattleSightChanged or BattleDarkTerrainChanged or BattleScriptValuesChanged or BattleItemsChanged or BattleUnitsChanged))];
        reloadedEvents = [.. reloadedEvents.Where(static raised => raised is not (BattleSightChanged or BattleDarkTerrainChanged or BattleScriptValuesChanged or BattleItemsChanged or BattleUnitsChanged))];
        for (var index = 0; index < Math.Min(liveEvents.Count, reloadedEvents.Count); index++)
            Assert.True(Describe(liveEvents[index]) == Describe(reloadedEvents[index]),
                $"{label}, turn index {turn}: the reload's event {index} is {Describe(reloadedEvents[index])}, the live battle's {Describe(liveEvents[index])}.");
        Assert.Equal(liveEvents.Count, reloadedEvents.Count);
        Assert.Equal(live.Units.Count, reloaded.Units.Count);
        foreach (var unit in live.Units)
        {
            var other = reloaded.Units.Single(candidate => candidate.Id == unit.Id);
            Assert.True((unit.Position, unit.Health, unit.Status, unit.Direction, unit.TimeUnits, unit.Faction) == (other.Position, other.Health, other.Status, other.Direction, other.TimeUnits, other.Faction),
                $"{label}, turn index {turn}: unit {unit.Id} ends at {other.Position} with {other.Health} health after a reload, at {unit.Position} with {unit.Health} without.");
            Assert.True((unit.Energy, unit.Morale, unit.StunLevel, unit.Fire, unit.Kneeled, unit.FatalWounds.Sum()) == (other.Energy, other.Morale, other.StunLevel, other.Fire, other.Kneeled, other.FatalWounds.Sum()),
                $"{label}, turn index {turn}: unit {unit.Id} ends with another energy, morale, stun, fire, kneel or wounds after a reload.");
        }
        // The items (where each is, in whose hands, how it is loaded and primed) and the tiles' fire and smoke.
        Assert.Equal(Items(live), Items(reloaded));
        Assert.Equal(live.Map.TileCount, reloaded.Map.TileCount);
        for (var tile = 0; tile < live.Map.TileCount; tile++)
            Assert.True((live.Map.Fire(tile), live.Map.Smoke(tile)) == (reloaded.Map.Fire(tile), reloaded.Map.Smoke(tile)), $"{label}, turn index {turn}: tile {tile} burns or smokes otherwise after a reload.");
        Assert.Equal(liveCampaign.Capture().RandomState, reloadedCampaign.Capture().RandomState);
    }

    /// <summary>An event as its data (the record's own text prints a list member as its type's name, so two events with different contents would read alike).</summary>
    private static string Describe(ICampaignEvent raised) => raised.GetType().Name + JsonSerializer.Serialize(raised, raised.GetType(), Compact);

    private static List<(int Id, string Type, string Slot, int SlotX, int SlotY, int Ammo, string AmmoSlots, int Fuse, bool FuseEnabled, int? Owner, BattlePosition? Tile)> Items(
        BattleState battle) =>
        // (A save keeps the position of an item in a grid section only, as BattleItem::save does: a hand's or the ground's is arranged again.)
        [.. battle.Items.OrderBy(static item => item.Id).Select(item => (item.Id, item.ItemType, item.Slot, battle.SlotIsGrid(item.Slot) ? item.SlotX : 0,
            battle.SlotIsGrid(item.Slot) ? item.SlotY : 0, item.AmmoQuantity, string.Join(',', item.AmmoSlots), item.FuseTimer, item.FuseEnabled, item.OwnerUnitId, item.Tile))];

    /// <summary>The units each side's overview shows it: what a filtered event may name.</summary>
    private static Dictionary<BattleFaction, HashSet<int>> Seen(BattleState battle) =>
        Enum.GetValues<BattleFaction>().ToDictionary(static faction => faction, faction => battle.Overview(new BattleViewer(faction)).Units.Select(static unit => unit.Id).ToHashSet());

    /// <summary>
    /// A viewer's filtered events name only units of its own side or ones its side saw when the event was raised (the stamp the sink gave the raw event: its sight then, which is also
    /// checked to be a unit the side saw before the turn or after it, or has a tile for); an event only a unit's own side hears is never given to another side, and an event with a rule and
    /// no stamp is never shown.
    /// </summary>
    private static void AssertFiltered(BattleState battle, IBattleHostQueries host, IReadOnlyList<ICampaignEvent> raw, Dictionary<BattleFaction, HashSet<int>> before)
    {
        var after = Seen(battle);
        foreach (var faction in new[] { BattleFaction.Player, BattleFaction.Hostile })
        {
            Assert.True(host.FilterEvents(raw, () => new BattleViewer(faction)).Count <= raw.Count);
            foreach (var original in raw)
            {
                if (BattleEventAudience.Named(original) is not { } named) continue;
                // Each raw event on its own, so the shown form is matched with the stamp of the event it came from.
                var shown = host.FilterEvents([original], () => new BattleViewer(faction));
                if (shown.Count == 0) continue;
                var stamp = battle.Events.StampOf(original);
                Assert.True(stamp is not null, $"{faction} is shown {original.GetType().Name}, which the sink never stamped.");
                if (shown[0] is BattleSoundHeard heard)
                {
                    AssertOnlyHeard(original, heard, stamp!, faction);
                    continue;
                }
                var shownIds = BattleEventAudience.Named(shown[0])!.Value.Ids.Where(static id => id >= 0).ToHashSet();
                foreach (var id in named.Ids.Where(static id => id >= 0))
                {
                    var unit = battle.Units.FirstOrDefault(candidate => candidate.Id == id);
                    if (unit is null) continue;
                    var own = unit.Faction == faction || unit.OriginalFaction == faction;
                    // A mentioned unit the viewer did not see is blanked, so only the ids that are left are checked.
                    if (!shownIds.Contains(id)) continue;
                    if (named.Own) Assert.True(own, $"{faction} hears {original.GetType().Name} about {id}, which only its owner hears.");
                    else
                    {
                        Assert.True(own || stamp!.Sees(id, faction), $"{faction} is told {original.GetType().Name} about unit {id}, which it did not see when it happened.");
                        // A unit seen when the event happened that left the battle (killed, knocked out), was converted into another or walked on from then may be out of sight after it.
                        // (Only what happened at the event or after it counts: a step before it is in the stamp's sight.)
                        var at = raw.Select((candidate, position) => (candidate, position)).First(entry => ReferenceEquals(entry.candidate, original)).position;
                        var wentOut = unit.IsOut || raw.Skip(at).Any(candidate => candidate is UnitConverted converted && (converted.UnitId == id || converted.NewUnitId == id)
                            || candidate is UnitStepped { UnitId: var stepped } && stepped == id);
                        Assert.True(own || wentOut || before[faction].Contains(id) || after[faction].Contains(id) || unit.IsSpottedBy(faction) || unit.TileLastSpottedBy[(int)faction] >= 0,
                            $"{faction} saw unit {id} at {original.GetType().Name}, but never has it in its overviews or a tile for it.");
                    }
                }
            }
        }
    }

    /// <summary>An event is reduced to its own sounds and its time, and only for a viewer whose side saw neither the units it is about nor the tile of its impact.</summary>
    private static void AssertOnlyHeard(ICampaignEvent original, BattleSoundHeard heard, BattleEventStamp stamp, BattleFaction faction)
    {
        var (about, impact, first, then, time) = original switch
        {
            UnitCollapsed fallen => (new[] { fallen.UnitId }, false, fallen.Sound, (BattleSound?)null, fallen.Time),
            UnitWalkOpenedDoor opened => ([opened.UnitId], false, opened.Sound, null, default),
            UnitTurned turned => ([turned.UnitId], false, turned.Sound, null, default),
            MedikitUsed used => ([used.UnitId], false, used.Sound, null, default),
            UnitCried cried => ([cried.UnitId], false, cried.Sound, null, default),
            // (A seen attacker's own part was told when it fired.)
            AttackLanded landed => ([], true, landed.Sound, null, BattleUnseenTime.Of(landed.Look)),
            UnitMeleeAttacked melee => ([melee.UnitId, melee.TargetUnitId], true, melee.Sound, melee.HitSound, BattleUnseenTime.Of(melee.Look)),
            UnitPsiAttacked psi => ([psi.UnitId, psi.TargetUnitId], psi.Look is not null, psi.Sound, null, psi.Voxel is null ? default : BattleUnseenTime.Of(psi.Look)),
            _ => throw new InvalidOperationException($"{original.GetType().Name} is reduced to a sound."),
        };
        // In a turn of the AI's it has no place, but where a seen unit's attack landed.
        var placed = original is AttackLanded { UnitId: >= 0 and var attacker } && stamp.Sees(attacker, faction);
        BattleSound? From(BattleSound? sound) => sound is { } played && stamp.AiPlays && !placed ? played with { Across = null } : sound;
        Assert.Equal(new BattleSoundHeard(From(first), From(then)) { Time = time }, heard);
        Assert.True(!about.Any(id => stamp.Sees(id, faction)) && !(impact && stamp.KnowsPath(0, faction)), $"{faction} only hears a {original.GetType().Name} that it saw.");
    }

    /// <summary>
    /// The hostile units go to a second player slot: the player's end turn hands the turn to it (nothing thinks, nothing moves), and that slot's end turn gives it back, to the player's
    /// next turn or the pending outcome. Null when no live hostile unit is left or the battle is over; a later branch's refusal code when the turn is refused.
    /// </summary>
    private static string? SecondSlot(BattleState battle, CampaignState campaign)
    {
        if (!Playing(battle)) return null;
        var aliens = battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut).ToList();
        var soldier = battle.Units.FirstOrDefault(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Controller.Kind == BattleControllerKind.Player);
        if (aliens.Count == 0 || soldier is null) return null;
        foreach (var alien in aliens) alien.Controller = BattleController.Human(1);
        var at = aliens.ToDictionary(static unit => unit.Id, static unit => unit.Position);
        var turn = battle.Turn;
        BattleSideModel[] models = [new(battle, BattleFaction.Player), new(battle, BattleFaction.Hostile)];
        void Follow(CampaignCommandResult result)
        {
            foreach (var model in models)
            {
                model.Apply(campaign, result.Events);
                model.AssertIsTheView("Second slot: ");
            }
        }
        var first = campaign.Execute(new EndTurn(soldier.Id));
        if (first.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
        {
            BattleAcceptanceDriver.RequireLaterBranch(blocked.Code);
            return blocked.Code;
        }
        Follow(first);
        Assert.Null(battle.PendingOutcome);
        Assert.Equal((BattleFaction.Hostile, turn), (battle.Side, battle.Turn));
        Assert.All(aliens.Where(static unit => !unit.IsOut), unit => Assert.Equal(at[unit.Id], unit.Position));
        Assert.DoesNotContain(first.Events, static raised => raised is UnitStepped or UnitFired);
        battle.Validate(placement: false);
        var second = campaign.Execute(new EndTurn(aliens.First(static unit => !unit.IsOut).Id));
        if (second.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } refused)
        {
            BattleAcceptanceDriver.RequireLaterBranch(refused.Code);
            return refused.Code;
        }
        Follow(second);
        Assert.True(battle.PendingOutcome is not null || (battle.Side, battle.Turn) == (BattleFaction.Player, turn + 1), $"The second slot's end turn passed to {battle.Side} {battle.Turn}.");
        return battle.PendingOutcome is null ? "handed over and back" : "handed over, outcome";
    }

    /// <summary>
    /// Adds the battle to the two artifacts (one entry per label, and per build for the timings), so that a run of one test class or one build keeps what the others wrote.
    /// </summary>
    private static void Record(string label, Outcome outcome, BattleState battle, List<double> microseconds)
    {
        var ordered = microseconds.Order().ToArray();
        var timing = new Timing(label, Build, $"{battle.Width}x{battle.Length}x{battle.Height}", battle.Width * battle.Length * battle.Height, battle.Units.Count, outcome.AiUnits, outcome.Turns,
            microseconds.Count == 0 ? 0 : microseconds[0], ordered.Length == 0 ? 0 : ordered[ordered.Length / 2], ordered.Length == 0 ? 0 : ordered[^1], [.. microseconds]);
        lock (Gate)
        {
            Directory.CreateDirectory(TestFixtures.RepositoryPath("artifacts"));
            RecordOutcome(TestFixtures.RepositoryPath("artifacts", "private-battle-acceptance-turns.json"), label, outcome);
            RecordTiming(TestFixtures.RepositoryPath("artifacts", "private-battle-acceptance-turn-timings.json"), timing);
        }
    }

    /// <summary>Reads the artifact at <paramref name="path"/> (an unreadable or missing one starts empty), changes it with <paramref name="change"/> and writes the result back.</summary>
    internal static void Merge<T>(string path, Func<T> empty, Func<T, T> change)
    {
        // The suite runs as several processes beside each other that share the artifacts, so the read-change-write is held by a mutex named for the file.
        using var mutex = new Mutex(false, "oxce-artifact-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())))[..16]);
        mutex.WaitOne();
        try
        {
            T held;
            try { held = File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? empty() : empty(); }
            catch (JsonException) { held = empty(); }
            File.WriteAllText(path, JsonSerializer.Serialize(change(held), Indented));
        }
        finally { mutex.ReleaseMutex(); }
    }
}
