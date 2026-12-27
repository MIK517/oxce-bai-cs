using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>What the map's drawing asks of the battle (Phase 8 branch 3 S15): the numbers at the cursor and the marks of what X-COM saw or scanned. Both read the battle and change nothing, its random stream included.</summary>
internal sealed partial class BattleState
{
    /// <summary>TileEngine::psiAttackCalculate's defence of a victim without any of its own, which is all that the cursor counts.</summary>
    private const float BasePsiDefence = 30;

    /// <summary>The text at the cursor of <c>Map::drawTerrain</c> (<c>Map.cpp:1413-1838</c>) in numbers. As in the reference the tile need not be discovered; a unit counts only when the viewer's side is shown it.</summary>
    internal BattleCursorView? CursorView(BattleResearchGate research, BattleViewer viewer, BattleCursorAim aim, BattlePosition target, bool ctrl)
    {
        ArgumentNullException.ThrowIfNull(research);
        ArgumentNullException.ThrowIfNull(aim);
        if (!Enum.IsDefined(aim.Kind) || !Contains(target) || ViewersUnitOnTurn(viewer, aim.UnitId) is not { } unit) return null;
        if (string.IsNullOrEmpty(aim.Skill)) return Answer();
        return OfferedSkill(unit, aim.Skill) is { } skill && (int)AimType(aim.Kind) == skill.TargetMode ? RunSkillAction(unit, skill, Answer) : null;

        BattleCursorView? Answer() => WeaponOf(unit, aim.ItemId) is { } weapon ? CursorAt(research, viewer.Faction, unit, weapon, aim, target, ctrl) : null;
    }

    internal BattleCursorView CursorAt(BattleResearchGate research, BattleFaction side, BattleUnit unit, BattleItem weapon, BattleCursorAim aim, BattlePosition target, bool ctrl)
    {
        var type = AimType(aim.Kind);
        var sight = Sight();
        var unitOnTile = UnitOnTile(Map.TileIndex(target));
        var visible = unitOnTile is not null && IsShownTo(side, unitOnTile);
        var distanceSquared = BattleSight.DistanceSquared(unit, target);
        var numbers = new CursorNumbers(0, 0, BattleCursorColor.Unchanged, CursorDistance(distanceSquared));
        int? chance = null;
        if (Options.RealisticAccuracy)
        {
            numbers = RealisticCursor(unit, weapon, type, target, unitOnTile, visible, sight, distanceSquared, aim.Spray, ctrl);
            if (unitOnTile != unit) chance = numbers.HitChance;
        }
        else if (aim.Kind is not (BattleAimKind.Launch or BattleAimKind.MindControl or BattleAimKind.Panic or BattleAimKind.Use))
        {
            numbers = ClassicCursor(new BattleAimAction(unit, type, weapon, target) { ForceFire = ctrl && Options.ForceFire, CtrlPressed = ctrl }, unitOnTile, visible, sight, distanceSquared);
            chance = numbers.HitChance;
        }

        var view = new BattleCursorView(target, chance, numbers.Color, !IsOutOfRange(weapon, distanceSquared))
        {
            Realistic = Options.RealisticAccuracy,
            Exposure = ctrl ? numbers.Exposure : null,
            ExposureColor = ctrl && numbers.Exposure is not null ? numbers.ExposureColor : BattleCursorColor.Unchanged,
        };
        var psi = weapon.Rule.BattleType == RuntimeBattleItem.PsiAmpBattleType;
        var damageItem = psi || weapon.Rule.BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType ? weapon : AmmoForActionType(weapon, type);
        // The item whose rule tells the damage: the ammunition, or a weapon that needs none for the action.
        var source = !psi && ActionIndex(type) is { } action && weapon.BattleRule.ActionAmmoSlots[action] is >= 0 and < BattleItem.AmmoSlotCount and var slot && BattleInventory.NeedsAmmoForSlot(weapon, slot) ? damageItem : weapon;
        if (source is null || !ArticlesOpen(research, source, weapon)) return view;

        view = view with { NumbersKnown = true };
        var attack = new BattleAttack(type, unit, weapon, damageItem);
        if (psi)
        {
            var distance = MathF.Sqrt(VoxelDistanceSquared(VoxelCorner(unit.RequiredPosition), VoxelCorner(target)));
            view = view with { PsiStrength = (int)(PsiAccuracy(attack) - BasePsiDefence - weapon.BattleRule.Combat.PsiAccuracyRangeReductionAt(distance)) };
            if (aim.Kind != BattleAimKind.Use) return view;
        }
        var powered = weapon.BattleRule.Combat.IgnoreAmmoPower ? weapon : source;
        var power = Math.Max(0, (int)(PowerBonus(powered, attack) - powered.BattleRule.Combat.PowerRangeReductionAt(numbers.Distance * BattleGeometry.VoxelsPerTile)));
        var (damage, ranges) = (source.Rule.Damage, RequiredRules.Campaign.Interception);
        return view with { Damage = (damage.RandomDamage(power, ranges, 1), damage.RandomDamage(power, ranges, 2)), TwoDice = damage.RandomType == RuntimeItemDamageRule.RandomUfoWithTwoDice };

        static BattlePosition VoxelCorner(BattlePosition tile) => new(tile.X * 16, tile.Y * 16, tile.Z * 24);
    }

