using System.Collections.ObjectModel;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.CampaignStart;
using Oxce.Mods.Rulesets.EquipmentProduction;
using Oxce.Mods.Rulesets.Items;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.Mods.Rulesets.Phase3;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// What the battle reads when it equips units (SavedBattleGame::initUnit, createItemForUnit, BattleUnit::addItem,
/// setSpecialWeapon): the inventory sections in Mod::getInvsList order, the soldier fields the strategic families do not carry,
/// item category inventory orders and weapon sets. The item, armor and unit
/// fields are the catalog's own families' (<see cref="RuntimeItemRule.Battle"/>, <see cref="RuntimeArmorRule.Battle"/>,
/// <see cref="RuntimeUnitRule.Battle"/>), projected once by <see cref="RuntimeRuleLinker"/>. Item references stay names; the
/// battle refuses a name that resolves to no item, where the reference fails at load.
/// </summary>
public sealed class RuntimeBattleEquipment
{
    private static readonly string[] AmmoActions = ["Aimed", "Auto", "Snap", "Melee"];

    private RuntimeBattleEquipment(IReadOnlyList<RuntimeBattleInventory> inventories,
        IReadOnlyDictionary<string, string> soldierSpecialWeapons, IReadOnlyDictionary<string, IReadOnlyList<string>> categoryInventoryOrders,
        IReadOnlyDictionary<string, IReadOnlyList<string>> weaponSets)
    {
        Inventories = inventories;
        SoldierSpecialWeapons = soldierSpecialWeapons;
        CategoryInventoryOrders = categoryInventoryOrders;
        WeaponSets = weaponSets;
    }

    public static RuntimeBattleEquipment Empty { get; } = new(Array.AsReadOnly(Array.Empty<RuntimeBattleInventory>()),
        Map(new Dictionary<string, string>()), Map(new Dictionary<string, IReadOnlyList<string>>()),
        Map(new Dictionary<string, IReadOnlyList<string>>()));

    /// <summary>Mod::getInvsList: the inventory sections by list order (ties by ID, where std::sort leaves them unspecified).</summary>
    public IReadOnlyList<RuntimeBattleInventory> Inventories { get; }

    /// <summary>RuleSoldier::getSpecialWeapon, by soldier type (only soldiers that have one).</summary>
    public IReadOnlyDictionary<string, string> SoldierSpecialWeapons { get; }

    /// <summary>RuleSoldier::getStandHeight, getKneelHeight and getFloatHeight, by soldier type.</summary>
    public IReadOnlyDictionary<string, RuntimeUnitHeights> SoldierHeights { get; private init; } = Map(new Dictionary<string, RuntimeUnitHeights>());

    /// <summary>RuleSoldier::getMoraleLossWhenKilled (<c>moraleLossWhenKilled</c>, 100 unless set), by soldier type.</summary>
    public IReadOnlyDictionary<string, int> SoldierMoraleLossWhenKilled { get; private init; } = Map(new Dictionary<string, int>());

    /// <summary>RuleSoldier::getMaleDeathSounds and getFemaleDeathSounds (<c>deathMale</c>, <c>deathFemale</c>), by soldier type.</summary>
    public IReadOnlyDictionary<string, RuntimeSoundsByGender> SoldierDeathSounds { get; private init; } = Map(new Dictionary<string, RuntimeSoundsByGender>());

    /// <summary>RuleSoldier::getMalePanicSounds and the others (<c>panicMale</c>, <c>berserkMale</c>), by soldier type.</summary>
    public IReadOnlyDictionary<string, RuntimeSoundsByGender> SoldierPanicSounds { get; private init; } = Map(new Dictionary<string, RuntimeSoundsByGender>());
    public IReadOnlyDictionary<string, RuntimeSoundsByGender> SoldierBerserkSounds { get; private init; } = Map(new Dictionary<string, RuntimeSoundsByGender>());

    /// <summary>The soldiers' responses (<see cref="RuntimeUnitResponses"/>), by soldier type.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<RuntimeSoundsByGender>> SoldierResponses { get; private init; } = Map(new Dictionary<string, IReadOnlyList<RuntimeSoundsByGender>>());

    /// <summary>RuleItemCategory::getInvOrder, by category (only categories that have one).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> CategoryInventoryOrders { get; }

    /// <summary>RuleWeaponSet::getWeapons, by weapon set.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> WeaponSets { get; }

    internal static RuntimeBattleEquipment Link(PersonnelTacticalRuleCatalog personnel, EquipmentProductionRuleCatalog equipmentProduction,
        ResolvedResourceCatalog resources)
    {
        ArgumentNullException.ThrowIfNull(personnel);
        ArgumentNullException.ThrowIfNull(equipmentProduction);
        var inventories = personnel.Inventories.Rules
            .OrderBy(static rule => rule.Value.ListOrder).ThenBy(static rule => rule.Id, StringComparer.Ordinal)
            .Select(static rule => new RuntimeBattleInventory(rule.Id, rule.Value.Type,
                List(rule.Value.Slots.Select(static slot => new RuntimeInventorySlot(slot.X, slot.Y))),
                Map(rule.Value.Costs.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)))
            {
                X = rule.Value.X,
                Y = rule.Value.Y,
            });
        var soldierWeapons = personnel.Soldiers.Rules.Where(static rule => rule.Value.Strings["specialWeapon"].Length != 0)
            .ToDictionary(static rule => rule.Id, static rule => rule.Value.Strings["specialWeapon"], StringComparer.Ordinal);
        var categories = equipmentProduction.ItemCategories.Rules.Where(static rule => rule.Value.InventoryOrder.Count != 0)
            .ToDictionary(static rule => rule.Id, static rule => (IReadOnlyList<string>)List(rule.Value.InventoryOrder), StringComparer.Ordinal);
        var weaponSets = equipmentProduction.WeaponSets.Rules
            .ToDictionary(static rule => rule.Id, static rule => (IReadOnlyList<string>)List(rule.Value.Weapons), StringComparer.Ordinal);
        var soldierHeights = personnel.Soldiers.Rules.ToDictionary(static rule => rule.Id, static rule => HeightsOf(rule.Value.Integers), StringComparer.Ordinal);
        var soldierMorale = personnel.Soldiers.Rules.ToDictionary(static rule => rule.Id, static rule => rule.Value.Integers["moraleLossWhenKilled"], StringComparer.Ordinal);
        return new(List(inventories), Map(soldierWeapons), Map(categories), Map(weaponSets))
        {
            SoldierHeights = Map(soldierHeights),
            SoldierMoraleLossWhenKilled = Map(soldierMorale),
            SoldierDeathSounds = SoldierSounds("death"),
            SoldierPanicSounds = SoldierSounds("panic"),
            SoldierBerserkSounds = SoldierSounds("berserk"),
            SoldierResponses = Map(personnel.Soldiers.Rules.ToDictionary(static rule => rule.Id, rule => RuntimeUnitResponses.ByGender(rule.Value.Sounds, resources), StringComparer.Ordinal)),
        };

