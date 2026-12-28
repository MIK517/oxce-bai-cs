using System.Text.Json;
using Oxce.Core.Options;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Savegames.Oxce;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 8 S19a: the port's side of the reference battle oracle. <see cref="Build"/> writes the battle record that
/// <c>fixtures/reference-probes/battle/battle_oracle_probe.cpp</c> (<c>battleRecord</c>) writes from the reference's battle, field for field, from the port's battle as it loaded:
/// the turn, the side and the selection, every unit with its rule, factions, status, position, direction, time units, energy, health, stun, morale, kneeling, its five armor sides and
/// the units it sees, every item with its rule, owner, slot and ground tile, and the player's discovered tile parts (floor 1, west wall 2, north wall 4).
/// <see cref="UserOptionsOf"/> gives the port the options the scenario names, as the harness gives them to the reference's <c>options.cfg</c>.
/// </summary>
internal static class BattleOracleRecord
{
    /// <summary>The lines of a scenario file (<c>tools/capture-battle-oracle-reference.ps1</c>): <c>master</c>, <c>mod</c>, <c>save</c>, <c>option</c> and <c>override</c> with their text.</summary>
    internal sealed record Scenario(string Master, IReadOnlyList<string> Mods, string Save, IReadOnlyList<string> Options, IReadOnlyList<string> Overrides, IReadOnlyList<string> Steps, string? Outcome = null)
    {
        internal static Scenario Parse(string text)
        {
            string master = "", save = "", outcome = "";
            List<string> mods = [], options = [], overrides = [], steps = [];
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var space = line.IndexOf(' ', StringComparison.Ordinal);
                var (word, rest) = (line[..space], line[(space + 1)..].TrimEnd('\r'));
                switch (word)
                {
                    case "master": master = rest; break;
                    case "mod": mods.Add(rest); break;
                    case "save": save = rest; break;
                    case "option": options.Add(rest); break;
                    case "override": overrides.Add(rest); break;
                    case "step": steps.Add(rest); break;
                    case "outcome": outcome = rest; break;
                    default: throw new InvalidDataException($"Unknown scenario word '{word}'.");
                }
            }
            return new(master, mods, save, options, overrides, steps, outcome.Length == 0 ? null : outcome);
        }
    }

    /// <summary>
    /// The user options both sides play with: the <c>options.cfg</c> the harness writes (the scenario's options, then its overrides), read as the port reads its file, with the loaded
    /// mods' recommended and fixed options applied as <c>Mod::loadAll</c> does after the reference reads the file.
    /// </summary>
    internal static UserOptions UserOptionsOf(Scenario scenario, RuntimeContent content)
    {
        var text = "options:\n" + string.Concat(scenario.Options.Concat(scenario.Overrides).Select(static line => "  " + line + "\n"));
        var campaign = content.RuntimeRules.Campaign;
        return ModUserOptions.Apply(new InMemoryUserOptionsStore(UserOptionsFile.Parse(text)), campaign.RecommendedUserOptions, campaign.FixedUserOptions);
    }

    /// <summary>
    /// The port's side of the harness's <c>legalRecord</c> (S19b): for each unit of the player's faction in play, by ID, the buttons of the selected unit's panel (<c>walk</c>, <c>kneel</c>,
    /// <c>up</c>, <c>down</c> from <see cref="BattleState.LegalActions"/>), the reachable tiles as <c>[tile index, time units, energy]</c> by index (<see cref="BattleState.ReachableOf"/>, the nodes
    /// <c>QueryReachable</c> lists before the viewer's knowledge is applied), the paths the preview shows (<see cref="BattleState.PathPreview"/>, the preview <c>QueryPath</c> gives) to the farthest,
    /// the middle and the nearest other tile of the unit's reach by cost then index and to the first hostile unit's tile, as the directions and the time units and energy left after each step, the
    /// action menu of each hand (<c>QueryAimMenu</c>: <c>[action, time units, accuracy]</c>), its <c>cursor</c> (<c>classic</c>, or <c>realistic</c> under <c>battleRealisticAccuracy</c>) and its
    /// <c>aims</c> (S19b2 and S19b3, <see cref="BattleState.AimAt"/>: <c>[action, tile index, number]</c> for each throw, auto, snap and aimed line at the first hostile unit's tile, the
    /// first visible one's, the middle and the farthest tile of the reach and the farthest map corner on the unit's level) and the skill menu (<c>QuerySkillMenu</c>: <c>[skill, action or -1, weapon or -1, accuracy shown,
    /// accuracy, time units, mana]</c>). The units go by ID rather than in the reference's selection order: the reference's order is the list's, the port's the same, and the IDs make the record
    /// independent of either.
    /// </summary>
    internal static byte[] BuildLegal(BattleState battle)
    {
        var viewer = BattleViewer.LocalPlayer;
        var hostile = battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id).FirstOrDefault();
        var seen = battle.Units.Where(unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut && unit.Position is not null && unit.IsVisibleToPlayer(battle.RequiredRules)).OrderBy(static unit => unit.Id).FirstOrDefault();
        var legal = new List<object>();
        foreach (var unit in battle.Units.Where(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id))
        {
            var actions = (battle.LegalActions(viewer, unit.Id) ?? throw new InvalidOperationException($"The legal actions of unit {unit.Id} are not the viewer's: the record is of the local player's turn.")).Actions;
            var nodes = battle.ReachableOf(unit)?.Nodes.Select(node => (Index: battle.Map.TileIndex(node.Position), Time: (int)node.Cost.Time, Energy: (int)node.Cost.Energy)).OrderBy(static node => node.Index).ToArray() ?? [];
            var byCost = nodes.OrderBy(static node => node.Time).ThenBy(static node => node.Energy).ThenBy(static node => node.Index).ToArray();
            var targets = new List<BattlePosition>();
            if (byCost.Length > 1)
            {
                targets.Add(battle.Map.PositionOf(byCost[^1].Index));
                targets.Add(battle.Map.PositionOf(byCost[byCost.Length / 2].Index));
                targets.Add(battle.Map.PositionOf(byCost[1].Index));
            }
            if (nodes.Length > 0 && hostile is not null) targets.Add(hostile.RequiredPosition);
            var paths = targets.Select(target =>
            {
                var view = battle.PathPreview(unit, target, BattleMoveType.Normal);
                return new
                {
                    target = new[] { target.X, target.Y, target.Z },
                    directions = view.Steps.Select(static step => step.Direction).ToArray(),
                    left = view.Steps.Select(static step => new[] { step.TimeUnitsLeft, step.EnergyLeft }).ToArray(),
                    markers = view.Steps.Select(static step => (int)step.Marker).ToArray(),
                };
            });
            // The aims (S19b2): the first hostile unit's tile, the first visible hostile unit's, the middle and the farthest tile of the reach and the map corner farthest from the unit on its
            // level (the first of (0,0), (x,0), (0,y), (x,y) at a tie), for each aimed line of each hand's menu, under the classic cursor or (S19b3) the realistic one the options select.
            var aimTargets = new List<BattlePosition>();
            if (hostile is not null) aimTargets.Add(hostile.RequiredPosition);
            if (seen is not null) aimTargets.Add(seen.RequiredPosition);
            if (byCost.Length > 1)
            {
                aimTargets.Add(battle.Map.PositionOf(byCost[byCost.Length / 2].Index));
                aimTargets.Add(battle.Map.PositionOf(byCost[^1].Index));
            }
            var from = unit.RequiredPosition;
            var corners = new[] { new BattlePosition(0, 0, from.Z), new BattlePosition(battle.Map.Width - 1, 0, from.Z), new BattlePosition(0, battle.Map.Length - 1, from.Z), new BattlePosition(battle.Map.Width - 1, battle.Map.Length - 1, from.Z) };
            var farthest = corners[0];
            foreach (var corner in corners.Skip(1)) if (BattleSight.DistanceSquared(unit, corner) > BattleSight.DistanceSquared(unit, farthest)) farthest = corner;
            aimTargets.Add(farthest);
            var realistic = battle.Options.RealisticAccuracy;
            var hands = new[] { (Name: "right", Item: battle.Inventory.HandItem(unit, right: true)), (Name: "left", Item: battle.Inventory.HandItem(unit, right: false)) }
                .Where(static hand => hand.Item is not null)
                .Select(hand => new
                {
                    hand = hand.Name,
                    item = hand.Item!.Id,
                    menu = (battle.AimMenu(battle.ResearchGate, viewer, unit.Id, hand.Item.Id) ?? throw new InvalidOperationException($"The aim menu of unit {unit.Id} is not the viewer's: the record is of the local player's turn.")).Items.Select(static line => new[] { (int)BattleState.AimType(line.Kind), line.TimeUnits, line.Accuracy }).ToArray(),
                    cursor = realistic ? "realistic" : "classic",
                    aims = AimsOf(battle, viewer, unit, hand.Item, aimTargets),
                });
            var skills = (battle.SkillMenu(viewer, unit.Id)?.Items ?? []).Select(static line => new object[]
            {
                line.SkillId, line.Kind is { } kind ? (int)BattleState.AimType(kind) : -1, line.ItemId, line.HasAccuracy, line.Accuracy, line.TimeUnits, line.Mana,
            });
            legal.Add(new
            {
                unit = unit.Id,
                walk = actions.Contains(BattleActionKind.Walk),
                kneel = actions.Contains(BattleActionKind.Kneel),
                up = actions.Contains(BattleActionKind.MoveUp),
                down = actions.Contains(BattleActionKind.MoveDown),
                reachable = nodes.Select(static node => new[] { node.Index, node.Time, node.Energy }),
                paths,
                hands,
                skills,
            });
        }
        return JsonSerializer.SerializeToUtf8Bytes(legal);
    }

    /// <summary>The cursor's number (<see cref="BattleAimView.HitChance"/>, the accuracy itself without <c>useChanceToHit</c>) of each shot and throw line of the weapon's menu at each target: <c>[action, tile index, number]</c>.</summary>
    private static int[][] AimsOf(BattleState battle, BattleViewer viewer, BattleUnit unit, BattleItem weapon, List<BattlePosition> targets)
    {
        var kinds = battle.AimMenu(battle.ResearchGate, viewer, unit.Id, weapon.Id)!.Items.Select(static line => line.Kind)
            .Where(static kind => kind is BattleAimKind.Throw or BattleAimKind.AutoShot or BattleAimKind.SnapShot or BattleAimKind.AimedShot);
        return [.. kinds.SelectMany(kind => targets.Select(target => new[] { (int)BattleState.AimType(kind), battle.Map.TileIndex(target), battle.AimAt(battle.ResearchGate, unit, weapon, kind, target, false).HitChance }))];
    }

    /// <summary>
    /// The port's side of the harness's <c>transitionsRecord</c> (S19c): the scenario's steps run as commands of the host on the loaded campaign, each choosing its unit and target by the harness's rule
    /// (<c>prime</c>: the first unit whose hand (right, then left) has a menu that offers the priming, for two turns, a fixed fuse being the item's default; <c>reserve</c> and <c>kneelreserve</c>: the first unit, the aimed shot reserve and the kneel reserve's toggle, which come after <c>updown</c> as a reserve refuses a move down the unit cannot pay with it; <c>door</c>: the first unit, in ID order, with a reachable tile by cost whose path starts on or enters a tile with a closed door part, walked to that tile (the record's <c>doors</c> counts the closed door parts of the map); <c>kneel</c>: the first unit of the player's faction in play by ID that can kneel; <c>turn</c>: the first unit, towards the first hostile unit; <c>walk</c>: the first unit that can walk
    /// with more than one reachable tile, to the middle tile of its reach by cost; <c>updown</c>: the first unit whose up button is enabled, else its down button; <c>endturn</c>: the first unit), and
    /// the battle record after each (<see cref="Build"/>): <c>[{step, unit, target, reserve, item, fuse, doors, save, battle}]</c> (the ended step has none of the three), <c>unit</c> -1 when no unit can do the step. The unit is selected first (the harness
    /// selects it), as a client's click would.
    /// </summary>
    internal static byte[] BuildTransitions(CampaignState campaign, IReadOnlyList<string> steps, OxceSaveDocument? source = null)
    {
        var viewer = BattleViewer.LocalPlayer;
        var records = new List<object>();
        foreach (var step in steps)
        {
            var battle = BattleScenario.Battle(campaign);
            var players = battle.Units.Where(static unit => unit.Faction == BattleFaction.Player && !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id).ToArray();
            var hostile = battle.Units.Where(static unit => unit.Faction == BattleFaction.Hostile && !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id).FirstOrDefault();
            BattleUnit? actor = null;
            var target = new BattlePosition(-1, -1, -1);
            var up = false;
            BattleItem? primed = null;
            foreach (var unit in players)
            {
                var actions = battle.LegalActions(viewer, unit.Id)!.Actions;
                if (step == "kneel") { if (actions.Contains(BattleActionKind.Kneel)) { actor = unit; break; } }
                else if (step == "turn") { if (hostile is not null) { actor = unit; target = hostile.RequiredPosition; } break; }
                else if (step == "walk")
                {
                    if (!actions.Contains(BattleActionKind.Walk)) continue;
                    var byCost = (battle.ReachableOf(unit)?.Nodes ?? []).Select(node => (Index: battle.Map.TileIndex(node.Position), Time: (int)node.Cost.Time, Energy: (int)node.Cost.Energy))
                        .OrderBy(static node => node.Time).ThenBy(static node => node.Energy).ThenBy(static node => node.Index).ToArray();
                    if (byCost.Length < 2) continue;
                    target = battle.Map.PositionOf(byCost[byCost.Length / 2].Index);
                    actor = unit;
                    break;
                }
                else if (step == "door")
                {
                    // The first reachable tile by cost whose path starts on or enters a tile with a closed door part (the harness's rule).
                    if (!actions.Contains(BattleActionKind.Walk)) continue;
                    var byCost = (battle.ReachableOf(unit)?.Nodes ?? []).Select(node => (Index: battle.Map.TileIndex(node.Position), Time: (int)node.Cost.Time, Energy: (int)node.Cost.Energy))
                        .OrderBy(static node => node.Time).ThenBy(static node => node.Energy).ThenBy(static node => node.Index).ToArray();
                    foreach (var node in byCost)
                    {
                        var candidate = battle.Map.PositionOf(node.Index);
                        if (candidate == unit.RequiredPosition) continue;
                        var view = battle.PathPreview(unit, candidate, BattleMoveType.Normal);
                        if (view.Steps.Count == 0) continue;
                        if (HasClosedDoor(battle, unit.RequiredPosition) || view.Steps.Any(step => HasClosedDoor(battle, step.Position))) { target = candidate; actor = unit; break; }
                    }
                    if (actor is not null) break;
                }
                else if (step == "updown")
                {
                    if (actions.Contains(BattleActionKind.MoveUp)) { actor = unit; up = true; break; }
                    if (actions.Contains(BattleActionKind.MoveDown)) { actor = unit; break; }
                }
                else if (step is "reserve" or "kneelreserve") { actor = unit; break; }
                else if (step == "prime")
                {
                    // The first hand (right, then left) of the first unit whose action menu offers the priming.
                    foreach (var held in new[] { battle.Inventory.HandItem(unit, right: true), battle.Inventory.HandItem(unit, right: false) })
                        if (held is not null && battle.AimMenu(battle.ResearchGate, viewer, unit.Id, held.Id)!.Items.Any(static line => line.Kind == BattleAimKind.Prime)) { primed = held; break; }
                    if (primed is not null) { actor = unit; break; }
                }
                else if (step == "endturn") { actor = unit; break; }
                else throw new InvalidOperationException($"Unknown step '{step}'.");
            }
            if (actor is not null)
            {
                Assert.Empty(campaign.Execute(new SelectUnit(actor.Id)).Events.OfType<CampaignActionBlocked>().Select(static blocked => blocked.Code));
                IBattleCommand command = step switch
                {
                    "kneel" => new KneelUnit(actor.Id),
                    "turn" => new TurnUnit(actor.Id, target),
                    "walk" or "door" => new WalkUnit(actor.Id, target),
                    "updown" => new MoveUnitUpDown(actor.Id, up),
                    "reserve" => new SetTimeUnitReserve(actor.Id, BattleReserveKind.AimedShot),
                    "kneelreserve" => new ToggleKneelReserve(actor.Id),
                    // A settable fuse is the two turns the harness's step chooses; the command ignores the turns of any other fuse and primes for the item's default.
                    "prime" => new PrimeItem(actor.Id, primed!.Id, 2),
                    _ => new EndTurn(actor.Id),
                };
                // A refusal changes nothing, as a reference command that cannot be paid does not: the record after it is the record before.
                var refused = campaign.Execute(command).Events.OfType<CampaignActionBlocked>().FirstOrDefault();
                // A refusal of an unported feature is a failure that names its code, not a record that differs.
                if (refused is not null && (refused.Code is "battle.faulted" || refused.Code.EndsWith("-unsupported", StringComparison.Ordinal))) throw new InvalidOperationException($"{step} was refused: {refused.Code}.");
            }
            var after = BattleScenario.Battle(campaign);
            // A step that ended the battle (the end of the turn that wins or loses it) records "ended" and nothing else: the outcome is S19d's.
            if (after.PendingOutcome is not null || after.Phase != BattlePhase.InProgress)
            {
                records.Add(new { step, unit = actor?.Id ?? -1, target = new[] { target.X, target.Y, target.Z }, ended = true });
                break;
            }
            // What the step set: the saved reserve and kneel reserve, and the fuse of the item the step primed (-1 for none, or an item the step could not prime).
            records.Add(new
            {
                step,
                unit = actor?.Id ?? -1,
                target = new[] { target.X, target.Y, target.Z },
                reserve = new[] { after.TimeUnitsReserved, after.KneelReserved ? 1 : 0 },
                item = primed?.Id ?? -1,
                fuse = primed is null ? -1 : after.Items.First(item => item.Id == primed.Id).FuseTimer,
                doors = ClosedDoors(after),
                battle = JsonDocument.Parse(Build(after)).RootElement.Clone(),
                save = source is null ? null : OxceSaveAdapter.EmitLoadedCampaign(campaign.Capture(), source),
            });
        }
        return JsonSerializer.SerializeToUtf8Bytes(records);
    }

    /// <summary>
    /// The port's side of the harness's <c>fovRecord</c> (S19c): every unit in play by ID gets a full <c>CalculateFov</c> and its visible tile indexes are listed ascending, <c>[{unit, tiles}]</c>.
    /// A save's discovered tiles hold whatever the game saw, so a difference between the two lines of sight only shows once a unit's view is recalculated.
    /// </summary>
    internal static byte[] BuildFov(BattleState battle)
    {
        // The visibility blockage cache the lines of sight are tested against (block bits, big wall bits, height by tile), as the load's lighting left it.
        var cache = Enumerable.Range(0, battle.Map.TileCount).Select(tile => { var entry = battle.Map.LightCache(tile); return new[] { (long)entry.BlockDirections, entry.BigWalls, entry.Height }; }).ToArray();
        var occupied = battle.Units.Where(static unit => !unit.IsOut && unit.Position is not null)
            .SelectMany(unit => Enumerable.Range(0, unit.ArmorSize * unit.ArmorSize).Select(offset => battle.Map.TileIndex(unit.RequiredPosition with { X = unit.RequiredPosition.X + offset % unit.ArmorSize, Y = unit.RequiredPosition.Y + offset / unit.ArmorSize }))).ToHashSet();
        var records = new List<object>();
        foreach (var unit in battle.Units.Where(static unit => !unit.IsOut && unit.Position is not null).OrderBy(static unit => unit.Id))
        {
            battle.Sight().CalculateFov(unit);
            var tiles = unit.VisibleTiles.Order().ToArray();
            // The same view from the quarter, the middle and the three quarters of the unit's reach by cost, at its own facing (the harness's rule).
            var from = new List<object>();
            if (unit.Faction == BattleFaction.Player && battle.ArmorOf(unit).AllowsMoving)
            {
                var byCost = (battle.ReachableOf(unit)?.Nodes ?? []).Select(node => (Index: battle.Map.TileIndex(node.Position), Time: (int)node.Cost.Time, Energy: (int)node.Cost.Energy))
                    .OrderBy(static node => node.Time).ThenBy(static node => node.Energy).ThenBy(static node => node.Index).ToArray();
                var origin = unit.Position;
                if (byCost.Length >= 4)
                    for (var quarter = 1; quarter <= 3; quarter++)
                    {
                        var index = byCost[byCost.Length * quarter / 4].Index;
                        unit.Position = battle.Map.PositionOf(index);
                        battle.Sight().CalculateFov(unit, doUnitRecalc: false);
                        from.Add(new { tile = index, tiles = unit.VisibleTiles.Where(tile => !occupied.Contains(tile)).Order().ToArray() });
                    }
                unit.Position = origin;
                battle.Sight().CalculateFov(unit);
            }
            records.Add(new { unit = unit.Id, tiles, from });
        }
        return JsonSerializer.SerializeToUtf8Bytes(new { cache, units = records });
    }

    /// <summary>The harness's <c>hasClosedDoor</c>: a tile with a swinging door part or a UFO door part whose frame is not set.</summary>
    private static bool HasClosedDoor(BattleState battle, BattlePosition position) => ClosedDoorParts(battle, battle.Map.TileIndex(position)) > 0;

    private static int ClosedDoorParts(BattleState battle, int tile) =>
        Enumerable.Range(0, 4).Count(part => battle.Map.IsDoor(tile, (BattleTilePart)part) || battle.Map.MapData(tile, (BattleTilePart)part) is { IsUfoDoor: true } && !battle.Map.IsUfoDoorOpen(tile, (BattleTilePart)part));

    /// <summary>The harness's <c>closedDoors</c>: the closed door parts of the whole map.</summary>
    private static int ClosedDoors(BattleState battle) => Enumerable.Range(0, battle.Map.TileCount).Sum(tile => ClosedDoorParts(battle, tile));

    internal static byte[] Build(BattleState battle)
    {
        var snapshot = battle.Capture();
        var sees = battle.Units.ToDictionary(static unit => unit.Id, static unit => unit.VisibleUnits.Order().ToArray());
        var units = snapshot.Units.OrderBy(static unit => unit.Id).Select(unit => new
        {
            id = unit.Id,
            type = unit.UnitType,
            faction = (int)unit.Faction,
            originalFaction = (int)unit.OriginalFaction,
            status = (int)unit.Status,
            position = new[] { unit.Position.X, unit.Position.Y, unit.Position.Z },
            direction = unit.Direction,
            timeUnits = unit.TimeUnits,
            energy = unit.Energy,
            health = unit.Health,
            stun = unit.StunLevel,
            morale = unit.Morale,
            kneeled = unit.Kneeled,
            armor = unit.Armor.Take(5).ToArray(),
            sees = sees.TryGetValue(unit.Id, out var seen) ? seen : [],
        });
        var items = snapshot.Items.Concat(snapshot.ItemsSpecial).OrderBy(static item => item.Id).Select(item => new
        {
            id = item.Id,
            type = item.ItemType,
            owner = item.OwnerId,
            slot = item.Slot,
            tile = item.Position is { X: >= 0 } tile ? new[] { tile.X, tile.Y, tile.Z } : [-1, -1, -1],
            fuse = item.FuseTimer ?? -1,
        });
        // The live map, not the snapshot: the snapshot keeps only the tiles a save would write.
        var discovered = Enumerable.Range(0, battle.Width * battle.Length * battle.Height)
            .Select(tile => (Index: tile, Bits: (battle.Map.IsDiscovered(tile, BattleTilePart.Floor) ? 1 : 0) | (battle.Map.IsDiscovered(tile, BattleTilePart.WestWall) ? 2 : 0)
                | (battle.Map.IsDiscovered(tile, BattleTilePart.NorthWall) ? 4 : 0)))
            .Where(static tile => tile.Bits != 0)
            .Select(static tile => new[] { tile.Index, tile.Bits });
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            turn = snapshot.Turn,
            side = (int)battle.Side,
            selected = snapshot.SelectedUnitId,
            units,
            items,
            discovered,
        });
    }
}
