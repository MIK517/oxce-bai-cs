using System.Security.Cryptography;
using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Extensions;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Savegames.Oxce;

/// <summary>What a campaign opened from the menus is given for saving.</summary>
/// <param name="Saves">The saves of the active master.</param>
/// <param name="Open">A key of the geoscape or of the battle, which is null on the geoscape.</param>
/// <param name="Requested">A save the campaign asks for; true over a battle.</param>
/// <param name="NameCampaign">Asks for the first save of a new ironman campaign, which names it.</param>
internal sealed record SessionMenus(
    SaveCatalogue Saves, Action<CampaignMenu, BattleMenuState?> Open, Action<CampaignSaveRequested, bool> Requested, Action NameCampaign);

/// <summary>
/// The open campaign (the reference's <c>Game::_save</c>): the campaign, the host session with the local player's handle, the
/// extensions attached to it, its saves and the geoscape's client. The application opens one over the loaded
/// <see cref="GameContent"/>, shows it as one state of its stack, pumps it at every fixed step and closes it; a quick load
/// replaces the campaign inside it.
/// </summary>
internal sealed class GameSession : IDisposable
{
    /// <summary>The refusal of a save of a campaign that has ended.</summary>
    public const string EndedCode = "campaign.save-ended-unsupported (Phase 8 branch 10, StatisticsState)";

    private GameContent _content;
    private readonly ManagedExtensionHost _extensions;
    private readonly GameLog _log;
    private readonly SaveSlot? _save;
    private readonly SessionMenus? _menus;
    private CampaignExtensionSession? _extensionSession;
    private SessionHandle? _handle;
    private OxceSaveDocument? _source;
    private ScreenApp? _app;
    private LegacyLoopState? _state;
    private string? _ironmanFile;
    private bool _closed;

