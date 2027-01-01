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
        var armorHandle = _content.RuntimeRules.Armors.GetRequired(command.ArmorRuleId);
        var next = _content.RuntimeRules.Armors[armorHandle].Value;
        var previous = _content.RuntimeRules.Armors.GetRequiredValue(personal.Armor);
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
        if (!CraftLogistics.TryEffectiveUnitCapacities(rule, craft.Logistics.Weapons, _content.RuntimeRules, out var effective))
            return false;
        if (previous.Size < next.Size && occupied + vehicleSpace + next.Size - previous.Size > effective.SoldierCapacity) return false;
        var smallSoldiers = otherCrew.Count(s => _content.RuntimeRules.Armors[
            _content.RuntimeRules.Armors.GetRequired(s.Personal!.Armor)].Value.Size == 1);
        var largeSoldiers = otherCrew.Length - smallSoldiers;
        var smallVehicles = craft.Logistics.Vehicles.Count(v => (v.Size ?? _content.RuntimeRules.Armors[
            _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.Size) == 1);
        var largeVehicles = craft.Logistics.Vehicles.Count - smallVehicles;
        return (rule.MaximumSmallSoldiers < 0 || smallSoldiers + (next.Size == 1 ? 1 : 0) <= rule.MaximumSmallSoldiers) &&
            (rule.MaximumLargeSoldiers < 0 || largeSoldiers + (next.Size == 1 ? 0 : 1) <= rule.MaximumLargeSoldiers) &&
            (rule.MaximumSmallUnits < 0 || smallSoldiers + smallVehicles + (next.Size == 1 ? 1 : 0) <= rule.MaximumSmallUnits) &&
            (rule.MaximumLargeUnits < 0 || largeSoldiers + largeVehicles + (next.Size == 1 ? 0 : 1) <= rule.MaximumLargeUnits) &&
            (next.Size == 1 || largeSoldiers + largeVehicles < effective.VehicleCapacity);
    }

    private CampaignCommandResult EquipWeapon(EquipCraftWeapon command)
    {
        var owner = FindBase(command.BaseId);
        var index = CraftIndex(owner, command.CraftId, command.CraftRuleId);
        if (index < 0) return Blocked("Craft was not found or is unresolved.");
        var logistics = owner.Crafts[index].Logistics;
        if ((uint)command.Slot >= (uint)logistics.Weapons.Count) return Blocked("Craft weapon slot is outside its range.");
        var craftRule = _content.RuntimeRules.Crafts[owner.Crafts[index].Rule].Value;
        if (command.Slot < craftRule.FixedWeaponSlots.Count && craftRule.FixedWeaponSlots[command.Slot].Length != 0)
            return Blocked("This craft weapon slot is fixed.");
        var weapons = logistics.Weapons.ToArray();
        var stock = new Dictionary<RuleHandle<ItemRuleFamily>, int>(owner.Items);
        if (weapons[command.Slot] is { } old && PlanRefusal("the change of a craft's weapon", () =>
        {
            var oldRule = _content.RuntimeRules.CraftWeapons.GetRequiredValue(old.RuleId);
            if (oldRule.Launcher.Length != 0) ChangeStock(stock, _content.RuntimeRules.Items.GetRequired(oldRule.Launcher), 1);
            var clips = CraftLogistics.WeaponClipCount(old, _content.RuntimeRules);
            if (clips != 0 && oldRule.Clip.Length != 0) ChangeStock(stock, _content.RuntimeRules.Items.GetRequired(oldRule.Clip), clips);
        }) is { } refusal) return Blocked(refusal);
        if (command.WeaponRuleId.Length == 0) weapons[command.Slot] = null;
        else
        {
            var weaponRule = _content.RuntimeRules.CraftWeapons.GetRequiredValue(command.WeaponRuleId);
            var launcher = _content.RuntimeRules.Items.GetRequired(weaponRule.Launcher);
            if (stock.GetValueOrDefault(launcher) <= 0) return Blocked("Required craft weapon is not in stores.");
            ChangeStock(stock, launcher, -1);
            weapons[command.Slot] = new(command.WeaponRuleId, 0, true);
        }
        CraftEffectiveStats effective;
        try
        {
            effective = CraftLogistics.EffectiveStats(craftRule, weapons, _content.RuntimeRules);
        }
        catch (OverflowException) { return Blocked(StrategicLimitReasons.CraftWeaponBonusesCapacityRange); }
        var crewSpace = Crew(owner, command.CraftRuleId, command.CraftId).Sum(s =>
            _content.RuntimeRules.Armors.GetRequiredValue(s.Personal!.Armor).SpaceOccupied);
        var vehicleSpace = logistics.Vehicles.Sum(v => v.SpaceOccupied ?? _content.RuntimeRules.Armors[
            _content.RuntimeRules.Items.GetRequiredValue(v.RuleId).VehicleArmor!.Value].Value.SpaceOccupied);
        var largeSoldiers = Crew(owner, command.CraftRuleId, command.CraftId).Count(s =>
            _content.RuntimeRules.Armors.GetRequiredValue(s.Personal!.Armor).Size != 1);
        if (crewSpace + vehicleSpace > effective.SoldierCapacity || logistics.Vehicles.Count + largeSoldiers > effective.VehicleCapacity)
            return Blocked("Removing this weapon would exceed craft capacity.");
        ReplaceStock(owner, stock);
        owner.Crafts[index] = owner.Crafts[index] with
        {
            Logistics = logistics with
            {
                Weapons = Array.AsReadOnly(weapons),
                Status = "STR_REARMING",
                Fuel = Math.Clamp(logistics.Fuel, 0, Math.Max(0, effective.FuelMaximum)),
                Shield = Math.Clamp(logistics.Shield, 0, Math.Max(0, effective.ShieldMaximum))
            }
        };
        return new([new CampaignPersonnelChanged(owner.Id, 0)]);
    }

    private CampaignCommandResult ChangeVehicle(ChangeCraftVehicle command)
    {
        var owner = FindBase(command.BaseId);
        var index = CraftIndex(owner, command.CraftId, command.CraftRuleId);
        if (index < 0) return Blocked("Craft was not found or is unresolved.");
        var logistics = owner.Crafts[index].Logistics;
        var itemHandle = _content.RuntimeRules.Items.GetRequired(command.VehicleRuleId);
        var item = _content.RuntimeRules.Items[itemHandle].Value;
        if (item.VehicleArmor is not { } armorHandle) return Blocked("Item is not a craft vehicle.");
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
            if (vehicles.Count + crew.Length - smallSoldiers >= effective.VehicleCapacity ||
                crewSpace + occupied + armor.SpaceOccupied > effective.SoldierCapacity ||
                craft.MaximumVehicles >= 0 && vehicles.Count >= craft.MaximumVehicles ||
                craft.MaximumSmallVehicles >= 0 && armor.Size == 1 && smallVehicles >= craft.MaximumSmallVehicles ||
                craft.MaximumLargeVehicles >= 0 && armor.Size != 1 && largeVehicles >= craft.MaximumLargeVehicles ||
                craft.MaximumSmallUnits >= 0 && armor.Size == 1 && smallSoldiers + smallVehicles >= craft.MaximumSmallUnits ||
                craft.MaximumLargeUnits >= 0 && armor.Size != 1 && crew.Length - smallSoldiers + largeVehicles >= craft.MaximumLargeUnits)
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
            var vehicleIndex = vehicles.FindLastIndex(v => v.RuleId == command.VehicleRuleId);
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