        IReadOnlyDictionary<string, RuntimeSoundsByGender> SoldierSounds(string key) =>
            Map(personnel.Soldiers.Rules.ToDictionary(static rule => rule.Id, rule => RuntimeSoundsByGender.Of(rule.Value.Sounds, key, resources), StringComparer.Ordinal));
    }

    /// <summary>The battle's fields of an item rule, with the mod's category replacements and combat globals applied.</summary>
    internal static RuntimeBattleItem ItemOf(TypedRule<ItemRule> rule, IReadOnlyDictionary<string, string> categoryReplacements,
        CampaignCombatSettings combat, ResolvedResourceCatalog resources)
    {
        var values = rule.Value.Values;
        return new RuntimeBattleItem(
                values.Boolean("fixedWeapon"),
                values.NullableName("defaultInventorySlot") ?? "",
                values.GetInteger("defaultInvSlotX"),
                values.GetInteger("defaultInvSlotY"),
                values.GetInteger("invWidth"),
                values.GetInteger("invHeight"),
                List(rule.Value.SupportedInventorySections),
                values.GetInteger("turretType"),
                values.Boolean("psiRequired"),
                values.Boolean("manaRequired"),
                values.Boolean("isAmmoRechargeable"),
                values.GetInteger("heal"),
                values.GetInteger("painKiller"),
                values.GetInteger("stimulant"),
                List(rule.Value.Categories.Select(category => categoryReplacements.GetValueOrDefault(category, category))),
                List(AmmoActions.Select(action => rule.Value.Actions[action].AmmoSlot)),
                values.GetInteger("fuseType"),
                rule.Value.EffectiveLoadOrder,
                !string.IsNullOrEmpty(values.NullableName("spawnUnit")) || !string.IsNullOrEmpty(values.NullableName("spawnItem")))
        {
            BigSprite = rule.Value.ResourceIndexes["bigSprite"].Index,
            IgnoreInBaseDefense = values.Boolean("ignoreInBaseDefense"),
            StrengthApplied = values.Boolean("strengthApplied"),
            IgnoreInCraftEquip = values.Boolean("ignoreInCraftEquip"),
            InventoryMoveCostPercent = values.GetInteger("inventoryMoveCostPercent"),
            PrimeActionName = values.GetString("primeActionName"),
            UnprimeActionName = values.GetString("unprimeActionName"),
            PsiAttackName = values.GetString("psiAttackName"),
            NameAsAmmo = values.GetString("nameAsAmmo"),
            MedikitActionName = values.GetString("medikitActionName"),
            Consumable = values.Boolean("isConsumable"),
            Medikit = new RuntimeMedikit(values.GetInteger("medikitType"), values.Boolean("medikitTargetSelf"), values.Boolean("medikitTargetImmune"),
                values.GetInteger("medikitTargetMatrix"), values.GetInteger("woundRecovery"), values.GetInteger("healthRecovery"), values.GetInteger("stunRecovery"),
                values.GetInteger("energyRecovery"), values.GetInteger("manaRecovery"), values.GetInteger("moraleRecovery"), (float)values.Real("painKillerRecovery")),
            MedikitLook = new RuntimeMedikitLook(values.GetString("painKillerActionName"), values.GetString("stimulantActionName"), values.GetString("healActionName"), values.GetString("medikitBackground")),
            SpawnUnit = values.NullableName("spawnUnit") ?? "",
            SpawnItem = values.NullableName("spawnItem") ?? "",
            SpawnUnitFaction = values.GetInteger("spawnUnitFaction"),
            SpawnUnitChance = values.GetInteger("spawnUnitChance") == -1 ? values.GetInteger("specialChance") : values.GetInteger("spawnUnitChance"),
            SpawnItemChance = values.GetInteger("spawnItemChance") == -1 ? values.GetInteger("specialChance") : values.GetInteger("spawnItemChance"),
            ActionCosts = ActionCostsOf(rule.Value),
            FuseTrigger = new RuntimeFuseTrigger(rule.Value.FuseTriggers.DefaultBehavior, rule.Value.FuseTriggers.ThrowTrigger,
                    rule.Value.FuseTriggers.ProximityTrigger, rule.Value.FuseTriggers.ProximityExplode, rule.Value.FuseTriggers.ThrowExplode),
            Combat = CombatOf(rule.Value, combat),
            Presentation = RuntimeItemPresentation.Of(rule.Value, resources),
        };
    }

    private static string SelfDestructItemOf(ArmorRule rule, IReadOnlyDictionary<string, int> itemPowers)
    {
        var explicitItem = rule.Strings["selfDestructItem"];
        if (explicitItem.Length != 0) return explicitItem;
        var corpse = rule.Strings["corpseGeo"];
        return corpse.Length != 0 && itemPowers.TryGetValue(corpse, out var power) && power > 0 ? corpse : "";
    }

    /// <summary>
    /// The battle's fields of an armor rule. <c>Armor::getSelfDestructItem</c> falls back to the geoscape corpse item when it has power (<paramref name="itemPowers"/> is the items' power by type):
    /// a cyberdisc explodes on death with no <c>selfDestructItem</c> of its own.
    /// </summary>
    internal static RuntimeBattleArmor ArmorOf(TypedRule<ArmorRule> rule, IReadOnlyDictionary<string, int> itemPowers, ResolvedResourceCatalog resources) =>
        new RuntimeBattleArmor(
            List(rule.Value.BuiltInWeapons), rule.Value.Strings["specialWeapon"], SelfDestructItemOf(rule.Value, itemPowers),
            rule.Value.Booleans["allowTwoMainWeapons"], rule.Value.Booleans["allowInv"], rule.Value.Integers["weight"])
        {
            Sides = List([rule.Value.Integers["frontArmor"], unchecked(rule.Value.Integers["sideArmor"] + rule.Value.Integers["leftArmorDiff"]),
                rule.Value.Integers["sideArmor"], rule.Value.Integers["rearArmor"], rule.Value.Integers["underArmor"]]),
            MoveCosts = new RuntimeArmorMoveCosts(Cost(rule.Value, "basePercent"), Cost(rule.Value, "baseFlyPercent"),
                Cost(rule.Value, "baseClimbPercent"), Cost(rule.Value, "baseNormalPercent")),
            StepCosts = new RuntimeArmorStepCosts(Cost(rule.Value, "walkPercent"), Cost(rule.Value, "runPercent"), Cost(rule.Value, "strafePercent"),
                Cost(rule.Value, "sneakPercent"), Cost(rule.Value, "flyWalkPercent"), Cost(rule.Value, "flyRunPercent"),
                Cost(rule.Value, "flyStrafePercent"), Cost(rule.Value, "flyUpPercent"), Cost(rule.Value, "flyDownPercent"),
                Cost(rule.Value, "climbUpPercent"), Cost(rule.Value, "climbDownPercent"), Cost(rule.Value, "gravLiftPercent")),
            StandHeight = rule.Value.Integers["standHeight"],
            KneelHeight = rule.Value.Integers["kneelHeight"],
            FloatHeight = rule.Value.Integers["floatHeight"],
            TurnCost = rule.Value.Integers["turnCost"],
            SpecialAbility = rule.Value.Integers["specab"],
            AlwaysVisible = rule.Value.Booleans["alwaysVisible"],
            Loftemps = List(rule.Value.Loftemps),
            VisibilityAtDark = rule.Value.Integers["visibilityAtDark"],
            VisibilityAtDay = rule.Value.Integers["visibilityAtDay"],
            CamouflageAtDark = rule.Value.Integers["camouflageAtDark"],
            CamouflageAtDay = rule.Value.Integers["camouflageAtDay"],
            AntiCamouflageAtDark = rule.Value.Integers["antiCamouflageAtDark"],
            AntiCamouflageAtDay = rule.Value.Integers["antiCamouflageAtDay"],
            PsiVision = rule.Value.Integers["psiVision"],
            PsiCamouflage = rule.Value.Integers["psiCamouflage"],
            VisibilityThroughSmoke = rule.Value.Integers["heatVision"],
            VisibilityThroughFire = rule.Value.Integers["visibilityThroughFire"],
            FearImmune = rule.Value.NullableBooleans["fearImmune"],
            DamageModifiers = List(rule.Value.DamageModifiers.Select(static value => (float)value)),
            PainImmune = rule.Value.NullableBooleans["painImmune"],
            BleedImmune = rule.Value.NullableBooleans["bleedImmune"],
            ZombieImmune = rule.Value.NullableBooleans["zombiImmune"],
            IgnoresMeleeThreat = rule.Value.NullableBooleans["ignoresMeleeThreat"],
            CreatesMeleeThreat = rule.Value.NullableBooleans["createsMeleeThreat"],
            OverKill = (float)rule.Value.Reals["overKill"],
            MeleeDodgeBackPenalty = (float)rule.Value.Reals["meleeDodgeBackPenalty"],
            MeleeOriginVoxelVerticalOffset = rule.Value.Integers["meleeOriginVoxelVerticalOffset"],
            InstantWoundRecovery = rule.Value.Booleans["instantWoundRecovery"],
            AiTargetWeightAsHostile = rule.Value.NullableIntegers["targetWeightAsHostile"],
            AiTargetWeightAsHostileCivilians = rule.Value.NullableIntegers["targetWeightAsHostileCivilians"],
            AiTargetWeightAsFriendly = rule.Value.NullableIntegers["targetWeightAsFriendly"],
            AiTargetWeightAsNeutral = rule.Value.NullableIntegers["targetWeightAsNeutral"],
            StatBonuses = rule.Value.StatBonuses,
            TurnBeforeFirstStep = rule.Value.Booleans["turnBeforeFirstStep"],
            AllowsMoving = rule.Value.NullableBooleans["allowsMoving"] ?? true,
            AllowsRunning = rule.Value.NullableBooleans["allowsRunning"],
            AllowsStrafing = rule.Value.NullableBooleans["allowsStrafing"],
            AllowsSneaking = rule.Value.NullableBooleans["allowsSneaking"],
            AllowsKneeling = rule.Value.NullableBooleans["allowsKneeling"],
            FaceColorGroup = rule.Value.Integers["spriteFaceGroup"],
            HairColorGroup = rule.Value.Integers["spriteHairGroup"],
            UtileColorGroup = rule.Value.Integers["spriteUtileGroup"],
            RankColorGroup = rule.Value.Integers["spriteRankGroup"],
            FaceColors = List(rule.Value.SpriteColors["spriteFaceColor"]),
            HairColors = List(rule.Value.SpriteColors["spriteHairColor"]),
            UtileColors = List(rule.Value.SpriteColors["spriteUtileColor"]),
            RankColors = List(rule.Value.SpriteColors["spriteRankColor"]),
            Presentation = RuntimeArmorPresentation.Of(rule.Value, resources),
        };

    /// <summary>The battle's fields of a unit rule.</summary>
    internal static RuntimeBattleUnitRule UnitOf(TypedRule<UnitRule> rule, ResolvedResourceCatalog resources) =>
        new RuntimeBattleUnitRule(
            Map(rule.Value.Stats.Values.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)),
            List(rule.Value.BuiltInWeaponSets.Select(static set => (IReadOnlyList<string>)List(set))),
            List(rule.Value.WeightedBuiltInWeaponSets.Select(static set =>
                (IReadOnlyDictionary<string, ulong>)Map(set.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)))),
            rule.Value.Strings["meleeWeapon"], rule.Value.Strings["psiWeapon"], rule.Value.Booleans["livingWeapon"], rule.Value.Strings["race"])
        {
            Rank = rule.Value.Strings["rank"],
            Aggression = rule.Value.Integers["aggression"],
            SpawnUnit = rule.Value.Strings["spawnUnit"],
            IsVip = rule.Value.Booleans["vip"],
            PickUpWeaponsMoreActively = rule.Value.Integers["pickUpWeaponsMoreActively"],
            EnergyRecovery = rule.Value.Integers["energyRecovery"],
            SpecialAbility = rule.Value.Integers["specab"],
            AvoidsFire = rule.Value.AvoidsFire,
            ShowsFullNameInAlienInventory = rule.Value.Integers["showFullNameInAlienInventory"] is not -1 and var shows ? shows != 0 : null,
            IsBrutal = rule.Value.Booleans["isBrutal"],
            IsNotBrutal = rule.Value.Booleans["isNotBrutal"],
            IsLeeroyJenkins = rule.Value.Booleans["isLeeroyJenkins"],
            IsCheatOnMovement = rule.Value.Booleans["isCheatOnMovement"],
            IgnoredByAi = rule.Value.Booleans["ignoredByAI"],
            WaitIfOutsideWeaponRange = rule.Value.Booleans["waitIfOutsideWeaponRange"],
            Intelligence = rule.Value.Integers["intelligence"],
            SniperPercentage = rule.Value.Integers["sniper"],
            Capturable = rule.Value.Booleans["capturable"],
            AutoSurrender = rule.Value.Booleans["autoSurrender"],
            CanSurrender = rule.Value.Booleans["canSurrender"] || rule.Value.Booleans["autoSurrender"],
            Cosmetic = rule.Value.Booleans["cosmetic"],
            BerserkChance = rule.Value.Integers["berserkChance"],
            CanPanic = rule.Value.Booleans["canPanic"],
            CanBeMindControlled = rule.Value.Booleans["canBeMindControlled"],
            MoraleLossWhenKilled = rule.Value.Integers["moraleLossWhenKilled"],
            SpotterDuration = rule.Value.Integers["spotter"] == -1 ? rule.Value.Integers["intelligence"] : rule.Value.Integers["spotter"],
            Heights = HeightsOf(rule.Value.Integers),
            PanicSounds = RuntimeItemPresentation.Sounds(rule.Value.Sounds["panicSound"], resources),
            BerserkSounds = RuntimeItemPresentation.Sounds(rule.Value.Sounds["berserkSound"], resources),
            Responses = RuntimeUnitResponses.OfUnit(rule.Value.Sounds, resources),
            DeathSounds = RuntimeItemPresentation.Sounds(rule.Value.Sounds["deathSound"], resources),
            AggroSounds = RuntimeItemPresentation.Sounds(rule.Value.Sounds["aggroSound"], resources),
            MoveSound = RuntimeItemPresentation.Sound(rule.Value.MoveSound, resources),
        };

    /// <summary>
    /// The combat fields of RuleItem with the mod's globals applied where the item leaves its own at -1 (getKneelBonus, getOneHandedPenalty,
    /// getNoLOSAccuracyPenalty, getAccuracyCloseQuarters, getExplodeInventory) or its AI use delay at -1 (getAIUseDelay by battle type).
    /// </summary>
    private static RuntimeItemCombat CombatOf(ItemRule rule, CampaignCombatSettings mod)
    {
        var values = rule.Values;
        var battleType = values.GetInteger("battleType");
        var aiUseDelay = values.GetInteger("aiUseDelay");
        if (aiUseDelay < 0)
            aiUseDelay = battleType switch
            {
                RuntimeBattleItem.FirearmBattleType => values.GetInteger("waypoints") != 0 ? mod.AiUseDelayBlaster : mod.AiUseDelayFirearm,
                RuntimeBattleItem.MeleeBattleType => mod.AiUseDelayMelee,
                RuntimeBattleItem.GrenadeBattleType => mod.AiUseDelayGrenade,
                RuntimeBattleItem.ProximityGrenadeBattleType => mod.AiUseDelayProxy,
                RuntimeBattleItem.PsiAmpBattleType => mod.AiUseDelayPsionic,
                RuntimeBattleItem.MedikitBattleType => mod.AiUseDelayMedikit,
                _ => aiUseDelay,
            };
        var explodeInventory = values.GetInteger("explodeInventory");
        var zombieChance = values.GetInteger("zombieUnitChance");
        return new RuntimeItemCombat
        {
            Aimed = ActionOf(rule.Actions["Aimed"]),
            Auto = ActionOf(rule.Actions["Auto"]),
            Snap = ActionOf(rule.Actions["Snap"]),
            Melee = ActionOf(rule.Actions["Melee"]),
            IgnoreAmmoPower = values.Boolean("ignoreAmmoPower"),
            PowerRangeReduction = (float)values.Real("powerRangeReduction"),
            PowerRangeThreshold = (float)values.Real("powerRangeThreshold"),
            MaxRange = values.GetInteger("maxRange"),
            MinRange = values.GetInteger("minRange"),
            Dropoff = values.GetInteger("dropoff"),
            ThrowRange = values.GetInteger("throwRange"),
            UnderwaterThrowRange = values.GetInteger("underwaterThrowRange"),
            ThrowDropoffRange = values.GetInteger("throwDropoffRange"),
            UnderwaterThrowDropoffRange = values.GetInteger("underwaterThrowDropoffRange"),
            ThrowDropoff = values.GetInteger("throwDropoff"),
            AccuracyCloseQuarters = values.GetInteger("accuracyCloseQuarters") != -1 ? values.GetInteger("accuracyCloseQuarters") : mod.CloseQuartersAccuracyGlobal,
            NoLosAccuracyPenalty = values.GetInteger("noLOSAccuracyPenalty") != -1 ? values.GetInteger("noLOSAccuracyPenalty") : mod.NoLosAccuracyPenaltyGlobal,
            KneelBonus = values.GetInteger("kneelBonus") != -1 ? values.GetInteger("kneelBonus") : mod.KneelBonusGlobal,
            OneHandedPenalty = values.GetInteger("oneHandedPenalty") != -1 ? values.GetInteger("oneHandedPenalty") : mod.OneHandedPenaltyGlobal,
            ExplodeInventory = explodeInventory != -1 ? explodeInventory : battleType == RuntimeBattleItem.GrenadeBattleType ? mod.ExplodeInventoryGlobal : 0,
            ArcingShot = values.Boolean("arcingShot"),
            SprayWaypoints = values.GetInteger("sprayWaypoints"),
            ShotgunPellets = values.GetInteger("shotgunPellets"),
            ShotgunBehavior = values.GetInteger("shotgunBehavior"),
            ShotgunSpread = values.GetInteger("shotgunSpread"),
            ShotgunChoke = values.GetInteger("shotgunChoke"),
            CompatibleAmmo = List(rule.CompatibleAmmo.Select(static names => (IReadOnlyList<string>)List(names))),
            TimeUnitsToLoad = List(rule.TimeUnitsToLoad),
            TimeUnitsToUnload = List(rule.TimeUnitsToUnload),
            LosRequired = values.Boolean("LOSRequired"),
            LandOnly = values.Boolean("landOnly"),
            HiddenOnMinimap = values.Boolean("hiddenOnMinimap"),
            SpecialUseEmptyHand = values.Boolean("specialUseEmptyHand"),
            SpecialUseEmptyHandShow = values.Boolean("specialUseEmptyHandShow"),
            SpecialIconSprite = rule.ResourceIndexes["specialIconSprite"].Index,
            IsFireExtinguisher = values.Boolean("isFireExtinguisher"),
            ConvertToCivilian = values.Boolean("convertToCivilian"),
            TargetMatrix = values.GetInteger("targetMatrix"),
            SpecialType = values.GetInteger("specialType"),
            AiUseDelay = aiUseDelay,
            AiMeleeHitCount = values.GetInteger("aiMeleeHitCount"),
            Attraction = values.GetInteger("attraction"),
            ExperienceTrainingMode = values.GetInteger("experienceTrainingMode"),
            ManaExperience = values.GetInteger("manaExperience"),
            ZombieUnit = values.NullableName("zombieUnit") ?? "",
            ZombieUnitFaction = values.GetInteger("zombieUnitFaction"),
            SpecialChance = values.GetInteger("specialChance"),
            ZombieUnitChance = zombieChance == -1 ? values.GetInteger("specialChance") : zombieChance,
            ZombieUnitsByMaleArmor = Map(rule.ZombieUnitsByMaleArmor.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)),
            ZombieUnitsByFemaleArmor = Map(rule.ZombieUnitsByFemaleArmor.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)),
            ZombieUnitsByType = Map(rule.ZombieUnitsByType.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)),
            StatBonuses = rule.StatBonuses,
        };
    }

    private static RuntimeItemAction ActionOf(ItemActionRule action) => new(action.Range, action.Shots, action.SpendPerShot, action.FollowProjectiles,
        action.AmmoSlot, action.AmmoZombieUnitChanceOverride, action.AmmoSpawnUnitChanceOverride, action.AmmoSpawnItemChanceOverride, action.Arcing,
        action.Name, action.ShortName);

    /// <summary>
    /// RuleItem::getCostAimed and the other getCost* with their getFlat* (getDefault: the first value the chain sets), per
    /// <see cref="RuntimeItemActionCosts"/> key. Use is zero for a psi amp without <c>psiAttackName</c> and Prime for an item without
    /// <c>primeActionName</c> (the unprime cost has no name check: only the menu adds one); mind control and panic fall back to the use cost, with the use flat.
    /// </summary>
    private static RuntimeItemActionCosts ActionCostsOf(ItemRule rule)
    {
        const int psiAmp = 9;
        var aimed = rule.Actions["Aimed"];
        var auto = rule.Actions["Auto"];
        var snap = rule.Actions["Snap"];
        var melee = rule.Actions["Melee"];
        var use = rule.UseCosts["Use"];
        var useFlat = rule.UseFlats["Use"];
        var zero = RuntimeUseCost.Zero;
        var costs = new Dictionary<string, (RuntimeUseCost, RuntimeUseFlat)>(StringComparer.Ordinal)
        {
            [RuntimeItemActionCosts.Aimed] = (Coalesce(aimed.Cost), Coalesce(aimed.Flat, useFlat)),
            [RuntimeItemActionCosts.Auto] = (Coalesce(auto.Cost, aimed.Cost), Coalesce(auto.Flat, aimed.Flat, useFlat)),
            [RuntimeItemActionCosts.Snap] = (Coalesce(snap.Cost, aimed.Cost), Coalesce(snap.Flat, aimed.Flat, useFlat)),
            [RuntimeItemActionCosts.Melee] = (Coalesce(melee.Cost), Coalesce(melee.Flat, useFlat)),
            [RuntimeItemActionCosts.Use] = (rule.Values.GetInteger("battleType") != psiAmp || rule.Values.GetString("psiAttackName").Length != 0
                ? Coalesce(use) : zero, Coalesce(useFlat)),
            [RuntimeItemActionCosts.MindControl] = (Coalesce(rule.UseCosts["MindControl"], use), Coalesce(useFlat)),
            [RuntimeItemActionCosts.Panic] = (Coalesce(rule.UseCosts["Panic"], use), Coalesce(useFlat)),
            [RuntimeItemActionCosts.Throw] = (Coalesce(rule.UseCosts["Throw"]), Coalesce(rule.UseFlats["Throw"])),
            [RuntimeItemActionCosts.Prime] = (rule.Values.GetString("primeActionName").Length != 0 ? Coalesce(rule.UseCosts["Prime"]) : zero,
                Coalesce(rule.UseFlats["Prime"])),
            [RuntimeItemActionCosts.Unprime] = (Coalesce(rule.UseCosts["Unprime"]), Coalesce(rule.UseFlats["Unprime"])),
        };
        return new RuntimeItemActionCosts(Map(costs));
    }

    internal static RuntimeUseCost Coalesce(params ItemUseValues<int?>[] chain)
    {
        int Pick(Func<ItemUseValues<int?>, int?> field) => chain.Select(field).FirstOrDefault(static value => value is not null) ?? 0;
        return new RuntimeUseCost(Pick(static v => v.Time), Pick(static v => v.Energy), Pick(static v => v.Morale), Pick(static v => v.Health),
            Pick(static v => v.Stun), Pick(static v => v.Mana));
    }

    internal static RuntimeUseFlat Coalesce(params ItemUseValues<bool?>[] chain)
    {
        bool Pick(Func<ItemUseValues<bool?>, bool?> field) => chain.Select(field).FirstOrDefault(static value => value is not null) ?? false;
        return new RuntimeUseFlat(Pick(static v => v.Time), Pick(static v => v.Energy), Pick(static v => v.Morale), Pick(static v => v.Health),
            Pick(static v => v.Stun), Pick(static v => v.Mana));
    }

    /// <summary>The <c>standHeight</c>, <c>kneelHeight</c> and <c>floatHeight</c> of a unit or soldier rule.</summary>
    private static RuntimeUnitHeights HeightsOf(IReadOnlyDictionary<string, int> integers) =>
        new(integers["standHeight"], integers["kneelHeight"], integers["floatHeight"]);

    private static ReadOnlyCollection<T> List<T>(IEnumerable<T> source) => Array.AsReadOnly(source.ToArray());

    private static (int Time, int Energy) Cost(PersonnelTactical.ArmorRule armor, string key) =>
        (armor.MoveCosts[key].TimePercent, armor.MoveCosts[key].EnergyPercent);

    private static ReadOnlyDictionary<string, T> Map<T>(Dictionary<string, T> source) => new(source);
}

