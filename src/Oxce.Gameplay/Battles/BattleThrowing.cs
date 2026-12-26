using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// Throwing and priming (Phase 7 branch 5 S8): the fuse rules of a thrown item (<c>BattleItem::fuseThrowEvent</c>, <c>RuleItem::getFuseTimerDefault</c>), and
/// <c>BattlescapeGame::handleNonTargetAction</c>'s priming and unpriming with the menu's offer of them. The throw itself is <see cref="ThrowAction"/> and the throw branches of
/// <c>ProjectileFlyBState</c> (in <c>BattleShooting.cs</c>). Under <c>instantPrime</c> a fuse to set is primed for this turn (<see cref="BattleOptions.FuseTypeOf"/>).
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>BattleFuseType BFT_INSTANT; BFT_NONE is <c>NoFuseType</c> and BFT_SET -1.</summary>
    private const int InstantFuseType = -2;

    internal const int SetFuseType = -1;
    internal const int MaximumFuseTurns = 24;

    /// <summary>The largest fixed fuse (<c>RuleItem::getFuseTimerDefault</c> of a fuse type below 64): a priming skill primes with any value the action can hold.</summary>
    private const int MaximumFixedFuseTurns = 63;

    /// <summary>RuleItem::getFuseTimerDefault: a fixed fuse is its value, a settable or instant one 0, none -1 (cannot be primed).</summary>
    internal static int FuseTimerDefault(RuntimeBattleItem rule)
    {
        if (rule.FuseType is >= 0 and < 64) return rule.FuseType;
        return rule.FuseType is SetFuseType or InstantFuseType ? 0 : -1;
    }

    /// <summary>
    /// BattleItem::fuseThrowEvent: a throw trigger enables the fuse (an item with no fuse type starts it at 0); an item whose fuse then runs at 0 explodes when it lands if its
    /// trigger says so (<c>throwExplode</c>, or by default a grenade with an instant fuse, any grenade under <c>battleInstantGrenade</c>), with the item's <c>specialChance</c>.
    /// </summary>
    internal bool FuseThrowEvent(BattleItem item)
    {
        var rule = item.BattleRule;
        var trigger = rule.FuseTrigger;
        if (trigger.ThrowTrigger)
        {
            if (rule.FuseType == NoFuseType)
            {
                item.FuseEnabled = true;
                item.FuseTimer = 0;
            }
            else if (item.FuseTimer >= 0)
            {
                item.FuseEnabled = true;
            }
        }

        if (!item.FuseEnabled || item.FuseTimer != 0) return false;
        var explodes = trigger.ThrowExplode || trigger.DefaultBehavior && item.Rule.BattleType == RuntimeBattleItem.GrenadeBattleType
            && (Options.InstantGrenade || rule.FuseType == InstantFuseType);
        return explodes && RandomPercent(rule.Combat.SpecialChance);
    }

    /// <summary>
    /// ActionMenuState's priming lines: an item with a fuse offers the priming while its timer is -1 (with a prime cost), the unpriming otherwise (with an unprime cost
    /// and name); a psi weapon the unit has no skill for, and a mana weapon without the feature, offer neither.
    /// </summary>
    internal bool WeaponOffersPrime(BattleResearchGate research, BattleUnit unit, BattleItem weapon, bool prime)
    {
        var rule = weapon.BattleRule;
        if (!WeaponShoots(research, unit, weapon) || rule.FuseType == NoFuseType) return false;
        if (prime != (weapon.FuseTimer == -1)) return false;
        // ActionMenuState.cpp:110: only the menu asks for the unprime name; the cost's own readers (inventory, itemDropInventory) do not.
        if (!prime && rule.UnprimeActionName.Length == 0) return false;
        return rule.ActionCosts.Of(prime ? RuntimeItemActionCosts.Prime : RuntimeItemActionCosts.Unprime).Cost.Time > 0;
    }

    /// <summary>The event of an item that was primed or unprimed from the action menu or by a skill, with the sound that <c>handleNonTargetAction</c> plays without a place.</summary>
    internal ICampaignEvent PrimingOf(int unitId, BattleItem item, bool prime, int fuse)
    {
        var look = item.BattleRule.Presentation;
        var sound = SoundAt(DrawSound(prime ? look.PrimeSounds : look.UnprimeSounds), null);
        return prime ? new ItemPrimed(unitId, item.Id, fuse) { Sound = sound } : new ItemUnprimed(unitId, item.Id) { Sound = sound };
    }

    /// <summary>
    /// <c>ActionMenuState::handleAction</c> then <c>handleNonTargetAction</c> for <c>BA_PRIME</c> and <c>BA_UNPRIME</c>: the item is in the unit's hand, the menu offers the
    /// action, the research and <c>canUseWeapon</c> allow it, the time units are paid, and the fuse is set (for a settable fuse the <paramref name="turns"/> the player chose, for
    /// any other the item's default) or cleared. The unit's light moves with a flare, and the sight around it is updated.
    /// </summary>
    internal CampaignReason? PrimeAction(BattleResearchGate research, int unitId, int itemId, bool prime, int turns, out int fuse)
    {
        ArgumentNullException.ThrowIfNull(research);
        fuse = -1;
        if (SelectionUnit(unitId, out var found) is { } closed) return closed;
        var unit = found!;
        if (unit.Position is null) return BattleSelectionReasons.UnitUnknown;
        if (WeaponOf(unit, itemId) is not { } weapon) return BattleAttackReasons.WeaponUnavailable;
        if (!WeaponOffersPrime(research, unit, weapon, prime)) return BattlePrimeReasons.NotOffered;
        var type = prime ? BattleActionType.Prime : BattleActionType.Unprime;
        var usable = CanUseWeapon(research, weapon, unit, false, type);
        if (!usable.Usable) return BattleAttackReasons.ForMessage(usable.Message);

        var rule = weapon.BattleRule;
        if (prime)
        {
            // Only a settable fuse is bounded by the menu's 24 buttons; any other type primes for its default (a fixed fuse may be up to 63).
            if (Options.FuseTypeOf(rule) == SetFuseType)
            {
                fuse = turns;
                if (fuse is < 0 or >= MaximumFuseTurns) return BattlePrimeReasons.TurnsInvalid;
            }
            else
            {
                // A fuse type the reference reads as -1 (ActionMenuState.cpp:333) is not primed: no cost, no message.
                fuse = FuseTimerDefault(rule);
                if (fuse < 0) return BattlePrimeReasons.FuseTypeUnknown;
            }
        }
        var cost = BattleActionCost.For(RequiredRules, type, unit, weapon);
        if (cost.Shortfall() is var shortfall && shortfall != BattleActionShortfall.None) return BattleAttackReasons.ForMessage(ShortfallMessage(shortfall));
        unit.SpendCost(cost);
        weapon.SetFuseTimer(prime ? fuse : -1, rule);
        var position = unit.RequiredPosition;
        Field.CalculateLighting(BattleLightLayer.Units, position);
        var sight = Sight();
        sight.CalculateFov(position, VisibilityUpdateRange(weapon), updateTiles: false);
        // handleNonTargetAction ends with updateSoldierInfo: the selected unit, on X-COM's turn, sees its tiles and units afresh; the priming unit of X-COM's faction stands in for the selection,
        // which is client state (ADR 0037; see the walk's step, branch audit C-L3).
        if (unit.Faction == BattleFaction.Player) sight.CalculateFov(unit);
        MarkChanged();
        return null;
    }
}
