namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// What the debriefing's units loop changes on the geoscape soldiers (Phase 7 branch 7 S5a): <c>SavedGame::getSoldier</c> finds a soldier at a base or in the memorial, and the
/// loop changes his counters, armor and recovery wherever he is. <c>BattleDebriefing</c> decides what changes.
/// </summary>
public sealed partial class CampaignState
{
    /// <summary>
    /// Changes the personal state of the soldier with the ID, at a base or else in the memorial (<c>SavedGame::getSoldier</c> looks in both). Returns false when no soldier
    /// with a personal state has the ID.
    /// </summary>
    internal bool ChangeSoldier(int soldierId, Func<SoldierPersonalState, SoldierPersonalState> change)
    {
        foreach (var owner in _bases)
            for (var index = 0; index < owner.Soldiers.Count; index++)
                if (owner.Soldiers[index] is { Personal: { } personal } soldier && soldier.Id == soldierId)
                {
                    owner.Soldiers[index] = soldier with { Personal = change(personal) };
                    return true;
                }
        for (var index = 0; index < _deadSoldiers.Count; index++)
            if (_deadSoldiers[index].Soldier is { Personal: { } personal } soldier && soldier.Id == soldierId)
            {
                _deadSoldiers[index] = _deadSoldiers[index] with { Soldier = soldier with { Personal = change(personal) } };
                return true;
            }
        return false;
    }

    /// <summary>
    /// The debriefing's clean-up of the armor backups (<c>DebriefingState.cpp:2196-2214</c>): each soldier of the base wears again the armor a starting condition replaced, else the one the
    /// environment transformed, and keeps no backup.
    /// </summary>
    internal static void RestoreBackupArmors(BaseState owner)
    {
        for (var index = 0; index < owner.Soldiers.Count; index++)
        {
            if (owner.Soldiers[index] is not { Personal: { } personal } soldier) continue;
            var armor = personal.ReplacedArmor.Length != 0 ? personal.ReplacedArmor : personal.TransformedArmor.Length != 0 ? personal.TransformedArmor : personal.Armor;
            owner.Soldiers[index] = soldier with { Personal = personal with { Armor = armor, ReplacedArmor = "", TransformedArmor = "" } };
        }
    }

    /// <summary>
    /// <c>SavedGame::killSoldier(true, soldier)</c> in the debriefing: a soldier at a base goes to the memorial in his rule's default armor (no cause: the debriefing's
    /// kill is for the soldier whose death the battle missed, or who was left behind); one in the memorial already (killed in the battle) is only put back in that armor, with
    /// no replaced or transformed armor, as the reference's call does before it finds no base for him.
    /// </summary>
    internal void KillSoldierInDebriefing(int soldierId)
    {
        foreach (var owner in _bases)
            foreach (var soldier in owner.Soldiers)
                if (soldier.Id == soldierId)
                {
                    KillSoldier(owner, soldier);
                    return;
                }
        var rules = _content.RuntimeRules;
        for (var index = 0; index < _deadSoldiers.Count; index++)
            if (_deadSoldiers[index].Soldier is { Personal: { } personal } soldier && soldier.Id == soldierId)
            {
                var armor = rules.Armors.GetExternalId(rules.Soldiers.GetRequiredValue(soldier.RuleId).Armor);
                _deadSoldiers[index] = _deadSoldiers[index] with
                {
                    Soldier = soldier with { Personal = personal with { Armor = armor, ReplacedArmor = "", TransformedArmor = "" } },
                };
                return;
            }
    }
}
