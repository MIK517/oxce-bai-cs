using System.Collections.ObjectModel;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed record SetSoldierTraining(int BaseId, int SoldierId, bool Physical, bool Psi) : ICampaignCommand;
public sealed record AssignSoldierToCraft(int BaseId, int SoldierId, string CraftRuleId = "", int CraftId = 0) : ICampaignCommand;
public sealed record EquipSoldierArmor(int BaseId, int SoldierId, string ArmorRuleId) : ICampaignCommand;
public sealed record EquipCraftWeapon(int BaseId, string CraftRuleId, int CraftId, int Slot, string WeaponRuleId) : ICampaignCommand;
public sealed record ChangeCraftVehicle(int BaseId, string CraftRuleId, int CraftId, string VehicleRuleId, bool Add) : ICampaignCommand;
public sealed record CampaignPersonnelChanged(int BaseId, int SoldierId) : ICampaignEvent;
public sealed record CampaignConstructionCompleted(int BaseId, string RuleId, int X, int Y) : ICampaignEvent;
public sealed record CampaignTrainingCompleted(int BaseId, int SoldierId, bool Psi) : ICampaignEvent;

public sealed partial class CampaignState
{
    private void RegisterPersonnel(CampaignCapabilityRegistry registry)
    {
        registry.Command<SetSoldierTraining>(SetTraining);
        registry.Command<AssignSoldierToCraft>(AssignSoldier);
        registry.Command<EquipSoldierArmor>(EquipArmor);
        registry.Command<EquipCraftWeapon>(EquipWeapon);
        registry.Command<ChangeCraftVehicle>(ChangeVehicle);
        registry.Command<TransformCampaignSoldier>(TransformSoldier);
        // The reference base loop interleaves construction, research and soldier updates per base.
        registry.Timed(CampaignTimeTrigger.OneDay, CampaignTimeOrder.DayBases, "base daily loop", AdvanceReadinessDaily);
    }

    private CampaignCommandResult SetTraining(SetSoldierTraining command)
    {
        var owner = FindBase(command.BaseId);
        var index = owner.Soldiers.FindIndex(s => s.Id == command.SoldierId);
        if (index < 0) return Blocked("Soldier was not found.");
        var soldier = owner.Soldiers[index];
        if (soldier.Personal is not { } personal) return Blocked("Soldier state is unresolved.");
        var soldierRule = _content.RuntimeRules.Soldiers[soldier.Rule].Value;
        if (command.Physical && !personal.Training && SoldierReadiness.IsFullyTrained(personal, soldierRule))
            return Blocked("Soldier has completed physical training.");
        var wounded = SoldierReadiness.IsWounded(personal, _content.RuntimeRules.Campaign.ManaWoundThreshold,
            _content.RuntimeRules.Campaign.HealthWoundThreshold);
        if (command.Physical && !wounded && !personal.Training &&
            owner.Soldiers.Count(s => s.Personal?.Training == true) >= AvailableTraining(owner))
            return Blocked("STR_NOT_ENOUGH_GYM_SPACE");
        if (command.Psi && !personal.PsiTraining && owner.Soldiers.Count(s => s.Personal?.PsiTraining == true) >= AvailablePsiLabs(owner))
            return Blocked("STR_NOT_ENOUGH_PSI_LAB_SPACE");
        if (command.Psi && !_debugMode && _content.RuntimeRules.Campaign.PsiUnlockResearch is { } research &&
            !_completedResearch.Contains(_content.RuntimeRules.Research.GetExternalId(research)))
            return Blocked("Required research is not complete.");
        personal = personal with
        {
            Training = command.Physical && !wounded,
            ReturnToTrainingWhenHealed = command.Physical && wounded,
            PsiTraining = command.Psi,
        };
        owner.Soldiers[index] = soldier with { Personal = personal };
        return new([new CampaignPersonnelChanged(owner.Id, soldier.Id)]);
    }

