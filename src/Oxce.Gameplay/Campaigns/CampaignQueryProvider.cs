namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The typed read-only queries a host publishes beyond <see cref="ICampaignQuery"/> (world, landings, funding, battle and so on),
/// so a client built from a session handle reads them without holding the campaign (ADR 0037, audit B1).
/// </summary>
public interface ICampaignQueryProvider
{
    /// <summary>The query published through <typeparamref name="TQuery"/>, or null when the host has none.</summary>
    TQuery? GetQuery<TQuery>() where TQuery : class;
}

public sealed partial class CampaignState : ICampaignQueryProvider
{
    /// <summary>
    /// The campaign publishes its readiness and research queries through a read-only adapter (never itself, so a client cannot reach
    /// the campaign or its command target through a query), the rest through its capabilities.
    /// </summary>
    TQuery? ICampaignQueryProvider.GetQuery<TQuery>() where TQuery : class => GetQuery<TQuery>() ?? new PublishedQueries(this) as TQuery;

    /// <summary>The queries the campaign itself answers, and nothing else of it.</summary>
    private sealed class PublishedQueries(CampaignState campaign) : ICampaignReadinessQuery, ICampaignResearchProductionQuery
    {
        public CampaignBaseReadiness QueryReadiness(int baseId) => campaign.QueryReadiness(baseId);

        public IReadOnlyList<CampaignBaseSite> QueryBaseSites(bool startingBase) => campaign.QueryBaseSites(startingBase);

        public CampaignBaseSite QueryBaseSite(double longitude, double latitude, bool startingBase = false) =>
            campaign.QueryBaseSite(longitude, latitude, startingBase);

        public string? QueryNewBaseRestriction() => campaign.QueryNewBaseRestriction();

        public IReadOnlyList<CampaignFacilityChoice> QueryAccessLifts(bool fakeUnderwater) => campaign.QueryAccessLifts(fakeUnderwater);

        public CampaignBaseManagement QueryBaseManagement(int baseId) => campaign.QueryBaseManagement(baseId);

        public CampaignResearchProduction QueryResearchProduction(int baseId) => campaign.QueryResearchProduction(baseId);

        public bool QueryResearched(string id) => campaign.QueryResearched(id);
    }
}
