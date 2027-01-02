namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// Pure BaseFacility::rearm transition at reference 4df3a5e. A stock below 0 is owed by the facility: it gives the rounds back and the entry
/// of the stores is gone. Here they end at 0, where the reference goes below it (ADR 0045).
/// </summary>
public static class FacilityServicing
{
    public static (int Ammo, bool MissingReported, int Used, bool Notify) Rearm(
        int ammo, int maximum, int rate, int buildTime, bool missingReported, bool itemFuel, int stock)
    {
        if (maximum <= 0 || buildTime > 0) return (ammo, missingReported, 0, false);
        if (ammo >= maximum) return (ammo, false, 0, false);
        if (ammo < 0 || rate < 0) throw new InvalidDataException("Facility service values cannot be negative.");
        var used = Math.Min(maximum - ammo, rate);
        var notify = itemFuel && stock < used && !missingReported;
        if (itemFuel && stock < used)
        {
            missingReported = true;
            used = stock;
        }
        return ((int)Math.Max(0, (long)ammo + used), missingReported, itemFuel ? used : 0, notify);
    }
}
