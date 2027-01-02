using System.Collections.ObjectModel;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed record CraftWeaponSnapshot(string RuleId, int Ammo, bool Rearming = false, bool Disabled = false);
public sealed record CraftVehicleSnapshot(string RuleId, int Ammo)
{
    public int? Size { get; init; }
    public int? SpaceOccupied { get; init; }
    public string PreservationKey { get; init; } = string.Empty;
}
/// <summary>A custom deployment point relative to the craft map (Position) and the unit's facing.</summary>
public sealed record CraftDeploymentPoint(int X, int Y, int Z, int Direction);
/// <summary>Craft.h VehicleDeploymentData without the per-battle <c>used</c> flag.</summary>
public sealed record CraftVehicleDeployment(string Type, CraftDeploymentPoint Point);
public sealed record CraftLogisticsState(int Fuel, int Damage, string Status,
    IReadOnlyList<CraftWeaponSnapshot?> Weapons, IReadOnlyDictionary<string, int> Items,
    IReadOnlyList<CraftVehicleSnapshot> Vehicles)
{
    public string Name { get; init; } = string.Empty;
    public double Longitude { get; init; }
    public double Latitude { get; init; }
    public bool LowFuel { get; init; }
    public int ExcessFuel { get; init; }
    public bool IsAutoPatrolling { get; init; }
    public int Shield { get; init; }
    /// <summary>Craft::_dest. Null means patrolling at the current position (or sitting in the base).</summary>
    public World.WorldTargetReference? Destination { get; init; }
    /// <summary>Craft::_takeoff: five-second ticks left before the craft actually leaves the base.</summary>
    public int Takeoff { get; init; }

    /// <summary>Craft::setDestination's _takeoff of a craft at its base, in five-second ticks.</summary>
    public const int TakeoffTicks = 60;

    /// <summary>Craft::_mission: the craft completed its mission and is heading home.</summary>
    public bool MissionComplete { get; init; }
    /// <summary>Craft::_interceptionOrder, shown by the interception list.</summary>
    public int InterceptionOrder { get; init; }
    /// <summary>Craft::_pilots: soldier IDs chosen to fly, rewritten by Craft::getPilotList.</summary>
    public IReadOnlyList<int> Pilots { get; init; } = [];
    /// <summary>Craft::_lonAuto / _latAuto: the remembered auto-patrol point.</summary>
    public double AutoPatrolLongitude { get; init; }
    public double AutoPatrolLatitude { get; init; }
    /// <summary>MovingTarget::_speed and its cached per-tick components.</summary>
    public int Speed { get; init; }
    public double SpeedLongitude { get; init; }
    public double SpeedLatitude { get; init; }
    public double SpeedRadian { get; init; }
    /// <summary>Craft::_customSoldierDeployment: soldier ID to point, set by the battle's deployment preview.</summary>
    public IReadOnlyDictionary<int, CraftDeploymentPoint> CustomSoldierDeployment { get; init; } =
        new ReadOnlyDictionary<int, CraftDeploymentPoint>(new Dictionary<int, CraftDeploymentPoint>());
    /// <summary>Craft::_customVehicleDeployment, in save order.</summary>
    public IReadOnlyList<CraftVehicleDeployment> CustomVehicleDeployment { get; init; } = [];
    /// <summary>Craft::_inBattlescape: the craft's crew fights the campaign's battle (BattlescapeGenerator::setCraft).</summary>
    public bool InBattlescape { get; init; }
    /// <summary>Craft::_skinIndex: 0 for the plain sprite and battle map, else the skin's number.</summary>
    public int SkinIndex { get; init; }
    /// <summary>Craft::hasCustomDeployment.</summary>
    public bool HasCustomDeployment => CustomSoldierDeployment.Count != 0 || CustomVehicleDeployment.Count != 0;
}

public sealed record CraftEffectiveStats(int SoldierCapacity, int VehicleCapacity,
    int FuelMaximum, int ShieldMaximum);
public sealed record CraftUnitCapacities(int SoldierCapacity, int VehicleCapacity);
public sealed record CraftServiceCapacities(int FuelMaximum, int ShieldMaximum);

