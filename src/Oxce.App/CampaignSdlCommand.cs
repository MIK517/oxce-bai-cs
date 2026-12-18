using System.Globalization;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Extensions;
using Oxce.Formats.Yaml;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Bootstrap;
using Oxce.Mods.Loading;
using Oxce.Platform.Sdl;
using Oxce.Savegames.Oxce;

internal static class CampaignSdlCommand
{
    /// <summary>
    /// Mod::loadAll's pass over the user's options (Game::run, Game.cpp:508): the loaded mods' recommended options once, then their fixed ones, each saved to the options file in the
    /// user folder. What it returns is what a new campaign and every battle read (ADR 0046).
    /// </summary>
    private static UserOptions ApplyUserOptions(Oxce.Mods.Rulesets.Content.RuntimeContent content, UserFolderChoice userFolder)
    {
        var path = userFolder.OptionsFilePath;
        var campaign = content.RuntimeRules.Campaign;
        return ModUserOptions.Apply(new FileUserOptionsStore(path), campaign.RecommendedUserOptions, campaign.FixedUserOptions);
    }

    public static int Run(
        string installationRoot, string masterId, string addOnId, string destination, InputValidationMode validationMode,
        bool loadAtStart = false, string? userFolderArgument = null)
    {
        if (loadAtStart && destination == "-")
        {
            Console.Error.WriteLine("--load needs a save path.");
            return 2;
        }
        if (AppUserFolder.Resolve(userFolderArgument) is not { } userFolder) return 2;
        var request = InstallationLoadRequest.ForMasterAndAddOn(
            installationRoot, masterId, addOnId, new ModEngineIdentity("Extended", "8.6.1.0"), validationMode);
        var loaded = InstallationContentLoader.Load(request);
        if (!loaded.IsSuccess) throw new InvalidDataException(loaded.DescribeFailure());
        var content = loaded.Content!;
        var userOptions = ApplyUserOptions(content, userFolder);
        var startupDiagnostics = new DiagnosticCollector();
        foreach (var diagnostic in loaded.Diagnostics) startupDiagnostics.Report(diagnostic);
        var assets = CampaignUiAssets.Load(loaded.VirtualFiles!, content.Presentation, startupDiagnostics);
        var geoscapeAssets = GeoscapeAssets.Load(content.Presentation, content.RuntimeRules.Campaign.Globe);
        PrintWarnings(startupDiagnostics);
        var battleFiles = new VirtualBattleTerrainFiles(loaded.VirtualFiles!);
        var versionDisplay = loaded.MasterVersionDisplay;
        loaded = null!;
        var activeMods = request.ActiveMods;

        var campaign = CampaignFactory.Create(
            content,
            new NewCampaignRequest(new CampaignId(Guid.NewGuid()), "SDL campaign", masterId, activeMods,
                CampaignDifficulty.Beginner)
            { Options = CampaignOptions.FromUserOptions(userOptions) },
            new SplitMix64RandomSource(0x4F584345UL),
            SystemCampaignClock.Instance);
        campaign.BattleTerrainFiles = battleFiles;
        campaign.UserOptions = userOptions;
        var extensionDiagnostics = new DiagnosticCollector();
        using var extensions = ManagedExtensionHost.LoadFromDirectory(
            Path.Combine(Path.GetFullPath(installationRoot), "extensions"), extensionDiagnostics);
        var extensionSession = extensions.AttachCampaign(campaign, campaign);
        OxceSaveDocument? source = null;
        // A bare file name is a save in the master mod's folder of the user folder (Options::getMasterUserFolder); any other path is used as given.
        var savePath = destination == "-" ? null
            : userFolder.SavePath(masterId, destination);
        CampaignUiSession session;
        SessionHandle? hostSession = null;
        CampaignSession? hostLoop = null;
        try
        {
            session = loadAtStart ? Load() : Attach();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            extensionSession.Dispose();
            Console.Error.WriteLine($"The save could not be loaded: {error.Message}");
            return 1;
        }
        GeoscapeClient? client = null;
        client = new GeoscapeClient(new GeoscapeClientSetup(session, content.RuntimeRules,
            geoscapeAssets, assets.Font, assets.Localize)
        {
            Save = savePath is null ? null : () => Save(savePath),
            // MonthlyReportState's SaveGameState: the ironman save replaces the campaign's save; the autosave writes
            // _autogeo_.asav beside it.
            SaveRequested = savePath is null ? null : kind => SaveRequested(kind, savePath),
            Load = savePath is null ? null : Load,
            // ADR 0049's transition: the battle's briefing, next turn and message windows are the layer's, over its 640x400 screens.
            Layer = LayerScreenClient.CreateContext(content.Presentation,
                content.Presentation.LoadLanguage(userOptions, CultureInfo.CurrentCulture.Name), userOptions),
            SkipNextTurnScreen = userOptions.GetBool("skipNextTurnScreen"),
            HideUnseenPanics = userOptions.GetBool("noAlienPanicMessages"),
            HiddenMovementBackgroundChangeFrequency = userOptions.GetInt("oxceHiddenMovementBackgroundChangeFrequency"),
            VersionDisplay = versionDisplay,
        });
        Console.WriteLine("Geoscape: 1-6 speed, arrows rotate, +/- zoom, wheel zoom, right click centre, middle drag scroll,");
        Console.WriteLine("Tab detail, R radar, ./, select target, Enter target info, B bases, I intercept, F funding, N new base, F5/F9 save/load, Esc quit");
        Console.WriteLine("(while the starting base's site is chosen, close the window to quit).");
        Console.WriteLine("Popups: Enter/Esc or 1-9 pick a button; Shift+click (or Shift+digit) adds craft to a wing;");
        Console.WriteLine("choosing a destination: left click a target or empty globe for a waypoint, Esc cancels.");
        Console.WriteLine("Bases: a new game starts by clicking the starting base's site; N (or N in the base screens) builds");
        Console.WriteLine("a new base: click a site, confirm the cost, type a name and press Enter.");
        Console.WriteLine("Bases: I stores; B/S/T buy/sell/transfer; arrows and +/- quantities; Enter then Y confirm; Esc back.");
        // The host loop pumps the session's clock and dogfight timer once per frame; the geoscape client only shows the result.
        var host = new SdlIndexedWindowHost(new HostPumpedLoopClient(() => hostLoop!, client), new SdlWindowOptions("OXCE .NET geoscape")
        {
            Scale = 2,
            ExitOnEscape = false,
            // BaseNameState types base names.
            EnableTextInput = true,
        });
        int result;
        try
        {
            try
            {
                result = host.Run();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // Audit UI7: an exception the frame loop let through (a session run's, rethrown by a client's tick) ends the
                // window with a crash report, and no save follows: the campaign may hold a half-applied step.
                var report = HostCrashReport.Write(userFolder.Folder, error, DateTimeOffset.UtcNow);
                Console.Error.WriteLine($"The game stopped after an internal error and wrote no save: {error.GetType().Name}: {error.Message}");
                Console.Error.WriteLine(report is null ? error.ToString() : $"Crash report: {report}");
                return 3;
            }
            // Closing the window ends the frame loop at once; an AI turn still running on its worker finishes first, and no save follows an escaped exception (ADR 0043).
            if (hostLoop?.Busy == true) Console.WriteLine("Waiting for the AI's turn to finish before saving...");
            if (HostSaveGuard.Close(hostLoop, savePath is null ? null : () => Save(savePath), FinishBattleOnExit) is { } failure) Console.Error.WriteLine(failure);
        }
        finally
        {
            // The worker holds the extension session's lock: wait for it before disposing.
            hostLoop?.WaitForRun();
            extensionSession.Dispose();
        }
        PrintWarnings(extensionDiagnostics);
        return result;

        // BattlescapeState::init on turn 1: the ironman save, else the battle autosave when the option is on.
        void SaveRequested(CampaignSaveKind kind, string path)
        {
            if (BattleSavePolicy.PathFor(kind, campaign.Identity.Ironman, campaign.Options.Autosave, path) is { } target) Save(target);
        }

        // The exit with a battle whose outcome is recorded: the debriefing runs before the save (a refusal writes none). Nothing to finish is no refusal.
        string? FinishBattleOnExit() => HostSaveGuard.FinishPendingBattle(campaign);

        // Refused while the AI's turn runs (ADR 0043); the geoscape shows the message as its status.
        void Save(string path) => HostSaveGuard.Save(hostLoop, () =>
        {
            // D2: a pending acknowledgement with gameplay effects cannot be saved; the geoscape shows why.
            if (campaign.CaptureForSave(out var refusal) is not { } snapshot)
                throw new InvalidOperationException($"The campaign was not saved: {refusal}");
            // SavedGame keeps where the globe looked.
            var view = client!.CurrentView;
            var options = new OxceSaveWriteOptions { GlobeView = new(view.Longitude, view.Latitude, view.Zoom) };
            if (source is null) OxceSaveAdapter.WriteNewCampaignAtomic(path, snapshot, options);
            else OxceSaveAdapter.RewriteLoadedCampaignAtomic(path, snapshot, source, options);
        });

        static void PrintWarnings(DiagnosticCollector diagnostics)
        {
            foreach (var diagnostic in diagnostics.Snapshot()
                         .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning))
                Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
        }