    private CampaignCommandResult AssignSoldier(AssignSoldierToCraft command)
    {
        var owner = FindBase(command.BaseId);
        var index = owner.Soldiers.FindIndex(s => s.Id == command.SoldierId);
        if (index < 0 || owner.Soldiers[index].Personal is not { } personal) return Blocked("Soldier was not found or is unresolved.");
        // CraftSoldiersState::lstSoldiersClick leaves the crew of a craft that is out alone.
        var left = CraftIndex(owner, personal.CraftId, personal.CraftType);
        if (left >= 0 && IsAirborne(owner.Crafts[left])) return Blocked("The soldier's craft is out.");
        if (command.CraftRuleId.Length == 0)
        {
            if (MoveEquipment(-1) is { } stays) return Blocked(stays);
            owner.Soldiers[index] = owner.Soldiers[index] with { Personal = personal with { CraftType = "", CraftId = 0 } };
            return new([new CampaignPersonnelChanged(owner.Id, command.SoldierId)]);
        }
        var craft = CraftById(owner, command.CraftId, command.CraftRuleId);
        if (craft is null) return Blocked("Craft was not found or is unresolved.");
        // CraftsState::lstCraftsClick opens no window for one that is out.
        if (IsAirborne(craft)) return Blocked("The craft is out.");
        var rule = _content.RuntimeRules.Crafts[craft.Rule].Value;
        var armor = _content.RuntimeRules.Armors.GetRequiredValue(personal.Armor);
        var crew = Crew(owner, command.CraftRuleId, command.CraftId).Where(s => s.Id != command.SoldierId).ToArray();
        var occupied = crew.Sum(s => _content.RuntimeRules.Armors.GetRequiredValue(s.Personal!.Armor).SpaceOccupied);
        var vehicleSpace = craft.Logistics.Vehicles.Sum(v => v.SpaceOccupied ?? _content.RuntimeRules.Armors[
            _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.SpaceOccupied);
        if (!CraftLogistics.TryEffectiveUnitCapacities(rule, craft.Logistics.Weapons, _content.RuntimeRules, out var effective))
            return Blocked(StrategicLimitReasons.CraftWeaponBonusesCapacityRange);
        var soldierRule = _content.RuntimeRules.Soldiers[owner.Soldiers[index].Rule].Value;
        var small = crew.Count(s => _content.RuntimeRules.Armors.GetRequiredValue(s.Personal!.Armor).Size == 1);
        var large = crew.Length - small;
        var smallVehicles = craft.Logistics.Vehicles.Count(v => (v.Size ?? _content.RuntimeRules.Armors[
            _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.Size) == 1);
        var largeVehicles = craft.Logistics.Vehicles.Count - smallVehicles;
        if (occupied + vehicleSpace + armor.SpaceOccupied > effective.SoldierCapacity ||
            rule.MaximumSoldiers >= 0 && crew.Length + 1 > rule.MaximumSoldiers ||
            rule.MaximumSmallSoldiers >= 0 && small + (armor.Size == 1 ? 1 : 0) > rule.MaximumSmallSoldiers ||
            rule.MaximumLargeSoldiers >= 0 && large + (armor.Size == 1 ? 0 : 1) > rule.MaximumLargeSoldiers ||
            rule.MaximumSmallUnits >= 0 && small + smallVehicles + (armor.Size == 1 ? 1 : 0) > rule.MaximumSmallUnits ||
            rule.MaximumLargeUnits >= 0 && large + largeVehicles + (armor.Size == 1 ? 0 : 1) > rule.MaximumLargeUnits ||
            armor.Size != 1 && large + largeVehicles >= effective.VehicleCapacity ||
            rule.AllowedSoldierGroups.Count != 0 && !rule.AllowedSoldierGroups.Contains(soldierRule.Group) ||
            rule.OnlyOneSoldierGroupAllowed && crew.Length != 0 && _content.RuntimeRules.Soldiers[crew[0].Rule].Value.Group != soldierRule.Group ||
            rule.AllowedArmorGroups.Count != 0 && !rule.AllowedArmorGroups.Contains(armor.Group) ||
            rule.ArmorGroupLimits.TryGetValue(armor.Group, out var limit) && crew.Count(s => _content.RuntimeRules.Armors.GetRequiredValue(s.Personal!.Armor).Group == armor.Group) >= limit ||
            !rule.AllowLanding && (crew.Length >= rule.Pilots || !SoldierPiloting.MeetsRequirements(personal, soldierRule, rule, _content.RuntimeRules)))
            return Blocked("Soldier does not fit this craft.");
        if (MoveEquipment(owner.Crafts.IndexOf(craft)) is { } refusal) return Blocked(refusal);
        owner.Soldiers[index] = owner.Soldiers[index] with { Personal = personal with { CraftType = command.CraftRuleId, CraftId = command.CraftId } };
        // Soldier::setCraft(craft, true): adding a soldier invalidates the craft's custom deployment.
        ResetCustomDeployment(owner, CraftIndex(owner, command.CraftId, command.CraftRuleId));
        return new([new CampaignPersonnelChanged(owner.Id, command.SoldierId)]);

        // Soldier::setCraftAndMoveEquipment: from the craft he leaves to the stores, then from the stores to the one he joins. Returns why it cannot, with nothing changed.
        string? MoveEquipment(int joined)
        {
            if (!Options.AlternateCraftEquipmentManagement || MonthsPassed == -1 || left == joined) return null;
            var stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
            Dictionary<string, int>? leftItems = null, joinedItems = null;
            if (PlanRefusal("the move of a soldier's equipment", () =>
            {
                if (left >= 0) leftItems = MoveLayout(owner.Crafts[left].Logistics.Items, stock, personal, toStores: true);
                if (joined >= 0) joinedItems = MoveLayout(owner.Crafts[joined].Logistics.Items, stock, personal, toStores: false);
            }) is { } reason) return reason;
            ReplaceStock(owner, stock);
            if (leftItems is not null) SetCraftItems(owner, left, leftItems);
            if (joinedItems is not null) SetCraftItems(owner, joined, joinedItems);
            return null;
        }
    }

    private CampaignCommandResult EquipArmor(EquipSoldierArmor command)
    {
        var owner = FindBase(command.BaseId);
        var index = owner.Soldiers.FindIndex(s => s.Id == command.SoldierId);
        if (index < 0 || owner.Soldiers[index].Personal is not { } personal) return Blocked("Soldier was not found or is unresolved.");
        // CraftArmorState and SoldierInfoState open no window for a soldier whose craft is out.
        if (CraftIndex(owner, personal.CraftId, personal.CraftType) is >= 0 and var worn && IsAirborne(owner.Crafts[worn])) return Blocked("The soldier's craft is out.");
        var armorHandle = _content.RuntimeRules.Armors.GetRequired(command.ArmorRuleId);
        var next = _content.RuntimeRules.Armors[armorHandle].Value;
        var previous = _content.RuntimeRules.Armors.GetRequiredValue(personal.Armor);
        // The default armor is put on without these questions too (CraftArmorState::btnDeequipAllArmorClick).
        if (armorHandle != _content.RuntimeRules.Soldiers[owner.Soldiers[index].Rule].Value.Armor)
        {
            if (next.Script.RequiredResearch is { } research && !IsResearched([research])) return Blocked("Required research is not complete.");
            if (!next.InfiniteSupply && next.StoreItem is null || !CanWear(owner.Soldiers[index].Rule, personal, next)) return Blocked("The soldier cannot wear this armor.");
        }
        if (next.StoreItem is { } nextItem && nextItem != previous.StoreItem && owner.Items.GetValueOrDefault(nextItem) <= 0)
            return Blocked("Required armor is not in stores.");
        if (personal.CraftType.Length != 0)
        {
            var craft = CraftById(owner, personal.CraftId, personal.CraftType);
            if (craft is null || !CanChangeAssignedArmor(owner, craft, command.SoldierId, previous, next))
                return Blocked("STR_NOT_ENOUGH_CRAFT_SPACE");
        }
        var stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
        if (previous.StoreItem != next.StoreItem && PlanRefusal("the change of a soldier's armor", () =>
        {
            if (previous.StoreItem is { } restore) ChangeStock(stock, restore, 1);
            if (next.StoreItem is { } consume) ChangeStock(stock, consume, -1);
        }) is { } refusal) return Blocked(refusal);
        ReplaceStock(owner, stock);
        owner.Soldiers[index] = owner.Soldiers[index] with { Personal = personal with { Armor = command.ArmorRuleId } };
        // Soldier::setArmor(armor, true): a larger armor invalidates the craft's custom deployment.
        if (personal.CraftType.Length != 0 && previous.Size < next.Size)
            ResetCustomDeployment(owner, CraftIndex(owner, personal.CraftId, personal.CraftType));
        return new([new CampaignPersonnelChanged(owner.Id, command.SoldierId)]);
    }

    /// <summary>SavedGame::isResearched for the requirements of an item or an armor.</summary>
    private bool IsResearched(IEnumerable<RuleHandle<ResearchRuleFamily>> requirements) =>
        _debugMode || requirements.All(requirement => _completedResearch.Contains(_content.RuntimeRules.Research.GetExternalId(requirement)));

    /// <summary>Armor::getCanBeUsedBy.</summary>
    private bool CanWear(RuleHandle<SoldierRuleFamily> type, SoldierPersonalState soldier, RuntimeArmorRule armor)
    {
        var rules = _content.RuntimeRules;
        return (armor.SoldierTypes.Count == 0 || armor.SoldierTypes.Contains(rules.Soldiers.GetExternalId(type), StringComparer.Ordinal)) &&
            (armor.Ranks.Count == 0 || armor.Ranks.Contains(soldier.Rank)) &&
            (armor.RequiredCommendation.Length == 0 || soldier.Commendations.Any(commendation => commendation.RuleId == armor.RequiredCommendation)) &&
            (armor.RequiredBonus.Length == 0 || SoldierBonuses(soldier, rules).Contains(rules.SoldierBonuses.GetRequired(armor.RequiredBonus)));
    }

    /// <summary>Craft::resetCustomDeployment.</summary>
    private static void ResetCustomDeployment(BaseState owner, int craftIndex)
    {
        if (craftIndex < 0 || owner.Crafts[craftIndex].Logistics is not { HasCustomDeployment: true } logistics) return;
        owner.Crafts[craftIndex] = owner.Crafts[craftIndex] with
        {
            Logistics = logistics with
            {
                CustomSoldierDeployment = new ReadOnlyDictionary<int, CraftDeploymentPoint>(new Dictionary<int, CraftDeploymentPoint>()),
                CustomVehicleDeployment = [],
            },
        };
    }

    private bool CanChangeAssignedArmor(BaseState owner, CraftState craft, int soldierId,
        RuntimeArmorRule previous, RuntimeArmorRule next)
    {
        if (previous.Size == next.Size) return true;
        var rule = _content.RuntimeRules.Crafts[craft.Rule].Value;
        var crew = Crew(owner, _content.RuntimeRules.Crafts.GetExternalId(craft.Rule), craft.Id).ToArray();
        var otherCrew = crew.Where(s => s.Id != soldierId).ToArray();
        var occupied = crew.Sum(s => _content.RuntimeRules.Armors[
            _content.RuntimeRules.Armors.GetRequired(s.Personal!.Armor)].Value.SpaceOccupied);
        var vehicleSpace = craft.Logistics.Vehicles.Sum(v => v.SpaceOccupied ?? _content.RuntimeRules.Armors[
            _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.SpaceOccupied);
        var smallSoldiers = otherCrew.Count(s => _content.RuntimeRules.Armors[
            _content.RuntimeRules.Armors.GetRequired(s.Personal!.Armor)].Value.Size == 1);
        var smallVehicles = craft.Logistics.Vehicles.Count(v => (v.Size ?? _content.RuntimeRules.Armors[
            _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.Size) == 1);
        // Craft::validateArmorChange asks a larger armor for the limits of the large and a smaller one for those of the small alone.
        if (next.Size < previous.Size)
            return (rule.MaximumSmallSoldiers < 0 || smallSoldiers < rule.MaximumSmallSoldiers) &&
                (rule.MaximumSmallUnits < 0 || smallSoldiers + smallVehicles < rule.MaximumSmallUnits);
        if (!CraftLogistics.TryEffectiveUnitCapacities(rule, craft.Logistics.Weapons, _content.RuntimeRules, out var effective))
            return false;
        // The soldier himself counts where his armor is large already.
        var largeSoldiers = crew.Count(s => _content.RuntimeRules.Armors.GetRequiredValue(s.Personal!.Armor).Size > 1);
        var largeVehicles = craft.Logistics.Vehicles.Count - smallVehicles;
        return occupied + vehicleSpace + next.Size - previous.Size <= effective.SoldierCapacity &&
            largeSoldiers + craft.Logistics.Vehicles.Count < effective.VehicleCapacity &&
            (rule.MaximumLargeSoldiers < 0 || largeSoldiers < rule.MaximumLargeSoldiers) &&
            (rule.MaximumLargeUnits < 0 || largeSoldiers + largeVehicles < rule.MaximumLargeUnits);
    }

    private CampaignCommandResult EquipWeapon(EquipCraftWeapon command)
    {
        var owner = FindBase(command.BaseId);
        var index = CraftIndex(owner, command.CraftId, command.CraftRuleId);
        if (index < 0) return Blocked("Craft was not found or is unresolved.");
        // CraftsState::lstCraftsClick opens no window for one that is out.
        if (IsAirborne(owner.Crafts[index])) return Blocked("The craft is out.");
        var logistics = owner.Crafts[index].Logistics;
        if ((uint)command.Slot >= (uint)logistics.Weapons.Count) return Blocked("Craft weapon slot is outside its range.");
        var rules = _content.RuntimeRules;
        var craftRule = rules.Crafts[owner.Crafts[index].Rule].Value;
        if (command.Slot < craftRule.FixedWeaponSlots.Count && craftRule.FixedWeaponSlots[command.Slot].Length != 0)
            return Blocked("This craft weapon slot is fixed.");
        var next = command.WeaponRuleId.Length == 0 ? null : rules.CraftWeapons.GetRequiredValue(command.WeaponRuleId);
        if (next is not null)
        {
            // The list of CraftWeaponsState, made before the old weapon goes to the stores.
            var launcher = rules.Items.GetRequired(next.Launcher);
            if (!IsResearched(rules.Items[launcher].Value.Requirements) ||
                next.Clip.Length != 0 && !IsResearched(rules.Items.GetRequiredValue(next.Clip).Requirements)) return Blocked("Required research is not complete.");
            if (command.Slot < craftRule.WeaponTypes.Count && !craftRule.WeaponTypes[command.Slot].Contains(next.WeaponType))
                return Blocked("This craft weapon slot does not take this type of weapon.");
            if (owner.Items.GetValueOrDefault(launcher) <= 0) return Blocked("Required craft weapon is not in stores.");
        }
        var weapons = logistics.Weapons.ToArray();
        var changed = logistics;
        var stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
        if (PlanRefusal("the change of a craft's weapon", () =>
        {
            if (weapons[command.Slot] is { } old)
            {
                var rule = rules.CraftWeapons.GetRequiredValue(old.RuleId);
                if (rule.Launcher.Length != 0) ChangeStock(stock, rules.Items.GetRequired(rule.Launcher), 1);
                var clips = CraftLogistics.WeaponClipCount(old, rules);
                if (clips != 0 && rule.Clip.Length != 0) ChangeStock(stock, rules.Items.GetRequired(rule.Clip), clips);
                Mount(null, -(long)rule.BonusStats.GetValueOrDefault("damageMax"), between: next is not null);
                // The shield is cut before the new weapon adds to its capacity.
                changed = changed with { Shield = Math.Clamp(changed.Shield, 0, Math.Max(0, CraftLogistics.EffectiveShieldMaximum(craftRule, weapons, rules))) };
            }
            if (next is not null)
            {
                ChangeStock(stock, rules.Items.GetRequired(next.Launcher), -1);
                Mount(new(command.WeaponRuleId, 0), next.BonusStats.GetValueOrDefault("damageMax"));
            }
            // A capacity past the range, which Craft::_stats cannot hold.
            _ = CraftLogistics.EffectiveStats(craftRule, weapons, rules);
            changed = CraftLogistics.Checkup(changed, craftRule, rules);
        }) is { } refusal) return Blocked(refusal);
        var crew = Crew(owner, command.CraftRuleId, command.CraftId).Select(s => rules.Armors.GetRequiredValue(s.Personal!.Armor)).ToArray();
        if (!CraftLogistics.HoldsItsLoadWith(logistics, weapons, crew.Sum(static armor => armor.SpaceOccupied), crew.Count(static armor => armor.Size > 1), craftRule, rules))
            return Blocked("Changing this weapon would exceed craft capacity.");
        ReplaceStock(owner, stock);
        owner.Crafts[index] = owner.Crafts[index] with { Logistics = changed };
        return new([new CampaignPersonnelChanged(owner.Id, 0)]);

        // Craft::addCraftStats: a greater hull begins damaged and a smaller tank gives its fuel back.
        void Mount(CraftWeaponSnapshot? weapon, long hull, bool between = false)
        {
            weapons[command.Slot] = weapon;
            changed = changed with { Weapons = Array.AsReadOnly(weapons.ToArray()), Damage = checked((int)Math.Max(0, changed.Damage + hull)) };
            (changed, var refund) = CraftLogistics.SetFuel(changed, craftRule, rules, changed.Fuel, between);
            if (refund != 0) ChangeStock(stock, craftRule.RefuelItem!.Value, refund);
        }
    }

    private CampaignCommandResult ChangeVehicle(ChangeCraftVehicle command)
    {
        var owner = FindBase(command.BaseId);
        var index = CraftIndex(owner, command.CraftId, command.CraftRuleId);
        if (index < 0) return Blocked("Craft was not found or is unresolved.");
        if (IsAirborne(owner.Crafts[index])) return Blocked("The craft is out.");
        var logistics = owner.Crafts[index].Logistics;
        var itemHandle = _content.RuntimeRules.Items.GetRequired(command.VehicleRuleId);
        var item = _content.RuntimeRules.Items[itemHandle].Value;
        if (item.VehicleArmor is not { } armorHandle || item.Battle.IgnoreInCraftEquip) return Blocked("Item is not a craft vehicle.");
        // CraftEquipmentState lists nothing that is not researched, on the craft or not.
        if (!IsResearched(item.Requirements)) return Blocked("Required research is not complete.");
        var armor = _content.RuntimeRules.Armors[armorHandle].Value;
        var vehicles = logistics.Vehicles.ToList();
        var stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
        int? nextVehicleCounter = null;
        if (command.Add)
        {
            var craft = _content.RuntimeRules.Crafts[owner.Crafts[index].Rule].Value;
            if (!CraftLogistics.TryEffectiveUnitCapacities(craft, logistics.Weapons, _content.RuntimeRules, out var effective))
                return Blocked(StrategicLimitReasons.CraftWeaponBonusesCapacityRange);
            var occupied = vehicles.Sum(v => v.SpaceOccupied ?? _content.RuntimeRules.Armors[
                _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.SpaceOccupied);
            var crew = Crew(owner, command.CraftRuleId, command.CraftId).ToArray();
            var crewSpace = crew.Sum(s => _content.RuntimeRules.Armors[
                _content.RuntimeRules.Armors.GetRequired(s.Personal!.Armor)].Value.SpaceOccupied);
            var smallSoldiers = crew.Count(s => _content.RuntimeRules.Armors[
                _content.RuntimeRules.Armors.GetRequired(s.Personal!.Armor)].Value.Size == 1);
            var smallVehicles = vehicles.Count(v => (v.Size ?? _content.RuntimeRules.Armors[
                _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.Size) == 1);
            var largeVehicles = vehicles.Count - smallVehicles;
            // Craft::validateAddingVehicles asks for the limits by the space that the vehicle takes, not by its size.
            var small = armor.SpaceOccupied == 1;
            if (vehicles.Count + crew.Length - smallSoldiers >= effective.VehicleCapacity ||
                crewSpace + occupied + armor.SpaceOccupied > effective.SoldierCapacity ||
                craft.MaximumVehicles >= 0 && vehicles.Count >= craft.MaximumVehicles ||
                craft.MaximumSmallVehicles >= 0 && small && smallVehicles >= craft.MaximumSmallVehicles ||
                craft.MaximumLargeVehicles >= 0 && !small && largeVehicles >= craft.MaximumLargeVehicles ||
                craft.MaximumSmallUnits >= 0 && small && smallSoldiers + smallVehicles >= craft.MaximumSmallUnits ||
                craft.MaximumLargeUnits >= 0 && !small && crew.Length - smallSoldiers + largeVehicles >= craft.MaximumLargeUnits)
                return Blocked("Craft vehicle capacity is full.");
            if (stock.GetValueOrDefault(itemHandle) <= 0) return Blocked("Required vehicle is not in stores.");
            var nextVehicleId = _nextIds.GetValueOrDefault("oxcePortVehicle", 1);
            string preservationKey;
            while (true)
            {
                if (nextVehicleId == int.MaxValue) return Blocked("Craft vehicle identity range is exhausted.");
                preservationKey = FormattableString.Invariant($"created:{Identity.Id}:vehicle:{nextVehicleId}");
                if (!_bases.SelectMany(b => b.Crafts.Select(c => c.Logistics).Concat(
                        b.Transfers.Where(t => !t.Delivered && t.Craft is not null).Select(t => t.Craft!.Logistics)))
                    .OfType<CraftLogisticsState>().SelectMany(state => state.Vehicles)
                    .Any(vehicle => string.Equals(vehicle.PreservationKey, preservationKey, StringComparison.Ordinal))) break;
                nextVehicleId++;
            }
            var candidate = new CraftVehicleSnapshot(command.VehicleRuleId, CraftLogistics.VehicleClipSize(item, _content.RuntimeRules))
            {
                Size = checked(armor.Size * armor.Size),
                SpaceOccupied = armor.SpaceOccupied,
                PreservationKey = preservationKey
            };
            var ammunition = CraftLogistics.VehicleAmmunition(candidate, _content.RuntimeRules);
            RuleHandle<ItemRuleFamily>? ammoHandle = ammunition.Id.Length == 0 ? null : _content.RuntimeRules.Items.GetRequired(ammunition.Id);
            if (ammoHandle is { } required && stock.GetValueOrDefault(required) < ammunition.Count) return Blocked("Required vehicle ammunition is not in stores.");
            ChangeStock(stock, itemHandle, -1);
            if (ammoHandle is { } consume && ammunition.Count != 0) ChangeStock(stock, consume, -ammunition.Count);
            vehicles.Add(candidate);
            nextVehicleCounter = nextVehicleId + 1;
        }
        else
        {
            // Collections::deleteIf takes the first one.
            var vehicleIndex = vehicles.FindIndex(v => v.RuleId == command.VehicleRuleId);
            if (vehicleIndex < 0) return Blocked("Vehicle is not loaded on this craft.");
            var vehicle = vehicles[vehicleIndex];
            if (PlanRefusal("the change of a craft's vehicles", () =>
            {
                ChangeStock(stock, itemHandle, 1);
                var ammunition = CraftLogistics.VehicleAmmunition(vehicle, _content.RuntimeRules);
                if (ammunition.Id.Length != 0 && ammunition.Count != 0)
                    ChangeStock(stock, _content.RuntimeRules.Items.GetRequired(ammunition.Id), ammunition.Count);
            }) is { } refusal) return Blocked(refusal);
            vehicles.RemoveAt(vehicleIndex);
        }
        ReplaceStock(owner, stock);
        owner.Crafts[index] = owner.Crafts[index] with { Logistics = logistics with { Vehicles = vehicles.AsReadOnly() } };
        if (nextVehicleCounter is { } next) _nextIds["oxcePortVehicle"] = next;
        // CraftEquipmentState: adding a vehicle invalidates the craft's custom deployment.
        if (command.Add) ResetCustomDeployment(owner, index);
        return new([new CampaignPersonnelChanged(owner.Id, 0)]);
    }

    private void AdvanceReadinessDaily(TimeEffects effects)
    {
        foreach (var owner in _bases)
        {
            for (var index = 0; index < owner.Facilities.Count; index++)
            {
                var facility = owner.Facilities[index];
                if (facility.BuildTime <= 0) continue;
                facility = facility with
                {
                    BuildTime = facility.BuildTime - 1,
                    HadPreviousFacility = facility.BuildTime - 1 == 0 ? false : facility.HadPreviousFacility
                };
                owner.Facilities[index] = facility;
                if (facility.BuildTime == 0) effects.Notify(new CampaignConstructionCompleted(owner.Id,
                    _content.RuntimeRules.Facilities.GetExternalId(facility.Rule), facility.X, facility.Y));
            }
            AdvanceResearchDaily(owner, effects);
            if (owner.Soldiers.Count == 0) continue;
            var complete = owner.Facilities.Where(f => f.BuildTime == 0).Select(FacilityRule).ToArray();
            var positiveMana = complete.MaxBy(r => r.ManaRecoveryPerDay)?.ManaRecoveryPerDay ?? 0;
            var negativeMana = complete.MinBy(r => r.ManaRecoveryPerDay)?.ManaRecoveryPerDay ?? 0;
            var recovery = new SoldierDailyRecovery(positiveMana > 0 ? positiveMana : Math.Min(0, negativeMana),
                Math.Max(0, complete.MaxBy(r => r.HealthRecoveryPerDay)?.HealthRecoveryPerDay ?? 0),
                complete.Sum(r => r.SickBayAbsoluteBonus), complete.Sum(r => r.SickBayRelativeBonus));
            for (var index = 0; index < owner.Soldiers.Count; index++)
            {
                var soldier = owner.Soldiers[index];
                if (soldier.Personal is not { } personal) continue;
                var rule = _content.RuntimeRules.Soldiers[soldier.Rule].Value;
                personal = SoldierReadiness.Recover(personal, recovery);
                if (personal.Training)
                {
                    personal = SoldierReadiness.TrainPhysical(personal, rule, _content.RuntimeRules.Campaign.CustomTrainingFactor,
                        _random, _content.RuntimeRules.Campaign.ManaWoundThreshold, _content.RuntimeRules.Campaign.HealthWoundThreshold);
                    if (SoldierReadiness.IsFullyTrained(personal, rule))
                    { personal = personal with { Training = false }; effects.Notify(new CampaignTrainingCompleted(owner.Id, soldier.Id, false)); }
                }
                else if (personal.ReturnToTrainingWhenHealed && !SoldierReadiness.IsWounded(personal,
                    _content.RuntimeRules.Campaign.ManaWoundThreshold, _content.RuntimeRules.Campaign.HealthWoundThreshold))
                {
                    if (!SoldierReadiness.IsFullyTrained(personal, rule) && owner.Soldiers.Count(s => s.Personal?.Training == true) < AvailableTraining(owner))
                        personal = personal with { Training = true };
                    personal = personal with { ReturnToTrainingWhenHealed = false };
                }
                if (Options.AnytimePsiTraining && AvailablePsiLabs(owner) > 0)
                {
                    personal = SoldierReadiness.TrainPsiDaily(personal, rule, Options.AllowPsiStrengthImprovement, _random);
                    if (personal.PsiTraining && SoldierReadiness.IsFullyPsiTrained(personal, rule, Options.AllowPsiStrengthImprovement))
                    { personal = personal with { PsiTraining = false }; effects.Notify(new CampaignTrainingCompleted(owner.Id, soldier.Id, true)); }
                }
                owner.Soldiers[index] = soldier with { Personal = personal };
            }
        }
        RemoveDisabledResearchProjects();
    }
}