public static class CraftLogistics
{
    public static CraftEffectiveStats EffectiveStats(RuntimeCraftRule rule,
        IEnumerable<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules)
    {
        var raw = RawEffectiveStats(rule, weapons, rules);
        return new(
            UnitCapacity(raw.Soldiers, rule.EffectiveMaximumUnits),
            UnitCapacity(raw.Vehicles, rule.EffectiveMaximumVehiclesAndLargeSoldiers),
            SupportedValue(raw.Fuel), SupportedValue(raw.Shield));
    }

    public static CraftUnitCapacities EffectiveUnitCapacities(RuntimeCraftRule rule,
        IEnumerable<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules)
    {
        var raw = RawEffectiveStats(rule, weapons, rules);
        return new(UnitCapacity(raw.Soldiers, rule.EffectiveMaximumUnits),
            UnitCapacity(raw.Vehicles, rule.EffectiveMaximumVehiclesAndLargeSoldiers));
    }

    public static int EffectiveSoldierCapacity(RuntimeCraftRule rule,
        IEnumerable<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules)
    {
        var raw = RawEffectiveStats(rule, weapons, rules);
        return UnitCapacity(raw.Soldiers, rule.EffectiveMaximumUnits);
    }

    public static int EffectiveFuelMaximum(RuntimeCraftRule rule,
        IEnumerable<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules)
        => SupportedValue(RawEffectiveStats(rule, weapons, rules).Fuel);

    /// <summary>Fuel capacity alone, without allocating or consuming unrelated unit statistics.</summary>
    public static bool TryEffectiveFuelMaximum(RuntimeCraftRule rule,
        IReadOnlyList<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules, out int result)
    {
        long fuel = rule.FuelMaximum;
        for (var index = 0; index < weapons.Count; index++)
            if (weapons[index] is { } weapon)
                fuel += rules.CraftWeapons.GetRequiredValue(weapon.RuleId).BonusStats.GetValueOrDefault("fuelMax");
        result = (int)Math.Clamp(fuel, int.MinValue, int.MaxValue);
        return IsSupportedValue(fuel);
    }

    /// <summary>Craft::getCraftStats speed, including installed craft-weapon bonuses.</summary>
    public static bool TryEffectiveSpeedMaximum(RuntimeCraftRule rule,
        IReadOnlyList<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules, out int result)
    {
        long speed = rule.SpeedMaximum;
        for (var index = 0; index < weapons.Count; index++)
        {
            if (weapons[index] is not { } weapon) continue;
            speed += rules.CraftWeapons.GetRequiredValue(weapon.RuleId).BonusStats
                .GetValueOrDefault("speedMax");
        }
        result = (int)Math.Clamp(speed, int.MinValue, int.MaxValue);
        return IsSupportedValue(speed);
    }

    /// <summary>Craft::getCraftStats sight range, including every installed weapon.</summary>
    public static bool TryEffectiveSightRange(RuntimeCraftRule rule,
        IReadOnlyList<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules, out int result)
    {
        long range = rule.SightRange;
        for (var index = 0; index < weapons.Count; index++)
        {
            if (weapons[index] is not { } weapon) continue;
            range += rules.CraftWeapons.GetRequiredValue(weapon.RuleId).BonusStats
                .GetValueOrDefault("sightRange");
        }
        result = (int)Math.Clamp(range, int.MinValue, int.MaxValue);
        return range is >= int.MinValue and <= int.MaxValue;
    }

    /// <summary>
    /// Geoscape shield stats include every installed weapon, even a disabled one. A capacity below 0 is one of 0, as <c>Craft::setShield</c>
    /// holds the shield at 0 or more and nothing recharges up to such a capacity; false only for a sum past the range.
    /// </summary>
    public static bool TryEffectiveGeoscapeShields(RuntimeCraftRule rule,
        IReadOnlyList<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules, out int capacity, out int recharge)
    {
        long maximum = rule.ShieldCapacity;
        long rate = rule.ShieldRechargeInGeoscape;
        for (var index = 0; index < weapons.Count; index++)
        {
            if (weapons[index] is not { } weapon) continue;
            var bonus = rules.CraftWeapons.GetRequiredValue(weapon.RuleId).BonusStats;
            maximum += bonus.GetValueOrDefault("shieldCapacity");
            rate += bonus.GetValueOrDefault("shieldRechargeInGeoscape");
        }
        capacity = (int)Math.Clamp(maximum, 0, int.MaxValue);
        recharge = (int)Math.Clamp(rate, int.MinValue, int.MaxValue);
        return IsSupportedValue(maximum) && rate is >= int.MinValue and <= int.MaxValue;
    }

