using Oxce.Core.Random;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;
using static Oxce.CompatibilityTests.StrategicWorldTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The battles the tests share (audit TD3), for a <c>using static</c>. From the start of a campaign's battle to an arena:
/// <see cref="Requested"/> and <see cref="Started"/> (a landing's battle over <see cref="Rules"/> and <see cref="TerrainFiles"/>), <see cref="Open"/> (past its
/// first turn), <see cref="Flat"/> (a cleared 30x30x2 map of <see cref="Floor"/> with the soldier and the alien facing each other) and <see cref="Duel"/> (the same with
/// round numbers for damage). A change here changes the setup of every class that uses it: a test that needs something else passes its own rules or edits its arena.
/// </summary>
internal static partial class BattleScenario
{
    internal static (CampaignState Campaign, CampaignDeploymentRequest Request) Requested(string? rules, string ufo = "UFO_SCOUT",
        IReadOnlyList<CraftVehicleSnapshot>? vehicles = null, IReadOnlyDictionary<string, int>? items = null,
        IReadOnlyList<SoldierLayoutItem>? layout = null, Func<CampaignSnapshot, CampaignSnapshot>? adjust = null, string? finalRules = null)
    {
        // The landing UFO is UFO_SCOUT: the deployment under test takes its name and the default one steps aside.
        if (rules is not null && ufo != "UFO_SCOUT")
            rules = rules.Replace("type: UFO_SCOUT\n    width", "type: UFO_SCOUT_DEFAULT\n    width", StringComparison.Ordinal)
                .Replace("type: " + ufo + "\n", "type: UFO_SCOUT\n", StringComparison.Ordinal);
        var (content, campaign) = StrategicLandingTests.Create(rules: rules, files: rules is null ? null : RequiredFiles("BLANKS", "TESTSET"),
            vehicles: vehicles, items: items, layout: layout, finalRules: finalRules);
        campaign.BattleTerrainFiles = TerrainFiles();
        var requested = AssertLandingRequested(campaign);
        var result = campaign.Execute(new AnswerLanding(requested.Confirmation, LandingAnswer.Yes));
        var request = Assert.IsType<DeploymentRequested>(Assert.Single(result.Events)).Request;
        if (adjust is not null)
        {
            campaign = CampaignState.Restore(adjust(campaign.Capture()), content, new SplitMix64RandomSource(17));
            campaign.BattleTerrainFiles = TerrainFiles();
        }
        return (campaign, request);
    }

    /// <summary>Starts the battle, reporting the refusal reason when there is one.</summary>
    internal static BattleStarted Started(CampaignState campaign)
    {
        var events = campaign.Execute(new StartBattle()).Events;
        Assert.Equal("", events.OfType<CampaignActionBlocked>().SingleOrDefault()?.Reason.ToString() ?? "");
        return Assert.IsType<BattleStarted>(Assert.Single(events));
    }

    internal static BattleState Battle(CampaignState campaign) =>
        campaign.GetQuery<IBattleQuery>() is CampaignBattles battles ? battles.Battle! : throw new InvalidOperationException();

    internal static (CampaignState Campaign, BattleState Battle, BattleUnit Soldier, RuntimeRuleCatalog Rules) Open(string? rules = null,
        Action<Dictionary<string, byte[]>>? terrain = null, string ufo = "UFO_SUITED", Func<CampaignSnapshot, CampaignSnapshot>? adjust = null)
    {
        var (campaign, _) = Requested(rules ?? Rules, ufo, adjust: adjust);
        if (terrain is not null) campaign.BattleTerrainFiles = TerrainFiles(terrain);
        Started(campaign);
        Assert.IsType<BriefingOpened>(Assert.Single(campaign.Execute(new BeginBriefing("T", "C")).Events));
        Assert.IsType<BriefingConfirmed>(Assert.Single(campaign.Execute(new ConfirmBriefing()).Events));
        Assert.IsType<BattleFirstTurnStarted>(Assert.Single(campaign.Execute(new StartFirstTurn()).Events));
        var battle = Battle(campaign);
        return (campaign, battle, battle.Units.Single(static unit => unit.Faction == BattleFaction.Player), campaign.Content.RuntimeRules);
    }

