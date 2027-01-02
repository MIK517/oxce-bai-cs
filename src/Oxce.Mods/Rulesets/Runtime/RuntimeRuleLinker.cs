using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Oxce.Core.Diagnostics;
using Oxce.Formats.Yaml;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.EquipmentProduction;
using Oxce.Mods.Rulesets.Items;
using Oxce.Mods.Rulesets.Phase3;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.TerrainDeployment;
using AlienMissionRule = Oxce.Mods.Rulesets.MissionEvents.AlienMissionRule;
using EventRule = Oxce.Mods.Rulesets.MissionEvents.EventRule;
using UfoTrajectoryRule = Oxce.Mods.Rulesets.MissionEvents.UfoTrajectoryRule;
using WeightedTimelineEntry = Oxce.Mods.Rulesets.MissionEvents.WeightedTimelineEntry;
using StrategicScriptRule = Oxce.Mods.Rulesets.MissionEvents.StrategicScriptRule;

namespace Oxce.Mods.Rulesets.Runtime;

public sealed record RuntimeRuleLinkOptions
{
    public Oxce.Mods.Files.VirtualFileCatalog? Files { get; init; }
    public CancellationToken CancellationToken { get; init; }
    public IReadOnlyDictionary<string, IReadOnlyList<RuntimeSoldierNamePool>> SoldierNamePools { get; init; } =
        new ReadOnlyDictionary<string, IReadOnlyList<RuntimeSoldierNamePool>>(new Dictionary<string, IReadOnlyList<RuntimeSoldierNamePool>>());
}