    /// <summary>Craft::isDestroyed: damage reaches damageMax including installed-weapon bonuses.</summary>
    public static bool IsDestroyed(CraftLogisticsState state, RuntimeCraftRule rule, RuntimeRuleCatalog rules) =>
        state.Damage >= EffectiveDamageMaximum(state, rule, rules);

    /// <summary>Craft::_stats.damageMax after installed-weapon bonuses, without allocating.</summary>
    public static long EffectiveDamageMaximum(CraftLogisticsState state, RuntimeCraftRule rule, RuntimeRuleCatalog rules)
    {
        long damageMaximum = rule.DamageMaximum;
        var weapons = state.Weapons;
        for (var index = 0; index < weapons.Count; index++)
        {
            if (weapons[index] is not { } weapon) continue;
            damageMaximum += rules.CraftWeapons.GetRequiredValue(weapon.RuleId).BonusStats
                .GetValueOrDefault("damageMax");
        }
        return damageMaximum;
    }

    /// <summary>
    /// Craft::_stats radar range and chance after installed-weapon bonuses, for Craft::detect.
    /// The reference adds these as ints; the port clamps instead of overflowing.
    /// </summary>
    public static void EffectiveRadar(RuntimeCraftRule rule, IReadOnlyList<CraftWeaponSnapshot?> weapons,
        RuntimeRuleCatalog rules, out int radarRange, out int radarChance)
    {
        long range = rule.RadarRange;
        long chance = rule.RadarChance;
        for (var index = 0; index < weapons.Count; index++)
        {
            if (weapons[index] is not { } weapon) continue;
            var bonus = rules.CraftWeapons.GetRequiredValue(weapon.RuleId).BonusStats;
            range += bonus.GetValueOrDefault("radarRange");
            chance += bonus.GetValueOrDefault("radarChance");
        }
        radarRange = ClampSupportedValue(range);
        radarChance = ClampSupportedValue(chance);
    }

    /// <summary>Craft::areTooManyItemsOnboard counts only the craft item container.</summary>
    public static bool TooManyItemsOnboard(CraftLogisticsState state, RuntimeCraftRule rule,
        RuntimeRuleCatalog rules)
    {
        var (maximumItems, maximumStorage) = ItemCapacity(rule, state.Weapons, rules);
        long quantity = 0;
        double size = 0;
        foreach (var pair in state.Items)
        {
            quantity += pair.Value;
            size += rules.Items.GetRequiredValue(pair.Key).Size * pair.Value;
        }
        return quantity > Math.Max(0, maximumItems) ||
            size > Math.Max(0, maximumStorage) + 0.05;
    }

    /// <summary>Craft::getMaxItemsRaw and getMaxStorageSpaceRaw.</summary>
    private static (long Items, double Storage) ItemCapacity(RuntimeCraftRule rule, IEnumerable<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules)
    {
        long maximumItems = rule.MaximumItems;
        double maximumStorage = rule.MaximumStorageSpace;
        foreach (var weapon in weapons)
        {
            if (weapon is null) continue;
            var bonus = rules.CraftWeapons.GetRequiredValue(weapon.RuleId);
            maximumItems += bonus.BonusStats.GetValueOrDefault("maxItems");
            maximumStorage += bonus.BonusStorageSpace;
        }
        return (maximumItems, maximumStorage);
    }