    internal static int Set(BattleState battle, string name) => battle.Map.DataSets.ToList().FindIndex(set => set.Name == name);

    internal static void Place(BattleState battle, BattlePosition position, BattleTilePart part, int id) =>
        battle.Map.SetPart(battle.Map.TileIndex(position), part, id, Set(battle, "TESTSET"));

    /// <summary>The tiles that a brutal AI's peek scores (<see cref="BattleState.ScorePeek"/>): in the unit's view from the position, and new to its side.</summary>
    internal static HashSet<int> PeekedTiles(BattleState battle, BattleUnit unit, BattlePosition position, int direction)
    {
        var sight = battle.Sight();
        return [.. sight.TilesInView(unit, position, direction, battle.PeekDistance(unit)).Where(tile => sight.IsNewTile(tile, unit.Faction))];
    }

    /// <summary>Tile::getShade: 0 (full light) to 15 (dark).</summary>
    internal static int TileShade(this BattleField field, BattlePosition position) => field.Map.Shade(field.Map.TileIndex(position));

    internal static BattlePosition East(BattlePosition position, int distance = 1) => position with { X = position.X + distance };

    private const string SuitBlock = "  - type: SUIT\n    movementType: 1\n    builtInWeapons: [GUN, CLIP, GRENADE]\n    specialWeapon: AMP\n    storeItem: SUPPLY\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]";
    private const string SmallBlock = "  - type: SMALL_VEHICLE_ARMOR\n    size: 1\n    allowInv: false\n    corpseBattle: [CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0]";
    private const string BigBlock = "  - type: VEHICLE_ARMOR\n    size: 2\n    allowInv: false\n    specialWeapon: RAM\n    stats: {tu: 10}\n    corpseBattle: [CORPSE, CORPSE, CORPSE, CORPSE]\n    corpseGeo: CORPSE\n    loftempsSet: [0, 0, 0, 0]";

    /// <summary>The rules for a sight test: the soldier and the alien (or a big one) have the pillar template and a height of 22.</summary>
    internal static string SightRules(int shade, string soldierExtra = "", string alienExtra = "", string? unitExtra = null, int soldierHeight = 22)
    {
        var rules = Replaced(Rules, "  - type: UFO_SUITED\n    width: 30", $"  - type: UFO_SUITED\n    shade: {shade}\n    width: 30");
        rules = Replaced(rules, SuitBlock, SuitBlock.Replace("[0]", "[3]", StringComparison.Ordinal) + $"\n    standHeight: {soldierHeight}\n    kneelHeight: 14\n" + soldierExtra);
        rules = Replaced(rules, SmallBlock, SmallBlock.Replace("[0]", "[3]", StringComparison.Ordinal) + "\n    standHeight: 22\n    kneelHeight: 14\n" + alienExtra);
        rules = Replaced(rules, BigBlock, BigBlock.Replace("[0, 0, 0, 0]", "[3, 3, 3, 3]", StringComparison.Ordinal) + "\n    standHeight: 22\n    kneelHeight: 14");
        return unitExtra is null ? rules : Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n" + unitExtra);
    }

    internal sealed record Arena(CampaignState Campaign, BattleState Battle, BattleUnit Soldier, BattleUnit Alien, RuntimeRuleCatalog Rules)
    {
        public BattleMap Map => Battle.Map;

        public int Tile(int x, int y, int z = 0) => Map.TileIndex(new BattlePosition(x, y, z));

        public void Put(int x, int y, int z, BattleTilePart part, int id) => Place(Battle, new BattlePosition(x, y, z), part, id);