/// <summary>RuleInventory as the battle reads it. Type: 0 slot, 1 hand, 2 ground.</summary>
public sealed record RuntimeBattleInventory(string Id, int Type, IReadOnlyList<RuntimeInventorySlot> Slots, IReadOnlyDictionary<string, int> Costs)
{
    public const int Slot = 0;
    public const int Hand = 1;
    public const int Ground = 2;

    /// <summary>RuleInventory::getX and getY: where the section is drawn in the inventory. No rule reads them.</summary>
    public int X { get; init; }
    public int Y { get; init; }

    public bool IsRightHand => Id == "STR_RIGHT_HAND";
    public bool IsLeftHand => Id == "STR_LEFT_HAND";
}

public sealed record RuntimeInventorySlot(int X, int Y);

/// <summary>The strings of a medikit's three actions on its screen (<c>painKillerActionName</c>, <c>stimulantActionName</c>, <c>healActionName</c>), and the image behind them (<c>medikitBackground</c>), empty for the game's.</summary>
public sealed record RuntimeMedikitLook(string PainKiller, string Stimulant, string Heal, string Background)
{
    public static readonly RuntimeMedikitLook Default = new("STR_PAIN_KILLER", "STR_STIMULANT", "STR_HEAL", "");
}

/// <summary>
/// A medikit's fields (<c>RuleItem</c>): the type (<c>BattleMediKitType</c>: 0 the screen with its three actions, 1 heal, 2 stimulant, 3 painkiller: one use at once), who it may be used on
/// (itself, units that cannot bleed, and the matrix of <c>getAllowTarget*</c>: bit 1 a friend on the ground, 2 standing, 4 a neutral on the ground, 8 standing, 16 a hostile on the ground, 32 standing),
/// and what each use gives back.
/// </summary>
public sealed record RuntimeMedikit(int Type, bool TargetSelf, bool TargetImmune, int TargetMatrix, int WoundRecovery, int HealthRecovery, int StunRecovery,
    int EnergyRecovery, int ManaRecovery, int MoraleRecovery, float PainKillerRecovery)
{
    public const int Normal = 0, Heal = 1, Stimulant = 2, PainKiller = 3;

    public static readonly RuntimeMedikit Default = new(Normal, false, false, 63, 0, 0, 0, 0, 0, 0, 1f);

    /// <summary>getAllowTargetGround and getAllowTargetStanding.</summary>
    public bool AllowGround => (TargetMatrix & 21) != 0;
    public bool AllowStanding => (TargetMatrix & 42) != 0;
}