    /// <summary>
    /// <c>CraftWeaponsState::lstWeaponsClick</c>: whether the craft still holds its load with <paramref name="weapons"/> in place of its own. Only a
    /// capacity that the change touches is asked for, without the limits of the rule. <paramref name="crewSpace"/> and <paramref name="largeSoldiers"/> are its crew's.
    /// </summary>
    internal static bool HoldsItsLoadWith(CraftLogisticsState state, IReadOnlyList<CraftWeaponSnapshot?> weapons, int crewSpace, int largeSoldiers,
        RuntimeCraftRule rule, RuntimeRuleCatalog rules)
    {
        var (before, after) = (RawEffectiveStats(rule, state.Weapons, rules), RawEffectiveStats(rule, weapons, rules));
        if (after.Soldiers != before.Soldiers && after.Soldiers < crewSpace + state.Vehicles.Sum(vehicle => (long)(vehicle.SpaceOccupied ??
            rules.Armors[rules.Items.GetRequiredValue(vehicle.RuleId).VehicleArmor!.Value].Value.SpaceOccupied))) return false;
        if (after.Vehicles != before.Vehicles && after.Vehicles < state.Vehicles.Count + (long)largeSoldiers) return false;
        var (itemsBefore, itemsAfter) = (ItemCapacity(rule, state.Weapons, rules), ItemCapacity(rule, weapons, rules));
        long quantity = 0;
        double size = 0;
        foreach (var pair in state.Items)
        {
            var item = rules.Items.GetRequiredValue(pair.Key);
            if (item.VehicleArmor is not null) continue;
            quantity += pair.Value;
            size += item.Size * pair.Value;
        }
        if (itemsAfter.Items != itemsBefore.Items && itemsAfter.Items < quantity) return false;
        // AreSame of the reference's fmath.h: capacities that differ by rounding alone are the same.
        var (one, other) = (itemsAfter.Storage, itemsBefore.Storage);
        return Math.Abs(one - other) <= Math.Pow(2, -52) * Math.Max(1, Math.Max(Math.Abs(one), Math.Abs(other))) || one - size >= 0;
    }

    public static int EffectiveShieldMaximum(RuntimeCraftRule rule,
        IEnumerable<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules)
        => SupportedValue(RawEffectiveStats(rule, weapons, rules).Shield);

    public static bool TryEffectiveServiceCapacities(RuntimeCraftRule rule, IEnumerable<CraftWeaponSnapshot?> weapons,
        RuntimeRuleCatalog rules, out CraftServiceCapacities capacities)
    {
        var raw = RawEffectiveStats(rule, weapons, rules);
        capacities = new(ClampSupportedValue(raw.Fuel), ClampSupportedValue(raw.Shield));
        return IsSupportedValue(raw.Fuel) && IsSupportedValue(raw.Shield);
    }

    public static bool TryEffectiveUnitCapacities(RuntimeCraftRule rule, IEnumerable<CraftWeaponSnapshot?> weapons,
        RuntimeRuleCatalog rules, out CraftUnitCapacities capacities)
    {
        try { capacities = EffectiveUnitCapacities(rule, weapons, rules); return true; }
        catch (OverflowException) { capacities = null!; return false; }
    }

    public static IReadOnlyDictionary<string, int> UnloadedWeaponItems(CraftLogisticsState state, RuntimeRuleCatalog rules)
    {
        var items = new Dictionary<string, int>(StringComparer.Ordinal);
        AddUnloadedWeaponItems(items, state, rules);
        return new ReadOnlyDictionary<string, int>(items);
    }

    public static IReadOnlyDictionary<string, int> UnloadedItems(CraftLogisticsState state, RuntimeRuleCatalog rules)
    {
        var items = new Dictionary<string, int>(StringComparer.Ordinal);
        AddUnloadedWeaponItems(items, state, rules);
        foreach (var pair in state.Items) AddItem(items, pair.Key, pair.Value);
        foreach (var vehicle in state.Vehicles)
        {
            AddItem(items, vehicle.RuleId, 1);
            var ammunition = VehicleAmmunition(vehicle, rules);
            AddItem(items, ammunition.Id, ammunition.Count);
        }
        return new ReadOnlyDictionary<string, int>(items);
    }

    /// <summary>
    /// <c>Craft::getTotalItemStorageSize</c>. Clips that cannot be counted take no room: every use of the stores asks for the size, also a
    /// query and a battle's end, which cannot be refused. The reference divides by zero there. What returns such clips to the stores is refused.
    /// </summary>
    public static double StoredSize(CraftLogisticsState state, RuntimeRuleCatalog rules)
    {
        var size = state.Items.Sum(pair => rules.Items.GetRequiredValue(pair.Key).Size * pair.Value);
        foreach (var vehicle in state.Vehicles)
        {
            size += rules.Items.GetRequiredValue(vehicle.RuleId).Size;
            var ammunition = VehicleAmmunition(vehicle, rules);
            if (ammunition.Id.Length != 0)
                size += rules.Items.GetRequiredValue(ammunition.Id).Size * ammunition.Count;
        }
        foreach (var weapon in state.Weapons.OfType<CraftWeaponSnapshot>())
        {
            var rule = rules.CraftWeapons.GetRequiredValue(weapon.RuleId);
            size += rules.Items.GetRequiredValue(rule.Launcher).Size;
            if (rule.Clip.Length != 0)
                size += rules.Items.GetRequiredValue(rule.Clip).Size * (CountedWeaponClips(weapon, rules) ?? 0);
        }
        return size;
    }