/// <summary>
/// Compiles compatibility-facing typed rules into the dense, generation-scoped form used by gameplay.
/// Reference behavior: RuleCountry.cpp/RuleRegion.cpp/RuleBaseFacility.cpp/RuleCraft.cpp/RuleItem.cpp/
/// RuleSoldier.cpp afterLoad methods and Mod.cpp newSave/getStartingBase at reference commit 4df3a5e.
/// </summary>
public static class RuntimeRuleLinker
{
    public static RuntimeRuleLinkResult Link(
        Phase3ContentCatalog content,
        ResolvedResourceCatalog resources,
        IReadOnlyList<ContentScriptArtifact>? scripts = null,
        IDiagnosticSink? diagnostics = null,
        RuntimeRuleLinkOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        scripts ??= [];
        diagnostics ??= NullDiagnosticSink.Instance;
        options ??= new RuntimeRuleLinkOptions();
        var cancellationToken = options.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        var generation = resources.Generation;
        var finalResearch = FinalResearch(content, resources);
        var issues = new List<RuntimeRuleLinkIssue>();

        var countryHandles = Handles<CountryRuleFamily, CountryRule>(generation, content.CampaignStart.Countries);
        var regionHandles = Handles<RegionRuleFamily, RegionRule>(generation, content.CampaignStart.Regions);
        var facilityHandles = Handles<FacilityRuleFamily, BaseFacilityRule>(generation, content.CampaignStart.Facilities);
        var craftHandles = Handles<CraftRuleFamily, CraftRule>(generation, content.EquipmentProduction.Crafts);
        var craftWeaponHandles = Handles<CraftWeaponRuleFamily, CraftWeaponRule>(
            generation, content.EquipmentProduction.CraftWeapons);
        var itemHandles = Handles<ItemRuleFamily, ItemRule>(generation, content.Items.Items);
        var itemPowers = content.Items.Items.Rules.ToDictionary(static rule => rule.Id, static rule => rule.Value.Values.GetInteger("power"), StringComparer.Ordinal);
        var soldierHandles = Handles<SoldierRuleFamily, SoldierRule>(generation, content.PersonnelTactical.Soldiers);
        var armorHandles = Handles<ArmorRuleFamily, ArmorRule>(generation, content.PersonnelTactical.Armors);
        var unitHandles = Handles<UnitRuleFamily, UnitRule>(generation, content.PersonnelTactical.Units);
        var skillHandles = Handles<SkillRuleFamily, SkillRule>(generation, content.PersonnelTactical.Skills);
        // Mod::loadAll: "check unique listOrder" throws for two soldier bonuses of one list order (Soldier::getBonuses sorts by it).
        var bonusOrders = new HashSet<int>();
        foreach (var bonus in content.PersonnelTactical.Bonuses.Rules)
            if (!bonusOrders.Add(bonus.Value.ListOrder))
                Report("soldierBonuses", bonus.Id, "listOrder", bonus.Value.ListOrder.ToString(CultureInfo.InvariantCulture), "List order for soldier bonus types must be unique!", bonus.LastUpdateSource);
        var researchHandles = Handles<ResearchRuleFamily, ResearchRule>(generation, content.EquipmentProduction.Research);
        var manufacture = content.EquipmentProduction.ManufactureWithShortcuts(content.Items);
        var eventHandles = Handles<EventRuleFamily, EventRule>(generation, content.MissionEvents.Events);
        var missionHandles = Handles<AlienMissionRuleFamily, AlienMissionRule>(generation, content.MissionEvents.AlienMissions);
        var raceHandles = Handles<AlienRaceRuleFamily, AlienRaceRule>(generation, content.TerrainDeployment.AlienRaces);
        var ufoHandles = Handles<UfoRuleFamily, UfoRule>(generation, content.EquipmentProduction.Ufos);
        var trajectoryHandles = Handles<UfoTrajectoryRuleFamily, UfoTrajectoryRule>(
            generation, content.MissionEvents.UfoTrajectories);
        var deploymentHandles = Handles<AlienDeploymentRuleFamily, AlienDeploymentRule>(
            generation, content.TerrainDeployment.AlienDeployments);
        var videoIds = content.Presentation.Videos.Rules.Select(static rule => rule.Id).ToHashSet(StringComparer.Ordinal);
        var scriptBuild = BuildScripts(generation, scripts, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        var countries = BuildFamily<CountryRuleFamily, CountryRule, RuntimeCountryRule>(
            generation, content.CampaignStart.Countries, rule => new RuntimeCountryRule(
                rule.Value.FundingBase,
                rule.Value.FundingCap,
                rule.Value.LabelLongitude,
                rule.Value.LabelLatitude,
                rule.Value.LabelColor,
                rule.Value.ZoomLevel,
                rule.Value.Areas,
                rule.Value.ProvidedBaseFunctions,
                rule.Value.ForbiddenBaseFunctions,
                rule.Value.SignedPactEvent,
                OptionalRequired(eventHandles, rule.Value.SignedPactEvent, "countries", rule, "signedPactEvent"),
                rule.Value.RejoinedXcomEvent,
                OptionalRequired(eventHandles, rule.Value.RejoinedXcomEvent, "countries", rule, "rejoinedXcomEvent"),
                ScriptsFor(scriptBuild.ByOwner, "countries", rule.Id)));

        cancellationToken.ThrowIfCancellationRequested();
        var regions = BuildFamily<RegionRuleFamily, RegionRule, RuntimeRegionRule>(
            generation, content.CampaignStart.Regions, rule => new RuntimeRegionRule(
                rule.Value.BaseCost,
                rule.Value.Areas,
                rule.Value.MissionZones,
                rule.Value.MissionWeights,
                rule.Value.RegionWeight,
                rule.Value.MissionRegion,
                OptionalRuntime(regionHandles, rule.Value.MissionRegion),
                rule.Value.ProvidedBaseFunctions,
                rule.Value.ForbiddenBaseFunctions));

        cancellationToken.ThrowIfCancellationRequested();
        var facilities = BuildFamily<FacilityRuleFamily, BaseFacilityRule, RuntimeFacilityRule>(
            generation, content.CampaignStart.Facilities, rule => new RuntimeFacilityRule(
                rule.Value.SizeX,
                rule.Value.SizeY,
                rule.Value.Lift,
                rule.Value.BuildCost,
                rule.Value.RefundValue,
                rule.Value.BuildTime,
                rule.Value.MonthlyCost,
                rule.Value.Storage,
                rule.Value.Personnel,
                rule.Value.Aliens,
                // RuleBaseFacility::afterLoad: a one-craft hangar with several slots holds that many crafts.
                rule.Value.Crafts == 1 && rule.Value.CraftSlots.Count > 1 ? rule.Value.CraftSlots.Count : rule.Value.Crafts,
                rule.Value.Laboratories,
                rule.Value.Workshops,
                rule.Value.PsiLaboratories,
                rule.Value.ListOrder,
                rule.Value.MapName,
                References(researchHandles, rule.Value.Requires),
                RequiredMany(facilityHandles, rule.Value.BuildOverFacilities, "facilities", rule,
                    "buildOverFacilities"),
                RequiredMany(facilityHandles, rule.Value.LeavesBehindOnSell, "facilities", rule,
                    "leavesBehindOnSell"),
                OptionalRequired(facilityHandles, rule.Value.DestroyedFacility, "facilities", rule,
                    "destroyedFacility"),
                OptionalRequired(itemHandles, rule.Value.AmmoItem, "facilities", rule, "ammoItem"),
                Array.AsReadOnly(rule.Value.BuildCostItems.Select(pair => new RuntimeFacilityItemCost(
                    pair.Key,
                    OptionalRuntime(itemHandles, pair.Key),
                    pair.Value.Build,
                    pair.Value.Refund)).ToArray()),
                Resource(rule.Value.SpriteShape, "BASEBITS.PCK", ResourceKind.Sprite, resources),
                Resource(rule.Value.SpriteFacility, "BASEBITS.PCK", ResourceKind.Sprite, resources),
                GeoSound(rule.Value.FireSound, "facilities", rule, "fireSound"),
                GeoSound(rule.Value.HitSound, "facilities", rule, "hitSound"),
                GeoSound(rule.Value.PlaceSound, "facilities", rule, "placeSound"))
            {
                PrisonType = rule.Value.PrisonType,
                AmmoMaximum = rule.Value.AmmoMaximum,
                MissileAttraction = rule.Value.MissileAttraction,
                DrawnCraftSlots = DrawnCraftSlots(rule.Value.Crafts, rule.Value.CraftSlots),
                DefenseValue = rule.Value.Defense,
                HitRatio = rule.Value.HitRatio,
                GravShield = rule.Value.GravShield,
                AmmoNeeded = rule.Value.AmmoNeeded,
                UnifiedDamageFormula = rule.Value.UnifiedDamageFormula,
                ShieldDamageModifier = rule.Value.ShieldDamageModifier,
                RearmRate = rule.Value.RearmRate,
                CanBeBuiltOver = rule.Value.CanBeBuiltOver,
                FakeUnderwater = rule.Value.FakeUnderwater,
                UpgradeOnly = rule.Value.UpgradeOnly,
                RemovalTime = rule.Value.RemovalTime,
                MaximumAllowedPerBase = rule.Value.MaximumAllowedPerBase,
                TrainingRooms = rule.Value.TrainingRooms,
                ManaRecoveryPerDay = rule.Value.ManaRecoveryPerDay,
                HealthRecoveryPerDay = rule.Value.HealthRecoveryPerDay,
                SickBayAbsoluteBonus = rule.Value.SickBayAbsoluteBonus,
                SickBayRelativeBonus = rule.Value.SickBayRelativeBonus,
                RequiredBaseFunctions = rule.Value.RequiredBaseFunctions,
                ForbiddenBaseFunctions = rule.Value.ForbiddenBaseFunctions,
                HangarType = rule.Value.HangarType,
                ProvidedBaseFunctions = rule.Value.ProvidedBaseFunctions,
                SightRange = rule.Value.SightRange,
                SightChance = rule.Value.SightChance,
                RadarRange = rule.Value.RadarRange,
                RadarChance = rule.Value.RadarChance,
                Hyperwave = rule.Value.HyperWave,
                MindShield = rule.Value.MindShield,
                MindShieldPower = rule.Value.MindPower,
                VerticalLevels = RuntimeMapScriptProjection.VerticalLevels(rule.Value.VerticalLevels, out var invalidLevels),
                VerticalLevelsInvalid = invalidLevels,
                StorageTiles = rule.Value.StorageTiles,
            });

        cancellationToken.ThrowIfCancellationRequested();
        var crafts = BuildFamily<CraftRuleFamily, CraftRule, RuntimeCraftRule>(
            generation, content.EquipmentProduction.Crafts, rule => new RuntimeCraftRule(
                rule.Value.Integers["listOrder"],
                rule.Value.Integers["costBuy"],
                rule.Value.Integers["costRent"],
                rule.Value.Integers["costSell"],
                rule.Value.Integers["transferTime"],
                rule.Value.Stats.Get("fuelMax"),
                rule.Value.Stats.Get("damageMax"),
                rule.Value.Stats.Get("speedMax"),
                rule.Value.Stats.Get("soldiers"),
                rule.Value.Stats.Get("vehicles"),
                rule.Value.EffectiveMaximumUnits,
                rule.Value.EffectiveMaximumVehiclesAndLargeSoldiers,
                rule.Value.Booleans["allowLanding"],
                References(researchHandles, rule.Value.Requirements),
                OptionalRequired(itemHandles, rule.Value.Strings["refuelItem"], "crafts", rule, "refuelItem"),
                RequiredMany(craftWeaponHandles, rule.Value.FixedWeapons.Where(static id => id.Length != 0),
                    "crafts", rule, "fixedWeapons"),
                ScriptsFor(scriptBuild.ByOwner, "crafts", rule.Id))
            {
                Type = rule.Id,
                Marker = GlobeMarker(rule.Value.Marker, resources),
                Purchase = new(rule.Value.Integers["monthlyBuyLimit"], rule.Value.Strings["monthlyBuyLimitMessage"],
                    rule.Value.Strings["requiresBuyCountry"], rule.Value.RequiredBuyBaseFunctions, []),
                DefaultStats = rule.Value.Stats.Integers,
                HangarType = rule.Value.Integers["hangarType"],
                WeaponSlots = rule.Value.Integers["weapons"],
                WeaponStrings = rule.Value.WeaponStrings,
                RefuelRate = rule.Value.Integers["refuelRate"],
                RepairRate = rule.Value.Integers["repairRate"],
                ShieldCapacity = rule.Value.Stats.Get("shieldCapacity"),
                ShieldRechargeInGeoscape = rule.Value.Stats.Get("shieldRechargeInGeoscape"),
                ShieldRechargeAtBase = rule.Value.Integers["shieldRechargedAtBase"],
                MissilePower = rule.Value.Integers["missilePower"],
                Score = rule.Value.Integers["score"],
                KeepCraftAfterFailedMission = rule.Value.Booleans["keepCraftAfterFailedMission"],
                MaximumAltitude = rule.Value.Integers["maxAltitude"],
                SightRange = rule.Value.Stats.Get("sightRange"),
                RadarRange = rule.Value.Stats.Get("radarRange"),
                RadarChance = rule.Value.Stats.Get("radarChance"),
                MaximumItems = rule.Value.Stats.Get("maxItems"),
                MaximumStorageSpace = rule.Value.Stats.MaximumStorageSpace,
                NotifyWhenRefueled = rule.Value.Booleans["notifyWhenRefueled"],
                Undetectable = rule.Value.Booleans["undetectable"],
                PatrolWithoutFuel = rule.Value.Booleans["patrolWithoutFuel"],
                AutoPatrol = rule.Value.Booleans["autoPatrol"],
                SelectSounds = GeoSounds(rule.Value.SelectSounds, "crafts", rule, "selectSound"),
                TakeoffSounds = GeoSounds(rule.Value.TakeoffSounds, "crafts", rule, "takeoffSound"),
                Spacecraft = rule.Value.Booleans["spacecraft"],
                FixedWeaponSlots = rule.Value.FixedWeapons,
                WeaponTypes = Array.AsReadOnly(rule.Value.WeaponTypes.Select(static slot =>
                    (IReadOnlyList<int>)Array.AsReadOnly(slot.Select(static type => (int)unchecked((sbyte)type)).ToArray())).ToArray()),
                Pilots = rule.Value.Integers["pilots"],
                MaximumSoldiers = rule.Value.Integers["maxSoldiers"],
                MaximumVehicles = rule.Value.Integers["maxVehicles"],
                MaximumSmallSoldiers = rule.Value.Integers["maxSmallSoldiers"],
                MaximumLargeSoldiers = rule.Value.Integers["maxLargeSoldiers"],
                MaximumSmallVehicles = rule.Value.Integers["maxSmallVehicles"],
                MaximumLargeVehicles = rule.Value.Integers["maxLargeVehicles"],
                MaximumSmallUnits = rule.Value.Integers["maxSmallUnits"],
                MaximumLargeUnits = rule.Value.Integers["maxLargeUnits"],
                OnlyOneSoldierGroupAllowed = rule.Value.Booleans["onlyOneSoldierGroupAllowed"],
                AllowedSoldierGroups = rule.Value.AllowedSoldierGroups,
                AllowedArmorGroups = rule.Value.AllowedArmorGroups,
                ArmorGroupLimits = rule.Value.ArmorGroupLimits,
                PilotMinimumStats = rule.Value.PilotMinimumStats,
                RequiredPilotBonuses = rule.Value.RequiredPilotBonuses,
                BattlescapeTerrain = RuntimeBattleRules.Inline(rule.Value.BattlescapeTerrain, resources),
                MapVisible = rule.Value.Booleans["mapVisible"],
                MaximumSkinIndex = rule.Value.Integers["maxSkinIndex"],
                Groups = Array.AsReadOnly(rule.Value.Groups.ToArray()),
                Deployment = Array.AsReadOnly(rule.Value.Deployment.Select(static point => (IReadOnlyList<int>)Array.AsReadOnly(point.ToArray())).ToArray()),
                InventoryTile = Array.AsReadOnly(rule.Value.CraftInventoryTile.ToArray()),
            });

        cancellationToken.ThrowIfCancellationRequested();
        var categoryReplacements = ItemCategoryReplacements(content);
        var items = BuildFamily<ItemRuleFamily, ItemRule, RuntimeItemRule>(
            generation, content.Items.Items, rule => new RuntimeItemRule(
                rule.Value.Values.GetString("name"),
                rule.Value.Values.GetInteger("listOrder"),
                rule.Value.Values.GetInteger("costBuy"),
                rule.Value.Values.GetInteger("costSell"),
                rule.Value.Values.GetInteger("transferTime"),
                rule.Value.Values.GetInteger("weight"),
                rule.Value.Values.Real("size"),
                rule.Value.Values.GetInteger("battleType"),
                rule.Value.Values.GetInteger("clipSize"),
                RequiredMany(researchHandles, rule.Value.Requirements, "items", rule, "requires"),
                Array.AsReadOnly(rule.Value.CompatibleAmmo
                    .Select(group => RequiredMany(itemHandles, group, "items", rule, "compatibleAmmo"))
                    .ToArray()),
                ScriptsFor(scriptBuild.ByOwner, "items", rule.Id))
            {
                Type = rule.Id,
                Damage = RuntimeItemDamageProjection.Create(rule.Value.Damage),
                MeleeDamage = RuntimeItemDamageProjection.Create(rule.Value.MeleeDamage),
                Power = rule.Value.Values.GetInteger("power"),
                MeleePower = rule.Value.Values.GetInteger("meleePower"),
                ArmorValue = rule.Value.Values.GetInteger("armor"),
                Waypoints = rule.Value.Values.GetInteger("waypoints"),
                TwoHanded = rule.Value.Values.Boolean("twoHanded"),
                BlockingBothHands = rule.Value.Values.Boolean("blockBothHands"),
                WaterOnly = rule.Value.Values.Boolean("underwaterOnly"),
                Categories = rule.Value.Categories.Select(category => categoryReplacements.GetValueOrDefault(category, category))
                    .ToFrozenSet(StringComparer.Ordinal),
                Accuracy = new(rule.Value.Actions["Aimed"].Accuracy, rule.Value.Actions["Auto"].Accuracy,
                    rule.Value.Actions["Snap"].Accuracy, rule.Value.Actions["Melee"].Accuracy,
                    rule.Value.Values.GetInteger("accuracyUse"), rule.Value.Values.GetInteger("accuracyMindControl"),
                    rule.Value.Values.GetInteger("accuracyPanic"), rule.Value.Values.GetInteger("accuracyThrow")),
                Purchase = new(rule.Value.Values.GetInteger("monthlyBuyLimit"), rule.Value.Values.GetString("monthlyBuyLimitMessage"),
                    rule.Value.Values.GetString("requiresBuyCountry"), rule.Value.RequiredBuyBaseFunctions, rule.Value.BuyRequirements),
                IsAlien = rule.Value.Values.Boolean("liveAlien"),
                Recoverable = rule.Value.Values.Boolean("recover"),
                CorpseRecoverable = rule.Value.Values.Boolean("recoverCorpse"),
                VehicleFixedAmmoSlot = rule.Value.Values.GetInteger("vehicleFixedAmmoSlot"),
                VehicleArmor = rule.Value.Values.Boolean("fixedWeapon") && content.PersonnelTactical.Units.TryGet(rule.Id, out var vehicleUnit)
                    ? OptionalRuntime(armorHandles, vehicleUnit!.Value.Strings["armor"]) : null,
                PrisonType = rule.Value.Values.GetInteger("prisonType"),
                Recovery = new RuntimeItemRecovery(rule.Value.Values.GetInteger("recoveryPoints"), rule.Value.Values.GetInteger("specialType"),
                    new ReadOnlyDictionary<string, int>(new SortedDictionary<string, int>(
                        rule.Value.RecoveryDividers.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal), StringComparer.Ordinal)),
                    Array.AsReadOnly(rule.Value.RecoveryTransformations.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                        .Select(pair => new RuntimeRecoveryTransformation(new(pair.Key, OptionalRuntime(itemHandles, pair.Key)),
                            Array.AsReadOnly(pair.Value.ToArray()))).ToArray())),
                MonthlyMaintenance = rule.Value.Values.GetInteger("monthlyMaintenance"),
                MonthlySalary = rule.Value.Values.GetInteger("monthlySalary"),
                Battle = RuntimeBattleEquipment.ItemOf(rule, categoryReplacements, content.CampaignStart.Settings.Combat, resources),
            });

        cancellationToken.ThrowIfCancellationRequested();
        var armors = BuildFamily<ArmorRuleFamily, ArmorRule, RuntimeArmorRule>(
            generation, content.PersonnelTactical.Armors, rule => new RuntimeArmorRule(
                rule.Value.Integers["listOrder"],
                rule.Value.Integers["size"],
                rule.Value.EffectiveSpaceOccupied,
                rule.Value.Strings["storeItem"],
                OptionalItem(itemHandles, rule.Value.Strings["storeItem"]))
            {
                MovementType = rule.Value.Integers["movementType"],
                Type = rule.Id,
                Article = rule.Value.Strings["ufopediaType"] is { Length: > 0 } article ? article : rule.Id,
                Group = rule.Value.Integers["group"],
                IsPilotArmor = rule.Value.Booleans["isPilotArmor"],
                InfiniteSupply = rule.Value.InfiniteSupply,
                SoldierTypes = rule.Value.Units,
                Ranks = rule.Value.Ranks,
                RequiredCommendation = rule.Value.Strings["requiresAward"] is var award and not "STR_NULL" ? award : "",
                RequiredBonus = rule.Value.Strings["requiresBonus"] is var bonus and not "STR_NULL" ? bonus : "",
                CorpseGeoscape = OptionalItem(itemHandles, rule.Value.Strings["corpseGeo"]),
                Stats = rule.Value.Stats.Values,
                Vision = new(
                    rule.Value.Integers["visibilityAtDark"],
                    rule.Value.Integers["visibilityAtDay"],
                    rule.Value.Integers["camouflageAtDark"],
                    rule.Value.Integers["camouflageAtDay"],
                    rule.Value.Integers["antiCamouflageAtDark"],
                    rule.Value.Integers["antiCamouflageAtDay"],
                    rule.Value.Integers["heatVision"],
                    rule.Value.Integers["visibilityThroughFire"],
                    rule.Value.Integers["personalLight"],
                    rule.Value.Integers["personalLightHostile"],
                    rule.Value.Integers["personalLightNeutral"]),
                Script = ArmorScriptFields(rule.Value, itemHandles, researchHandles),
                Battle = RuntimeBattleEquipment.ArmorOf(rule, itemPowers, resources),
            });

        cancellationToken.ThrowIfCancellationRequested();
        var soldiers = BuildFamily<SoldierRuleFamily, SoldierRule, RuntimeSoldierRule>(
            generation, content.PersonnelTactical.Soldiers, rule => new RuntimeSoldierRule(
                rule.Value.Integers["listOrder"],
                rule.Value.Integers["group"],
                rule.Value.Integers["costBuy"],
                rule.Value.Integers["costSalary"],
                rule.Value.Integers["transferTime"],
                rule.Value.Booleans["allowPromotion"],
                rule.Value.Booleans["allowPiloting"],
                RequiredRule(armorHandles, rule.Value.Strings["armor"], "soldiers", rule, "armor"),
                References(researchHandles, rule.Value.Requirements),
                RequiredMany(skillHandles, rule.Value.Skills, "soldiers", rule, "skills"),
                ScriptsFor(scriptBuild.ByOwner, "soldiers", rule.Id))
            {
                Purchase = new(rule.Value.Integers["monthlyBuyLimit"], rule.Value.Strings["monthlyBuyLimitMessage"],
                    rule.Value.Strings["requiresBuyCountry"], rule.Value.RequiredBuyBaseFunctions, []),
                MinimumStats = rule.Value.MinimumStats.Values,
                MaximumStats = rule.Value.MaximumStats.Values,
                StatCaps = rule.Value.StatCaps.Values,
                TrainingStatCaps = rule.Value.TrainingStatCaps.Values,
                DogfightExperience = rule.Value.DogfightExperience.Values,
                FemaleFrequency = rule.Value.Integers["femaleFrequency"],
                Value = rule.Value.Integers["value"],
                NamePools = options.SoldierNamePools.GetValueOrDefault(rule.Id) ?? [],
                SpawnedTemplate = RuntimeSoldierTemplateLoader.Read(rule.Value.SpawnedSoldierTemplate),
                RankCount = rule.Value.RankStrings.Count,
                RankStrings = rule.Value.RankStrings,
                StatStrings = Array.AsReadOnly(CampaignStartSettingsComposer.ReadStatStrings(rule.Value.StatStrings).ToArray()),
                Look = RuntimeSoldierLook.Of(rule.Value, resources),
                Salaries = Array.AsReadOnly(new[] { rule.Value.Integers["costSalary"], rule.Value.Integers["costSalarySquaddie"],
                    rule.Value.Integers["costSalarySergeant"], rule.Value.Integers["costSalaryCaptain"],
                    rule.Value.Integers["costSalaryColonel"], rule.Value.Integers["costSalaryCommander"] }),
            });

        cancellationToken.ThrowIfCancellationRequested();
        var settings = BuildCampaignSettings(content.CampaignStart.Settings) with
        {
            Globe = RuntimeGlobeLoader.Load(content.CampaignStart.Settings.GlobeLayers, options.Files),
            BuildTimeReductionScaling = content.CampaignStart.Settings.BuildTimeReductionScaling,
            CustomTrainingFactor = content.CampaignStart.Settings.CustomTrainingFactor,
            ManaWoundThreshold = content.CampaignStart.Settings.ManaWoundThreshold,
            HealthWoundThreshold = content.CampaignStart.Settings.HealthWoundThreshold,
            EscortRange = content.CampaignStart.Settings.EscortRange,
            DrawEnemyRadarCircles = content.CampaignStart.Settings.DrawEnemyRadarCircles,
            GlobeLabels = Array.AsReadOnly(content.CampaignStart.GlobeLabels.Rules.Select(static rule => new RuntimeGlobeLabel(
                rule.Id, rule.Value.LabelLongitude, rule.Value.LabelLatitude, rule.Value.LabelColor, rule.Value.ZoomLevel)).ToArray()),
            MaximumViewDistance = content.CampaignStart.Settings.MaximumViewDistance,
            MaximumDarknessToSeeUnits = content.CampaignStart.Settings.MaximumDarknessToSeeUnits,
            AlienInventory = content.CampaignStart.Settings.AlienInventory,
            HunterKillerFastRetarget = content.CampaignStart.Settings.HunterKillerFastRetarget,
            AllowAlienBasesOnWrongTextures = content.CampaignStart.Settings.AllowAlienBasesOnWrongTextures,
            AllowCountriesToCancelAlienPact = content.CampaignStart.Settings.AllowCountriesToCancelAlienPact,
            BuildInfiltrationBaseCloseToTheCountry = content.CampaignStart.Settings.BuildInfiltrationBaseCloseToTheCountry,
            InfiltrateRandomCountryInTheRegion = content.CampaignStart.Settings.InfiltrateRandomCountryInTheRegion,
            AiPickUpWeaponsMoreActively = content.CampaignStart.Settings.AiPickUpWeaponsMoreActively,
            AiPickUpWeaponsMoreActivelyCivilians = content.CampaignStart.Settings.AiPickUpWeaponsMoreActivelyCivilians,
            Interception = content.CampaignStart.Settings.Interception,
            Combat = content.CampaignStart.Settings.Combat,
            Monthly = content.CampaignStart.Settings.Monthly,
            Debriefing = content.CampaignStart.Settings.Debriefing,
            PsiRequirements = PsiRequirements(content, researchHandles),
            DefeatScore = content.CampaignStart.Settings.DefeatScore,
            DefeatFunds = content.CampaignStart.Settings.DefeatFunds,
            ExtendedHwpLoadOrder = content.CampaignStart.Settings.ExtendedHwpLoadOrder,
            ExtendedForceSpawn = content.CampaignStart.Settings.ExtendedForceSpawn,
            ExtendedInventorySlotSorting = content.CampaignStart.Settings.ExtendedInventorySlotSorting,
            ExtendedItemReloadCost = content.CampaignStart.Settings.ExtendedItemReloadCost,
            ExtendedRunningCost = content.CampaignStart.Settings.ExtendedRunningCost,
            ExtendedMovementCostRounding = content.CampaignStart.Settings.ExtendedMovementCostRounding,
            ExtendedMeleeReactions = content.CampaignStart.Settings.ExtendedMeleeReactions,
            ExtendedBerserkWithAimed = content.CampaignStart.Settings.ExtendedBerserkWithAimed,
            TooMuchSmokeThreshold = content.CampaignStart.Settings.TooMuchSmokeThreshold,
            MaximumStaticLightDistance = content.CampaignStart.Settings.MaximumStaticLightDistance,
            MaximumDynamicLightDistance = content.CampaignStart.Settings.MaximumDynamicLightDistance,
            EnhancedLighting = content.CampaignStart.Settings.EnhancedLighting,
            ShareAmmoCategories = content.CampaignStart.Settings.ShareAmmoCategories,
            BaseDefenseMapFromLocation = content.CampaignStart.Settings.BaseDefenseMapFromLocation,
            AlienFuelName = content.CampaignStart.Settings.AlienFuelName,
            AlienFuelQuantity = content.CampaignStart.Settings.AlienFuelQuantity,
            BughuntMinTurn = content.CampaignStart.Settings.BughuntMinTurn,
            BughuntMaxEnemies = content.CampaignStart.Settings.BughuntMaxEnemies,
            BughuntRank = content.CampaignStart.Settings.BughuntRank,
            BughuntLowMorale = content.CampaignStart.Settings.BughuntLowMorale,
            BughuntTimeUnitsLeft = content.CampaignStart.Settings.BughuntTimeUnitsLeft,
            OperationNamesFirst = content.CampaignStart.Settings.OperationNamesFirst,
            OperationNamesLast = content.CampaignStart.Settings.OperationNamesLast,
            AlienItemLevels = Array.AsReadOnly(content.CampaignStart.Settings.AlienItemLevels
                .Select(static levels => (IReadOnlyList<int>)Array.AsReadOnly(levels.ToArray())).ToArray()),
            StatAdjustments = Array.AsReadOnly(content.CampaignStart.Settings.StatAdjustments.Select(static adjustment =>
                new RuntimeStatAdjustment(
                    new ReadOnlyDictionary<string, short>(adjustment.StatGrowth.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)),
                    new ReadOnlyDictionary<string, short>(adjustment.StatGrowthAbsolute.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)),
                    adjustment.AimMultiplier, adjustment.ArmorMultiplier, adjustment.ArmorMultiplierAbsolute)).ToArray()),
            DifficultyDemigod = content.CampaignStart.Settings.DifficultyDemigod,
            Cutscenes = new ReadOnlyDictionary<string, RuntimeCutscene>(new SortedDictionary<string, RuntimeCutscene>(
                content.Presentation.Videos.Rules.ToDictionary(static rule => rule.Id,
                    static rule => new RuntimeCutscene(rule.Value.WinGame, rule.Value.LoseGame), StringComparer.Ordinal),
                StringComparer.Ordinal)),
        };
        var compatibility = new RuntimeRuleCompatibilitySidecar(CompatibilityEntries(content));
        var catalog = new RuntimeRuleCatalog(
            generation,
            countries,
            regions,
            facilities,
            crafts,
            BuildFamily<CraftWeaponRuleFamily, CraftWeaponRule, RuntimeCraftWeaponRule>(generation,
                content.EquipmentProduction.CraftWeapons, rule => new RuntimeCraftWeaponRule(rule.Value.Integers["ammoMax"],
                    rule.Value.Integers["rearmRate"], rule.Value.Launcher, rule.Value.Clip, rule.Value.Stats.Integers)
                {
                    StatisticalBulletSaving = rule.Value.Booleans["bulletSaving"],
                    BonusStorageSpace = rule.Value.Stats.MaximumStorageSpace,
                    Damage = rule.Value.Integers["damage"],
                    ShieldDamageModifier = rule.Value.Integers["shieldDamageModifier"],
                    Range = rule.Value.Integers["range"],
                    Accuracy = rule.Value.Integers["accuracy"],
                    ReloadCautious = rule.Value.Integers["reloadCautious"],
                    ReloadStandard = rule.Value.Integers["reloadStandard"],
                    ReloadAggressive = rule.Value.Integers["reloadAggressive"],
                    ProjectileType = rule.Value.Integers["projectileType"],
                    ProjectileSpeed = rule.Value.Integers["projectileSpeed"],
                    WeaponType = rule.Value.Integers["weaponType"],
                    TractorBeamPower = rule.Value.Integers["tractorBeamPower"],
                    UnifiedDamageFormula = rule.Value.Booleans["unifiedDamageFormula"],
                    UnderwaterOnly = rule.Value.Booleans["underwaterOnly"],
                    Sound = GeoSound(rule.Value.Sound, "craftWeapons", rule, "sound"),
                }),
            items,
            soldiers,
            armors,
            BuildFamily<UnitRuleFamily, UnitRule, RuntimeUnitRule>(generation,
                content.PersonnelTactical.Units, rule => new(rule.Id)
                {
                    Battle = RuntimeBattleEquipment.UnitOf(rule, resources),
                    Value = rule.Value.Integers["value"],
                    CivilianRecoveryType = rule.Value.Strings["civilianRecoveryType"],
                    SpawnedPersonName = rule.Value.Strings["spawnedPersonName"],
                    SpawnedTemplate = RuntimeSoldierTemplateLoader.Read(rule.Value.SpawnedSoldierTemplate),
                    // The typed catalog already rejects missing unit armor.
                    Armor = OptionalRuntime(armorHandles, rule.Value.Strings["armor"]),
                    SpawnUnit = OptionalRequired(unitHandles, rule.Value.Strings["spawnUnit"], "units", rule, "spawnUnit"),
                    LiveAlien = rule.Value.Strings["liveAlien"] == "\0"
                        ? OptionalItem(itemHandles, rule.Id)
                        : rule.Value.Strings["liveAlien"] is "" or "STR_NONE" ? null
                        : OptionalRequired(itemHandles, rule.Value.Strings["liveAlien"], "units", rule, "liveAlien"),
                    CivilianRecoveryItem = rule.Value.Strings["civilianRecoveryType"] is "" or "\0" or "STR_NONE" or "STR_ENGINEER" or "STR_SCIENTIST" ||
                        soldierHandles.ContainsKey(rule.Value.Strings["civilianRecoveryType"]) ? null
                        : OptionalRequired(itemHandles, rule.Value.Strings["civilianRecoveryType"], "units", rule, "civilianRecoveryType"),
                }),
            BuildFamily<InventoryRuleFamily, InventoryRule, RuntimeInventoryRule>(generation,
                content.PersonnelTactical.Inventories, rule => new(rule.Id, rule.Value.Type, rule.Value.Hand)
                {
                    Costs = rule.Value.Costs.ToFrozenDictionary(StringComparer.Ordinal),
                }),
            BuildFamily<SoldierBonusRuleFamily, SoldierBonusRule, RuntimeSoldierBonusRule>(generation,
                content.PersonnelTactical.Bonuses, rule => new(rule.Value.ListOrder, rule.Value.Stats.Values)
                {
                    Sides = Array.AsReadOnly([rule.Value.Integers["frontArmor"],
                        unchecked(rule.Value.Integers["sideArmor"] + rule.Value.Integers["leftArmorDiff"]), rule.Value.Integers["sideArmor"],
                        rule.Value.Integers["rearArmor"], rule.Value.Integers["underArmor"]]),
                    VisibilityAtDark = rule.Value.Integers["visibilityAtDark"],
                    VisibilityAtDay = rule.Value.Integers["visibilityAtDay"],
                    PsiVision = rule.Value.Integers["psiVision"],
                    VisibilityThroughSmoke = rule.Value.Integers["heatVision"],
                    VisibilityThroughFire = rule.Value.Integers["visibilityThroughFire"],
                    Recovery = rule.Value.Recovery,
                }),
            BuildFamily<SoldierTransformationRuleFamily, SoldierTransformationRule, RuntimeSoldierTransformationRule>(generation,
                content.PersonnelTactical.Transformations, rule => new(rule.Value.Strings, rule.Value.Integers,
                    rule.Value.Booleans, rule.Value.Requirements, rule.Value.RequiredBaseFunctions,
                    rule.Value.AllowedSoldierTypes, rule.Value.RequiredPreviousTransformations,
                    rule.Value.ForbiddenPreviousTransformations, rule.Value.RemovedTransformations,
                    rule.Value.RequiredItems, rule.Value.RequiredCommendations,
                    new ReadOnlyDictionary<string, IReadOnlyDictionary<string, short>>(rule.Value.StatSets.ToDictionary(
                        pair => pair.Key, pair => pair.Value.Values, StringComparer.Ordinal)), rule.Value.Events)),
            BuildFamily<CommendationRuleFamily, CommendationRule, RuntimeCommendationRule>(generation,
                content.PersonnelTactical.Commendations, rule => new(rule.Value.SoldierBonusTypes)
                {
                    Criteria = Array.AsReadOnly(rule.Value.Criteria
                        .OrderBy(static pair => Encoding.UTF8.GetBytes(pair.Key), Utf8ByteOrder).ToArray()),
                    KillCriteria = rule.Value.KillCriteria,
                    MissionMarkers = rule.Value.MissionMarkers,
                    MissionTypes = rule.Value.MissionTypes,
                    Requires = rule.Value.Requirements,
                    Units = rule.Value.Units,
                }),
            BuildFamily<SkillRuleFamily, SkillRule, RuntimeSkillRule>(generation, content.PersonnelTactical.Skills, rule => new(
                rule.Id, rule.Value.TargetMode, rule.Value.BattleType, rule.Value.IsPsiRequired, rule.Value.CheckHandsOnly, rule.Value.CheckHandsOnly2,
                RuntimeBattleEquipment.Coalesce(rule.Value.Cost), RuntimeBattleEquipment.Coalesce(rule.Value.Flat), rule.Value.CompatibleWeapons, rule.Value.RequiredBonuses)),
            BuildFamily<ResearchRuleFamily, ResearchRule, RuntimeResearchRule>(generation,
                content.EquipmentProduction.Research, rule => new(
                    rule.Value.EffectiveLookup(rule.Id), rule.Value.SpawnedItem, rule.Value.SpawnedItemCount,
                    rule.Value.SpawnedItemList, rule.Value.DecreaseCounters,
                    rule.Value.IncreaseCounters, rule.Value.SpawnedEvent,
                    rule.Value.Cost, rule.Value.Points, rule.Value.Dependencies, rule.Value.Unlocks,
                    rule.Value.Disables, rule.Value.Reenables, rule.Value.GetOneFree,
                    rule.Value.SequentialGetOneFree,
                    rule.Value.GetOneFreeProtected, rule.Value.Requirements,
                    rule.Value.RequiredBaseFunctions,
                    // RuleResearch::afterLoad treats an empty neededItem like a missing one.
                    rule.Value.NeededItem is { Length: > 0 } neededItem ? neededItem
                        : rule.Value.NeedItem && itemHandles.ContainsKey(rule.Id) ? rule.Id : null,
                    rule.Value.NeedItem,
                    rule.Value.DestroyItem, rule.Value.ReturnsItem, rule.Value.Repeatable,
                    rule.Value.ListOrder, rule.Value.Events)
                { UnlockFinalMission = rule.Id == finalResearch, Cutscene = rule.Value.Cutscene }),
            BuildFamily<ManufactureRuleFamily, ManufactureRule, RuntimeManufactureRule>(generation,
                manufacture, rule => new(
                    rule.Value.Category, rule.Value.Requirements, rule.Value.RequiredBaseFunctions,
                    rule.Value.Space, rule.Value.Time, rule.Value.Cost, rule.Value.Points,
                    rule.Value.Refund,
                    Array.AsReadOnly(rule.Value.RequiredItems.Select(pair => RequiredMaterial(pair.Key, pair.Value)).ToArray()),
                    Array.AsReadOnly((rule.Value.Category == "STR_CRAFT" ? rule.Value.EffectiveProducedItems().Take(1) : rule.Value.EffectiveProducedItems()).Select(pair => ProducedMaterial(
                            pair.Key, pair.Value, rule.Value.Category == "STR_CRAFT")).ToArray()),
                    rule.Value.RandomProducedItems, rule.Value.SpawnedPersonType,
                    rule.Value.SpawnedPersonName,
                    RuntimeSoldierTemplateLoader.Read(rule.Value.SpawnedSoldierTemplate),
                    rule.Value.TransferTimes, rule.Value.ListOrder,
                    rule.Value.Events)),
            BuildFamily<EventRuleFamily, EventRule, RuntimeEventRule>(generation, content.MissionEvents.Events,
                static rule => new(rule.Value.Integers["timer"], rule.Value.Integers["timerRandom"],
                    rule.Value.Strings["interruptResearch"],
                    Array.AsReadOnly(rule.Value.AdhocMissionScriptTags.ToArray()))
                { Payload = EventPayload(rule.Value) }),
            BuildFamily<UfoRuleFamily, UfoRule, RuntimeUfoRule>(generation, content.EquipmentProduction.Ufos,
                rule => BuildUfo(rule.Id, rule.Value) with
                {
                    FireSound = GeoSound(rule.Value.Sounds["fireSound"], "ufos", rule, "fireSound"),
                    AlertSound = GeoSound(rule.Value.Sounds["alertSound"], "ufos", rule, "alertSound"),
                    HuntAlertSound = GeoSound(rule.Value.Sounds["huntAlertSound"], "ufos", rule, "huntAlertSound"),
                    HitSound = GeoSound(rule.Value.Sounds["hitSound"], "ufos", rule, "hitSound"),
                }),
            BuildFamily<UfoTrajectoryRuleFamily, UfoTrajectoryRule, RuntimeUfoTrajectoryRule>(generation,
                content.MissionEvents.UfoTrajectories, static rule => new(rule.Value.GroundTimer,
                    Array.AsReadOnly(rule.Value.Waypoints.Select(static waypoint => new RuntimeTrajectoryWaypoint(
                        waypoint.Zone, waypoint.Altitude, waypoint.Speed)).ToArray()))),
            BuildFamily<AlienMissionRuleFamily, AlienMissionRule, RuntimeAlienMissionRule>(generation,
                content.MissionEvents.AlienMissions, rule => BuildAlienMission(rule.Id, rule.Value)),
            BuildFamily<AlienDeploymentRuleFamily, AlienDeploymentRule, RuntimeAlienDeploymentRule>(generation,
                content.TerrainDeployment.AlienDeployments, rule => BuildAlienDeployment(rule.Id, rule.Value, rule.LastUpdateSource) with
                {
                    AlertSound = GeoSound(rule.Value.AlertSound, "alienDeployments", rule, "alertSound"),
                }),
            BuildFamily<AlienRaceRuleFamily, AlienRaceRule, RuntimeAlienRaceRule>(generation, content.TerrainDeployment.AlienRaces,
                static rule => new RuntimeAlienRaceRule(rule.Id, rule.Value.RetaliationAggression,
                    Array.AsReadOnly(rule.Value.RetaliationMissionWeights.Select(static entry =>
                        new RuntimeWeightedTimeline(entry.Key, entry.Value)).ToArray()))
                {
                    BaseCustomDeploy = rule.Value.BaseCustomDeploy,
                    BaseCustomMission = rule.Value.BaseCustomMission,
                    Members = Array.AsReadOnly(rule.Value.Members.ToArray()),
                    RandomMembers = Array.AsReadOnly(rule.Value.RandomMembers.Select(static set => (IReadOnlyList<string>)Array.AsReadOnly(set.ToArray())).ToArray()),
                }),
            BuildFamily<StartingConditionRuleFamily, StartingConditionRule, RuntimeStartingCondition>(generation,
                content.TerrainDeployment.StartingConditions, static rule => new RuntimeStartingCondition(
                    rule.Value.NameCollections["allowedCraft"], rule.Value.NameCollections["forbiddenCraft"],
                    rule.Value.NameCollections["allowedSoldierTypes"], rule.Value.NameCollections["forbiddenSoldierTypes"],
                    rule.Value.RequiredItems, rule.Value.DestroyRequiredItems, rule.Value.RequireCommanderOnboard)
                {
                    CraftTransformations = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                        new Dictionary<string, string>(rule.Value.CraftTransformations, StringComparer.Ordinal)),
                    AllowedArmors = Array.AsReadOnly(rule.Value.NameCollections["allowedArmors"].ToArray()),
                    ForbiddenArmors = Array.AsReadOnly(rule.Value.NameCollections["forbiddenArmors"].ToArray()),
                    ForbiddenArmorsInNextStage = Array.AsReadOnly(rule.Value.NameCollections["forbiddenArmorsInNextStage"].ToArray()),
                    DefaultArmor = new System.Collections.ObjectModel.ReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>(
                        rule.Value.DefaultArmor.ToDictionary(static pair => pair.Key, static pair => (IReadOnlyDictionary<string, int>)
                            new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(
                                new Dictionary<string, int>(pair.Value, StringComparer.Ordinal)), StringComparer.Ordinal)),
                    RestrictsEquipment = EquipmentRestrictionKeys.Any(key => rule.Value.NameCollections[key].Count != 0),
                    AllowedVehicles = Array.AsReadOnly(rule.Value.NameCollections["allowedVehicles"].ToArray()),
                    ForbiddenVehicles = Array.AsReadOnly(rule.Value.NameCollections["forbiddenVehicles"].ToArray()),
                    AllowedItems = Array.AsReadOnly(rule.Value.NameCollections["allowedItems"].ToArray()),
                    ForbiddenItems = Array.AsReadOnly(rule.Value.NameCollections["forbiddenItems"].ToArray()),
                    AllowedItemCategories = Array.AsReadOnly(rule.Value.NameCollections["allowedItemCategories"].ToArray()),
                    ForbiddenItemCategories = Array.AsReadOnly(rule.Value.NameCollections["forbiddenItemCategories"].ToArray()),
                }),
            BuildFamily<MissionScriptRuleFamily, StrategicScriptRule, RuntimeMissionScriptRule>(generation,
                content.MissionEvents.MissionScripts, rule => BuildMissionScript(rule, "missionScripts")),
            BuildFamily<AdhocScriptRuleFamily, StrategicScriptRule, RuntimeMissionScriptRule>(generation,
                content.MissionEvents.AdhocScripts, rule => BuildMissionScript(rule, "adhocScripts")),
            BuildFamily<ArcScriptRuleFamily, StrategicScriptRule, RuntimeArcScriptRule>(generation,
                content.MissionEvents.ArcScripts, rule => new(BuildScriptCriteria(rule.Value), rule.Value.Integers["maxArcs"],
                    References(researchHandles, rule.Value.Sequential), ScriptWeights(researchHandles, rule.Value.Random))),
            BuildFamily<EventScriptRuleFamily, StrategicScriptRule, RuntimeEventScriptRule>(generation,
                content.MissionEvents.EventScripts, rule => new(BuildScriptCriteria(rule.Value), rule.Value.Booleans["affectsGameProgression"],
                    References(eventHandles, rule.Value.Sequential), ScriptWeights(eventHandles, rule.Value.Random),
                    ScriptTimeline(eventHandles, rule.Value.EventWeights))),
            scriptBuild.Family,
            settings)
        {
            Battle = RuntimeBattleRules.Link(content.TerrainDeployment, resources, RuntimeBattleEquipment.Link(content.PersonnelTactical, content.EquipmentProduction, resources),
                content.Presentation.Special, content.MissionEvents.Ufopaedia),
        };
        cancellationToken.ThrowIfCancellationRequested();
        return new RuntimeRuleLinkResult(catalog, compatibility, Array.AsReadOnly(issues.ToArray()));

        RuntimeMissionScriptRule BuildMissionScript(TypedRule<StrategicScriptRule> owner, string family)
        {
            var value = owner.Value;
            bool? siteType = null;
            var firstMission = true;
            // Mod::loadAll derives the objective from the first ordinal ID across all months.
            // It rejects a missing first ID, but skips later missing IDs during consistency checks.
            foreach (var id in value.MissionWeights.SelectMany(entry => entry.Weights.Keys).Distinct(StringComparer.Ordinal)
                         .Order(StringComparer.Ordinal))
            {
                if (!content.MissionEvents.AlienMissions.TryGet(id, out var mission))
                {
                    if (firstMission)
                        Report(family, owner.Id, "missionWeights", id, "Referenced alien mission does not exist.", owner.LastUpdateSource);
                    firstMission = false;
                    continue;
                }
                firstMission = false;
                var isSite = mission!.Value.Integers["objective"] == (int)RuntimeMissionObjective.Site;
                if (siteType is { } previous && previous != isSite)
                    Report(family, owner.Id, "missionWeights", id,
                        "A mission script cannot mix site and non-site objectives.", owner.LastUpdateSource);
                siteType ??= isSite;
            }
            return new(BuildScriptCriteria(value), value.Strings["varName"], value.Integers["label"],
                value.Integers["targetBaseOdds"], value.Integers["maxRuns"], value.Integers["avoidRepeats"],
                value.Integers["startDelay"], value.Integers["randomDelay"], value.Booleans["useTable"], siteType ?? false,
                Array.AsReadOnly(value.Conditionals.ToArray()), Array.AsReadOnly(value.Tags.ToArray()),
                ScriptTimeline(missionHandles, value.MissionWeights), ScriptTimeline(raceHandles, value.RaceWeights),
                ScriptTimeline(regionHandles, value.RegionWeights));
        }

        RuntimeScriptCriteria BuildScriptCriteria(StrategicScriptRule value) => new(
            value.Integers["firstMonth"], value.Integers["lastMonth"], value.Integers["executionOdds"],
            value.Integers["minDifficulty"], value.Integers["maxDifficulty"],
            value.Integers["minScore"], value.Integers["maxScore"], value.Longs["minFunds"], value.Longs["maxFunds"],
            value.Strings["missionVarName"], value.Strings["missionMarkerName"], value.Integers["counterMin"], value.Integers["counterMax"],
            ScriptTriggers(researchHandles, value.Triggers["researchTriggers"]),
            ScriptTriggers(itemHandles, value.Triggers["itemTriggers"]),
            ScriptTriggers(facilityHandles, value.Triggers["facilityTriggers"]),
            ScriptTriggers(soldierHandles, value.Triggers["soldierTypeTriggers"]),
            ScriptTriggers(regionHandles, value.Triggers["xcomBaseInRegionTriggers"]),
            ScriptTriggers(countryHandles, value.Triggers["xcomBaseInCountryTriggers"]),
            ScriptTriggers(countryHandles, value.Triggers["pactCountryTriggers"]));

        RuntimeUfoRule BuildUfo(string id, UfoRule source)
        {
            var stats = UfoStats(source.Stats);
            var bonuses = source.RaceBonuses.ToDictionary(
                static pair => pair.Key, pair => UfoStats(pair.Value), StringComparer.Ordinal);
            return new RuntimeUfoRule(
                source.Size,
                // RuleUfo::getDefaultVisibility falls back to the vanilla 15*(3-size) ladder.
                source.Integers["visibility"] != 0 ? source.Integers["visibility"] : source.Size switch
                {
                    "STR_VERY_SMALL" => -30,
                    "STR_SMALL" => -15,
                    "STR_MEDIUM_UC" => 0,
                    "STR_LARGE" => 15,
                    "STR_VERY_LARGE" => 30,
                    _ => 0,
                },
                source.Integers["missionScore"],
                source.Integers["fakeWaterLandingChance"],
                source.Integers["hunterKillerPercentage"],
                source.Integers["huntMode"],
                source.Integers["huntSpeed"],
                source.Integers["huntBehavior"],
                source.Booleans["unmanned"],
                source.Booleans["instaHyper"],
                source.Booleans["noAlert"],
                GlobeMarker(source.Marker, resources),
                GlobeMarker(source.LandedMarker, resources),
                GlobeMarker(source.CrashedMarker, resources),
                stats,
                new ReadOnlyDictionary<string, RuntimeUfoStats>(bonuses),
                ScriptsFor(scriptBuild.ByOwner, "ufos", id))
            {
                Radius = source.EffectiveRadius,
                WeaponRange = source.Integers["range"],
                WeaponPower = source.Integers["power"],
                WeaponReload = source.Integers["reload"],
                Score = source.Integers["score"],
                BreakOffTime = source.Integers["breakOffTime"],
                SoftlockThreshold = source.Integers["softlockThreshold"],
                MissilePower = source.Integers["missilePower"],
                MissileStopChance = source.Integers["missileStopChance"],
                SplashdownSurvivalChance = source.Integers["splashdownSurvivalChance"],
                BlobSize = source.Integers["blobSize"] is > -1 and < 8 ? source.Integers["blobSize"] : source.Size switch
                {
                    "STR_VERY_SMALL" => 0,
                    "STR_SMALL" => 1,
                    "STR_MEDIUM_UC" => 2,
                    "STR_LARGE" => 3,
                    _ => 4,
                },
                BattlescapeTerrain = RuntimeBattleRules.Inline(source.BattlescapeTerrain, resources),
            };
        }

        static RuntimeUfoStats UfoStats(UfoStats source) => new(
            source.Craft.Get("speedMax"),
            source.Craft.Get("accel"),
            source.Craft.Get("damageMax"),
            source.Craft.Get("radarRange"),
            source.Craft.Get("radarChance"),
            source.Craft.Get("sightRange"),
            source.Craft.Get("shieldCapacity"),
            source.Craft.Get("shieldRecharge"),
            source.Craft.Get("shieldRechargeInGeoscape"),
            source.MissionCustomDeployment)
        {
            FuelMaximum = source.Craft.Get("fuelMax"),
            CraftCustomDeployment = source.CraftCustomDeployment,
            HitBonus = source.Craft.Get("hitBonus"),
            AvoidBonus = source.Craft.Get("avoidBonus"),
            AvoidBonus2 = source.Craft.Get("avoidBonus2"),
            PowerBonus = source.Craft.Get("powerBonus"),
            Armor = source.Craft.Get("armor"),
            ShieldBleedThrough = source.Craft.Get("shieldBleedThrough"),
            MaximumUnits = source.Craft.Get("soldiers"),
            MaximumVehicles = source.Craft.Get("vehicles"),
            MaximumItems = source.Craft.Get("maxItems"),
        };

        RuntimeAlienMissionRule BuildAlienMission(string id, AlienMissionRule source)
        {
            var objective = source.Integers["objective"];
            if (!Enum.IsDefined((RuntimeMissionObjective)objective))
                issues.Add(new RuntimeRuleLinkIssue("alienMissions", id, "objective", objective.ToString(CultureInfo.InvariantCulture),
                    $"Mission objective {objective} is not supported.", null));
            var operation = source.Integers["operationType"];
            if (!Enum.IsDefined((RuntimeMissionOperationType)operation))
                issues.Add(new RuntimeRuleLinkIssue("alienMissions", id, "operationType", operation.ToString(CultureInfo.InvariantCulture),
                    $"Mission operation type {operation} is not supported.", null));
            var waves = source.Waves.Select(wave => new RuntimeMissionWave(
                wave.Ufo,
                OptionalRuntime(ufoHandles, wave.Ufo),
                OptionalRuntime(deploymentHandles, wave.Ufo),
                wave.Count,
                wave.Trajectory,
                OptionalRuntime(trajectoryHandles, wave.Trajectory),
                wave.Timer,
                wave.Objective,
                wave.ObjectiveOnTheLandingSite,
                wave.ObjectiveOnXcomBase,
                wave.HunterKillerPercentage,
                wave.HuntMode,
                wave.HuntBehavior,
                wave.Escort,
                wave.InterruptPercentage)).ToArray();
            return new RuntimeAlienMissionRule(
                (RuntimeMissionObjective)objective,
                source.Integers["points"],
                source.Integers["spawnZone"],
                source.Integers["retaliationOdds"],
                source.Integers["targetBaseOdds"],
                (RuntimeMissionOperationType)operation,
                source.Integers["operationSpawnZone"],
                source.Strings["operationBaseType"],
                OptionalRuntime(deploymentHandles, source.Strings["operationBaseType"]),
                source.Strings["spawnUfo"],
                OptionalRuntime(ufoHandles, source.Strings["spawnUfo"]),
                source.Strings["siteType"],
                OptionalRuntime(deploymentHandles, source.Strings["siteType"]),
                source.Strings["interruptResearch"],
                OptionalRuntime(researchHandles, source.Strings["interruptResearch"]),
                source.Booleans["skipScoutingPhase"],
                source.Booleans["endlessInfiltration"],
                source.Booleans["multiUfoRetaliation"],
                source.Booleans["multiUfoRetaliationExtra"],
                source.Booleans["ignoreBaseDefenses"],
                source.Booleans["instaHyper"],
                source.Booleans["despawnEvenIfTargeted"],
                source.Booleans["respawnUfoAfterSiteDespawn"],
                source.Booleans["showAlienBase"],
                Array.AsReadOnly(waves),
                source.MissionWeights,
                Timeline(source.RaceWeights),
                Timeline(source.RegionWeights));
        }

        RuntimeDeploymentDebriefing BuildDeploymentDebriefing(
            string id, AlienDeploymentRule source, RuleOperationSource? origin)
        {
            // Mod::getVideo and getDeployment with the error flag throw "Video <id> not found" and "Alien Deployment <id> not found";
            // only the empty name is no name here. A STR_NULL ("\0") name passes the reference's lookup (Mod::getRule) and then crashes or
            // acts on a null rule, so the port refuses it like an unknown name. The reference throws when the battle ends that way, the port
            // when the rules link (ADR 0044).
            string Cutscene(string property)
            {
                var name = source.Strings[property];
                if (name.Length != 0 && !videoIds.Contains(name))
                    Report("alienDeployments", id, property, name, $"Video {name} not found", origin);
                return name;
            }
            var nextStageId = source.Strings["nextStage"];
            var nextStage = new RuntimeRuleReference<AlienDeploymentRuleFamily>(nextStageId, OptionalRuntime(deploymentHandles, nextStageId));
            if (nextStageId.Length != 0 && nextStage.Handle is null)
                Report("alienDeployments", id, "nextStage", nextStageId, $"Alien Deployment {nextStageId} not found", origin);
            RuntimeRuleReference<TFamily> Optional<TFamily>(Dictionary<string, RuleHandle<TFamily>> handles, string name) =>
                new(name, OptionalRuntime(handles, name));
            RuntimeObjectiveLine Line(DeploymentObjectiveText objective, string missionText) =>
                new(objective.Text, objective.Score, missionText);
            return new RuntimeDeploymentDebriefing
            {
                ObjectiveComplete = Line(source.ObjectiveComplete, source.Strings["missionCompleteText"]),
                ObjectiveFailed = Line(source.ObjectiveFailed, source.Strings["missionFailedText"]),
                AbortPenalty = source.Integers["abortPenalty"],
                UnlockedResearch = Optional(researchHandles, source.Strings["unlockedResearch"]),
                UnlockedResearchOnFailure = Optional(researchHandles, source.Strings["unlockedResearchOnFailure"]),
                MissionBountyItem = Optional(itemHandles, source.Strings["missionBountyItem"]),
                MissionBountyItemCount = source.Integers["missionBountyItemCount"],
                SuccessEvents = ScriptWeights(eventHandles, Weights(id, "successEvents", source.SuccessEvents)),
                FailureEvents = ScriptWeights(eventHandles, Weights(id, "failureEvents", source.FailureEvents)),
                CounterSuccess = source.Strings["counterSuccess"],
                DecreaseCounterSuccess = source.Strings["decreaseCounterSuccess"],
                WinCutscene = Cutscene("winCutscene"),
                LoseCutscene = Cutscene("loseCutscene"),
                AbortCutscene = Cutscene("abortCutscene"),
                KeepCraftAfterFailedMission = source.Booleans["keepCraftAfterFailedMission"],
                AllowObjectiveRecovery = source.Booleans["allowObjectiveRecovery"],
                IgnoreLivingCivilians = source.Booleans["ignoreLivingCivilians"],
                NextStage = nextStage,
            };
        }

        RuntimeAlienDeploymentRule BuildAlienDeployment(string id, AlienDeploymentRule source, RuleOperationSource? origin)
        {
            var evolution = source.AlienRaceEvolution
                .Select(node => ReadEvolution(id, node))
                .Where(static entry => entry is not null)
                .Select(static entry => entry!)
                .ToArray();
            return new RuntimeAlienDeploymentRule(
                source.Strings["markerName"],
                source.Integers["markerIcon"],
                source.Duration.Count > 0 ? source.Duration[0] : 0,
                source.Duration.Count > 1 ? source.Duration[1] : 0,
                source.Integers["points"],
                source.Integers["despawnPenalty"],
                source.Booleans["alienBase"],
                source.Booleans["finalDestination"],
                source.Integers["fakeUnderwaterSpawnChance"],
                source.Integers["baseDetectionRange"],
                source.Integers["baseDetectionChance"],
                source.Integers["huntMissionMaxFrequency"],
                source.Integers["genMissionFreq"],
                source.Integers["genMissionLimit"],
                source.Booleans["genMissionRaceFromAlienBase"],
                source.Booleans["huntMissionRaceFromAlienBase"],
                source.Booleans["resetAlienBaseAgeAfterUpgrade"],
                source.Booleans["resetAlienBaseAge"],
                source.Strings["upgradeRace"],
                source.Strings["baseSelfDestructCode"],
                OptionalRuntime(researchHandles, source.Strings["baseSelfDestructCode"]),
                source.Strings["unlockedResearchOnDespawn"],
                OptionalRuntime(researchHandles, source.Strings["unlockedResearchOnDespawn"]),
                source.Strings["counterDespawn"],
                source.Strings["counterFailure"],
                source.Strings["counterAll"],
                source.Strings["decreaseCounterDespawn"],
                source.Strings["decreaseCounterFailure"],
                source.Strings["decreaseCounterAll"],
                Weights(id, "genMission", source.GenMission),
                Timeline(source.HuntMissionWeights),
                Timeline(source.AlienBaseUpgrades),
                Array.AsReadOnly(evolution),
                Weights(id, "despawnEvents", source.DespawnEvents))
            {
                StartingCondition = source.Strings["startingCondition"],
                Race = source.Strings["race"],
                AlienBaseDiscoveredMessage = source.Strings["alienBaseDiscoveredMessage"],
                AlertDescription = source.Strings["alertDescription"],
                Debriefing = BuildDeploymentDebriefing(id, source, origin),
                Battle = new RuntimeDeploymentBattle(source.Integers["width"], source.Integers["length"],
                    source.Integers["height"], source.Integers["turnLimit"], source.Integers["chronoTrigger"],
                    source.Integers["cheatTurn"], source.Integers["shade"], source.Integers["minShade"],
                    source.Integers["maxShade"])
                {
                    Terrains = Array.AsReadOnly(source.Terrains.ToArray()),
                    MapScript = source.Strings["script"],
                    MapScripts = Array.AsReadOnly(source.MapScripts.ToArray()),
                    EnviroEffects = source.Strings["enviroEffects"],
                    MinimumDepth = source.Depth.Count > 0 ? source.Depth[0] : 0,
                    MaximumDepth = source.Depth.Count > 1 ? source.Depth[1] : 0,
                    CustomUfo = source.Strings["customUfo"],
                    Music = Array.AsReadOnly(source.Music.ToArray()),
                    ForcePercentageOutsideUfo = source.Booleans["forcePercentageOutsideUfo"],
                    Civilians = source.Integers["civilians"],
                    CivilianSpawnNodeRank = source.Integers["civilianSpawnNodeRank"],
                    MarkCiviliansAsVip = source.Booleans["markCiviliansAsVIP"],
                    ObjectiveType = source.Integers["objectiveType"],
                    ObjectivesRequired = source.Integers["objectivesRequired"],
                    BughuntMinTurn = source.Integers["bughuntMinTurn"],
                    EscapeType = source.Integers["escapeType"],
                    VipSurvivalPercentage = source.Integers["vipSurvivalPercentage"],
                    NoWeaponPile = source.Booleans["noWeaponPile"],
                    CiviliansByType = new ReadOnlyDictionary<string, int>(source.CiviliansByType.ToDictionary(
                        static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)),
                    Data = RuntimeDeploymentData.ReadAll(source.DeploymentData, out var dataInvalid),
                    DataInvalid = dataInvalid,
                    Briefing = RuntimeBriefing.Read(source.Briefing),
                    Reinforcements = RuntimeReinforcementWave.ReadAll(source.Reinforcements),
                },
            };
        }

        RuntimeAlienRaceEvolution? ReadEvolution(string id, YamlNode node)
        {
            if (node is not YamlSequenceNode sequence || sequence.Items.Count < 3)
            {
                issues.Add(new RuntimeRuleLinkIssue("alienDeployments", id, "alienRaceEvolution", string.Empty,
                    "Alien race evolution requires [month, from race, to race].", null));
                return null;
            }
            return new RuntimeAlienRaceEvolution(
                YamlValueReader.ReadInt32(sequence.Items[0]),
                YamlValueReader.ReadString(sequence.Items[1]),
                YamlValueReader.ReadString(sequence.Items[2]));
        }

        IReadOnlyDictionary<string, ulong> Weights(string id, string property, YamlNode? node)
        {
            if (node is null) return EmptyWeights;
            if (node is not YamlMappingNode mapping)
            {
                issues.Add(new RuntimeRuleLinkIssue("alienDeployments", id, property, string.Empty,
                    $"{property} must be a mapping.", null));
                return EmptyWeights;
            }
            var weights = new Dictionary<string, ulong>(StringComparer.Ordinal);
            foreach (var entry in mapping.Entries)
                weights[entry.ScalarKey ?? string.Empty] = YamlValueReader.ReadUInt64(entry.Value);
            return new ReadOnlyDictionary<string, ulong>(weights);
        }

        RuntimeManufactureMaterial RequiredMaterial(string id, int quantity)
        {
            var item = OptionalRuntime(itemHandles, id);
            return new(id, quantity, item, item is null ? OptionalRuntime(craftHandles, id) : null);
        }

        RuntimeManufactureMaterial ProducedMaterial(string id, int quantity, bool craft) => craft
            ? new(id, quantity, null, OptionalRuntime(craftHandles, id))
            : new(id, quantity, OptionalRuntime(itemHandles, id), null);

        RuntimeCampaignSettings BuildCampaignSettings(CampaignStartSettings source)
        {
            var templates = source.StartingBases
                .OrderBy(static pair => pair.Key)
                .Select(pair => StartingBase(pair.Key, pair.Value))
                .ToArray();
            return new RuntimeCampaignSettings(
                source.StartingTime,
                source.StartingDifficulty,
                source.InitialFunding,
                source.CostHireEngineer,
                source.CostHireScientist,
                source.CostEngineer,
                source.CostScientist,
                source.PersonnelTransferTime,
                source.GlobalTransferCostMultiplier,
                source.GlobalTransferCostDivisor,
                OptionalRuntime(researchHandles, source.PsiUnlockResearch),
                OptionalRuntime(researchHandles, source.FakeUnderwaterBaseUnlockResearch),
                OptionalRuntime(researchHandles, source.NewBaseUnlockResearch),
                OptionalRuntime(researchHandles, source.HireScientistsUnlockResearch),
                OptionalRuntime(researchHandles, source.HireEngineersUnlockResearch),
                OptionalRuntime(facilityHandles, source.DestroyedFacility),
                Array.AsReadOnly(templates))
            {
                BuyPriceCoefficients = source.BuyPriceCoefficients,
                SellPriceCoefficients = source.SellPriceCoefficients,
                HireScientistsBaseFunctions = source.HireScientistsRequiredBaseFunctions,
                HireEngineersBaseFunctions = source.HireEngineersRequiredBaseFunctions,
                HireByCountryOdds = source.HireByCountryOdds,
                HireByRegionOdds = source.HireByRegionOdds,
                PerformanceBonusFactor = source.PerformanceBonusFactor,
                FixedUserOptions = source.FixedUserOptions,
                RecommendedUserOptions = source.RecommendedUserOptions,
            };
        }

        RuntimeStartingBaseTemplate StartingBase(StartingBaseVariant variant, YamlMappingNode node)
        {
            var soldierRules = content.PersonnelTactical.Soldiers.Rules;
            var defaultSoldier = soldierRules.Count == 0 ? string.Empty : soldierRules[0].Id;
            var facilities = Sequence(node, "facilities").Select(entry => new RuntimeStartingFacility(
                RequiredId(facilityHandles, Type(entry), "startingBase", variant.ToString(), "facilities"),
                Integer(entry, "x"), Integer(entry, "y"), Integer(entry, "buildTime"))
            {
                Ammo = Integer(entry, "ammo"),
                AmmoMissingReported = Flag(entry, "ammoMissingReported"),
                Disabled = Flag(entry, "disabled"),
                HadPreviousFacility = Flag(entry, "hadPreviousFacility"),
            }).ToArray();
            var crafts = Sequence(node, "crafts").Select(entry => new RuntimeStartingCraft(
                RequiredId(craftHandles, Type(entry), "startingBase", variant.ToString(), "crafts"),
                Integer(entry, "id"))
            { Template = WarnOfAmmo(entry, RuntimeCraftTemplateLoader.Read(entry as YamlMappingNode)) }).ToArray();
            var soldiers = Sequence(node, "soldiers").Select(entry => new RuntimeStartingSoldier(
                RequiredId(soldierHandles, Type(entry, defaultSoldier), "startingBase", variant.ToString(),
                    "soldiers"), Integer(entry, "id"))
            {
                Template = RuntimeSoldierTemplateLoader.Read(entry as YamlMappingNode),
                CraftType = entry is YamlMappingNode soldierMap && soldierMap.TryGet("craft", out var craftNode) ? Type(craftNode!) : "",
                CraftId = entry is YamlMappingNode soldierMap2 && soldierMap2.TryGet("craft", out var craftNode2) ? Integer(craftNode2!, "id") : 0,
            }).ToArray();
            var items = Mapping(node, "items").Select(entry => new RuntimeStartingItem(
                RequiredId(itemHandles, entry.ScalarKey ?? string.Empty, "startingBase", variant.ToString(), "items"),
                ScalarInteger(entry.Value))).ToArray();
            var randomCount = 0;
            var random = Array.Empty<RuntimeStartingSoldierBatch>();
            if (node.TryGet("randomSoldiers", out var randomNode))
            {
                if (randomNode is YamlMappingNode randomMap)
                {
                    random = randomMap.Entries.OrderBy(entry => entry.ScalarKey, StringComparer.Ordinal).Select(entry => new RuntimeStartingSoldierBatch(
                        RequiredId(soldierHandles, entry.ScalarKey ?? string.Empty, "startingBase", variant.ToString(),
                            "randomSoldiers"), ScalarInteger(entry.Value))).ToArray();
                }
                else
                {
                    randomCount = ScalarInteger(randomNode!);
                }
            }

            // Mod::newSave gives both to the new campaign.
            var templates = node.TryGet("globalTemplates", out var templatesNode) ? templatesNode as YamlMappingNode : null;
            if (templates?.Entries.Any(static entry => entry.ScalarKey?.StartsWith("globalCraftLoadout", StringComparison.Ordinal) == true) == true)
                DeferStartingBaseKey("globalTemplates", "its craft loadouts are Phase 8 branch 8's (SavedGame::loadTemplates); its equipment layouts are given");
            DeferStartingBaseKey("ufopediaRuleStatus", "the articles' status is Phase 8 branch 10's (SavedGame::loadUfopediaRuleStatus)");
            // Base::load reads these of the starting base too (Mod::newSave).
            DeferStartingBaseKey("transfers", "the base's transfers are Phase 8 branch 9's (Base::load)");
            DeferStartingBaseKey("research", "the base's research projects are Phase 8 branch 9's (Base::load)");
            DeferStartingBaseKey("productions", "the base's productions are Phase 8 branch 9's (Base::load)");

            return new RuntimeStartingBaseTemplate(
                variant,
                Array.AsReadOnly(facilities),
                Array.AsReadOnly(crafts),
                Array.AsReadOnly(soldiers),
                Array.AsReadOnly(items),
                randomCount,
                Array.AsReadOnly(random),
                Integer(node, "scientists"),
                Integer(node, "engineers"))
            {
                AssignRandomSoldiers = node.TryGet("randomSoldiers", out _),
                Longitude = YamlValueReader.ReadDouble(node, "lon", 0),
                Latitude = YamlValueReader.ReadDouble(node, "lat", 0),
                Name = node.TryGet("name", out var baseName) ? YamlValueReader.ReadString(baseName!) : string.Empty,
                FakeUnderwater = Flag(node, "fakeUnderwater"),
                InBattlescape = Flag(node, "inBattlescape"),
                RetaliationTarget = Flag(node, "retaliationTarget"),
                GlobalTemplates = templates,
            };

            // Legal in the reference, as CraftWeapon::load does not clamp, but most likely a mistake of the mod.
            RuntimeCraftTemplate? WarnOfAmmo(YamlNode entry, RuntimeCraftTemplate? craft)
            {
                foreach (var weapon in craft?.Weapons ?? [])
                {
                    if (weapon is null || !content.EquipmentProduction.CraftWeapons.TryGet(weapon.RuleId, out var rule)) continue;
                    var maximum = rule!.Value.Integers["ammoMax"];
                    if (weapon.Ammo <= maximum) continue;
                    diagnostics.Report(new DiagnosticEvent(
                        ModDiagnosticCodes.StartingAmmoAboveMaximum,
                        DiagnosticSeverity.Warning,
                        $"The starting craft '{Type(entry)}' {Integer(entry, "id")} ({variant}) carries {weapon.Ammo} rounds in '{weapon.RuleId}', whose ammoMax is {maximum}; they are cut to it when it fires or rearms.",
                        entry.Span,
                        new DiagnosticContext(RuleType: "startingBase", RuleId: variant.ToString(), RelatedId: weapon.RuleId)));
                }
                return craft;
            }

            void DeferStartingBaseKey(string key, string reason)
            {
                if (!node.TryGet(key, out var value)) return;
                diagnostics.Report(new DiagnosticEvent(
                    ModDiagnosticCodes.DeferredRuleProperty,
                    DiagnosticSeverity.Warning,
                    $"The starting base's '{key}' ({variant}) is not given to a new campaign yet: {reason}.",
                    value!.Span,
                    new DiagnosticContext(RuleType: "startingBase", RuleId: variant.ToString(), RelatedId: key)));
            }
        }

        RuleHandle<TFamily> RequiredRule<TFamily, TRule>(
            Dictionary<string, RuleHandle<TFamily>> handles,
            string id,
            string family,
            TypedRule<TRule> owner,
            string property)
            where TRule : notnull => RequiredId(handles, id, family, owner.Id, property, owner.LastUpdateSource);

        RuleHandle<TFamily> RequiredId<TFamily>(
            Dictionary<string, RuleHandle<TFamily>> handles,
            string id,
            string family,
            string ownerId,
            string property,
            RuleOperationSource? source = null)
        {
            if (handles.TryGetValue(id, out var handle)) return handle;
            Report(family, ownerId, property, id, "Referenced runtime rule does not exist.", source);
            return default;
        }

        RuleHandleList<TFamily> RequiredMany<TFamily, TRule>(
            Dictionary<string, RuleHandle<TFamily>> handles,
            IEnumerable<string> ids,
            string family,
            TypedRule<TRule> owner,
            string property)
            where TRule : notnull => new(ids.Select(id => RequiredRule(handles, id, family, owner, property)));

        RuleHandle<TFamily>? OptionalRequired<TFamily, TRule>(
            Dictionary<string, RuleHandle<TFamily>> handles,
            string id,
            string family,
            TypedRule<TRule> owner,
            string property)
            where TRule : notnull => id.Length == 0 ? null : RequiredRule(handles, id, family, owner, property);

        // Mod::loadSoundOffset into GEO.CAT, whose exceptions stop the load.
        int GeoSound<TRule>(RuleIndexReference sound, string family, TypedRule<TRule> rule, string property) where TRule : notnull
        {
            try
            {
                return RuntimeItemPresentation.GeoSound(sound, resources);
            }
            catch (InvalidDataException error)
            {
                Report(family, rule.Id, property, sound.Index.ToString(CultureInfo.InvariantCulture), error.Message, rule.LastUpdateSource);
                return RuntimeInterfaceSounds.None;
            }
        }

        // The same for a rule's list.
        IReadOnlyList<int> GeoSounds<TRule>(IReadOnlyList<RuleIndexReference> sounds, string family, TypedRule<TRule> rule, string property) where TRule : notnull =>
            Array.AsReadOnly(sounds.Select(sound => GeoSound(sound, family, rule, property)).ToArray());

        void Report(
            string family,
            string ownerId,
            string property,
            string id,
            string message,
            RuleOperationSource? source)
        {
            issues.Add(new RuntimeRuleLinkIssue(family, ownerId, property, id, message, source));
            diagnostics.Report(new DiagnosticEvent(
                ModDiagnosticCodes.InvalidRuntimeRuleLink,
                DiagnosticSeverity.Error,
                $"Runtime {family} rule '{ownerId}' property '{property}' ('{id}'): {message}",
                source?.Span,
                new DiagnosticContext(source?.LayerId, source?.ModId, family, ownerId, id)));
        }
    }

    private static Dictionary<string, RuleHandle<TFamily>> Handles<TFamily, TRule>(
        ContentGenerationId generation,
        TypedRuleSection<TRule> source)
        where TRule : notnull => source.Rules.Select((rule, index) => new
        {
            rule.Id,
            Handle = new RuleHandle<TFamily>(generation, index),
        }).ToDictionary(static pair => pair.Id, static pair => pair.Handle, StringComparer.Ordinal);

    /// <summary>RuleStartingCondition's vehicle and item restriction lists.</summary>
    private static readonly string[] EquipmentRestrictionKeys =
        ["allowedVehicles", "forbiddenVehicles", "allowedItems", "forbiddenItems", "allowedItemCategories", "forbiddenItemCategories"];

    private static readonly IReadOnlyDictionary<string, ulong> EmptyWeights =
        new ReadOnlyDictionary<string, ulong>(new Dictionary<string, ulong>(StringComparer.Ordinal));

    /// <summary>
    /// Mod::getPsiRequirements: <c>Mod::loadFile</c>'s refresh of <c>_psiRequirements</c> after each ruleset file, replayed by
    /// <c>CampaignStartRuleCatalog</c> into the debriefing settings.
    /// </summary>
    private static RuntimeRuleReferenceList<ResearchRuleFamily> PsiRequirements(
        Phase3ContentCatalog content, Dictionary<string, RuleHandle<ResearchRuleFamily>> research) =>
        References(research, content.CampaignStart.Settings.Debriefing.PsiRequirements);

    private static ReadOnlyCollection<RuntimeScriptTrigger<TFamily>> ScriptTriggers<TFamily>(
        Dictionary<string, RuleHandle<TFamily>> handles, IReadOnlyDictionary<string, bool> source) =>
        Array.AsReadOnly(source.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
            new RuntimeScriptTrigger<TFamily>(new(pair.Key, OptionalRuntime(handles, pair.Key)), pair.Value)).ToArray());

    private static ReadOnlyCollection<RuntimeScriptWeight<TFamily>> ScriptWeights<TFamily>(
        Dictionary<string, RuleHandle<TFamily>> handles, IReadOnlyDictionary<string, ulong> source) =>
        Array.AsReadOnly(source.Where(pair => pair.Value != 0).OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
            new RuntimeScriptWeight<TFamily>(new(pair.Key, OptionalRuntime(handles, pair.Key)), pair.Value)).ToArray());

    private static ReadOnlyCollection<RuntimeScriptTimeline<TFamily>> ScriptTimeline<TFamily>(
        Dictionary<string, RuleHandle<TFamily>> handles, IReadOnlyList<WeightedTimelineEntry> source) =>
        Array.AsReadOnly(source.Select(entry => new RuntimeScriptTimeline<TFamily>(entry.Month,
            ScriptWeights(handles, entry.Weights))).ToArray());

    private static ReadOnlyCollection<RuntimeWeightedTimeline> Timeline(
        IEnumerable<WeightedTimelineEntry> source) =>
        Array.AsReadOnly(source.Select(static entry => new RuntimeWeightedTimeline(entry.Month, entry.Weights)).ToArray());

    private static ReadOnlyCollection<RuntimeWeightedTimeline> Timeline(
        IEnumerable<KeyValuePair<ulong, IReadOnlyDictionary<string, ulong>>> source) =>
        Array.AsReadOnly(source.Select(static entry => new RuntimeWeightedTimeline(entry.Key, entry.Value)).ToArray());

    private static RuntimeRuleFamily<TFamily, TProjection> BuildFamily<TFamily, TRule, TProjection>(
        ContentGenerationId generation,
        TypedRuleSection<TRule> source,
        Func<TypedRule<TRule>, TProjection> project)
        where TRule : notnull
        where TProjection : notnull => new(generation, source.Rules.Select(rule =>
            new RuntimeRule<TProjection>(rule.Id, project(rule), rule.CreationSource, rule.LastUpdateSource)));

    private static RuleHandle<TFamily>? OptionalRuntime<TFamily>(
        Dictionary<string, RuleHandle<TFamily>> handles,
        string id) => id.Length != 0 && handles.TryGetValue(id, out var handle) ? handle : null;

    private static RuntimeRuleReferenceList<TFamily> References<TFamily>(
        Dictionary<string, RuleHandle<TFamily>> handles,
        IEnumerable<string> ids) => new(ids.Select(id =>
            new RuntimeRuleReference<TFamily>(id, OptionalRuntime(handles, id))));

    private static RuntimeArmorScriptFields ArmorScriptFields(ArmorRule armor,
        Dictionary<string, RuleHandle<ItemRuleFamily>> items, Dictionary<string, RuleHandle<ResearchRuleFamily>> research)
    {
        var integers = armor.Integers;
        (int, int) Cost(string key) => (armor.MoveCosts[key].TimePercent, armor.MoveCosts[key].EnergyPercent);
        return new(
            Array.AsReadOnly([integers["frontArmor"], unchecked(integers["sideArmor"] + integers["leftArmorDiff"]),
                integers["sideArmor"], integers["rearArmor"], integers["underArmor"]]),
            integers["drawingRoutine"],
            armor.Booleans["drawBubbles"],
            integers["deathFrames"],
            armor.Booleans["constantAnimation"],
            Cost("basePercent"),
            Cost("baseNormalPercent"),
            Cost("baseFlyPercent"),
            Array.AsReadOnly(armor.CorpseBattle.Select(id => OptionalItem(items, id)).ToArray()),
            OptionalRuntime(research, armor.Strings["requires"]));
    }

    private static RuleHandle<ItemRuleFamily>? OptionalItem(
        Dictionary<string, RuleHandle<ItemRuleFamily>> handles,
        string id) => id.Length != 0 && id != "STR_NONE" && handles.TryGetValue(id, out var handle) ? handle : null;

    private static RuntimeEventPayload EventPayload(EventRule rule)
    {
        static IReadOnlyList<KeyValuePair<string, T>> Ordered<T>(IReadOnlyDictionary<string, T> map) =>
            Array.AsReadOnly(map.OrderBy(static pair => Encoding.UTF8.GetBytes(pair.Key), Utf8ByteOrder).ToArray());
        return new(rule.Strings["description"], rule.Strings["cutscene"], Array.AsReadOnly(rule.Regions.ToArray()),
            rule.Booleans["city"], rule.Integers["points"], rule.Integers["funds"], rule.Strings["spawnedCraftType"],
            rule.Integers["spawnedPersons"], rule.Strings["spawnedPersonType"], rule.Strings["spawnedPersonName"],
            RuntimeSoldierTemplateLoader.Read(rule.SpawnedSoldier), Ordered(rule.EveryMultiItems),
            Array.AsReadOnly(rule.EveryItems.ToArray()), Array.AsReadOnly(rule.RandomItems.ToArray()),
            Array.AsReadOnly(rule.RandomMultiItems.Select(Ordered).ToArray()), Ordered(rule.WeightedItems),
            Array.AsReadOnly(rule.Research.ToArray()), rule.Booleans["invert"], Ordered(rule.EveryMultiSoldiers),
            Array.AsReadOnly(rule.RandomMultiSoldiers.Select(Ordered).ToArray()))
        { Music = rule.Strings["music"] };
    }

    // std::map<std::string> order: UTF-8 bytes, which differs from UTF-16 ordinal order above the BMP.
    private static readonly Comparer<byte[]> Utf8ByteOrder =
        Comparer<byte[]>.Create(static (left, right) => left.AsSpan().SequenceCompareTo(right));

    private static Dictionary<string, string> ItemCategoryReplacements(Phase3ContentCatalog content)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        // C++ applies each std::map replacement once in UTF-8 byte order. Resolve
        // the same forward-only chains in reverse order, avoiding a scan of every
        // replacement for every item category. Backward links and cycles stop.
        foreach (var rule in content.EquipmentProduction.ItemCategories.Rules
            .Where(static rule => rule.Value.ReplaceBy.Length != 0)
            .Select(static rule => (rule.Id, rule.Value.ReplaceBy, Key: Encoding.UTF8.GetBytes(rule.Id)))
            .OrderByDescending(static rule => rule.Key, Utf8ByteOrder))
            result[rule.Id] = result.GetValueOrDefault(rule.ReplaceBy, rule.ReplaceBy);
        return result;
    }

    /// <summary>
    /// How many crafts BaseView::draw places in a hangar: its craft slots after RuleBaseFacility::afterLoad
    /// pads a short list with centre positions (or adds one centre slot to an empty list), up to the first
    /// position already used, where the drawing loop stops.
    /// </summary>
    private static int DrawnCraftSlots(int crafts, IReadOnlyList<CampaignStart.FacilityPosition> declared)
    {
        var centre = new CampaignStart.FacilityPosition(0, 0, 0);
        var slots = declared.ToList();
        if (crafts > 1 && slots.Count != crafts)
            while (slots.Count < crafts) slots.Add(centre);
        if (slots.Count == 0) slots.Add(centre);
        var drawn = new List<CampaignStart.FacilityPosition>();
        foreach (var slot in slots)
        {
            if (drawn.Contains(slot)) break;
            drawn.Add(slot);
        }
        return drawn.Count;
    }

    /// <summary>
    /// Mod::loadAll's final research: walking research by name, a topic marked <c>unlockFinalMission</c> replaces
    /// the one found so far unless the mod that last updated it loads earlier (getModLastUpdatingRule offset).
    /// </summary>
    private static string? FinalResearch(Phase3ContentCatalog content, ResolvedResourceCatalog resources)
    {
        string? result = null;
        var resultOffset = 0;
        foreach (var rule in content.EquipmentProduction.Research.Rules
            .OrderBy(static rule => Encoding.UTF8.GetBytes(rule.Id), Utf8ByteOrder))
        {
            if (!rule.Value.UnlockFinalMission) continue;
            var offset = resources.ModOffsets.GetValueOrDefault(rule.LastUpdateSource.ModId);
            if (result is not null && offset < resultOffset) continue;
            result = rule.Id;
            resultOffset = offset;
        }
        return result;
    }

    /// <summary>
    /// Mod::getOffset(marker, 8): a frame above the nine shared globe markers is offset into the
    /// declaring mod's range whether or not that mod supplies the frame.
    /// </summary>
    private static int GlobeMarker(RuleIndexReference reference, ResolvedResourceCatalog resources)
    {
        var offset = resources.IndexOffset(reference);
        return reference.Index <= 8 ? reference.Index : checked(reference.Index + offset);
    }

    private static RuntimeIndexedResourceReference Resource(
        RuleIndexReference reference,
        string defaultSet,
        ResourceKind kind,
        ResolvedResourceCatalog resources)
    {
        var set = defaultSet;
        _ = resources.IndexOffset(reference);
        if (resources.TryResolveIndex(kind, set, reference.ModId, reference.Index, out var resolved))
        {
            return new RuntimeIndexedResourceReference(
                set,
                resolved!.RuntimeIndex,
                kind,
                resolved.Handle);
        }
        return new RuntimeIndexedResourceReference(
            set,
            reference.Index,
            kind,
            null);
    }

    private static ScriptBuild BuildScripts(
        ContentGenerationId generation,
        IReadOnlyList<ContentScriptArtifact> scripts,
        CancellationToken cancellationToken)
    {
        var owners = new Dictionary<(string Section, string Id), List<RuleHandle<RuntimeScriptFamily>>>();
        var rules = new RuntimeRule<RuntimeScriptRule>[scripts.Count];
        for (var index = 0; index < scripts.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var script = scripts[index];
            var handle = new RuleHandle<RuntimeScriptFamily>(generation, index);
            var key = (script.OwnerSection, script.OwnerId);
            if (!owners.TryGetValue(key, out var list)) owners.Add(key, list = []);
            list.Add(handle);
            var position = new SourcePosition(Math.Max(1, script.SourceLine), 1, 0);
            var source = new RuleOperationSource(
                string.Empty,
                string.Empty,
                script.SourcePath,
                new SourceSpan(script.SourcePath, position, position));
            var id = $"{script.Scope}/{script.OwnerSection}/{script.OwnerId}/{script.ParserName}/{index}";
            rules[index] = new RuntimeRule<RuntimeScriptRule>(id, new RuntimeScriptRule(script), source, source);
        }

        return new ScriptBuild(new RuntimeRuleFamily<RuntimeScriptFamily, RuntimeScriptRule>(generation, rules), owners);
    }

    private static RuleHandleList<RuntimeScriptFamily> ScriptsFor(
        Dictionary<(string Section, string Id), List<RuleHandle<RuntimeScriptFamily>>> owners,
        string section,
        string id) => owners.TryGetValue((section, id), out var handles) ? new(handles) : new([]);

    private static IEnumerable<YamlNode> Sequence(YamlMappingNode node, string key) =>
        node.TryGet(key, out var value) && value is YamlSequenceNode sequence ? sequence.Items : [];

    private static IEnumerable<YamlMappingEntry> Mapping(YamlMappingNode node, string key) =>
        node.TryGet(key, out var value) && value is YamlMappingNode mapping ? mapping.Entries : [];

    private static string Type(YamlNode node, string defaultValue = "")
    {
        if (node is YamlMappingNode mapping && mapping.TryGet("type", out var type))
            return YamlValueReader.ReadString(type!);
        return node is YamlScalarNode ? YamlValueReader.ReadString(node) : defaultValue;
    }

    private static bool Flag(YamlNode node, string key) => node is YamlMappingNode mapping &&
        mapping.TryGet(key, out var value) && YamlValueReader.ReadBoolean(value!);

    private static int Integer(YamlNode node, string key) => node is YamlMappingNode mapping &&
        mapping.TryGet(key, out var value) ? YamlValueReader.ReadInt32(value!) : 0;

    private static int ScalarInteger(YamlNode node) => YamlValueReader.ReadInt32(node);

    private static IEnumerable<RuntimeRuleCompatibilityEntry> CompatibilityEntries(Phase3ContentCatalog content)
    {
        return Entries("countries", content.CampaignStart.Countries)
            .Concat(Entries("regions", content.CampaignStart.Regions))
            .Concat(Entries("facilities", content.CampaignStart.Facilities))
            .Concat(Entries("crafts", content.EquipmentProduction.Crafts))
            .Concat(Entries("items", content.Items.Items))
            .Concat(Entries("armors", content.PersonnelTactical.Armors))
            .Concat(Entries("soldiers", content.PersonnelTactical.Soldiers));

        static IEnumerable<RuntimeRuleCompatibilityEntry> Entries<TRule>(
            string family,
            TypedRuleSection<TRule> section)
            where TRule : notnull => section.Rules
            .Where(static rule => rule.DeferredProperties.Count != 0)
            .Select(rule => new RuntimeRuleCompatibilityEntry(family, rule.Id, rule.DeferredProperties));
    }

    private sealed record ScriptBuild(
        RuntimeRuleFamily<RuntimeScriptFamily, RuntimeScriptRule> Family,
        Dictionary<(string Section, string Id), List<RuleHandle<RuntimeScriptFamily>>> ByOwner);
}