    /// <summary>Whether the Ufopaedia's articles of both items are open to the player, who then knows their numbers; all are in a battle without a campaign (<c>getMonthsPassed</c> of -1).</summary>
    private bool ArticlesOpen(BattleResearchGate research, BattleItem source, BattleItem weapon)
    {
        return CampaignLink?.Campaign is { MonthsPassed: -1 } || Open(source.ItemType) && Open(weapon.ItemType);

        bool Open(string type) => !RequiredRules.Battle.ArticleResearch.TryGetValue(type, out var article) || article.IsOpen(research.IsResearched, research.DebugMode);
    }

    /// <summary>
    /// The marks of <c>Map.cpp:1998-2056</c>. The reference takes the number of the tile for a condition, so it leaves out the map's first tile, as the port does. A unit that was never spotted has no tile (-1) and a count of 255 turns, so neither
    /// draws it; only a save with a count and no tile would have the reference draw it outside the map, which the port does not.
    /// </summary>
    internal IReadOnlyList<BattleContactMark>? ContactMarks(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (viewer.Faction != BattleFaction.Player || Side != BattleFaction.Player) return null;
        const int player = (int)BattleFaction.Player;
        var marks = new List<BattleContactMark>();
        foreach (var unit in Units)
        {
            if (unit.Faction == BattleFaction.Player || unit.IsOut) continue;
            var spotted = unit.TileLastSpottedBy[player];
            if (spotted > 0 && spotted < Map.TileCount && unit.TurnsSinceSeenBy[player] <= 1)
                marks.Add(new(Map.PositionOf(spotted), false, unit.IsBigUnit, unit.Kneeled, unit.HeightOf(RequiredRules)));
            if (unit.ScannedTurn == Turn && unit.Position is { } at) marks.Add(new(at with { Z = 0 }, true, unit.IsBigUnit, unit.Kneeled, 0));
        }
        return marks;
    }

    /// <summary>What <c>MiniMapView::draw</c> shows for <c>getBughuntMode</c> alone.</summary>
    internal IReadOnlyList<BattleHuntedUnit>? HuntedUnits(BattleViewer viewer)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (viewer.Faction != BattleFaction.Player || !BughuntMode) return null;
        var hunted = new List<BattleHuntedUnit>();
        foreach (var unit in Units)
            if (!unit.IsOut && unit.Position is { } at && !IsShownTo(viewer.Faction, unit)) hunted.Add(new(at, unit.Faction, unit.ArmorSize));
        return hunted;
    }
}
