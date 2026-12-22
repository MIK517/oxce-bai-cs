using Oxce.Formats.Terrain;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S16 part 2: the AI's pick-up (<c>findItem</c>, <c>surveyItems</c>, <c>worthTaking</c>, <c>takeItemFromGround</c>, <c>takeItem</c>), its score and tile sight
/// (<c>getItemPickUpScore</c>, <c>tuCostToReachPosition</c>, <c>hasTileSight</c>) and the AI side's panic, on the flat arena of the damage tests with the soldier in one corner and
/// the alien in the other, out of its sight. The ground costs three time units to a hand, the belt or the backpack.
/// </summary>
public sealed class BattleAiPickUpTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private const string Wanted = "attraction: 100\ncostSell: 40";

    private const string AllCosts = "STR_RIGHT_HAND: 3, STR_LEFT_HAND: 3, STR_BELT: 3, STR_BACK_PACK: 3";

    private static string GroundCosts(string rules, string costs) => costs.Length == 0 ? rules : Replaced(rules, "- id: STR_GROUND\n    type: 2\n",
        $"- id: STR_GROUND\n    type: 2\n    costs: {{{costs}}}\n");

    /// <summary>
    /// Items the pick-up tests add after the psi amplifier: grenades of attraction 10, 12, 100 and 300, a medikit, a scanner, a mind probe, a proximity grenade, a flare, a sword, a blaster (waypoints, no
    /// ammunition needed), a gun that works only under water, and a second gun type (attraction 100) with the CLIP.
    /// </summary>
    private const string Extras = "\n  - type: G10\n    battleType: 4\n    weight: 1\n    attraction: 10" +
        "\n  - type: G12\n    battleType: 4\n    weight: 1\n    attraction: 12" +
        "\n  - type: G100\n    battleType: 4\n    weight: 1\n    attraction: 100" +
        "\n  - type: G300\n    battleType: 4\n    weight: 1\n    attraction: 300" +
        "\n  - type: MEDI\n    battleType: 6\n    weight: 1\n    attraction: 100" +
        "\n  - type: SCAN\n    battleType: 7\n    weight: 1\n    attraction: 100" +
        "\n  - type: PROBE\n    battleType: 8\n    weight: 1\n    attraction: 100" +
        "\n  - type: PROXY\n    battleType: 5\n    weight: 1\n    attraction: 100" +
        "\n  - type: FLARE\n    battleType: 10\n    weight: 1\n    attraction: 100" +
        "\n  - type: SWORD\n    battleType: 3\n    clipSize: -1\n    weight: 2\n    attraction: 100\n    costSell: 30" +
        "\n  - type: BLASTER\n    battleType: 1\n    weight: 5\n    compatibleAmmo: [CLIP]\n    waypoints: 3\n    attraction: 100" +
        "\n  - type: WGUN\n    battleType: 1\n    weight: 5\n    compatibleAmmo: [CLIP]\n    underwaterOnly: true\n    attraction: 100\n    costSell: 40";

    private static string WithExtras(string rules) => Replaced(rules, "- type: AMP\n    battleType: 9", "- type: AMP\n    battleType: 9" + Extras);

    private sealed class Idle : IBattleAiDecider
    {
        public List<(int Unit, int Number)> Thinks { get; } = [];

        public void Think(BattleState battle, BattleAiAction action)
        {
            Thinks.Add((action.Actor.Id, action.Number));
            action.Target = action.Actor.RequiredPosition;
        }
    }

    /// <summary>The arena with the alien (60 time units, strength 200, no weapon) at (29, 29) and the soldier at (0, 0), out of each other's sight.</summary>
    private static Arena Far(string unitExtra = "", string gun = Wanted, string clip = "costSell: 10", Func<string, string>? more = null, string grenade = "",
        string groundCosts = AllCosts, string global = "", Action<Dictionary<string, byte[]>>? terrain = null)
    {
        var arena = Duel(gun: gun, clip: clip, grenade: grenade, global: global, unitExtra: unitExtra, terrain: terrain,
            more: rules => GroundCosts(WithExtras(more is null ? rules : more(rules)), groundCosts));
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).ToList()) arena.Battle.RemoveItem(item);
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        arena.Alien.PickUpWeaponsMoreActively = false;
        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        arena.Stand(arena.Soldier, 0, 0, 2);
        arena.Stand(arena.Alien, 29, 29, 6);
        arena.See();
        arena.Alien.ClearVisibleUnits();
        arena.Alien.UnitsSpottedThisTurn.Clear();
        return arena;
    }

    private static BattleItem Lying(Arena arena, string type, int x, int y, bool alienTurn = true, int rounds = 5)
    {
        var item = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), type);
        item.Slot = "STR_GROUND";
        item.DroppedOnAlienTurn = alienTurn;
        arena.Battle.AddItem(item);
        arena.Battle.AddToTile(item, At(x, y));
        if (type == "CLIP") item.AmmoQuantity = rounds;
        return item;
    }

    private static BattleItem LoadedGun(Arena arena, int x, int y, bool alienTurn = true)
    {
        var gun = Lying(arena, "GUN", x, y, alienTurn);
        var clip = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "CLIP");
        clip.IsAmmo = true;
        clip.AmmoQuantity = 5;
        arena.Battle.AddItem(clip);
        gun.AmmoSlots[0] = clip.Id;
        return gun;
    }

    private static BattleAiAction Action(BattleUnit unit) => new(unit, 1) { Target = unit.RequiredPosition };

    // ---- the pick-up in a turn ----

    [Fact]
    public void AUnitWithNoWeaponWalksToAGunOnTheGroundDroppedOnAnAlienTurnAndTakesItThere()
    {
        var arena = Far();
        var gun = LoadedGun(arena, 27, 29);
        var decider = new Idle();
        arena.Battle.AiDecider = decider;
        var result = arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        // The idle decision became a walk to the gun (two steps), and the unit standing on it took it into its right hand, paying the ground's cost.
        Assert.Equal(At(27, 29), arena.Alien.RequiredPosition);
        Assert.Equal((arena.Alien.Id, "STR_RIGHT_HAND", (BattlePosition?)null), (gun.OwnerUnitId!.Value, gun.Slot, gun.Tile));
        Assert.Same(gun, arena.Battle.HandItem(arena.Alien, true));
        // Two steps of four time units on the floor and three for the take.
        Assert.Equal(60 - 2 * 4 - 3, arena.Alien.TimeUnits);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
    }

    [Fact]
    public void ANonActivePickerDoesNotLookWhileItSeesAUnitAndIgnoresAnItemDroppedOnTheXComTurn()
    {
        // It sees the soldier: the first condition is false for a hostile unit with units in view.
        var seen = Far();
        seen.Stand(seen.Soldier, 25, 29, 2);
        seen.See();
        var gun = LoadedGun(seen, 27, 29);
        seen.Battle.AiDecider = new Idle();
        seen.Campaign.Execute(new EndTurn(seen.Soldier.Id));
        Assert.Null(gun.OwnerUnitId);
        Assert.Equal(At(29, 29), seen.Alien.RequiredPosition);

        // An item dropped on the player's turn is not looked for either (no turn flag), but an active picker looks for it.
        var old = Far();
        var oldGun = LoadedGun(old, 27, 29, alienTurn: false);
        old.Battle.AiDecider = new Idle();
        old.Campaign.Execute(new EndTurn(old.Soldier.Id));
        Assert.Null(oldGun.OwnerUnitId);

        var active = Far();
        active.Alien.PickUpWeaponsMoreActively = true;
        var activeGun = LoadedGun(active, 27, 29, alienTurn: false);
        active.Battle.AiDecider = new Idle();
        active.Campaign.Execute(new EndTurn(active.Soldier.Id));
        Assert.Equal(active.Alien.Id, activeGun.OwnerUnitId);
    }

    [Fact]
    public void AnActivePickerThatTakesAWeaponThinksAgainAtOnceAndTheWalkDoesNotEndItsTurn()
    {
        var arena = Far();
        arena.Alien.PickUpWeaponsMoreActively = true;
        var gun = LoadedGun(arena, 29, 29, alienTurn: false);
        var decider = new Idle();
        arena.Battle.AiDecider = decider;
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.RunAiTurn();
        Assert.Equal(arena.Alien.Id, gun.OwnerUnitId);
        // The first think, then the "re-rethink" with the same action counter once the weapon is in hand.
        Assert.Equal([(arena.Alien.Id, 1), (arena.Alien.Id, 1)], decider.Thinks.Take(2));
        Assert.True(arena.Alien.Ai!.WeaponPickedUp);

        // The walk to an item of an active picker is not the unit's final action and does not hide it.
        var walking = Far();
        walking.Alien.PickUpWeaponsMoreActively = true;
        LoadedGun(walking, 25, 29, alienTurn: false);
        walking.Alien.IsHiding = true;
        var action = Action(walking.Alien);
        action.FinalAction = true;
        action.Desperate = true;
        Assert.False(walking.Battle.FindItem(walking.Alien, action, true, out var walkToItem));
        Assert.True(walkToItem);
        Assert.Equal((BattleActionType.Walk, At(25, 29), false, false, false), (action.Type, action.Target, action.FinalAction, action.Desperate, walking.Alien.IsHiding));
    }

    [Fact]
    public void ATerroristHasNoHandsUnlessItPicksUpActively()
    {
        var arena = Far(unitExtra: "    rank: STR_LIVE_TERRORIST\n");
        var gun = LoadedGun(arena, 29, 29);
        Assert.False(arena.Battle.FindItem(arena.Alien, Action(arena.Alien), false, out _));
        Assert.Null(gun.OwnerUnitId);
        Assert.True(arena.Battle.FindItem(arena.Alien, Action(arena.Alien), true, out _));
        Assert.Equal(arena.Alien.Id, gun.OwnerUnitId);
    }

    [Fact]
    public void AUnitStandingOnABetterWeaponDropsItsEmptyOneForTwoTimeUnitsAndTakesTheOther()
    {
        var arena = Far();
        arena.Alien.PickUpWeaponsMoreActively = true;
        var empty = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
        arena.Battle.AddItem(empty);
        var gun = LoadedGun(arena, 29, 29);
        var action = Action(arena.Alien);
        Assert.True(arena.Battle.FindItem(arena.Alien, action, true, out _));
        // Two for the drop (the dropped one lies on the tile now, dropped on the alien turn flag as the side is X-COM's here), three for the take.
        Assert.Equal(60 - 2 - 3, arena.Alien.TimeUnits);
        Assert.Equal(("STR_RIGHT_HAND", arena.Alien.Id), (gun.Slot, gun.OwnerUnitId!.Value));
        Assert.Equal(("STR_GROUND", At(29, 29)), (empty.Slot, empty.Tile!.Value));
        Assert.False(arena.Alien.Ai?.WantToEndTurn ?? false);
    }

    [Fact]
    public void ABlockedItemTileIsNotTriedAgainThisTurn()
    {
        // An item on a tile marked dangerous is not a candidate.
        var arena = Far();
        var gun = LoadedGun(arena, 27, 29);
        arena.Map.SetDangerous(arena.Tile(27, 29), true);
        var action = Action(arena.Alien);
        Assert.False(arena.Battle.FindItem(arena.Alien, action, false, out var walkToItem));
        Assert.False(walkToItem);
        Assert.Equal(BattleActionType.None, action.Type);
        Assert.Null(gun.OwnerUnitId);

        // An item on a tile another unit stands on is skipped.
        var crowded = Far();
        var other = crowded.Soldier;
        crowded.Stand(other, 27, 29, 2);
        LoadedGun(crowded, 27, 29);
        Assert.False(crowded.Battle.FindItem(crowded.Alien, Action(crowded.Alien), false, out walkToItem));
        Assert.False(walkToItem);
    }

    [Fact]
    public void AWalkToAnItemThatHasNoPathMarksItsTileDangerousAndDoesNotEndTheTurn()
    {
        // The item lies where nothing can walk (an object that costs 255): the survey marks the tile dangerous and the unit does not walk to it.
        var arena = Far();
        arena.Put(27, 29, 0, BattleTilePart.ObjectPart, SolidWall);
        LoadedGun(arena, 27, 29);
        var action = Action(arena.Alien);
        Assert.False(arena.Battle.FindItem(arena.Alien, action, false, out var walkToItem));
        Assert.False(walkToItem);
        Assert.Equal(BattleActionType.None, action.Type);
        Assert.True(arena.Map.Dangerous(arena.Tile(27, 29)));
        // The turn's end clears the marks; the walk it would have made does not happen.
        arena.Battle.AiDecider = new Idle();
        arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        Assert.Equal(At(29, 29), arena.Alien.RequiredPosition);
    }

    [Fact]
    public void AWalkThatFindsNoPathToTheItemMarksItsTileDangerousInsteadOfEndingTheUnitsTurn()
    {
        // The item lies on a tile walled in by objects nothing can pass: the survey finds a node near it in sight (the objects block no light), the path to it fails.
        var arena = Far();
        foreach (var (x, y) in new[] { (26, 29), (28, 29), (26, 28), (27, 28), (28, 28) }) arena.Put(x, y, 0, BattleTilePart.ObjectPart, SolidWall);
        arena.Relight();
        var gun = LoadedGun(arena, 27, 29);
        var decider = new Idle();
        arena.Battle.AiDecider = decider;
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.RunAiTurn();
        Assert.Null(gun.OwnerUnitId);
        Assert.Equal(At(29, 29), arena.Alien.RequiredPosition);
        Assert.True(arena.Map.Dangerous(arena.Tile(27, 29)));
        // The unit did not give up on the turn for it: it thought again (the failed walk did not set the wish to end the turn, the idle think after it did).
        Assert.True(decider.Thinks.Count >= 2);
    }

    // ---- what it takes, and what it does not ----

    [Fact]
    public void AWeaponNeedsAmmunitionAndAmmunitionNeedsAWeaponAndTheUnitMustHaveRoom()
    {
        // An empty gun with no clip to carry for it is not worth taking; the unit that carries a clip for it takes it.
        var arena = Far();
        arena.Alien.PickUpWeaponsMoreActively = true;
        var bare = Lying(arena, "GUN", 29, 29);
        Assert.False(arena.Battle.FindItem(arena.Alien, Action(arena.Alien), true, out _));
        Assert.Null(bare.OwnerUnitId);
        var carried = new BattleItem(arena.Battle.TakeItemId(), "CLIP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT", AmmoQuantity = 5 };
        arena.Battle.AddItem(carried);
        Assert.True(arena.Battle.FindItem(arena.Alien, Action(arena.Alien), true, out _));
        Assert.Equal(arena.Alien.Id, bare.OwnerUnitId);
        // The gun in hand takes the carried clip when the unit reloads (the take's own reload ran: it holds a clip already).
        Assert.Equal(carried.Id, bare.AmmoSlots[0]);

        // Ammunition with no weapon of the unit's to use it in is left lying.
        var other = Far();
        other.Alien.PickUpWeaponsMoreActively = true;
        var clip = Lying(other, "CLIP", 29, 29);
        Assert.False(other.Battle.FindItem(other.Alien, Action(other.Alien), true, out _));
        Assert.Null(clip.OwnerUnitId);

        // No room: 25 cells of the unit's items fill the inventory.
        var full = Far();
        full.Alien.PickUpWeaponsMoreActively = true;
        for (var i = 0; i < 25; i++) full.Battle.AddItem(new BattleItem(full.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = full.Alien.Id, Slot = "STR_BACK_PACK" });
        var late = LoadedGun(full, 29, 29);
        Assert.False(full.Battle.FindItem(full.Alien, Action(full.Alien), true, out _));
        Assert.Null(late.OwnerUnitId);
        Assert.Equal(BattleTake.NotEnoughSpace, full.Battle.TakeItemFromGround(full.Alien, late));
    }

    [Fact]
    public void TakeItemFromGroundNeedsSixTimeUnitsRoomAndAPlaceForTheItem()
    {
        var arena = Far();
        var gun = LoadedGun(arena, 29, 29);
        arena.Alien.TimeUnits = 5;
        Assert.Equal(BattleTake.NotEnoughTimeUnits, arena.Battle.TakeItemFromGround(arena.Alien, gun));
        arena.Alien.TimeUnits = 60;
        Assert.Equal(BattleTake.Success, arena.Battle.TakeItemFromGround(arena.Alien, gun));
        // The right hand is taken now: a second firearm does not fit, and nothing is paid for it.
        var second = LoadedGun(arena, 29, 29);
        var before = arena.Alien.TimeUnits;
        Assert.Equal(BattleTake.CouldNotFit, arena.Battle.TakeItemFromGround(arena.Alien, second));
        Assert.Equal(before, arena.Alien.TimeUnits);
        Assert.Null(second.OwnerUnitId);
    }

    [Fact]
    public void AGrenadeAndAClipGoToTheBeltAndPayTheGroundsMoveCostAndALyingClipLoadsAWeaponInHandForTheLoadCostAlone()
    {
        var arena = Far(gun: Wanted + "\ntuLoad: 7");
        var grenade = Lying(arena, "GRENADE", 29, 29);
        Assert.Equal(BattleTake.Success, arena.Battle.TakeItemFromGround(arena.Alien, grenade));
        Assert.Equal(("STR_BELT", 57), (grenade.Slot, arena.Alien.TimeUnits));

        var clip = Lying(arena, "CLIP", 29, 29);
        Assert.Equal(BattleTake.Success, arena.Battle.TakeItemFromGround(arena.Alien, clip));
        // No weapon in hand: the clip is placed in the belt.
        Assert.Equal(("STR_BELT", 54), (clip.Slot, arena.Alien.TimeUnits));

        // A weapon in hand that lacks ammunition takes the lying clip into it and pays the load cost (the extended reload cost is off: the ground's move is not added).
        var gun = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
        arena.Battle.AddItem(gun);
        var lying = Lying(arena, "CLIP", 29, 29);
        Assert.Equal(BattleTake.Success, arena.Battle.TakeItemFromGround(arena.Alien, lying));
        Assert.Equal((lying.Id, 54 - 7), (gun.AmmoSlots[0], arena.Alien.TimeUnits));
    }

    [Fact]
    public void AMedikitAndAScannerGoToTheBackpackAMindProbeToAnEmptyLeftHandAndAProximityGrenadeToTheBelt()
    {
        foreach (var (type, slot) in new[] { ("MEDI", "STR_BACK_PACK"), ("SCAN", "STR_BACK_PACK"), ("PROBE", "STR_LEFT_HAND"), ("PROXY", "STR_BELT") })
        {
            var fresh = Far();
            var item = Lying(fresh, type, 29, 29);
            Assert.Equal(BattleTake.Success, fresh.Battle.TakeItemFromGround(fresh.Alien, item));
            Assert.Equal((slot, 57), (item.Slot, fresh.Alien.TimeUnits));
        }

        // A hand that is taken refuses the probe, and a melee weapon takes only an empty right hand; nothing is paid for a refusal.
        var probe = Far();
        probe.Battle.AddItem(new BattleItem(probe.Battle.TakeItemId(), "SWORD") { OwnerUnitId = probe.Alien.Id, Slot = "STR_LEFT_HAND" });
        var lyingProbe = Lying(probe, "PROBE", 29, 29);
        Assert.Equal(BattleTake.CouldNotFit, probe.Battle.TakeItemFromGround(probe.Alien, lyingProbe));
        Assert.Equal((60, BattleState.GroundSlot), (probe.Alien.TimeUnits, lyingProbe.Slot));

        var melee = Far();
        var sword = Lying(melee, "SWORD", 29, 29);
        Assert.Equal(BattleTake.Success, melee.Battle.TakeItemFromGround(melee.Alien, sword));
        Assert.Equal(("STR_RIGHT_HAND", 57), (sword.Slot, melee.Alien.TimeUnits));
        var second = Lying(melee, "SWORD", 29, 29);
        Assert.Equal(BattleTake.CouldNotFit, melee.Battle.TakeItemFromGround(melee.Alien, second));
        Assert.Equal(57, melee.Alien.TimeUnits);
    }

    [Fact]
    public void AFlareHasNoPlaceAndIsNotTaken()
    {
        var arena = Far();
        var flare = Lying(arena, "FLARE", 29, 29);
        Assert.Equal(BattleTake.CouldNotFit, arena.Battle.TakeItemFromGround(arena.Alien, flare));
        Assert.Equal((60, BattleState.GroundSlot, (int?)null), (arena.Alien.TimeUnits, flare.Slot, flare.OwnerUnitId));
    }

    [Fact]
    public void AClipLoadsTheLeftHandsWeaponWhenTheRightOneCannotTakeItAndFallsToTheBeltWhenTheLoadCannotBePaid()
    {
        var arena = Far(gun: Wanted + "\ntuLoad: 7");
        // The right hand's gun is full; the left hand's lacks a clip.
        var full = GunFor(arena.Battle, arena.Alien);
        var left = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_LEFT_HAND", IsWeaponWithAmmo = true };
        arena.Battle.AddItem(left);
        var clip = Lying(arena, "CLIP", 29, 29);
        Assert.Equal(BattleTake.Success, arena.Battle.TakeItemFromGround(arena.Alien, clip));
        Assert.Equal((clip.Id, 60 - 7), (left.AmmoSlots[0], arena.Alien.TimeUnits));
        Assert.NotNull(full.AmmoSlots[0]);

        // Eight time units cannot pay a load of nine: the clip goes to the belt for the ground's three.
        var poor = Far(gun: Wanted + "\ntuLoad: 9");
        var empty = new BattleItem(poor.Battle.TakeItemId(), "GUN") { OwnerUnitId = poor.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
        poor.Battle.AddItem(empty);
        poor.Alien.TimeUnits = 8;
        var other = Lying(poor, "CLIP", 29, 29);
        Assert.Equal(BattleTake.Success, poor.Battle.TakeItemFromGround(poor.Alien, other));
        Assert.Equal((null, "STR_BELT", 5), (empty.AmmoSlots[0], other.Slot, poor.Alien.TimeUnits));
    }

    [Fact]
    public void TheExtendedReloadCostAddsTheGroundToHandMoveToALyingClipsLoad()
    {
        const string Extended = "constants:\n  - extendedItemReloadCost: true";
        foreach (var (global, expected) in new[] { ("", 60 - 7), (Extended, 60 - 3 - 7) })
        {
            var arena = Far(gun: Wanted + "\ntuLoad: 7", global: global);
            var gun = new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
            arena.Battle.AddItem(gun);
            var clip = Lying(arena, "CLIP", 29, 29);
            Assert.Equal(BattleTake.Success, arena.Battle.TakeItemFromGround(arena.Alien, clip));
            Assert.Equal((clip.Id, expected), (gun.AmmoSlots[0], arena.Alien.TimeUnits));
        }
    }

    [Fact]
    public void AnItemWhoseMoveCostTheUnitCannotPayIsNotTakenAndAMoveWithNoCostEntryIsNoAction()
    {
        // The ground to the belt costs nine, and eight time units are left.
        var dear = Far(groundCosts: "STR_RIGHT_HAND: 3, STR_LEFT_HAND: 3, STR_BELT: 9, STR_BACK_PACK: 3");
        dear.Alien.TimeUnits = 8;
        var grenade = Lying(dear, "GRENADE", 29, 29);
        Assert.Equal(BattleTake.CouldNotFit, dear.Battle.TakeItemFromGround(dear.Alien, grenade));
        Assert.Equal((8, BattleState.GroundSlot), (dear.Alien.TimeUnits, grenade.Slot));

        // The ground has no entry for the belt: the reference reads past its table; the port counts the move as 0, and an action of no time units is not an action (ADR 0042).
        var free = Far(groundCosts: "STR_RIGHT_HAND: 3");
        var other = Lying(free, "GRENADE", 29, 29);
        Assert.Equal(BattleTake.CouldNotFit, free.Battle.TakeItemFromGround(free.Alien, other));
        Assert.Equal((BattleState.GroundSlot, 60), (other.Slot, free.Alien.TimeUnits));
        // A load needs no move cost: the weapon's own load is the cost.
        var load = Far(gun: Wanted + "\ntuLoad: 7", groundCosts: "STR_BELT: 3");
        var gun = new BattleItem(load.Battle.TakeItemId(), "GUN") { OwnerUnitId = load.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
        load.Battle.AddItem(gun);
        var clip = Lying(load, "CLIP", 29, 29);
        Assert.Equal(BattleTake.Success, load.Battle.TakeItemFromGround(load.Alien, clip));
        Assert.Equal((clip.Id, 60 - 7), (gun.AmmoSlots[0], load.Alien.TimeUnits));
    }

    // ---- the score, the reach and the tile sight ----

    [Fact]
    public void AClassicUnitScoresAnItemByItsAttractionAndABrutalOneByItsSellCostScaledByWhatItCanCarry()
    {
        var arena = Far(more: static rules => Replaced(rules, "- type: GUN\n    battleType: 1", "- type: GUN\n    battleType: 1\n    weight: 5"));
        var gun = LoadedGun(arena, 29, 29);
        Assert.Equal(100, arena.Battle.AiItemPickUpScore(arena.Alien, gun));

        arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = true } };
        // A loaded firearm: its sell cost (40), with the strength 200 carrying it whole.
        Assert.Equal(40f, arena.Battle.AiItemPickUpScore(arena.Alien, gun));
        // Too heavy for the unit: scaled by strength over the weight it would carry.
        arena.Alien.Stats = arena.Alien.Stats with { Strength = 2 };
        var score = arena.Battle.AiItemPickUpScore(arena.Alien, gun);
        Assert.True(score is > 0f and < 40f);
        // An empty gun, a clip without a weapon of the unit's, and anything that is no weapon score nothing.
        var bare = Lying(arena, "GUN", 28, 29);
        var clip = Lying(arena, "CLIP", 28, 29);
        Assert.Equal(0f, arena.Battle.AiItemPickUpScore(arena.Alien, bare));
        Assert.Equal(0f, arena.Battle.AiItemPickUpScore(arena.Alien, clip));
        arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "GUN") { OwnerUnitId = arena.Alien.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true });
        Assert.True(arena.Battle.AiItemPickUpScore(arena.Alien, clip) > 0f);
    }

    [Fact]
    public void TheCostToReachAPositionIsItsNodesOrTheNearestOneInTileSight()
    {
        var arena = Far();
        var alien = arena.Alien;
        var nodes = new BattlePathfinder(arena.Battle, arena.Rules).FindReachableNodes(alien, new BattleActionCost(alien), true).Nodes;
        // A node of its own: its cost. The unit's own tile costs nothing.
        Assert.Equal(0, arena.Battle.TuCostToReachPosition(alien, At(29, 29), nodes));
        var two = arena.Battle.TuCostToReachPosition(alien, At(27, 29), nodes);
        Assert.True(two is > 0 and < 10000);
        // A position outside the map, or exact positions only and none in the list: 10000.
        Assert.Equal(10000, arena.Battle.TuCostToReachPosition(alien, At(500, 500), nodes));
        var few = nodes.Take(1).ToList();
        Assert.Equal(10000, arena.Battle.TuCostToReachPosition(alien, At(27, 29), few, forceExactPosition: true));
        // Without the exact position the nearest listed node within three tiles that sees it is used (the start, two tiles away).
        Assert.Equal(few[0].Cost.Time, arena.Battle.TuCostToReachPosition(alien, At(27, 29), few));
        Assert.Equal(few[0].Cost.Energy, arena.Battle.TuCostToReachPosition(alien, At(27, 29), few, energyInsteadOfTu: true));
        // A wall between them stops the tile sight, so there is no nearest node to use.
        arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Relight();
        arena.Battle.Field.ResetVisibilityCache();
        Assert.Equal(10000, arena.Battle.TuCostToReachPosition(alien, At(27, 29), few));
        // Four tiles is too far, whatever it sees.
        Assert.Equal(10000, arena.Battle.TuCostToReachPosition(alien, At(25, 29), few));
    }

    [Fact]
    public void TheTileSightIsKeptUntilADoorOpensOrTerrainChangesAndANonBlockingObjectDoesNotStopIt()
    {
        var arena = Far();
        var alien = arena.Alien;
        Assert.True(arena.Battle.Field.HasTileSight(alien, At(29, 29), At(26, 29)));
        // A wall put there afterwards changes nothing while the answer is kept (and the answers for the tiles on the line are kept with it).
        arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Relight();
        Assert.True(arena.Battle.Field.HasTileSight(alien, At(29, 29), At(26, 29)));
        Assert.True(arena.Battle.Field.HasTileSight(alien, At(28, 29), At(26, 29)));
        arena.Battle.Field.ResetVisibilityCache();
        Assert.False(arena.Battle.Field.HasTileSight(alien, At(29, 29), At(26, 29)));
        // An object that blocks less than ten light does not stop the tile line, where a wall without one does.
        arena.Clear(28, 29, 0, BattleTilePart.WestWall);
        arena.Put(28, 29, 0, BattleTilePart.ObjectPart, Wall);
        arena.Relight();
        arena.Battle.Field.ResetVisibilityCache();
        Assert.True(arena.Battle.Field.HasTileSight(alien, At(29, 29), At(26, 29)));
        Assert.True(arena.Battle.Field.HasTileSight(alien, At(29, 29), At(29, 29)));
        // A tile outside the map has no sight.
        Assert.False(arena.Battle.Field.HasTileSight(alien, At(29, 29), At(40, 29)));
    }

    [Fact]
    public void ANewMapStartsWithNoTileSightKept()
    {
        // The next stage makes a new TileEngine, whose _visibilityCache is empty.
        var arena = Far();
        Assert.True(arena.Battle.Field.HasTileSight(arena.Alien, At(29, 29), At(26, 29)));
        arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Relight();
        Assert.True(arena.Battle.Field.HasTileSight(arena.Alien, At(29, 29), At(26, 29)));
        arena.Battle.ReplaceMap(arena.Map);
        Assert.False(arena.Battle.Field.HasTileSight(arena.Alien, At(29, 29), At(26, 29)));
    }

    // ---- the AI side's panic ----

    [Fact]
    public void ThePanicOfAnAiUnitKeepsItsReserveAndIsNotThePanicsOfTheHumanSide()
    {
        // A fleeing alien that keeps half its time units for an aimed shot stops at the first step (4 time units of its 18): the AI's flag says the panics are handled. The same flight
        // by the human side's panics keeps no reserve and runs all four steps.
        BattleAiState Reserved() => new(BattleFaction.Hostile, timeUnits: 0) { Reserve = BattleActionType.AimedShot };
        var ai = Far();
        ai.Alien.Stats = ai.Alien.Stats with { TimeUnits = 60 };
        ai.Stand(ai.Alien, 22, 25, 6);
        ai.Alien.Ai = Reserved();
        ai.Alien.TimeUnits = 18;
        ai.Alien.Status = BattleUnitStatus.Panicking;
        ai.Battle.Side = BattleFaction.Hostile;
        ai.Battle.Random = new ScriptedDraws(10, 4, 0);
        Assert.True(ai.Battle.HandlePanickingUnit(ai.Alien, aiTurn: true));
        Assert.False(ai.Battle.PanicsRunning);
        Assert.Equal(At(22, 25), ai.Alien.RequiredPosition);

        var human = Far();
        human.Stand(human.Alien, 22, 25, 6);
        human.Alien.Ai = Reserved();
        human.Alien.TimeUnits = 18;
        human.Alien.Status = BattleUnitStatus.Panicking;
        human.Battle.Side = BattleFaction.Hostile;
        human.Battle.Random = new ScriptedDraws(10, 4, 0);
        Assert.True(human.Battle.HandlePanickingUnit(human.Alien));
        Assert.Equal(At(26, 25), human.Alien.RequiredPosition);
    }

    [Fact]
    public void ABerserkAiUnitsShotsAreFullyAccurateWhileTheHumanSidesBerserkShotsAreHalfAsAccurate()
    {
        // Every deviation roll is 90: at half the accuracy the shot goes wide, at full accuracy it hits.
        Arena Berserk()
        {
            var arena = Far(gun: "tuSnap: 20\naccuracySnap: 100");
            arena.Stand(arena.Alien, 15, 10, 6);
            arena.Stand(arena.Soldier, 10, 10, 2);
            arena.Alien.Stats = arena.Alien.Stats with { Firing = 100 };
            arena.Soldier.Health = 100;
            var gun = GunFor(arena.Battle, arena.Alien);
            arena.Battle.FindItem(gun.AmmoSlots[0]!.Value)!.AmmoQuantity = 30;
            arena.Alien.Ai = null;
            arena.Alien.Status = BattleUnitStatus.Berserk;
            arena.Alien.ClearVisibleUnits();
            arena.Alien.AddToVisibleUnits(arena.Soldier.Id);
            arena.Battle.Side = BattleFaction.Hostile;
            arena.Battle.Random = new ScriptedDraws([60, .. Enumerable.Repeat(90, 60)]);
            arena.Battle.Events.Drain();
            return arena;
        }

        var ai = Berserk();
        Assert.True(ai.Battle.HandlePanickingUnit(ai.Alien, aiTurn: true));
        var aiShots = ai.Battle.Events.Drain().OfType<UnitFired>().Where(static shot => shot.Trajectory.Count != 0).ToList();
        Assert.NotEmpty(aiShots);
        Assert.All(aiShots, static shot => Assert.Equal(4, shot.Impact));

        var human = Berserk();
        Assert.True(human.Battle.HandlePanickingUnit(human.Alien));
        Assert.Contains(human.Battle.Events.Drain().OfType<UnitFired>(), static shot => shot.Impact != 4);
    }

    // ---- which item it goes for ----

    /// <summary>The tile an active picker (which needs no unit out of view) heads for: the search ends in a walk to it.</summary>
    private static BattlePosition Chosen(Arena arena)
    {
        var action = Action(arena.Alien);
        Assert.False(arena.Battle.FindItem(arena.Alien, action, true, out var walkToItem));
        Assert.True(walkToItem);
        Assert.Equal(BattleActionType.Walk, action.Type);
        return action.Target;
    }

    private static BattleUnit Extra(Arena arena, int id, BattleFaction faction)
    {
        var unit = new BattleUnit(id, faction, BattleController.Ai)
        {
            Stats = arena.Alien.Stats,
            ArmorId = arena.Alien.ArmorId,
            ArmorSize = 1,
            UnitType = arena.Alien.UnitType,
            Health = 100,
            MovementType = 0,
        };
        arena.Battle.AddUnit(unit);
        return unit;
    }

    [Fact]
    public void TheBestScoreOverTheTimeUnitsToReachItWinsOverANearerLowerScoredAndAFartherHigherScoredItem()
    {
        // A step costs four time units: 100 one step away is worth 100/5, 300 two steps away 300/9, and 300 five steps away 300/21.
        var farther = Far();
        Lying(farther, "G100", 28, 29);
        Lying(farther, "G300", 27, 29);
        Assert.Equal(At(27, 29), Chosen(farther));
        var nearer = Far();
        Lying(nearer, "G100", 28, 29);
        Lying(nearer, "G300", 24, 29);
        Assert.Equal(At(28, 29), Chosen(nearer));
    }

    [Fact]
    public void AnEquallyWorthyItemKeepsTheFirstOneInItemOrder()
    {
        var north = Far();
        Lying(north, "G100", 29, 28);
        Lying(north, "G100", 28, 29);
        Assert.Equal(At(29, 28), Chosen(north));
        var west = Far();
        Lying(west, "G100", 28, 29);
        Lying(west, "G100", 29, 28);
        Assert.Equal(At(28, 29), Chosen(west));
    }

    [Fact]
    public void AnItemNoNodeReachesIsSkippedWhateverItsScore()
    {
        // The item lies in a ring of objects that block walking and light: no node is inside, and none outside sees it.
        var ring = new[] { (9, 9), (10, 9), (11, 9), (9, 10), (11, 10), (9, 11), (10, 11), (11, 11) };
        var arena = Far(terrain: WithBarriers);
        foreach (var (x, y) in ring) arena.Put(x, y, 0, BattleTilePart.ObjectPart, HeavyBarrier);
        arena.Relight();
        Lying(arena, "G300", 10, 10);
        Lying(arena, "G100", 27, 29);
        Assert.Equal(At(27, 29), Chosen(arena));

        var alone = Far(terrain: WithBarriers);
        foreach (var (x, y) in ring) alone.Put(x, y, 0, BattleTilePart.ObjectPart, HeavyBarrier);
        alone.Relight();
        Lying(alone, "G300", 10, 10);
        var action = Action(alone.Alien);
        Assert.False(alone.Battle.FindItem(alone.Alien, action, true, out var walkToItem));
        Assert.False(walkToItem);
        // Its worth was nothing, so the survey did not look at its tile: it is not marked dangerous.
        Assert.False(alone.Map.Dangerous(alone.Tile(10, 10)));
    }

    [Fact]
    public void AnItemOfAnIgnoredOwnerOrCarriedByAUnitIsNeverACandidate()
    {
        var ignored = Far();
        var gone = Extra(ignored, 971, BattleFaction.Hostile);
        gone.Status = BattleUnitStatus.IgnoreMe;
        Lying(ignored, "G300", 28, 29).OwnerUnitId = gone.Id;
        Lying(ignored, "G100", 27, 29);
        Assert.Equal(At(27, 29), Chosen(ignored));

        var carried = Far();
        carried.Battle.AddItem(new BattleItem(carried.Battle.TakeItemId(), "G300") { OwnerUnitId = carried.Soldier.Id, Slot = "STR_BELT" });
        Lying(carried, "G100", 27, 29);
        Assert.Equal(At(27, 29), Chosen(carried));
    }

    // ---- what is worth taking ----

    [Fact]
    public void ANonActivePickerNeedsAScoreOfMoreThanFiveAndTwiceTheDistanceToTheItem()
    {
        // Three tiles away: 10 - 6 = 4 is not above 5, 12 - 6 = 6 is.
        var low = Far();
        Lying(low, "G10", 26, 29);
        var action = Action(low.Alien);
        Assert.False(low.Battle.FindItem(low.Alien, action, false, out var walkToItem));
        Assert.False(walkToItem);
        Assert.Equal(BattleActionType.None, action.Type);

        var high = Far();
        Lying(high, "G12", 26, 29);
        action = Action(high.Alien);
        Assert.False(high.Battle.FindItem(high.Alien, action, false, out walkToItem));
        Assert.True(walkToItem);
        Assert.Equal(At(26, 29), action.Target);
    }

    [Fact]
    public void ABlasterNeedsNoAmmunitionAndANonActivePickerNeedsRoomAndNoUnitInView()
    {
        var blaster = Far();
        blaster.Alien.PickUpWeaponsMoreActively = true;
        var launcher = Lying(blaster, "BLASTER", 29, 29);
        Assert.True(blaster.Battle.FindItem(blaster.Alien, Action(blaster.Alien), true, out _));
        Assert.Equal(("STR_RIGHT_HAND", blaster.Alien.Id), (launcher.Slot, launcher.OwnerUnitId!.Value));

        // No room (25 cells of the unit's items): refused for a non-active picker too, where the same item is wanted when there is.
        var full = Far();
        for (var i = 0; i < 25; i++) full.Battle.AddItem(new BattleItem(full.Battle.TakeItemId(), "GRENADE") { OwnerUnitId = full.Alien.Id, Slot = "STR_BACK_PACK" });
        Lying(full, "G100", 27, 29);
        Assert.False(full.Battle.FindItem(full.Alien, Action(full.Alien), false, out var walkToItem));
        Assert.False(walkToItem);
        var roomy = Far();
        Lying(roomy, "G100", 27, 29);
        Assert.False(roomy.Battle.FindItem(roomy.Alien, Action(roomy.Alien), false, out walkToItem));
        Assert.True(walkToItem);

        // A unit in view makes the non-active picker's worth nothing, even for an item under its feet; an active picker takes it.
        var seen = Far();
        seen.Alien.AddToVisibleUnits(seen.Soldier.Id);
        var gun = LoadedGun(seen, 29, 29);
        Assert.False(seen.Battle.FindItem(seen.Alien, Action(seen.Alien), false, out walkToItem));
        Assert.Null(gun.OwnerUnitId);
        Assert.True(seen.Battle.FindItem(seen.Alien, Action(seen.Alien), true, out _));
        Assert.Equal(seen.Alien.Id, gun.OwnerUnitId);
    }

    // ---- the gate in handleAI and the drop ----

    private static BattleItem Hold(Arena arena, string type, string slot, bool loaded = false)
    {
        var item = new BattleItem(arena.Battle.TakeItemId(), type) { OwnerUnitId = arena.Alien.Id, Slot = slot, IsWeaponWithAmmo = type is "GUN" or "WGUN" };
        arena.Battle.AddItem(item);
        if (!loaded) return item;
        var clip = new BattleItem(arena.Battle.TakeItemId(), "CLIP") { AmmoQuantity = 5, IsAmmo = true };
        arena.Battle.AddItem(clip);
        item.AmmoSlots[0] = clip.Id;
        return item;
    }

    [Fact]
    public void AWeaponThatCannotBeUsedAtThisDepthStartsTheSearchAndIsDroppedForALoadedOne()
    {
        var arena = Far();
        var water = Hold(arena, "WGUN", "STR_RIGHT_HAND", loaded: true);
        var gun = LoadedGun(arena, 29, 29);
        arena.Battle.AiDecider = new Idle();
        arena.Campaign.Execute(new EndTurn(arena.Soldier.Id));
        // Two time units for the drop and three for the take; the water-only gun lies where the unit stands.
        Assert.Same(gun, arena.Battle.HandItem(arena.Alien, true));
        Assert.Equal((BattleState.GroundSlot, At(29, 29), 60 - 2 - 3), (water.Slot, water.Tile!.Value, arena.Alien.TimeUnits));
    }

    [Fact]
    public void TheDropNeedsTwoTimeUnitsAndTheTakeSix()
    {
        foreach (var (timeUnits, dropped, taken) in new[] { (1, false, false), (4, true, false), (60, true, true) })
        {
            var arena = Far();
            var water = Hold(arena, "WGUN", "STR_RIGHT_HAND", loaded: true);
            var gun = LoadedGun(arena, 29, 29);
            arena.Alien.TimeUnits = timeUnits;
            Assert.Equal(taken, arena.Battle.FindItem(arena.Alien, Action(arena.Alien), false, out _));
            Assert.Equal(dropped, water.Slot == BattleState.GroundSlot);
            Assert.Equal(taken, gun.OwnerUnitId == arena.Alien.Id);
            Assert.Equal(taken ? timeUnits - 5 : dropped ? timeUnits - 2 : timeUnits, arena.Alien.TimeUnits);
        }
    }

    [Fact]
    public void AnEmptyWeaponWithAClipTheUnitCannotYetAffordToLoadDoesNotStartTheSearch()
    {
        foreach (var carrying in new[] { true, false })
        {
            var arena = Far(gun: Wanted + "\ntuLoad: 20");
            Hold(arena, "GUN", "STR_RIGHT_HAND");
            if (carrying) arena.Battle.AddItem(new BattleItem(arena.Battle.TakeItemId(), "CLIP") { OwnerUnitId = arena.Alien.Id, Slot = "STR_BELT", AmmoQuantity = 5 });
            var gun = LoadedGun(arena, 29, 29);
            arena.Alien.TimeUnits = 8;
            arena.Battle.AiDecider = new Idle();
            arena.Battle.Side = BattleFaction.Hostile;
            arena.Battle.RunAiTurn();
            // The load costs 20: the think's reload fails, and the unit with ammunition at hand does not look for another weapon.
            Assert.Equal(!carrying, gun.OwnerUnitId == arena.Alien.Id);
        }
    }

    [Fact]
    public void OnlyAHostileUnitOrAnActivePickerLooksForAWeapon()
    {
        // (A unit of X-COM's side is never driven by the AI's turn unless the AI controls it, which only a mind control gives; the neutral side shows the same rule.)
        foreach (var (faction, active) in new[] { (BattleFaction.Neutral, false), (BattleFaction.Neutral, true) })
        {
            var arena = Far();
            var unit = Extra(arena, 971, faction);
            arena.Battle.SetTile(unit, At(20, 20));
            unit.SetDirection(6);
            unit.TimeUnits = 60;
            unit.Energy = 60;
            unit.TurnsSinceStunned = 5;
            unit.PickUpWeaponsMoreActively = active;
            var gun = LoadedGun(arena, 20, 20);
            arena.Battle.AiDecider = new Idle();
            arena.Battle.Side = faction;
            arena.Battle.RunAiTurn();
            Assert.Equal(active, gun.OwnerUnitId == unit.Id);
        }
    }

    // ---- the brutal score ----

    private static BattleItem Loaded(Arena arena, string type, int x, int y)
    {
        var item = Lying(arena, type, x, y);
        var clip = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), "CLIP");
        clip.IsAmmo = true;
        clip.AmmoQuantity = 5;
        arena.Battle.AddItem(clip);
        item.AmmoSlots[0] = clip.Id;
        return item;
    }

    [Fact]
    public void ABrutalScoreIsTheSellCostScaledByTheStrengthOverTheWeightLeavingOutTheMainHandWeapon()
    {
        Arena Brutal(int strength)
        {
            var arena = Far(grenade: "costSell: 20", more: static rules => Replaced(rules, "compatibleAmmo: [CLIP]\n    weight: 1", "compatibleAmmo: [CLIP]\n    weight: 5"));
            arena.Battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = true } };
            arena.Alien.Stats = arena.Alien.Stats with { Strength = (short)strength };
            // A hostile unit uses a grenade only from turn 3 (the default AI use delay).
            arena.Battle.Turn = 3;
            return arena;
        }

        var probe = Brutal(1);
        Assert.True(probe.Rules.TryGetBattleArmor(probe.Alien.ArmorId, out var armor));
        float carried = armor.Weight;

        // The unit carries a gun of weight 5 with a clip of weight 1, and strength 1: a grenade (valid) of weight 1 and a sword (valid) of weight 2 lie there.
        var heavy = Brutal(1);
        Hold(heavy, "GUN", "STR_RIGHT_HAND", loaded: true);
        var grenade = Lying(heavy, "GRENADE", 28, 29);
        var sword = Lying(heavy, "SWORD", 28, 29);
        Assert.Equal(20f * (1f / (carried + 6 - 5 + 1)), heavy.Battle.AiItemPickUpScore(heavy.Alien, grenade));
        Assert.Equal(30f * (1f / (carried + 6 - 5 + 2)), heavy.Battle.AiItemPickUpScore(heavy.Alien, sword));

        // With strength to carry it all the score is the sell cost.
        var strong = Brutal(200);
        Hold(strong, "GUN", "STR_RIGHT_HAND", loaded: true);
        Assert.Equal(20f, strong.Battle.AiItemPickUpScore(strong.Alien, Lying(strong, "GRENADE", 28, 29)));
        Assert.Equal(30f, strong.Battle.AiItemPickUpScore(strong.Alien, Lying(strong, "SWORD", 28, 29)));

        // The unit's own empty main hand weapon is valid; an empty weapon is no main hand weapon for the weight (it needs ammunition), so its weight is carried once and added once.
        var own = Brutal(1);
        var empty = Hold(own, "GUN", "STR_RIGHT_HAND");
        Assert.Equal(40f * (1f / (carried + 5 + 5)), own.Battle.AiItemPickUpScore(own.Alien, empty));

        // A weapon the unit cannot use at this depth scores nothing, where the same one that can be used scores its sell cost.
        var water = Brutal(200);
        Assert.Equal(0f, water.Battle.AiItemPickUpScore(water.Alien, Loaded(water, "WGUN", 28, 29)));
        Assert.Equal(40f, water.Battle.AiItemPickUpScore(water.Alien, Loaded(water, "GUN", 28, 29)));
    }

    // ---- the reach and the tile sight, further ----

    private static int RecordCount()
    {
        var files = new Dictionary<string, byte[]>();
        Terrain(files);
        return files["TERRAIN/TESTSET.MCD"].Length / McdTerrainCodec.RecordSize;
    }

    /// <summary>Two objects that stop sight, of light block 9 (below the tile sight's 10) and 10; the second blocks walking too.</summary>
    private static readonly int LightBarrier = RecordCount();

    private static readonly int HeavyBarrier = LightBarrier + 1;

    private static void WithBarriers(Dictionary<string, byte[]> files)
    {
        Terrain(files);
        files["TERRAIN/TESTSET.MCD"] = [.. files["TERRAIN/TESTSET.MCD"], .. Record((31, 1), (51, 9)), .. Record((31, 1), (51, 10), (39, 255), (40, 255), (41, 255))];
    }

    private static BattleReachableNode Node(int x, int y, int z, short time = 12) => new(At(x, y, z), new PathfindingCost(time, 7), null, -1);

    [Fact]
    public void ANodeOnAnotherLevelIsSkippedAndAFloorlessNodeServesAFlyerOrAFloorlessPositionOnly()
    {
        var arena = Far();
        // Level 1 has no floor but at (25, 29); the tile below the node at (27, 29, 1) is a stair top (terrain level -24), which must not make the node a floored one.
        arena.Put(25, 29, 1, BattleTilePart.Floor, Floor);
        arena.Put(27, 29, 0, BattleTilePart.Floor, StairFloor);
        arena.Relight();
        var alien = arena.Alien;
        var floorless = new[] { Node(27, 29, 1) };
        var position = At(25, 29, 1);
        Assert.Equal(10000, arena.Battle.TuCostToReachPosition(alien, position, floorless));
        // The soldier's armor flies.
        Assert.Equal(12, arena.Battle.TuCostToReachPosition(alien, position, floorless, arena.Soldier));
        Assert.Equal(7, arena.Battle.TuCostToReachPosition(alien, position, floorless, arena.Soldier, energyInsteadOfTu: true));
        // A node on another level is no node for the position, a flyer's too.
        Assert.Equal(10000, arena.Battle.TuCostToReachPosition(alien, position, [Node(27, 29, 0)], arena.Soldier));
        // Where the position has no floor either, a floorless node serves a walker.
        Assert.Equal(12, arena.Battle.TuCostToReachPosition(alien, At(24, 29, 1), [Node(26, 29, 1)]));
    }

    [Fact]
    public void TheEndsOfTheTileLineAreRaisedALevelWhenTheUnitsHeightReachesOverTheTerrainAndAKneelingUnitsAreNot()
    {
        var arena = Far();
        // Stair steps of terrain level -8 under both ends: 22 + 8 - 24 is above 0 standing, 14 + 8 - 24 is not kneeling. A wall on level 0 stops the line along it.
        arena.Put(29, 29, 0, BattleTilePart.Floor, RampLow);
        arena.Put(26, 29, 0, BattleTilePart.Floor, RampLow);
        arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Relight();
        Assert.True(arena.Battle.Field.HasTileSight(arena.Alien, At(29, 29), At(26, 29)));
        arena.Battle.Field.ResetVisibilityCache();
        arena.Alien.Kneeled = true;
        Assert.False(arena.Battle.Field.HasTileSight(arena.Alien, At(29, 29), At(26, 29)));
    }

    [Fact]
    public void AnEndRaisedAboveTheTopLevelHasNoTileSightWhereTheSameLineOnAFlatFloorHas()
    {
        var raised = Far();
        raised.Put(29, 29, 1, BattleTilePart.Floor, RampLow);
        raised.Put(26, 29, 1, BattleTilePart.Floor, Floor);
        raised.Relight();
        Assert.False(raised.Battle.Field.HasTileSight(raised.Alien, At(29, 29, 1), At(26, 29, 1)));
        var flat = Far();
        flat.Put(29, 29, 1, BattleTilePart.Floor, Floor);
        flat.Put(26, 29, 1, BattleTilePart.Floor, Floor);
        flat.Relight();
        Assert.True(flat.Battle.Field.HasTileSight(flat.Alien, At(29, 29, 1), At(26, 29, 1)));
    }

    [Fact]
    public void AnObjectBlockingLessThanTenLightDoesNotStopAStepAtEitherEndOfItAndOneBlockingTenDoes()
    {
        bool SeesWith(Action<Arena> setup)
        {
            var arena = Far(terrain: WithBarriers);
            setup(arena);
            arena.Relight();
            return arena.Battle.Field.HasTileSight(arena.Alien, At(29, 29), At(26, 29));
        }

        // The object that stops sight on the tile the step leaves: exempt below ten, not at ten.
        Assert.True(SeesWith(arena => arena.Put(28, 29, 0, BattleTilePart.ObjectPart, LightBarrier)));
        Assert.False(SeesWith(arena => arena.Put(28, 29, 0, BattleTilePart.ObjectPart, HeavyBarrier)));
        // A wall that stops the step with a light object on the same tile (the first end), and with one on the tile the step enters (the second end).
        Assert.True(SeesWith(arena =>
        {
            arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
            arena.Put(28, 29, 0, BattleTilePart.ObjectPart, LightBarrier);
        }));
        Assert.True(SeesWith(arena =>
        {
            arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
            arena.Put(27, 29, 0, BattleTilePart.ObjectPart, LightBarrier);
        }));
        // The same with a heavy one: the step stays stopped.
        Assert.False(SeesWith(arena =>
        {
            arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
            arena.Put(27, 29, 0, BattleTilePart.ObjectPart, HeavyBarrier);
        }));
        // A heavy object on the tile the first step leaves is looked past for the light one on the tile it enters (the reference's else branch); without the light one it stops the line.
        Assert.True(SeesWith(arena =>
        {
            arena.Put(29, 29, 0, BattleTilePart.ObjectPart, HeavyBarrier);
            arena.Put(28, 29, 0, BattleTilePart.ObjectPart, LightBarrier);
        }));
        Assert.False(SeesWith(arena => arena.Put(29, 29, 0, BattleTilePart.ObjectPart, HeavyBarrier)));
        // With nothing but the wall the step is stopped.
        Assert.False(SeesWith(arena => arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost)));
    }

    // ---- the tile sight cache's resets ----

    private static bool Sees(Arena arena) => arena.Battle.Field.HasTileSight(arena.Alien, At(29, 29), At(26, 29));

    [Fact]
    public void ADoorThatOpensResetsTheTileSightCacheAndOneThatDoesNotOpenLeavesIt()
    {
        // A UFO door in the west wall of the unit's tile stops the line; the unit opens it, and the cached "no" is forgotten.
        var arena = Far();
        arena.Put(29, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Relight();
        Assert.False(Sees(arena));
        Assert.Null(arena.Battle.UnitOpensDoor(arena.Alien, true, -1, out var door));
        Assert.Equal(BattleDoorResult.UfoDoorOpened, door.Result);
        Assert.True(Sees(arena));

        // Without the time units the door stays shut: nothing changed, so the answer is still the kept one even after the map changes behind it.
        var shut = Far();
        shut.Put(29, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        shut.Relight();
        Assert.False(Sees(shut));
        shut.Alien.TimeUnits = 0;
        Assert.Null(shut.Battle.UnitOpensDoor(shut.Alien, true, -1, out door));
        Assert.Equal(BattleDoorResult.NotEnoughTimeUnits, door.Result);
        shut.Clear(29, 29, 0, BattleTilePart.WestWall);
        shut.Relight();
        Assert.False(Sees(shut));
    }

    [Fact]
    public void ClosingAUfoDoorResetsTheTileSightCacheAndFindingNoneToCloseLeavesIt()
    {
        var arena = Far();
        arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Map.SetDoorFrame(arena.Tile(28, 29), BattleTilePart.WestWall, true);
        arena.Relight();
        Assert.True(Sees(arena));
        Assert.Equal(1, arena.Battle.Field.CloseUfoDoors());
        // (The caller recomputes the light the closed door changes; the cache is what this checks.)
        arena.Relight();
        Assert.False(Sees(arena));

        var none = Far();
        Assert.True(Sees(none));
        none.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        none.Relight();
        Assert.Equal(0, none.Battle.Field.CloseUfoDoors());
        Assert.True(Sees(none));
    }

    [Fact]
    public void AHitThatDestroysTerrainResetsTheTileSightCacheAndOneThatChangesNothingLeavesIt()
    {
        var arena = Far();
        arena.Put(20, 20, 0, BattleTilePart.Floor, BrittleFloor);
        arena.Relight();
        var attack = new BattleAttack(BattleActionType.None, arena.Soldier);
        Assert.True(Sees(arena));
        arena.Put(28, 29, 0, BattleTilePart.WestWall, UfoDoorCost);
        arena.Relight();
        // A hit in empty air, over a floor with no voxels, changes nothing: the kept answer stands.
        arena.Battle.Hit(attack, new BattlePosition(5 * 16 + 8, 5 * 16 + 8, 0), 30, Plain, false);
        Assert.True(Sees(arena));
        // A hit that breaks a floor forgets it.
        arena.Battle.Hit(attack, new BattlePosition(20 * 16 + 8, 20 * 16 + 8, 0), 30, Plain, false);
        Assert.NotEqual(BrittleFloor, arena.Map.Part(arena.Tile(20, 20), BattleTilePart.Floor).Id);
        Assert.False(Sees(arena));
    }

    // ---- the constants and a saved battle ----

    [Fact]
    public void TheAiConstantsAndTheUnitRuleSetWhetherAUnitPicksUpWeaponsActively()
    {
        Assert.False(Duel().Alien.PickUpWeaponsMoreActively);
        Assert.True(Duel(global: "ai: {pickUpWeaponsMoreActively: true}").Alien.PickUpWeaponsMoreActively);
        // The unit rule's own value (0 or 1) wins over the constant; the civilians' constant is not a hostile unit's.
        Assert.False(Duel(global: "ai: {pickUpWeaponsMoreActively: true}", unitExtra: "    pickUpWeaponsMoreActively: 0\n").Alien.PickUpWeaponsMoreActively);
        Assert.True(Duel(unitExtra: "    pickUpWeaponsMoreActively: 1\n").Alien.PickUpWeaponsMoreActively);
        Assert.False(Duel(global: "ai: {pickUpWeaponsMoreActivelyCiv: true}").Alien.PickUpWeaponsMoreActively);
    }

    [Fact]
    public void ASavedAndLoadedBattleRunsThePickUpAsTheBattleItWasSavedFrom()
    {
        var arena = Far();
        var original = LoadedGun(arena, 27, 29);
        var restored = CampaignState.Restore(arena.Campaign.Capture(), arena.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), BattleScenario.TerrainFiles(Terrain));
        var battle = BattleScenario.Battle(restored);
        battle.Options = new BattleOptions { Pathing = new BattlePathingOptions { BrutalAi = false } };
        var alien = battle.Units.Single(static unit => unit.Faction == BattleFaction.Hostile);
        var soldier = battle.Units.Single(static unit => unit.Faction == BattleFaction.Player);
        var gun = battle.Items.Single(static item => item.ItemType == "GUN");
        Assert.Equal((original.Id, true, At(27, 29)), (gun.Id, gun.DroppedOnAlienTurn, gun.Tile!.Value));
        battle.AiDecider = new Idle();
        Assert.DoesNotContain(restored.Execute(new EndTurn(soldier.Id)).Events, static @event => @event is CampaignActionBlocked);
        Assert.Equal((At(27, 29), alien.Id, "STR_RIGHT_HAND"), (alien.RequiredPosition, gun.OwnerUnitId!.Value, gun.Slot));
        Assert.Equal(60 - 2 * 4 - 3, alien.TimeUnits);
    }
}
