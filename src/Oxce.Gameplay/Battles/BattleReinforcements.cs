using Oxce.Gameplay.Battles.Generation;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The reinforcements (Phase 7 branch 6 S12): <c>NextTurnState::determineReinforcements</c>, <c>deployReinforcements</c>, <c>addReinforcement</c> and
/// <c>placeReinforcementNearFriend</c>. The waves of the battle's reinforcements deployment come at the start of the aliens' turn, and at the start of the
/// first turn (X-COM's turn 0); each wave that passes its pre-requisites picks the map blocks and the spawn nodes it may use, and brings its alien groups
/// (the battle's race, item level and the groups' item sets) onto them. The wave's units are AI-controlled, like every unit the rules create in play.
/// </summary>
internal sealed partial class BattleState
{
    private static readonly IReadOnlyList<RuntimeReinforcementWave> NoWaves = [];

    /// <summary>
    /// A wave of X-COM's turn 0 came to its odds in this battle's briefing (not saved): the reference cannot save before the first turn, so a save made in the
    /// inventory phase would run those waves again from the reloaded briefing. The save gate refuses it until the first turn starts.
    /// </summary>
    internal bool StartWavesRan { get; private set; }

    /// <summary>The waves of the battle's reinforcements deployment: none for an empty (or <c>STR_NULL</c>) name, which the reference reads as a save without the data.</summary>
    private IReadOnlyList<RuntimeReinforcementWave> ReinforcementWaves() =>
        IsEmptyRuleName(ReinforcementsDeployment) || !RequiredRules.AlienDeployments.TryGet(ReinforcementsDeployment, out var handle)
            ? NoWaves : RequiredRules.AlienDeployments[handle].Value.Battle.Reinforcements;

    /// <summary><c>Mod::isEmptyRuleName</c>.</summary>
    private static bool IsEmptyRuleName(string name) => name.Length == 0 || name == "STR_NULL";

    /// <summary>
    /// The wave's difficulty range and trigger (the objectives, the turns or the turn range) at the current turn: the part of its pre-requisites that draws nothing. With
    /// <paramref name="endTurnSpan"/>, asked before X-COM's turn ends, an objective wave counts as triggered when the end of the turn could destroy the last objective (the fire
    /// and the terrain explosions run before <c>NextTurnState</c> reads <c>allObjectivesDestroyed</c>), unless that ends a battle whose objective is to destroy it.
    /// </summary>
    private bool WaveTriggers(RuntimeReinforcementWave wave, int difficulty, bool endTurnSpan)
    {
        if (difficulty < wave.MinimumDifficulty || difficulty > wave.MaximumDifficulty) return false;
        if (wave.ObjectiveDestroyed)
            return ObjectiveCount > 0 && (ObjectivesDestroyed == ObjectiveCount || endTurnSpan && ObjectiveType != MustDestroyObjective);
        if (wave.Turns.Count != 0) return wave.Turns.Contains(Turn);
        return !(Turn < wave.MinimumTurn || wave.MaximumTurn != -1 && Turn > wave.MaximumTurn);
    }

    /// <summary>
    /// A wave that could deploy now: it passes <see cref="WaveTriggers"/>, and its odds and runs left do not rule it out without a draw (the reference draws a wave's odds
    /// before it looks at the runs, so a wave with odds under 100 may come whatever its runs).
    /// </summary>
    private bool WaveCouldDeploy(RuntimeReinforcementWave wave, int difficulty, bool endTurnSpan)
    {
        if (!WaveTriggers(wave, difficulty, endTurnSpan)) return false;
        return wave.MaximumRuns == -1 || wave.ExecutionOdds < 100 || RunsOf(wave.Type) < wave.MaximumRuns;
    }

    private int RunsOf(string wave) => _reinforcementsMemory.GetValueOrDefault(wave);

    /// <summary>Whether a group can bring a unit at the difficulty: its base quantity there (which draws nothing) or one of its random extras is above 0.</summary>
    private static bool HasQuantity(RuntimeDeploymentData data, int difficulty) =>
        AlienQuantities.BaseQuantity(data, (CampaignDifficulty)difficulty) > 0 || data.DifficultyQuantity > 0 || data.ExtraQuantity > 0;

