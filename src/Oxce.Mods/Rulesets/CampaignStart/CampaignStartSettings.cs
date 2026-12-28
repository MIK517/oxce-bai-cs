using System.Collections.ObjectModel;
using Oxce.Formats.Yaml;

namespace Oxce.Mods.Rulesets.CampaignStart;

public enum StartingBaseVariant
{
    Default,
    Beginner,
    Experienced,
    Veteran,
    Genius,
    Superhuman,
}

public sealed record CampaignStartTime(int Weekday, int Day, int Month, int Year, int Hour, int Minute, int Second);

public sealed class CampaignStartSettings
{
    internal CampaignStartSettings(CampaignStartSettingsBuilder builder)
    {
        GlobeLayers = builder.GlobeLayers.AsReadOnly();
        BuildTimeReductionScaling = builder.BuildTimeReductionScaling;
        CustomTrainingFactor = builder.CustomTrainingFactor;
        ManaWoundThreshold = builder.ManaWoundThreshold;
        HealthWoundThreshold = builder.HealthWoundThreshold;
        EscortRange = builder.EscortRange;
        DrawEnemyRadarCircles = builder.DrawEnemyRadarCircles;
        MaximumViewDistance = builder.MaximumViewDistance;
        MaximumDarknessToSeeUnits = builder.MaximumDarknessToSeeUnits;
        HunterKillerFastRetarget = builder.HunterKillerFastRetarget;
        AllowAlienBasesOnWrongTextures = builder.AllowAlienBasesOnWrongTextures;
        AllowCountriesToCancelAlienPact = builder.AllowCountriesToCancelAlienPact;
        BuildInfiltrationBaseCloseToTheCountry = builder.BuildInfiltrationBaseCloseToTheCountry;
        InfiltrateRandomCountryInTheRegion = builder.InfiltrateRandomCountryInTheRegion;
        AiPickUpWeaponsMoreActively = builder.AiPickUpWeaponsMoreActively;
        AiPickUpWeaponsMoreActivelyCivilians = builder.AiPickUpWeaponsMoreActivelyCivilians;
        StartingBases = new ReadOnlyDictionary<StartingBaseVariant, YamlMappingNode>(
            new Dictionary<StartingBaseVariant, YamlMappingNode>(builder.StartingBases));
        StartingTime = new CampaignStartTime(
            builder.Weekday, builder.Day, builder.Month, builder.Year,
            builder.Hour, builder.Minute, builder.Second);
        StartingDifficulty = builder.StartingDifficulty;
        CostHireEngineer = builder.CostHireEngineer;
        CostHireScientist = builder.CostHireScientist;
        CostEngineer = builder.CostEngineer;
        CostScientist = builder.CostScientist;
        PersonnelTransferTime = builder.PersonnelTransferTime;
        HireByCountryOdds = builder.HireByCountryOdds;
        HireByRegionOdds = builder.HireByRegionOdds;
        InitialFunding = builder.InitialFunding;
        PerformanceBonusFactor = builder.PerformanceBonusFactor;
        GlobalTransferCostMultiplier = builder.GlobalTransferCostMultiplier;
        GlobalTransferCostDivisor = builder.GlobalTransferCostDivisor;
        PsiUnlockResearch = builder.PsiUnlockResearch;
        FakeUnderwaterBaseUnlockResearch = builder.FakeUnderwaterBaseUnlockResearch;
        NewBaseUnlockResearch = builder.NewBaseUnlockResearch;
        HireScientistsUnlockResearch = builder.HireScientistsUnlockResearch;
        HireEngineersUnlockResearch = builder.HireEngineersUnlockResearch;
        HireScientistsRequiredBaseFunctions = builder.HireScientistsRequiredBaseFunctions.AsReadOnly();
        HireEngineersRequiredBaseFunctions = builder.HireEngineersRequiredBaseFunctions.AsReadOnly();
        DestroyedFacility = builder.DestroyedFacility;
        DefeatScore = builder.DefeatScore;
        DefeatFunds = builder.DefeatFunds;
        DifficultyDemigod = builder.DifficultyDemigod;
        ExtendedHwpLoadOrder = builder.ExtendedHwpLoadOrder;
        ExtendedForceSpawn = builder.ExtendedForceSpawn;
        ExtendedInventorySlotSorting = builder.ExtendedInventorySlotSorting;
        ExtendedItemReloadCost = builder.ExtendedItemReloadCost;
        ExtendedRunningCost = builder.ExtendedRunningCost;
        ExtendedMovementCostRounding = builder.ExtendedMovementCostRounding;
        ExtendedMeleeReactions = builder.ExtendedMeleeReactions;
        ExtendedBerserkWithAimed = builder.ExtendedBerserkWithAimed;
        TooMuchSmokeThreshold = builder.TooMuchSmokeThreshold;
        MaximumStaticLightDistance = builder.MaximumStaticLightDistance;
        MaximumDynamicLightDistance = builder.MaximumDynamicLightDistance;
        EnhancedLighting = builder.EnhancedLighting;
        ShareAmmoCategories = builder.ShareAmmoCategories;
        BaseDefenseMapFromLocation = builder.BaseDefenseMapFromLocation;
        AlienFuelName = builder.AlienFuelName;
        AlienFuelQuantity = builder.AlienFuelQuantity;
        BughuntMinTurn = builder.BughuntMinTurn;
        BughuntMaxEnemies = builder.BughuntMaxEnemies;
        BughuntRank = builder.BughuntRank;
        BughuntLowMorale = builder.BughuntLowMorale;
        BughuntTimeUnitsLeft = builder.BughuntTimeUnitsLeft;
        AlienItemLevels = Array.AsReadOnly(builder.AlienItemLevels.Select(static levels => (IReadOnlyList<int>)levels.AsReadOnly()).ToArray());
        StatAdjustments = Array.AsReadOnly(builder.StatAdjustments.Select(static adjustment => adjustment.Build()).ToArray());
        BaseNamesFirst = builder.BaseNamesFirst.AsReadOnly();
        BaseNamesMiddle = builder.BaseNamesMiddle.AsReadOnly();
        BaseNamesLast = builder.BaseNamesLast.AsReadOnly();
        OperationNamesFirst = builder.OperationNamesFirst.AsReadOnly();
        OperationNamesLast = builder.OperationNamesLast.AsReadOnly();
        BuyPriceCoefficients = Array.AsReadOnly((int[])builder.BuyPriceCoefficients.Clone());
        SellPriceCoefficients = Array.AsReadOnly((int[])builder.SellPriceCoefficients.Clone());
        FixedUserOptions = Sorted(builder.FixedUserOptions);
        RecommendedUserOptions = Sorted(builder.RecommendedUserOptions);
        Interception = builder.Interception.Build();
        Monthly = builder.Monthly.Build();
        Combat = builder.Combat;
        AlienInventory = builder.AlienInventory;
        Debriefing = builder.Debriefing;
    }

