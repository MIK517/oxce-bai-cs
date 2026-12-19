using Oxce.Gameplay.Campaigns;

namespace Oxce.Engine.Menus;

/// <summary>What the main menu shows of the loaded game.</summary>
/// <param name="MasterVersion">ModInfo::getVersionDisplay of the active master.</param>
/// <param name="Program">The program's name and version.</param>
/// <param name="DataProblem">Why the <c>standard</c> or <c>common</c> folder does not fit this version; null when both do.</param>
public sealed record MainMenuView(string MasterVersion, string Program, string? DataProblem);

/// <summary>The application itself as the menu screens ask it (ADR 0054); the app implements it.</summary>
public interface IGameApplication
{
    /// <summary>The main menu's texts, with the check of the data folders, which logs what it finds.</summary>
    MainMenuView OpenMainMenu();

    /// <summary>Whether the command line asked for a save (<c>Options::getLoadLastSave</c>); true once (<c>expendLoadLastSave</c>).</summary>
    bool TakeLoadRequest();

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
