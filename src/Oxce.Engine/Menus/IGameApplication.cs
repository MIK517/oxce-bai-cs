using Oxce.Core.Options;
using Oxce.Gameplay.Campaigns;

namespace Oxce.Engine.Menus;

/// <summary>What the main menu shows of the loaded game.</summary>
/// <param name="MasterVersion">ModInfo::getVersionDisplay of the active master.</param>
/// <param name="Program">The program's name and version.</param>
/// <param name="DataProblem">Why the <c>standard</c> or <c>common</c> folder does not fit this version; null when both do.</param>
public sealed record MainMenuView(string MasterVersion, string Program, string? DataProblem);

/// <summary>What the command line asks the main menu to load.</summary>
public enum LoadRequest
{
    None,

    /// <summary><c>-continue</c>: the latest save of the list.</summary>
    Newest,

    /// <summary><c>-load</c>: the file it names, which only the application knows.</summary>
    CommandLineFile,
}

/// <summary>Why a save was not loaded.</summary>
/// <param name="Message">The reason, or the refusal's code when <paramref name="Unsupported"/>.</param>
/// <param name="Unsupported">Whether what comes after the load is of a later branch.</param>
public sealed record LoadFailure(string Message, bool Unsupported = false);

/// <summary>The kind of a save, which gives its file and the campaign's name (<c>SaveType</c>).</summary>
public enum SaveKind
{
    /// <summary><c>SAVE_DEFAULT</c>: the name and the replaced save <c>ListSaveState</c> chose.</summary>
    Named,
    Quick,

    /// <summary><c>SAVE_INSTA</c>: a file of its own for each second.</summary>
    Instant,
    AutoGeoscape,
    AutoBattlescape,
    Ironman,

    /// <summary><c>SAVE_IRONMAN_END</c>: the save before an ironman campaign is left for the main menu.</summary>
    IronmanEnd,
}

/// <summary>A save the application is to write.</summary>
public sealed record SaveRequest(SaveKind Kind)
{
    /// <summary>The file name of the save a <see cref="SaveKind.Named"/> one replaces, which takes the new name's file; null for a new one.</summary>
    public string? Replaced { get; init; }

    /// <summary>The name a <see cref="SaveKind.Named"/> save gives the campaign.</summary>
    public string Name { get; init; } = "";

    /// <summary>The campaign's days passed for the daily <see cref="SaveKind.AutoGeoscape"/>, which pick its slot; 0 for the others.</summary>
    public int Day { get; init; }
}

/// <summary>The folders the options' page shows; empty where there is none.</summary>
/// <param name="GameData">The original game's files.</param>
/// <param name="EngineData">The data folder's <c>common</c>.</param>
/// <param name="User">The user folder.</param>
/// <param name="Saves">The active master's saves.</param>
/// <param name="Config">The folder of <c>options.cfg</c>.</param>
public sealed record FolderPaths(string GameData, string EngineData, string User, string Saves, string Config);

/// <summary>A mod the mod list shows, as <c>ModInfo</c> gives it.</summary>
/// <param name="Id">The mod's ID.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">Its description.</param>
/// <param name="Author">Its author.</param>
/// <param name="Version">Its version as written (<c>getVersion</c>).</param>
/// <param name="VersionDisplay">The version it shows (<c>getVersionDisplay</c>).</param>
/// <param name="IsMaster">Whether it is a master.</param>
/// <param name="Master">The master it builds on; empty for none.</param>
public sealed record ModEntry(string Id, string Name, string Description, string Author, string Version, string VersionDisplay, bool IsMaster, string Master)
{
    /// <summary><c>isEngineOk</c>: this engine runs it.</summary>
    public bool EngineOk { get; init; } = true;

    /// <summary><c>getRequiredExtendedEngine</c>; empty for none.</summary>
    public string RequiredExtendedEngine { get; init; } = "";

    /// <summary><c>getRequiredExtendedVersion</c>; empty for none.</summary>
    public string RequiredExtendedVersion { get; init; } = "";

    /// <summary><c>getRequiredMasterVersion</c>; empty for none.</summary>
    public string RequiredMasterVersion { get; init; } = "";

    /// <summary>The masters whose version is below <see cref="RequiredMasterVersion"/>.</summary>
    public IReadOnlySet<string> UnfitMasters { get; init; } = new HashSet<string>();

    /// <summary><c>ModInfo::canActivate</c>: a master, a mod of no master or one of the active master.</summary>
    public bool CanActivate(string masterId) => IsMaster || Master.Length == 0 || Master == masterId;

    /// <summary><c>ModInfo::isParentMasterOk</c>.</summary>
    public bool IsParentMasterOk(string masterId) => !UnfitMasters.Contains(masterId);
}

/// <summary>What the mod list edits: <c>Options::getModInfos</c> and <c>Options::mods</c>.</summary>
/// <param name="Mods">The mods that can be loaded, by ID.</param>
/// <param name="List">The player's list in its order, as last stored.</param>
/// <param name="Engine"><c>OPENXCOM_VERSION_ENGINE</c>.</param>
public sealed record ModList(IReadOnlyDictionary<string, ModEntry> Mods, IReadOnlyList<UserModEntry> List, string Engine);