    [System.Text.Json.Serialization.JsonConstructor]
    internal CampaignStartSettings(
        IReadOnlyDictionary<StartingBaseVariant, YamlMappingNode> startingBases,
        CampaignStartTime startingTime,
        int startingDifficulty,
        int costHireEngineer,
        int costHireScientist,
        int costEngineer,
        int costScientist,
        int personnelTransferTime,
        int hireByCountryOdds,
        int hireByRegionOdds,
        int initialFunding,
        int globalTransferCostMultiplier,
        int globalTransferCostDivisor,
        string psiUnlockResearch,
        string fakeUnderwaterBaseUnlockResearch,
        string newBaseUnlockResearch,
        string hireScientistsUnlockResearch,
        string hireEngineersUnlockResearch,
        IReadOnlyList<string> hireScientistsRequiredBaseFunctions,
        IReadOnlyList<string> hireEngineersRequiredBaseFunctions,
        string destroyedFacility,
        int defeatScore,
        int defeatFunds,
        bool difficultyDemigod,
        IReadOnlyList<string> baseNamesFirst,
        IReadOnlyList<string> baseNamesMiddle,
        IReadOnlyList<string> baseNamesLast,
        IReadOnlyList<string> operationNamesFirst,
        IReadOnlyList<string> operationNamesLast,
        IReadOnlyList<int> buyPriceCoefficients,
        IReadOnlyList<int> sellPriceCoefficients,
        IReadOnlyList<YamlMappingNode> globeLayers,
        int buildTimeReductionScaling, int customTrainingFactor, int manaWoundThreshold, int healthWoundThreshold,
        IReadOnlyDictionary<string, string>? fixedUserOptions = null, IReadOnlyDictionary<string, string>? recommendedUserOptions = null, int escortRange = 20,
        double performanceBonusFactor = 0, bool allowCountriesToCancelAlienPact = false, bool hunterKillerFastRetarget = true, bool allowAlienBasesOnWrongTextures = true,
        bool buildInfiltrationBaseCloseToTheCountry = false, bool infiltrateRandomCountryInTheRegion = false, int maximumViewDistance = 20, int maximumDarknessToSeeUnits = 9,
        int drawEnemyRadarCircles = 1, CampaignInterceptionSettings? interception = null, CampaignMonthlySettings? monthly = null,
        bool aiPickUpWeaponsMoreActively = false, bool aiPickUpWeaponsMoreActivelyCivilians = false)
    {
        AiPickUpWeaponsMoreActively = aiPickUpWeaponsMoreActively;
        AiPickUpWeaponsMoreActivelyCivilians = aiPickUpWeaponsMoreActivelyCivilians;
        DrawEnemyRadarCircles = drawEnemyRadarCircles;
        Interception = interception ?? CampaignInterceptionSettings.Default;
        Monthly = monthly ?? CampaignMonthlySettings.Default;
        FixedUserOptions = Sorted(fixedUserOptions ?? new Dictionary<string, string>());
        RecommendedUserOptions = Sorted(recommendedUserOptions ?? new Dictionary<string, string>());
        BuildTimeReductionScaling = buildTimeReductionScaling;
        CustomTrainingFactor = customTrainingFactor;
        ManaWoundThreshold = manaWoundThreshold;
        HealthWoundThreshold = healthWoundThreshold;
        EscortRange = escortRange;
        MaximumViewDistance = maximumViewDistance;
        MaximumDarknessToSeeUnits = maximumDarknessToSeeUnits;
        HunterKillerFastRetarget = hunterKillerFastRetarget;
        AllowAlienBasesOnWrongTextures = allowAlienBasesOnWrongTextures;
        AllowCountriesToCancelAlienPact = allowCountriesToCancelAlienPact;
        BuildInfiltrationBaseCloseToTheCountry = buildInfiltrationBaseCloseToTheCountry;
        InfiltrateRandomCountryInTheRegion = infiltrateRandomCountryInTheRegion;
        GlobeLayers = Array.AsReadOnly(globeLayers.ToArray());
        StartingBases = new ReadOnlyDictionary<StartingBaseVariant, YamlMappingNode>(
            new Dictionary<StartingBaseVariant, YamlMappingNode>(startingBases));
        StartingTime = startingTime;
        StartingDifficulty = startingDifficulty;
        CostHireEngineer = costHireEngineer;
        CostHireScientist = costHireScientist;
        CostEngineer = costEngineer;
        CostScientist = costScientist;
        PersonnelTransferTime = personnelTransferTime;
        HireByCountryOdds = hireByCountryOdds;
        HireByRegionOdds = hireByRegionOdds;
        InitialFunding = initialFunding;
        PerformanceBonusFactor = performanceBonusFactor;
        GlobalTransferCostMultiplier = globalTransferCostMultiplier;
        GlobalTransferCostDivisor = globalTransferCostDivisor;
        PsiUnlockResearch = psiUnlockResearch;
        FakeUnderwaterBaseUnlockResearch = fakeUnderwaterBaseUnlockResearch;
        NewBaseUnlockResearch = newBaseUnlockResearch;
        HireScientistsUnlockResearch = hireScientistsUnlockResearch;
        HireEngineersUnlockResearch = hireEngineersUnlockResearch;
        HireScientistsRequiredBaseFunctions = Array.AsReadOnly(hireScientistsRequiredBaseFunctions.ToArray());
        HireEngineersRequiredBaseFunctions = Array.AsReadOnly(hireEngineersRequiredBaseFunctions.ToArray());
        DestroyedFacility = destroyedFacility;
        DefeatScore = defeatScore;
        DefeatFunds = defeatFunds;
        DifficultyDemigod = difficultyDemigod;
        BaseNamesFirst = Array.AsReadOnly(baseNamesFirst.ToArray());
        BaseNamesMiddle = Array.AsReadOnly(baseNamesMiddle.ToArray());
        BaseNamesLast = Array.AsReadOnly(baseNamesLast.ToArray());
        OperationNamesFirst = Array.AsReadOnly(operationNamesFirst.ToArray());
        OperationNamesLast = Array.AsReadOnly(operationNamesLast.ToArray());
        BuyPriceCoefficients = Array.AsReadOnly(buyPriceCoefficients.ToArray());
        SellPriceCoefficients = Array.AsReadOnly(sellPriceCoefficients.ToArray());
    }

