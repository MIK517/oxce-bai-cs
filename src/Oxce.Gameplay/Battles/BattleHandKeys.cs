using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The battle's keys that move or load items without the inventory: <c>BattlescapeState::btnReloadClick</c>, <c>readyItem</c> (with <c>takeItem</c>, <c>putItem</c> and <c>primeItem</c>) and
/// <c>clearLeftHand</c>. As in the reference none of them settles the light, the sight or gravity: only the inventory's close does.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>Where <c>putItem</c> tries to put the left hand's item, in its order. Its last try, the ground, always fails (<c>BattleUnit::fitItemToInventory</c> takes hands and grids only), so it is left out.</summary>
    private static readonly string[] PutAwaySections = ["STR_RIGHT_SHOULDER", "STR_LEFT_SHOULDER", "STR_RIGHT_LEG", "STR_LEFT_LEG", BeltSlot, BackPackSlot];

    internal CampaignReason? ReloadWeapon(int unitId)
    {
        if (SelectionUnit(unitId, out var unit) is { } refusal) return refusal;
        if (!ReloadAmmo(unit!, false, out var loaded) || loaded is not var (weapon, ammo, slot, cost)) return BattleHandKeyReasons.NothingToReload;
        var sound = DrawSound(ammo.BattleRule.Presentation.ReloadSounds);
        if (sound == -1) sound = DrawSound(weapon.BattleRule.Presentation.ReloadSounds);
        if (sound == -1) sound = Constants.ItemReloadSound;
        Events.Add(new InventoryAmmoLoaded(unitId, weapon.Id, ammo.Id, slot, -1, "", cost) { Sound = SoundAt(sound, unit!.Position) });
        MarkChanged();
        return null;
    }

    /// <summary>
    /// <c>readyItem</c>. An item of the kind in the left hand comes first, then the first primed one, then the first, among what the unit carries and then what lies on its tile. Each step goes on
    /// after one that failed: a hand that could not be emptied has its own item primed, whatever that is.
    /// </summary>
    internal CampaignReason? ReadyItem(int unitId, BattleReadyItem kind)
    {
        if (SelectionUnit(unitId, out var found) is { } refusal) return refusal;
        if (!Enum.IsDefined(kind)) return BattleHandKeyReasons.ItemKindUnknown;
        var unit = found!;
        if (Sought(unit, kind) is not { } item) return BattleHandKeyReasons.NoItem;
        var before = Events.Count;
        var failed = false;
        if (item.Slot != LeftHand)
        {
            if (HandWeapon(unit, LeftHand) is { } held) failed = !PutAway(unit, held);
            failed |= !MoveByKey(unit, item, LeftHand);
        }
        failed |= !PrimeLeftHand(unit);
        if (Events.Count == before) return failed ? BattleHandKeyReasons.NotEnoughTimeUnits : BattleHandKeyReasons.ItemReady;
        if (failed) Events.Add(new HandKeyStopped(unit.Id, BattleHandKeyReasons.NotEnoughTimeUnitsKey));
        MarkChanged();
        return null;
    }

    internal CampaignReason? ClearLeftHand(int unitId)
    {
        if (SelectionUnit(unitId, out var unit) is { } refusal) return refusal;
        if (HandWeapon(unit!, LeftHand) is not { } held) return BattleHandKeyReasons.HandEmpty;
        if (!PutAway(unit!, held)) return BattleHandKeyReasons.NotEnoughTimeUnits;
        MarkChanged();
        return null;
    }

    private BattleItem? Sought(BattleUnit unit, BattleReadyItem kind)
    {
        var (type, damage) = kind switch
        {
            BattleReadyItem.LightGrenade or BattleReadyItem.HeavyGrenade => (RuntimeBattleItem.GrenadeBattleType, RuntimeItemDamageRule.DamageHighExplosive),
            BattleReadyItem.SmokeGrenade => (RuntimeBattleItem.GrenadeBattleType, RuntimeItemDamageRule.DamageSmoke),
            BattleReadyItem.StunGrenade => (RuntimeBattleItem.GrenadeBattleType, RuntimeItemDamageRule.DamageStun),
            BattleReadyItem.ProximityGrenade => (RuntimeBattleItem.ProximityGrenadeBattleType, RuntimeItemDamageRule.DamageNone),
            BattleReadyItem.Flare => (RuntimeBattleItem.FlareBattleType, RuntimeItemDamageRule.DamageNone),
            BattleReadyItem.Scanner => (RuntimeBattleItem.ScannerBattleType, RuntimeItemDamageRule.DamageNone),
            _ => (RuntimeBattleItem.MedikitBattleType, RuntimeItemDamageRule.DamageNone),
        };
        var (lightest, heaviest) = kind is BattleReadyItem.LightGrenade or BattleReadyItem.HeavyGrenade ? GrenadeWeights(kind == BattleReadyItem.HeavyGrenade) : (0, 0);
        BattleItem? chosen = null;
        foreach (var item in OrderedInventoryOf(unit).Concat(TileOf(unit) is { } tile ? ItemsOnTile(tile) : []))
        {
            var rule = item.Rule;
            if (rule.BattleType != type || damage != RuntimeItemDamageRule.DamageNone && rule.Damage.ResistType != damage) continue;
            if (lightest > 0 && rule.Weight < lightest || heaviest > 0 && rule.Weight > heaviest) continue;
            if (item.Slot == LeftHand) return item;
            if (chosen is null || item.FuseTimer >= 0 && chosen.FuseTimer < 0) chosen = item;
        }
        return chosen;
    }

    /// <summary>The weights that <c>readyLightGrenade</c> and <c>readyHeavyGrenade</c> take, by all the explosive grenades of the mod: the heaviest alone, or all others; all where they weigh the same. 0 is no limit.</summary>
    private (int Lightest, int Heaviest) GrenadeWeights(bool heavy)
    {
        var (lightest, heaviest) = (0, 0);
        foreach (var entry in RequiredRules.Items.Rules)
        {
            var rule = entry.Value;
            if (rule.BattleType != RuntimeBattleItem.GrenadeBattleType || rule.Damage.ResistType != RuntimeItemDamageRule.DamageHighExplosive || rule.Weight <= 0) continue;
            if (lightest == 0 || rule.Weight < lightest) lightest = rule.Weight;
            if (rule.Weight > heaviest) heaviest = rule.Weight;
        }
        if (lightest == heaviest) return (lightest, heaviest);
        return heavy ? (heaviest, heaviest) : (lightest, heaviest - 1);
    }

    private bool PutAway(BattleUnit unit, BattleItem held) => PutAwaySections.Any(section => MoveByKey(unit, held, section));

    /// <summary>One move of <c>takeItem</c> or <c>putItem</c>: paid and told when the unit has the time units and the item fits. A move that costs nothing fails (<c>BattleActionCost::haveTU</c>).</summary>
    private bool MoveByKey(BattleUnit unit, BattleItem item, string section)
    {
        var (from, time) = (item.Slot, unit.TimeUnits);
        if (!Equip(unit, section, item)) return false;
        Events.Add(new InventoryItemMoved(unit.Id, item.Id, from, section, item.SlotX, item.SlotY, time - unit.TimeUnits));
        return true;
    }

    /// <summary><c>primeItem</c>: the left hand's item is primed for this turn, whatever its fuse; false when its time units lack. An item without a fuse and a primed one stay as they are.</summary>
    private bool PrimeLeftHand(BattleUnit unit)
    {
        if (HandWeapon(unit, LeftHand) is not { } held || held.BattleRule.FuseType == NoFuseType || held.FuseTimer >= 0) return true;
        if (!unit.SpendTimeUnits(BattleActionCost.For(RequiredRules, BattleActionType.Prime, unit, held).Time)) return false;
        held.SetFuseTimer(0, held.BattleRule);
        Events.Add(new ItemPrimed(unit.Id, held.Id, 0) { ByReadyKey = true });
        return true;
    }
}