    private GameSession(GameContent content, ManagedExtensionHost extensions, GameLog log, SaveSlot? save, SessionMenus? menus)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(log);
        (_content, _extensions, _log, _save, _menus) = (content, extensions, log, save, menus);
    }

    public CampaignState Campaign { get; private set; } = null!;

    public CampaignSession Host { get; private set; } = null!;

    public GeoscapeClient Client { get; private set; } = null!;

    /// <summary>A new campaign of the content with the user options, as the reference's new game takes them.</summary>
    /// <param name="content">The loaded game.</param>
    /// <param name="name">The campaign's name; empty until its first save gives it one, as in the reference.</param>
    /// <param name="seed">The seed of its random source.</param>
    /// <param name="difficulty">NewGameState's choice.</param>
    /// <param name="ironman">A campaign with one save only.</param>
    public static CampaignState CreateCampaign(GameContent content, string name, ulong seed, CampaignDifficulty difficulty = CampaignDifficulty.Beginner, bool ironman = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        var campaign = CampaignFactory.Create(
            content.Content,
            new NewCampaignRequest(new CampaignId(Guid.NewGuid()), name, content.MasterId, content.ActiveMods, difficulty, Ironman: ironman)
            { Options = CampaignOptions.FromUserOptions(content.Options) },
            new SplitMix64RandomSource(seed),
            SystemCampaignClock.Instance,
            content.ScriptTags);
        campaign.BattleTerrainFiles = content.BattleFiles;
        campaign.UserOptions = content.Options;
        return campaign;
    }

    /// <summary>A seed for the campaign's random source.</summary>
    public static ulong RandomSeed() => BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong)));

    /// <summary><c>SavedGame::load</c> over the content, with its warnings printed and logged; no session changes.</summary>
    /// <param name="content">The loaded game, whose options the campaign plays with.</param>
    /// <param name="log">Told of the save's warnings.</param>
    /// <param name="seed">The random source's, for a save without its state and for <c>newSeedOnLoad</c>.</param>
    /// <param name="anyMods">Loads a save whose mods are not all active; the campaign has the active ones from then on.</param>
    /// <param name="load">Reads the file.</param>
    public static LoadedOxceCampaign Read(GameContent content, GameLog log, ulong seed, bool anyMods, Func<IStatefulRandomSource, OxceSaveLoadOptions, LoadedOxceCampaign> load)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(load);
        var diagnostics = new DiagnosticCollector();
        var loaded = load(new SplitMix64RandomSource(seed), new(content.MasterId, content.ActiveMods.ToHashSet(StringComparer.Ordinal), Diagnostics: diagnostics)
        {
            BattleTerrainFiles = content.BattleFiles,
            UserOptions = content.Options,
            ScriptTags = content.ScriptTags,
            CampaignMods = anyMods ? content.ActiveMods : null,
        });
        CampaignSdlCommand.PrintWarnings(diagnostics, log);
        return loaded;
    }

    /// <summary>Opens a campaign: a new one, or one that was read.</summary>
    /// <param name="save">A developer command's file, with the autosaves beside it; null without one.</param>
    /// <param name="menus">The application's menus and saves; null for a developer command, whose options key ends the geoscape's state.</param>
    /// <param name="source">The document of a loaded campaign, whose view the globe takes and whose unknown values its saves keep; null for a new one.</param>
    /// <param name="file">The file a campaign of the menus was read from, which an ironman campaign keeps; null for a new one and for a file outside the master's folder.</param>
    public static GameSession Open(GameContent content, ManagedExtensionHost extensions, GameLog log, CampaignState campaign, SaveSlot? save, SessionMenus? menus = null, OxceSaveDocument? source = null, string? file = null)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var session = new GameSession(content, extensions, log, save, menus) { _ironmanFile = file };
        return session.Start(() => source is null ? session.Attach(campaign, null) with { GlobeView = StartView(campaign) } : session.AttachLoaded(campaign, source));
    }

    /// <summary>
    /// NewGameState::btnOkClick: the globe of a new campaign whose first base has its site already is centred 35 degrees below it,
    /// so the player sees the base behind the window that asks for its name.
    /// </summary>
    private static GlobeViewState? StartView(CampaignState campaign) =>
        campaign.MonthsPassed == -1 && campaign.QueryOverview().Bases is [.., { IsLocated: true } first]
            ? new GlobeViewState(first.Longitude, first.Latitude + 0.61, 0)
            : null;

    /// <summary>Opens the campaign of the file, which every save then replaces.</summary>
    public static GameSession Load(GameContent content, ManagedExtensionHost extensions, GameLog log, SaveSlot save)
    {
        ArgumentNullException.ThrowIfNull(save);
        var session = new GameSession(content, extensions, log, save, menus: null);
        return session.Start(session.LoadNow);
    }

    /// <summary>
    /// Game::setState with the geoscape: the campaign's client becomes the application's only state and the application pumps the session.
    /// The screens of a battle that runs already are pushed over it at the battlescape's base resolution, as <c>LoadGameState</c> does.
    /// </summary>
    /// <param name="wrap">What stands between the application and the client, for an unattended run.</param>
    public void Show(ScreenApp app, Func<IIndexedLoopClient, IIndexedLoopClient>? wrap = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ObjectDisposedException.ThrowIf(_closed, this);
        _app = app;
        _seenOptions ??= app.Options;
        // LoadGameState takes the geoscape's base and calls resetDisplay(false); a new game keeps the base GoToMainMenuState::init and
        // MainMenuState set by updateScale with the geoscape's scale. The base is the same.
        app.Display.UpdateBattlescapeScale(change: false);
        app.Display.UpdateGeoscapeScale(change: true);
        app.Display.ResetDisplay();
        _state = new LegacyLoopState(app.Context, wrap?.Invoke(Client) ?? Client)
        {
            // GeoscapeState::resize, which returns at once while there is a battle.
            ResizedBase = display => HasBattle ? null : display.ResizedGeoscapeBase,
        };
        app.Compositor.SetState(_state);
        app.HostStep = Step;
        Client.ShowOn(app.Context);
    }

    /// <summary>
    /// The sprites of <c>SavedBattleGame::loadMapResources</c>: those of every data set of a loaded battle, so that a terrain whose files are missing or broken fails
    /// the load and not the first frame that draws it.
    /// </summary>
    public void LoadBattleTerrains()
    {
        if (Campaign.GetQuery<IBattleViewQuery>()?.QueryDarkTerrain(BattleViewer.LocalPlayer) is not { } terrain) return;
        foreach (var dataSet in terrain.DataSets) _content.BattleSprites.Terrain(dataSet);
    }

    // Only the AI's turn of a battle keeps the session busy, and nothing may read the campaign then (ADR 0043).
    private bool HasBattle => Host.Busy || Campaign.GetQuery<IBattleQuery>()?.QueryBattleRevision() is not null;

    /// <summary>
    /// <c>OptionsBaseState::restart</c>: the menus over the geoscape or the battle are gone. The reference makes <c>GeoscapeState</c> and
    /// <c>BattlescapeState</c> anew, whose state is the campaign's; the port's clients hold the options in force already
    /// (<see cref="UseContent"/>) and what the player selected and has not seen yet, so they stay. Without a battle on the stack the geoscape
    /// is shown again (<see cref="Show"/>), at its own base resolution.
    /// </summary>
    public void Reopen()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        var app = _app ?? throw new InvalidOperationException("The campaign is not shown.");
        if (!app.Compositor.States.Any(state => state != _state && state is LegacyLoopState or BattlescapeState))
        {
            Show(app);
            return;
        }
        while (app.Compositor.Top is not (LegacyLoopState or BattlescapeState))
            app.Compositor.Pop();
        if (app.Compositor.Top is BattlescapeState battlescape) battlescape.Remake();
    }

    /// <summary>
    /// One fixed step of the application's loop: the host session's clock, dogfights and finished runs. A state above the
    /// geoscape, whose client does not tick then, is reported as its cover first, so time stands still behind a menu.
    /// </summary>
    private void Step(TimeSpan interval)
    {
        // GeoscapeState::init: before anything else happens, and again until the campaign has a name.
        if (_menus is not null && !_state!.Covered && Campaign.Identity is { Ironman: true, Name.Length: 0 } && Client.Idle) _menus.NameCampaign();
        if (_state!.Covered) Client.Cover();
        FollowAutoCombat();
        Host.HostLoopRunning = true;
        Host.Pump(interval);
    }

    /// <summary>The application's options as the session last saw them.</summary>
    private Oxce.Core.Options.UserOptions? _seenOptions;

    /// <summary>
    /// The option <c>autoCombat</c>, one variable in the reference, is written by the battle's key and by the battle itself (ADR 0056): the campaign's next battle starts with it as it is then, and so does a quick
    /// load. The battle that runs has its players' own switches. While a command runs this waits for it.
    /// </summary>
    private void FollowAutoCombat()
    {
        if (_app is not { Options: var now } || ReferenceEquals(now, _seenOptions) || Host.Busy) return;
        const string option = "autoCombat";
        var changed = _seenOptions is not null && _seenOptions.GetBool(option) != now.GetBool(option);
        _seenOptions = now;
        var options = Campaign.UserOptions ?? _content.Options;
        if (!changed || options.GetBool(option) == now.GetBool(option)) return;
        options = options.With(option, now.GetBool(option) ? "true" : "false");
        _content = _content with { Options = options };
        Campaign.SetOptions(options);
        Host.NoteHostChange();
    }

    /// <summary>
    /// The exit: an AI turn still on its worker finishes first (ADR 0043), a battle whose outcome is recorded is debriefed, the
    /// campaign is saved when it has a file, and the session is closed. The line to report, or null.
    /// </summary>
    public string? SaveAndClose()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        try
        {
            // The exit with a battle whose outcome is recorded: the debriefing runs before the save (a refusal writes none). Nothing to finish is no refusal.
            return HostSaveGuard.Close(Host, _save is null ? null : () => Save(_save.FileName), () => HostSaveGuard.FinishPendingBattle(Campaign));
        }
        finally
        {
            Dispose();
        }
    }

    /// <summary>Closes the session without a save. Its state stays on the stack, which the application empties or replaces.</summary>
    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        // A battle left for the main menu or for another save goes without its end.
        _content.BattleSprites.ReleaseTerrains();
        if (_app is not null)
        {
            _app.HostStep = null;
            _app.Context.ResetPalettes();
        }
        // The worker holds the extension session's lock: wait for it before disposing.
        Host?.WaitForRun();
        _handle?.Dispose();
        _extensionSession?.Dispose();
    }

    private GameSession Start(Func<CampaignUiSession> open)
    {
        try
        {
            var setup = CampaignComposition.CreateSetup(open(), _content) with { Menu = _menus?.Open, SaveRequested = _menus?.Requested };
            Client = new GeoscapeClient(_save is null ? setup : setup with
            {
                Save = () => Save(_save.FileName),
                // MonthlyReportState's SaveGameState: the ironman save replaces the campaign's save; the autosave writes
                // _autogeo_.asav beside it.
                SaveRequested = (request, _) =>
                {
                    // The battle's turn picks its autosave's slot.
                    if (FileFor(request, 0) is not null) Save(snapshot => FileFor(request, snapshot.Battle?.Turn ?? 0)!);
                },
                // Refused while the AI's turn runs (ADR 0043), as the save is.
                Load = () => HostSaveGuard.Load(Host, LoadNow),
            });
            return this;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private string? FileFor(CampaignSaveRequested request, int turn) => OxceSaveFiles.ForRequest(
        request, Campaign.Identity.Ironman, Campaign.Options.Autosave, _save!.FileName, Campaign.UserOptions ?? _content.Options, turn);

    /// <summary>
    /// The host's set-options action (ADR 0054): the campaign and its running battle take the new options between commands
    /// (<see cref="CampaignState.SetOptions"/>), and the session's revision moves once, so every attached client refreshes from its
    /// queries. While a command runs it is refused at once, with nothing changed: the campaign would make the frame wait for the rest of it. The caller writes <c>options.cfg</c> only after a null.
    /// </summary>
    /// <param name="options">The user options with the mods' recommended and fixed options applied.</param>
    public CampaignReason? SetOptions(Oxce.Core.Options.UserOptions options)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        if (Host.Busy) return SessionReasons.Running();
        Campaign.SetOptions(options);
        Host.NoteHostChange();
        return null;
    }

    /// <summary>
    /// After <see cref="SetOptions"/>: the content with the new options and language is the session's, which a quick load reads, and its clients take
    /// them (<see cref="CampaignComposition.UseOptions"/>).
    /// </summary>
    public void UseContent(GameContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        ObjectDisposedException.ThrowIf(_closed, this);
        _content = content;
        CampaignComposition.UseOptions(Client, content);
    }

    /// <summary>
    /// <c>SaveGameState::think</c>: names the campaign as the save's kind does and writes it in the master's folder. The name stays
    /// when the file cannot be written.
    /// </summary>
    /// <param name="request">What to save.</param>
    /// <param name="instantName">What an instant save calls the campaign.</param>
    /// <exception cref="InvalidOperationException">The campaign cannot be saved now; nothing has changed.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    /// <exception cref="FormatException">The campaign is too large to be read again; the file before stays.</exception>
    public void Save(SaveRequest request, string instantName)
    {
        ArgumentNullException.ThrowIfNull(request);
        var saves = (_menus ?? throw new InvalidOperationException("A developer command's campaign has its own file.")).Saves;
        var options = Campaign.UserOptions ?? _content.Options;
        Write(saves, snapshot =>
        {
            // The reference leaves an ended campaign for its statistics, so only an ironman campaign's own file holds its end. Until
            // then a save here would replace a good one by a campaign that cannot be loaded.
            if (snapshot is { Ending: not 0, Identity.Ironman: false }) throw new InvalidOperationException($"The campaign was not saved: {EndedCode}");
            var file = request.Kind switch
            {
                SaveKind.Named => saves.TakeFile(request.Name, request.Replaced),
                SaveKind.Quick => saves.QuickSave,
                SaveKind.Instant => saves.InstantFile(),
                SaveKind.AutoGeoscape => OxceSaveFiles.ForGeoscape(options, request.Day),
                SaveKind.AutoBattlescape => OxceSaveFiles.ForBattle(options, snapshot.Battle?.Turn ?? 0),
                _ => _ironmanFile ?? saves.TakeFile(snapshot.Identity.Name, replaced: null),
            };
            if (snapshot.Identity.Ironman) _ironmanFile = file;
            return (file, request.Kind switch
            {
                SaveKind.Named => request.Name,
                SaveKind.Instant => instantName,
                SaveKind.Ironman or SaveKind.IronmanEnd => null,
                // Automatic saves have their files' names.
                _ => file,
            });
        });
    }

    private void Save(string file) => Save(_ => file);

    private void Save(Func<CampaignSnapshot, string> file) => Write(_save!.Saves, snapshot => (file(snapshot), null));

    // Refused while the AI's turn runs (ADR 0043). The target is the file and the campaign's new name, if it gets one.
    private void Write(SaveCatalogue saves, Func<CampaignSnapshot, (string File, string? Name)> target) => HostSaveGuard.Save(Host, () =>
    {
        // D2: a pending acknowledgement with gameplay effects cannot be saved; the player is told why.
        if (Campaign.CaptureForSave(out var refusal) is not { } snapshot)
            throw new InvalidOperationException($"The campaign was not saved: {refusal}");
        // SavedGame keeps where the globe looked.
        var view = Client.CurrentView;
        var options = new OxceSaveWriteOptions { GlobeView = new(view.Longitude, view.Latitude, view.Zoom) };
        var (file, name) = target(snapshot);
        if (name is not null)
        {
            Campaign.Rename(name);
            Host.NoteHostChange();
            snapshot = snapshot with { Identity = snapshot.Identity with { Name = name } };
        }

        saves.Write(file, snapshot, _source, options);
        Client.BattleContext?.Saved();
    });

    private CampaignUiSession LoadNow()
    {
        var restored = Read(_content, _log, RandomSeed(), anyMods: false,
            (random, options) => _save!.Saves.Load(_save.FileName, _content.Content, random, options));
        return AttachLoaded(restored.Campaign, restored.Source);
    }

    private CampaignUiSession AttachLoaded(CampaignState campaign, OxceSaveDocument source)
    {
        var view = source.GlobeView;
        return Attach(campaign, source) with { GlobeView = new GlobeViewState(view.Longitude, view.Latitude, view.Zoom) };
    }

    // The local player's handle: every command and query of the clients goes through the host session.
    private CampaignUiSession Attach(CampaignState campaign, OxceSaveDocument? source)
    {
        // Attached before the swap, so a failure leaves the running campaign and its session intact.
        var attached = _extensions.AttachCampaign(campaign, campaign);
        _extensionSession?.Dispose();
        _extensionSession = attached;
        (Campaign, _source) = (campaign, source);
        _handle?.Dispose();
        // The AI's turn runs on a worker thread, so the window keeps drawing (ADR 0043).
        var host = new CampaignSession(attached, attached) { Scheduler = new ThreadSessionScheduler() };
        var local = CampaignComposition.AttachLocal(host, campaign);
        // The window's frame loop is the only thread that pumps the session and submits commands (audit UI7).
        host.BindFrameThread();
        (_handle, Host) = (local.Handle, host);
        return local.Ui;
    }
}
