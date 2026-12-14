namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The campaign forecasts' work budgets and the reasons that several forecasts share when a budget or a bound is reached.
/// The world's globe-scaled budgets are <c>CampaignWorld.MaximumWorldWork</c> and its siblings, all built on
/// <see cref="Budget"/>.
/// </summary>
internal static class ForecastLimits
{
    /// <summary>Work one campaign forecast pass may spend before it marks the tick (ADR 0048, part 1).</summary>
    public static long Work => Budget(1_000_000);

    /// <summary>
    /// The eligible arc, mission or event scripts one month's scheduling forecast takes (audit S1-M1). The reference caps
    /// none of them; the forecast's work grows with the count, so it is a budget, lifted on a promoted shadow, and the
    /// execution seams compare with the same value.
    /// </summary>
    internal static long ScriptCountBudget => Budget(4096);

    private static readonly AsyncLocal<long> WorkBoundDivisorOnThisFlow = new();
    private static readonly AsyncLocal<bool> UnbudgetedOnThisFlow = new();

    /// <summary>
    /// Test-only (audit ST1, ADR 0048): every forecast work budget is divided by this in the current async flow, so a
    /// test can drive a real campaign past its budgets (the day then completes by promotion). One by default.
    /// </summary>
    internal static long WorkBoundDivisor
    {
        get => WorkBoundDivisorOnThisFlow.Value;
        set => WorkBoundDivisorOnThisFlow.Value = value;
    }

    /// <summary>
    /// True while a promoted tick runs on its shadow (ADR 0048, part 1): the shadow's execution reads the pass its forecasts
    /// build, so each budget is lifted to <see cref="UnbudgetedCeiling"/> times its bound and the forecasts run to
    /// completion on any save the budgets were sized for. Past that ceiling the shadow refuses the tick with the budget's
    /// sentence. Execution bounds (literal limits on identities, populations and loops) are not budgets and still apply.
    /// </summary>
    internal static bool Unbudgeted
    {
        get => UnbudgetedOnThisFlow.Value;
        set => UnbudgetedOnThisFlow.Value = value;
    }

    /// <summary>
    /// How many times its bound a budget allows while <see cref="Unbudgeted"/> (audit S1-H1, S1-M3). The ceiling keeps two
    /// cases a refusal rather than a defect or a stall: a charge that is a product of save and rule values (a craft
    /// population of requested units times a produced quantity reaches 2^62), and the proof-style forecasts whose work is
    /// not execution's (the region proof scans a rectangle's boundary grid against every region area where execution locates
    /// one point; the spawn land search; the research branch enumeration). The largest bound, 10^10, times this stays far
    /// below the range, so a sum of a charge and a budget cannot overflow.
    /// </summary>
    internal const long UnbudgetedCeiling = 1_000;

    private static readonly AsyncLocal<long?> UnbudgetedCeilingOnThisFlow = new();

    /// <summary>Test-only: replaces <see cref="UnbudgetedCeiling"/> in the current async flow (zero exhausts every budget on a shadow too).</summary>
    internal static long? UnbudgetedCeilingOverride
    {
        get => UnbudgetedCeilingOnThisFlow.Value;
        set => UnbudgetedCeilingOnThisFlow.Value = value;
    }

    /// <summary>
    /// A forecast work budget: the bound as <see cref="WorkBoundDivisor"/> divides it, or, while <see cref="Unbudgeted"/>,
    /// the bound times <see cref="UnbudgetedCeiling"/> (the divisor does not apply there).
    /// </summary>
    internal static long Budget(long bound) =>
        Unbudgeted ? bound * (UnbudgetedCeilingOverride ?? UnbudgetedCeiling) : WorkBoundDivisor > 1 ? bound / WorkBoundDivisor : bound;

    /// <summary>
    /// Runs <paramref name="check"/> with the budgets lifted, as a promoted shadow runs them: for a one-off check whose
    /// execution follows at once and does the same work (the battle debriefing's research grant, audit S1-M2).
    /// </summary>
    internal static T RunUnbudgeted<T>(Func<T> check)
    {
        var budgeted = !Unbudgeted;
        Unbudgeted = true;
        try { return check(); }
        finally { if (budgeted) Unbudgeted = false; }
    }

