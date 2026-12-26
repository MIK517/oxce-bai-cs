using Oxce.Mods.Rulesets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>What <see cref="BattleState.CheckReservedTimeUnits"/> found.</summary>
internal enum ReservedTimeUnitsWarning
{
    None,

    /// <summary>STR_TIME_UNITS_RESERVED_FOR_KNEELING.</summary>
    Kneeling,

    /// <summary>STR_TIME_UNITS_RESERVED_FOR_KNEELING_AND_FIRING.</summary>
    KneelingAndFiring,

    /// <summary>STR_TIME_UNITS_RESERVED_FOR_SNAP_SHOT.</summary>
    SnapShot,

    /// <summary>STR_TIME_UNITS_RESERVED_FOR_AUTO_SHOT.</summary>
    AutoShot,

    /// <summary>STR_TIME_UNITS_RESERVED_FOR_AIMED_SHOT.</summary>
    AimedShot,

    /// <summary>The reserve was refused with no warning text (a justChecking call, or a reserve of another type).</summary>
    Silent,
}

/// <summary>The answer of <c>BattlescapeGame::checkReservedTU</c>: whether the unit may spend, and the warning a refusal shows.</summary>
internal readonly record struct ReservedTimeUnitsResult(bool Allowed, ReservedTimeUnitsWarning Warning = ReservedTimeUnitsWarning.None)
{
    /// <summary>The warning's language key, or "" where the reference warns of nothing.</summary>
    internal string Key => Warning switch
    {
        ReservedTimeUnitsWarning.Kneeling => "STR_TIME_UNITS_RESERVED_FOR_KNEELING",
        ReservedTimeUnitsWarning.KneelingAndFiring => "STR_TIME_UNITS_RESERVED_FOR_KNEELING_AND_FIRING",
        ReservedTimeUnitsWarning.SnapShot => "STR_TIME_UNITS_RESERVED_FOR_SNAP_SHOT",
        ReservedTimeUnitsWarning.AutoShot => "STR_TIME_UNITS_RESERVED_FOR_AUTO_SHOT",
        ReservedTimeUnitsWarning.AimedShot => "STR_TIME_UNITS_RESERVED_FOR_AIMED_SHOT",
        _ => "",
    };
}

/// <summary>
/// The time units a unit keeps in reserve (Phase 7 branch 4 S1): <c>BattlescapeGame::checkReservedTU</c> for the player's side
/// with the saved <c>TUReserved</c> and <c>kneelReserved</c>, and the weapon it reads (<c>BattleUnit::getMainHandWeapon</c>).
/// </summary>
internal sealed partial class BattleState
{
    internal const string RightHand = "STR_RIGHT_HAND";
    internal const string LeftHand = "STR_LEFT_HAND";

    /// <summary>The unit's armor in the given rules; a unit reads it without a battle (the battle's own form is <see cref="ArmorOf(BattleUnit)"/>).</summary>
    internal static RuntimeBattleArmor ArmorOf(RuntimeRuleCatalog catalog, BattleUnit unit)
    {
        unit.EnsureBound(catalog);
        return unit.Armor?.Battle ?? throw new InvalidOperationException($"Battle unit {unit.Id} wears armor {unit.ArmorId}, which does not exist.");
    }

    internal RuntimeBattleArmor ArmorOf(BattleUnit unit) => ArmorOf(RequiredRules, unit);

    /// <summary>A bonus of the unit's armor (<c>Armor::getPsiDefence</c> and the like) for the unit: <paramref name="bonus"/> is the armor's own, <paramref name="external"/> the recovery its soldier's bonuses summed.</summary>
    internal int ArmorBonus(BattleStatBonusKind kind, BattleUnit unit, RuleStatBonus bonus, int external = 0) =>
        Hooks.StatBonus(this, kind, unit.Armor!.Type, bonus, new BattleBonusContext(unit), external);

    /// <summary>A recovery of a soldier bonus (<c>RuleSoldierBonus::getTimeRecovery</c> and the like) for the unit.</summary>
    internal int SoldierBonusRecovery(BattleStatBonusKind kind, BattleUnit unit, string bonusName, RuleStatBonus bonus) =>
        Hooks.StatBonus(this, kind, bonusName, bonus, new BattleBonusContext(unit), 0);

    private RuntimeItemRule ItemRuleOf(string itemType) =>
        RequiredRules.Items.TryGet(itemType, out var handle) ? RequiredRules.Items[handle].Value
            : throw new InvalidOperationException($"Item {itemType} does not exist.");

    /// <summary>Armor::allowsKneeling for the unit: the armor's choice, else whether the unit is a soldier (<c>getType() == "SOLDIER"</c>).</summary>
    internal static bool AllowsKneeling(RuntimeRuleCatalog catalog, BattleUnit unit) =>
        RuntimeBattleArmor.Allows(ArmorOf(catalog, unit).AllowsKneeling, unit.SoldierId is not null);

