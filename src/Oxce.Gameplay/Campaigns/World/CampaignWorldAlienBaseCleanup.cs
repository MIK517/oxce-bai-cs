using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private static bool FollowsCraft(WorldTargetReference? target, string type, int id) =>
        target is { Kind: WorldTargetKind.Craft } && target.TypeId == type && target.Id == id;

    private RuntimeAlienMissionRule MissionRule(AlienMissionSnapshot mission) =>
        campaign.Content.RuntimeRules.AlienMissions[
            campaign.Content.RuntimeRules.AlienMissions.GetRequired(mission.RuleId)].Value;

    private bool FollowsAlienBase(WorldTargetReference? target, AlienBaseSnapshot alienBase) =>
        target is { Kind: WorldTargetKind.AlienBase } && target.Id == alienBase.Id &&
        target.TypeId == MarkerName(alienBase.DeploymentId);

    private void DestroyAlienBasesDaily()
    {
        for (var index = 0; index < _alienBases.Count;)
        {
            var alienBase = _alienBases[index];
            var rule = AlienBaseRule(alienBase);
            var id = rule.BaseSelfDestructCodeId;
            if (id.Length != 0 && rule.BaseSelfDestructCode is null)
                throw new UnsupportedTickException("Alien base self-destruction references undefined research.");
            if (id.Length == 0 || !campaign.HasCompletedResearch(id)) { index++; continue; }
            RequireDeletableAlienBase(alienBase);
            ClearAlienBaseLinks(alienBase);
            ReturnAlienBaseCraftFollowers(alienBase);
            _alienBases.RemoveAt(index);
        }
    }

    // Missions and crafts name a base by its marker and id, so another base with both would lose its own (ADR 0045). The
    // reference cannot load a transferred craft that flies to a base: Transfer::load passes no saved game, which Craft::load reads.
    private void RequireDeletableAlienBase(AlienBaseSnapshot alienBase)
    {
        var marker = MarkerName(alienBase.DeploymentId);
        foreach (var other in _alienBases)
            if (!ReferenceEquals(other, alienBase) && other.Id == alienBase.Id && MarkerName(other.DeploymentId) == marker)
                throw new UnsupportedTickException("Alien base self-destruction cannot resolve an ambiguous marker identity.");
        foreach (var owner in campaign.BaseStates)
            foreach (var transfer in owner.Transfers)
                if (!transfer.Delivered && FollowsAlienBase(transfer.Craft?.Logistics.Destination, alienBase))
                    throw new UnsupportedTickException("A transferred craft follows the alien base, which a reference save cannot hold.");
    }

    // Target::~Target runs during deletion, before any later handler can skip craft movement.
    private void ReturnAlienBaseCraftFollowers(AlienBaseSnapshot alienBase)
    {
        var rules = campaign.Content.RuntimeRules;
        foreach (var owner in campaign.BaseStates)
            for (var index = 0; index < owner.Crafts.Count; index++)
            {
                var craft = owner.Crafts[index];
                if (craft.Logistics is not { } state || !FollowsAlienBase(state.Destination, alienBase)) continue;
                if (!CraftLogistics.TryEffectiveSpeedMaximum(rules.Crafts[craft.Rule].Value,
                    state.Weapons, rules, out var speed))
                    throw new UnsupportedTickException(SpeedRangeReason);
                owner.Crafts[index] = craft with { Logistics = SetDestination(state, speed, BaseReference(owner)) with { Status = state.Status } };
            }
    }

    // SavedGame::clearLinksForAlienBase: space missions survive; Earth operations interrupt.
    private void ClearAlienBaseLinks(AlienBaseSnapshot alienBase)
    {
        for (var index = 0; index < _missions.Count; index++)
        {
            var mission = _missions[index];
            if (FollowsAlienBase(mission.AlienBase, alienBase))
                _missions[index] = mission with
                {
                    AlienBase = null,
                    Interrupted = mission.Interrupted ||
                    MissionRule(mission).OperationType != RuntimeMissionOperationType.Space
                };
        }
        if (!campaign.Content.RuntimeRules.Campaign.AllowCountriesToCancelAlienPact || alienBase.PactCountryId.Length == 0) return;
        foreach (var country in campaign.CountryStates)
            if (campaign.Content.RuntimeRules.Countries.GetExternalId(country.Rule) == alienBase.PactCountryId)
            {
                country.CancelPact = country.Pact;
                country.NewPact = false;
                break;
            }
    }
}