/// <summary>
/// RuleItem's equipment fields: fixed weapon, default inventory slot and position, inventory size, supported sections,
/// turret type, psi and mana requirements, rechargeable ammo, medikit quantities, categories (after replacement), the
/// aimed, auto, snap and melee actions' ammo slots, the fuse type (-3 none) and the load order.
/// </summary>
public sealed record RuntimeBattleItem(
    bool Fixed,
    string DefaultInventorySlot,
    int DefaultInventorySlotX,
    int DefaultInventorySlotY,
    int InventoryWidth,
    int InventoryHeight,
    IReadOnlyList<string> SupportedInventorySections,
    int TurretType,
    bool PsiRequired,
    bool ManaRequired,
    bool AmmoRechargeable,
    int HealQuantity,
    int PainKillerQuantity,
    int StimulantQuantity,
    IReadOnlyList<string> Categories,
    IReadOnlyList<int> ActionAmmoSlots,
    int FuseType,
    int LoadOrder,
    bool Spawns)
{
    /// <summary>RuleItem::getBigSprite (-1 for none): an item with one that is not fixed is an inventory item.</summary>
    public int BigSprite { get; init; } = -1;

    /// <summary>RuleItem's <c>ignoreInBaseDefense</c> (canBeEquippedBeforeBaseDefense) and <c>ignoreInCraftEquip</c>.</summary>
    public bool IgnoreInBaseDefense { get; init; }

    /// <summary>RuleItem's <c>strengthApplied</c>: the power gets the owner's strength bonus (<c>getPowerBonus</c>).</summary>
    public bool StrengthApplied { get; init; }
    public bool IgnoreInCraftEquip { get; init; } = true;

    /// <summary>RuleItem::isInventoryItem.</summary>
    public bool IsInventoryItem => BigSprite > -1 && !Fixed;

    /// <summary>RuleItem::getInventoryMoveCostPercent (<c>inventoryMoveCost: {basePercent}</c>).</summary>
    public int InventoryMoveCostPercent { get; init; } = 100;

    /// <summary>What only the item's drawing and sounds read (<see cref="RuntimeItemPresentation"/>).</summary>
    public RuntimeItemPresentation Presentation { get; init; } = RuntimeItemPresentation.Default;

    /// <summary>RuleItem::getCost* and getFlat*, resolved (see <see cref="RuntimeItemActionCosts"/>).</summary>
    public RuntimeItemActionCosts ActionCosts { get; init; } = RuntimeItemActionCosts.Default;

    /// <summary>The <c>BattleType</c> values (<c>enum BattleType</c> in <c>RuleItem.h</c>), the single source of these numbers.</summary>
    public const int NoneBattleType = 0;
    public const int FirearmBattleType = 1;
    public const int AmmoBattleType = 2;
    public const int MeleeBattleType = 3;
    public const int GrenadeBattleType = 4;
    public const int ProximityGrenadeBattleType = 5;
    public const int MedikitBattleType = 6;
    public const int ScannerBattleType = 7;
    public const int MindProbeBattleType = 8;
    public const int PsiAmpBattleType = 9;
    public const int FlareBattleType = 10;
    public const int CorpseBattleType = 11;

    /// <summary>
    /// The combat fields of the item rule: actions, ranges, accuracy globals resolved, shotgun, ammo, throwing, the stat bonuses. The power, the
    /// damage types, the accuracy of each action, the clip size, the research and the depth flags are the strategic projection's
    /// (<see cref="RuntimeItemRule"/>), which the battle reads through the item's handle.
    /// </summary>
    public RuntimeItemCombat Combat { get; init; } = RuntimeItemCombat.Default;

    /// <summary>RuleItem::getFuseTriggerEvent's fields BattleItem::setFuseTimer reads.</summary>
    public RuntimeFuseTrigger FuseTrigger { get; init; } = RuntimeFuseTrigger.Default;

    /// <summary>RuleItem::getPrimeActionName and getUnprimeActionName: the action menu's lines for priming and unpriming (the unprime name is empty by default).</summary>
    public string PrimeActionName { get; init; } = "";
    public string UnprimeActionName { get; init; } = "";

    /// <summary>RuleItem::getPsiAttackName: the name of a psi amp's use line (the scanner's and the mind probe's own line otherwise).</summary>
    public string PsiAttackName { get; init; } = "";

    /// <summary>RuleItem::getNameAsAmmo: what the inventory adds to the name of a weapon that it is loaded in (empty for nothing).</summary>
    public string NameAsAmmo { get; init; } = "";

    /// <summary>RuleItem::getMedikitActionName: the name of a medikit's use line.</summary>
    public string MedikitActionName { get; init; } = "STR_USE_MEDI_KIT";

    /// <summary>RuleItem::isConsumable: a consumable medikit leaves the game when it has no uses left.</summary>
    public bool Consumable { get; init; }

    /// <summary>RuleItem's medikit fields (<c>medikitType</c>, <c>medikitTargetSelf</c>, <c>medikitTargetImmune</c>, <c>medikitTargetMatrix</c> and the recoveries).</summary>
    public RuntimeMedikit Medikit { get; init; } = RuntimeMedikit.Default;

    /// <summary>What a medikit's screen is drawn with.</summary>
    public RuntimeMedikitLook MedikitLook { get; init; } = RuntimeMedikitLook.Default;

    /// <summary>RuleItem::getSpawnUnit and getSpawnItem ("" for none), getSpawnUnitFaction (-1 for the owner's) and the chances (getSpawnUnitChance, getSpawnItemChance: <c>specialChance</c> unless set).</summary>
    public string SpawnUnit { get; init; } = "";
    public string SpawnItem { get; init; } = "";
    public int SpawnUnitFaction { get; init; } = -1;
    public int SpawnUnitChance { get; init; } = 100;
    public int SpawnItemChance { get; init; } = 100;
}

