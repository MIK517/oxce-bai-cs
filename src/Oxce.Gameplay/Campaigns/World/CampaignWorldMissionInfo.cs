namespace Oxce.Gameplay.Campaigns.World;

/// <summary>An armor that a mission's starting condition names. <paramref name="ArticleId"/> is its article in the Ufopaedia, "" for a name that is no armor's.</summary>
public sealed record MissionArmorView(string ArmorId, string ArticleId);

/// <summary>
/// What <c>BriefingLightState</c> tells of a mission before anybody flies there: its deployment as the title, the text (<c>alertDescription</c>), the briefing's palette and background, and which armors its starting
/// condition forbids or allows. <paramref name="Armors"/> is null when it names none, and empty when the player knows none of those that it names.
/// </summary>
public sealed record MissionInfoView(string Title, string Description, int Palette, string Background, bool ArmorsForbidden, IReadOnlyList<MissionArmorView>? Armors);

/// <summary>The information on a mission that the window of its target opens (<c>TargetInfoState::btnInfoClick</c>).</summary>
public interface ICampaignMissionInfoQuery
{
    /// <summary>Null when the mod has no such deployment.</summary>
    MissionInfoView? QueryMissionInfo(string deploymentId);
}

internal sealed partial class CampaignWorld : ICampaignMissionInfoQuery
{
    /// <summary><c>BriefingLightState</c>'s constructor and <c>checkStartingCondition</c>.</summary>
    public MissionInfoView? QueryMissionInfo(string deploymentId) => campaign.Read(() =>
    {
        ArgumentNullException.ThrowIfNull(deploymentId);
        var rules = campaign.Content.RuntimeRules;
        if (!rules.AlienDeployments.TryGet(deploymentId, out var handle)) return null;
        var deployment = rules.AlienDeployments[handle].Value;
        IReadOnlyList<string> named = [];
        var forbidden = false;
        if (rules.StartingConditions.TryGet(deployment.StartingCondition, out var condition))
        {
            var starting = rules.StartingConditions[condition].Value;
            forbidden = starting.ForbiddenArmors.Count != 0;
            named = forbidden ? starting.ForbiddenArmors : starting.AllowedArmors;
        }
        var briefing = deployment.Battle.Briefing;
        return new MissionInfoView(deploymentId, deployment.AlertDescription, briefing.Palette, briefing.Background, forbidden,
            named.Count == 0 ? null : Array.AsReadOnly(named.Select(Armor).Where(static armor => armor.Known).Select(static armor => armor.View).ToArray()));

        (bool Known, MissionArmorView View) Armor(string id)
        {
            var article = rules.Armors.TryGet(id, out var armor) ? rules.Armors[armor].Value.Article : "";
            var name = article.Length != 0 ? article : id;
            var known = rules.Battle.Articles.Contains(name) &&
                (!rules.Battle.ArticleResearch.TryGetValue(name, out var research) || research.IsOpen(campaign.HasCompletedResearch, campaign.DebugModeEnabled));
            return (known, new(id, article));
        }
    });
}