    public IReadOnlyDictionary<StartingBaseVariant, YamlMappingNode> StartingBases { get; }
    public IReadOnlyList<YamlMappingNode> GlobeLayers { get; }
    public int BuildTimeReductionScaling { get; }
    public int CustomTrainingFactor { get; }
    public int ManaWoundThreshold { get; }
    public int HealthWoundThreshold { get; }
    public int EscortRange { get; }
    /// <summary>Mod::_drawEnemyRadarCircles: 0 none, 1 hyper-detected hunter-killers, above 1 all.</summary>
    public int DrawEnemyRadarCircles { get; }
    public int MaximumViewDistance { get; }
    public int MaximumDarknessToSeeUnits { get; }
    public bool HunterKillerFastRetarget { get; }
    public bool AllowAlienBasesOnWrongTextures { get; }
    public bool AllowCountriesToCancelAlienPact { get; }
    public bool BuildInfiltrationBaseCloseToTheCountry { get; }
    public bool InfiltrateRandomCountryInTheRegion { get; }

    /// <summary>Mod::getAIPickUpWeaponsMoreActively and getAIPickUpWeaponsMoreActivelyCiv (the <c>ai</c> section).</summary>
    public bool AiPickUpWeaponsMoreActively { get; }
    public bool AiPickUpWeaponsMoreActivelyCivilians { get; }
    public CampaignStartTime StartingTime { get; }
    public int StartingDifficulty { get; }
    public int CostHireEngineer { get; }
    public int CostHireScientist { get; }
    public int CostEngineer { get; }
    public int CostScientist { get; }
    public int PersonnelTransferTime { get; }
    public int HireByCountryOdds { get; }
    public int HireByRegionOdds { get; }
    public int InitialFunding { get; }
    public double PerformanceBonusFactor { get; }
    public IReadOnlyList<int> BuyPriceCoefficients { get; }
    public IReadOnlyList<int> SellPriceCoefficients { get; }
    public int GlobalTransferCostMultiplier { get; }
    public int GlobalTransferCostDivisor { get; }
    public string PsiUnlockResearch { get; }
    public string FakeUnderwaterBaseUnlockResearch { get; }
    public string NewBaseUnlockResearch { get; }
    public string HireScientistsUnlockResearch { get; }
    public string HireEngineersUnlockResearch { get; }
    public IReadOnlyList<string> HireScientistsRequiredBaseFunctions { get; }
    public IReadOnlyList<string> HireEngineersRequiredBaseFunctions { get; }
    public string DestroyedFacility { get; }
    public int DefeatScore { get; }
    public int DefeatFunds { get; }
    public bool DifficultyDemigod { get; }

