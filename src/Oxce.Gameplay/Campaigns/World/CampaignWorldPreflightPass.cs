using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns.World;

internal sealed partial class CampaignWorld
{
    private readonly WorldPreflightPass _pass = new();

    private IReadOnlySet<string> GuaranteedDailyResearch() =>
        _pass.GuaranteedDailyResearch ??= TryDailyResearchProjection(out var daily)
            ? daily.CompletedResearch!
            : campaign.ResearchPreflight.GuaranteedResearchAfterDailyProgress();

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
    /// later checks in the same pass and by the craft-movement preflight. None of it is persisted,
    /// and time handlers do not depend on it. A new forecast belongs here, with its reset in the
    /// matching <c>Begin</c> method, so no pass can observe a value left over from an earlier tick.
    /// Reusable buffers retain their capacity across passes; forecasts keep their existing lazy
    /// allocations.
    /// </summary>
    private sealed class WorldPreflightPass
    {
        // Reset by BeginWorld, when the world preflight starts.

        // GuaranteedDailyResearch when a daily mission interruption or alien base self-destruction
        // depends on it, otherwise null; missions are projected through it after daily progress.
        public IReadOnlySet<string>? DailyResearchForecast;
        public DailyResearchStockForecast? DailyResearchProjection;
        public bool DailyResearchProjectionSupported;
        public long DailyResearchProjectionWork;
        public HashSet<(string Deployment, int Id)>? PossibleDailyBaseDeletions;
        public HashSet<int>? PossibleDailyMissionInterruptions;
        public HashSet<int>? PossibleDailySupplySourceLoss;
        public Dictionary<int, AlienMissionSnapshot>? MissionCounterForecast;
        public CampaignState.MissionResearchForecast? SiteResearchForecast;
        public Dictionary<(string Deployment, int Id), IReadOnlySet<string>>? SiteResearchAfterSite;
        public Dictionary<(AlienMissionSnapshot Mission, RuleHandle<AlienDeploymentRuleFamily> Deployment), IReadOnlySet<string>>? SiteResearchAfterBirth;
        public readonly Dictionary<(string Deployment, int Id, CampaignTimeTrigger Trigger), bool> SiteExpiryForecast = [];
        public List<(AlienMissionSnapshot Mission, bool Hunting)>? GeneratedWaveMissions;
        public HashSet<(int Source, string Deployment, string Mission)>? DailyGeneratedWaveProofs;
        public HashSet<(int Source, string Deployment, string Mission)>? HuntingGeneratedWaveProofs;
        public bool CollectHuntingGeneratedWaves;
        public int NewFlyingHunterBirths;
        public long HuntingRetargetWorkBound;
        public long EscortMissionLookupActors;
        public bool? NewHunterHasNoTarget;
        public CampaignTimeTrigger NewbornHighestTrigger;
        public List<CustomCounterChange>? SiteBirthIdChanges;
        public int ObjectiveBaseBirths;
        public HashSet<CampaignState.CountryState>? InfiltrationCountries;
        public int PactBaseBirths;
        public Dictionary<string, int>? PactBaseMarkerBirths;
        public int ObjectiveBasesBeforeHunting;
        public int ObjectiveBaseHuntingMissions;
        public List<(IReadOnlyList<SpawnArea> Positions, int Points, WorldTargetReference? Source, bool Hunting)>? ObjectiveBaseScores;
        public List<CustomCounterChange>? SiteBirthExpiryIncreases;
        public List<CustomCounterChange>? SiteBirthExpiryDecreases;
        public List<CustomCounterForecast>? SiteConversionCounterForecast;
        public List<CustomCounterForecast>? BeforeHuntingSiteCounterForecast;
        public HashSet<string>? EarlyLiveWorldMarkers;
        // Research known to be complete after this tick's daily progress. One pure projection per
        // pass, shared by every daily check of both world and craft-movement preflights.
        public IReadOnlySet<string>? GuaranteedDailyResearch;
        public HashSet<int>? SuppressedUfoSites;
        // Target::getDistance from a UFO to its destination, memoized by the exact bits of both
        // coordinates. Distance is a pure function of those four values, so an entry can never be
        // stale; re-projected UFOs (retarget, suppression, escort target updates) simply produce other
        // keys. Keys hold no references, so per-tick projections are not kept alive across a GC. The
        // world preflight clears the table when it starts, bounding it to one pass; the craft-movement
        // preflight later in the same pass reuses the entries. Only distances are cached, never an
        // outcome that depends on pass-local forecasts. UFOs stored in SharedFlights keep their
        // distance there instead, so a craft pursuing one computes it again.
        public readonly Dictionary<(long, long, long, long), double> UfoDestinationDistances = [];
        // Shared flight projection of each saved UFO (ADR 0033), by list index. Only the UFO
        // movement, site conversion and half-hour steps read it, between the point where the
        // hunting and new-leader forecasts are final and the flight fuel step; SharedFlightsReady
        // marks that window. An entry belongs to the saved snapshot it was computed from, and
        // hunting or escorting UFOs are never stored because later steps can still extend the
        // forecasts their projection reads.
        public bool SharedFlightsReady;
        // A hunter-killer may attack its craft this tick, which stops the craft pass (ufoIsAttacking).
        public bool HunterAttackForecast;
        public SharedFlight[]? SharedFlights;

        // Reset by BeginHunting, when hunting and escort forecasts start later in the pass. The
        // checks that run before it never read these values.
        public Dictionary<int, UfoSnapshot>? RetargetForecast;

        /// <summary>Set when a retargeting input forecast met a case it cannot bound (S14); BeginWorld clears it, not BeginHunting.</summary>
        public bool RetargetingInputsUnproven;

