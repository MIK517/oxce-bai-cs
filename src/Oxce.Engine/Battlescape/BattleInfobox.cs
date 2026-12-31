using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The infobox of an event: <c>handlePanickingUnit</c>'s, <c>UnitDieBState::think</c>'s and <c>BattlescapeGame::psiAttackMessage</c>'s. An empty text is a short pause.</summary>
/// <param name="Text">The message, with the language's line breaks.</param>
/// <param name="NeedsOk">Only its button closes it (<c>InfoboxOKState</c>).</param>
/// <param name="CenterOn">Where the camera goes before it opens (<c>handlePanickingUnit</c>); null leaves it.</param>
public sealed record BattleInfobox(string Text, bool NeedsOk = false, BattlePosition? CenterOn = null)
{
    /// <summary>The infobox of the event, or null for one that has none.</summary>
    /// <param name="raised">The event, as the viewer sees it.</param>
    /// <param name="localize">The strings, with the language's line breaks.</param>
    /// <param name="hideUnseenPanics">The option <c>noAlienPanicMessages</c>: the panic of a unit that the viewer does not see is a pause when it has a sound, else nothing.</param>
    public static BattleInfobox? Of(ICampaignEvent raised, Func<string, string> localize, bool hideUnseenPanics = false)
    {
        ArgumentNullException.ThrowIfNull(localize);
        return raised switch
        {
            UnitPanicked { Seen: false } unseen when hideUnseenPanics => unseen.Sound is not null ? new("") : null,
            UnitPanicked panicked => new(OfUnit(panicked.Berserk ? "STR_HAS_GONE_BERSERK" : "STR_HAS_PANICKED", panicked.UnitId, panicked.UnitType, panicked.Name, panicked.Gender), CenterOn: panicked.Position),
            UnitCasualtyNoticed noticed => new(OfUnit(noticed.Notice switch
            {
                BattleCasualtyNotice.FatalWound => "STR_HAS_DIED_FROM_A_FATAL_WOUND",
                BattleCasualtyNotice.Unconscious => "STR_HAS_BECOME_UNCONSCIOUS",
                _ => "STR_HAS_BEEN_KILLED",
            }, noticed.UnitId, noticed.UnitType, noticed.Name, noticed.Gender), NeedsOk: noticed.Notice != BattleCasualtyNotice.Killed),
            PsiAttackNoticed psi => new(psi.Notice switch
            {
                BattlePsiNotice.AlienControl => OfUnit("STR_IS_UNDER_ALIEN_CONTROL", psi.UnitId, psi.UnitType, psi.Name, psi.Gender),
                BattlePsiNotice.MoraleAttack => localize("STR_MORALE_ATTACK_SUCCESSFUL"),
                BattlePsiNotice.MindControlToCivilian => localize("STR_MIND_CONTROL_SUCCESSFUL_ALT"),
                _ => localize("STR_MIND_CONTROL_SUCCESSFUL"),
            }),
            _ => null,
        };

        // The string's form for the unit's gender with its name at the {0}: the localized type of one that is no soldier, a soldier's name, or its ID in a battle that no campaign named.
        string OfUnit(string id, int unitId, string unitType, string soldier, int gender)
        {
            var name = unitType.Length != 0 ? localize(unitType) : soldier.Length != 0 ? soldier : PortStrings.Get(localize, "PORT_UNNAMED_UNIT", unitId);
            var template = localize($"{id}_{(gender == 1 ? "FEMALE" : "MALE")}");
            return template.Contains("{0}", StringComparison.Ordinal) ? template.Replace("{0}", name, StringComparison.Ordinal) : $"{name} {template}";
        }
    }
}
