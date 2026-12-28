using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// What the battle's items and options give the lighting (<see cref="BattleField"/>, which computes it): the personal light's toggle and where it is kept
/// (<c>togglePersonalLighting</c>), the glow of flares and of burning bodies.
/// </summary>
internal sealed partial class BattleState
{
    /// <summary>TileEngine.cpp's unitFireLightPowerStunned: the light of a burning unit lying as an item.</summary>
    private const int StunnedFireLightPower = 10;

    internal const int NoFuseType = -3;

    /// <summary>
    /// TileEngine::TileEngine's personal light: the battle's saved toggle under <c>oxceTogglePersonalLightType</c> 1, the campaign's under 2
    /// (<paramref name="campaignToggle"/>, null for a battle without a campaign, which keeps the light on), on under any other value.
    /// </summary>
    internal void StartPersonalLighting(int toggleType, bool? campaignToggle) =>
        Field.PersonalLighting = toggleType switch
        {
            2 => campaignToggle ?? true,
            1 => TogglePersonalLight,
            _ => true,
        };

    /// <summary>
    /// TileEngine::togglePersonalLighting: the soldiers' personal light goes on or off, kept with the battle under <c>oxceTogglePersonalLightType</c> 1 (the default), with the
    /// campaign under 2 (through the link) and nowhere under any other value; the units' light is recomputed, then every unit's field of view (a unit sees others by their
    /// tiles' light).
    /// </summary>
    internal void TogglePersonalLighting()
    {
        var on = !Field.PersonalLighting;
        if (Options.TogglePersonalLightType == 2)
        {
            if (CampaignLink is { } link) link.TogglePersonalLight = on;
        }
        else if (Options.TogglePersonalLightType == 1) TogglePersonalLight = on;
        Field.PersonalLighting = on;
        Events.Add(new PersonalLightToggled(on));
        Field.CalculateLighting(BattleLightLayer.Units);
        Field.RecalculateFov();
    }

    /// <summary>
    /// BattleItem::getGlow and getGlowRange: a flare glows while it has no fuse to wait for or its fuse is running; its range is its power
    /// bonus (<c>getPowerBonus</c>: the item's damage bonus over its power) as the unit the item is the body of, else the unit that carried it
    /// last, would get it. A damage bonus written as code runs on the hooks (Phase 7 branch 8 S5).
    /// Null when the item does not glow.
    /// </summary>
    internal int? GlowRange(BattleItem item) => Glows(item) ? FlareRange(item, item.Rule, item.BattleRule) : null;

    /// <summary>BattleItem::getGlow alone: the predicate, without the range (which evaluates the damage bonus).</summary>
    internal static bool Glows(BattleItem item)
    {
        if (!item.HasRule || item.Rule.BattleType != RuntimeBattleItem.FlareBattleType) return false;
        var equipment = item.BattleRule;
        return equipment.FuseTrigger.DefaultBehavior && equipment.FuseType == NoFuseType || item.FuseEnabled && item.FuseTimer >= 0;
    }

    private int FlareRange(BattleItem item, RuntimeItemRule rule, RuntimeBattleItem equipment)
    {
        var owner = item.CorpseUnitId ?? item.PreviousOwnerUnitId;
        var holder = owner is { } id ? UnitById(id) : null;
        // BattleItem::getGlowRange: the attack is {none, owner, the flare, the flare}.
        return AttackBonus(BattleStatBonusKind.Damage, item.ItemType, equipment.Combat.StatBonuses.Damage, holder, item, BattleActionType.None, rule.Power, item);
    }

    /// <summary>BattleItem::getVisibilityUpdateRange: a flare's glow range (whether or not it glows now), else 1.</summary>
    private int VisibilityUpdateRange(BattleItem item)
    {
        if (!item.HasRule) return 1;
        var rule = item.Rule;
        return rule.BattleType == RuntimeBattleItem.FlareBattleType ? FlareRange(item, rule, item.BattleRule) : 1;
    }

    /// <summary>The item is the body of a unit that burns (a stunned unit lying as an item).</summary>
    private bool IsBurningBody(BattleItem item) => item.CorpseUnitId is { } corpse && UnitById(corpse) is { Fire: not 0 };

    /// <summary>The light an item gives: a glowing flare's range and the fire of a burning unit's body (0 for neither).</summary>
    int IBattleFieldInput.ItemLight(BattleItem item) => LightOf(item);

    /// <summary>The light of what a unit holds in its hands, as <see cref="IBattleFieldInput.ItemLight"/> gives it for each.</summary>
    int IBattleFieldInput.HeldLight(BattleUnit unit)
    {
        var light = 0;
        foreach (var weapon in (ReadOnlySpan<BattleItem?>)[HandWeapon(unit, LeftHand), HandWeapon(unit, RightHand)])
            if (weapon is not null) light = Math.Max(light, LightOf(weapon));
        return light;
    }

    private int LightOf(BattleItem item) => Math.Max(Math.Max(GlowRange(item) ?? 0, 0), IsBurningBody(item) ? StunnedFireLightPower : 0);
}
