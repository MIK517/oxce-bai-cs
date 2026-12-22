using Oxce.Mods.Loading;

namespace Oxce.Mods.Discovery;

/// <summary>What the reference looks for in the data and user folders: the installed games and the names of its own mods.</summary>
public static class GameFolders
{
    /// <summary><c>_gameIsInstalled</c>'s minimum for a game's folder in the user folder or the working folder (<c>Options.cpp:646-657</c>).</summary>
    private const int MinimumGameEntries = 8;

    /// <summary>The folder names allowed in <c>standard</c> (<c>FileMap.cpp:1038-1088</c>): an update replaces that folder, so a player's mod does not belong there.</summary>
    public static IReadOnlySet<string> StandardMods { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "Aliens_Pick_Up_Weapons",
        "Aliens_Pick_Up_Weapons_TFTD",
        "Brutal_AI",
        "Brutal_AI_TFTD",
        "Demigod_Difficulty",
        "Demigod_Difficulty_TFTD",
        "Limit_Craft_Item_Capacities",
        "Limit_Craft_Item_Capacities_TFTD",
        "OpenXCom_Unlimited_Waypoints",
        "OpenXCom_Unlimited_Waypoints_TFTD",
        "PSX_Static_Cydonia_Map",
        "Smarter_Equip",
        "Smarter_Equip_TFTD",
        "StrategyCore_Swap_Small_USOs_TFTD",
        "TFTD_Damage",
        "UFOextender_Gun_Melee",
        "UFOextender_Gun_Melee_TFTD",
        "UFOextender_Psionic_Line_Of_Fire",
        "UFOextender_Psionic_Line_Of_Fire_TFTD",
        "UFOextender_Starting_Avalanches",
        "xcom1",
        "xcom2",
        "XcomUtil_Always_Daytime",
        "XcomUtil_Always_Daytime_TFTD",
        "XcomUtil_Always_Nighttime",
        "XcomUtil_Always_Nighttime_TFTD",
        "XcomUtil_Fighter_Transports",
        "XcomUtil_Fighter_Transports_TFTD",
        "XcomUtil_High_Explosive_Damage",
        "XcomUtil_High_Explosive_Damage_TFTD",
        "XcomUtil_Improved_Gauss",
        "XcomUtil_Improved_Ground_Tanks",
        "XcomUtil_Improved_Heavy_Laser",
        "XcomUtil_Infinite_Gauss",
        "XcomUtil_No_Psionics",
        "XcomUtil_No_Psionics_TFTD",
        "XcomUtil_Pistol_Auto_Shot",
        "XcomUtil_Pistol_Auto_Shot_TFTD",
        "XcomUtil_Skyranger_Weapon_Slot",
        "XcomUtil_Starting_Defensive_Base",
        "XcomUtil_Starting_Defensive_Base_TFTD",
        "XcomUtil_Starting_Defensive_Improved_Base",
        "XcomUtil_Starting_Defensive_Improved_Base_TFTD",
        "XcomUtil_Starting_Improved_Base",
        "XcomUtil_Starting_Improved_Base_TFTD",
        "XcomUtil_Statstrings",
        "XcomUtil_Statstrings_TFTD",
        "XcomUtil_Triton_Weapon_Slot",
        "XCOM_Damage",
    };

    /// <summary>
    /// <c>CrossPlatform::searchDataFolder</c> (<c>CrossPlatform.cpp:497-533</c>) for one data folder: the folder in it when it has the minimum of entries the reference asks of
    /// that name, else the one in the working folder (the reference gives up with the bare name) when it has <paramref name="minimumInWorkingFolder"/>, else null.
    /// </summary>
    internal static string? FindFolder(string dataFolder, string? workingFolder, string name, int minimumInWorkingFolder = 0)
    {
        var minimum = name switch
        {
            "UFO" or "TFTD" => 9,
            "common" => 6,
            _ => 0,
        };
        var path = Path.Combine(dataFolder, name);
        if (HasEntries(path, minimum))
        {
            return path;
        }

        return workingFolder is not null && Path.Combine(workingFolder, name) is var fallback && HasEntries(fallback, minimumInWorkingFolder) ? fallback : null;
    }

    /// <summary><c>CrossPlatform::searchDataFile</c> for a ZIP of the folder's name, with the same last place.</summary>
    internal static string? FindArchive(string dataFolder, string? workingFolder, string name) =>
        new[] { dataFolder, workingFolder }.OfType<string>().Select(folder => Path.Combine(folder, name + ".zip")).FirstOrDefault(File.Exists);

    /// <summary>
    /// <c>_setDefaultMods</c> (<c>Options.cpp:669-682</c>), the mod list of a first start: the masters of the installed games, UFO active when both are there. Without a game it is empty.
    /// </summary>
    public static IReadOnlyList<ModActivation> DefaultMods(string dataFolder, string userFolder, string? workingFolder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(userFolder);
        var mods = new List<ModActivation>();
        var haveUfo = IsInstalled("UFO");
        if (haveUfo)
        {
            mods.Add(new ModActivation("xcom1", true));
        }

        if (IsInstalled("TFTD"))
        {
            mods.Add(new ModActivation("xcom2", !haveUfo));
        }

        return mods;

        bool IsInstalled(string game) =>
            FindFolder(dataFolder, workingFolder, game, MinimumGameEntries) is not null
            || HasEntries(Path.Combine(userFolder, game), MinimumGameEntries)
            || FindArchive(dataFolder, workingFolder, game) is not null
            || File.Exists(Path.Combine(userFolder, game + ".zip"));
    }

    /// <summary><c>CrossPlatform::folderMinSize</c>: files and folders count, names with a leading dot only on Windows (<c>getFolderContents</c>).</summary>
    private static bool HasEntries(string path, int minimum) =>
        Directory.Exists(path)
        && (minimum == 0
            || Directory.EnumerateFileSystemEntries(path, "*", new EnumerationOptions { AttributesToSkip = 0 })
                .Where(static entry => OperatingSystem.IsWindows() || !Path.GetFileName(entry).StartsWith('.'))
                .Take(minimum)
                .Count() == minimum);
}
