using System.Globalization;
using Microsoft.Extensions.Logging;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Extensions;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Files;
using Oxce.Mods.Loading;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Platform.Sdl;
using Oxce.Resources;

/// <summary>
/// The running game (ADR 0054): one application stack for the whole process, opened with the start screen over no content, its
/// content loaded on a worker and made the application's on the loop's thread, and the services the menu screens ask for.
/// </summary>
internal sealed class GameApplication : IGameApplication, IDisposable
{
    public const string EndedCode = "campaign.load-ended-unsupported (Phase 8 branch 10, StatisticsState)";
    public const string IntroCode = "menu.intro-unsupported (Phase 8 branch 11, CutsceneState)";

    /// <summary>StartState shows the fps counter by <c>fpsCounter</c> once the content is loaded; the counter is branch 11's.</summary>
    public const string FpsCounterCode = "menu.fps-counter-unsupported (Phase 8 branch 11, FpsCounter)";

    /// <summary><c>MUSIC_MIDI</c> (<c>Options.h</c>).</summary>
    private const int MidiMusic = 8;

    private readonly GameStart _start;
    private readonly string? _workingFolder;
    private readonly Func<ulong> _seed;
    private readonly Action<string>? _openFolder;
    private UserOptions _baseline;
    private ContentLoad? _load;
    private ManagedExtensionHost? _extensions;
    private string _loadedMaster = "";
    private bool _loadRequested;
    // Language::getString's set of missing keys, one for the process over every restart.
    private LanguageWarnings? _languageWarnings;

    /// <param name="start">The start up to the first screen.</param>
    /// <param name="ticks">SDL_GetTicks: milliseconds since start.</param>
    /// <param name="workingFolder">The last place for the game's own files; null for the process's working directory.</param>
    /// <param name="seed">The seed of each new or loaded campaign; null for a random one.</param>
    /// <param name="openFolder">Shows a folder in the system's file manager; null for a run that must not, which logs it.</param>
    /// <param name="openAudio">Opens the sound device by the options, now and at each restart; null for a game that is mute.</param>
    /// <param name="soundLoads">Runs the loads of the sounds that the content's load has not read; null for the thread pool.</param>
    /// <exception cref="NotSupportedException">The options ask for what is not ported.</exception>
    public GameApplication(GameStart start, Func<uint> ticks, string? workingFolder = null, Func<ulong>? seed = null, Action<string>? openFolder = null, Func<UserOptions, IAudioDevice?>? openAudio = null,
        TaskScheduler? soundLoads = null)
    {
        _start = start ?? throw new ArgumentNullException(nameof(start));
        _workingFolder = workingFolder;
        _openFolder = openFolder;
        _seed = seed ?? GameSession.RandomSeed;
        _loadRequested = start.Arguments.LoadLastSave;
        // StartState's _oldMaster: the master -master chose before the first load, else none.
        _loadedMaster = start.Arguments.MasterId;
        App = new ScreenApp(start.Options.Load(), ticks, start.Log.Diagnostics);
        _baseline = App.Options;
        Audio = CampaignComposition.UseAudio(App, openAudio ?? (static _ => null), start.Log.Diagnostics, soundLoads);
        Options = new GameOptions(App, start.Options.Load, options => GameContent.SaveOptions(options, start.Options, start.Log), SetCampaignOptions, UseCampaignContent);
    }

    public ScreenApp App { get; }

    public AudioService Audio { get; }

    public GameOptions Options { get; }

    /// <summary>The loaded game; null before the first load is done and while a restart loads.</summary>
    public GameContent? Content { get; private set; }

    /// <summary>Game::_save: the open campaign; null in the menus.</summary>
    public GameSession? Session { get; private set; }

    public IReadOnlyList<(int Width, int Height)> GetDisplayModes()
    {
        var modes = App.DisplayModes?.Invoke() ?? [];
        if (modes.Count == 0) _start.Log.Write(LogLevel.Warning, "Couldn't get display resolutions");
        return modes;
    }

    /// <summary><c>Options::mute</c>: no sound device could be opened, or it was lost.</summary>
    public bool Mute => Audio.Mute;

    public IReadOnlyList<string> SoundFonts => SoundFontFile.List(_start.UserFolder.Folder);

    public bool HasSystemInstruments => SystemInstruments.Count != 0;

    /// <summary>The files with the system's instruments; only a test names others.</summary>
    internal IReadOnlyList<string> SystemInstruments { get; set; } = SoundFontFile.FindSystemFiles();

    public FolderPaths GetFolders()
    {
        var content = Content ?? throw new InvalidOperationException("The folders need the loaded content.");
        var folder = _start.UserFolder;
        return new FolderPaths(FolderOf(content.Files!, "GEODATA/BACKPALS.DAT"), FolderOf(content.Files!, "openxcom.png"), folder.Folder,
            UserFolderChoice.IsFolderName(content.MasterId) ? folder.MasterFolder(content.MasterId) : "", folder.Folder);
    }

