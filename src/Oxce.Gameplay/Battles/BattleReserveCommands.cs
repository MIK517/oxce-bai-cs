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

    /// <summary><c>btnPersonalLightingClick</c>, which asks for no unit (<c>allowButtons</c>), so any of the sender's names it.</summary>
    internal CampaignReason? SetPersonalLight(int unitId, bool on)
    {
        if (Sender(unitId, out _) is { } refusal) return refusal;
        if (Field.PersonalLighting == on) return null;
        TogglePersonalLighting();
        MarkChanged();
        return null;
    }

    /// <summary>What <c>Map::Map</c> starts with: the night vision and the brightness, each from the campaign, the battle or nowhere by its option.</summary>
    internal BattleMapVision KeptMapVision => new(
        Options.ToggleNightVisionType switch
        {
            2 => CampaignLink?.MapVision.NightVision ?? false,
            1 => ToggleNightVision,
            _ => false,
        },
        Options.ToggleBrightnessType switch
        {
            2 => CampaignLink?.MapVision.Brightness ?? 0,
            1 => ToggleBrightness,
            _ => 0,
        });

    /// <summary><c>Map::persistToggles</c>.</summary>
    internal CampaignReason? KeepMapVision(int unitId, BattleMapVision vision)
    {
        if (Sender(unitId, out _) is { } refusal) return refusal;
        if (vision.Brightness is < 0 or >= BrightnessModes) return BattleSelectionReasons.VisionUnknown;
        var before = KeptMapVision;
        if (CampaignLink is { } link)
        {
            var kept = link.MapVision;
            if (Options.ToggleNightVisionType == 2) kept = kept with { NightVision = vision.NightVision };
            if (Options.ToggleBrightnessType == 2) kept = kept with { Brightness = vision.Brightness };
            link.MapVision = kept;
        }
        if (Options.ToggleNightVisionType == 1) ToggleNightVision = vision.NightVision;
        if (Options.ToggleBrightnessType == 1) ToggleBrightness = vision.Brightness;
        // BattleOverview.Vision answers it, wherever it is kept.
        if (KeptMapVision != before) MarkChanged();
        return null;
    }

    /// <summary>The modes of <c>Map::toggleDebugVisionMode</c>.</summary>
    private const int BrightnessModes = 3;

    /// <summary>The states of a unit's custom marker, with none.</summary>
    private const int Markers = 5;

    /// <summary>BattlescapeState::handle's Alt and C.</summary>
    internal CampaignReason? MarkUnit(int unitId, BattlePosition position)
    {
        if (Sender(unitId, out _) is { } refusal) return refusal;
        if (!Map.Contains(position) || Field.OverlappingUnit(Map.TileIndex(position)) is not { IsOut: false } unit || unit.Faction != Side) return BattleSelectionReasons.UnitUnknown;
        unit.CustomMarker = (unit.CustomMarker + 1) % Markers;
        MarkChanged();
        Events.Add(new UnitMarked(unit.Id, unit.CustomMarker));
        return null;
    }

    /// <summary>BattlescapeState::handle's Ctrl, Shift and Del, for the units that the sender plays.</summary>
    internal CampaignReason? ClearAllTimeUnits(int unitId)
    {
        if (Sender(unitId, out var sender) is { } refusal) return refusal;
        foreach (var unit in _units)
        {
            if (unit.Faction != Side || unit.IsOut || unit.Controller != sender!.Controller) continue;
            unit.TimeUnits = 0;
            Events.Add(new TimeUnitsCleared(unit.Id));
        }
        MarkChanged();
        return null;
    }

    /// <summary>A unit that only names the slot a command comes from: any of the side on turn, even one that is out (as for <see cref="SetReserve"/>).</summary>
    private CampaignReason? Sender(int unitId, out BattleUnit? unit)
    {
        unit = null;
        if (SelectionAvailable() is { } closed) return closed;
        if (UnitById(unitId) is not { } found || found.Faction != Side) return BattleSelectionReasons.UnitUnknown;
        unit = found;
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
        var icon = FirstIconWeapon(unit);
        return icon is not null && icon.Rule.BattleType is not (RuntimeBattleItem.NoneBattleType or RuntimeBattleItem.AmmoBattleType or RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType or RuntimeBattleItem.FlareBattleType or RuntimeBattleItem.CorpseBattleType) ? icon : null;
    }

    private BattleItem? FirstIconWeapon(BattleUnit unit) => SpecialWeapons(unit).FirstOrDefault(static special => special.BattleRule.Combat.SpecialIconSprite != -1);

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
