using Microsoft.Extensions.Logging;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Platform.Sdl;
using Oxce.Resources;

/// <summary>The local player's side of a hosted campaign: the host session, the player's handle and what the clients read and command through it.</summary>
internal sealed record LocalCampaignSession(CampaignSession Host, SessionHandle Handle, CampaignUiSession Ui);

/// <summary>What the game and its unattended smoke run compose alike, so the smoke run proves the game's own wiring.</summary>
internal static class CampaignComposition
{
    /// <summary>
    /// Attaches the local player to <paramref name="host"/> over the campaign: every command and every query of the clients
    /// goes through the handle (ADR 0053), whose allow-list a query has to be on.
    /// </summary>
    public static LocalCampaignSession AttachLocal(CampaignSession host, CampaignState campaign)
    {
        ArgumentNullException.ThrowIfNull(host);
        var local = host.Attach(PlayerId.Local);
        // The battle screens show what other players do from the player's event stream on the port (ADR 0053).
        var feed = new BattleSessionFeed(local);
        // Every battle unit is the local player's to command until a second player attaches.
        host.UseCampaign(campaign);
        return new(host, local, CampaignUiSession.ForCampaign(local, local, local) with { BattleFeed = feed });
    }

    /// <summary>
    /// The UI's assets with the language of the options (Game::loadLanguages), and the options with the loaded language's id
    /// written back to <c>language</c>.
    /// </summary>
    public static (CampaignUiAssets Assets, UserOptions Options) LoadAssets(VirtualFileCatalog files, RuntimePresentationContent presentation,
        UserOptions options, string systemLocale, IDiagnosticSink? diagnostics = null, LanguageWarnings? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var assets = CampaignUiAssets.Load(files, presentation, options, systemLocale, diagnostics, warnings);
        return (assets, options.With("language", assets.Language.Id));
    }

    /// <summary>The language's warnings for the log; the port's own keys have their English in <see cref="PortStrings"/> and are no fault of a language.</summary>
    public static LanguageWarnings CreateLanguageWarnings(IDiagnosticSink log) => new(log, PortStrings.English.ContainsKey);