    public void OpenFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            _start.Log.Write(LogLevel.Warning, $"There is no folder to open: '{path}'");
            return;
        }
        if (_openFolder is null)
        {
            _start.Log.Write(LogLevel.Information, $"The folder is not opened in this run: '{path}'");
            return;
        }
        try
        {
            // Without a separator at its end, Windows' shell may take the name of a program beside the folder (user.exe for user).
            _openFolder(Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            _start.Log.Write(LogLevel.Warning, $"The folder '{path}' could not be opened: {error.Message}");
        }
    }

    // The layered file's path without the part the game asks for; nothing without the file.
    private static string FolderOf(VirtualFileCatalog files, string path)
    {
        if (!files.TryGet(path, out var file)) return "";
        var source = file!.SourcePath;
        return source.Replace('\\', '/').EndsWith("/" + path, StringComparison.OrdinalIgnoreCase) ? source[..^(path.Length + 1)] : source;
    }

    public string Program => GameVersion.Title;

    /// <summary>The saves of the active master; null before the first load is done and while a restart loads.</summary>
    public SaveCatalogue? Saves { get; private set; }

    ISaveCatalogue IGameApplication.Saves => Saves ?? throw new InvalidOperationException("The saves need the loaded content.");

    /// <summary>Game::quit, which the host reads at the start of each cycle.</summary>
    public bool QuitRequested { get; private set; }

    /// <summary>Opens the start screen, once the window has its size.</summary>
    public void Open() => Open(restart: false);

    /// <summary>
    /// The end of Game::run: a load still running is stopped and an open campaign closed first, then the options are saved. It is
    /// not for a crash.
    /// </summary>
    public void Close()
    {
        Dispose();
        GameContent.SaveOptions(Content is null ? WithChanges(_start.Options.Load()) : App.Options, _start.Options, _start.Log);
    }

    /// <summary>Stops a load that still runs and waits for it, then closes the campaign, the extensions and the sound device, also after a crash.</summary>
    public void Dispose()
    {
        _load?.Dispose();
        CloseCampaign();
        _extensions?.Dispose();
        _extensions = null;
        Audio.Dispose();
    }

    public void Quit() => QuitRequested = true;

    public void Restart()
    {
        CloseCampaign();
        GameContent.SaveOptions(App.Options, _start.Options, _start.Log);
        _baseline = App.Options;
        Options.RestartNeeded = false;
        Content = null;
        Saves = null;
        App.DropContent();
        Open(restart: true);
    }

    public int StartingDifficulty => Loaded.Content.RuntimeRules.Campaign.StartingDifficulty;

    public bool Ironman => Session?.Campaign.Identity.Ironman ?? false;

    private GameContent Loaded => Content ?? throw new InvalidOperationException("A campaign needs the loaded content.");

    // The application's options the campaign's content was made from.
    private UserOptions? _campaignOptions;

    // A campaign plays with the options and in the language as they are when it is opened, with the mods' fixed options over them, which
    // the defaults may have taken from the application's: the host is given the same (SetCampaignOptions).
    private GameContent CampaignContent()
    {
        _campaignOptions = App.Options;
        return Loaded with
        {
            Options = CampaignOptions(App.Options),
            Assets = new CampaignUiAssets(Loaded.Assets.Font, App.Context.Language!),
        };
    }

    // autoCombat stays as the application has it: the mods fix it when they load, and then the battle's key and the battle itself change it (ADR 0056).
    private UserOptions CampaignOptions(UserOptions options)
    {
        const string autoCombat = "autoCombat";
        var played = ModUserOptions.WithFixed(options, Loaded.Content.RuntimeRules.Campaign.FixedUserOptions);
        return played.GetBool(autoCombat) == options.GetBool(autoCombat) ? played : played.With(autoCombat, options.GetBool(autoCombat) ? "true" : "false");
    }

    public string? StartCampaign(CampaignDifficulty difficulty, bool ironman)
    {
        CloseCampaign();
        Content = CampaignContent();
        try
        {
            var campaign = GameSession.CreateCampaign(Content, "", _seed(), difficulty, ironman);
            Session = GameSession.Open(Content, _extensions!, _start.Log, campaign, save: null, Menus);
            Session.Show(App);
            return null;
        }
#pragma warning disable CA1031 // Rules that cannot start a campaign are the player's to read, whatever refuses them; the log has it all.
        catch (Exception error) when (error is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            CloseCampaign();
            _start.Log.Write(LogLevel.Error, $"The campaign could not be opened: {error}");
            return error.Message;
        }
    }

    public bool IsModActive(string modId) =>
        _load!.Mods!.Activation.Activations.Any(activation => activation.Enabled && activation.Id == modId);

    public ModList GetMods()
    {
        var installed = _load?.Mods ?? throw new InvalidOperationException("The mod list needs the game's mods.");
        var mods = installed.Catalog.Mods.Values.ToDictionary(static mod => mod.Metadata.Id, mod => Entry(mod.Metadata, installed.Catalog), StringComparer.Ordinal);
        // The start's refresh always stored a list, in memory at least.
        var list = _start.Options.LoadMods() ?? throw new InvalidOperationException("The mod list needs the list the start stored.");
        return new ModList(mods, list, GameVersion.Engine.Name);

        static ModEntry Entry(Oxce.Mods.Metadata.ModMetadata mod, ModCatalog catalog) =>
            new(mod.Id, mod.Name, mod.Description, mod.Author, mod.Version.Text, mod.VersionDisplay, mod.IsMaster, mod.MasterId)
            {
                EngineOk = GameVersion.Engine.Supports(mod),
                RequiredExtendedEngine = mod.RequiredExtendedEngine,
                RequiredExtendedVersion = mod.RequiredExtendedVersion,
                RequiredMasterVersion = mod.RequiredMasterVersion?.Text ?? "",
                UnfitMasters = mod.RequiredMasterVersion is not { } required
                    ? new HashSet<string>()
                    : catalog.Mods.Values.Where(master => master.Metadata.IsMaster && !master.Metadata.Version.Satisfies(required))
                        .Select(static master => master.Metadata.Id).ToHashSet(StringComparer.Ordinal),
            };
    }

    public void SaveMods(IReadOnlyList<UserModEntry> mods)
    {
        try
        {
            _start.Options.Save(App.Options, mods);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _start.Log.Write(LogLevel.Warning, $"Failed to save the options: {error.Message}");
        }
    }

    public IReadOnlySet<string> FixedOptions =>
        Loaded.Content.RuntimeRules.Campaign.FixedUserOptions.Keys.Except(ModUserOptions.RemovedFixed, StringComparer.Ordinal)
            .Where(static id => !UserOptionCatalog.TryGet(id, out var info) || !info.PlayerOnly).ToHashSet(StringComparer.Ordinal);

    public LoadFailure? LoadCampaign(string? fileName)
    {
        var content = CampaignContent();
        GameSession session;
        try
        {
            // Refused while the AI's turn runs (ADR 0043), as the quick load is.
            var loaded = HostSaveGuard.Load(Session?.Host, () => GameSession.Read(content, _start.Log, _seed(), anyMods: true, (random, options) =>
                fileName is null
                    ? Saves!.LoadNamed(_start.Arguments.LoadThisSave, content.Content, random, options)
                    : Saves!.Load(fileName, content.Content, random, options)));
            if (loaded.Campaign.Ending != 0)
            {
                _start.Log.Write(LogLevel.Error, $"The save could not be loaded: {EndedCode}");
                return new LoadFailure(EndedCode, Unsupported: true);
            }

            session = GameSession.Open(content, _extensions!, _start.Log, loaded.Campaign, save: null, Menus, loaded.Source,
                fileName ?? Saves!.NameInFolder(_start.Arguments.LoadThisSave));
        }
#pragma warning disable CA1031 // A save is the player's file: whatever is wrong with it is told, and the campaign that was open goes on.
        catch (Exception error) when (error is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            _start.Log.Write(LogLevel.Error, $"The save could not be loaded: {error}");
            return new LoadFailure(error.Message);
        }

        CloseCampaign();
        (Content, Session) = (content, session);
        try
        {
            session.LoadBattleTerrains();
            session.Show(App);
            return null;
        }
#pragma warning disable CA1031 // LoadGameState::think has the battle's terrains and its screen in its try: what a mod lacks for them is told as a broken save is.
        catch (Exception error) when (error is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            // The campaign before is gone by then. The reference's geoscape stays on the screen without a campaign; the port goes to the main menu (ADR 0055).
            CloseCampaign();
            _start.Log.Write(LogLevel.Error, $"The save could not be shown: {error}");
            App.Display.UpdateGeoscapeScale(change: true);
            App.Display.ResetDisplay();
            App.Compositor.SetState(new MainMenuState(App.Context, this));
            return new LoadFailure(error.Message);
        }
    }

    public bool SaveWaits => Session?.Host.Running is PlayAutoCombat;

    public string? SaveCampaign(SaveRequest request)
    {
        var session = Session ?? throw new InvalidOperationException("There is no campaign to save.");
        try
        {
            session.Save(request, App.Context.Language!.GetString("STR_INSTA_SAVE").Text);
            return null;
        }
#pragma warning disable CA1031 // SaveGameState::think shows every failure and the game goes on.
        catch (Exception error) when (error is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            _start.Log.Write(LogLevel.Error, $"The campaign could not be saved: {error}");
            return error.Message;
        }
    }

    private SessionMenus Menus => new(Saves!, OpenMenu, RequestSave,
        () => App.Compositor.Push(new ListSaveState(App.Context, this, OptionsOrigin.Geoscape)));

    // GeoscapeState::handle and BattlescapeState::handle; an ironman campaign has no quick saves.
    private void OpenMenu(CampaignMenu menu, BattleMenuState? battle)
    {
        var origin = battle is null ? OptionsOrigin.Geoscape : OptionsOrigin.Battlescape;
        if (menu == CampaignMenu.Pause) App.Compositor.Push(new PauseState(App.Context, this, battle));
        else if (Ironman) return;
        else if (menu == CampaignMenu.QuickLoad)
            App.Compositor.Push(new LoadGameState(App.Context, this, origin, Saves!.QuickSave, App.Compositor.Top!.Palette));
        else PushSave(origin, new SaveRequest(menu == CampaignMenu.QuickSave ? SaveKind.Quick : SaveKind.Instant));
    }

    private void RequestSave(CampaignSaveRequested request, bool inBattle)
    {
        var kind = request.Kind switch
        {
            CampaignSaveKind.Ironman => SaveKind.Ironman,
            CampaignSaveKind.Autosave => SaveKind.AutoGeoscape,
            // BattlescapeState::init.
            _ when Ironman => SaveKind.Ironman,
            _ => SaveKind.AutoBattlescape,
        };
        if (kind == SaveKind.AutoBattlescape && !Session!.Campaign.Options.Autosave) return;
        // An autosave that waited behind the window that ended the campaign: the reference leaves for the cutscene and never opens it.
        if (!Ironman && Session!.Campaign.Ending != 0) return;
        PushSave(inBattle ? OptionsOrigin.Battlescape : OptionsOrigin.Geoscape, new SaveRequest(kind) { Day = request.Day });
    }

    private void PushSave(OptionsOrigin origin, SaveRequest request) =>
        App.Compositor.Push(new SaveGameState(App.Context, this, origin, request, App.Compositor.Top!.Palette));

    public void ShowCampaign()
    {
        var session = Session ?? throw new InvalidOperationException("There is no campaign to show.");
        // OptionsBaseState::restart: the geoscape and its battle are in the options and the language in force.
        UseCampaignContent();
        session.Reopen();
    }

    // The session and its clients take the options and the language in force, if they changed: after an OK, and after a
    // Cancel that gave the campaign the saved options, which in the reference are the same variables everything reads.
    private void UseCampaignContent()
    {
        if (Session is not { } session) return;
        if (ReferenceEquals(_campaignOptions, App.Options) && ReferenceEquals(Content!.Assets.Language, App.Context.Language)) return;
        Content = CampaignContent();
        session.UseContent(Content);
    }

    // The host's set-options action (ADR 0054), with the mods' fixed options over the draft, which the defaults may have taken them from.
    private string? SetCampaignOptions(UserOptions options) => Session?.SetOptions(CampaignOptions(options))?.Code;

    public void CloseCampaign()
    {
        var session = Session;
        Session = null;
        session?.Dispose();
    }

    public MainMenuView OpenMainMenu()
    {
        var content = Content ?? throw new InvalidOperationException("The main menu needs the loaded content.");
        var problem = FindDataProblem(_load!.Mods!.Catalog, content.Files!, _start.Log);
        return new MainMenuView(content.VersionDisplay, GameVersion.Title, problem);
    }

    /// <summary><c>MainMenuState::init</c>: <c>-load</c>'s file, else <c>-continue</c> when the list of saves is not empty.</summary>
    public LoadRequest TakeLoadRequest()
    {
        if (!_loadRequested) return LoadRequest.None;
        if (_start.Arguments.LoadThisSave.Length != 0)
        {
            _loadRequested = false;
            _start.Log.Write(LogLevel.Information, "Loading saved game passed as parameter");
            return LoadRequest.CommandLineFile;
        }

        // Only the list of saves expends it (ListLoadState::init), so -continue waits for the first save there is.
        if (Saves!.List(automatic: true).Count == 0) return LoadRequest.None;
        _loadRequested = false;
        _start.Log.Write(LogLevel.Information, "Loading last saved game");
        return LoadRequest.Newest;
    }

    /// <summary>
    /// The main menu's check of the data folders against <see cref="GameVersion.RequiredData"/>: the X-COM ruleset's version, then
    /// <c>dont-touch.me</c>'s in <c>common</c>, whose message replaces the first. Each is logged.
    /// </summary>
    internal static string? FindDataProblem(ModCatalog mods, VirtualFileCatalog files, GameLog log)
    {
        string? problem = null;
        // Options::getXcomRulesetInfo.
        if ((mods.Mods.GetValueOrDefault("xcom1") ?? mods.Mods.GetValueOrDefault("xcom2")) is { } rules
            && ModEngineIdentity.IsLower(rules.Metadata.Version.Text, GameVersion.RequiredData))
            Report("ERROR: The content of the 'standard' folder is too old!");
        try
        {
            using var input = files.GetRequired("dont-touch.me").OpenRead();
            var documents = YamlCompatibilityReader.Parse(input, "dont-touch.me").Documents;
            if (documents.Count != 0 && documents[0].Root is YamlMappingNode root && root.TryGet("version", out var node)
                && ModEngineIdentity.IsLower((node as YamlScalarNode)?.Value ?? "", GameVersion.RequiredData))
                Report("ERROR: The content of the 'common' folder is too old!");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or YamlFormatException)
        {
            Report("ERROR: The content of the 'common' folder is too old!!");
            log.Write(LogLevel.Error, error.Message);
        }
        return problem;

        void Report(string message)
        {
            problem = message;
            log.Write(LogLevel.Error, message);
        }
    }

    /// <summary>CrossPlatform::getDosPath: the executable's folder as DOS would show it on Windows, a constant elsewhere.</summary>
    internal static string DosPath(string? executable, bool windows)
    {
        if (!windows || string.IsNullOrEmpty(executable)) return @"C:\GAMES\OPENXCOM";
        var parts = executable.Split('\\');
        var path = parts[0] + "\\";
        for (var index = 1; index < parts.Length - 1; index++)
        {
            var name = parts[index];
            if (name == "..")
            {
                var end = path.Length < 2 ? -1 : path.LastIndexOf('\\', path.Length - 2);
                if (end >= 0) path = path[..end];
            }
            else
            {
                if (name.Length > 8) name = name[..6] + "~1";
                path += string.Concat(name.Select(char.ToUpperInvariant));
            }
            if (index + 1 < parts.Length - 1) path += "\\";
        }
        return path;
    }

    private void Open(bool restart)
    {
        var options = App.Options;
        _load?.Dispose();
        _load = new ContentLoad(this);
        App.Compositor.SetState(new StartState(App.Context, this, _load, new StartScreenText(
            DosPath(Environment.ProcessPath, OperatingSystem.IsWindows()), GameVersion.Title, _start.Log.Path ?? GameLog.FileName,
            restart, options.GetInt("oxceStartUpTextMode"), Mute, options.GetInt("preferredMusic") == MidiMusic)));
    }

    // What the player changed in the window since the load began (its size, Alt+Enter, Ctrl+G) stays over what the load saved.
    private UserOptions WithChanges(UserOptions options)
    {
        var before = _baseline.ToTextMap();
        foreach (var (id, text) in App.Options.ToTextMap())
            if (before[id] != text) options = options.With(id, text);
        return options;
    }

    private void Publish(GameContent content, SoundLibrary? sounds, MusicLibrary? music)
    {
        // A mod sets options of the game's lists only, so none that the port refuses (ModUserOptions).
        App.SetContent(content.Content.Presentation, WithChanges(content.Options), options => content.LoadLanguage(options, _start.Log.Diagnostics));
        Audio.SetContent(sounds, content.Content.Presentation.InterfaceSounds, music);
        Content = content with { Options = App.Options };
        // The load has warned of a master whose ID names no folder.
        Saves = new SaveCatalogue(
            UserFolderChoice.IsFolderName(content.MasterId) ? _start.UserFolder.MasterFolder(content.MasterId) : null,
            content.MasterId, _start.Log, () => App.Context.Language!);
        _start.Log.Write(LogLevel.Information, "OpenXcom started successfully!");
        // The reference plays it above the main menu.
        if (_loadedMaster != content.MasterId && App.Options.GetBool("playIntro")) _start.Log.Write(LogLevel.Information, IntroCode);
        _loadedMaster = content.MasterId;
        if (App.Options.GetBool("fpsCounter")) _start.Log.Write(LogLevel.Information, FpsCounterCode);
    }

    /// <summary>StartState::load on a thread of its own.</summary>
    private sealed class ContentLoad(GameApplication game) : IGameLoad, IProgress<InstallationLoadProgress>, IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private Task? _worker;
        private GameContent? _content;
        private SoundLibrary? _sounds;
        private MusicLibrary? _music;
        private bool _disposed;
        private volatile string _stage = "";
        private volatile string _failure = "";
        private volatile GameLoadPhase _phase;

        public GameLoadPhase Phase => _phase;

        public string Stage => _stage;

        public string Failure => _failure;

        public InstalledMods? Mods { get; private set; }

        public void Start() =>
            _worker ??= Task.Factory.StartNew(Load, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        public void Publish() => game.Publish(_content!, _sounds, _music);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _stop.Cancel();
            _worker?.Wait();
            _stop.Dispose();
        }

        public void Report(InstallationLoadProgress value) => _stage = value.Stage switch
        {
            InstallationLoadStage.Discovery or InstallationLoadStage.Planning => "Checking the active mods",
            InstallationLoadStage.CacheLookup => "Looking for the compiled rules",
            InstallationLoadStage.Parsing => "Reading the rules",
            InstallationLoadStage.Composition => "Combining the rules",
            InstallationLoadStage.TypeAndLink => "Linking the rules",
            InstallationLoadStage.ResourceResolution => "Finding the resources",
            InstallationLoadStage.ScriptCompilation => "Compiling the scripts",
            InstallationLoadStage.RuntimeRuleLinking => "Preparing the rules",
            _ => "Loading language",
        };

        private void Load()
        {
            var log = game._start.Log;
            var logged = false;
            try
            {
                log.Write(LogLevel.Information, "Loading data...");
                _stage = "Scanning mods";
                logged = true;
                Mods = game._start.RefreshMods(game._workingFolder, _stop.Token);
                logged = false;
                var request = Mods.CreateLoadRequest(GameVersion.Engine);
                var loaded = InstallationContentLoader.Load(request, progress: this, cancellationToken: _stop.Token);
                foreach (var diagnostic in loaded.Diagnostics) log.Diagnostics.Report(diagnostic);
                if (!loaded.IsSuccess) throw new InvalidDataException(Describe(loaded));
                log.Write(LogLevel.Information, "Data loaded successfully.");
                log.Write(LogLevel.Information, "Loading language...");
                var content = GameContent.Create(loaded, request, game._start.Options, log.Diagnostics, log,
                    game._languageWarnings ??= CampaignComposition.CreateLanguageWarnings(log.Diagnostics));
                RequireResources(content);
                _sounds = CampaignComposition.LoadSounds(content.Content.Presentation, content.Options, game.Mute, log.Diagnostics);
                _music = CampaignComposition.LoadMusic(content.Content.Presentation, content.Options, game._start.UserFolder.Folder, game.Mute, log.Diagnostics, game.SystemInstruments);
                // They stay loaded for the process, also over a restart.
                game._extensions ??= ManagedExtensionHost.LoadFromDirectory(Path.Combine(game._start.DataFolder!, "extensions"), log.Diagnostics, cancellationToken: _stop.Token);
                log.Write(LogLevel.Information, "Language loaded successfully.");
                _content = content;
                _phase = GameLoadPhase.Successful;
            }
#pragma warning disable CA1031 // StartState::load catches every exception and shows its message.
            catch (Exception error)
#pragma warning restore CA1031
            {
                _failure = error.Message;
                // RefreshMods logs the failures it reports itself.
                if (!_stop.IsCancellationRequested && !(logged && error is InvalidDataException)) log.Write(LogLevel.Error, error.Message);
                _phase = GameLoadPhase.Failed;
            }
        }

        // Mod::loadAll reads its resources before the main menu, so a missing one is the load's failure; here they are read on use.
        private static void RequireResources(GameContent content)
        {
            var presentation = content.Content.Presentation;
            presentation.GetFont("FONT_BIG");
            presentation.GetFont("FONT_SMALL");
            presentation.GetPalette("PAL_GEOSCAPE");
            presentation.GetPalette("BACKPALS.DAT");
            presentation.GetSurface(presentation.GetInterface("mainMenu").GetBackgroundImage(null));
            presentation.GetInterface("errorMessages");
            presentation.RequireGameResources();
        }

        // The failure of a build that ended (so it has measurements) names no cause: the first error of the rules does. The log has them all.
        private static string Describe(InstallationContentLoadResult loaded) =>
            loaded.Measurements is not null
            && loaded.Diagnostics.FirstOrDefault(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Error) is { } cause
                ? cause.Source is { } source ? $"{cause.Message} ({source.SourceName} at line {source.Start.Line})" : cause.Message
                : loaded.Failure!.Message;
    }
}