    /// <summary>
    /// What the reference would throw while it deploys a wave that could deploy now, asked before anything changes: a <c>data</c> node it cannot read, a race the
    /// battle does not know, a rank the race has no member for, a unit without rules or armor, no ten alien item levels for the battle's month, a group with no item
    /// set (for a unit that is no living weapon), and block grids too small for the map (a loaded battle's) when the wave reads them.
    /// </summary>
    internal CampaignReason? ReinforcementsRefusal(int difficulty, bool endTurnSpan = false)
    {
        // Mod::getDeployment with its error flag throws for a name the mod does not have (only an empty name reads as "no data").
        if (!IsEmptyRuleName(ReinforcementsDeployment) && !RequiredRules.AlienDeployments.TryGet(ReinforcementsDeployment, out _))
            return BattleFlowReasons.ReinforcementsInvalid;
        RuntimeAlienRaceRule? race = null;
        var raceKnown = false;
        foreach (var wave in ReinforcementWaves())
        {
            if (!WaveCouldDeploy(wave, difficulty, endTurnSpan)) continue;
            if (wave.DataInvalid is not null) return BattleFlowReasons.ReinforcementsInvalid;
            if (!raceKnown)
            {
                // getAlienRace with its error flag: an empty name is no race (and no member to name), an unknown name throws.
                if (!IsEmptyRuleName(ReinforcementsRace))
                {
                    if (!RequiredRules.AlienRaces.TryGet(ReinforcementsRace, out var raceHandle)) return BattleFlowReasons.ReinforcementsInvalid;
                    race = RequiredRules.AlienRaces[raceHandle].Value;
                }
                raceKnown = true;
            }
            var sizeX = Map.Width / 10;
            var sizeY = Map.Length / 10;
            if (wave.MapBlockFilterType is RuntimeReinforcementWave.FilterByMapScript or RuntimeReinforcementWave.FilterByBothUnion or RuntimeReinforcementWave.FilterByBothIntersection &&
                !GridCovers(Map.ReinforcementBlocks, sizeX, sizeY))
                return BattleFlowReasons.ReinforcementsInvalid;
            if (wave.SpawnBlockGroups.Count != 0 && (!GridCovers(Map.TerrainNames, sizeX, sizeY) || !GridCovers(Map.BlockNames, sizeX, sizeY)))
                return BattleFlowReasons.ReinforcementsInvalid;
            var levels = RequiredRules.Campaign.AlienItemLevels;
            foreach (var data in wave.Data)
            {
                if (!HasQuantity(data, difficulty)) continue;
                if (ReinforcementsItemLevel < 0 || ReinforcementsItemLevel >= levels.Count || levels[ReinforcementsItemLevel].Count < 10) return BattleFlowReasons.ReinforcementsInvalid;
                // The quantity's sum is checked arithmetic (the base, then the two random extras at their largest).
                var sum = (long)AlienQuantities.BaseQuantity(data, (CampaignDifficulty)difficulty) + data.DifficultyQuantity;
                if (sum is > int.MaxValue or < int.MinValue || sum + data.ExtraQuantity is > int.MaxValue or < int.MinValue) return BattleFlowReasons.ReinforcementsInvalid;
                if (data.CustomUnitType.Length != 0)
                {
                    if (WaveUnitFails(data.CustomUnitType, data)) return BattleFlowReasons.ReinforcementsInvalid;
                }
                else if (race is null) return BattleFlowReasons.ReinforcementsInvalid;
                else if (race.RandomMembers.Count != 0)
                {
                    // Every member the draw may pick has to be usable: the draw is not made yet.
                    if ((uint)data.AlienRank >= (uint)race.RandomMembers.Count || race.RandomMembers[data.AlienRank].Count == 0) return BattleFlowReasons.ReinforcementsInvalid;
                    foreach (var name in race.RandomMembers[data.AlienRank])
                        if (WaveUnitFails(name, data)) return BattleFlowReasons.ReinforcementsInvalid;
                }
                else if ((uint)data.AlienRank >= (uint)race.Members.Count || WaveUnitFails(race.Members[data.AlienRank], data)) return BattleFlowReasons.ReinforcementsInvalid;
            }
        }
        return null;
    }