    /// <summary><c>Game::initAudio</c>: the system's device by the options, or null when there is none, which the log tells.</summary>
    /// <param name="options">The options in force.</param>
    /// <param name="log">The game's log.</param>
    /// <param name="silent">An unattended run, which is never heard.</param>
    public static IAudioDevice? OpenAudioDevice(UserOptions options, GameLog log, bool silent)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(log);
        if (!SdlAudioDevice.TryOpen(options.GetInt("audioSampleRate"), options.GetInt("audioChunkSize"), silent, out var device, out var error))
        {
            log.Write(LogLevel.Error, error);
            log.Write(LogLevel.Warning, "Sound device failed, audio disabled.");
            return null;
        }
        log.Write(LogLevel.Information, $"Sound device opened: {device.Driver}, {device.SampleRate} Hz, {device.BufferFrames} frames.");
        return device;
    }

    /// <summary>The application's sounds (ADR 0057) on the device that <paramref name="open"/> gives for its options; the caller closes the service.</summary>
    /// <param name="app">The application.</param>
    /// <param name="open">Opens the device by the options.</param>
    /// <param name="log">Told of a device that is lost and of sounds that cannot be loaded.</param>
    /// <param name="loads">Runs the loads of the sounds; null for the thread pool.</param>
    public static AudioService UseAudio(ScreenApp app, Func<UserOptions, IAudioDevice?> open, IDiagnosticSink log, TaskScheduler? loads = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(open);
        var audio = new AudioService(() => open(app.Options), log, loads: loads);
        app.UseAudio(audio);
        return audio;
    }

    /// <summary>
    /// The sounds of the content by the option <c>preferredSound</c>, with the interface's own, a button's press and the windows', read at once as the reference reads all; null for a mute game, which loads none.
    /// Any thread may call it.
    /// </summary>
    public static SoundLibrary? LoadSounds(RuntimePresentationContent presentation, UserOptions options, bool mute, IDiagnosticSink log)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (mute) return null;
        var library = new SoundLibrary(presentation.LoadSoundSets(options, log), log);
        var sounds = presentation.InterfaceSounds;
        foreach (var sound in sounds.WindowPopup.Prepend(sounds.ButtonPress))
            if (sound != RuntimeInterfaceSounds.None) library.Load(AudioService.GeoscapeSet, sound);
        return library;
    }

    /// <summary>
    /// The music of the content by the option <c>preferredMusic</c>, of which no track is opened yet, with the instruments of <c>portSoundFont</c>, which the first MIDI track reads; null for a mute game. Any thread may call it.
    /// </summary>
    /// <param name="presentation">The content.</param>
    /// <param name="options">The options.</param>
    /// <param name="userFolder">The folder with the player's own fonts.</param>
    /// <param name="mute">Whether there is no sound device.</param>
    /// <param name="log">Told of what is missing.</param>
    /// <param name="systemInstruments">The files with the system's instruments; null for <see cref="SoundFontFile.FindSystemFiles"/>, and only a test names others.</param>
    public static MusicLibrary? LoadMusic(RuntimePresentationContent presentation, UserOptions options, string userFolder, bool mute, IDiagnosticSink log, IReadOnlyList<string>? systemInstruments = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return mute ? null : new MusicLibrary(presentation.LoadMusicTracks(options, log), log,
            new SoundFontFile(SoundFontFile.Find(options.GetString(UserOptionCatalog.SoundFontId), userFolder, systemInstruments ?? SoundFontFile.FindSystemFiles()), log));
    }

    /// <summary>What an unattended run tells of the sounds: how many of the last cues came to what, the music in the order in which it was asked for with the tracks chosen, the last track with whether it plays, and what the device's callback has cost.</summary>
    /// <param name="audio">The audio service.</param>
    /// <param name="since">Its <see cref="AudioService.CuesLogged"/> from which on the cues count.</param>
    /// <param name="driver">The name of the driver; null for SDL's own, and only a test, which may run without SDL, names another.</param>
    public static string DescribeSounds(AudioService audio, long since = 0, Func<string?>? driver = null)
    {
        ArgumentNullException.ThrowIfNull(audio);
        var cues = audio.Cues;
        var counted = cues.Skip((int)Math.Max(0, since - (audio.CuesLogged - cues.Count))).ToArray();
        var asked = counted.Where(static cue => cue.Kind is AudioCueKind.Track or AudioCueKind.LoopedTrack)
            .Select(static cue => cue.Set + (cue.Track is { } track && track != cue.Set ? $" ({track})" : "") + (cue.Outcome == AudioCueOutcome.Played ? "" : $" {cue.Outcome}"));
        var outcomes = counted.GroupBy(static cue => cue.Outcome).OrderBy(static group => group.Key).Select(static group => $"{group.Key} {group.Count()}");
        return $"SDL audio driver: {(audio.Mute ? "(none)" : driver is null ? SdlRuntimeInfo.CurrentAudioDriver : driver())}; sound cues: {string.Join(", ", outcomes.DefaultIfEmpty("none"))}; music asked for: {string.Join(", ", asked.DefaultIfEmpty("none"))}; " +
            (audio.CurrentTrack.Length == 0 ? "music: none" : $"music: {audio.CurrentTrack}, {(audio.IsMusicPlaying ? $"playing as {audio.MusicFormat}" : "not playing")}") +
            (audio.MusicFormat == RuntimeMusicFormat.Midi ? $" with the instruments '{audio.SoundFont?.Load()?.Name}' ({audio.SoundFont?.Path})" : "") +
            $"; empty music buffers: {audio.EmptyMusicBuffers}{DescribeCost(audio.CallbackCost)}";
    }

    /// <summary>What the device's callback has cost, for the end of a line; empty without a device that knows.</summary>
    public static string DescribeCost(AudioCallbackCost? cost) => cost is { } known
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"; callbacks: {known.Calls} for {known.Buffer.TotalMilliseconds:F1} ms each, 99% within {known.Percentile99.TotalMilliseconds:F3} ms, the slowest {known.Slowest.TotalMilliseconds:F3} ms, {known.AllocatedBytes} bytes allocated in {known.AllocatingCalls}")
        : "";

    /// <summary>Whether an unattended run is without music that it should have: the content has a file for a track of <paramref name="name"/>, also one that cannot be opened but not MIDI without instruments, and none of them plays.</summary>
    public static bool LacksMusic(AudioService audio, RuntimePresentationContent presentation, UserOptions options, string name)
    {
        ArgumentNullException.ThrowIfNull(audio);
        ArgumentNullException.ThrowIfNull(presentation);
        var tracks = presentation.LoadMusicTracks(options);
        return tracks.Names.Any(track => track.Contains(name, StringComparison.Ordinal) &&
            tracks.SourcesOf(track).Any(source => !MusicLibrary.NeedsInstruments(source) || audio.SoundFont?.Load() is not null)) &&
            !(audio.IsMusicPlaying && audio.CurrentTrack.Contains(name, StringComparison.Ordinal));
    }

    /// <summary>The geoscape client's setup over the loaded content; persistence is the caller's.</summary>
    public static GeoscapeClientSetup CreateSetup(CampaignUiSession session, GameContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var (presentation, assets) = (content.Content.Presentation, content.Assets);
        return WithOptions(new(session, content.Content.RuntimeRules, content.Geoscape, assets.Font, assets.Localize)
        {
            VersionDisplay = content.VersionDisplay,
            CurrencySymbol = presentation.Constants.CurrencySymbol,
            BattleContent = content.BattleScripts is { } scripts ? new(content.BattleSprites, scripts, content.Content.BattleLook, content.ActiveMods.Contains("xcom2")) : null,
            // ~SavedBattleGame: MapDataSet::unloadData of its terrains.
            BattleEnded = content.BattleSprites.ReleaseTerrains,
        }, content);
    }

    /// <summary>
    /// The set-options action's end for the local player (ADR 0054, "The legacy clients get the new options and language"): the geoscape's and its battle's
    /// client take the strings and the options of <paramref name="content"/>. The language, the keys and the interface options of the application's screen
    /// context, on whose stack both are, are the application's own (<see cref="ScreenApp.ApplyOptions"/>).
    /// </summary>
    public static void UseOptions(GeoscapeClient client, GameContent content)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(content);
        client.UseOptions(WithOptions(client.Setup, content));
    }

    // What of the setup the options and the language decide.
    private static GeoscapeClientSetup WithOptions(GeoscapeClientSetup setup, GameContent content)
    {
        var options = content.Options;
        return setup with
        {
            Localize = content.Assets.Localize,
            SkipNextTurnScreen = options.GetBool("skipNextTurnScreen"),
            HideUnseenPanics = options.GetBool("noAlienPanicMessages"),
            ShowEtaMode = options.GetInt("oxceShowETAMode"),
            HiddenMovementBackgroundChangeFrequency = options.GetInt("oxceHiddenMovementBackgroundChangeFrequency"),
        };
    }
}
