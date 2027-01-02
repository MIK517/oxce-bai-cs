using System.Collections.ObjectModel;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    /// <summary>A copy of a saved soldier's state with its own maps; <see cref="ValidatePersonal"/> judges it.</summary>
    private static SoldierPersonalState? RestorePersonal(SoldierPersonalState? state) => state is null ? null : state with
    {
        InitialStats = new ReadOnlyDictionary<string, short>(new Dictionary<string, short>(state.InitialStats, StringComparer.Ordinal)),
        CurrentStats = new ReadOnlyDictionary<string, short>(new Dictionary<string, short>(state.CurrentStats, StringComparer.Ordinal)),
        PreviousTransformations = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(state.PreviousTransformations, StringComparer.Ordinal)),
        TransformationBonuses = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(state.TransformationBonuses, StringComparer.Ordinal)),
        Commendations = Array.AsReadOnly(state.Commendations.ToArray()),
    };

    private static void ValidatePersonal(SoldierPersonalState? state, RuntimeRuleCatalog rules)
    {
        if (state is null) return;
        if (!float.IsFinite(state.Recovery)) throw new InvalidDataException("Soldier recovery must be finite.");
        foreach (var armor in (ReadOnlySpan<string>)[state.Armor, state.ReplacedArmor, state.TransformedArmor])
            if (armor.Length != 0) EnsureKnown(rules.Armors.TryGet(armor, out _), "armor", armor);
        if (state.Commendations.Count > MaximumLogisticsLines || state.Commendations.Any(c => c.DecorationLevel < 0))
            throw new InvalidDataException("Soldier commendations exceed the supported range.");
        if (state.PreviousTransformations.Count > MaximumLogisticsLines || state.TransformationBonuses.Count > MaximumLogisticsLines)
            throw new InvalidDataException("Soldier transformation history exceeds the entry limit.");
    }

    private static void EnsureKnown(bool known, string kind, string id)
    {
        if (!known) throw new InvalidDataException($"The {kind} '{id}' is not defined.");
    }

    // Craft::Craft makes as many weapon slots as the rule has, empty, and Craft::load fills them in order: weapons past them are left out.
    // A rule outside this range is refused, as at a purchase and for a new campaign, so that no weapon is lost in silence.
    private const int MaximumCraftWeaponSlots = 4;

    private static int WeaponSlots(string craftRuleId, RuntimeRuleCatalog rules)
    {
        var slots = rules.Crafts.GetRequiredValue(craftRuleId).WeaponSlots;
        return slots is >= 0 and <= MaximumCraftWeaponSlots ? slots
            : throw new InvalidDataException($"Craft '{craftRuleId}' has {slots} weapon slots; its rule can have 0 to {MaximumCraftWeaponSlots}.");
    }

    /// <summary>A copy of a saved craft's state with its own lists and its rule's weapon slots; <see cref="ValidateCraft"/> judges it.</summary>
    private static CraftLogisticsState RestoreCraftLogistics(CraftLogisticsState state, string craftRuleId, RuntimeRuleCatalog rules,
        string? vehiclesMadeHere)
    {
        ArgumentNullException.ThrowIfNull(state);
        var weapons = new CraftWeaponSnapshot?[WeaponSlots(craftRuleId, rules)];
        for (var slot = 0; slot < Math.Min(weapons.Length, state.Weapons.Count); slot++) weapons[slot] = state.Weapons[slot];
        return state with
        {
            Weapons = Array.AsReadOnly(weapons),
            Vehicles = CampaignSnapshot.ReadOnly(state.Vehicles.Select(WithRounds)),
            Items = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(state.Items, StringComparer.Ordinal)),
            CustomSoldierDeployment = new ReadOnlyDictionary<int, CraftDeploymentPoint>(new Dictionary<int, CraftDeploymentPoint>(state.CustomSoldierDeployment)),
            CustomVehicleDeployment = CampaignSnapshot.ReadOnly(state.CustomVehicleDeployment),
        };

        // Until Phase 8 branch 6 a vehicle whose weapon has no size of its own was loaded with that number instead of its clip's rounds,
        // though its clips left the stores. Rounds are used in battle alone, after which a vehicle is made anew.
        CraftVehicleSnapshot WithRounds(CraftVehicleSnapshot vehicle) =>
            vehiclesMadeHere is not null && vehicle.Ammo <= 0 && vehicle.PreservationKey.StartsWith(vehiclesMadeHere, StringComparison.Ordinal) &&
            rules.Items.TryGet(vehicle.RuleId, out var handle) && rules.Items[handle].Value is var rule && CraftLogistics.VehicleClip(rule) is not null
                ? vehicle with { Ammo = CraftLogistics.VehicleClipSize(rule, rules) } : vehicle;
    }

    private static void ValidateCraft(CraftLogisticsState state, string craftRuleId, RuntimeRuleCatalog rules)
    {
        WeaponSlots(craftRuleId, rules);
        if (!double.IsFinite(state.Longitude) || !double.IsFinite(state.Latitude)) throw new InvalidDataException("Craft coordinates must be finite.");
        if (state.Fuel < 0 || state.Damage < 0 || state.Vehicles.Count > MaximumLogisticsLines ||
            state.CustomSoldierDeployment.Count > MaximumLogisticsLines || state.CustomVehicleDeployment.Count > MaximumLogisticsLines)
            throw new InvalidDataException("Craft logistics values exceed their supported range.");
        if (state.Vehicles.Count > 1)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var vehicle in state.Vehicles)
                if (vehicle.PreservationKey.Length != 0 && !keys.Add(vehicle.PreservationKey))
                    throw new InvalidDataException("Craft vehicle preservation identities must be unique.");
        }
        foreach (var weapon in state.Weapons)
        {
            if (weapon is null) continue;
            EnsureKnown(rules.CraftWeapons.TryGet(weapon.RuleId, out _), "craft weapon", weapon.RuleId);
            if (weapon.Ammo < 0) throw new InvalidDataException("Craft weapon ammunition cannot be negative.");
        }
        foreach (var vehicle in state.Vehicles)
        {
            EnsureKnown(rules.Items.TryGet(vehicle.RuleId, out _), "vehicle", vehicle.RuleId);
            // A rule's armor of size 0 makes a vehicle of size 0, which the reference plays.
            if (vehicle.Size is < 0 || vehicle.SpaceOccupied is < 0)
                throw new InvalidDataException("Vehicle dimensions exceed their supported range.");
        }
        foreach (var pair in state.Items)
        {
            EnsureKnown(rules.Items.TryGet(pair.Key, out _), "item", pair.Key);
            if (pair.Value <= 0) throw new InvalidDataException("Craft item quantities must be positive.");
        }
        foreach (var pair in state.CustomSoldierDeployment)
            if (pair.Value is null) throw new InvalidDataException("A custom soldier deployment point is missing.");
        foreach (var vehicle in state.CustomVehicleDeployment)
            if (vehicle?.Point is null || vehicle.Type is null) throw new InvalidDataException("A custom vehicle deployment is incomplete.");
    }

    private static void ValidateAssignments(BaseState state, RuntimeRuleCatalog rules)
    {
        if (state.Soldiers.Count == 0 && state.Transfers.Count == 0) return;
        var craftIds = state.Crafts.Select(c => (rules.Crafts.GetExternalId(c.Rule), c.Id)).ToHashSet();
        foreach (var soldier in state.Soldiers)
            if (soldier.Personal is { CraftType.Length: > 0 } personal && !craftIds.Contains((personal.CraftType, personal.CraftId)))
                throw new InvalidDataException("Soldier refers to a craft outside its base.");
        var incomingCrafts = state.Transfers.Where(t => !t.Delivered && t.Craft is not null)
            .Select(t => (t.Craft!.RuleId, t.Craft.Id, t.Hours)).ToHashSet();
        foreach (var transfer in state.Transfers)
            if (!transfer.Delivered && transfer.Soldier?.Personal is { CraftType.Length: > 0 } personal &&
                !incomingCrafts.Contains((personal.CraftType, personal.CraftId, transfer.Hours)))
                throw new InvalidDataException("Transferred crew must travel with its assigned craft.");
    }
}