    /// <summary>Mod::EXTENDED_HWP_LOAD_ORDER (<c>extendedHwpLoadOrder</c>): 2x2 vehicles first, 1x1 vehicles after the 2x2 soldiers.</summary>
    public bool ExtendedHwpLoadOrder { get; init; }

    /// <summary>Mod::EXTENDED_FORCE_SPAWN (<c>extendedForceSpawn</c>): aliens without a spawn node are placed near a friend.</summary>
    public bool ExtendedForceSpawn { get; init; }
    public bool ExtendedInventorySlotSorting { get; init; }
    public bool ExtendedItemReloadCost { get; init; }

    /// <summary>Mod::EXTENDED_RUNNING_COST (<c>extendedRunningCost</c>): running costs per step as walking does and sets <c>ignoreSpottedEnemies</c>.</summary>
    public bool ExtendedRunningCost { get; init; }

    /// <summary>Mod::EXTENDED_MOVEMENT_COST_ROUNDING (<c>extendedMovementCostRounding</c>): 0 truncate, 1 round, 2 round up.</summary>
    public int ExtendedMovementCostRounding { get; init; }

    /// <summary>Mod::EXTENDED_MELEE_REACTIONS (<c>extendedMeleeReactions</c>): 0 none, 1 melee reactions in reach, 2 also when attacked from any side.</summary>
    public int ExtendedMeleeReactions { get; init; }

