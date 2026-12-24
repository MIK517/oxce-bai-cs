using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Battles;

internal sealed partial class BattleState
{
    private static BattleReserveKind ReserveKindOf(int reserved) => (BattleActionType)reserved switch
    {
        BattleActionType.SnapShot => BattleReserveKind.SnapShot,
        BattleActionType.AimedShot => BattleReserveKind.AimedShot,
        BattleActionType.AutoShot => BattleReserveKind.AutoShot,
        _ => BattleReserveKind.None,
    };

    internal BattleReserveKind ReserveKind => ReserveKindOf(TimeUnitsReserved);

    /// <summary>
    /// Sets the saved reserve (<c>setTUReserved</c>) or flips the kneel one (<c>setKneelReserved</c>). The reference needs no selected unit (<c>allowButtons</c> checks the side, busy and
    /// projectiles), so the unit only names the sending slot: any unit of the side on turn, even one that is out.
    /// </summary>
    internal CampaignReason? SetReserve(int unitId, BattleReserveKind? kind, out bool saved)
    {
        saved = false;
        if (SelectionAvailable() is { } closed) return closed;
        var unit = UnitById(unitId);
        if (unit is null || unit.Faction != Side) return BattleSelectionReasons.UnitUnknown;
        saved = WritesSavedSelection(unit);
        if (!saved) return null;
        if (kind is { } chosen)
            TimeUnitsReserved = (int)(chosen switch
            {
                BattleReserveKind.SnapShot => BattleActionType.SnapShot,
                BattleReserveKind.AimedShot => BattleActionType.AimedShot,
                BattleReserveKind.AutoShot => BattleActionType.AutoShot,
                _ => BattleActionType.None,
            });
        else KneelReserved = !KneelReserved;
        MarkChanged();
        return null;
    }

    /// <summary>
    /// <c>btnStatsClick</c>'s right button (<c>SavedBattleGame::setNameDisplay</c>): the soldiers' names or their callsigns, for the whole battle and saved with it. It needs a selected
    /// unit in X-COM's turn (<c>playableUnitSelected</c>), whose soldiers alone have either.
    /// </summary>
    internal CampaignReason? SetNameDisplay(int unitId, bool names)
    {
        if (SelectionUnit(unitId, out _) is { } refusal) return refusal;
        NameDisplay = names;
        MarkChanged();
        return null;
    }

    /// <summary><c>btnZeroTUsClick</c>: <c>BattleUnit::clearTimeUnits</c> on a live unit of the side on turn (the button needs a selected unit; the command names it).</summary>
    internal CampaignReason? ClearTimeUnitsOf(int unitId)
    {
        if (SelectionUnit(unitId, out var unit) is { } refusal) return refusal;
        unit!.TimeUnits = 0;
        MarkChanged();
        return null;
    }

    /// <summary>BattleUnit::toggleRightHandForReactions and toggleLeftHandForReactions for a live unit of the side on turn.</summary>
    internal CampaignReason? ToggleHandForReactions(int unitId, bool rightHand, bool ctrl, out BattleUnit? changed)
    {
        changed = null;
        if (SelectionUnit(unitId, out var unit) is { } refusal) return refusal;
        var hand = rightHand ? RightHand : LeftHand;
        var disabled = rightHand ? unit!.ReactionsDisabledForRightHand : unit!.ReactionsDisabledForLeftHand;
        if (unit.PreferredHandForReactions == hand) unit.PreferredHandForReactions = "";
        else if (!ctrl) unit.PreferredHandForReactions = hand;
        disabled = ctrl && !disabled;
        if (rightHand) unit.ReactionsDisabledForRightHand = disabled;
        else unit.ReactionsDisabledForLeftHand = disabled;
        MarkChanged();
        changed = unit;
        return null;
    }

    /// <summary>
    /// BattleUnit::getSpecialIconWeapon: the first special weapon whose rule has a special icon sprite, and <c>updateUiButton</c>'s filter on it: its battle type is not none, ammo, grenade,
    /// proximity grenade, flare or corpse (the first icon weapon only: a later one of a usable type does not take its place).
    /// </summary>
    internal BattleItem? SpecialIconWeapon(BattleUnit unit)
    {
        var icon = SpecialWeapons(unit).FirstOrDefault(special => special.BattleRule.Combat.SpecialIconSprite != -1);
        return icon is not null && icon.Rule.BattleType is not (RuntimeBattleItem.NoneBattleType or RuntimeBattleItem.AmmoBattleType or RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType or RuntimeBattleItem.FlareBattleType or RuntimeBattleItem.CorpseBattleType) ? icon : null;
    }

    /// <summary>
    /// <c>BattleUnit::skillMenuCheck</c> (Phase 7 branch 6 S15): the soldier has a skill whose bonuses it has, that costs time units or mana, and whose psi skill it has; worked out when the unit was made.
    /// </summary>
    internal static bool HasSkills(BattleUnit unit) => unit.SkillMenuCheck;

    /// <summary>
    /// The special weapon an empty hand's button opens: the first of the melee, psi amp, firearm, medikit, scanner and mind probe special weapons that uses an empty hand
    /// (<c>btnRightHandItemClick</c>'s loop; the reference's <c>BT_NONE</c> candidates never match). With <paramref name="shown"/> it is <c>drawHandsItems</c>' loop, which also needs <c>specialUseEmptyHandShow</c>.
    /// </summary>
    internal BattleItem? EmptyHandSpecialWeapon(BattleUnit unit, bool shown = false) => FirstEmptyHandSpecialWeapon(unit, HandButtonEmptyHandTypes, shown);

    /// <summary>The battle types <see cref="EmptyHandSpecialWeapon"/> looks at, in order.</summary>
    private static readonly int[] HandButtonEmptyHandTypes =
    [
        RuntimeBattleItem.MeleeBattleType, RuntimeBattleItem.PsiAmpBattleType, RuntimeBattleItem.FirearmBattleType, RuntimeBattleItem.MedikitBattleType,
        RuntimeBattleItem.ScannerBattleType, RuntimeBattleItem.MindProbeBattleType,
    ];

    /// <summary>Sets the active hand of a live unit of the side on turn (<c>setActiveRightHand</c>, <c>setActiveLeftHand</c>).</summary>
    internal CampaignReason? SetActiveHand(int unitId, bool rightHand)
    {
        if (SelectionUnit(unitId, out var unit) is { } refusal) return refusal;
        var hand = rightHand ? "STR_RIGHT_HAND" : "STR_LEFT_HAND";
        if (unit!.ActiveHand == hand) return null;
        unit.ActiveHand = hand;
        MarkChanged();
        return null;
    }
}