    internal static int WeaponClipCount(CraftWeaponSnapshot weapon, RuntimeRuleCatalog rules) =>
        CountedWeaponClips(weapon, rules) ?? throw new InvalidDataException("Craft weapon clip divisor must be positive.");

    private static int? CountedWeaponClips(CraftWeaponSnapshot weapon, RuntimeRuleCatalog rules)
    {
        var rule = rules.CraftWeapons.GetRequiredValue(weapon.RuleId);
        if (rule.Clip.Length == 0) return 0;
        var clip = rules.Items.GetRequiredValue(rule.Clip);
        var divisor = clip.ClipSize > 0 ? clip.ClipSize : rule.RearmRate;
        if (divisor <= 0) return null;
        return checked((int)Math.Floor((double)weapon.Ammo / divisor));
    }

    /// <summary>The clips that a vehicle takes out of the stores and gives back, or an empty name for one that loads none.</summary>
    internal static (string Id, int Count) VehicleAmmunition(CraftVehicleSnapshot vehicle, RuntimeRuleCatalog rules)
    {
        var rule = rules.Items.GetRequiredValue(vehicle.RuleId);
        return VehicleClip(rule) is { } clip ? (rules.Items.GetExternalId(clip), VehicleClipsLoaded(rule, rules)) : ("", 0);
    }

    /// <summary>
    /// <c>RuleItem::getVehicleClipAmmo</c>: the ammunition of the vehicle's fixed slot, or null for none. The mod's check leaves a vehicle
    /// no slot but 0 and -1.
    /// </summary>
    internal static RuleHandle<ItemRuleFamily>? VehicleClip(RuntimeItemRule rule) =>
        rule.VehicleFixedAmmoSlot >= 0 && rule.VehicleFixedAmmoSlot < rule.CompatibleAmmo.Count &&
        rule.CompatibleAmmo[rule.VehicleFixedAmmoSlot] is { Count: not 0 } ammunition ? ammunition[0] : null;

    /// <summary><c>RuleItem::getVehicleClipSize</c>: the rounds of a full vehicle, the weapon's own where both it and its clip have a size, else the clip's.</summary>
    internal static int VehicleClipSize(RuntimeItemRule rule, RuntimeRuleCatalog rules) =>
        VehicleClip(rule) is { } clip && rules.Items[clip].Value.ClipSize is var rounds && (rounds <= 0 || rule.ClipSize <= 0) ? rounds : rule.ClipSize;

    /// <summary><c>RuleItem::getVehicleClipsLoaded</c>: the clips that fill a vehicle, as many as the clip has rounds where the weapon has no size; none without ammunition.</summary>
    internal static int VehicleClipsLoaded(RuntimeItemRule rule, RuntimeRuleCatalog rules) =>
        VehicleClip(rule) is not { } clip ? 0 :
        rules.Items[clip].Value.ClipSize is var rounds && rounds > 0 && rule.ClipSize > 0 ? rule.ClipSize / rounds : rounds;

    public static bool HasNegativeCapacity(CraftLogisticsState state, RuntimeCraftRule rule, RuntimeRuleCatalog rules)
        => HasNegativeCapacity(rule, state.Weapons, rules);