    /// <summary>Mod::EXTENDED_BERSERK_WITH_AIMED (<c>extendedBerserkWithAimed</c>): 0 a berserk unit never takes an aimed shot, 1 it may with a weapon that has no waypoints, 2 with any weapon.</summary>
    public int ExtendedBerserkWithAimed { get; init; }

    /// <summary>Mod::getTooMuchSmokeThreshold (<c>tooMuchSmokeThreshold</c>).</summary>
    public int TooMuchSmokeThreshold { get; init; } = 10;

    /// <summary>Mod::getMaxStaticLightDistance, getMaxDynamicLightDistance and getEnhancedLighting (<c>lighting</c>: maxStatic, maxDynamic, enhanced).</summary>
    public int MaximumStaticLightDistance { get; init; } = 16;
    public int MaximumDynamicLightDistance { get; init; } = 24;
    public int EnhancedLighting { get; init; }

    /// <summary>Mod::getShareAmmoCategories (<c>shareAmmoCategories</c>).</summary>
    public bool ShareAmmoCategories { get; init; }

    /// <summary>Mod::getBaseDefenseMapFromLocation (<c>baseDefenseMapFromLocation</c>).</summary>
    public int BaseDefenseMapFromLocation { get; init; }

    /// <summary>Mod::getAlienFuelName and getAlienFuelQuantity (<c>alienFuel</c>: [name, quantity]).</summary>
    public string AlienFuelName { get; init; } = "";
    public int AlienFuelQuantity { get; init; }

    /// <summary>Mod::getBughuntMinTurn (<c>bughuntMinTurn</c>).</summary>
    public int BughuntMinTurn { get; init; } = 999;

    /// <summary>Mod::getBughuntMaxEnemies, getBughuntRank, getBughuntLowMorale and getBughuntTimeUnitsLeft.</summary>
    public int BughuntMaxEnemies { get; init; } = 2;
    public int BughuntRank { get; init; }
    public int BughuntLowMorale { get; init; } = 40;
    public int BughuntTimeUnitsLeft { get; init; } = 60;

    /// <summary>Mod::getAlienItemLevels: for each month, ten item levels one of which an alien draws.</summary>
    public IReadOnlyList<IReadOnlyList<int>> AlienItemLevels { get; init; } = [];

    /// <summary>
    /// Mod::getStatAdjustment for each of the five difficulties (statGrowthMultipliers, statGrowthMultipliersAbs,
    /// aimAndArmorMultipliers, aimMultipliers, armorMultipliers, armorMultipliersAbs); the growth multiplier is the
    /// difficulty coefficient.
    /// </summary>
    public IReadOnlyList<StatAdjustmentSettings> StatAdjustments { get; init; } = [];
    public IReadOnlyList<string> BaseNamesFirst { get; }
    public IReadOnlyList<string> BaseNamesMiddle { get; }
    public IReadOnlyList<string> BaseNamesLast { get; }
    public IReadOnlyList<string> OperationNamesFirst { get; }
    public IReadOnlyList<string> OperationNamesLast { get; }

    /// <summary>Mod::_fixedUserOptions: option IDs forced to these textual values by the loaded mods.</summary>
    public IReadOnlyDictionary<string, string> FixedUserOptions { get; }

    /// <summary>Mod::_recommendedUserOptions: option IDs the loaded mods recommend, applied once at the first load (merged across mods as the fixed ones are).</summary>
    public IReadOnlyDictionary<string, string> RecommendedUserOptions { get; }

    /// <summary>Global rules read by interception, landing and base defense.</summary>
    public CampaignInterceptionSettings Interception { get; }