/// <summary>The launch of the game itself, without a developer command.</summary>
internal static class GameCommand
{
    // CrossPlatform::openExplorer. The path is an existing folder and ends in a separator, so no program is started from it.
    private static void ShowFolder(string path)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <summary>The game's window over the start screen until the player quits; the exit code.</summary>
    /// <param name="start">The start up to the first screen.</param>
    /// <param name="smoke">
    /// An unattended run of the full flow: it opens each page of the options, gives the window another width on the options' video page
    /// and answers the question after the OK with No, restarts from the mod list with its list as it was and measures the memory and
    /// whether the old content was released, opens a new campaign from the main menu by the mouse, places its base, saves it from the
    /// pause menu, changes a geoscape option over it, abandons it, loads its save from the main menu, then, when the master has a battle
    /// save, abandons again and loads one of them (the folder's first, not the load screen's order), whose battle has to be on the stack at its own base resolution, saves and loads it there, ends its turn, aborts the battle in the next and
    /// closes the debriefing and the windows after it, and ends one second after the last geoscape opened; a save of the command line is
    /// loaded alone. Its sounds go to SDL's dummy driver, so nobody hears them. It fails when a load, the campaign, its save, the restart's release or the sound device did, the battle had no music though the content has a file for it, or it took too long.
    /// </param>
    public static int Run(GameStart start, bool smoke = false)
    {
        ArgumentNullException.ThrowIfNull(start);
        GameApplication game;
        try
        {
            game = new GameApplication(start, SdlScreenHost.Ticks, openFolder: smoke ? null : ShowFolder,
                openAudio: options => CampaignComposition.OpenAudioDevice(options, start.Log, silent: smoke));
        }
        catch (NotSupportedException error)
        {
            start.Log.Write(LogLevel.Error, error.Message);
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        using var open = game;
        uint? since = null;
        bool menu = false, pages = false, sized = false, reverted = false, mods = false, modsAccepted = false, restarted = false, geoscape = false, load = false, loaded = false, failed = false;
        bool placed = false, saved = false, optionsChanged = false, battleLoad = false, battleLoaded = false, aborted = false, battleEnded = false, funds = false;
        var battleWindows = 0;
        bool? released = null;
        int width = 0, chosenWidth = 0;
        long memoryBefore = 0, memoryAfter = 0;
        WeakReference? oldContent = null;
        string? battleSave = null;
        int battleStep = 0, battleTurn = 0;
        var cuesBeforeBattle = 0L;
        BattlescapeState? savedBattle = null;
        string? failedAt = null;
        var hiddenMovement = false;
        var limit = new SmokeLimit(SdlScreenHost.Ticks());
        var host = new SdlScreenHost(game.App, new SdlWindowOptions(GameVersion.Title)
        {
            Icon = ReadIcon(start.DataFolder),
            MaximumRunTime = smoke ? SmokeLimit.Longest : null,
        })
        {
            WindowOpened = game.Open,
            ExitRequested = () => game.QuitRequested || smoke && SmokeDone(),
        };
        string sounds = "", battleSounds = "";
        var result = Play(start, game, () =>
        {
            var code = host.Run();
            sounds = CampaignComposition.DescribeSounds(game.Audio);
            failed |= smoke && game.Mute;
            return code;
        }, out var crashed);
        if (!smoke || crashed) return result;
        var run = host.LastRunDiagnostics;
        Console.WriteLine($"SDL video driver: {run?.VideoDriver}; presented frames: {run?.PresentedFrameCount}; master: {game.Content?.MasterId ?? "(none)"}; main menu reached: {menu}; display changed and brought back: {reverted}; mod list restart: {restarted}; new campaign reached: {geoscape}; saved: {saved}; options over it: {optionsChanged}; save loaded: {loaded}; battle save: {battleSave ?? "(none)"}, loaded: {battleLoaded}, played to turn {battleTurn + 1}, ended after {battleWindows} windows: {battleEnded}");
        if (battleSounds.Length != 0) Console.WriteLine($"In the battle: {battleSounds}");
        Console.WriteLine(sounds);
        if (released is { } free)
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Managed memory before the restart: {memoryBefore / 1048576.0:F1} MB; after it: {memoryAfter / 1048576.0:F1} MB; the old content released: {free}"));
        if (failed) Console.Error.WriteLine("The load, the options, the mod list's restart, the new campaign, its save, a load, the battle or the sound device failed; openxcom.log or a line above has the reason.");
        if (failed) Console.Error.WriteLine($"On top then: {failedAt}.");
        return SmokeResult(result, failed, geoscape, load, loaded && battleLoad == battleEnded);

        bool SmokeDone()
        {
            var done = SmokeStalled() || SmokeEnded();
            if (failed) failedAt ??= game.App.Compositor is { Initialized: true, Top: { } top } ? SmokeTop(top) : "nothing";
            return done;
        }

        bool SmokeStalled()
        {
            var battle = game.App.Compositor is { Initialized: true, Top: BattlescapeState shown } ? shown.Map : null;
            if (!limit.IsOver(SdlScreenHost.Ticks(), battle?.Model.EventRevision, battle?.Thinking)) return false;
            Console.Error.WriteLine($"The run was stopped: {SmokeLimit.Seconds} seconds without progress.");
            return failed = true;
        }

        bool SmokeEnded()
        {
            if (game.App.Compositor is not { Initialized: true, Top: { } top }) return false;
            if (top is StartState { Failed: true } or ErrorMessageState) return failed = true;
            // The list's OK restarts the game: a new start screen, which the main menu after it needs.
            if (top is StartState { StartText.Restart: true } && modsAccepted) restarted = true;
            if (top is StartState or GoToMainMenuState or LoadGameState or SaveGameState) return false;
            // A second in each screen, which its window needs to open.
            var now = SdlScreenHost.Ticks();
            since ??= now;
            if (unchecked(now - since.Value) < 1000) return false;
            since = null;
            switch (top)
            {
                case MainMenuState main:
                    menu = true;
                    if (!sized)
                    {
                        // Scales with a base resolution each, so that the battle's checks tell the two apart (both are 320x200 by default).
                        game.App.ChangeOptions(game.App.Options.With("geoscapeScale", "1").With("battlescapeScale", "2"), battle: false);
                        Click(main.Options);
                        return false;
                    }
                    if (!reverted && !HasWidth(width)) return failed = true;
                    reverted = true;
                    if (modsAccepted && !restarted) return failed = true;
                    if (!mods)
                    {
                        Click(main.Mods);
                        return false;
                    }
                    if (oldContent is not null && released is null)
                    {
                        // The first main menu after the restart: the content from before it is no longer held.
                        memoryAfter = GC.GetTotalMemory(forceFullCollection: true);
                        GC.WaitForPendingFinalizers();
                        released = !oldContent.IsAlive;
                        if (released == false) return failed = true;
                    }
                    Click(load ? main.Load : main.NewGame);
                    return false;
                case OptionsVideoState video when !pages:
                    Click(video.Audio);
                    return false;
                case OptionsAudioState audio:
                    Click(audio.Controls);
                    return false;
                case OptionsControlsState controls:
                    Click(controls.Geoscape);
                    return false;
                case OptionsGeoscapeState geoscapePage when geoscape:
                    // Over the campaign: an option it plays with, through the host.
                    funds = !game.App.Options.GetBool("showFundsOnGeoscape");
                    Click(geoscapePage.ShowFunds);
                    Click(geoscapePage.Ok);
                    optionsChanged = true;
                    return false;
                case OptionsGeoscapeState geoscapePage:
                    Click(geoscapePage.Battlescape);
                    return false;
                case OptionsBattlescapeState battlescapePage:
                    Click(battlescapePage.Advanced);
                    return false;
                case OptionsAdvancedState advanced:
                    Click(advanced.Folders);
                    return false;
                case OptionsFoldersState folders:
                    pages = true;
                    // Logged, as this run opens no file manager.
                    Click(folders.UserFolder);
                    Click(folders.Video);
                    return false;
                case OptionsVideoState video when !sized:
                    sized = true;
                    width = game.App.WindowMode.Width;
                    chosenWidth = width == 800 ? 640 : 800;
                    Click(video.DisplayWidth);
                    // Esc empties the edit, and Enter leaves it.
                    PressKey(27);
                    game.App.SendInput(GameInputEvent.TextEntry(0, 0, chosenWidth.ToString(CultureInfo.InvariantCulture)));
                    PressKey(ScreenApp.ReturnKey);
                    return false;
                case OptionsVideoState video:
                    Click(video.Ok);
                    return false;
                case OptionsConfirmState question:
                    if (!HasWidth(chosenWidth)) return failed = true;
                    Click(question.No);
                    return false;
                case ModListState list:
                    if (mods || list.Shown.Count == 0)
                    {
                        mods = true;
                        Click(list.Cancel);
                        return false;
                    }
                    // The first add-on switched and switched back: the list is as it was, and OK restarts as after a change.
                    ClickAt(list.List.X + 20, list.List.GetRowY(0) + 2);
                    ClickAt(list.List.X + 20, list.List.GetRowY(0) + 2);
                    mods = modsAccepted = true;
                    memoryBefore = GC.GetTotalMemory(forceFullCollection: true);
                    oldContent = new WeakReference(game.Content!.Content);
                    Click(list.Ok);
                    return false;
                case ModConfirmExtendedState question:
                    Click(question.No);
                    return false;
                case NewGameState choice:
                    Click(choice.Ok);
                    return false;
                case ListLoadState list:
                    {
                        // The row of the save this run made, then the battle save's.
                        var name = battleLoad ? game.Saves!.List(automatic: false).Single(save => save.FileName == battleSave).DisplayName : SmokeSave;
                        var row = Enumerable.Range(0, list.List.TextRowCount).FirstOrDefault(row => list.List.GetCellText(row, 0) == name, -1);
                        if (row < 0) return failed = true;
                        list.List.ScrollTo(row);
                        // The battle's music begins with the load.
                        cuesBeforeBattle = game.Audio.CuesLogged;
                        ClickAt(list.List.X + 50, list.List.GetRowY(row) + 2);
                        return false;
                    }
                case PauseState pause:
                    Click(!saved ? pause.Save : !optionsChanged ? pause.Options : pause.Abandon);
                    return false;
                case ListSaveState list:
                    // The new save's row, its name and the button.
                    ClickAt(list.List.X + 50, list.List.GetRowY(0) + 2);
                    PressKey('s');
                    game.App.SendInput(GameInputEvent.TextEntry(0, 0, SmokeSave));
                    Click(list.Save);
                    saved = true;
                    return false;
                case AbandonGameState abandon:
                    // The option changed over the campaign is the one it plays with; the main menu loads after the abandon.
                    if (game.Session!.Campaign.UserOptions!.GetBool("showFundsOnGeoscape") != funds) return failed = true;
                    load = true;
                    Click(abandon.Yes);
                    return false;
                case ConfirmLoadState confirm:
                    Click(confirm.Yes);
                    return false;
                case BattlescapeState battlescape when battleLoad && !battleLoaded:
                    // LoadGameState's battle: its own state above the geoscape's, with the battlescape's base resolution.
                    if (game.Session!.Campaign.Capture().Battle is null || game.App.Display.GeoscapeBase == game.App.Display.BattlescapeBase || !HasBase(game.App.Display.BattlescapeBase)) return failed = true;
                    battleLoaded = true;
                    Click(battlescape.NextUnitButton);
                    return false;
                case BattlescapeState battlescape when battleLoad && !aborted:
                    PlayBattle(battlescape);
                    return failed;
                case ActionMenuState when battleLoaded:
                    PressKey(27);
                    return false;
                case NextTurnState or InfoboxState or InfoboxOKState when battleLoaded && !aborted:
                    PressKey(ScreenApp.ReturnKey);
                    return false;
                case AbortMissionState abort when battleLoaded && !aborted:
                    aborted = true;
                    Click(abort.Ok);
                    return false;
                case var after when aborted && SmokeClosesAfterBattle(after):
                    // A few for each battle.
                    if (++battleWindows > 30) return failed = true;
                    PressKey(ScreenApp.ReturnKey);
                    return false;
                case LegacyLoopState:
                    {
                        // A campaign no click of this run opened is the command line's save.
                        if (!menu) return loaded = true;
                        var session = game.Session!;
                        if (battleLoad)
                        {
                            // The battle's end is over: its state is gone, and the geoscape is the player's, at its own base resolution again.
                            if (!aborted || session.Campaign.Capture().Battle is not null || !HasBase(game.App.Display.GeoscapeBase) || !session.Client.Idle) return failed = true;
                            return battleEnded = true;
                        }
                        if (load)
                        {
                            if (session.Campaign.Identity.Name != SmokeSave || session.Campaign.UserOptions!.GetBool("showFundsOnGeoscape") != funds) return failed = true;
                            loaded = true;
                            battleSave = game.Saves!.List(automatic: false).FirstOrDefault(save => save.Details.StartsWith(
                                game.App.Context.Language!.GetString("STR_BATTLESCAPE").Text + ":", StringComparison.Ordinal))?.FileName;
                            if (battleSave is null) return true;
                            battleLoad = true;
                        }
                        else if (!geoscape)
                        {
                            geoscape = true;
                            return false;
                        }
                        else if (!placed)
                        {
                            placed = true;
                            PlaceBase(session);
                            return false;
                        }
                        // The pause menu, by Esc.
                        PressKey(27);
                        return false;
                    }
                default:
                    return failed = true;
            }
        }

        // A turn on the battle's screen, with a save and its load in it.
        void PlayBattle(BattlescapeState battlescape)
        {
            hiddenMovement |= battlescape.Map.IsHidden;
            if (battlescape.IsPlaying) return;
            var model = battlescape.Map.Model;
            switch (battleStep++)
            {
                case 0:
                    Click(battlescape.RightHand.Picture);
                    break;
                case 1:
                    PressKey(unchecked((uint)game.App.Context.Keys["keyQuickSave"]));
                    break;
                case 2:
                    savedBattle = battlescape;
                    PressKey(unchecked((uint)game.App.Context.Keys["keyQuickLoad"]));
                    break;
                case 3:
                    // The load has opened the battle anew; an ironman campaign has no quick saves.
                    failed = ReferenceEquals(savedBattle, battlescape) != game.Ironman;
                    Click(battlescape.KneelButton);
                    break;
                case 4:
                    battleTurn = model.Turn;
                    Click(battlescape.EndTurnButton);
                    break;
                default:
                    // The other sides are done, with the hidden movement's message for what they did unseen, and it is the player's turn again.
                    if (model.Turn <= battleTurn || model.Side != BattleFaction.Player) break;
                    failed |= !hiddenMovement;
                    battleSounds = CampaignComposition.DescribeSounds(game.Audio, cuesBeforeBattle);
                    if (LacksBattleMusic())
                    {
                        failed = true;
                        Console.Error.WriteLine("The battle's music does not play, though the content has a file for it.");
                    }
                    Click(battlescape.AbortButton);
                    break;
            }
        }

        bool LacksBattleMusic() => game.Session!.Campaign.GetQuery<IBattleQuery>()?.QueryBattle(BattleViewer.LocalPlayer) is not { } battle ||
            CampaignComposition.LacksMusic(game.Audio, game.Content!.Content.Presentation, game.App.Options, battle.Music.Length == 0 ? "GMTACTIC" : battle.Music);

        // BuildNewBaseState: the globe centred on a site the rules give, clicked in its middle, and the base's name.
        void PlaceBase(GameSession session)
        {
            var site = session.Campaign.QueryBaseSites(true).First(static site => site.Longitude != 0 || site.Latitude != 0);
            var client = session.Client;
            client.View.Center(site.Longitude, site.Latitude);
            client.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, client.View.CenterX, client.View.CenterY, 1, 1));
            client.HandleInput(GameInputEvent.TextEntry(0, 0, SmokeSave));
            client.HandleInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, ScreenApp.ReturnKey, InputKeyModifiers.None));
        }

        bool HasBase((int Width, int Height) expected) => (game.App.Display.BaseWidth, game.App.Display.BaseHeight) == expected;

        // The options and the window itself, unless it is fullscreen.
        bool HasWidth(int expected) =>
            game.App.Options.GetInt("displayWidth") == expected && (game.App.WindowMode.Fullscreen || game.App.WindowSize!().Width == expected);

        void PressKey(uint key)
        {
            game.App.SendInput(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));
            game.App.SendInput(GameInputEvent.Key(GameInputEventKind.KeyReleased, 0, 0, 0, key, InputKeyModifiers.None));
        }

        void Click(Surface button) => ClickAt(button.X + button.Width / 2, button.Y + button.Height / 2);

        void ClickAt(int logicalX, int logicalY)
        {
            // The states over a 640x400 screen are doubled in its frame.
            var (offsetX, offsetY) = game.App.Compositor.LegacyOffset;
            if (game.App.Compositor.LegacyFrame) (logicalX, logicalY) = (2 * logicalX + offsetX, 2 * logicalY + offsetY);
            var fit = game.App.Placement;
            var x = (float)Math.Ceiling(logicalX * fit.ScaleX) + fit.CursorLeft;
            var y = (float)Math.Ceiling(logicalY * fit.ScaleY) + fit.CursorTop;
            game.App.SendInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, 1, 1));
            game.App.SendInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerReleased, 0, 0, x, y, 1, 1));
        }
    }

    /// <summary>
    /// How long an unattended run may take: so many seconds in all for the menus and the campaign, and again from each thing that a battle shows or that its host has got on with. A big mod's turn takes minutes, but
    /// each of its units seconds. Windows that only take turns with each other are no progress.
    /// </summary>
    internal sealed class SmokeLimit(uint start)
    {
        public const int Seconds = 200;

        /// <summary>The end of a run whose battle never ends.</summary>
        public static readonly TimeSpan Longest = TimeSpan.FromMinutes(30);

        private uint _since = start;
        private long? _events;
        private BattleAiProgress? _thinking;

        /// <param name="now">The application's milliseconds, which may wrap.</param>
        /// <param name="events">What the battle on the screen has shown, null without one.</param>
        /// <param name="thinking">How far its host is with another side's turn.</param>
        public bool IsOver(uint now, long? events, BattleAiProgress? thinking)
        {
            if (events is not null && (events, thinking) != (_events, _thinking)) (_since, _events, _thinking) = (now, events, thinking);
            return unchecked(now - _since) >= Seconds * 1000;
        }
    }

    /// <summary>What an unattended run closes by Enter after a battle: the infoboxes, the debriefing, the windows after it and what still is a 640x400 client.</summary>
    internal static bool SmokeClosesAfterBattle(ScreenState top) => top is InfoboxState or InfoboxOKState or DebriefingWindowState or LegacyLoopState { Client: not GeoscapeClient };

    /// <summary>What an unattended run that failed had on top: the state's type, the client of a 640x400 one, and the text of a message.</summary>
    internal static string SmokeTop(ScreenState top) => top switch
    {
        LegacyLoopState { Client: var client } => $"{nameof(LegacyLoopState)} with {client.GetType().Name}",
        ErrorMessageState error => $"{nameof(ErrorMessageState)} \"{error.Message.Content}\"",
        InfoboxState box => $"{nameof(InfoboxState)} \"{box.Text.Content}\"",
        _ => top.GetType().Name,
    };

    // The name of the unattended run's save and base.
    private const string SmokeSave = "smoke";

    /// <summary>Whether an unattended run was given a user folder: it changes and saves options, which must not be the player's own.</summary>
    internal static bool HasSmokeFolder(IReadOnlyList<string> arguments, string? userFolderArgument, TextWriter error)
    {
        using var log = new GameLog();
        if (!string.IsNullOrEmpty(userFolderArgument) || GameCommandLine.Parse(arguments, log).UserFolder.Length != 0) return true;
        error.WriteLine("An unattended run saves options, so it needs a user folder of its own: --user-folder=<path>.");
        return false;
    }

    /// <summary>An unattended run's exit code: 1 when something failed, and when the time ran out before the campaign or, once its load was asked for, the save was there.</summary>
    internal static int SmokeResult(int result, bool failed, bool geoscape, bool load, bool loaded) =>
        result == 0 && (failed || !loaded && (load || !geoscape)) ? 1 : result;

    /// <summary>
    /// The end of Game::run: the options saved by <see cref="Close"/> after the frame loop ends; after an exception the loop let
    /// through, a crash report and no save.
    /// </summary>
    internal static int Play(GameStart start, GameApplication game, Func<int> run, out bool crashed)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(run);
        int result;
        try
        {
            result = run();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            crashed = true;
            return CampaignSdlCommand.ReportCrash(start.Log, start.UserFolder, error);
        }

        crashed = false;
        game.Close();
        return result;
    }

    // The content is not loaded yet, so the icon is the data folder's own; the reference's is the executable's on Windows (ADR 0054).
    internal static ReadOnlyMemory<byte> ReadIcon(string? dataFolder)
    {
        try
        {
            return dataFolder is null ? default : File.ReadAllBytes(Path.Combine(dataFolder, "common", "openxcom.png"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }
}