        public void Clear(int x, int y, int z, BattleTilePart part) => Map.SetPart(Tile(x, y, z), part, -1, -1);

        public void Stand(BattleUnit unit, int x, int y, int direction)
        {
            Battle.SetTile(unit, new BattlePosition(x, y, 0));
            unit.SetDirection(direction);
        }

        public void Relight() => Battle.Field.CalculateLighting(BattleLightLayer.Ambient, null, 0, true);

        /// <summary>Forgets what the first turn's sight found: the spotting, the discovery and the visibility counts of every unit and tile.</summary>
        public void Forget()
        {
            foreach (var unit in Battle.Units)
            {
                foreach (var faction in Enum.GetValues<BattleFaction>())
                    if (faction != unit.Faction) Battle.SetSpotted(unit, faction, false);
                unit.UnitsSpottedThisTurn.Clear();
                unit.ClearVisibleUnits();
                Battle.Field.ClearVisibleTiles(unit);
                unit.TurnsSinceSpotted.Fill(255);
                unit.TurnsLeftSpottedForSnipers.Fill(0);
                unit.TurnsSinceSeenBy.Fill(255);
                unit.TileLastSpottedBy.Fill(-1);
                unit.TileLastSpottedForBlindShotBy.Fill(-1);
            }
            for (var tile = 0; tile < Map.TileCount; tile++)
            {
                Map.SetVisibility(tile, 0);
                foreach (var faction in Enum.GetValues<BattleFaction>())
                    foreach (var part in Enum.GetValues<BattleTilePart>()) Map.SetDiscovered(tile, part, false, faction);
            }
        }

        /// <summary>Relights the map and sees again from nothing.</summary>
        public void See()
        {
            Relight();
            Forget();
            Battle.Field.RecalculateFov();
        }

        public static bool Sees(BattleUnit unit, BattleUnit other) => unit.VisibleUnits.Contains(other.Id);
    }

    /// <summary>A flat arena: a floor over the whole ground level, the soldier at (10, 10) facing east and the alien at (10 + distance, 10) facing west.</summary>
    internal static Arena Flat(int shade = 0, int distance = 5, string soldierExtra = "", string alienExtra = "", string? unitExtra = null,
        bool personalLight = false, bool bigAlien = false, bool soldierAtWest = false, int soldierHeight = 22, Func<string, string>? edit = null,
        Action<Dictionary<string, byte[]>>? terrain = null, Func<CampaignSnapshot, CampaignSnapshot>? adjust = null)
    {
        var rules = SightRules(shade, soldierExtra, alienExtra, unitExtra, soldierHeight);
        if (edit is not null) rules = edit(rules);
        if (bigAlien) rules = Replaced(rules, "  - type: ALIEN\n    armor: SMALL_VEHICLE_ARMOR\n", "  - type: ALIEN\n    armor: VEHICLE_ARMOR\n");
        var (campaign, battle, soldier, set) = Open(rules, terrain ?? Terrain, adjust: adjust);
        var map = battle.Map;
        for (var tile = 0; tile < map.TileCount; tile++)
            foreach (var part in Enum.GetValues<BattleTilePart>()) map.SetPart(tile, part, -1, -1);
        var alien = battle.Units.First(static unit => unit.Faction == BattleFaction.Hostile);
        var arena = new Arena(campaign, battle, soldier, alien, set);
        for (var x = 0; x < 30; x++)
            for (var y = 0; y < 30; y++) arena.Put(x, y, 0, BattleTilePart.Floor, Floor);
        var corner = 29;
        foreach (var unit in battle.Units.Where(unit => unit != soldier && unit != alien)) battle.SetTile(unit, new BattlePosition(corner--, 29, 0));
        var from = soldierAtWest ? 1 : 10;
        battle.SetTile(alien, new BattlePosition(27, 0, 0)); // out of the way while the soldier moves
        arena.Stand(soldier, from, 10, 2);
        arena.Stand(alien, from + distance, 10, 6);
        (battle.TogglePersonalLight, battle.Field.PersonalLighting) = (personalLight, personalLight);
        arena.See();
        return arena;
    }