    /// <summary>The combat globals (<c>Mod::loadFile</c>): accuracy, close quarters, hit chances, reaction fire, AI use delays.</summary>
    public CampaignCombatSettings Combat { get; init; } = CampaignCombatSettings.Default;

    /// <summary>What the alien's inventory shows and where (<c>Mod::loadFile</c>).</summary>
    public AlienInventorySettings AlienInventory { get; init; } = AlienInventorySettings.Default;

    /// <summary>The debriefing's globals (<c>Mod::loadFile</c>): the mission ratings, the artifact score, the replenish and mana training switches and the stat strings.</summary>
    public CampaignDebriefingSettings Debriefing { get; init; } = CampaignDebriefingSettings.Default;

    /// <summary>Global rules read by the month rollover and the monthly report.</summary>
    public CampaignMonthlySettings Monthly { get; }

    private static ReadOnlyDictionary<string, string> Sorted(IEnumerable<KeyValuePair<string, string>> values) =>
        new ReadOnlyDictionary<string, string>(new SortedDictionary<string, string>(
            values.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal),
            StringComparer.Ordinal));

    public YamlMappingNode? GetStartingBase(StartingBaseVariant variant) =>
        variant != StartingBaseVariant.Default && StartingBases.TryGetValue(variant, out var specific)
            ? specific
            : StartingBases.GetValueOrDefault(StartingBaseVariant.Default);
}

