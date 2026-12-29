using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>What a unit answers the player with (Phase 8 branch 5 S12). The rules' lists are the unit's from its making on in the reference; here they are looked up when a client asks.</summary>
internal sealed partial class BattleState
{
    /// <summary>
    /// <c>BattleUnit::prepareUnitResponseSounds</c>: the lists of the soldier's name with its stat string, if one of the four has it, and then no others; else the soldier's or unit's own, which the armor's replaces when it has any.
    /// </summary>
    internal IReadOnlyList<int>? UnitResponses(BattleViewer viewer, int unitId, BattleUnitResponse response)
    {
        if (!Enum.IsDefined(viewer.Faction)) throw new ArgumentOutOfRangeException(nameof(viewer));
        if (!Enum.IsDefined(response)) throw new ArgumentOutOfRangeException(nameof(response));
        // (Also a unit that is out by now: it answered when it was sent into the fire that felled it.)
        if (UnitById(unitId) is not { } unit || unit.Faction != viewer.Faction) return null;
        var rules = RequiredRules.Battle;
        if (!rules.Responses.Enabled) return [];
        var index = (int)response;
        // A unit that is no soldier has no name there.
        var name = unit.SoldierId is { } id && CampaignLink?.SoldierOf(id) is { } soldier ? SoldierNames.WithStats(soldier, RequiredRules, StatStringPsi()) : "";
        if (rules.Responses.ByName.TryGetValue(name, out var named)) return named[index] ?? [];
        var female = unit.Gender == FemaleGender;
        if (ArmorOf(unit).Presentation.Responses[index].For(female) is { Count: > 0 } worn) return worn;
        return unit.SoldierId is null ? unit.UnitRule?.Responses[index] ?? [] : rules.Equipment.SoldierResponses.GetValueOrDefault(unit.UnitType)?[index].For(female) ?? [];
    }
}