        // The local player's handle: every command and query of the clients goes through the host session.
        CampaignUiSession Attach()
        {
            hostSession?.Dispose();
            // The AI's turn runs on a worker thread, so the window keeps drawing (ADR 0043).
            var host = new CampaignSession(extensionSession, extensionSession) { Scheduler = new ThreadSessionScheduler() };
            var local = host.Attach(PlayerId.Local);
            // The battle screens replay the turns other players end from the player's event stream on the port (ADR 0053).
            var feed = new Oxce.Engine.Battlescape.BattleSessionFeed(local);
            // Every battle unit is the local player's to command until a second player attaches.
            host.UseCampaign(campaign);
            // The window's frame loop is the only thread that pumps the session and submits commands (audit UI7).
            host.BindFrameThread();
            hostSession = local;
            hostLoop = host;
            return CampaignUiSession.ForCampaign(local, local, local) with { BattleFeed = feed };
        }

        // Refused while the AI's turn runs (ADR 0043), as the save is.
        CampaignUiSession Load() => HostSaveGuard.Load(hostLoop, LoadNow);

        CampaignUiSession LoadNow()
        {
            var saveDiagnostics = new DiagnosticCollector();
            var restored = OxceSaveAdapter.LoadFile(savePath!, content, new SplitMix64RandomSource(0),
                new(masterId, activeMods.ToHashSet(StringComparer.Ordinal), Diagnostics: saveDiagnostics) { BattleTerrainFiles = battleFiles, UserOptions = userOptions });
            PrintWarnings(saveDiagnostics);
            // Attach before swapping so a failure leaves the running campaign and its session intact.
            var attached = extensions.AttachCampaign(restored.Campaign, restored.Campaign);
            extensionSession.Dispose();
            extensionSession = attached;
            campaign = restored.Campaign;
            source = restored.Source;
            var view = source.GlobeView;
            return Attach() with
            {
                GlobeView = new GlobeViewState(view.Longitude, view.Latitude, view.Zoom),
            };
        }
    }

    /// <summary>
    /// An unattended geoscape window run: a new campaign with its starting base on the first legal
    /// site, then scripted speed, interception, detail and zoom inputs for a few seconds.
    /// </summary>
    public static int RunSmoke(string installationRoot, string masterId, string addOnId, InputValidationMode validationMode, string? userFolderArgument = null)
    {
        if (AppUserFolder.Resolve(userFolderArgument) is not { } userFolder) return 2;
        var request = InstallationLoadRequest.ForMasterAndAddOn(
            installationRoot, masterId, addOnId, new ModEngineIdentity("Extended", "8.6.1.0"), validationMode);
        var loaded = InstallationContentLoader.Load(request);
        if (!loaded.IsSuccess) throw new InvalidDataException(loaded.DescribeFailure());
        var content = loaded.Content!;
        var userOptions = ApplyUserOptions(content, userFolder);
        var diagnostics = new DiagnosticCollector();
        foreach (var diagnostic in loaded.Diagnostics) diagnostics.Report(diagnostic);
        var assets = CampaignUiAssets.Load(loaded.VirtualFiles!, content.Presentation, diagnostics);
        var geoscapeAssets = GeoscapeAssets.Load(content.Presentation, content.RuntimeRules.Campaign.Globe);
        var campaign = CampaignFactory.Create(content,
            new NewCampaignRequest(new CampaignId(Guid.NewGuid()), "SDL smoke", masterId, request.ActiveMods,
                CampaignDifficulty.Beginner)
            { Options = CampaignOptions.FromUserOptions(userOptions) },
            new SplitMix64RandomSource(0x534D4F4BUL), SystemCampaignClock.Instance);
        campaign.UserOptions = userOptions;
        var site = campaign.QueryBaseSites(true).FirstOrDefault(candidate => candidate.Longitude != 0 || candidate.Latitude != 0)
            ?? throw new InvalidDataException("The globe has no legal starting-base site.");
        if (campaign.Execute(new PlaceStartingBase(0, "Smoke", site.Longitude, site.Latitude)).Events
                .OfType<CampaignActionBlocked>().FirstOrDefault() is { } refused)
            throw new InvalidDataException("The starting base could not be placed: " + refused.Reason);
        var start = campaign.QueryOverview().Time;
        using var smokeLocal = new CampaignSession(campaign, campaign).Attach(PlayerId.Local);
        var client = new GeoscapeClient(new GeoscapeClientSetup(CampaignUiSession.ForCampaign(campaign, smokeLocal, smokeLocal),
            content.RuntimeRules, geoscapeAssets, assets.Font, assets.Localize));
        static ScriptedInput Key(double seconds, uint key) => new(TimeSpan.FromSeconds(seconds),
            GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));
        // Five-second speed keeps alerts away while the screens are opened and closed by key: the
        // Intercept list, globe detail, zoom, the base (selected with '.') and its Intercept list.
        ScriptedInput[] script =
        [
            Key(0.5, '1'), Key(2.0, 'i'), Key(2.5, 27), Key(3.0, 9), Key(3.5, '+'), Key(4.0, '.'), Key(4.5, 13), Key(5.0, 27),
            Key(5.5, '2'),
        ];
        var scripted = new ScriptedLoopClient(client, script, TimeSpan.FromSeconds(8));
        var host = new SdlIndexedWindowHost(scripted, new SdlWindowOptions("OXCE .NET geoscape smoke")
        {
            Scale = 2,
            ExitOnEscape = false,
            EnableTextInput = true,
            MaximumRunTime = TimeSpan.FromSeconds(20),
        });
        var result = host.Run();
        var run = host.LastRunDiagnostics;
        Console.WriteLine($"SDL video driver: {run?.VideoDriver}; renderer: {run?.Renderer}");
        Console.WriteLine($"Ticks: {run?.TickCount}; presented frames: {run?.PresentedFrameCount}; " +
            $"average presentation us: {run?.AveragePresentationDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}; " +
            $"maximum presentation us: {run?.MaximumPresentationDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Conversion and upload average us: {run?.AverageUploadDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}; " +
            $"maximum us: {run?.MaximumUploadDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Client tick p50 us: {scripted.TickDurationPercentile(50).TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}; " +
            $"p95 us: {scripted.TickDurationPercentile(95).TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}; " +
            $"maximum us: {scripted.TickDurationPercentile(100).TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}");
        Console.WriteLine($"Scripted inputs replayed: {scripted.Replayed}; campaign time {start} -> {campaign.QueryOverview().Time}; " +
            $"popups open: {client.Popups.Count}; status: {client.Time.HaltReason ?? client.Status}");
        foreach (var diagnostic in diagnostics.Snapshot().Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning))
            Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
        // A window closed early, a run cut by the time limit or a popup left open is a failed smoke.
        if (result == 0 && (scripted.Replayed < script.Length || client.Popups.Count != 0 || client.ExitRequested))
        {
            Console.Error.WriteLine("The scripted geoscape run did not complete.");
            return 1;
        }
        return result;
    }
}