internal sealed class CampaignStartSettingsBuilder
{
    public List<YamlMappingNode> GlobeLayers { get; } = [];
    public int BuildTimeReductionScaling { get; set; } = 100;
    public int CustomTrainingFactor { get; set; } = 100;
    public int ManaWoundThreshold { get; set; } = 200;
    public int HealthWoundThreshold { get; set; } = 100;
    public int EscortRange { get; set; } = 20;
    public int DrawEnemyRadarCircles { get; set; } = 1;
    public int MaximumViewDistance { get; set; } = 20;
    public int MaximumDarknessToSeeUnits { get; set; } = 9;
    public bool HunterKillerFastRetarget { get; set; } = true;
    public bool AllowAlienBasesOnWrongTextures { get; set; } = true;
    public bool AllowCountriesToCancelAlienPact { get; set; }
    public bool BuildInfiltrationBaseCloseToTheCountry { get; set; }
    public bool InfiltrateRandomCountryInTheRegion { get; set; }
    public bool AiPickUpWeaponsMoreActively { get; set; }
    public bool AiPickUpWeaponsMoreActivelyCivilians { get; set; }
    public int[] BuyPriceCoefficients { get; } = [100, 100, 100, 100, 100];
    public int[] SellPriceCoefficients { get; } = [100, 100, 100, 100, 100];
    public Dictionary<StartingBaseVariant, YamlMappingNode> StartingBases { get; } = [];
    public int Weekday { get; set; } = 6;
    public int Day { get; set; } = 1;
    public int Month { get; set; } = 1;
    public int Year { get; set; } = 1999;
    public int Hour { get; set; } = 12;
    public int Minute { get; set; }
    public int Second { get; set; }
    public int StartingDifficulty { get; set; }
    public int CostHireEngineer { get; set; }
    public int CostHireScientist { get; set; }
    public int CostEngineer { get; set; }
    public int CostScientist { get; set; }
    public int PersonnelTransferTime { get; set; }
    public int HireByCountryOdds { get; set; }
    public int HireByRegionOdds { get; set; }
    public int InitialFunding { get; set; }
    public double PerformanceBonusFactor { get; set; }
    public int GlobalTransferCostMultiplier { get; set; } = 1;
    public int GlobalTransferCostDivisor { get; set; } = 1;
    public string PsiUnlockResearch { get; set; } = string.Empty;
    public string FakeUnderwaterBaseUnlockResearch { get; set; } = string.Empty;
    public string NewBaseUnlockResearch { get; set; } = string.Empty;
    public string HireScientistsUnlockResearch { get; set; } = string.Empty;
    public string HireEngineersUnlockResearch { get; set; } = string.Empty;
    public List<string> HireScientistsRequiredBaseFunctions { get; } = [];
    public List<string> HireEngineersRequiredBaseFunctions { get; } = [];
    public string DestroyedFacility { get; set; } = string.Empty;
    public int DefeatScore { get; set; }
    public int DefeatFunds { get; set; }
    public bool DifficultyDemigod { get; set; }
    public bool ExtendedHwpLoadOrder { get; set; }
    public bool ExtendedForceSpawn { get; set; }
    public bool ExtendedInventorySlotSorting { get; set; }
    public bool ExtendedItemReloadCost { get; set; }
    public bool ExtendedRunningCost { get; set; }
    public int ExtendedMovementCostRounding { get; set; }
    public int ExtendedMeleeReactions { get; set; }
    public int ExtendedBerserkWithAimed { get; set; }
    public int TooMuchSmokeThreshold { get; set; } = 10;
    public int MaximumStaticLightDistance { get; set; } = 16;
    public int MaximumDynamicLightDistance { get; set; } = 24;
    public int EnhancedLighting { get; set; }
    public bool ShareAmmoCategories { get; set; }
    public int BaseDefenseMapFromLocation { get; set; }
    public string AlienFuelName { get; set; } = "";
    public int AlienFuelQuantity { get; set; }
    public int BughuntMinTurn { get; set; } = 999;
    public int BughuntMaxEnemies { get; set; } = 2;
    public int BughuntRank { get; set; }
    public int BughuntLowMorale { get; set; } = 40;
    public int BughuntTimeUnitsLeft { get; set; } = 60;
    public List<List<int>> AlienItemLevels { get; set; } = [];
    public StatAdjustmentBuilder[] StatAdjustments { get; } = [new(0.5, 0.5), new(1, 1), new(1, 1), new(1, 1), new(1, 1)];
    public List<string> BaseNamesFirst { get; } = [];
    public List<string> BaseNamesMiddle { get; } = [];
    public List<string> BaseNamesLast { get; } = [];
    public List<string> OperationNamesFirst { get; } = [];
    public List<string> OperationNamesLast { get; } = [];
    public Dictionary<string, string> FixedUserOptions { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> RecommendedUserOptions { get; } = new(StringComparer.Ordinal);
    public CampaignInterceptionSettingsBuilder Interception { get; } = new();
    public CampaignCombatSettings Combat { get; set; } = CampaignCombatSettings.Default;
    public AlienInventorySettings AlienInventory { get; set; } = AlienInventorySettings.Default;
    public CampaignDebriefingSettings Debriefing { get; set; } = CampaignDebriefingSettings.Default;
    public CampaignMonthlySettingsBuilder Monthly { get; } = new();
}

/// <summary>
/// The globals of the window with what a unit of the battle holds: whether an alien is named with its rank (<c>showFullNameInAlienInventory</c>, which a unit's own rule may replace) or by its race
/// alone, how far right of the inventory's hands everything lies (<c>alienInventoryOffsetX</c>), and how much farther apart a big unit's hands are (<c>alienInventoryOffsetBigUnit</c>).
/// </summary>
public sealed record AlienInventorySettings(bool ShowsFullName, int OffsetX, int OffsetBigUnit)
{
    public static AlienInventorySettings Default { get; } = new(false, 80, 32);
}

/// <summary>StatAdjustment without its growth multiplier: percentage and absolute stat growth, aim and armor multipliers.</summary>
public sealed record StatAdjustmentSettings(
    IReadOnlyDictionary<string, short> StatGrowth,
    IReadOnlyDictionary<string, short> StatGrowthAbsolute,
    double AimMultiplier,
    double ArmorMultiplier,
    int ArmorMultiplierAbsolute);

internal sealed class StatAdjustmentBuilder(double aim, double armor)
{
    public Dictionary<string, short> StatGrowth { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, short> StatGrowthAbsolute { get; } = new(StringComparer.Ordinal);
    public double AimMultiplier { get; set; } = aim;
    public double ArmorMultiplier { get; set; } = armor;
    public int ArmorMultiplierAbsolute { get; set; }

    public StatAdjustmentSettings Build() => new(
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, short>(new Dictionary<string, short>(StatGrowth, StringComparer.Ordinal)),
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, short>(new Dictionary<string, short>(StatGrowthAbsolute, StringComparer.Ordinal)),
        AimMultiplier, ArmorMultiplier, ArmorMultiplierAbsolute);
}
