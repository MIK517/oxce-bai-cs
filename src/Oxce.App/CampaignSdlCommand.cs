using System.Globalization;
using Microsoft.Extensions.Logging;
using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Audio;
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
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Platform.Sdl;

internal static class CampaignSdlCommand
{
    /// <summary>The log of a developer command: the game's file and lines, with the levels of the saved options; the command prints its warnings itself.</summary>
    private static GameLog OpenLog(UserFolderChoice userFolder, string installationRoot)
    {
        var log = new GameLog();
        var saved = new FileUserOptionsStore(userFolder.OptionsFilePath).Read();
        if (saved.Problem is { } problem) Warn(log, problem);
        GameStart.OpenLog(log, userFolder, Path.GetFullPath(installationRoot), saved.Options);
        return log;
    }

    private static void Warn(GameLog log, string message)
    {
        Console.Error.WriteLine(message);
        log.Write(LogLevel.Warning, message);
    }

    internal static void PrintWarnings(DiagnosticCollector diagnostics, GameLog log)
    {
        foreach (var diagnostic in diagnostics.Snapshot())
        {
            log.Diagnostics.Report(diagnostic);
            if (diagnostic.Severity >= DiagnosticSeverity.Warning) Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
        }
    }

    /// <summary>The loaded game of both commands; the warnings are printed and logged, a failed load is logged and thrown.</summary>
    internal static GameContent LoadContent(InstallationLoadRequest request, UserFolderChoice userFolder, GameLog log)
    {
        ArgumentNullException.ThrowIfNull(request);
        var loaded = InstallationContentLoader.Load(request);
        if (!loaded.IsSuccess)
        {
            var failure = loaded.DescribeFailure();
            log.Write(LogLevel.Error, failure);
            throw new InvalidDataException(failure);
        }

        var diagnostics = new DiagnosticCollector();
        foreach (var diagnostic in loaded.Diagnostics) diagnostics.Report(diagnostic);
        var content = GameContent.Create(loaded, request, new FileUserOptionsStore(userFolder.OptionsFilePath), diagnostics, log);
        PrintWarnings(diagnostics, log);
        try
        {
            content.Content.Presentation.RequireGameResources();
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
        {
            log.Write(LogLevel.Error, error.Message);
            throw new InvalidDataException(error.Message, error);
        }
        return content;
    }

    /// <summary>The application over the content; a key this port cannot bind is logged by it and printed here. Null when the options ask for what is not ported.</summary>
    internal static ScreenApp? CreateApp(GameContent content, GameLog log)
    {
        try
        {
            var app = content.CreateApp(SdlScreenHost.Ticks, log.Diagnostics);
            foreach (var warning in app.KeyWarnings) Console.Error.WriteLine(warning);
            return app;
        }
        catch (NotSupportedException error)
        {
            log.Write(LogLevel.Error, error.Message);
            Console.Error.WriteLine(error.Message);
            return null;
        }
    }

    /// <summary>The command's sounds over its loaded content, which it closes after its window.</summary>
    private static AudioService UseAudio(ScreenApp app, GameContent content, UserFolderChoice userFolder, GameLog log, bool silent)
    {
        var audio = CampaignComposition.UseAudio(app, options => CampaignComposition.OpenAudioDevice(options, log, silent), log.Diagnostics);
        var presentation = content.Content.Presentation;
        audio.SetContent(CampaignComposition.LoadSounds(presentation, app.Options, audio.Mute, log.Diagnostics), presentation.InterfaceSounds,
            CampaignComposition.LoadMusic(presentation, app.Options, userFolder.Folder, audio.Mute, log.Diagnostics));
        return audio;
    }

    internal static SdlWindowOptions WindowOptions(GameContent content) => new(GameVersion.Title) { Icon = content.Icon };

    /// <summary>The game's window over the application until it quits or its stack is empty; the geoscape is shown once the window's size is known.</summary>
    private static SdlScreenHost CreateHost(ScreenApp app, GameContent content, Action opened, TimeSpan? maximumRunTime = null) =>
        new(app, WindowOptions(content) with { MaximumRunTime = maximumRunTime })
        {
            WindowOpened = opened,
            ExitRequested = () => app.Compositor.States.Count == 0,
        };

    /// <summary>Logs, reports and prints an exception the frame loop let through (audit UI7); the command's exit code.</summary>
    internal static int ReportCrash(GameLog log, UserFolderChoice userFolder, Exception error)
    {
        log.Write(LogLevel.Critical, error.ToString());
        var report = HostCrashReport.Write(userFolder.Folder, error, DateTimeOffset.UtcNow);
        Console.Error.WriteLine($"The game stopped after an internal error and wrote no save: {error.GetType().Name}: {error.Message}");
        Console.Error.WriteLine(report is null ? error.ToString() : $"Crash report: {report}");
        return 3;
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
        using var log = OpenLog(userFolder, installationRoot);
        var request = InstallationLoadRequest.ForMasterAndAddOn(
            installationRoot, masterId, addOnId, GameVersion.Engine, validationMode);
        var content = LoadContent(request, userFolder, log);
        if (CreateApp(content, log) is not { } app) return 2;
        using var audio = UseAudio(app, content, userFolder, log, silent: false);
        var extensionDiagnostics = new DiagnosticCollector();
        using var extensions = ManagedExtensionHost.LoadFromDirectory(
            Path.Combine(Path.GetFullPath(installationRoot), "extensions"), extensionDiagnostics);
        // A bare file name is a save in the master mod's folder of the user folder (Options::getMasterUserFolder); any other path is used as given.
        GameSession session;
        try
        {
            var save = destination == "-" ? null : SaveSlot.At(userFolder.SavePath(masterId, destination), content, log);
            session = loadAtStart
                ? GameSession.Load(content, extensions, log, save!)
                : GameSession.Open(content, extensions, log, GameSession.CreateCampaign(content, "SDL campaign", 0x4F584345UL), save);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            var message = $"The {(loadAtStart ? "save" : "campaign")} could not be {(loadAtStart ? "loaded" : "opened")}: {error.Message}";
            log.Write(LogLevel.Error, message);
            Console.Error.WriteLine(message);
            return 1;
        }

        using var open = session;
        Console.WriteLine("Geoscape: 1-6 speed, arrows rotate, +/- zoom, wheel zoom, right click centre, middle drag scroll,");
        Console.WriteLine("Tab detail, R radar, ./, select target, Enter target info, B bases, I intercept, F funding, N new base, F5/F9 save/load, Esc quit");
        Console.WriteLine("(while the starting base's site is chosen, close the window to quit).");
        Console.WriteLine("Popups: Enter/Esc or 1-9 pick a button; Shift+click (or Shift+digit) adds craft to a wing;");
        Console.WriteLine("choosing a destination: left click a target or empty globe for a waypoint, Esc cancels.");
        Console.WriteLine("Bases: a new game starts by clicking the starting base's site; N (or N in the base screens) builds");
        Console.WriteLine("a new base: click a site, confirm the cost, type a name and press Enter.");
        Console.WriteLine("Bases: I stores; B/S/T buy/sell/transfer; arrows and +/- quantities; Enter then Y confirm; Esc back.");
        var result = Play(app, session, userFolder, log, () => CreateHost(app, content, () => session.Show(app)).Run());
        PrintWarnings(extensionDiagnostics, log);
        return result;
    }

    /// <summary>
    /// The window's run and the end of the game: the campaign's save and then <c>Options::save</c> (the end of Game::run) after a
    /// normal end, neither after an exception the run let through, which is reported. The command's exit code.
    /// </summary>
    internal static int Play(ScreenApp app, GameSession session, UserFolderChoice userFolder, GameLog log, Func<int> run)
    {
        int result;
        try
        {
            result = run();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Audit UI7: an exception the frame loop let through (a session run's, rethrown by a client's tick) ends the
            // window with a crash report, and no save follows: the campaign may hold a half-applied step.
            return ReportCrash(log, userFolder, error);
        }

        // Closing the window ends the frame loop at once; an AI turn still running on its worker finishes first, and no save follows an escaped exception (ADR 0043).
        if (session.Host.Busy) Console.WriteLine("Waiting for the AI's turn to finish before saving...");
        try
        {
            if (session.SaveAndClose() is { } failure)
            {
                log.Write(LogLevel.Error, failure);
                Console.Error.WriteLine(failure);
            }
        }
        finally
        {
            // After the save, which may turn autoCombat off (BattleUiContext.Saved), and also when finishing the battle for it threw.
            GameContent.SaveOptions(app.Options, new FileUserOptionsStore(userFolder.OptionsFilePath), log);
        }
        return result;
    }

    /// <summary>
    /// An unattended geoscape window run: a new campaign with its starting base on the first legal
    /// site, then scripted speed, interception, detail and zoom inputs for a few seconds.
    /// </summary>
    public static int RunSmoke(string installationRoot, string masterId, string addOnId, InputValidationMode validationMode, string? userFolderArgument = null)
    {
        if (AppUserFolder.Resolve(userFolderArgument) is not { } userFolder) return 2;
        using var log = OpenLog(userFolder, installationRoot);
        var request = InstallationLoadRequest.ForMasterAndAddOn(
            installationRoot, masterId, addOnId, GameVersion.Engine, validationMode);
        var content = LoadContent(request, userFolder, log);
        if (CreateApp(content, log) is not { } app) return 2;
        using var audio = UseAudio(app, content, userFolder, log, silent: true);
        var campaign = GameSession.CreateCampaign(content, "SDL smoke", 0x534D4F4BUL);
        var site = campaign.QueryBaseSites(true).FirstOrDefault(candidate => candidate.Longitude != 0 || candidate.Latitude != 0)
            ?? throw new InvalidDataException("The globe has no legal starting-base site.");
        if (campaign.Execute(new PlaceStartingBase(0, "Smoke", site.Longitude, site.Latitude)).Events
                .OfType<CampaignActionBlocked>().FirstOrDefault() is { } refused)
            throw new InvalidDataException("The starting base could not be placed: " + refused.Reason);
        var start = campaign.QueryOverview().Time;
        var extensionDiagnostics = new DiagnosticCollector();
        using var extensions = ManagedExtensionHost.LoadFromDirectory(
            Path.Combine(Path.GetFullPath(installationRoot), "extensions"), extensionDiagnostics);
        using var session = GameSession.Open(content, extensions, log, campaign, save: null);
        var client = session.Client;
        static ScriptedInput Key(double seconds, uint key) => new(TimeSpan.FromSeconds(seconds),
            GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 0, 0, key, InputKeyModifiers.None));
        // Five-second speed keeps alerts away while the screens are opened and closed by key: the
        // Intercept list, globe detail, zoom, the base (selected with '.') and its Intercept list.
        ScriptedInput[] script =
        [
            Key(0.5, '1'), Key(2.0, 'i'), Key(2.5, 27), Key(3.0, 9), Key(3.5, '+'), Key(4.0, '.'), Key(4.5, 13), Key(5.0, 27),
            Key(5.5, '2'),
        ];
        // The script goes through the application, as the window's events do.
        ScriptedLoopClient scripted = null!;
        var host = CreateHost(app, content, () => session.Show(app, inner =>
            scripted = new ScriptedLoopClient(inner, script, TimeSpan.FromSeconds(8)) { Send = input => app.SendInput(input) }), TimeSpan.FromSeconds(20));
        var result = host.Run();
        // The screens at 640x400 ask for no sound, so the run shows by one press that the content's sounds reach the device.
        var press = content.Content.Presentation.InterfaceSounds.ButtonPress != RuntimeInterfaceSounds.None;
        if (press) audio.PlayButtonPress();
        var heard = !press || audio.Cues[^1].Outcome == AudioCueOutcome.Played;
        GameContent.SaveOptions(app.Options, new FileUserOptionsStore(userFolder.OptionsFilePath), log);
        PrintWarnings(extensionDiagnostics, log);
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
        Console.WriteLine(CampaignComposition.DescribeSounds(audio));
        // The globe is on top at the end, with its music when the content has any.
        var silent = CampaignComposition.LacksMusic(audio, content.Content.Presentation, app.Options, "GMGEO");
        if (silent) Console.Error.WriteLine("The geoscape's music does not play.");
        // A window closed early, a run cut by the time limit, a popup left open, no sound device, a button's press that is not played or missing music is a failed smoke.
        if (result == 0 && (audio.Mute || !heard || silent || scripted.Replayed < script.Length || client.Popups.Count != 0 || client.ExitRequested))
        {
            Console.Error.WriteLine("The scripted geoscape run did not complete.");
            return 1;
        }
        return result;
    }
}