    private const string GunText = "- type: GUN\n    battleType: 1\n    compatibleAmmo: [CLIP]\n    weight: 1";
    private const string ClipText = "- type: CLIP\n    battleType: 2\n    clipSize: 12\n    weight: 1";
    private const string GrenadeText = "- type: GRENADE\n    battleType: 4\n    weight: 1";

    internal static readonly BattlePosition Front = new(-6, 0, 10);

    /// <summary>The base armor piercing type: health from the damage, a quarter to stun, a tenth to armor, no random stun or wounds.</summary>
    internal static RuntimeItemDamageRule Plain { get; } = RuntimeItemDamageRule.Predefined(1) with
    {
        RandomStun = false,
        RandomWound = false,
        IgnoreOverKill = true,
        Conversions = RuntimeItemDamageRule.Predefined(1).Conversions with { Wound = 0 },
    };

    internal static Arena Duel(string gun = "", string clip = "", string grenade = "", string global = "", string alienExtra = "", string soldierExtra = "",
        string unitExtra = "", Func<string, string>? more = null, Action<Dictionary<string, byte[]>>? terrain = null, Func<CampaignSnapshot, CampaignSnapshot>? adjust = null)
    {
        var arena = Flat(alienExtra: alienExtra, soldierExtra: soldierExtra, unitExtra: unitExtra.Length == 0 ? null : unitExtra, terrain: terrain, adjust: adjust, edit: rules =>
        {
            if (gun.Length > 0) rules = Replaced(rules, GunText, GunText + "\n    " + gun.Replace("\n", "\n    ", StringComparison.Ordinal));
            if (clip.Length > 0) rules = Replaced(rules, ClipText, ClipText + "\n    " + clip.Replace("\n", "\n    ", StringComparison.Ordinal));
            if (grenade.Length > 0) rules = Replaced(rules, GrenadeText, GrenadeText + "\n    " + grenade.Replace("\n", "\n    ", StringComparison.Ordinal));
            rules = global.Length > 0 ? rules + "\n" + global + "\n" : rules;
            return more is null ? rules : more(rules);
        });
        arena.Alien.Stats = arena.Alien.Stats with { Health = 100, Bravery = 0 };
        arena.Alien.Health = 100;
        arena.Soldier.Stats = arena.Soldier.Stats with { Health = 100, Bravery = 40 };
        arena.Soldier.Health = 100;
        // The first turn's sight spotted both; start from nothing.
        foreach (var unit in arena.Battle.Units)
        {
            unit.TurnsSinceSpotted.Fill(255);
            unit.TurnsLeftSpottedForSnipers.Fill(0);
        }
        return arena;
    }

    internal static (BattleAttack Attack, BattleItem Gun, BattleItem Clip) Shot(Arena arena, BattleUnit? attacker = null, BattleActionType type = BattleActionType.AimedShot)
    {
        var owner = attacker ?? arena.Soldier;
        foreach (var item in arena.Battle.InventoryOf(owner).ToList()) arena.Battle.RemoveItem(item);
        var gun = GunFor(arena.Battle, owner);
        var clip = arena.Battle.Items.First(item => item.Id == gun.AmmoSlots[0]);
        return (new BattleAttack(type, owner, gun, clip), gun, clip);
    }

    internal static BattleDamageResult Hurt(Arena arena, int damage, RuntimeItemDamageRule type, BattlePosition? relative = null, BattleAttack? attack = null,
        BattleUnit? victim = null, int side = -1, int part = -1) =>
        arena.Battle.DamageUnit(victim ?? arena.Alien, relative ?? Front, damage, type, attack ?? new BattleAttack(BattleActionType.None), side, part);
}
