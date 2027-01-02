using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

internal interface ICampaignCraftFuelStock
{
    void Refund(int baseId, RuleHandle<ItemRuleFamily> item, int quantity);
}

public sealed partial class CampaignState : ICampaignCraftFuelStock
{
    internal ICampaignCraftFuelStock CraftFuelStock => _handlers.Operation<ICampaignCraftFuelStock>();

    void ICampaignCraftFuelStock.Refund(int baseId, RuleHandle<ItemRuleFamily> item, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        ChangeServiceStock(_bases.Single(owner => owner.Id == baseId), item, quantity);
    }

    private void RegisterCraftServicing(CampaignCapabilityRegistry registry)
    {
        registry.Operation<ICampaignCraftFuelStock>(this);
        registry.Timed(CampaignTimeTrigger.OneHour, CampaignTimeOrder.HourCraftServicing, "craft servicing", ServiceCraftsHourly);
        registry.Timed(CampaignTimeTrigger.ThirtyMinutes, CampaignTimeOrder.ThirtyMinutesRefuel, "craft refuelling", RefuelCrafts);
    }

    /// <summary>
    /// What the readiness screen says of values that servicing cannot use, of every craft and facility as it stands. A tick checks
    /// them only where it uses them (ADR 0058).
    /// </summary>
    private string? ServiceLimitation()
    {
        foreach (var owner in _bases)
        {
            foreach (var craft in owner.Crafts)
            {
                var state = craft.Logistics;
                var rule = _content.RuntimeRules.Crafts[craft.Rule].Value;
                if (rule.RepairRate < 0 || rule.RefuelRate < 0 || (long)state.Fuel + rule.RefuelRate > int.MaxValue)
                    return StrategicLimitReasons.CraftServiceRateRange;
                if (!CraftLogistics.TryEffectiveServiceCapacities(rule, state.Weapons, _content.RuntimeRules, out var effective))
                    return StrategicLimitReasons.CraftServiceCapacityRange;
                foreach (var weapon in state.Weapons.OfType<CraftWeaponSnapshot>())
                {
                    var weaponRule = _content.RuntimeRules.CraftWeapons.GetRequiredValue(weapon.RuleId);
                    var clipSize = weaponRule.Clip.Length == 0 ? 0 : _content.RuntimeRules.Items.GetRequiredValue(weaponRule.Clip).ClipSize;
                    // More rounds than the maximum are legal: CraftWeapon::load does not clamp, only setAmmo does.
                    if (weaponRule.RearmRate < 0 || weaponRule.AmmoMaximum < 0 ||
                        (long)weapon.Ammo + weaponRule.RearmRate > int.MaxValue || (long)weaponRule.AmmoMaximum + Math.Max(0, clipSize - 1) > int.MaxValue)
                        return StrategicLimitReasons.CraftWeaponServiceValuesRange;
                }
                if (effective!.FuelMaximum < 0 ||
                    (long)state.Shield + rule.ShieldRechargeAtBase is < int.MinValue or > int.MaxValue ||
                    (long)state.Fuel + rule.RefuelRate - effective.FuelMaximum + state.ExcessFuel > int.MaxValue)
                    return StrategicLimitReasons.CraftServiceCapacityRange;
            }
            foreach (var facility in owner.Facilities)
                if (_content.RuntimeRules.Facilities[facility.Rule].Value.RearmRate < 0 || facility.Ammo < 0)
                    return "Facility service values cannot be negative.";
        }
        return null;
    }

    private void ServiceCraftsHourly(TimeEffects effects)
    {
        foreach (var owner in _bases)
        {
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                var state = craft.Logistics;
                var rule = _content.RuntimeRules.Crafts[craft.Rule].Value;
                if (state.Status == "STR_REPAIRS") state = CraftServicing.Repair(state, rule);
                else if (state.Status == "STR_REARMING")
                {
                    var stores = owner.Items.ToDictionary(p => _content.RuntimeRules.Items.GetExternalId(p.Key), p => p.Value, StringComparer.Ordinal);
                    var result = CraftServicing.Rearm(state, _content.RuntimeRules, stores, _random);
                    state = result.State;
                    if (result.ClipsUsed != 0) ChangeServiceStock(owner, _content.RuntimeRules.Items.GetRequired(result.Clip), -result.ClipsUsed);
                    if (result.MissingAmmo) effects.Notify(new CraftArrivalServiceMessage(owner.Id,
                        _content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id, "STR_NOT_ENOUGH_ITEM_TO_REARM_CRAFT_AT_BASE")
                    { ItemId = result.Clip });
                }
                var shieldMaximum = CraftLogistics.EffectiveShieldMaximum(rule, state.Weapons, _content.RuntimeRules);
                if (shieldMaximum > 0 && state.Status != "STR_OUT")
                    state = state with { Shield = Math.Clamp(checked(state.Shield + rule.ShieldRechargeAtBase), 0, shieldMaximum) };
                owner.Crafts[index] = craft with { Logistics = state };
            }
        }
        foreach (var owner in _bases)
        {
            for (var index = 0; index < owner.Facilities.Count; index++)
            {
                var facility = owner.Facilities[index];
                var rule = _content.RuntimeRules.Facilities[facility.Rule].Value;
                var result = FacilityServicing.Rearm(facility.Ammo, rule.AmmoMaximum, rule.RearmRate,
                    facility.BuildTime, facility.AmmoMissingReported, rule.AmmoItem is not null,
                    rule.AmmoItem is { } stockItem ? owner.Items.GetValueOrDefault(stockItem) : 0);
                if (rule.AmmoItem is { } item && result.Used != 0) TakeFromStores(owner, item, result.Used);
                if (result.Notify) effects.Notify(new FacilityServiceMessage(owner.Id, facility.X, facility.Y,
                    "STR_NOT_ENOUGH_ITEM_TO_REARM_FACILITY_AT_BASE")
                {
                    ItemId = rule.AmmoItem is { } ammo ? _content.RuntimeRules.Items.GetExternalId(ammo) : string.Empty,
                    FacilityRuleId = _content.RuntimeRules.Facilities.GetExternalId(facility.Rule),
                });
                if (facility.Ammo == result.Ammo && facility.AmmoMissingReported == result.MissingReported) continue;
                owner.Facilities[index] = facility with { Ammo = result.Ammo, AmmoMissingReported = result.MissingReported };
            }
        }
    }

    private static void ChangeServiceStock(BaseState owner, RuleHandle<ItemRuleFamily> item, int change)
    {
        var quantity = checked(owner.Items.GetValueOrDefault(item) + change);
        // An event may have left the stock below 0, where a refund is added all the same.
        if (change < 0 && quantity < 0) throw new InvalidDataException("Maintenance cannot consume unavailable stock.");
        if (quantity == 0) owner.Items.Remove(item); else owner.Items[item] = quantity;
    }
}

public sealed record FacilityServiceMessage(int BaseId, int X, int Y, string Message) : ICampaignEvent
{
    /// <summary>The missing ammunition item and the facility rule the message names.</summary>
    public string ItemId { get; init; } = string.Empty;
    public string FacilityRuleId { get; init; } = string.Empty;
}
