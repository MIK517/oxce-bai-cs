using System.Collections.ObjectModel;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    private static SoldierPersonalState? RestorePersonal(SoldierPersonalState? state, RuntimeRuleCatalog rules)
    {
        if (state is null) return null;
        if (!float.IsFinite(state.Recovery)) throw new InvalidDataException("Soldier recovery must be finite.");
        if (state.Armor.Length != 0) rules.Armors.GetRequired(state.Armor);
        if (state.Commendations.Count > MaximumLogisticsLines || state.Commendations.Any(c => c.DecorationLevel < 0))
            throw new InvalidDataException("Soldier commendations exceed the supported range.");
        if (state.PreviousTransformations.Count > MaximumLogisticsLines || state.TransformationBonuses.Count > MaximumLogisticsLines)
            throw new InvalidDataException("Soldier transformation history exceeds the entry limit.");
        return state with
        {
            InitialStats = new ReadOnlyDictionary<string, short>(new Dictionary<string, short>(state.InitialStats, StringComparer.Ordinal)),
            CurrentStats = new ReadOnlyDictionary<string, short>(new Dictionary<string, short>(state.CurrentStats, StringComparer.Ordinal)),
            PreviousTransformations = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(state.PreviousTransformations, StringComparer.Ordinal)),
            TransformationBonuses = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(state.TransformationBonuses, StringComparer.Ordinal)),
            Commendations = Array.AsReadOnly(state.Commendations.ToArray()),
        };
    }

    // Craft::Craft makes as many weapon slots as the rule has, empty, and Craft::load fills them in order: weapons past them are left out.
    // A rule outside this range is refused, as at a purchase and for a new campaign, so that no weapon is lost in silence.
    private const int MaximumCraftWeaponSlots = 4;

    private static CraftLogisticsState RestoreCraftLogistics(CraftLogisticsState state, string craftRuleId, RuntimeRuleCatalog rules)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!double.IsFinite(state.Longitude) || !double.IsFinite(state.Latitude)) throw new InvalidDataException("Craft coordinates must be finite.");
        if (state.Fuel < 0 || state.Damage < 0 || state.Vehicles.Count > MaximumLogisticsLines ||
            state.CustomSoldierDeployment.Count > MaximumLogisticsLines || state.CustomVehicleDeployment.Count > MaximumLogisticsLines)
            throw new InvalidDataException("Craft logistics values exceed their supported range.");
        if (state.Vehicles.Where(vehicle => vehicle.PreservationKey.Length != 0)
            .Select(vehicle => vehicle.PreservationKey).Distinct(StringComparer.Ordinal).Count() !=
            state.Vehicles.Count(vehicle => vehicle.PreservationKey.Length != 0))
            throw new InvalidDataException("Craft vehicle preservation identities must be unique.");
        var slots = rules.Crafts.GetRequiredValue(craftRuleId).WeaponSlots;
        if (slots is < 0 or > MaximumCraftWeaponSlots)
            throw new InvalidDataException($"Craft '{craftRuleId}' has {slots} weapon slots; its rule can have 0 to {MaximumCraftWeaponSlots}.");
        var weapons = new CraftWeaponSnapshot?[slots];
        for (var slot = 0; slot < Math.Min(weapons.Length, state.Weapons.Count); slot++) weapons[slot] = state.Weapons[slot];
        foreach (var weapon in weapons.OfType<CraftWeaponSnapshot>())
        {
            rules.CraftWeapons.GetRequired(weapon.RuleId);
            if (weapon.Ammo < 0) throw new InvalidDataException("Craft weapon ammunition cannot be negative.");
        }
        foreach (var vehicle in state.Vehicles)
        {
            rules.Items.GetRequired(vehicle.RuleId);
            if (vehicle.Size is <= 0 || vehicle.SpaceOccupied is < 0)
                throw new InvalidDataException("Vehicle dimensions exceed their supported range.");
        }
        foreach (var pair in state.Items)
        {
            rules.Items.GetRequired(pair.Key);
            if (pair.Value <= 0) throw new InvalidDataException("Craft item quantities must be positive.");
        }
        return state with
        {
            Weapons = Array.AsReadOnly(weapons),
            Vehicles = CampaignSnapshot.ReadOnly(state.Vehicles),
            Items = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(state.Items, StringComparer.Ordinal)),
            CustomSoldierDeployment = new ReadOnlyDictionary<int, CraftDeploymentPoint>(new Dictionary<int, CraftDeploymentPoint>(
                state.CustomSoldierDeployment.Select(static pair => KeyValuePair.Create(pair.Key,
                    pair.Value ?? throw new InvalidDataException("A custom soldier deployment point is missing."))))),
            CustomVehicleDeployment = CampaignSnapshot.ReadOnly(state.CustomVehicleDeployment.Select(static vehicle =>
                vehicle?.Point is null || vehicle.Type is null ? throw new InvalidDataException("A custom vehicle deployment is incomplete.") : vehicle)),
        };
    }

    private static void ValidateAssignments(BaseState state, RuntimeRuleCatalog rules)
    {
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
