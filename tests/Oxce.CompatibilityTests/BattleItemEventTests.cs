using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleSideFollower;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The items' events (ADR 0055, Phase 8 branch 3 S4): what lies on a tile and the values of the items a side is shown. Every command and rule here is followed by the events alone for both sides
/// (<see cref="BattleSideFollower"/>), so each test also shows that nothing else was needed to reach the next view.
/// </summary>
public sealed class BattleItemEventTests
{
    private static BattlePosition At(int x, int y, int z = 0) => new(x, y, z);

    private static BattleItemsChanged[] Values(IEnumerable<ICampaignEvent> events, BattleFaction side = BattleFaction.Player) =>
        [.. events.OfType<BattleItemsChanged>().Where(raised => raised.Side == side)];

    private static string Text(TileItemsChanged raised) => $"{raised.Position.X},{raised.Position.Y},{raised.Position.Z}: {string.Join(' ', raised.Items.Select(static item => item.ItemId))}";

    private static int Index<T>(IReadOnlyList<ICampaignEvent> events) => events.ToList().FindIndex(static raised => raised is T);

    [Fact]
    public void AThrowTakesTheItemFromTheHandAndTellsWhereItLanded()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        Shared(arena);
        var events = Follow(arena, new Attack(arena.Soldier.Id, grenade.Id, BattleAimKind.Throw, Target: At(15, 10)));
        var landed = Assert.Single(events.OfType<TileItemsChanged>());
        Assert.Equal((At(15, 10), grenade.Id, "GRENADE"), (landed.Position, Assert.Single(landed.Items).ItemId, landed.Items[0].ItemType));
        // The throw comes first, while its side still holds the grenade that it names; then the hand is empty, and then it lands.
        Assert.IsType<UnitFired>(events[0]);
        Assert.Equal([grenade.Id], Values(events)[0].HiddenItemIds);
        Assert.True(Index<BattleItemsChanged>(events) < Index<TileItemsChanged>(events));
        // The soldier's side knew it in the hand; the alien's side, which knows the tile, is shown it from here on.
        Assert.Null(Assert.Single(Values(events)[^1].Items).OwnerUnitId);
        Assert.Equal(grenade.Id, Assert.Single(Assert.Single(Values(events, BattleFaction.Hostile)).Items).ItemId);
    }

    [Fact]
    public void AShotTellsTheRoundItSpentToTheShootersSideAlone()
    {
        var (arena, gun, clip) = BattleShootingTests.Load();
        Shared(arena);
        var events = Follow(arena, new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: At(15, 10)));
        var spent = Assert.Single(Assert.Single(Values(events)).Items);
        Assert.Equal((clip.Id, 11, (int?)null), (spent.ItemId, spent.Values!.AmmoQuantity, spent.OwnerUnitId));
        Assert.IsType<UnitFired>(events[0]);
        Assert.Empty(Values(events, BattleFaction.Hostile));
        Assert.Empty(events.OfType<TileItemsChanged>());

        // The last round: the clip leaves the battle and the gun's slot is empty.
        clip.AmmoQuantity = 1;
        arena.Soldier.TimeUnits = 100;
        events = Follow(arena, new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: At(15, 10)));
        // The shot names the clip, which its side holds until then.
        Assert.Equal(clip.Id, Assert.IsType<UnitFired>(events[0]).AmmoItemId);
        var last = Assert.Single(Values(events));
        Assert.Equal([clip.Id], last.HiddenItemIds);
        Assert.Equal((gun.Id, -1), (Assert.Single(last.Items).ItemId, last.Items[0].Values!.AmmoItemIds[0]));
    }

    [Fact]
    public void ALoadedBattlesItemsAreToldAsACreatedOnesAre()
    {
        var (first, gun, clip) = BattleShootingTests.Load();
        var campaign = CampaignState.Restore(first.Campaign.Capture(), first.Campaign.Content, new Oxce.Core.Random.SplitMix64RandomSource(3), TerrainFiles(Terrain));
        var battle = Battle(campaign);
        // Every item the load made moves the battle's counters.
        Assert.All(battle.Items, item =>
        {
            var changes = battle.Changes;
            item.PreviousOwnerUnitId = item.PreviousOwnerUnitId is null ? first.Soldier.Id : null;
            Assert.Equal(changes + 1, battle.Changes);
        });
        var arena = new Arena(campaign, battle, battle.Units.Single(unit => unit.Id == first.Soldier.Id), battle.Units.Single(unit => unit.Id == first.Alien.Id), first.Rules);
        Shared(arena);
        var spent = Values(Follow(arena, new Attack(first.Soldier.Id, gun.Id, BattleAimKind.AimedShot, Target: At(15, 10)))).SelectMany(static raised => raised.Items);
        Assert.Equal((clip.Id, 11), spent.Select(static item => (item.ItemId, item.Values!.AmmoQuantity)).First());
    }

    [Fact]
    public void ADroppedGunIsTheTilesAndPickedUpAgainItIsTheUnits()
    {
        var (arena, gun, clip) = BattleShootingTests.Load(more: static rules => Replaced(Replaced(rules, "- id: STR_GROUND\n    type: 2\n", "- id: STR_GROUND\n    type: 2\n    costs: {STR_RIGHT_HAND: 3}\n"),
            "- id: STR_RIGHT_HAND\n    type: 1\n", "- id: STR_RIGHT_HAND\n    type: 1\n    costs: {STR_GROUND: 2}\n"));
        Shared(arena);
        var dropped = Follow(arena, new MoveInventoryItem(arena.Soldier.Id, gun.Id, BattleState.GroundSlot, 0, 0));
        Assert.Equal([$"10,10,0: {gun.Id}"], dropped.OfType<TileItemsChanged>().Select(Text));
        // The other side knows the tile, so it is shown the gun, but not that there is a clip in it. The soldier's side no longer is, until it has the gun back.
        Assert.Equal(new BattleItemView(gun.Id, gun.ItemType, null), Assert.Single(Assert.Single(Values(dropped, BattleFaction.Hostile)).Items));
        Assert.Equal([clip.Id], Assert.Single(Values(dropped)).HiddenItemIds);
        var taken = Follow(arena, new MoveInventoryItem(arena.Soldier.Id, gun.Id, "STR_RIGHT_HAND", 0, 0));
        Assert.Equal(["10,10,0: "], taken.OfType<TileItemsChanged>().Select(Text));
        Assert.Equal(new[] { (gun.Id, (int?)arena.Soldier.Id), (clip.Id, null) }.Order(), Assert.Single(Values(taken)).Items.Select(static item => (item.ItemId, item.OwnerUnitId)));
        Assert.Equal([gun.Id], Assert.Single(Values(taken, BattleFaction.Hostile)).HiddenItemIds);
    }

    [Fact]
    public void APrimedGrenadeIsToldWithItsFuseAndAFuseThatOnlyATrialSetToo()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        Shared(arena);
        var events = Follow(arena, new PrimeItem(arena.Soldier.Id, grenade.Id, 2));
        Assert.IsType<ItemPrimed>(events[0]);
        var primed = Assert.Single(Assert.Single(Values(events)).Items);
        Assert.Equal((grenade.Id, 2), (primed.ItemId, primed.Values!.FuseTimer));
        var armed = Assert.Single(Assert.Single(Values(Follow(arena, _ => grenade.SetTrialFuse(0, true)))).Items);
        Assert.Equal((0, true, true), (armed.Values!.FuseTimer, armed.Primed, armed.FuseEnabled));
        // Written and put back: nothing to tell.
        Assert.Empty(Follow(arena, _ =>
        {
            grenade.SetTrialFuse(3, false);
            grenade.SetTrialFuse(0, true);
        }));
    }

    [Fact]
    public void ADeathDropsWhatTheUnitCarriedAndLeavesItsCorpseAsOneEventForTheTile()
    {
        var arena = Shared(Duel());
        // The soldier dies: the arena's alien has no inventory to drop.
        var (_, gun, clip) = Shot(arena);
        arena.See();
        var events = Follow(arena, battle =>
        {
            arena.Soldier.Health = 0;
            battle.CheckForCasualties(null, default);
            battle.RunStates();
        });
        var corpse = Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == arena.Soldier.Id);
        // The corpse came last and swapped places with the tile's first item (Tile::addItem).
        Assert.Equal([$"10,10,0: {corpse.Id} {gun.Id}"], events.OfType<TileItemsChanged>().Select(Text));
        // What is loaded in the gun is not shown on the floor, to either side.
        Assert.Equal(new[] { gun.Id, corpse.Id }.Order(), Values(events, BattleFaction.Hostile).SelectMany(static raised => raised.Items).Select(static item => item.ItemId).Distinct().Order());
        Assert.Contains(clip.Id, Values(events).SelectMany(static raised => raised.HiddenItemIds));
    }

    [Fact]
    public void TheBodyOfAUnitThatWakesUpLeavesItsTile()
    {
        var arena = Shared(Duel());
        Follow(arena, battle =>
        {
            arena.Alien.StunLevel = 150;
            battle.CheckForCasualties(null, default);
            battle.RunStates();
        });
        Assert.Equal(BattleUnitStatus.Unconscious, arena.Alien.Status);
        var body = Assert.Single(arena.Battle.Items, item => item.CorpseUnitId == arena.Alien.Id);
        arena.Alien.StunLevel = 0;
        var woken = Follow(arena, static battle => battle.ReviveUnconsciousUnits(noTU: true));
        Assert.Equal(BattleUnitStatus.Standing, arena.Alien.Status);
        Assert.Equal(["15,10,0: "], woken.OfType<TileItemsChanged>().Select(Text));
        Assert.Equal([body.Id], Assert.Single(Values(woken)).HiddenItemIds);
        // It stands up first.
        Assert.Equal(new UnitRevived(arena.Alien.Id, At(15, 10), arena.Alien.Direction), woken[0]);
    }

    [Fact]
    public void ABlastDestroysWhatLiesOnTheTileAndTellsItEmpty()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        Shared(arena);
        arena.Map.SetDiscovered(arena.Tile(12, 14), BattleTilePart.Floor, true);
        Follow(arena, battle => battle.ItemDrop(At(12, 14), grenade, updateLight: true));
        grenade.SetFuseTimer(0, grenade.BattleRule);
        var events = Follow(arena, battle =>
        {
            battle.PushExplosion(new BattleAttack(BattleActionType.Throw, arena.Soldier, grenade, grenade), new(12 * 16 + 8, 14 * 16 + 8, 2), new(12 * 16 + 8, 14 * 16 + 8, 2));
            battle.RemoveItem(grenade);
            battle.RunStates();
        });
        Assert.Contains("12,14,0: ", events.OfType<TileItemsChanged>().Select(Text));
        Assert.Contains(Values(events), raised => raised.HiddenItemIds.Contains(grenade.Id));
    }

    [Fact]
    public void AnItemThatFallsIsToldWhereItEndsAndTheOrderOnTheTileIsTold()
    {
        var (arena, grenade) = BattleThrowingTests.Load();
        Shared(arena);
        var second = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "CLIP"), At(12, 14));
        // Dropped one level up over nothing, it falls through to the floor and lies after the other item.
        var events = Follow(arena, battle => battle.ItemDrop(At(12, 14, 1), grenade, updateLight: true));
        Assert.Equal([$"12,14,0: {second.Id} {grenade.Id}"], events.OfType<TileItemsChanged>().Select(Text));
        // Put down again, the first lies behind it: the same items in another order.
        var again = Follow(arena, battle => battle.AddToTile(second, At(12, 14)));
        Assert.Equal([$"12,14,0: {grenade.Id} {second.Id}"], again.OfType<TileItemsChanged>().Select(Text));
        Assert.Empty(Values(again));
    }

    [Fact]
    public void ATilesTopItemIsABodyElseTheFirstOfTheHeaviest()
    {
        var (arena, light) = BattleThrowingTests.Load(more: static rules => Replaced(rules, "- type: CLIP\n    battleType: 2\n    clipSize: 12\n    weight: 1", "- type: CLIP\n    battleType: 2\n    clipSize: 12\n    weight: 40"));
        Shared(arena);
        var place = At(12, 14);
        arena.Map.SetDiscovered(arena.Tile(12, 14), BattleTilePart.Floor, true);
        void Add(string type) => Follow(arena, battle => battle.AddItemOnTile(new BattleItem(battle.TakeItemId(), type), place));
        int Top()
        {
            var lying = arena.Battle.LevelView(BattleViewer.LocalPlayer, 0)!.Tiles.Single(tile => tile.Position == place).Items;
            return lying.ToList().IndexOf(Assert.Single(lying, static item => item.Top));
        }

        Follow(arena, battle => battle.ItemDrop(place, light, updateLight: true));
        Assert.Equal(0, Top());
        Add("CLIP");
        Assert.Equal(1, Top());
        Add("CLIP");
        Assert.Equal(1, Top());
        // A body lies first where it is put down (Tile::addItem); this one became one where it lay, and is lighter than what lies before it.
        Follow(arena, battle =>
        {
            var body = battle.AddItemOnTile(new BattleItem(battle.TakeItemId(), "GRENADE"), place);
            body.CorpseUnitId = arena.Alien.Id;
        });
        Assert.Equal(3, Top());
        for (var count = 4; count < 100; count++) arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "GRENADE"), place);
        Assert.Equal(3, Top());
        // Above a hundred, the first.
        Add("GRENADE");
        Assert.Equal(0, Top());
    }

    [Fact]
    public void TheTopItemOfAnUnknownFloorIsToldAsItsSpriteAlone()
    {
        var (arena, light) = BattleThrowingTests.Load(more: static rules => Replaced(rules, "- type: CLIP\n    battleType: 2\n    clipSize: 12\n    weight: 1", "- type: CLIP\n    battleType: 2\n    clipSize: 12\n    weight: 40\n    floorSprite: 7"));
        var place = At(12, 14);
        var tile = arena.Tile(12, 14);
        BattleDarkItem Dark(BattleFaction side = BattleFaction.Player) => arena.Battle.DarkTerrain(new BattleViewer(side)).Items.Span[tile];
        arena.Map.RestoreDiscovered(tile, BattleTilePart.Floor, false);
        Assert.Equal(BattleDarkItem.None, Dark());
        // An item without a sprite on floors has no shape.
        arena.Battle.ItemDrop(place, light, updateLight: false);
        Assert.Equal(BattleDarkItem.None, Dark());
        arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "CLIP"), place);
        Assert.Equal(new BattleDarkItem(7, arena.Map.TerrainLevel(tile)), Dark());
        // The view says nothing of it, and the shape is gone for a side that knows the floor.
        Assert.DoesNotContain(arena.Battle.ItemViews(BattleViewer.LocalPlayer), static item => item.ItemType == "CLIP");
        arena.Map.SetLastExplored(tile, BattleFaction.Hostile, 1);
        Assert.Equal(BattleDarkItem.None, Dark(BattleFaction.Hostile));
        arena.Map.SetDiscovered(tile, BattleTilePart.Floor, true);
        Assert.Equal(BattleDarkItem.None, Dark());
    }

    [Fact]
    public void TheFirstItemOnABareTileTellsTheTileWhole()
    {
        var arena = Night();
        // Known, and nothing on it: it is in no view, so the side has no shade for it.
        var air = arena.Tile(10, 11, 1);
        arena.Map.SetDiscovered(air, BattleTilePart.Floor, true);
        var events = Follow(arena, static battle => battle.AddItemOnTile(new BattleItem(battle.TakeItemId(), "CLIP"), new(10, 11, 1)));
        var whole = Assert.Single(events.OfType<BattleSightChanged>().Single(static sight => sight.Side == BattleFaction.Player).Tiles);
        Assert.Equal((At(10, 11, 1), 1), (whole.Position, whole.Items.Count));
        Assert.True(Index<TileItemsChanged>(events) < Index<BattleSightChanged>(events) && Index<BattleSightChanged>(events) < Index<BattleItemsChanged>(events));
        // The second one finds the tile in the view.
        Assert.Empty(Follow(arena, static battle => battle.AddItemOnTile(new BattleItem(battle.TakeItemId(), "CLIP"), new(10, 11, 1))).OfType<BattleSightChanged>());
    }

    [Fact]
    public void AnItemOnATileThatASideDiscoversIsShownWithItsValuesThenAndNotBefore()
    {
        var arena = Night();
        arena.Forget();
        var item = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "CLIP") { AmmoQuantity = 7 }, At(8, 10));
        var changed = Follow(arena, _ => item.SetTrialFuse(3, false));
        // Nobody knows the tile: nothing is told of a change there.
        Assert.Empty(changed);
        var found = Follow(arena, new TurnUnit(arena.Soldier.Id, At(10, 15)));
        Assert.DoesNotContain(Values(found).SelectMany(static raised => raised.Items), told => told.ItemId == item.Id);
        found = Follow(arena, new TurnUnit(arena.Soldier.Id, At(5, 10)));
        // Of an item on a floor the side is told that it is primed, not for how long nor what is in it.
        Assert.Equal(new BattleItemView(item.Id, "CLIP", null) { Primed = true }, Values(found).SelectMany(static raised => raised.Items).Single(told => told.ItemId == item.Id));
        Assert.Empty(Values(Follow(arena, _ => (item.AmmoQuantity, item.HealQuantity) = (5, 1))));
        Assert.Empty(Values(Follow(arena, _ => item.SetTrialFuse(2, false))));
        Assert.Empty(found.OfType<TileItemsChanged>());
    }

    [Fact]
    public void AnItemOnATileReachesOnlyTheSidesThatKnowItsFloor()
    {
        var arena = Night();
        arena.Forget();
        arena.Map.SetDiscovered(arena.Tile(12, 14), BattleTilePart.Floor, true);
        var host = ((ICampaignQueryProvider)arena.Campaign).GetQuery<IBattleHostQueries>()!;
        var events = Follow(arena, static battle => battle.AddItemOnTile(new BattleItem(battle.TakeItemId(), "CLIP"), new(12, 14, 0)));
        Assert.Single(host.FilterEvents(events, static () => new BattleViewer(BattleFaction.Player)).OfType<TileItemsChanged>());
        // The others get the black shape of the tile alone.
        Assert.Equal(BattleFaction.Hostile, Assert.IsType<BattleDarkTerrainChanged>(Assert.Single(host.FilterEvents(events, static () => new BattleViewer(BattleFaction.Hostile)))).Side);
        Assert.Empty(host.FilterEvents(events, static () => null));
    }

    [Fact]
    public void AMindControlledUnitsThingsPassToTheSideThatHoldsIt()
    {
        var (arena, amp) = BattlePsiTests.Psi();
        Shared(arena);
        var (_, gun, clip) = Shot(arena, arena.Alien);
        arena.See();
        var control = Follow(arena, new Attack(arena.Soldier.Id, amp.Id, BattleAimKind.MindControl, Target: At(15, 10)));
        Assert.Equal(BattleFaction.Player, arena.Alien.Faction);
        Assert.Subset(Values(control).SelectMany(static raised => raised.Items).Select(static item => item.ItemId).ToHashSet(), new HashSet<int> { gun.Id, clip.Id });
        Assert.Subset(Values(control, BattleFaction.Hostile).SelectMany(static raised => raised.HiddenItemIds).ToHashSet(), new HashSet<int> { gun.Id, clip.Id });
        Assert.True(Index<UnitMindControlled>(control) < Index<BattleItemsChanged>(control));
    }

    [Fact]
    public void AMedikitsChargesAreTold()
    {
        var (arena, kit, _) = BattleItemUseTests.Use();
        Shared(arena);
        var told = Values(Follow(arena, _ => (kit.HealQuantity, kit.PainKillerQuantity, kit.StimulantQuantity) = (2, 1, 0)));
        var item = Assert.Single(Assert.Single(told).Items);
        Assert.Equal((2, 1, 0), (item.Values!.HealQuantity, item.Values.PainKillerQuantity, item.Values.StimulantQuantity));
    }

    [Fact]
    public void AMedikitsUseIsToldBeforeTheChargeItSpentAndTheUnitItWoke()
    {
        var (arena, kit, buddy) = BattleItemUseTests.Use();
        Shared(arena);
        var events = Follow(arena, new UseMedikit(arena.Soldier.Id, kit.Id, BattleMedikitAction.Stimulant, BattleUnit.BodyPartTorso));
        Assert.Equal((buddy.Id, true), Assert.IsType<MedikitUsed>(events[0]) is var used ? (used.TargetUnitId, used.Revived) : default);
        Assert.Equal((kit.Id, 1), Assert.Single(Assert.Single(Values(events)).Items) is var left ? (left.ItemId, left.Values!.StimulantQuantity) : default);
        Assert.Equal(BattleUnitStatus.Standing, buddy.Status);
    }

    [Fact]
    public void AMedikitThatIsUsedUpIsHiddenAfterItsLastUse()
    {
        var (arena, kit, _) = BattleItemUseTests.Use("- type: GUN\n    battleType: 6\n    weight: 1\n    isConsumable: true\n    costUse: {time: 10}");
        (kit.HealQuantity, kit.PainKillerQuantity, kit.StimulantQuantity) = (0, 1, 0);
        Shared(arena);
        var events = Follow(arena, new UseMedikit(arena.Soldier.Id, kit.Id, BattleMedikitAction.PainKiller, BattleUnit.BodyPartTorso));
        Assert.Equal(kit.Id, Assert.IsType<MedikitUsed>(events[0]).ItemId);
        Assert.Equal([kit.Id], Assert.Single(Values(events)).HiddenItemIds);
    }

    [Fact]
    public void TheMedikitUseOfTheAiIsToldBeforeTheChargeItSpent()
    {
        var (arena, kit) = BattleAiPsiTests.Healer();
        Shared(arena);
        arena.Alien.FatalWounds[BattleUnit.BodyPartRightArm] = 2;
        arena.Battle.Random = new ScriptedDraws(0);
        var events = Follow(arena, battle => battle.MedikitThink(arena.Alien, BattleMedikitType.Heal));
        Assert.Equal(kit.Id, Assert.IsType<MedikitUsed>(events[0]).ItemId);
        Assert.Equal((kit.Id, 2), Assert.Single(Assert.Single(Values(events, BattleFaction.Hostile)).Items) is var left ? (left.ItemId, left.Values!.HealQuantity) : default);
    }

    [Fact]
    public void AMeleeAttackIsToldBeforeTheRoundItSpent()
    {
        var arena = BattleMeleeTests.Rod();
        var (_, gun, clip) = Shot(arena);
        clip.AmmoQuantity = 1;
        Shared(arena);
        var events = Follow(arena, new Attack(arena.Soldier.Id, gun.Id, BattleAimKind.Hit));
        var values = Assert.Single(Values(events));
        Assert.Equal([clip.Id], values.HiddenItemIds);
        Assert.True(Index<UnitMeleeAttacked>(events) is >= 0 and var struck && struck < Index<BattleItemsChanged>(events));
        Assert.True(Index<BattleItemsChanged>(events) < Index<UnitHit>(events));
    }

    [Fact]
    public void ASkillIsToldBeforeTheFuseItSet()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_PRIME\n    targetMode: 4\n    battleType: 1\n    costUse: {time: 7}\n");
        Shared(arena);
        var events = Follow(arena, new UseSkill(arena.Soldier.Id, "SKILL_PRIME", 7));
        Assert.Equal([typeof(SkillUsed), typeof(ItemPrimed), typeof(BattleItemsChanged)], events.Take(3).Select(static raised => raised.GetType()));
        Assert.Equal((gun.Id, 7), Assert.Single(Values(events)[0].Items) is var primed ? (primed.ItemId, primed.Values!.FuseTimer) : default);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(5)]
    public void ASkillThatArmsAGrenadeIsToldBeforeItsFuseWhetherOrNotTheThrowCanBePaid(int timeUnits)
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 4\n    costUse: {time: 9}\n");
        arena.Battle.RemoveItem(gun);
        var grenade = BattleSkillTests.Carry(arena, "GRENADE", "STR_LEFT_HAND");
        arena.Soldier.TimeUnits = timeUnits;
        Shared(arena);
        var events = Follow(arena, new UseSkill(arena.Soldier.Id, "SKILL_THROW"));
        Assert.Equal(BattleAimKind.Throw, Assert.IsType<SkillUsed>(events[0]).Kind);
        Assert.Equal((grenade.Id, 0, true), Assert.Single(Values(events)[0].Items) is var armed ? (armed.ItemId, armed.Values!.FuseTimer, armed.FuseEnabled) : default);
    }

    [Fact]
    public void AnItemThatABlastSpawnsIsToldOnItsTile()
    {
        var (arena, grenade) = BattleThrowingTests.Load("spawnItem: FLARE\nspawnItemChance: 100", more: static rules => Replaced(rules, "- type: GRENADE\n    battleType: 4",
            "- type: FLARE\n    battleType: 10\n    weight: 1\n    power: 9\n  - type: GRENADE\n    battleType: 4"));
        Shared(arena);
        arena.Map.SetDiscovered(arena.Tile(12, 14), BattleTilePart.Floor, true);
        var events = Follow(arena, battle =>
        {
            battle.PushExplosion(new BattleAttack(BattleActionType.Throw, arena.Soldier, grenade, grenade), new(12 * 16 + 8, 14 * 16 + 8, 2), new(12 * 16 + 8, 14 * 16 + 8, 2));
            battle.RunStates();
        });
        var spawned = Assert.Single(arena.Battle.Items, static item => item.ItemType == "FLARE");
        Assert.Equal([$"12,14,0: {spawned.Id}"], events.OfType<TileItemsChanged>().Select(Text));
        Assert.True(Index<BattleExploded>(events) < Index<TileItemsChanged>(events));
        Assert.Contains(Values(events).SelectMany(static raised => raised.Items), item => item.ItemId == spawned.Id);
    }

    [Fact]
    public void ARefusedThrowThatArmedItsGrenadeTellsNothingThenOrLater()
    {
        var (arena, gun) = BattleSkillTests.Open("  - type: SKILL_THROW\n    targetMode: 6\n    battleType: 4\n    costUse: {time: 9}\n");
        arena.Battle.RemoveItem(gun);
        var grenade = BattleSkillTests.Carry(arena, "GRENADE", "STR_LEFT_HAND");
        Shared(arena);
        arena.Soldier.SetDirection(2);
        arena.Put(15, 10, 0, BattleTilePart.ObjectPart, Wall);
        arena.See();
        // Sent without the choice, the throw arms the grenade itself, finds no place to land and puts the fuse back.
        var refused = arena.Campaign.Execute(new Attack(arena.Soldier.Id, grenade.Id, BattleAimKind.Throw, Target: At(15, 10), Skill: "SKILL_THROW"));
        Assert.Equal("battle.attack-refused", Refusal(refused));
        Assert.Single(refused.Events);
        Assert.Equal((-1, false), (grenade.FuseTimer, grenade.FuseEnabled));
        Assert.DoesNotContain(Follow(arena, new TurnUnit(arena.Soldier.Id, At(10, 15))), static raised => raised is TileItemsChanged or BattleItemsChanged);
    }

    [Fact]
    public void ThePlayersQueryHasTheItemsOfItsSideAndNoneForAPlayerWithoutASlot()
    {
        var (arena, gun, clip) = BattleShootingTests.Load();
        arena.Forget();
        var host = arena.Campaign.GetQuery<IBattleHostQueries>()!;
        var own = BattlePlayerQueries.ForViewer(host, BattleViewer.LocalPlayer).QueryItems()!.Select(static item => item.ItemId).ToArray();
        Assert.Superset(new HashSet<int> { gun.Id, clip.Id }, own.ToHashSet());
        Assert.DoesNotContain(gun.Id, BattlePlayerQueries.ForViewer(host, new BattleViewer(BattleFaction.Hostile)).QueryItems()!.Select(static item => item.ItemId));
        Assert.Null(BattlePlayerQueries.ForViewer(host, static () => null).QueryItems());
    }

    [Fact]
    public void NothingIsToldOutsideACommand()
    {
        var arena = Shared(Duel());
        arena.Map.SetDiscovered(arena.Tile(12, 14), BattleTilePart.Floor, true);
        arena.Battle.Events.Clear();
        arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "CLIP"), At(12, 14));
        Assert.Equal(0, arena.Battle.Events.Count);
        var turned = Events(arena.Campaign.Execute(new TurnUnit(arena.Soldier.Id, At(10, 15))));
        Assert.DoesNotContain(turned, static raised => raised is TileItemsChanged or BattleItemsChanged);
    }

    [Fact]
    public void TheViewHasTheItemsOfKnownFloorsAndOfTheSidesOwnUnitsWithWhatIsLoaded()
    {
        var (arena, gun, clip) = BattleShootingTests.Load();
        var alienGun = GunFor(arena.Battle, arena.Alien);
        var hidden = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "CLIP"), At(3, 3));
        var seen = arena.Battle.AddItemOnTile(new BattleItem(arena.Battle.TakeItemId(), "CLIP") { AmmoQuantity = 4 }, At(12, 10));
        arena.Forget();
        arena.Map.SetDiscovered(arena.Tile(12, 10), BattleTilePart.Floor, true);
        var view = arena.Campaign.GetQuery<IBattleViewQuery>()!.QueryItems(BattleViewer.LocalPlayer)!;
        var ids = view.Select(static item => item.ItemId).ToHashSet();
        Assert.Superset(new HashSet<int> { gun.Id, clip.Id, seen.Id }, ids);
        Assert.DoesNotContain(hidden.Id, ids);
        Assert.DoesNotContain(alienGun.Id, ids);
        Assert.DoesNotContain(alienGun.AmmoSlots[0]!.Value, ids);
        var loaded = view.Single(item => item.ItemId == gun.Id);
        Assert.Equal(((int?)arena.Soldier.Id, clip.Id), (loaded.OwnerUnitId, loaded.Values!.AmmoItemIds[0]));
        Assert.Equal(new BattleItemView(seen.Id, "CLIP", null), view.Single(item => item.ItemId == seen.Id));
    }
}