/// <summary>RuleItemUseCost: the time units, energy, morale, health, stun and mana an action costs (percent unless flat).</summary>
public sealed record RuntimeUseCost(int Time, int Energy, int Morale, int Health, int Stun, int Mana)
{
    public static RuntimeUseCost Zero { get; } = new(0, 0, 0, 0, 0, 0);
}

/// <summary>RuleItemUseFlat: for each resource of a <see cref="RuntimeUseCost"/>, whether it is a flat value instead of a percentage.</summary>
public sealed record RuntimeUseFlat(bool Time, bool Energy, bool Morale, bool Health, bool Stun, bool Mana);

/// <summary>
/// An item's action costs as <c>BattleUnit::getActionTUs(RuleItem)</c> reads them, with the reference's fallbacks applied
/// (an unset auto or snap cost takes the aimed one, an unset flag the use one), by the action's key.
/// </summary>
public sealed record RuntimeItemActionCosts(IReadOnlyDictionary<string, (RuntimeUseCost Cost, RuntimeUseFlat Flat)> Actions)
{
    public const string Aimed = "Aimed";
    public const string Auto = "Auto";
    public const string Snap = "Snap";
    public const string Melee = "Melee";
    public const string Use = "Use";
    public const string MindControl = "MindControl";
    public const string Panic = "Panic";
    public const string Throw = "Throw";
    public const string Prime = "Prime";
    public const string Unprime = "Unprime";