        /// <summary>The first UFO movement case the forecast left to a shadow run (S15); BeginWorld clears it.</summary>
        public string? UfoMovementUnproven;

        /// <summary>The first wave case the forecast left to a shadow run (S15e); BeginWorld clears it.</summary>
        public string? UfoWaveUnproven;

        /// <summary>Set when a base or site marker shares an identity counter with UFOs or missions (S16b); BeginWorld clears it.</summary>
        public string? SharedMarkerIdentity;
        /// <summary>Set when the research forecast of the tick's sites cannot follow a case (S16d); BeginWorld clears it.</summary>
        public string? SiteResearchUnproven;
        public readonly List<WorldHuntCraft> HuntingCandidates = [];
        public readonly Dictionary<CampaignState.CraftState, HuntingCraftFacts> HuntingFacts =
            new(ReferenceEqualityComparer.Instance);
        public Dictionary<int, UfoSnapshot>? NewLeaderFlightForecast;
        public HashSet<int>? InexactNewLeaderFlights;
        public int PossibleHuntMarkerIds;
        public bool ArrivalLossFollowerScanRequired;
        public long HuntingForecastWork;
        public long UfoWaypointLandWork;
        public Dictionary<(string TypeId, int Id), CraftLogisticsState>? HuntingCraftForecast;
        public Dictionary<int, List<CampaignState.CraftState>>? HuntingCraftSources;
        public long? BaseHuntingCraftPopulationBound;
        public IReadOnlySet<string>? BaseHuntingCraftRemovalTypes;
        public readonly HashSet<NewbornHuntingProof> NewbornNoTargetProofs = [];
        public readonly HashSet<NewbornHuntingProof> NewbornSafeHuntingProofs = [];
        public List<WorldPosition>? EscortFlightPositions;
        public (UfoSnapshot? Source, UfoSnapshot? Projected)[]? EscortFlightTargets;
        public int EscortFlightEndIndex;

        /// <summary>Starts a world preflight pass.</summary>
        public void BeginWorld(CampaignTimeTrigger highest)
        {
            ArrivalLossFollowerScanRequired = false;
            RetargetingInputsUnproven = false;
            UfoMovementUnproven = null;
            UfoWaveUnproven = null;
            SharedMarkerIdentity = null;
            SiteResearchUnproven = null;
            UfoDestinationDistances.Clear();
            DailyResearchForecast = null;
            DailyResearchProjection = null;
            DailyResearchProjectionSupported = false;
            DailyResearchProjectionWork = 0;
            PossibleDailyBaseDeletions = null;
            PossibleDailyMissionInterruptions = null;
            PossibleDailySupplySourceLoss = null;
            MissionCounterForecast = null;
            SiteResearchForecast = null;
            SiteResearchAfterSite = null;
            SiteResearchAfterBirth = null;
            SiteExpiryForecast.Clear();
            GeneratedWaveMissions = null;
            DailyGeneratedWaveProofs = null;
            HuntingGeneratedWaveProofs = null;
            CollectHuntingGeneratedWaves = false;
            NewFlyingHunterBirths = 0;
            HuntingRetargetWorkBound = 0;
            EscortMissionLookupActors = 0;
            NewHunterHasNoTarget = null;
            NewbornHighestTrigger = highest;
            SiteBirthIdChanges = null;
            ObjectiveBaseBirths = 0;
            InfiltrationCountries = null;
            PactBaseBirths = 0;
            PactBaseMarkerBirths = null;
            ObjectiveBasesBeforeHunting = 0;
            ObjectiveBaseHuntingMissions = 0;
            ObjectiveBaseScores = null;
            SiteBirthExpiryIncreases = null;
            SiteBirthExpiryDecreases = null;
            SiteConversionCounterForecast = null;
            BeforeHuntingSiteCounterForecast = null;
            EarlyLiveWorldMarkers = null;
            GuaranteedDailyResearch = null;
            SuppressedUfoSites = null;
            SharedFlightsReady = false;
            HunterAttackForecast = false;
            ResetSharedFlights();
        }

        /// <summary>Drops every shared flight projection. Stored projections never read the escort
        /// flight cache, so a suppressed site conversion does not invalidate them.</summary>
        public void ResetSharedFlights()
        {
            if (SharedFlights is { } flights) Array.Clear(flights);
        }

        /// <summary>Starts the hunting and escort forecasts of the current pass.</summary>
        public void BeginHunting()
        {
            RetargetForecast = null;
            HuntingCandidates.Clear();
            HuntingFacts.Clear();
            NewLeaderFlightForecast = null;
            InexactNewLeaderFlights = null;
            PossibleHuntMarkerIds = 0;
            HuntingForecastWork = 0;
            UfoWaypointLandWork = 0;
            HuntingCraftForecast = null;
            HuntingCraftSources = null;
            BaseHuntingCraftPopulationBound = null;
            BaseHuntingCraftRemovalTypes = null;
            NewbornNoTargetProofs.Clear();
            NewbornSafeHuntingProofs.Clear();
            ResetEscortFlight();
        }

        /// <summary>
        /// Invalidates the ordered escort flight cache. Also called inside a pass when a forecast
        /// changes an earlier actor's flight outcome (a suppressed site conversion).
        /// </summary>
        public void ResetEscortFlight()
        {
            EscortFlightPositions?.Clear();
            if (EscortFlightTargets is { } cached) Array.Clear(cached);
            EscortFlightEndIndex = int.MaxValue;
        }
    }

    /// <summary>A saved UFO, its flight projection and the distance to the projected destination
    /// (NaN without a destination).</summary>
    private struct SharedFlight
    {
        public UfoSnapshot? Source;
        public UfoSnapshot Projected;
        public double Distance;
    }
}
