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

/// <summary>The application itself as the menu screens ask it (ADR 0054); the app implements it.</summary>
public interface IGameApplication
{
    /// <summary>The main menu's texts, with the check of the data folders, which logs what it finds.</summary>
    MainMenuView OpenMainMenu();

    /// <summary>The save the command line asked for (<c>Options::getLoadLastSave</c>), once (<c>expendLoadLastSave</c>); none for <c>-continue</c> without a save.</summary>
    LoadRequest TakeLoadRequest();

    /// <summary>The saves of the active master.</summary>
    ISaveCatalogue Saves { get; }

    /// <summary>Whether the mod is switched on in the player's whole list (<c>Options::mods</c>), also one the active master does not allow.</summary>
    bool IsModActive(string modId);

    /// <summary>
    /// <c>SavedGame::load</c> and the geoscape over it, with its battle when it has one, which becomes the application's only state.
    /// Null when the campaign is open; after a failure the campaign that was open, the stack and the file are as they were.
    /// </summary>
    /// <param name="fileName">The save (<see cref="SaveEntry.FileName"/>); null for the file of <c>-load</c>.</param>
    LoadFailure? LoadCampaign(string? fileName);

    /// <summary>The rules' <c>startingDifficulty</c>, as written: any number.</summary>
    int StartingDifficulty { get; }

    /// <summary>
    /// <c>Mod::newSave</c> and the geoscape over it, which becomes the application's only state. The message of a failure, after
    /// which no campaign is open and the stack is as it was; null when the campaign is open.
    /// </summary>
    string? StartCampaign(CampaignDifficulty difficulty);

    /// <summary><c>SavedGame::isIronman</c> of the open campaign; false without one.</summary>
    bool Ironman { get; }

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
