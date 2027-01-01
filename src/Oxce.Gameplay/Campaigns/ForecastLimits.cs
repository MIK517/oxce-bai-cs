namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The forecasts' work budgets (ADR 0048, part 1), which no check charges any more, and the reasons that execution shares with
/// the proofs of commands, queries and the debriefing.
/// </summary>
internal static class ForecastLimits
{
    private static readonly AsyncLocal<long> WorkBoundDivisorOnThisFlow = new();
    private static readonly AsyncLocal<bool> UnbudgetedOnThisFlow = new();

    /// <summary>
    /// Test-only (audit ST1, ADR 0048): every forecast work budget is divided by this in the current async flow. A tick must play
    /// the same however small it is, as its forecasts run on a shadow, where the budgets are lifted. One by default.
    /// </summary>
    internal static long WorkBoundDivisor
    {
        get => WorkBoundDivisorOnThisFlow.Value;
        set => WorkBoundDivisorOnThisFlow.Value = value;
    }

    /// <summary>
    /// True while a promoted tick or a command runs on its shadow (ADR 0048, part 1): each budget of the forecasts that are left is
    /// lifted to <see cref="UnbudgetedCeiling"/> times its bound, so they run to completion on any save the budgets were sized
    /// for. Past that ceiling the shadow refuses the tick with the budget's sentence. Execution bounds (literal limits on identities, populations and loops) are not budgets and still apply.
    /// </summary>
    internal static bool Unbudgeted
    {
        get => UnbudgetedOnThisFlow.Value;
        set => UnbudgetedOnThisFlow.Value = value;
    }

    /// <summary>
    /// How many times its bound a budget allows while <see cref="Unbudgeted"/> (audit S1-H1, S1-M3). The ceiling keeps two
    /// cases a refusal rather than a defect or a stall: a charge that is a product of save and rule values, and a
    /// proof-style forecast whose work is not execution's. The largest bound, 10^8, times this stays far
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

    public const string AlienBaseMissionWeightsRange = "Alien base mission weights exceed the supported range.";
    public const string AlienMissionIdsOrPopulationLimit = "Alien mission IDs or population exceed the supported limit.";
    public const string CraftServiceCapacityRange = "Craft service capacity exceeds the supported range.";
    public const string CraftServiceRateRange = "Craft service rate exceeds the supported range.";
    public const string CraftWeaponBonusesCapacityRange = "Craft weapon bonuses exceed the supported capacity range.";
    public const string CraftWeaponServiceValuesRange = "Craft weapon service values exceed the supported range.";
    public const string MissionOperationBaseActivityRange = "Mission operation base activity exceeds the supported range.";
    public const string MissionOperationBaseCreationWork = "Mission operation base creation exceeds the supported work limit.";
    public const string MissionResearchDiscoveryWork = "Mission research exceeds the supported discovery work limit.";
    public const string MissionResearchOutcomes = "Mission research exceeds the supported outcome limit.";
    public const string MissionResearchScoreRange = "Mission research score exceeds the supported range.";
    public const string MissionScriptsWork = "Mission scripts exceed the supported work limit.";
    public const string ProductionAccountingRange = "Production accounting exceeds the supported range.";
    public const string RandomProductionWeightsRange = "Random production weights exceed the supported range.";
    public const string ResearchRefundsStockRange = "Research refunds exceed the supported stock range.";
    public const string RetaliationMissionWeightsRange = "Retaliation mission weights exceed the supported range.";
    public const string StrategicEventWeightsRange = "Strategic event weights exceed the supported range.";
    public const string StrategicScriptWeightsRange = "Strategic script weights exceed the supported range.";
    public const string UfoAlienActivityRange = "UFO alien activity exceeds the supported range.";
    public const string UfoEscortSpeedRange = "UFO escort speed exceeds the supported range.";
    public const string UfoHuntSpeedRange = "UFO hunt speed exceeds the supported range.";
    public const string UfoHuntingStatsRange = "UFO hunting stats exceed the supported range.";
    public const string UfoShieldArithmeticRange = "UFO shield arithmetic exceeds the supported range.";
    public const string MissionScriptBaseTargetingWork = "Mission script base targeting exceeds the supported work limit.";
    public const string XcomActivityRange = "X-COM activity exceeds the supported range.";
}
