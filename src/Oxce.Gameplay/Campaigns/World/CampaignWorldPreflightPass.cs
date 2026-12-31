using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private readonly WorldPreflightPass _pass = new();

    private bool TryDailyResearchProjection(out DailyResearchStockForecast forecast)
    {
        if (_pass.DailyResearchProjection is null)
        {
            // This pure operation has its own million-step bound and chooses no
            // random reward. Failed/uncertain projections never authorize effects.
            long work = 0;
            _pass.DailyResearchProjectionSupported = campaign.ResearchPreflight.TryForecastDailyWorldStocks(
                ref work, out var daily);
            _pass.DailyResearchProjection = daily;
            _pass.DailyResearchProjectionWork = work;
        }
        forecast = _pass.DailyResearchProjection;
        return _pass.DailyResearchProjectionSupported;
    }

    /// <summary>
    /// Scratch state of one world preflight pass: pure forecasts, proofs and work counters read by
    /// later checks in the same pass. None of it is persisted,
    /// and time handlers do not depend on it. A new forecast belongs here, with its reset in the
    /// matching <c>Begin</c> method, so no pass can observe a value left over from an earlier tick.
    /// Reusable buffers retain their capacity across passes; forecasts keep their existing lazy
    /// allocations.
    /// </summary>
    private sealed class WorldPreflightPass
    {
        // Reset by BeginWorld, when the world preflight starts.

        // Research known to be complete after this tick's daily progress: one pure projection per pass.
        public DailyResearchStockForecast? DailyResearchProjection;
        public bool DailyResearchProjectionSupported;
        public long DailyResearchProjectionWork;
        public readonly Dictionary<(string Deployment, int Id, CampaignTimeTrigger Trigger), bool> SiteExpiryForecast = [];

        /// <summary>Set when a retargeting input forecast met a case it cannot bound (S14); BeginWorld clears it, not BeginHunting.</summary>
        public bool RetargetingInputsUnproven;

        // Reset by BeginHunting, when the hunting and escort forecasts start later in the pass.

        public readonly List<WorldHuntCraft> HuntingCandidates = [];
        public readonly Dictionary<CampaignState.CraftState, HuntingCraftFacts> HuntingFacts =
            new(ReferenceEqualityComparer.Instance);
        public Dictionary<(string TypeId, int Id), CraftLogisticsState>? HuntingCraftForecast;
        public Dictionary<int, List<CampaignState.CraftState>>? HuntingCraftSources;

        /// <summary>Starts a world preflight pass.</summary>
        public void BeginWorld()
        {
            RetargetingInputsUnproven = false;
            DailyResearchProjection = null;
            DailyResearchProjectionSupported = false;
            DailyResearchProjectionWork = 0;
            SiteExpiryForecast.Clear();
        }

        /// <summary>Starts the hunting and escort forecasts of the current pass.</summary>
        public void BeginHunting()
        {
            HuntingCandidates.Clear();
            HuntingFacts.Clear();
            HuntingCraftForecast = null;
            HuntingCraftSources = null;
        }
    }
}
