using Oxce.Mods.Rulesets.Runtime;
using Oxce.Mods.Rulesets.CampaignStart;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private static bool CompletesInfiltration(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule, RuntimeMissionWave wave) =>
        rule.Objective == RuntimeMissionObjective.Infiltration &&
        mission.NextWave + 1 == rule.Waves.Count && (ulong)mission.NextUfoCounter + 1 >= wave.UfoCount;

    private bool Eligible(CampaignState.CountryState country, RuntimeRegionRule region) =>
        WorldInfiltration.CanInfiltrate(country.Pact, country.NewPact, country.CancelPact) &&
        WorldGeometry.InsideRegion(region, new(campaign.Content.RuntimeRules.Countries[country.Rule].Value.LabelLongitude,
            campaign.Content.RuntimeRules.Countries[country.Rule].Value.LabelLatitude));

    private void CompleteInfiltration(AlienMissionSnapshot mission, RuntimeAlienMissionRule rule)
    {
        var rules = campaign.Content.RuntimeRules;
        var region = rules.Regions.GetRequiredValue(mission.RegionId);
        foreach (var country in WorldInfiltration.CountryOrder(campaign.CountryStates,
            rules.Campaign.InfiltrateRandomCountryInTheRegion, campaign.Random))
        {
            if (!Eligible(country, region)) continue;
            var selection = rules.Campaign.BuildInfiltrationBaseCloseToTheCountry
                ? WorldInfiltration.SelectCountry(rules, rule, rules.Countries[country.Rule].Value, campaign.Random)
                : WorldInfiltration.SelectRegion(rules, rule, region, campaign.Random);
            if (selection is not { } selected) continue;
            // Country::setNewPact does not sign the pact or execute an event.
            country.NewPact = true;
            country.CancelPact = false;
            SpawnMissionAlienBase(mission, rule, selected.Deployment, selected.Position,
                rules.Countries.GetExternalId(country.Rule));
            break;
        }
    }
}
