using Microsoft.Extensions.Logging;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Formats.Yaml;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Files;
using Oxce.Mods.Loading;
using Oxce.Platform.Sdl;

/// <summary>
/// The running game (ADR 0054): one application stack for the whole process, opened with the start screen over no content, its
/// content loaded on a worker and made the application's on the loop's thread, and the services the menu screens ask for.
/// </summary>
internal sealed class GameApplication : IGameApplication, IDisposable
{
    public const string IntroCode = "menu.intro-unsupported (Phase 8 branch 11, CutsceneState)";

    /// <summary><c>MUSIC_MIDI</c> (<c>Options.h</c>).</summary>
    private const int MidiMusic = 8;

    private readonly GameStart _start;
    private readonly string? _workingFolder;
    private UserOptions _baseline;
    private ContentLoad? _load;
    private string _loadedMaster = "";
    private bool _loadRequested;

    /// <param name="start">The start up to the first screen.</param>
    /// <param name="ticks">SDL_GetTicks: milliseconds since start.</param>
    /// <param name="workingFolder">The last place for the game's own files; null for the process's working directory.</param>
    /// <exception cref="NotSupportedException">The options ask for what is not ported.</exception>
    public GameApplication(GameStart start, Func<uint> ticks, string? workingFolder = null)
    {
        _start = start ?? throw new ArgumentNullException(nameof(start));
        _workingFolder = workingFolder;
        _loadRequested = start.Arguments.LoadLastSave;
        App = new ScreenApp(start.Options.Load(), ticks, start.Log.Diagnostics);
        _baseline = App.Options;
    }

    public ScreenApp App { get; }

    /// <summary>The loaded game; null before the first load is done and while a restart loads.</summary>
    public GameContent? Content { get; private set; }

    /// <summary>Game::quit, which the host reads at the start of each cycle.</summary>
    public bool QuitRequested { get; private set; }

    /// <summary>Opens the start screen, once the window has its size.</summary>
    public void Open() => Open(restart: false);

    /// <summary>The end of Game::run: a load still running is stopped first, then the options are saved. It is not for a crash.</summary>
    public void Close()
    {
        Dispose();
        GameContent.SaveOptions(Content is null ? WithChanges(_start.Options.Load()) : App.Options, _start.Options, _start.Log);
    }

    /// <summary>Stops a load that still runs and waits for it, also after a crash.</summary>
    public void Dispose() => _load?.Dispose();

    public void Quit() => QuitRequested = true;

    public void Restart()
    {
        GameContent.SaveOptions(App.Options, _start.Options, _start.Log);
        _baseline = App.Options;
        Content = null;
        App.DropContent();
        Open(restart: true);
    }

    public MainMenuView OpenMainMenu()
    {
        var content = Content ?? throw new InvalidOperationException("The main menu needs the loaded content.");
        var problem = FindDataProblem(_load!.Mods!.Catalog, content.Files!, _start.Log);
        return new MainMenuView(content.VersionDisplay, GameVersion.Title, problem);
    }