    private static readonly (RuntimeUseCost, RuntimeUseFlat) None = (RuntimeUseCost.Zero,
        new RuntimeUseFlat(false, true, true, true, true, true));

    public static RuntimeItemActionCosts Default { get; } = new(new ReadOnlyDictionary<string, (RuntimeUseCost, RuntimeUseFlat)>(
        new Dictionary<string, (RuntimeUseCost, RuntimeUseFlat)>()));

    /// <summary>The cost and flags of an action key; zero cost for a key the item does not define.</summary>
    public (RuntimeUseCost Cost, RuntimeUseFlat Flat) Of(string action) => Actions.TryGetValue(action, out var value) ? value : None;
}

/// <summary>RuleItemFuseTrigger's <c>defaultBehavior</c>, <c>throwTrigger</c>, <c>proximityTrigger</c>, <c>proximityExplode</c> and <c>throwExplode</c>.</summary>
public sealed record RuntimeFuseTrigger(bool DefaultBehavior, bool ThrowTrigger, bool ProximityTrigger, bool ProximityExplode = false, bool ThrowExplode = false)
{
    public static RuntimeFuseTrigger Default { get; } = new(true, false, false);
}

/// <summary>Armor's equipment fields: built-in weapons, special and self-destruct items, two main weapons, inventory, weight.</summary>
public sealed record RuntimeBattleArmor(
    IReadOnlyList<string> BuiltInWeapons,
    string SpecialWeapon,
    string SelfDestructItem,
    bool AllowTwoMainWeapons,
    bool HasInventory,
    int Weight)
{
    /// <summary>The five side armor values in UnitSide order (front, left = side + leftArmorDiff, right, rear, under).</summary>
    public IReadOnlyList<int> Sides { get; init; } = [0, 0, 0, 0, 0];

    /// <summary>Armor's <c>moveCost</c> base percentages (basePercent, baseFlyPercent, baseClimbPercent, baseNormalPercent).</summary>
    public RuntimeArmorMoveCosts MoveCosts { get; init; } = RuntimeArmorMoveCosts.Default;

    /// <summary>Armor's <c>moveCost</c> percentages per kind of step (Armor::getMoveCostWalk and the others).</summary>
    public RuntimeArmorStepCosts StepCosts { get; init; } = RuntimeArmorStepCosts.Default;

    /// <summary>Armor::getStandHeight, getKneelHeight and getFloatHeight (-1 for the unit's or soldier's own).</summary>
    public int StandHeight { get; init; } = -1;
    public int KneelHeight { get; init; } = -1;
    public int FloatHeight { get; init; } = -1;

    /// <summary>Armor::getTurnCost (<c>turnCost</c>, the time units of a turn of one eighth) and getTurnBeforeFirstStep.</summary>
    public int TurnCost { get; init; } = 1;
    public bool TurnBeforeFirstStep { get; init; }

    /// <summary>Armor::isAlwaysVisible (<c>alwaysVisible</c>): units in it are visible to the player whether spotted or not.</summary>
    public bool AlwaysVisible { get; init; }

    /// <summary>Armor::getLoftempsSet (<c>loftempsSet</c>): the line of fire template of each tile the unit covers; the first is also its radius.</summary>
    public IReadOnlyList<int> Loftemps { get; init; } = [0];

    /// <summary>Armor::getVisibilityAtDark and getVisibilityAtDay (0 for the unit's own default), and the camouflage and anti-camouflage of each.</summary>
    public int VisibilityAtDark { get; init; }
    public int VisibilityAtDay { get; init; }
    public int CamouflageAtDark { get; init; }
    public int CamouflageAtDay { get; init; }
    public int AntiCamouflageAtDark { get; init; }
    public int AntiCamouflageAtDay { get; init; }

    /// <summary>Armor::getPsiVision, getPsiCamouflage, getVisibilityThroughSmoke (<c>heatVision</c>) and getVisibilityThroughFire.</summary>
    public int PsiVision { get; init; }
    public int PsiCamouflage { get; init; }
    public int VisibilityThroughSmoke { get; init; }
    public int VisibilityThroughFire { get; init; } = 100;

    /// <summary>Armor::getFearImmune's nullable <c>fearImmune</c>; null takes the caller's default (false).</summary>
    public bool? FearImmune { get; init; }

    /// <summary>
    /// Armor::getDamageModifier for each of the 20 <c>ItemDamageType</c>s (1 unless the rule's <c>damageModifier</c> sets it), and the nullable
    /// <c>painImmune</c>, <c>bleedImmune</c>, <c>zombiImmune</c>, <c>ignoresMeleeThreat</c> and <c>createsMeleeThreat</c> (null takes the
    /// caller's default, <see cref="Allows"/>); a size other than 1 sets all five (and the fear immunity), after which the rule's own <c>zombiImmune</c> key is not read.
    /// </summary>
    public IReadOnlyList<float> DamageModifiers { get; init; } = Enumerable.Repeat(1f, 20).ToArray();
    public bool? PainImmune { get; init; }
    public bool? BleedImmune { get; init; }
    public bool? ZombieImmune { get; init; }
    public bool? IgnoresMeleeThreat { get; init; }
    public bool? CreatesMeleeThreat { get; init; }

    /// <summary>Armor::getOverKill (<c>overKill</c>, 0.5) and getMeleeDodgeBackPenalty, getMeleeOriginVoxelVerticalOffset and isInstantWoundRecovery.</summary>
    public float OverKill { get; init; } = 0.5f;
    public float MeleeDodgeBackPenalty { get; init; }
    public int MeleeOriginVoxelVerticalOffset { get; init; }
    public bool InstantWoundRecovery { get; init; }

    /// <summary>Armor::getAITargetWeightAsHostile, AsHostileCivilians, AsFriendly and AsNeutral (<c>ai.targetWeightAs*</c>): the weight the AI gives the unit as a target, null for the mod's.</summary>
    public int? AiTargetWeightAsHostile { get; init; }
    public int? AiTargetWeightAsHostileCivilians { get; init; }
    public int? AiTargetWeightAsFriendly { get; init; }
    public int? AiTargetWeightAsNeutral { get; init; }

    /// <summary>Armor's <c>psiDefence</c> and <c>meleeDodge</c> stat bonuses.</summary>
    public ArmorStatBonusRules StatBonuses { get; init; } = ArmorStatBonusRules.Default;

    /// <summary>Armor::getSpecialAbility (<c>specab</c>), which a soldier's unit takes as its own (SPECAB_BURNFLOOR is 2).</summary>
    public int SpecialAbility { get; init; }

    /// <summary>Armor::allowsMoving (<c>allowsMoving</c>, default true).</summary>
    public bool AllowsMoving { get; init; } = true;

    /// <summary>
    /// The nullable <c>allowsRunning</c>, <c>allowsStrafing</c>, <c>allowsSneaking</c> and <c>allowsKneeling</c> (useBoolNullable):
    /// null takes the caller's default (<see cref="Allows"/>).
    /// </summary>
    public bool? AllowsRunning { get; init; }
    public bool? AllowsStrafing { get; init; }
    public bool? AllowsSneaking { get; init; }
    public bool? AllowsKneeling { get; init; }

    /// <summary>useBoolNullable: the armor's value, else the default.</summary>
    public static bool Allows(bool? value, bool @default) => value ?? @default;

    /// <summary>Armor's recolor groups (<c>spriteFaceGroup</c> and the others, 0 for none) and colors (<c>spriteFaceColor</c> and the others).</summary>
    public int FaceColorGroup { get; init; }
    public int HairColorGroup { get; init; }
    public int UtileColorGroup { get; init; }
    public int RankColorGroup { get; init; }
    public IReadOnlyList<int> FaceColors { get; init; } = [];
    public IReadOnlyList<int> HairColors { get; init; } = [];
    public IReadOnlyList<int> UtileColors { get; init; } = [];
    public IReadOnlyList<int> RankColors { get; init; } = [];

    /// <summary>What only the drawing and the sounds of a unit in the armor read, beside the colors above and <see cref="RuntimeArmorScriptFields"/>'s drawing routine, death frames and bubbles.</summary>
    public RuntimeArmorPresentation Presentation { get; init; } = RuntimeArmorPresentation.Default;
}