    /// <summary>
    /// Whether the reference would throw for a unit of the group: no rules or armor, no item set for a unit that is no living weapon (checked here for every
    /// unit the group may bring, as the placement that decides it is drawn), a living weapon whose race is too short for its weapon's name, or a weighted
    /// built-in weapon set that names no weapon set (checked for every item level, which is drawn).
    /// </summary>
    private bool WaveUnitFails(string name, RuntimeDeploymentData data)
    {
        RuntimeBattleUnitRule rule;
        try
        {
            rule = UnitRule(name).Rule;
        }
        catch (MapGenerationException)
        {
            return true;
        }
        if (rule.LivingWeapon ? rule.Race.Length < 4 : data.ItemSets.Count == 0) return true;
        var weaponSets = RequiredRules.Battle.Equipment.WeaponSets;
        foreach (var weights in rule.WeightedBuiltInWeaponSets)
        {
            var total = 0UL;
            foreach (var (set, weight) in weights)
            {
                total += weight;
                if (weight != 0 && !weaponSets.ContainsKey(set)) return true;
            }
            if (total == 0) return true;
        }
        return false;
    }

    private static bool GridCovers<T>(IReadOnlyList<IReadOnlyList<T>> grid, int sizeX, int sizeY)
    {
        if (grid.Count < sizeX) return false;
        for (var x = 0; x < sizeX; x++)
            if (grid[x].Count < sizeY) return false;
        return true;
    }

    /// <summary>
    /// The start of a side's turn: <c>NextTurnState</c>'s reinforcements, at the aliens' start of a turn after the first and at X-COM's turn 0 (the first turn). The
    /// alert the turn screen shows (after the first turn) is the <see cref="ReinforcementsArrived"/> event. The caller refused with <see cref="ReinforcementsRefusal"/> first.
    /// </summary>
    internal void RunReinforcements(int difficulty)
    {
        if (!(Side == BattleFaction.Hostile && Turn > 0 || Side == BattleFaction.Player && Turn == 0)) return;
        if (!DetermineReinforcements(difficulty, out var briefing)) return;
        // NextTurnState gates only the alert by the turn: a first-turn wave with a briefing still shows its "tell me more" button.
        if (Turn > 0) Events.Add(new ReinforcementsArrived(Turn, briefing));
        else if (briefing is not null) Events.Add(new ReinforcementsArrived(Turn, briefing, Alert: false));
    }

    /// <summary>NextTurnState::determineReinforcements: whether any wave deployed a unit, and the custom briefing of the last of those that has one (<c>_customBriefing</c>; null leaves <c>_showBriefing</c> off).</summary>
    private bool DetermineReinforcements(int difficulty, out BattleBriefing? briefing)
    {
        briefing = null;
        var waves = ReinforcementWaves();
        if (waves.Count == 0) return false;
        var showAlert = false;
        WaveDeployer? deployer = null;
        foreach (var wave in waves)
        {
            // 1. pre-requisites
            if (!WaveTriggers(wave, difficulty, endTurnSpan: false)) continue;
            // The briefing's first turn is the one case a save can hold (ADR 0039): a wave that came to its odds then must not come again from a reloaded inventory.
            if (Turn == 0) StartWavesRan = true;
            if (wave.ExecutionOdds < 100 && !RandomChance.Percent(Random, wave.ExecutionOdds)) continue;
            if (wave.MaximumRuns != -1)
            {
                // std::map::operator[] adds the wave with 0 runs.
                if (!_reinforcementsMemory.TryGetValue(wave.Type, out var runs)) _reinforcementsMemory[wave.Type] = runs;
                if (runs >= wave.MaximumRuns) continue;
            }
            // 2 and 3. the blocks and nodes it may use, then the units
            deployer ??= new WaveDeployer(this, difficulty);
            // 4. post-processing
            if (!deployer.Deploy(wave)) continue;
            _reinforcementsMemory[wave.Type] = RunsOf(wave.Type) + 1;
            showAlert = true;
            if (wave.Briefing is { } custom) briefing = BriefingOf(custom);
        }
        return showAlert;
    }