    internal bool AllowsKneeling(BattleUnit unit) => AllowsKneeling(RequiredRules, unit);

    /// <summary>The time units kept for kneeling down: the kneel cost while kneeling is reserved and the unit stands and may kneel, else 0.</summary>
    private int ReservedKneelCost(BattleUnit unit) =>
        KneelReserved && !unit.Kneeled && AllowsKneeling(unit) ? BattleUnit.KneelDownCost : 0;

    /// <summary>BattleUnit::getSpecialWeapon's candidates: the unit's special weapons that are in the battle, in its order.</summary>
    internal IEnumerable<BattleItem> SpecialWeapons(BattleUnit unit)
    {
        foreach (var id in unit.SpecialWeaponIds)
            if (ItemById(id) is { } special) yield return special;
    }

    /// <summary>BattleItem::getAmmoForAction (const): the item feeding an action (0 aimed or launch, 1 auto, 2 snap, 3 hit), null when unloaded or spent.</summary>
    private BattleItem? AmmoForAction(BattleItem item, int action)
    {
        var slot = item.BattleRule.ActionAmmoSlots[action];
        if (slot == -1) return item;
        if (slot < 0 || slot >= BattleItem.AmmoSlotCount) throw new InvalidOperationException($"Item {item.ItemType} names ammo slot {slot}.");
        if (item.AmmoSlots[slot] is not { } id) return null;
        var ammo = id == item.Id ? item : _items.First(candidate => candidate.Id == id);
        return AmmoQuantityOf(ammo) == 0 && !ammo.BattleRule.AmmoRechargeable ? null : ammo;
    }

    /// <summary>BattleItem::haveAnyAmmo: loaded (an empty clip counts) for its aimed, auto or snap shot, or its hit for melee.</summary>
    internal bool HaveAnyAmmo(BattleItem item)
    {
        if (!item.IsWeaponWithAmmo) return true;
        return item.Rule.BattleType == RuntimeBattleItem.MeleeBattleType
            ? AmmoForAction(item, MeleeActionIndex) is not null
            : AmmoForAction(item, AimedActionIndex) is not null || AmmoForAction(item, AutoActionIndex) is not null || AmmoForAction(item, SnapActionIndex) is not null;
    }

    /// <summary>BattleItem::getCurrentWaypoints: the item's waypoints, else those of the ammo its launch uses.</summary>
    private int CurrentWaypoints(BattleItem item)
    {
        var waypoints = item.Rule.Waypoints;
        if (waypoints == 0 && AmmoForAction(item, AimedActionIndex) is { } ammo && ammo != item) waypoints = ammo.Rule.Waypoints;
        return waypoints;
    }

    /// <summary>BattleUnit::getRightHandWeapon and getLeftHandWeapon: the first item of the unit's inventory in the hand.</summary>
    private BattleItem? HandWeapon(BattleUnit unit, string hand)
    {
        foreach (var item in OrderedInventoryOf(unit))
            if (item.Slot == hand) return item;
        return null;
    }

    /// <summary>
    /// BattleUnit::getMainHandWeapon(quickest, needAmmo, reactions): the weapon of the hand that is loaded; with two, the one with the
    /// cheaper snap shot (the quickest one, else the active hand for a player's unit, else a hostile unit's other hand), a blaster first
    /// for a non-player; with none, a special firearm.
    /// </summary>
    internal BattleItem? MainHandWeapon(BattleUnit unit, bool quickest = true, bool needAmmo = true, bool reactions = false)
    {
        var right = HandWeapon(unit, RightHand);
        var left = HandWeapon(unit, LeftHand);
        if (right is null || needAmmo && !HaveAnyAmmo(right)) right = null;
        if (left is null || needAmmo && !HaveAnyAmmo(left)) left = null;
        if (reactions && unit.Faction == BattleFaction.Player)
        {
            if (unit.ReactionsDisabledForRightHand) right = null;
            if (unit.ReactionsDisabledForLeftHand) left = null;
        }
        if (right is not null && left is null) return right;
        if (right is null && left is not null) return left;
        if (right is null)
        {
            // The AI may also use a special weapon, when both hands are empty: the first special firearm.
            return SpecialWeapons(unit).FirstOrDefault(special => special.Rule.BattleType == RuntimeBattleItem.FirearmBattleType);
        }
        var timeRight = unit.ActionCost(right.BattleRule.ActionCosts, BattleActionType.SnapShot).Time;
        var timeLeft = unit.ActionCost(left!.BattleRule.ActionCosts, BattleActionType.SnapShot).Time;
        // getActiveHand: the active hand's weapon, else the left one, else the right one.
        var active = unit.ActiveHand == RightHand ? right : left;
        if (!quickest && unit.Faction != BattleFaction.Player)
        {
            if (CurrentWaypoints(right) != 0) return right;
            if (CurrentWaypoints(left) != 0) return left;
        }
        if (timeLeft <= 0 && timeRight > 0) return right;
        if (timeRight <= 0 && timeLeft > 0) return left;
        if (timeLeft >= timeRight)
            return quickest ? right : unit.Faction == BattleFaction.Player ? active : left;
        return quickest ? left : unit.Faction == BattleFaction.Player ? active : right;
    }

