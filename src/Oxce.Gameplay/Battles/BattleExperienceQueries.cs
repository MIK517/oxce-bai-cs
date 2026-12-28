using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>What the battlescape's keys ask of the battle (Phase 8 branch 4 S14): the soldiers' experience and the damage of a strike. Both read the battle and change nothing, its random stream included.</summary>
internal sealed partial class BattleState
{
    /// <summary><c>BattleUnit::hasGainedAnyExperience</c>: throwing counts only with the extended award system.</summary>
    internal static bool HasGainedAnyExperience(BattleUnit unit, RuntimeRuleCatalog rules)
    {
        var experience = unit.Experience;
        return experience.Bravery != 0 || experience.Reactions != 0 || experience.Firing != 0 || experience.PsiSkill != 0 || experience.PsiStrength != 0 || experience.Melee != 0 ||
            rules.Campaign.Combat.ExtendedExperienceAwardSystem && experience.Throwing != 0 || experience.Mana != 0;
    }

    /// <summary>The soldiers of <c>ExperienceOverviewState</c>, of which <c>NoExperienceState</c> and Ctrl and E show those without any experience.</summary>
    internal BattleExperienceView? Experience(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (viewer.Faction != BattleFaction.Player) return null;
        var soldiers = new List<BattleSoldierExperience>();
        var lost = new List<(int, BattlePosition?)>();
        foreach (var unit in Units)
        {
            if (unit.SoldierId is null) continue;
            if (unit.Status is BattleUnitStatus.Dead or BattleUnitStatus.IgnoreMe)
            {
                lost.Add((unit.Id, PlaceOf(unit)));
                continue;
            }
            var gained = unit.Experience;
            soldiers.Add(new(unit.Id, DisplayNameOf(unit).Name, PlaceOf(unit), unit.Faction == Side && !unit.IsOut,
                unit is { OriginalFaction: BattleFaction.Player, IsOut: false } && !HasGainedAnyExperience(unit, RequiredRules))
            {
                Bravery = gained.Bravery,
                Reactions = gained.Reactions,
                Firing = gained.Firing,
                Throwing = gained.Throwing,
                PsiSkill = gained.PsiSkill,
                PsiStrength = gained.PsiStrength,
                Melee = gained.Melee,
                Mana = gained.Mana,
            });
        }
        return new(RequiredRules.Campaign is { Combat.ManaEnabled: true, Debriefing.ManaTrainingPrimary: true }, soldiers.AsReadOnly()) { Lost = lost.AsReadOnly() };

        // The reference tells the place of a soldier under another side's mind control too; here only of one that the viewer sees, as for a carrier (CarrierPosition, ADR 0056).
        BattlePosition? PlaceOf(BattleUnit unit) => unit.Faction == viewer.Faction || IsShownTo(viewer.Faction, unit) ? RestingPosition(unit) : null;
    }

    /// <summary>The weapons of Ctrl and M in <c>BattlescapeState::handle</c>, each by <c>getMeleeDamagePreview</c>.</summary>
    internal IReadOnlyList<BattleMeleePreview>? MeleePreview(BattleResearchGate research, BattleViewer viewer, int unitId)
    {
        ArgumentNullException.ThrowIfNull(research);
        if (ViewersUnitOnTurn(viewer, unitId) is not { } unit) return null;
        var emptyHand = EmptyHandSpecialWeapon(unit);
        // The special button's weapon as it is, also of a type for which the button is not shown.
        var icon = FirstIconWeapon(unit);
        var previews = new List<BattleMeleePreview>();
        foreach (var weapon in new[] { Inventory.HandItem(unit, right: false), Inventory.HandItem(unit, right: true), emptyHand, icon == emptyHand ? null : icon })
            if (weapon is not null) previews.Add(PreviewOf(research, unit, weapon));
        return previews.AsReadOnly();
    }

    private BattleMeleePreview PreviewOf(BattleResearchGate research, BattleUnit unit, BattleItem weapon)
    {
        if (!Discovered(weapon.ItemType)) return new(weapon.ItemType, null, false);
        // The bonus rules get the ammunition of the hit (AttackBonus finds it).
        var attack = new BattleAttack(BattleActionType.Hit, unit, weapon);
        // Anything else than a melee weapon strikes with its butt.
        var (power, damage) = weapon.Rule.BattleType == RuntimeBattleItem.MeleeBattleType ? (PowerBonus(weapon, attack), weapon.Rule.Damage) : (MeleeBonus(weapon, attack), weapon.Rule.MeleeDamage);
        var ranges = RequiredRules.Campaign.Interception;
        return new(weapon.ItemType, (damage.RandomDamage(power, ranges, 1), damage.RandomDamage(power, ranges, 2)), damage.RandomType == RuntimeItemDamageRule.RandomUfoWithTwoDice);

        // Unlike for the cursor's numbers, a weapon without an article is not known.
        bool Discovered(string type) => CampaignLink?.Campaign is { MonthsPassed: -1 } ||
            RequiredRules.Battle.Articles.Contains(type) && (!RequiredRules.Battle.ArticleResearch.TryGetValue(type, out var article) || article.IsOpen(research.IsResearched, research.DebugMode));
    }
}