    /// <summary>One run of <see cref="DetermineReinforcements"/>: the equipment and race the waves share, and the blocks and nodes of the wave being deployed.</summary>
    private sealed class WaveDeployer
    {
        private readonly BattleState _battle;
        private readonly int _difficulty;
        private readonly UnitEquipment _equipment;
        private readonly BattlePlacement _placement;
        private readonly RuntimeAlienRaceRule? _race;
        private readonly List<(int X, int Y)> _blocks = [];
        private readonly List<BattleNode> _nodes = [];
        private readonly List<int> _levels = [];
        private int[,] _blockMap = new int[0, 0];

        public WaveDeployer(BattleState battle, int difficulty)
        {
            _battle = battle;
            _difficulty = difficulty;
            _equipment = new UnitEquipment(battle, battle.RequiredRules, battle.Random);
            _placement = new BattlePlacement(battle, battle.Random);
            // An empty race is no race, which only a group that names no unit type would need (the refusal covers it).
            _race = IsEmptyRuleName(battle.ReinforcementsRace) ? null
                : battle.RequiredRules.AlienRaces.TryGet(battle.ReinforcementsRace, out var handle) ? battle.RequiredRules.AlienRaces[handle].Value
                : throw new MapGenerationException($"Unknown race: {battle.ReinforcementsRace}");
        }

        private Oxce.Core.Random.IRandomSource Random => _battle.Random;

        /// <summary>Steps 2 and 3 of determineReinforcements: the compliant blocks and nodes, then <c>deployReinforcements</c>. True when a unit was placed.</summary>
        public bool Deploy(RuntimeReinforcementWave wave)
        {
            CompliantBlocks(wave);
            CompliantNodes(wave);
            var success = false;
            foreach (var data in wave.Data)
            {
                var quantity = AlienQuantities.Quantity(data, (CampaignDifficulty)_difficulty, demigod: false, Random);
                for (var index = 0; index < quantity; index++)
                {
                    var name = data.CustomUnitType.Length == 0 ? AlienRaces.Member(_battle.ReinforcementsRace, _race ?? throw new MapGenerationException("The reinforcements have no race."), data.AlienRank, Random) : data.CustomUnitType;
                    var (unitRule, armor) = _battle.UnitRule(name);
                    // A small misuse of an unused attribute in the reference: a group with percentageOutsideUfo is made of civilians.
                    var civilian = data.PercentageOutsideUfo != 0;
                    var place = _battle.Events.Count;
                    var unit = AddReinforcement(wave, name, unitRule, armor, data.AlienRank, civilian);
                    var itemLevel = _equipment.DrawItemLevel(_battle.ReinforcementsItemLevel);
                    if (unit is null) continue;
                    success = true;
                    _equipment.InitUnit(unit, unitRule, "", itemLevel);
                    if (!unitRule.LivingWeapon) Arm(unit, data, itemLevel);
                    // (Seen at once by its own side, or through an armor that always shows.)
                    _battle.Events.Insert(place, new UnitSpawned(unit.Id, unit.RequiredPosition, unit.Direction));
                }
            }
            return success;
        }

        /// <summary>The items of a unit that is no living weapon: the set of its item level, then one of each group of extra items.</summary>
        private void Arm(BattleUnit unit, RuntimeDeploymentData data, int itemLevel)
        {
            if (data.ItemSets.Count == 0) throw new MapGenerationException("Reinforcements generator encountered an error: item set not defined");
            foreach (var item in data.ItemSets[Math.Min(itemLevel, data.ItemSets.Count - 1)])
                if (_battle.RequiredRules.Items.TryGet(item, out _)) _equipment.CreateItemForUnit(item, unit);
            foreach (var set in data.ExtraRandomItems)
            {
                if (set.Count == 0) continue;
                var pick = set[Random.NextInclusive(0, set.Count - 1)];
                if (_battle.RequiredRules.Items.TryGet(pick, out _)) _equipment.CreateItemForUnit(pick, unit);
            }
        }

