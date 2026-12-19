using System.Security.Cryptography;
using Oxce.Core.Diagnostics;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Extensions;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Savegames.Oxce;

/// <summary>
/// The open campaign (the reference's <c>Game::_save</c>): the campaign, the host session with the local player's handle, the
/// extensions attached to it, its save file and the geoscape's client. The application opens one over the loaded
/// <see cref="GameContent"/>, shows it as one state of its stack, pumps it at every fixed step and closes it; a quick load
/// replaces the campaign inside it.
/// </summary>
internal sealed class GameSession : IDisposable
{
    private readonly GameContent _content;
    private readonly ManagedExtensionHost _extensions;
    private readonly GameLog _log;
    private readonly SaveSlot? _save;
    private readonly Action? _leave;
    private CampaignExtensionSession? _extensionSession;
    private SessionHandle? _handle;
    private OxceSaveDocument? _source;
    private ScreenApp? _app;
    private LegacyLoopState? _state;
    private bool _closed;

    private GameSession(GameContent content, ManagedExtensionHost extensions, GameLog log, SaveSlot? save, Action? leave)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(log);
        (_content, _extensions, _log, _save, _leave) = (content, extensions, log, save, leave);
    }

    public CampaignState Campaign { get; private set; } = null!;

    public CampaignSession Host { get; private set; } = null!;

    public GeoscapeClient Client { get; private set; } = null!;

    /// <summary>A new campaign of the content with the user options, as the reference's new game takes them.</summary>
    /// <param name="content">The loaded game.</param>
    /// <param name="name">The campaign's name; empty until its first save gives it one, as in the reference.</param>
    /// <param name="seed">The seed of its random source.</param>
    /// <param name="difficulty">NewGameState's choice.</param>
    public static CampaignState CreateCampaign(GameContent content, string name, ulong seed, CampaignDifficulty difficulty = CampaignDifficulty.Beginner)
    {
        ArgumentNullException.ThrowIfNull(content);
        var campaign = CampaignFactory.Create(
            content.Content,
            new NewCampaignRequest(new CampaignId(Guid.NewGuid()), name, content.MasterId, content.ActiveMods, difficulty)
            { Options = CampaignOptions.FromUserOptions(content.Options) },
            new SplitMix64RandomSource(seed),
            SystemCampaignClock.Instance);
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
            CampaignMods = anyMods ? content.ActiveMods : null,
        });
        CampaignSdlCommand.PrintWarnings(diagnostics, log);
        return loaded;
    }

    /// <summary>Opens a campaign: a new one, or one that was read.</summary>
    /// <param name="save">The campaign's file, with the autosaves beside it; null for a campaign that cannot be saved.</param>
    /// <param name="leave">What the geoscape's cancel key opens; null ends the geoscape's state.</param>
    /// <param name="source">The document of a loaded campaign, whose view the globe takes and whose unknown values its saves keep; null for a new one.</param>
    public static GameSession Open(GameContent content, ManagedExtensionHost extensions, GameLog log, CampaignState campaign, SaveSlot? save, Action? leave = null, OxceSaveDocument? source = null)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var session = new GameSession(content, extensions, log, save, leave);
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
        var session = new GameSession(content, extensions, log, save, leave: null);
        return session.Start(session.LoadNow);
    }

    /// <summary>Game::setState with the geoscape: the campaign's client becomes the application's only state and the application pumps the session.</summary>
    /// <param name="wrap">What stands between the application and the client, for an unattended run.</param>
    public void Show(ScreenApp app, Func<IIndexedLoopClient, IIndexedLoopClient>? wrap = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ObjectDisposedException.ThrowIf(_closed, this);
        _app = app;
        // LoadGameState takes the geoscape's base and calls resetDisplay(false); a new game keeps the base GoToMainMenuState::init and
        // MainMenuState set by updateScale with the geoscape's scale. The base is the same.
        app.Display.UpdateGeoscapeScale(change: true);
        app.Display.ResetDisplay();
        _state = new LegacyLoopState(app.Context, wrap?.Invoke(Client) ?? Client);
        app.Compositor.SetState(_state);
        app.HostStep = Step;
    }

    /// <summary>
    /// One fixed step of the application's loop: the host session's clock, dogfights and finished runs. A state above the
    /// geoscape, whose client does not tick then, is reported as its cover first, so time stands still behind a menu.
    /// </summary>
    private void Step(TimeSpan interval)
    {
        if (_state!.Covered) Client.Cover();
        Host.HostLoopRunning = true;
        Host.Pump(interval);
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
        if (_app is not null) _app.HostStep = null;
        // The worker holds the extension session's lock: wait for it before disposing.
        Host?.WaitForRun();
        _handle?.Dispose();
        _extensionSession?.Dispose();
    }

    private GameSession Start(Func<CampaignUiSession> open)
    {
        try
        {
            var setup = CampaignComposition.CreateSetup(open(), _content) with { Leave = _leave };
            Client = new GeoscapeClient(_save is null ? setup : setup with
            {
                Save = () => Save(_save.FileName),
                // MonthlyReportState's SaveGameState: the ironman save replaces the campaign's save; the autosave writes
                // _autogeo_.asav beside it.
                SaveRequested = kind =>
                {
                    // The battle's turn picks its autosave's slot.
                    if (FileFor(kind, 0) is not null) Save(snapshot => FileFor(kind, snapshot.Battle?.Turn ?? 0)!);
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

    private string? FileFor(CampaignSaveKind kind, int turn) => OxceSaveFiles.ForRequest(
        kind, Campaign.Identity.Ironman, Campaign.Options.Autosave, _save!.FileName, Campaign.UserOptions ?? _content.Options, turn);

    private void Save(string file) => Save(_ => file);

    // Refused while the AI's turn runs (ADR 0043); the geoscape shows the message as its status.
    private void Save(Func<CampaignSnapshot, string> file) => HostSaveGuard.Save(Host, () =>
    {
        // D2: a pending acknowledgement with gameplay effects cannot be saved; the geoscape shows why.
        if (Campaign.CaptureForSave(out var refusal) is not { } snapshot)
            throw new InvalidOperationException($"The campaign was not saved: {refusal}");
        // SavedGame keeps where the globe looked.
        var view = Client.CurrentView;
        var options = new OxceSaveWriteOptions { GlobeView = new(view.Longitude, view.Latitude, view.Zoom) };
        _save!.Saves.Write(file(snapshot), snapshot, _source, options);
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