    public static CraftLogisticsState LoadStarting(RuntimeCraftRule rule, RuntimeCraftTemplate? template)
    {
        if (rule.WeaponSlots is < 0 or > 4) throw new InvalidDataException("Craft weapon slot count is outside the reference range.");
        var weapons = new CraftWeaponSnapshot?[rule.WeaponSlots];
        for (var i = 0; i < weapons.Length && i < (template?.Weapons.Count ?? 0); i++)
            if (template!.Weapons[i] is { } weapon)
                weapons[i] = new(weapon.RuleId, weapon.Ammo, weapon.Rearming, weapon.Disabled);
        return new(template?.Fuel ?? 0, template?.Damage ?? 0, template?.Status ?? "STR_READY",
            Array.AsReadOnly(weapons), new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(
                template?.Items ?? new Dictionary<string, int>(), StringComparer.Ordinal)),
            Array.AsReadOnly(template?.Vehicles.Select(v => new CraftVehicleSnapshot(v.RuleId, v.Ammo)
            { Size = v.Size, SpaceOccupied = v.SpaceOccupied }).ToArray() ?? []))
        {
            Name = template?.Name ?? string.Empty,
            ExcessFuel = template?.ExcessFuel ?? 0,
            LowFuel = template?.LowFuel ?? false,
            Shield = template?.Shield ?? 0
        };
    }

    /// <summary>
    /// Craft::setFuel, including excess item-fuel refunds after capacity changes. <paramref name="between"/>: between two weapons of a slot, where
    /// a tank below 0 is played as there, with a fuel of its size until the next weapon is mounted.
    /// </summary>
    public static (CraftLogisticsState State, int FuelItemChange) SetFuel(
        CraftLogisticsState state, RuntimeCraftRule rule, RuntimeRuleCatalog rules, int fuel, bool between = false)
    {
        if (!TryEffectiveFuelMaximum(rule, state.Weapons, rules, out var maximum))
            throw new SupportedRangeException("Craft weapon bonuses exceed the supported fuel capacity range.");
        return SetFuel(state, rule, maximum, fuel, between);
    }

    private static (CraftLogisticsState State, int FuelItemChange) SetFuel(
        CraftLogisticsState state, RuntimeCraftRule rule, int maximum, int fuel, bool between = false)
    {
        if (maximum < 0 && !between) throw new InvalidDataException("Craft maximum fuel cannot be negative.");
        var itemChange = 0;
        var excess = state.ExcessFuel;
        if (fuel > maximum && rule.RefuelItem is not null)
        {
            var overflow = checked(fuel - maximum + excess);
            if (overflow > 0)
            {
                if (rule.RefuelRate <= 0) throw new InvalidDataException("Item flight fuel refunds require a positive refuel rate.");
                itemChange = overflow / rule.RefuelRate;
                excess = overflow % rule.RefuelRate;
            }
        }
        fuel = Math.Min(Math.Max(fuel, 0), maximum);
        return (state.Fuel == fuel && state.ExcessFuel == excess ? state : state with { Fuel = fuel, ExcessFuel = excess }, itemChange);
    }

    public static (CraftLogisticsState State, int FuelItemChange, bool MissingFuel) Refuel(
        CraftLogisticsState state, RuntimeCraftRule rule, RuntimeRuleCatalog rules, int availableFuelItems)
    {
        var maximum = EffectiveFuelMaximum(rule, state.Weapons, rules);
        if (maximum < 0) throw new InvalidDataException("Craft maximum fuel cannot be negative.");
        var itemChange = 0;
        var missing = false;
        if (state.Fuel < maximum)
        {
            if (rule.RefuelItem is null || availableFuelItems > 0)
            {
                if (rule.RefuelItem is not null) itemChange--;
                var fuel = SetFuel(state, rule, maximum, checked(state.Fuel + rule.RefuelRate));
                itemChange = checked(itemChange + fuel.FuelItemChange);
                state = fuel.State with { LowFuel = rule.RefuelItem is null && state.LowFuel };
            }
            else if (!state.LowFuel)
            {
                missing = true;
                state = state.Fuel > 0 ? state with { Status = "STR_READY" } : state with { LowFuel = true };
            }
        }
        if (state.Fuel >= maximum)
            state = state with { Status = state.Weapons.Any(w => w is { Rearming: true, Disabled: false }) ? "STR_REARMING" : "STR_READY" };
        return (state, itemChange, missing);
    }

    public static CraftLogisticsState Purchase(RuntimeCraftRule rule, RuntimeRuleCatalog rules, double longitude, double latitude)
    {
        if (rule.WeaponSlots is < 0 or > 4) throw new InvalidDataException("Craft weapon slot count is outside the reference range.");
        var weapons = new CraftWeaponSnapshot?[rule.WeaponSlots];
        for (var i = 0; i < weapons.Length && i < rule.FixedWeaponSlots.Count; i++)
            if (rule.FixedWeaponSlots[i].Length != 0) weapons[i] = new(rule.FixedWeaponSlots[i], 0);
        if (HasNegativeCapacity(rule, weapons, rules)) Array.Clear(weapons);
        return new(0, 0, "STR_REFUELLING", Array.AsReadOnly(weapons),
            new ReadOnlyDictionary<string, int>(new Dictionary<string, int>()), [])
        { Longitude = longitude, Latitude = latitude };
    }

    public static CraftLogisticsState Arrive(CraftLogisticsState state, RuntimeCraftRule rule, RuntimeRuleCatalog rules,
        double longitude, double latitude) => Checkup(state, rule, rules) with { Longitude = longitude, Latitude = latitude };

    /// <summary>Craft::checkup: what the craft needs first in its base, and which weapons wait for rounds.</summary>
    internal static CraftLogisticsState Checkup(CraftLogisticsState state, RuntimeCraftRule rule, RuntimeRuleCatalog rules)
    {
        var weapons = state.Weapons.ToArray();
        var allFull = true;
        for (var i = 0; i < weapons.Length; i++)
        {
            if (weapons[i] is not { } weapon) continue;
            var weaponRule = rules.CraftWeapons.GetRequiredValue(weapon.RuleId);
            if (weapon.Ammo >= weaponRule.AmmoMaximum || weapon.Disabled) continue;
            weapons[i] = weapon with { Rearming = true };
            allFull = false;
        }
        // It only compares the capacity, so one past 32 bits needs no refusal here; burning and refuelling have one.
        var fuelMaximum = RawEffectiveStats(rule, weapons, rules).Fuel;
        return state with
        {
            Weapons = Array.AsReadOnly(weapons),
            Status = state.Damage > 0 ? "STR_REPAIRS" : !allFull ? "STR_REARMING" : state.Fuel < fuelMaximum ? "STR_REFUELLING" : "STR_READY",
        };
    }

    private static RawCraftEffectiveStats RawEffectiveStats(RuntimeCraftRule rule,
        IEnumerable<CraftWeaponSnapshot?> weapons, RuntimeRuleCatalog rules)
    {
        long soldiers = rule.SoldierCapacity;
        long vehicles = rule.VehicleCapacity;
        long fuel = rule.FuelMaximum;
        long shield = rule.ShieldCapacity;
        foreach (var weapon in weapons.OfType<CraftWeaponSnapshot>())
        {
            var bonus = rules.CraftWeapons.GetRequiredValue(weapon.RuleId).BonusStats;
            soldiers += bonus.GetValueOrDefault("soldiers");
            vehicles += bonus.GetValueOrDefault("vehicles");
            fuel += bonus.GetValueOrDefault("fuelMax");
            shield += bonus.GetValueOrDefault("shieldCapacity");
        }
        return new(soldiers, vehicles, fuel, shield);
    }

    private static void AddUnloadedWeaponItems(Dictionary<string, int> items, CraftLogisticsState state,
        RuntimeRuleCatalog rules)
    {
        foreach (var weapon in state.Weapons.OfType<CraftWeaponSnapshot>())
        {
            var rule = rules.CraftWeapons.GetRequiredValue(weapon.RuleId);
            AddItem(items, rule.Launcher, 1);
            AddItem(items, rule.Clip, WeaponClipCount(weapon, rules));
        }
    }

    private static void AddItem(Dictionary<string, int> items, string id, int count)
    {
        if (count > 0 && id.Length != 0) items[id] = checked(items.GetValueOrDefault(id) + count);
    }

    private static bool HasNegativeCapacity(RuntimeCraftRule rule, IEnumerable<CraftWeaponSnapshot?> weapons,
        RuntimeRuleCatalog rules)
    {
        var raw = RawEffectiveStats(rule, weapons, rules);
        _ = SupportedValue(raw.Soldiers);
        _ = SupportedValue(raw.Vehicles);
        return raw.Soldiers < 0 || raw.Vehicles < 0;
    }

    private static int UnitCapacity(long value, int maximum)
        => Math.Min(Math.Max(0, SupportedValue(value)), maximum);

    private static int SupportedValue(long value)
    {
        if (!IsSupportedValue(value))
            throw new SupportedRangeException(StrategicLimitReasons.CraftWeaponBonusesCapacityRange);
        return (int)value;
    }

    private static bool IsSupportedValue(long value) => value is >= int.MinValue and <= int.MaxValue;
    private static int ClampSupportedValue(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    private readonly record struct RawCraftEffectiveStats(long Soldiers, long Vehicles, long Fuel, long Shield);
}