        /// <summary>2a. The 10x10 blocks the wave may use (<c>mapBlockFilterType</c>, <c>spawnBlocks</c>, <c>spawnBlockGroups</c>), as a list in x then y order and a grid of it.</summary>
        private void CompliantBlocks(RuntimeReinforcementWave wave)
        {
            var map = _battle.Map;
            var sizeX = map.Width / 10;
            var sizeY = map.Length / 10;
            _blocks.Clear();
            if (_blockMap.GetLength(0) != sizeX || _blockMap.GetLength(1) != sizeY) _blockMap = new int[sizeX, sizeY];
            var filter = wave.MapBlockFilterType;
            var byReinforcements = filter is RuntimeReinforcementWave.FilterByReinforcements or RuntimeReinforcementWave.FilterByBothUnion or RuntimeReinforcementWave.FilterByBothIntersection;
            if (filter == RuntimeReinforcementWave.FilterByMapScript)
            {
                for (var x = 0; x < sizeX; x++)
                    for (var y = 0; y < sizeY; y++) _blockMap[x, y] = map.ReinforcementBlock(x, y);
            }
            else
            {
                // By the wave's own blocks: all true, or all false when it names some; otherwise all true.
                var start = byReinforcements && wave.SpawnBlocks.Count != 0 ? 0 : 1;
                for (var x = 0; x < sizeX; x++)
                    for (var y = 0; y < sizeY; y++) _blockMap[x, y] = start;
            }
            if (byReinforcements)
            {
                foreach (var direction in wave.SpawnBlocks)
                {
                    if (direction == "EDGES")
                    {
                        for (var x = 0; x < sizeX; x++) _blockMap[x, 0] = _blockMap[x, sizeY - 1] = 1;
                        for (var y = 0; y < sizeY; y++) _blockMap[0, y] = _blockMap[sizeX - 1, y] = 1;
                        break;
                    }
                    switch (direction)
                    {
                        case "NORTH":
                            for (var x = 0; x < sizeX; x++) _blockMap[x, 0] = 1;
                            break;
                        case "WEST":
                            for (var y = 0; y < sizeY; y++) _blockMap[0, y] = 1;
                            break;
                        case "SOUTH":
                            for (var x = 0; x < sizeX; x++) _blockMap[x, sizeY - 1] = 1;
                            break;
                        case "EAST":
                            for (var y = 0; y < sizeY; y++) _blockMap[sizeX - 1, y] = 1;
                            break;
                        case "NW":
                            _blockMap[0, 0] = 1;
                            break;
                        case "NE":
                            _blockMap[sizeX - 1, 0] = 1;
                            break;
                        case "SW":
                            _blockMap[0, sizeY - 1] = 1;
                            break;
                        case "SE":
                            _blockMap[sizeX - 1, sizeY - 1] = 1;
                            break;
                    }
                }
                if (filter == RuntimeReinforcementWave.FilterByBothUnion)
                {
                    for (var x = 0; x < sizeX; x++)
                        for (var y = 0; y < sizeY; y++) _blockMap[x, y] += map.ReinforcementBlock(x, y);
                }
                else if (filter == RuntimeReinforcementWave.FilterByBothIntersection)
                {
                    for (var x = 0; x < sizeX; x++)
                        for (var y = 0; y < sizeY; y++) _blockMap[x, y] *= map.ReinforcementBlock(x, y);
                }
            }
            var checkGroups = wave.SpawnBlockGroups.Count != 0;
            for (var x = 0; x < sizeX; x++)
                for (var y = 0; y < sizeY; y++)
                {
                    if (_blockMap[x, y] <= 0) continue;
                    if (checkGroups && Block(map.TerrainName(x, y), map.BlockName(x, y)) is { } block && !GroupMatches(block, wave.SpawnBlockGroups)) continue;
                    _blocks.Add((x, y));
                }
            // Synchronize the grid with the list.
            Array.Clear(_blockMap);
            foreach (var (x, y) in _blocks) _blockMap[x, y] = 1;
        }

        private static bool GroupMatches(RuntimeMapBlock block, IReadOnlyList<int> groups)
        {
            foreach (var group in groups)
                if (block.Groups.Contains(group)) return true;
            return false;
        }