/// <summary>The application itself as the menu screens ask it (ADR 0054); the app implements it.</summary>
public interface IGameApplication
{
    /// <summary>The main menu's texts, with the check of the data folders, which logs what it finds.</summary>
    MainMenuView OpenMainMenu();

    /// <summary>The program's name and version.</summary>
    string Program { get; }

    /// <summary>The save the command line asked for (<c>Options::getLoadLastSave</c>), once (<c>expendLoadLastSave</c>); none for <c>-continue</c> without a save.</summary>
    LoadRequest TakeLoadRequest();

    /// <summary>The saves of the active master.</summary>
    ISaveCatalogue Saves { get; }

    /// <summary>The options as the options screens edit them.</summary>
    GameOptions Options { get; }

    /// <summary>
    /// <c>SDL_ListModes</c>: the sizes of the fullscreen modes of the window's display, the largest first; empty, which is logged, when the
    /// system names none.
    /// </summary>
    IReadOnlyList<(int Width, int Height)> GetDisplayModes();

    /// <summary><c>Options::mute</c>: no sound device opened.</summary>
    bool Mute { get; }

    /// <summary>The names of the sound fonts that the player has put in the user folder's <c>SoundFonts</c>.</summary>
    IReadOnlyList<string> SoundFonts { get; }

    /// <summary>Whether the system has a file of instruments for MIDI music. It is not read for this, so it may still turn out to be of no use, which only the log tells then.</summary>
    bool HasSystemInstruments { get; }

    /// <summary>The folders the game uses.</summary>
    FolderPaths GetFolders();

    /// <summary><c>CrossPlatform::openExplorer</c>: shows a folder in the system's file manager; a failure is logged.</summary>
    void OpenFolder(string path);

    /// <summary>Whether the mod is switched on in the player's whole list (<c>Options::mods</c>), also one the active master does not allow.</summary>
    bool IsModActive(string modId);

    /// <summary>The mods as the game's last start found them and the list as last stored (<c>Options::getModInfos</c>, <c>Options::mods</c>).</summary>
    ModList GetMods();

    /// <summary><c>Options::save</c> with the mod list: the options in force and the list are stored together; a failure is logged.</summary>
    void SaveMods(IReadOnlyList<UserModEntry> mods);

    /// <summary><c>Mod::getFixedUserOptions</c>: the options the loaded mods fix, which the player cannot change.</summary>
    IReadOnlySet<string> FixedOptions { get; }

    /// <summary>
    /// <c>SavedGame::load</c> and the geoscape over it, with its battle when it has one, which becomes the application's only state.
    /// Null when the campaign is open; after a failure the campaign that was open, the stack and the file are as they were.
    /// </summary>
    /// <param name="fileName">The save (<see cref="SaveEntry.FileName"/>); null for the file of <c>-load</c>.</param>
    LoadFailure? LoadCampaign(string? fileName);

    /// <summary>
    /// Whether the host runs a step of the AI that plays X-COM's units, between two of which the reference saves and loads: a save or a load waits for its end, however it ends. In the turn that a
    /// player ended both are refused (ADR 0054).
    /// </summary>
    bool SaveWaits { get; }

    /// <summary>
    /// <c>SavedGame::save</c> of the open campaign in the active master's folder, named as the save's kind names it. Null when it was
    /// written, else the message of the failure, which is logged and leaves the old file.
    /// </summary>
    string? SaveCampaign(SaveRequest request);

    /// <summary>The rules' <c>startingDifficulty</c>, as written: any number.</summary>
    int StartingDifficulty { get; }

    /// <summary>
    /// <c>Mod::newSave</c> and the geoscape over it, which becomes the application's only state. The message of a failure, after
    /// which no campaign is open and the stack is as it was; null when the campaign is open.
    /// </summary>
    /// <param name="difficulty">The chosen difficulty.</param>
    /// <param name="ironman">A campaign with one save only.</param>
    string? StartCampaign(CampaignDifficulty difficulty, bool ironman);

    /// <summary><c>SavedGame::isIronman</c> of the open campaign; false without one.</summary>
    bool Ironman { get; }

    /// <summary>
    /// <c>Game::setState</c> with the geoscape of the open campaign, and its battle when one is running: what the options reopen after
    /// they changed.
    /// </summary>
    void ShowCampaign();

    /// <summary><c>Game::setSavedGame(0)</c>: the open campaign is closed without a save. Its state is the caller's to replace.</summary>
    void CloseCampaign();

    /// <summary>Game::quit.</summary>
    void Quit();

    /// <summary><c>Options::reload</c> with a new <c>StartState</c>: the content is dropped and loaded again in the same process.</summary>
    void Restart();
}

/// <summary>StartState's <c>LoadingPhase</c>.</summary>
public enum GameLoadPhase
{
    Started,
    Failed,
    Successful,
}

/// <summary>The load of the game's content on a worker, as the start screen follows it. The app implements it.</summary>
public interface IGameLoad
{
    GameLoadPhase Phase { get; }

    /// <summary>What the worker is doing, in English, as no language is loaded yet; empty before its first stage.</summary>
    string Stage { get; }

    /// <summary>The message of a failed load.</summary>
    string Failure { get; }

    /// <summary>Starts the worker.</summary>
    void Start();

    /// <summary>After a successful load, on the loop's thread: the content, its options and its language become the application's.</summary>
    void Publish();
}