/// <summary>ArmorMoveCost of each base kind: (time percent, energy percent).</summary>
public sealed record RuntimeArmorMoveCosts((int Time, int Energy) Base, (int Time, int Energy) Fly, (int Time, int Energy) Climb,
    (int Time, int Energy) Normal)
{
    public static RuntimeArmorMoveCosts Default { get; } = new((100, 100), (100, 100), (100, 100), (100, 100));
}

/// <summary>Armor's per-step <c>moveCost</c> percentages: (time percent, energy percent) of each kind of step.</summary>
public sealed record RuntimeArmorStepCosts((int Time, int Energy) Walk, (int Time, int Energy) Run, (int Time, int Energy) Strafe,
    (int Time, int Energy) Sneak, (int Time, int Energy) FlyWalk, (int Time, int Energy) FlyRun, (int Time, int Energy) FlyStrafe,
    (int Time, int Energy) FlyUp, (int Time, int Energy) FlyDown, (int Time, int Energy) ClimbUp, (int Time, int Energy) ClimbDown,
    (int Time, int Energy) GravLift)
{
    public static RuntimeArmorStepCosts Default { get; } = new((100, 50), (75, 75), (100, 50), (100, 50), (100, 50), (75, 75), (100, 50),
        (100, 0), (100, 0), (100, 50), (100, 50), (100, 0));
}