        /// <summary>The map block of a flattened terrain name (a terrain, else a craft's or a UFO's own map) and block name, or null for either unknown.</summary>
        private RuntimeMapBlock? Block(string terrainName, string blockName)
        {
            var rules = _battle.RequiredRules;
            RuntimeTerrain? terrain = null;
            if (rules.Battle.Terrains.TryGetValue(terrainName, out var found)) terrain = found;
            else if (rules.Crafts.TryGet(terrainName, out var craft)) terrain = rules.Crafts[craft].Value.BattlescapeTerrain;
            if (terrain is null && rules.Ufos.TryGet(terrainName, out var ufo)) terrain = rules.Ufos[ufo].Value.BattlescapeTerrain;
            if (terrain is null) return null;
            foreach (var block in terrain.MapBlocks)
                if (block.Name == blockName) return block;
            return null;
        }

        /// <summary>2b. The spawn nodes the wave may use, in a random order (<c>RNG::shuffle</c>).</summary>
        private void CompliantNodes(RuntimeReinforcementWave wave)
        {
            _nodes.Clear();
            if (!wave.UseSpawnNodes) return;
            var map = _battle.Map;
            var checkBlocks = wave.MapBlockFilterType != RuntimeReinforcementWave.FilterNone;
            foreach (var node in map.Nodes)
            {
                if (node.IsDummy) continue;
                if (wave.SpawnNodeRanks.Count != 0 && !wave.SpawnNodeRanks.Contains(node.Rank)) continue;
                if (wave.SpawnZLevels.Count != 0 && !wave.SpawnZLevels.Contains(node.Position.Z)) continue;
                if (checkBlocks && _blockMap[node.Position.X / 10, node.Position.Y / 10] == 0) continue;
                if (map.Contains(node.Position) && map.UnitAt(map.TileIndex(node.Position)) is not null) continue;
                if (wave.MinimumDistanceFromXcomUnits > 1 && XcomUnitNear(node.Position, wave.MinimumDistanceFromXcomUnits)) continue;
                if (wave.MaximumDistanceFromBorders is > 0 and < 10 &&
                    node.Position.X >= wave.MaximumDistanceFromBorders && node.Position.X < map.Width - wave.MaximumDistanceFromBorders &&
                    node.Position.Y >= wave.MaximumDistanceFromBorders && node.Position.Y < map.Length - wave.MaximumDistanceFromBorders)
                    continue;
                _nodes.Add(node);
            }
            // Simulate selecting at random even when iterating sequentially.
            for (var i = _nodes.Count - 1; i > 0; i--)
            {
                var j = Random.NextInclusive(0, i);
                (_nodes[i], _nodes[j]) = (_nodes[j], _nodes[i]);
            }
        }

        private bool XcomUnitNear(BattlePosition position, int distance)
        {
            foreach (var unit in _battle.Units)
            {
                if (unit.OriginalFaction != BattleFaction.Player || unit.IsOut || unit.Position is not { } at) continue;
                var (dx, dy, dz) = (at.X - position.X, at.Y - position.Y, at.Z - position.Z);
                if (dx * dx + dy * dy + dz * dz < distance * distance) return true;
            }
            return false;
        }

