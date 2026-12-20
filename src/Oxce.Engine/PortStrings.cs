using System.Globalization;

namespace Oxce.Engine;

/// <summary>
/// The port's own strings (ADR 0049, Phase 8 branch 1 S7): the lines the port's interim screens show that the reference has no
/// string for (its key help, the replay's lines, the logistics client's reports). Each has a <c>PORT_</c> key a language file or
/// an <c>extraStrings</c> rule may define; a language without it shows the English here. Strings the reference has are looked up by
/// their <c>STR_</c> keys and are not in this table.
/// </summary>
public static class PortStrings
{
    /// <summary>The English of every port key; <c>{0}</c>, <c>{1}</c>, ... are the arguments.</summary>
    public static IReadOnlyDictionary<string, string> English { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // The main menu.
        ["PORT_MENU_UNSUPPORTED"] = "Not available yet: {0}",
        ["PORT_CAMPAIGN_OPTION"] = "{1} cannot be changed in a running campaign yet: {0}",
        ["PORT_CAMPAIGN_OPTIONS"] = "{1} and {2} more cannot be changed in a running campaign yet: {0}",

        // The battle screens.
        ["PORT_CUTSCENE"] = "Cutscene: {0}",
        ["PORT_FOLLOW_UP_CUTSCENE"] = "cutscene {0}",
        ["PORT_FOLLOW_UP_ARTICLES"] = "Ufopaedia articles",
        ["PORT_CAMPAIGN_LOST"] = "The campaign is lost",
        ["PORT_CAMPAIGN_WON"] = "The campaign is won",
        ["PORT_ANY_KEY_OK"] = "Any key: OK",
        ["PORT_NO_INVENTORY"] = "No inventory",
        ["PORT_INVENTORY_UNIT"] = "Unit {0}   TU {1}",
        ["PORT_INVENTORY_UNIT_FREE"] = "Unit {0}   TU {1} (free)",
        ["PORT_INVENTORY_ITEMS"] = "Items",
        ["PORT_INVENTORY_KEYS"] = "Enter: drop (Shift: swap)  G: auto  Tab: next soldier  Esc: close",
        ["PORT_MEDIKIT_USES"] = "Heal {0}  Stimulant {1}  Painkiller {2}",
        ["PORT_MEDIKIT_STATS"] = "HP {0}/{1}  Stun {2}  Morale {3}  En {4}/{5}",
        ["PORT_SCANNER_FACING"] = "facing {0}",
        ["PORT_SCANNER_BLIPS"] = "{0} blips",
        ["PORT_PROBE_SOLDIER"] = "soldier {0}",
        ["PORT_MEDIKIT_WOUNDS"] = "{0} {1}: {2} wounds",
        ["PORT_NO_BATTLE"] = "No battle",
        ["PORT_BATTLE_TURN"] = "Turn {0}  {1}",
        ["PORT_BATTLE_LEVEL"] = "Level {0}/{1}",
        ["PORT_BATTLE_LEVEL_ALL"] = "Level {0}/{1} all",
        ["PORT_BATTLE_UNIT"] = "Unit {0} {1}",
        ["PORT_BATTLE_SEEN"] = "Seen {0}  Hurt {1}",
        ["PORT_NO_UNIT_SELECTED"] = "No unit selected",
        ["PORT_ZERO_TUS"] = "Zero TUs (R)",
        ["PORT_BATTLE_PATH"] = "Path {0} steps  {1} TU {2} En",
        ["PORT_BATTLE_LATER"] = "Later: {0}",
        ["PORT_BATTLE_TIME_UNITS"] = "TU {0}/{1}  En {2}/{3}",
        ["PORT_BATTLE_HEALTH"] = "HP {0}/{1} W {2} Mo {3} St {4}",
        ["PORT_MENU_PRIME"] = "{0} TU, fuse {1} (+/-)",
        ["PORT_MENU_AIM"] = "{0}% {1} TU",
        ["PORT_FIXED"] = "fixed",
        ["PORT_COST_TU"] = "{0} TU",
        ["PORT_COST_MANA"] = "{0} Mana",
        ["PORT_FEATURE_UNLOAD"] = "U unload",
        ["PORT_FEATURE_PRIME"] = "P prime",
        ["PORT_FEATURE_SAVE_LAYOUT"] = "S save layout",
        ["PORT_FEATURE_LOAD_LAYOUT"] = "O load layout",
        ["PORT_FEATURE_CLEAR"] = "C clear",
        ["PORT_FEATURE_AUTOEQUIP"] = "A autoequip",
        ["PORT_FEATURE_TEMPLATE"] = "E template",
        ["PORT_FEATURE_RENAME"] = "R rename",
        ["PORT_FEATURE_FUSE"] = "{0} (fuse {1}, +/-)",
        ["PORT_BATTLE_KEYS"] = "Tab next  K skip  R undo  C center",
        ["PORT_BATTLE_KEYS_2"] = "X kneel  U/D up/down  G reach  PgUp/PgDn  I inv",
        ["PORT_BATTLE_LAUNCH"] = "Launch: {0} waypoints, N fires",
        ["PORT_BATTLE_PICK_TILE"] = "{0}: pick a tile",
        ["PORT_BATTLE_AIM"] = "Acc {0}% Hit {1}% {2} TU",
        ["PORT_BATTLE_AIM_REFUSED"] = "{0} ({1} TU)",

        // The battle replay's lines.
        ["PORT_REPLAY_KNEELS"] = "Kneels ({0} TU)",
        ["PORT_REPLAY_STANDS_UP"] = "Stands up ({0} TU)",
        ["PORT_REPLAY_DOOR_SUFFIX"] = ", door {0} ({1} opened, {2} TU)",
        ["PORT_REPLAY_FACES"] = "Faces {0}{1}",
        ["PORT_REPLAY_TURNS_STOP"] = "Turns to {0}: {1} ({2} eighths, {3} TU)",
        ["PORT_REPLAY_TURNS"] = "Turns to {0}",
        ["PORT_REPLAY_DOOR"] = "Door {0} ({1} opened, {2} TU)",
        ["PORT_REPLAY_STEP"] = "Step {0} ({1} TU, {2} En)",
        ["PORT_REPLAY_FALLS"] = "Falls",
        ["PORT_REPLAY_SPOTS"] = "Spots {0} unit(s)",
        ["PORT_REPLAY_FIRES"] = "Unit {0} fires {1} ({2})",
        ["PORT_REPLAY_STOPS"] = "{0} stops",
        ["PORT_REPLAY_STOPS_REASON"] = "{0} stops: {1}",
        ["PORT_REPLAY_CLOSE_QUARTERS"] = "Close quarters: unit {0} strikes first",
        ["PORT_REPLAY_MELEE_HITS"] = "Unit {0} strikes and hits",
        ["PORT_REPLAY_MELEE_MISSES"] = "Unit {0} strikes and misses",
        ["PORT_REPLAY_EXPLOSION"] = "Explosion power {0} radius {1}",
        ["PORT_REPLAY_TERRAIN_EXPLOSION"] = "Terrain explosion power {0} radius {1}",
        ["PORT_REPLAY_HIT"] = "Unit {0} takes {1} damage ({2} left)",
        ["PORT_REPLAY_DIES"] = "Unit {0} dies",
        ["PORT_REPLAY_KNOCKED_OUT"] = "Unit {0} is knocked out",
        ["PORT_REPLAY_CONVERTED"] = "Unit {0} turns into unit {1}",
        ["PORT_REPLAY_BURNS"] = "Unit {0} burns",
        ["PORT_REPLAY_PRIMED"] = "Primed: {0} turns",
        ["PORT_REPLAY_UNPRIMED"] = "Unprimed",
        ["PORT_REPLAY_PSI_WORKS"] = "Unit {0} uses {1} on unit {2}: it works",
        ["PORT_REPLAY_PSI_FAILS"] = "Unit {0} uses {1} on unit {2}: it fails",
        ["PORT_REPLAY_MIND_CONTROLLED"] = "Unit {0} is under the control of unit {1}",
        ["PORT_REPLAY_WALK_ENDS"] = "Walk ends: {0} after {1} steps ({2} TU, {3} En)",
        ["PORT_REPLAY_UNIT"] = "Unit {0}",
        ["PORT_IMPACT_FLOOR"] = "floor",
        ["PORT_IMPACT_WALL"] = "wall",
        ["PORT_IMPACT_OBJECT"] = "object",
        ["PORT_IMPACT_UNIT"] = "unit",
        ["PORT_IMPACT_OUT_OF_MAP"] = "out of the map",
        ["PORT_IMPACT_NOTHING"] = "nothing",

        // The geoscape.
        ["PORT_SAVE_UNAVAILABLE"] = "Saving is unavailable here.",
        ["PORT_LOAD_UNAVAILABLE"] = "Loading is unavailable here.",
        ["PORT_CAMPAIGN_SAVED"] = "Campaign saved.",
        ["PORT_CAMPAIGN_LOADED"] = "Campaign loaded.",
        ["PORT_WORLD_ENTRY_BLOCKED_REASON"] = "World entry is blocked: {0}",
        ["PORT_PLACE_A_BASE"] = "Place a base (B)",
        ["PORT_WORLD_ENTRY_BLOCKED"] = "World entry blocked",
        ["PORT_TIME_HALTED"] = "Time halted",
        ["PORT_BASE_PLACEMENT_UNAVAILABLE"] = "Base placement is unavailable for this session.",
        ["PORT_NO_ACCESS_LIFT"] = "No access lift is available for this base type.",
        ["PORT_START_BATTLE"] = "Start the battle",
        ["PORT_TIME_CANNOT_ADVANCE"] = "Time cannot advance",
        ["PORT_UFOPAEDIA_ARTICLE"] = "Ufopaedia article",
        ["PORT_CUTSCENE_UNAVAILABLE"] = "Cutscene unavailable",
        ["PORT_CUTSCENE_CANNOT_PLAY"] = "The cutscene {0} cannot be played yet.",
        ["PORT_MORE_PAGES"] = "More... ({0}/{1})",
        ["PORT_MINIMISE"] = "Minimise",
        ["PORT_SELF_DESTRUCT"] = "Self-destruct",
        ["PORT_SELF_DESTRUCT_ARMED"] = "Self-destruct armed",
        ["PORT_WING_HELP"] = "Shift+click adds or removes wing members; click the leader to launch.",
        ["PORT_WEAPON_OFF"] = "(off)",

        // The logistics client.
        ["PORT_LOAD_CANCELLED"] = "Load cancelled.",
        ["PORT_LOAD_CONFIRM"] = "Load saved campaign and discard unsaved changes? Y: Load  Esc: Cancel",
        ["PORT_NO_BASE"] = "No base is available.",
        ["PORT_RETURN_TO_GEOSCAPE"] = "Return to the geoscape to advance time.",
        ["PORT_NO_STARTING_SITE"] = "No legal starting-base site is available.",
        ["PORT_FIRST_BASE_NAME"] = "First Base",
        ["PORT_NO_SITE_OR_LIFT"] = "No legal site or access lift is available.",
        ["PORT_NEW_BASE_NAME"] = "Base {0}",
        ["PORT_NO_CRAFT_WEAPON_SLOT"] = "No editable craft weapon slot is available.",
        ["PORT_NO_CRAFT_OR_VEHICLE"] = "No craft or vehicle type is available.",
        ["PORT_SUPPLIES_ARRIVED"] = "Supplies arrived at base {0}.",
        ["PORT_BASE_PLACED"] = "Base placed.",
        ["PORT_BASE_CREATED"] = "Base {0} created.",
        ["PORT_FACILITY_CHANGED"] = "Facility {0} changed.",
        ["PORT_FACILITY_COMPLETED"] = "Facility {0} completed.",
        ["PORT_TRAINING_COMPLETED"] = "Soldier {0} completed training.",
        ["PORT_SOLDIER_UPDATED"] = "Soldier {0} updated.",
        ["PORT_SOLDIER_TRANSFORMED"] = "Soldier {0} transformed.",
        ["PORT_RESEARCH_UPDATED"] = "Research {0} updated.",
        ["PORT_RESEARCH_COMPLETED"] = "Research {0} completed.",
        ["PORT_PRODUCTION_UPDATED"] = "Production {0} updated.",
        ["PORT_PRODUCED"] = "Produced {0} {1}.",
        ["PORT_STARTING_BASE"] = "Starting base",
        ["PORT_LOGISTICS_KEYS"] = "I: Stores B: Buy T: Transfer R: Ready A: Base U: Staff H: Research M: Make",
        ["PORT_LOGISTICS_TIME_KEYS"] = "Space: Minute  Shift+Space: Hour  F5: Save  F9: Load  Esc: Back/quit",
        ["PORT_PLACE_STARTING_BASE"] = "P: Place starting base at 0,0",
        ["PORT_PRODUCTION_HEADER"] = "Production  Engineers {0}  Workshops {1}",
        ["PORT_RESEARCH_HEADER"] = "Research  Scientists {0}  Laboratories {1}",
        ["PORT_PRODUCTION_KEYS"] = "Up/Down: choose  Enter: start  Left/Right: select project  X: cancel selected  H/M: switch",
        ["PORT_RESEARCH_KEYS"] = "Up/Down: choose  Enter: start  X: cancel first active  H/M: switch",
        ["PORT_ENGINEERS_ASSIGNED"] = "{0} eng",
        ["PORT_SCIENTISTS_ASSIGNED"] = "{0} sci",
        ["PORT_ACTIVE"] = "Active: {0}",
        ["PORT_BASE_LAYOUT_KEYS"] = "Base layout cursor ({0},{1})  WASD: Move  Enter: Build  X: Dismantle",
        ["PORT_MAINTENANCE"] = "Monthly maintenance {0} (fac {1}, craft {2}, staff {3}, items {4})",
        ["PORT_FACILITY_CHOICE"] = "Up/Down: {0} {1}x{2} cost {3} time {4}d",
        ["PORT_PERSONNEL_KEYS"] = "Up/Down: Soldier  G: Gym  Q: Psi  C: Assign craft  O: Armor",
        ["PORT_FIT"] = "fit",
        ["PORT_GYM"] = "gym",
        ["PORT_PSI"] = "psi",
        ["PORT_CRAFT_SERVICE"] = "Fuel {0}/{1}  Damage {2}  Shield {3}/{4}",
        ["PORT_SLOT_EMPTY"] = "Slot {0}: empty",
        ["PORT_SLOT"] = "Slot {0}",
        ["PORT_BUILD_DAYS"] = "Build {0}d",
        ["PORT_DISABLED"] = "disabled",
        ["PORT_REARMING"] = "rearming",
        ["PORT_READINESS_KEYS"] = "Hourly service. E: cycle slot 1 weapon  V: toggle first vehicle  Up/Down: scroll",
        ["PORT_SHORTAGE_PAUSE"] = "Space advances time; shortages pause after the current tick.",
        ["PORT_READINESS_UNAVAILABLE"] = "Readiness queries are unavailable for this session.",
        ["PORT_CHOOSE_DESTINATION"] = "Choose destination: Up/Down, Enter",
        ["PORT_QUOTE_HEADER"] = "{0}  Funds {1}  Stores {2}/{3}  Quarters {4}/{5}",
        ["PORT_QUOTE_COLUMNS"] = "Item / person / craft                       Owned     Cost    Hours   Order/max",
        ["PORT_ORDER_OUT_OF_RANGE"] = "Order exceeds transaction range",
        ["PORT_QUOTE_TOTAL"] = "Total: {0}   Up/Down: Row  +/-: Quantity  Shift: 10",
        ["PORT_CONFIRM_ORDER"] = "Y: Confirm this order   Esc: Keep editing",
        ["PORT_REVIEW_ORDER"] = "Enter: Review confirmation",
        ["PORT_NO_ROWS"] = "No rows available.",
        ["PORT_STORES_HEADER"] = "Stores {0}/{1}  Quarters {2}/{3}",
        ["PORT_STORES_COLUMNS"] = "Item                                       Stored   Incoming   Size / Hours",
        ["PORT_IN_TRANSIT"] = "in transit",
        ["PORT_SELECT_QUANTITY"] = "Select a quantity first.",
        ["PORT_ORDER_FAILED"] = "Order failed.",
        ["PORT_ORDER_COMPLETED"] = "Order completed.",
    };

    /// <summary>
    /// A port string: the language's own string for the key when it has one, else the English of <see cref="English"/>, else the key
    /// (<c>Language::getString</c>'s missing-key answer), with the arguments at <c>{0}</c>, <c>{1}</c>, ... (<c>LocalizedText::arg</c>).
    /// </summary>
    public static string Get(Func<string, string> localize, string key, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(key);
        var text = localize(key);
        if (string.Equals(text, key, StringComparison.Ordinal) && English.TryGetValue(key, out var english)) text = english;
        return Format(text, arguments);
    }

    /// <summary>Replaces <c>{0}</c>, <c>{1}</c>, ... with the arguments, numbers in the invariant culture.</summary>
    public static string Format(string text, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(text);
        for (var index = 0; index < arguments.Length; index++)
            text = text.Replace("{" + index.ToString(CultureInfo.InvariantCulture) + "}",
                Convert.ToString(arguments[index], CultureInfo.InvariantCulture) ?? "", StringComparison.Ordinal);
        return text;
    }
}
