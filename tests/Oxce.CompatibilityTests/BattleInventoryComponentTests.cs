using System.Collections.Immutable;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 4 S1 (ADR 0056, audit BA1): the inventory component works from its stated input and answers through its output and the map, whatever battle stands behind them.
/// The rules themselves are tested over whole battles (<c>BattleInventoryTests</c>, <c>BattleInventoryAmmoTests</c>).
/// </summary>
public sealed class BattleInventoryComponentTests
{
    private const string Ground = "STR_GROUND";
    private const string RightHand = "STR_RIGHT_HAND";

    /// <summary>What a battle would give and take, written down: the items here are not the arena's battle's.</summary>
    private sealed class World(Arena arena) : IBattleInventoryInput, IBattleInventoryOutput
    {
        private long _arrival;

        public List<BattleItem> Held { get; } = [];
        public List<string> Told { get; } = [];
        public int Marks { get; private set; }

        public RuntimeRuleCatalog? Rules => arena.Rules;
        public BattlePhase Phase { get; set; } = BattlePhase.InProgress;
        public BattleFaction Side { get; set; } = BattleFaction.Player;
        public IReadOnlyList<BattleUnit> Units => [arena.Soldier, arena.Alien];
        public BattleUnit? UnitById(int id) => Units.FirstOrDefault(unit => unit.Id == id);
        public BattleItem? ItemById(int id) => Held.Find(item => item.Id == id);
        public BattleItem? FindItem(int id) => ItemById(id);
        public ImmutableArray<BattleItem> OrderedInventoryOf(BattleUnit unit) => [.. Held.Where(item => item.OwnerUnitId == unit.Id && item.Slot.Length != 0)];
        public IEnumerable<BattleItem> ItemsOnTile(BattlePosition tile) => Held.Where(item => item.Tile == tile && item.Slot == Ground);

        public int TotalWeight(BattleItem item) => item.Rule.Weight;
        public bool HasNegativeHealthRegen(BattleUnit unit) => false;
        public bool HaveAnyAmmo(BattleItem item) => false;
        public BattleUnitNameView DisplayNameOf(BattleUnit unit) => new(unit.UnitType, "");

        public long NextArrival() => ++_arrival;

        public void AddToTile(BattleItem item, BattlePosition tile)
        {
            item.Tile = tile;
            Told.Add($"tile {item.Id} {tile.X},{tile.Y}");
        }

        public void SetDangerZone(BattlePosition tile, BattleItem grenade, BattleUnit dropper) => Told.Add($"danger {grenade.Id} {dropper.Id} {tile.X},{tile.Y}");
        public void DropInventory(BattlePosition tile, BattleUnit unit) => Told.Add($"drop {unit.Id} {tile.X},{tile.Y}");
        public void AutoEquip(BattleUnit unit, IReadOnlyList<BattleItem> items) => Told.Add($"equip {unit.Id} {items.Count}");
        public void ApplyGravity(BattlePosition? tile) => Told.Add(tile is { } at ? $"gravity {at.X},{at.Y}" : "gravity nowhere");
        public void MarkChanged() => Marks++;

        public BattleItem InHand(int id, string type)
        {
            var item = BattleState.ConstructItem(arena.Rules, id, type);
            (item.OwnerUnitId, item.Slot) = (arena.Soldier.Id, RightHand);
            Held.Add(item);
            return item;
        }
    }

    private static (BattleInventory Inventory, World World, Arena Arena) Create(string grenade = "")
    {
        var arena = Duel(grenade: grenade, more: BattleInventoryTests.WithCosts);
        var world = new World(arena);
        return (new BattleInventory(world, world, arena.Battle.Field), world, arena);
    }

    [Theory]
    [InlineData(BattlePhase.InProgress, 5)]
    [InlineData(BattlePhase.Inventory, 0)]
    public void ADropIsPlannedFromTheInputAndAppliedThroughTheOutput(BattlePhase phase, int cost)
    {
        var (inventory, world, arena) = Create();
        world.Phase = phase;
        var gun = world.InHand(7001, "GUN");
        var time = arena.Soldier.TimeUnits = 20;
        Assert.Null(inventory.PlanMove(arena.Soldier.Id, gun.Id, Ground, 3, 3, out var move));
        // A plan changes nothing.
        Assert.Equal((RightHand, 20, 0), (gun.Slot, arena.Soldier.TimeUnits, world.Marks));
        Assert.Empty(world.Told);
        inventory.ApplyMove(move!);
        Assert.Equal((Ground, 0, 0, null), (gun.Slot, gun.SlotX, gun.SlotY, gun.OwnerUnitId));
        Assert.Equal(time - cost, arena.Soldier.TimeUnits);
        Assert.Equal(["tile 7001 10,10"], world.Told);
        Assert.Equal(1, world.Marks);
        // The arena's own battle knows nothing of it.
        Assert.Null(arena.Battle.ItemById(gun.Id));
    }

    [Fact]
    public void TheInputsSideAndPhaseCloseTheInventory()
    {
        var (inventory, world, arena) = Create();
        Assert.Null(inventory.Available(arena.Soldier.Id, out var unit));
        Assert.Same(arena.Soldier, unit);
        Assert.Same(BattleInventoryReasons.UnitUnavailable, inventory.Available(arena.Alien.Id, out _));
        world.Side = BattleFaction.Hostile;
        Assert.Same(BattleInventoryReasons.Unavailable, inventory.Available(arena.Soldier.Id, out _));
        // Before the first turn the side does not matter; in the briefing it is closed.
        world.Phase = BattlePhase.Inventory;
        Assert.Null(inventory.Available(arena.Soldier.Id, out _));
        world.Phase = BattlePhase.Briefing;
        Assert.Same(BattleInventoryReasons.Unavailable, inventory.Available(arena.Soldier.Id, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALiveGrenadeDroppedAtAUnitsFeetIsToldAsADangerBeforeItLies(bool live)
    {
        var (inventory, world, arena) = Create("damageType: 3\npower: 40");
        var grenade = world.InHand(7002, "GRENADE");
        if (live) grenade.SetFuseTimer(0, grenade.BattleRule);
        arena.Soldier.TimeUnits = 20;
        Assert.Null(inventory.PlanMove(arena.Soldier.Id, grenade.Id, Ground, 0, 0, out var move));
        inventory.ApplyMove(move!);
        string[] expected = live ? [$"danger 7002 {arena.Soldier.Id} 10,10", "tile 7002 10,10"] : ["tile 7002 10,10"];
        Assert.Equal(expected, world.Told);
    }

    [Fact]
    public void TheCloseSettlesTheTileOfItsUnitThenTheItemsLightThenTheSight()
    {
        var (inventory, world, arena) = Create();
        // At night: a light left of an item that is gone, and a sight that was never taken.
        arena.Battle.GlobalShade = 15;
        arena.Relight();
        var lit = arena.Tile(20, 20);
        arena.Map.AddLight(lit, 9, BattleLightLayer.Items);
        arena.Forget();
        Assert.Equal(9, arena.Map.LightMulti(lit, BattleLightLayer.Items));
        Assert.False(Arena.Sees(arena.Soldier, arena.Alien));
        inventory.Close(arena.Alien.Id);
        Assert.Equal(["gravity 15,10"], world.Told);
        Assert.Equal(0, arena.Map.LightMulti(lit, BattleLightLayer.Items));
        Assert.True(Arena.Sees(arena.Soldier, arena.Alien));
        // For nobody: no tile takes gravity.
        inventory.Close(null);
        Assert.Equal(["gravity 15,10", "gravity nowhere"], world.Told);
    }
}