        /// <summary>
        /// NextTurnState::addReinforcement: a new unit (neutral for a civilian group) on a spawn node, else on a random tile of a compliant block, else
        /// near a friend; null when it fits nowhere.
        /// </summary>
        private BattleUnit? AddReinforcement(RuntimeReinforcementWave wave, string name, RuntimeBattleUnitRule unitRule, RuntimeArmorRule armor, int alienRank, bool civilian)
        {
            var faction = civilian ? BattleFaction.Neutral : BattleFaction.Hostile;
            // createTempUnit: the next ID after the last unit's.
            var unit = _battle.TempUnit((_battle.Units.Count == 0 ? -1 : _battle.Units[^1].Id) + 1, faction, BattleController.Ai, name, unitRule, armor,
                faction == BattleFaction.Hostile ? _difficulty : 0);
            var map = _battle.Map;
            // 1. nodes first
            if (wave.UseSpawnNodes)
                foreach (var node in _nodes)
                {
                    if (BattlePlacement.TryPosition(map, unit, node.Position) is not { } placed) continue;
                    unit.Position = placed;
                    unit.StartNodeId = node.Id;
                    return Join(unit, alienRank);
                }
            // 2. random positions on the compliant blocks
            if (_blocks.Count != 0)
            {
                _levels.Clear();
                if (wave.SpawnZLevels.Count != 0) _levels.AddRange(wave.SpawnZLevels);
                else
                    for (var z = 0; z < map.Height; z++) _levels.Add(z);
                if (wave.RandomizeZLevels)
                    for (var i = _levels.Count - 1; i > 0; i--)
                    {
                        var j = Random.NextInclusive(0, i);
                        (_levels[i], _levels[j]) = (_levels[j], _levels[i]);
                    }
                var edgeX = map.Width / 10 - 1;
                var edgeY = map.Length / 10 - 1;
                var borders = wave.MaximumDistanceFromBorders is > 0 and < 10;
                for (var tries = 100; tries != 0; tries--)
                {
                    var (blockX, blockY) = _blocks[Random.NextInclusive(0, _blocks.Count - 1)];
                    int randomX, randomY;
                    if (borders)
                    {
                        // The modder has allowed only border blocks this far; any other block is the modder's failure.
                        randomX = blockX == 0 ? Random.NextInclusive(0, wave.MaximumDistanceFromBorders - 1)
                            : blockX == edgeX ? Random.NextInclusive(10 - wave.MaximumDistanceFromBorders, 9) : Random.NextInclusive(0, 9);
                        randomY = blockY == 0 ? Random.NextInclusive(0, wave.MaximumDistanceFromBorders - 1)
                            : blockY == edgeY ? Random.NextInclusive(10 - wave.MaximumDistanceFromBorders, 9) : Random.NextInclusive(0, 9);
                    }
                    else
                    {
                        randomX = Random.NextInclusive(0, 9);
                        randomY = Random.NextInclusive(0, 9);
                    }
                    var random = new BattlePosition(blockX * 10 + randomX, blockY * 10 + randomY, 0);
                    if (wave.MinimumDistanceFromXcomUnits > 1 && XcomUnitNear(random, wave.MinimumDistanceFromXcomUnits)) continue;
                    foreach (var z in _levels)
                    {
                        var final = random with { Z = random.Z + z };
                        // A non-flying unit cannot spawn on, for example, a water tile.
                        if (unit.MovementType != BattleState.MovementTypeFly &&
                            (!map.Contains(final) || map.TimeUnitCost(map.TileIndex(final), BattleTilePart.Floor, unit.MovementType) == BattlePathing.InvalidMoveCost))
                            continue;
                        if (BattlePlacement.TryPosition(map, unit, final) is not { } placed) continue;
                        unit.Position = placed;
                        return Join(unit, alienRank);
                    }
                }
            }
            // 3. finally just place it somewhere
            if (wave.ForceSpawnNearFriend && PlaceNearFriend(unit)) return Join(unit, alienRank);
            // 4. dude, seriously?
            return null;
        }

        /// <summary>The unit's rank and a random direction, and it joins the battle (the unit's tiles take it).</summary>
        private BattleUnit Join(BattleUnit unit, int alienRank)
        {
            unit.Rank = alienRank;
            unit.SetDirection(Random.NextInclusive(0, 7));
            _battle.AddUnit(unit);
            return unit;
        }

        /// <summary>
        /// NextTurnState::placeReinforcementNearFriend: up to ten times, a random unit of the same faction on the map that is at least as large (100 draws at
        /// most; a unit that is out lies where it fell) and a place next to it.
        /// </summary>
        private bool PlaceNearFriend(BattleUnit unit)
        {
            var units = _battle.Units;
            if (units.Count == 0) return false;
            for (var attempt = 0; attempt != 10; attempt++)
            {
                BattlePosition? entry = null;
                var large = false;
                var tries = 100;
                while (entry is null && tries != 0)
                {
                    var friend = units[Random.NextInclusive(0, units.Count - 1)];
                    if (friend.Faction == unit.Faction && friend.ArmorSize >= unit.ArmorSize && _battle.RestingPosition(friend) is { } at)
                    {
                        entry = at;
                        large = friend.IsBigUnit;
                    }
                    tries--;
                }
                if (tries != 0 && _placement.PlaceNearPosition(unit, entry!.Value, large)) return true;
            }
            return false;
        }
    }
}