    /// <summary><c>MainMenuState::init</c>: <c>-load</c>'s file, else <c>-continue</c> when the master has a save (the catalogue that reads them is S6's).</summary>
    public bool TakeLoadRequest()
    {
        if (!_loadRequested) return false;
        _loadRequested = false;
        if (_start.Arguments.LoadThisSave.Length != 0)
        {
            _start.Log.Write(LogLevel.Information, "Loading saved game passed as parameter");
            return true;
        }
        var folder = Path.Combine(_start.UserFolder.Folder, Content!.MasterId);
        if (!Directory.Exists(folder) || !Directory.EnumerateFiles(folder).Any(static file =>
                Path.GetExtension(file).Equals(".sav", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(file).Equals(".asav", StringComparison.OrdinalIgnoreCase)))
            return false;
        _start.Log.Write(LogLevel.Information, "Loading last saved game");
        return true;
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
        // Options::mute is set when no sound device opens, which is the audio branch's.
        App.Compositor.SetState(new StartState(App.Context, this, _load, new StartScreenText(
            DosPath(Environment.ProcessPath, OperatingSystem.IsWindows()), GameVersion.Title, _start.Log.Path ?? GameLog.FileName,
            restart, options.GetInt("oxceStartUpTextMode"), Mute: false, options.GetInt("preferredMusic") == MidiMusic)));
    }

    // What the player changed in the window since the load began (its size, Alt+Enter, Ctrl+G) stays over what the load saved.
    private UserOptions WithChanges(UserOptions options)
    {
        var before = _baseline.ToTextMap();
        foreach (var (id, text) in App.Options.ToTextMap())
            if (before[id] != text) options = options.With(id, text);
        return options;
    }

    private void Publish(GameContent content)
    {
        // A mod sets options of the game's lists only, so none that the port refuses (ModUserOptions).
        App.SetContent(content.Content.Presentation, WithChanges(content.Options), options => content.LoadLanguage(options, _start.Log.Diagnostics));
        Content = content with { Options = App.Options };
        _start.Log.Write(LogLevel.Information, "OpenXcom started successfully!");
        // The reference plays it above the main menu.
        if (_loadedMaster != content.MasterId && App.Options.GetBool("playIntro")) _start.Log.Write(LogLevel.Information, IntroCode);
        _loadedMaster = content.MasterId;
    }

    /// <summary>StartState::load on a thread of its own.</summary>
    private sealed class ContentLoad(GameApplication game) : IGameLoad, IProgress<InstallationLoadProgress>, IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private Task? _worker;
        private GameContent? _content;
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

        public void Publish() => game.Publish(_content!);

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
                var content = GameContent.Create(loaded, request, game._start.Options, log.Diagnostics, log);
                RequireMenuResources(content);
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
        private static void RequireMenuResources(GameContent content)
        {
            var presentation = content.Content.Presentation;
            presentation.GetFont("FONT_BIG");
            presentation.GetFont("FONT_SMALL");
            presentation.GetPalette("PAL_GEOSCAPE");
            presentation.GetPalette("BACKPALS.DAT");
            presentation.GetSurface(presentation.GetInterface("mainMenu").GetBackgroundImage(null));
            presentation.GetInterface("errorMessages");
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
    /// <summary>The game's window over the start screen until the player quits; the exit code.</summary>
    /// <param name="start">The start up to the first screen.</param>
    /// <param name="smoke">An unattended run: it ends one second after the main menu opened, and fails when the load did or it took too long.</param>
    public static int Run(GameStart start, bool smoke = false)
    {
        ArgumentNullException.ThrowIfNull(start);
        GameApplication game;
        try
        {
            game = new GameApplication(start, SdlScreenHost.Ticks);
        }
        catch (NotSupportedException error)
        {
            start.Log.Write(LogLevel.Error, error.Message);
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        using var open = game;
        uint? opened = null;
        bool reached = false, failed = false;
        var host = new SdlScreenHost(game.App, new SdlWindowOptions(GameVersion.Title)
        {
            Icon = ReadIcon(start.DataFolder),
            MaximumRunTime = smoke ? TimeSpan.FromSeconds(150) : null,
        })
        {
            WindowOpened = game.Open,
            ExitRequested = () => game.QuitRequested || smoke && SmokeEnded(),
        };
        int result;
        try
        {
            result = host.Run();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return CampaignSdlCommand.ReportCrash(start.Log, start.UserFolder, error);
        }

        game.Close();
        if (!smoke) return result;
        var run = host.LastRunDiagnostics;
        Console.WriteLine($"SDL video driver: {run?.VideoDriver}; presented frames: {run?.PresentedFrameCount}; master: {game.Content?.MasterId ?? "(none)"}; main menu reached: {reached}");
        if (failed) Console.Error.WriteLine("The load failed; openxcom.log has the reason.");
        return result == 0 && !reached ? 1 : result;

        bool SmokeEnded()
        {
            if (game.App.Compositor is not { Initialized: true, Top: { } top }) return false;
            failed = top is StartState { Failed: true };
            if (top is not StartState and not GoToMainMenuState) opened ??= SdlScreenHost.Ticks();
            reached = opened is { } since && unchecked(SdlScreenHost.Ticks() - since) >= 1000;
            return failed || reached;
        }
    }

    // The content is not loaded yet, so the icon is the data folder's own; the reference's is the executable's on Windows (ADR 0054).
    private static ReadOnlyMemory<byte> ReadIcon(string? dataFolder)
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