/// <summary>Unit's battle fields: statistics, built-in weapon sets (plain and weighted), melee and psi weapons, living weapon, race.</summary>
public sealed record RuntimeBattleUnitRule(
    IReadOnlyDictionary<string, short> Stats,
    IReadOnlyList<IReadOnlyList<string>> BuiltInWeaponSets,
    IReadOnlyList<IReadOnlyDictionary<string, ulong>> WeightedBuiltInWeaponSets,
    string MeleeWeapon,
    string PsiWeapon,
    bool LivingWeapon,
    string Race)
{
    /// <summary>Unit's <c>rank</c>, <c>aggression</c>, <c>spawnUnit</c> ("" for none), <c>vip</c> and <c>pickUpWeaponsMoreActively</c> (-1 for the mod's default).</summary>
    public string Rank { get; init; } = "";
    public int Aggression { get; init; }
    public string SpawnUnit { get; init; } = "";
    public bool IsVip { get; init; }
    public int PickUpWeaponsMoreActively { get; init; } = -1;

    /// <summary>Unit::getStandHeight, getKneelHeight and getFloatHeight.</summary>
    public RuntimeUnitHeights Heights { get; init; } = new(0, 0, 0);

    /// <summary>Unit::getPanicSounds and getBerserkSounds (<c>panicSound</c>, <c>berserkSound</c>), as sounds of <c>BATTLE.CAT</c>.</summary>
    public IReadOnlyList<int> PanicSounds { get; init; } = [];
    public IReadOnlyList<int> BerserkSounds { get; init; } = [];

    /// <summary>The unit's responses (<see cref="RuntimeUnitResponses"/>), each of which an armor's own replace.</summary>
    public IReadOnlyList<IReadOnlyList<int>> Responses { get; init; } = RuntimeUnitResponses.NoLists;

    /// <summary>Unit::getDeathSounds (<c>deathSound</c>), which an armor's own replace, and getMoveSound (<c>moveSound</c>, -1 for the tiles' footsteps), as sounds of <c>BATTLE.CAT</c>.</summary>
    public IReadOnlyList<int> DeathSounds { get; init; } = [];

    /// <summary>Unit::getAggroSounds (<c>aggroSound</c>): the cry of the unit when it charges.</summary>
    public IReadOnlyList<int> AggroSounds { get; init; } = [];
    public int MoveSound { get; init; } = -1;

    /// <summary>Unit's <c>energyRecovery</c> (basicEnergyRegeneration for a unit that is no soldier).</summary>
    public int EnergyRecovery { get; init; }

    /// <summary>Unit's <c>specab</c> (SPECAB_NONE 0, explode on death 1, burn floor 2, burn and explode 3).</summary>
    public int SpecialAbility { get; init; }

    /// <summary>Unit's nullable <c>avoidsFire</c> (<c>Unit::avoidsFire</c>: null takes <c>specab &lt; SPECAB_BURNFLOOR</c>).</summary>
    public bool? AvoidsFire { get; init; }

    /// <summary>Unit's <c>isBrutal</c> and <c>isNotBrutal</c>, which override the options' choice of brutal AI.</summary>
    public bool IsBrutal { get; init; }
    public bool IsNotBrutal { get; init; }

    /// <summary>Unit's <c>isLeeroyJenkins</c>: always charges, never retreats (BattleUnit::isLeeroyJenkins without the options' value 2 of brutalAI).</summary>
    public bool IsLeeroyJenkins { get; init; }

    /// <summary>Unit's <c>isCheatOnMovement</c>: the AI knows where its enemies are (BattleUnit::isCheatOnMovement, with the options' <c>aiCheatMode</c> for the hostile side).</summary>
    public bool IsCheatOnMovement { get; init; }

    /// <summary>Unit's <c>ignoredByAI</c> (BattleUnit::isIgnoredByAI) and Unit::getSpotterDuration (<c>spotter</c>, or <c>intelligence</c> for -1).</summary>
    public bool IgnoredByAi { get; init; }
    public int SpotterDuration { get; init; }

    /// <summary>Unit::waitIfOutsideWeaponRange (<c>waitIfOutsideWeaponRange</c>): the AI does not walk closer to a target out of its weapon's range.</summary>
    public bool WaitIfOutsideWeaponRange { get; init; }

    /// <summary>Unit::getIntelligence (<c>intelligence</c>: the turns the AI remembers a target) and getSniperPercentage (<c>sniper</c>; above 0 is BattleUnit::isSniper).</summary>
    public int Intelligence { get; init; }
    public int SniperPercentage { get; init; }

    /// <summary>Unit::isCapturable (<c>capturable</c>) and getMoraleLossWhenKilled (<c>moraleLossWhenKilled</c>, 100).</summary>
    public bool Capturable { get; init; } = true;

    /// <summary>Unit::autoSurrender (<c>autoSurrender</c>) and canSurrender (<c>canSurrender</c> or <c>autoSurrender</c>).</summary>
    public bool AutoSurrender { get; init; }
    public bool CanSurrender { get; init; }

    /// <summary>Unit::getBerserkChance (<c>berserkChance</c>, 33): the percent chance a panic is a berserk.</summary>
    public int BerserkChance { get; init; } = 33;

    /// <summary>Unit::canPanic (<c>canPanic</c>) and canBeMindControlled (<c>canBeMindControlled</c>): what a psi attack may target.</summary>
    public bool CanPanic { get; init; } = true;
    public bool CanBeMindControlled { get; init; } = true;

    /// <summary>Unit::isCosmetic (<c>cosmetic</c>): a unit whose kills and deaths the statistics do not count.</summary>
    public bool Cosmetic { get; init; }
    public int MoraleLossWhenKilled { get; init; } = 100;

    /// <summary>Unit::getShowFullNameInAlienInventory: whether a page of what it holds names its rank; null for as the mod has it (<see cref="AlienInventorySettings"/>).</summary>
    public bool? ShowsFullNameInAlienInventory { get; init; }

    /// <summary>Unit::avoidsFire.</summary>
    public bool AvoidsFireOrDefault => AvoidsFire ?? SpecialAbility < 2;
}

/// <summary>The voxel heights of a unit standing, kneeling and floating (the unit rule's or soldier's, unless the armor sets its own).</summary>
public sealed record RuntimeUnitHeights(int Stand, int Kneel, int Floating);