    /// <summary>
    /// <c>BattlescapeGame::checkReservedTU</c>, the player's side: whether the unit can spend <paramref name="timeUnits"/> and
    /// <paramref name="energy"/> and still keep the time units reserved for its weapon (<see cref="TimeUnitsReserved"/>: auto falls back to
    /// snap, snap to aimed, aimed to none) and for kneeling (<see cref="KneelReserved"/>, when the armor allows it and the unit
    /// stands). A unit of another side than the one acting, or any neutral unit, only needs the time units. The warning a refusal shows is
    /// classified; its text belongs to the client. The hostile side's reserve is a percentage of the statistic by the AI's reserve mode
    /// (<see cref="BattleAiState.Reserve"/>). <paramref name="reserved"/> replaces the saved reserve (the path preview's temporary auto shot reserve).
    /// </summary>
    internal ReservedTimeUnitsResult CheckReservedTimeUnits(BattleUnit unit, int timeUnits, int energy, bool justChecking, int? reserved = null)
    {
        var reserve = reserved ?? TimeUnitsReserved;
        ArgumentNullException.ThrowIfNull(unit);
        var cost = new BattleActionCost(unit)
        {
            Type = (BattleActionType)reserve,
            Weapon = MainHandWeapon(unit, quickest: false),
        };
        if (Side != unit.Faction || Side == BattleFaction.Neutral) return new(timeUnits <= unit.TimeUnits);
        if (Side == BattleFaction.Hostile)
        {
            // The aliens reserve time units as a percentage of their statistic, by the AI's reserve mode, rather than enough for a single action.
            if (unit.Ai is { } ai) cost.Type = ai.Reserve;
            cost.UpdateTimeUnits(RequiredRules);
            cost.Energy += energy;
            cost.Time = timeUnits;
            switch (cost.Type)
            {
                case BattleActionType.SnapShot: cost.Time += unit.Stats.TimeUnits / 3; break;
                case BattleActionType.AutoShot: cost.Time += unit.Stats.TimeUnits / 5 * 2; break;
                case BattleActionType.AimedShot: cost.Time += unit.Stats.TimeUnits / 2; break;
            }
            return new(cost.Time <= 0 || cost.HaveTimeUnits());
        }

        cost.UpdateTimeUnits(RequiredRules);
        // If the weapon has no autoshot, reserve for a snap shot; likewise from snap to aimed.
        if (cost.Time == 0 && cost.Type == BattleActionType.AutoShot)
        {
            cost.Type = BattleActionType.SnapShot;
            cost.UpdateTimeUnits(RequiredRules);
        }
        if (cost.Time == 0 && cost.Type == BattleActionType.SnapShot)
        {
            cost.Type = BattleActionType.AimedShot;
            cost.UpdateTimeUnits(RequiredRules);
        }
        var kneel = ReservedKneelCost(unit);
        // No aimed shot either: reserve nothing, or only the kneel.
        if (cost.Time == 0 && cost.Type == BattleActionType.AimedShot)
        {
            if (kneel > 0) cost.Type = BattleActionType.Kneel;
            else return new(true);
        }
        cost.Time += kneel;

        // The unit has less than the reserve needs: nothing can be reserved.
        if (!cost.HaveTimeUnits() && !justChecking) return new(true);

        cost.Time += timeUnits;
        cost.Energy += energy;
        if ((cost.Type != BattleActionType.None || KneelReserved) && !cost.HaveTimeUnits())
        {
            if (justChecking) return new(false, ReservedTimeUnitsWarning.Silent);
            if (kneel != 0)
                return new(false, cost.Type == BattleActionType.Kneel ? ReservedTimeUnitsWarning.Kneeling : ReservedTimeUnitsWarning.KneelingAndFiring);
            return new(false, (BattleActionType)reserve switch
            {
                BattleActionType.SnapShot => ReservedTimeUnitsWarning.SnapShot,
                BattleActionType.AutoShot => ReservedTimeUnitsWarning.AutoShot,
                BattleActionType.AimedShot => ReservedTimeUnitsWarning.AimedShot,
                _ => ReservedTimeUnitsWarning.Silent,
            });
        }
        return new(true);
    }
}
