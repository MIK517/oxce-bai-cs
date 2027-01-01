namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// The sentences of a number or of a work past what the port supports, which are said by the handlers of a tick, commands,
/// queries, and the proofs that a debriefing and an interception keep (ADR 0058).
/// </summary>
internal static class StrategicLimitReasons
{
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