    /// <summary>
    /// Every reason a forecast returns when it exhausts a work budget (ADR 0048, part 1): the tick preflight takes one as a
    /// mark, stops checking, and the tick is promoted. <c>tools/generate-refusal-inventory.py</c> reads this list into the
    /// inventory's mark class. The one work-limit sentence left out, <c>CampaignWorld.WaveWorkReason</c>, is an execution
    /// bound: an endless infiltration whose waves all spawn at once never ends in the reference.
    /// </summary>
    internal static readonly IReadOnlySet<string> BudgetMarkReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        AlienMissionActivityForecastsWork, AlienMissionLandSelectionWork, AlienMissionSpawnGeometryWork, ArcScriptsWork,
        BaseObjectiveCreationWork, CraftFlightFuelRefundsWork, CraftProductionIdForecastsWork, CraftProductionWork,
        CraftTargetRemovalWork, DestroyedUfoCleanupWork, DestroyedUfoFollowerCleanupWork, DirectMissionSiteCreationWork,
        EventScriptsWork, InfiltrationCountrySearchWork, MissionOperationBaseCreationWork, MissionResearchDiscoveryWork,
        MissionScriptsWork, MissionSiteActivityForecastsWork, MissionSiteMarkerForecastsWork, NewBaseHuntingRegionForecastsWork,
        NewUfoEscortSelectionWork, ProductionArrivalsWork, RandomProductionHistoryWork, ResearchDiaryForecastsWork,
        ResearchRecoveryWork, ResearchScoreForecastsWork, SoldierProductionWork, UfoRetargetingWork,
        UfoSiteConversionWork, UfoWaypointLandSelectionWork, AggressiveRetaliationBaseSelectionWork, AlienBaseActivityAndSightChecksWork,
        AlienBaseMonthlyProcessingWork, AlienMissionSourceBaseLookupsWork, ArrivalItemReuseWork, BaseObjectivePatrolDiscoveryWork,
        ConditionalUfoEscortArrivalWork, CraftFlightFuelChecksWork, DestroyedUfoCleanupWithNewWavesWork, MissionScriptBaseTargetingWork,
        MissionSiteCustomCounterForecastsWork, MissionSiteDespawnChecksWork, MissionSiteFollowerLookupsWork, MissionSiteResearchUfoLinkChecksWork,
        MissionSiteUfoFollowerRepairWork, NewUfoEscortMovementWork, NewUfoEscortOriginForecastsWork, NewUfoRetargetingWork,
        ProductionAccountingWork, ProductionStaffingWork, ResearchCustomCountersWork, RetaliationMissionCleanupWork,
        RetaliationTargetSelectionWork, UfoArrivalFollowerChecksWork, UfoEscortMovementWork, UfoOperationBaseLookupWork,
        UfoRetargetingWithGeneratedMissionsWork, UfoTakeoffTargetLookupWork,
    };

    private static readonly AsyncLocal<long> BudgetMarksOnThisFlow = new();
    private static readonly AsyncLocal<string?> LastBudgetMarkOnThisFlow = new();

    /// <summary>Test-only: tick preflights in the current async flow that stopped at an exhausted budget.</summary>
    internal static long BudgetMarks => BudgetMarksOnThisFlow.Value;

    private static readonly AsyncLocal<long> StageBudgetMarksOnThisFlow = new();

    /// <summary>Test-only: of <see cref="BudgetMarks"/>, those a stage recheck found and that promoted their whole tick.</summary>
    internal static long StageBudgetMarks => StageBudgetMarksOnThisFlow.Value;

    internal static void CountStageBudgetMark() => StageBudgetMarksOnThisFlow.Value++;

    /// <summary>Test-only: the budget the last of <see cref="BudgetMarks"/> stopped at.</summary>
    internal static string? LastBudgetMark => LastBudgetMarkOnThisFlow.Value;

    internal static void CountBudgetMark(string reason)
    {
        BudgetMarksOnThisFlow.Value++;
        LastBudgetMarkOnThisFlow.Value = reason;
    }

    /// <summary>True when <paramref name="reason"/> is an exhausted forecast budget (<see cref="BudgetMarkReasons"/>).</summary>
    internal static bool IsBudgetMark(string reason) => BudgetMarkReasons.Contains(reason);

    public const string AlienBaseMissionWeightsRange = "Alien base mission weights exceed the supported range.";
    public const string AlienMissionActivityForecastsWork = "Alien mission activity forecasts exceed the supported work limit.";
    public const string AlienMissionIdsOrPopulationLimit = "Alien mission IDs or population exceed the supported limit.";
    public const string AlienMissionLandSelectionWork = "Alien mission land selection exceeds the supported work limit.";
    public const string AlienMissionSpawnGeometryWork = "Alien mission spawn geometry exceeds the supported work limit.";
    public const string ArcScriptsWork = "Arc scripts exceed the supported work limit.";
    public const string BaseObjectiveCreationWork = "Base objective creation exceeds the supported work limit.";
    public const string CraftFlightFuelRefundsWork = "Craft flight fuel refunds exceed the supported work limit.";
    public const string CraftProductionIdForecastsWork = "Craft production ID forecasts exceed the supported work limit.";
    public const string CraftProductionWork = "Craft production exceeds the supported work limit.";
    public const string CraftServiceCapacityRange = "Craft service capacity exceeds the supported range.";
    public const string CraftServiceRateRange = "Craft service rate exceeds the supported range.";
    public const string CraftTargetRemovalWork = "Craft target removal exceeds the supported work limit.";
    public const string CraftWeaponBonusesCapacityRange = "Craft weapon bonuses exceed the supported capacity range.";
    public const string CraftWeaponServiceValuesRange = "Craft weapon service values exceed the supported range.";
    public const string DestroyedUfoCleanupWork = "Destroyed UFO cleanup exceeds the supported work limit.";
    public const string DestroyedUfoFollowerCleanupWork = "Destroyed UFO follower cleanup exceeds the supported work limit.";
    public const string DirectMissionSiteCreationWork = "Direct mission site creation exceeds the supported work limit.";
    public const string EventScriptsWork = "Event scripts exceed the supported work limit.";
    public const string InfiltrationCountrySearchWork = "Infiltration country search exceeds the supported work limit.";
    public const string MissionOperationBaseActivityRange = "Mission operation base activity exceeds the supported range.";
    public const string MissionOperationBaseCreationWork = "Mission operation base creation exceeds the supported work limit.";
    public const string MissionResearchDiscoveryWork = "Mission research exceeds the supported discovery work limit.";
    public const string MissionResearchOutcomes = "Mission research exceeds the supported outcome limit.";
    public const string MissionResearchScoreRange = "Mission research score exceeds the supported range.";
    public const string MissionScriptsWork = "Mission scripts exceed the supported work limit.";
    public const string MissionSiteActivityForecastsWork = "Mission site activity forecasts exceed the supported work limit.";
    public const string MissionSiteMarkerForecastsWork = "Mission site marker forecasts exceed the supported work limit.";
    public const string MissionSiteResearchItemStocksRange = "Mission site research item stocks exceed the supported range.";
    public const string NewBaseHuntingRegionForecastsWork = "New base hunting region forecasts exceed the supported work limit.";
    public const string NewUfoEscortSelectionWork = "New UFO escort selection exceeds the supported work limit.";
    public const string ProducedCraftServiceValuesRange = "Produced craft service values exceed the supported range.";
    public const string ProductionAccountingRange = "Production accounting exceeds the supported range.";
    public const string ProductionArrivalsQuantityRange = "Production arrivals exceed the supported quantity range.";
    public const string ProductionArrivalsWork = "Production arrivals exceed the supported work limit.";
    public const string ProductionOutputsStockRange = "Production outputs exceed the supported stock range.";
    public const string ProductionProgressRange = "Production progress exceeds the supported range.";
    public const string RandomProductionHistoryWork = "Random production history exceeds the supported work limit.";
    public const string RandomProductionWeightsRange = "Random production weights exceed the supported range.";
    public const string ResearchAndProductionScoresRange = "Research and production scores exceed the supported range.";
    public const string ResearchArrivalsStockRange = "Research arrivals exceed the supported stock range.";
    public const string ResearchDiaryForecastsWork = "Research diary forecasts exceed the supported work limit.";
    public const string ResearchRecoveryWork = "Research recovery exceeds the supported work limit.";
    public const string ResearchRefundsStockRange = "Research refunds exceed the supported stock range.";
    public const string ResearchScoreForecastsWork = "Research score forecasts exceed the supported work limit.";
    public const string RetaliationMissionWeightsRange = "Retaliation mission weights exceed the supported range.";
    public const string SoldierProductionWork = "Soldier production exceeds the supported work limit.";
    public const string StrategicEventWeightsRange = "Strategic event weights exceed the supported range.";
    public const string StrategicScriptWeightsRange = "Strategic script weights exceed the supported range.";
    public const string UfoAlienActivityRange = "UFO alien activity exceeds the supported range.";
    public const string UfoEscortSpeedRange = "UFO escort speed exceeds the supported range.";
    public const string UfoHuntSpeedRange = "UFO hunt speed exceeds the supported range.";
    public const string UfoHuntingStatsRange = "UFO hunting stats exceed the supported range.";
    /// <summary>
    /// The mark of a half-hour or longer tick whose craft servicing, production or research stocks the retargeting forecast
    /// cannot bound (a random production output, a stock a later project reads, a scripted sale's proceeds): the tick runs
    /// on a shadow with the crafts as they stand (S14; ADR 0035, "Promotion").
    /// </summary>
    public const string RetargetingInputsUnproven = "Production and stock forecasts of the UFO retargeting inputs are not proven.";
    public const string UfoRetargetingWork = "UFO retargeting exceeds the supported work limit.";
    public const string UfoShieldArithmeticRange = "UFO shield arithmetic exceeds the supported range.";
    public const string UfoSiteConversionWork = "UFO site conversion exceeds the supported work limit.";
    public const string UfoWaypointLandSelectionWork = "UFO waypoint land selection exceeds the supported work limit.";
    public const string WorldMissionSitePopulationLimit = "World mission site population exceeds the supported limit.";
    public const string AggressiveRetaliationBaseSelectionWork = "Aggressive retaliation base selection exceeds the supported work limit.";
    public const string AlienBaseActivityAndSightChecksWork = "Alien base activity and sight checks exceed the supported work limit.";
    public const string AlienBaseMonthlyProcessingWork = "Alien base monthly processing exceeds the supported work limit.";
    public const string AlienMissionSourceBaseLookupsWork = "Alien mission source base lookups exceed the supported work limit.";
    public const string ArrivalItemReuseWork = "Arrival item reuse exceeds the supported work limit.";
    public const string BaseObjectivePatrolDiscoveryWork = "Base objective patrol discovery exceeds the supported work limit.";
    public const string ConditionalUfoEscortArrivalWork = "Conditional UFO escort arrival exceeds the supported work limit.";
    public const string CraftFlightFuelChecksWork = "Craft flight fuel checks exceed the supported work limit.";
    public const string DestroyedUfoCleanupWithNewWavesWork = "Destroyed UFO cleanup with new waves exceeds the supported work limit.";
    public const string MissionScriptBaseTargetingWork = "Mission script base targeting exceeds the supported work limit.";
    public const string MissionSiteCustomCounterForecastsWork = "Mission site custom counter forecasts exceed the supported work limit.";
    public const string MissionSiteDespawnChecksWork = "Mission site despawn checks exceed the supported work limit.";
    public const string MissionSiteFollowerLookupsWork = "Mission site follower lookups exceed the supported work limit.";
    public const string MissionSiteResearchUfoLinkChecksWork = "Mission site research UFO link checks exceed the supported work limit.";
    public const string MissionSiteUfoFollowerRepairWork = "Mission site UFO follower repair exceeds the supported work limit.";
    public const string NewUfoEscortMovementWork = "New UFO escort movement exceeds the supported work limit.";
    public const string NewUfoEscortOriginForecastsWork = "New UFO escort origin forecasts exceed the supported work limit.";
    public const string NewUfoRetargetingWork = "New UFO retargeting exceeds the supported work limit.";
    public const string ProductionAccountingWork = "Production accounting exceeds the supported work limit.";
    public const string ProductionStaffingWork = "Production staffing exceeds the supported work limit.";
    public const string ResearchCustomCountersWork = "Research custom counters exceed the supported work limit.";
    public const string RetaliationMissionCleanupWork = "Retaliation mission cleanup exceeds the supported work limit.";
    public const string RetaliationTargetSelectionWork = "Retaliation target selection exceeds the supported work limit.";
    public const string UfoArrivalFollowerChecksWork = "UFO arrival follower checks exceed the supported work limit.";
    public const string UfoEscortMovementWork = "UFO escort movement exceeds the supported work limit.";
    public const string UfoOperationBaseLookupWork = "UFO operation-base lookup exceeds the supported work limit.";
    public const string UfoRetargetingWithGeneratedMissionsWork = "UFO retargeting with generated missions exceeds the supported work limit.";
    public const string UfoTakeoffTargetLookupWork = "UFO takeoff target lookup exceeds the supported work limit.";
    public const string XcomActivityRange = "X-COM activity exceeds the supported range.";
}
