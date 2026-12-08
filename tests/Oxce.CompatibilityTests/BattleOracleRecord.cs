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
