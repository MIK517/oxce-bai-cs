using System.Text.Json;
using Oxce.Core.Options;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;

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
    internal sealed record Scenario(string Master, IReadOnlyList<string> Mods, string Save, IReadOnlyList<string> Options, IReadOnlyList<string> Overrides)
    {
        internal static Scenario Parse(string text)
        {
            string master = "", save = "";
            List<string> mods = [], options = [], overrides = [];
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
                    default: throw new InvalidDataException($"Unknown scenario word '{word}'.");
                }
            }
            return new(master, mods, save, options, overrides);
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
    /// action menu of each hand (<c>QueryAimMenu</c>: <c>[action, time units, accuracy]</c>), its <c>cursor</c> (<c>classic</c>, or <c>realistic</c> under <c>battleRealisticAccuracy</c>, which has no
    /// <c>aims</c> yet) and its <c>aims</c> (S19b2, <see cref="BattleState.AimAt"/>: <c>[action, tile index, number]</c> for each throw, auto, snap and aimed line at the first hostile unit's tile, the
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
            // level (the first of (0,0), (x,0), (0,y), (x,y) at a tie), for each aimed line of each hand's menu. Under the realistic accuracy the cursor is not compared yet (the oracle records
            // no aim for it).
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
            var hands = new[] { (Name: "right", Item: battle.HandItem(unit, right: true)), (Name: "left", Item: battle.HandItem(unit, right: false)) }
                .Where(static hand => hand.Item is not null)
                .Select(hand => new
                {
                    hand = hand.Name,
                    item = hand.Item!.Id,
                    menu = (battle.AimMenu(battle.ResearchGate, viewer, unit.Id, hand.Item.Id) ?? throw new InvalidOperationException($"The aim menu of unit {unit.Id} is not the viewer's: the record is of the local player's turn.")).Items.Select(static line => new[] { (int)BattleState.AimType(line.Kind), line.TimeUnits, line.Accuracy }).ToArray(),
                    cursor = realistic ? "realistic" : "classic",
                    aims = realistic ? [] : AimsOf(battle, viewer, unit, hand.Item, aimTargets),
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
