using Oxce.Core.Compatibility;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;
using Oxce.Core.Random;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleTestSupport;
using static Oxce.CompatibilityTests.PrivateBattleGenerationTests;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 8 branch 5's acceptance: a UFO, a TFTD and a Rosigma campaign heard from the globe through a dogfight, the landing and a battle to the debriefing and back to the globe, by the cue log of a game whose device is the mixer
/// alone. The tracks follow each other as the reference's states ask for them, every sound that is asked for is one of the content and can be decoded, and the mixer does not allocate for its buffers.
/// </summary>
[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public abstract class PrivateCampaignHeardTests(string family, string save, string tracks, bool alsoMuted, ITestOutputHelper output)
{
    private const uint Enter = 13, Escape = 27, EndTurn = 8;

    [Fact]
    public void ACampaignIsHeardFromTheGlobeThroughADogfightAndABattleToTheDebriefing()
    {
        CampaignState.FiveSecondShare = CampaignState.RealModFiveSecondShare;
        // The mods' files are read as the game reads them.
        WithFamily(TestFixtures.RequirePrivateInstallation(), family, loaded =>
        {
            using var device = new MixerDevice();
            var cues = Play(loaded, device, out var told);
            foreach (var line in told) output.WriteLine(line);
            output.WriteLine($"{device.Buffers} buffers, {device.Interrupted} of them with a pause of the garbage collector, {device.Allocating} of the others with allocated bytes, {device.EmptyMusicBuffers} without enough music, the slowest {device.Slowest.TotalMilliseconds:F3} ms");
            foreach (var set in cues.Where(IsSound).GroupBy(static cue => (cue.Set, cue.Bus)))
                output.WriteLine($"{set.Key}: {string.Join(' ', set.CountBy(static cue => cue.Index).OrderBy(static pair => pair.Key).Select(static pair => $"{pair.Key}x{pair.Value}"))}; " +
                    string.Join(", ", set.CountBy(static cue => cue.Outcome).Select(static pair => $"{pair.Key} {pair.Value}")));

            Assert.Equal(tracks, string.Join(' ', Music(cues).Select(static cue => cue.Set)));
            Assert.All(Music(cues), static cue => Assert.Equal((AudioCueOutcome.Played, false), (cue.Outcome, string.IsNullOrEmpty(cue.Track))));
            // One that finds no voice, or is no longer wanted once it is loaded, is dropped.
            Assert.All(cues.Where(IsSound), static cue => Assert.True(cue.Outcome is AudioCueOutcome.Played or AudioCueOutcome.Dropped, $"{cue}"));
            Assert.Empty(told);
            Assert.Equal((0, 0), (device.Allocating, device.EmptyMusicBuffers));
            Assert.True(device.Buffers - device.Interrupted > 1_000);
            // Each track is decoded beyond the piece with which it is opened, but the briefing's, which the battle's replaces at once.
            Assert.Equal(Music(cues).Count(), device.Tracks.Count);
            Assert.All(device.Tracks, static track => Assert.Null(track.Failure));
            Assert.Equal(device.Tracks.Count - 1, device.Tracks.Count(static track => track.DecodedFrames > StreamedAudio.PieceFrames));

            // The fight: a craft weapon's shot, and a hit on the UFO or the craft; and the battle.
            var before = cues.TakeWhile(static cue => cue.Set != "GMINTER").Count();
            var globe = cues.Skip(before).Where(static cue => cue.Set == "GEO.CAT").Select(static cue => cue.Index).ToHashSet();
            var weapons = loaded.Content.RuntimeRules.CraftWeapons.Rules.Select(static rule => rule.Value.Sound).ToHashSet();
            Assert.Contains(globe, weapons.Contains);
            var sounds = loaded.Content.Presentation.InterfaceSounds;
            Assert.True(globe.Contains(sounds.UfoHit) || globe.Contains(sounds.InterceptorHit));
            Assert.True(cues.Count(static cue => cue.Set.StartsWith("BATTLE", StringComparison.Ordinal)) > 100);

            if (!alsoMuted) return;
            var muted = Play(loaded, device: null, out told);
            Assert.Empty(told);
            Assert.All(muted, static cue => Assert.Equal(AudioCueOutcome.Muted, cue.Outcome));
            Assert.Equal(cues.Select(static cue => (cue.Kind, cue.Set, cue.Index, cue.Bus)), muted.Select(static cue => (cue.Kind, cue.Set, cue.Index, cue.Bus)));
        }, InputValidationMode.Compatibility);
    }

    private static bool IsSound(AudioCue cue) => cue.Kind is AudioCueKind.Sound or AudioCueKind.Loop;

    /// <summary>The campaign's part from the save to the globe after the battle, with the same choices and draws each time.</summary>
    private IReadOnlyList<AudioCue> Play(LoadedFamily loaded, MixerDevice? device, out string[] told)
    {
        var campaign = LoadSave(loaded, family, save);
        var presentation = loaded.Content.Presentation;
        var log = new DiagnosticCollector();
        using var font = new PrivateSoundSetCorpusTests.MadeSoundFont(log);
        using var audio = new AudioService(() => device, log, new Random(5).Next, loggedCues: 100_000, loads: new AtOnce(), decode: track => device?.Tracks.Add(track));
        audio.SetContent(new SoundLibrary(presentation.LoadSoundSets(UserOptions.Defaults, log), log), presentation.InterfaceSounds,
            new MusicLibrary(presentation.LoadMusicTracks(UserOptions.Defaults, log), log, font.File));

        var host = new CampaignSession(campaign, campaign, static () => TimeSpan.Zero);
        using var local = host.Attach(PlayerId.Local);
        host.UseCampaign(campaign);
        var layer = ScreenHarness.BattleLayer(content: presentation);
        layer.Audio = audio;
        var client = new GeoscapeClient(new GeoscapeClientSetup(CampaignUiSession.ForCampaign(local, local, local) with { BattleFeed = new BattleSessionFeed(local) },
            loaded.Content.RuntimeRules, GeoscapeAssets.Load(presentation, loaded.Content.RuntimeRules.Campaign.Globe), Oxce.Rendering.IndexedInterfaceFont.Create(), static text => text)
        {
            Save = static () => { },
            SaveRequested = static (_, _) => { },
            Layer = layer,
            BattleContent = new BattleScreenContent(new BattleSprites(presentation, loaded.Content.BattleLook, hairBleach: true),
                new BattlePresentationScripts(campaign.ScriptTags, static warning => Assert.Fail(warning)), loaded.Content.BattleLook, loaded.Options.ActiveMods.Contains("xcom2")),
        });
        layer.Screens!.Push(new LegacyLoopState(layer, client));

        Fight(client, local, audio, device);
        Land(client, local, audio, device);
        PlayBattle(client.BattleContext!, campaign, audio, device);
        Pass(client, audio, device);
        Pass(client, audio, device);

        told = [.. log.Snapshot().Select(static one => $"{one.Code} {one.Message}")];
        return audio.Cues;
    }

    /// <summary>Runs the globe's time and sends an armed craft to a UFO, until one of the fights is over.</summary>
    private static void Fight(GeoscapeClient client, SessionHandle local, AudioService audio, MixerDevice? device)
    {
        var heard = 0;
        for (var step = 0; step < 400_000; step++)
        {
            Pass(client, audio, device);
            if (client.Interceptions.Count != 0)
            {
                foreach (var window in client.Interceptions.Where(static window => window.Mode != InterceptionMode.Aggressive && window.AvailableModes.Contains(InterceptionMode.Aggressive)))
                    local.Execute(new SetInterceptionMode(window.Number, InterceptionMode.Aggressive));
                heard++;
                continue;
            }
            if (heard != 0 && client.World.Targets.Any(IsDown)) return;
            Dispatch(client, local, static craft => craft.Weapons.Any(static weapon => weapon is { Ammo: > 0 }), static target => target.Kind == WorldTargetKind.Ufo && target.Detected && !IsDown(target));
            Go(client);
        }
        Assert.Fail("No UFO was brought down.");
    }

    private static bool IsDown(CampaignWorldTarget target) => target is { Kind: WorldTargetKind.Ufo, Detected: true, Status: "Crashed" or "Landed" };

    /// <summary>Sends soldiers to what lies there, until a battle's briefing is shown.</summary>
    private static void Land(GeoscapeClient client, SessionHandle local, AudioService audio, MixerDevice? device)
    {
        for (var step = 0; step < 400_000; step++)
        {
            Pass(client, audio, device, LandingAnswer.Yes);
            if (client.BattleContext is not null) return;
            if (client.Interceptions.Count != 0)
            {
                foreach (var window in client.Interceptions.Where(static window => window.Mode != InterceptionMode.Disengage && window.AvailableModes.Contains(InterceptionMode.Disengage)))
                    local.Execute(new SetInterceptionMode(window.Number, InterceptionMode.Disengage));
                continue;
            }
            Dispatch(client, local, static craft => craft.Soldiers > 0, static target => target.Kind == WorldTargetKind.MissionSite || IsDown(target));
            Go(client);
        }
        Assert.Fail("No battle began.");
    }

    private static void Go(GeoscapeClient client)
    {
        if (client.TimeCanRun && client.Popups.Count == 0) client.HandleInput(Key('4'));
    }

    private static void Dispatch(GeoscapeClient client, SessionHandle local, Func<CampaignWorldCraft, bool> able, Func<CampaignWorldTarget, bool> wanted)
    {
        if (client.World.Targets.FirstOrDefault(wanted) is not { } target) return;
        if (client.World.Crafts.Any(craft => able(craft) && craft.Destination is { Kind: not WorldTargetKind.Base })) return;
        foreach (var craft in client.World.Crafts.Where(craft => able(craft) && craft.DispatchUnavailable is null))
            if (!local.Execute(new DispatchCraftToTarget(craft.BaseId, craft.TypeId, craft.Id, target.Reference)).Events.OfType<CampaignActionBlocked>().Any()) return;
    }

    /// <summary>A step of the geoscape, whose windows are answered so that the game goes on.</summary>
    private static void Pass(GeoscapeClient client, AudioService audio, MixerDevice? device, LandingAnswer landing = LandingAnswer.No)
    {
        audio.Update();
        device?.Take();
        client.Pass(TimeSpan.FromMilliseconds(80));
        if (client.BattleContext is not null || client.Popups.Count == 0) return;
        var popup = client.Popups[0];
        var choice = StrategicWorldGeoscapeScenarioTests.IndexOf(popup, action => action.Command is StartBattle || action.Command is AnswerLanding answer && answer.Answer == landing);
        if (choice < 0) choice = StrategicWorldGeoscapeScenarioTests.Closing(popup);
        if (choice < 0) choice = 0;
        client.Choose(choice);
    }

    private static void PlayBattle(BattleUiContext context, CampaignState campaign, AudioService audio, MixerDevice? device)
    {
        var battle = ((CampaignBattles)campaign.GetQuery<IBattleQuery>()!).Battle!;
        // The client's own choices of sounds, which the time of the start seeds otherwise.
        context.Seedless = new SplitMix64RandomSource(5);
        ScreenHarness.LayerTop<BriefingState>(context.Screens);
        audio.Update();
        Press(context, Enter);
        audio.Update();
        Assert.IsType<InventoryState>(context.Screens.Top);
        Press(context, 'x');
        Press(context, 'z');
        audio.Update();
        Press(context, Escape);
        audio.Update();
        Press(context, Escape);
        var screen = AssertDrawn(context);
        audio.Update();
        // The AI plays a turn for the player and then its own.
        var turn = battle.Turn;
        context.Layer.Ui.SetAutoCombat(true);
        for (var guard = 0; guard < 60_000 && battle.PendingOutcome is null && context.Screens.Top is not null &&
            ((screen.Map.Model.Side, screen.Map.Model.Turn) != (BattleFaction.Player, turn + 1) || context.Screens.Top != screen || screen.IsPlaying); guard++)
        {
            Step(context);
            audio.Update();
            device?.Take();
            if (context.Screens.Top != screen) Press(context, Enter);
        }
        context.Layer.Ui.SetAutoCombat(false);
        Run(context);
        for (var again = 0; again < 4 && campaign.Capture().Battle is not null && battle.PendingOutcome is null; again++)
        {
            for (var guard = 0; guard < 60_000 && again > 0 && (context.Screens.Top is not BattlescapeState { IsPlaying: false } shown || shown.Map.Model.Side != BattleFaction.Player); guard++)
            {
                Step(context);
                audio.Update();
                if (context.Screens.Top is not BattlescapeState) Press(context, Enter);
            }
            foreach (var alien in battle.Units.Where(static unit => !unit.IsOut && (unit.Faction == BattleFaction.Hostile || unit.OriginalFaction == BattleFaction.Hostile)))
                (alien.Status, alien.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);
            Press(context, EndTurn);
        }
        for (var guard = 0; guard < 200 && context.Screens.Top is { } top and not LegacyLoopState; guard++)
        {
            audio.Update();
            device?.Take();
            Press(context, Enter);
        }
        audio.Update();
        Assert.Null(campaign.Capture().Battle);
    }

    private static IEnumerable<AudioCue> Music(IReadOnlyList<AudioCue> cues) => cues.Where(static cue => cue.Kind is AudioCueKind.Track or AudioCueKind.LoopedTrack);

    /// <summary>Loads each sound and opens each track where it is asked for, so that they follow each other as in a game that has the time.</summary>
    private sealed class AtOnce : TaskScheduler
    {
        protected override IEnumerable<Task> GetScheduledTasks() => [];

        protected override void QueueTask(Task task) => TryExecuteTask(task);

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => TryExecuteTask(task);
    }

    /// <summary>The mixer without a system's device: the test takes the buffers.</summary>
    private sealed class MixerDevice : IAudioDevice
    {
        private const int Rate = 44_100;
        private readonly ManagedAudioMixer _mixer = new(Rate);
        private readonly short[] _buffer = new short[2 * 2_048];

        public IAudioOutput Output => _mixer;

        public bool HasFailed => false;

        public int Buffers { get; private set; }

        /// <summary>The tracks that have started. They are decoded here before each buffer, in place of a thread beside it.</summary>
        public List<StreamedAudio> Tracks { get; } = [];

        public long EmptyMusicBuffers => Tracks.Sum(static track => track.EmptyBuffers);

        /// <summary>
        /// The buffers in which the garbage collector paused the threads. It may count what is left of this thread's allocation buffer as allocated then (<see cref="AllocationMeasurement"/>), here also for the garbage of
        /// other tests, so their bytes tell nothing.
        /// </summary>
        public int Interrupted { get; private set; }

        public int Allocating { get; private set; }

        public TimeSpan Slowest { get; private set; }

        public void Take()
        {
            foreach (var track in Tracks)
                while (track.Fill())
                {
                }
            var pauses = GC.GetTotalPauseDuration();
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            _mixer.Mix(_buffer);
            var time = System.Diagnostics.Stopwatch.GetElapsedTime(start);
            var allocated = GC.GetAllocatedBytesForCurrentThread() != before;
            if (GC.GetTotalPauseDuration() != pauses) Interrupted++;
            else if (allocated) Allocating++;
            if (Buffers++ != 0 && time > Slowest) Slowest = time;
        }

        public void Dispose() => _mixer.Dispose();
    }
}

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateCampaignHeardUfoTests(ITestOutputHelper output) : PrivateCampaignHeardTests("vanilla-ufo", "Begining.sav", "GMGEO GMINTER GMGEO GMDEFEND GMTACTIC GMMARS GMGEO", alsoMuted: true, output);

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateCampaignHeardTftdTests(ITestOutputHelper output) : PrivateCampaignHeardTests("vanilla-tftd", "IronMode.sav", "GMGEO GMINTER GMISPOSH GMTACWET GMDEBPOR GMGEO", alsoMuted: false, output);

[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]
public sealed class PrivateCampaignHeardRosigmaTests(ITestOutputHelper output) : PrivateCampaignHeardTests("modded/rosigma", "Early.sav", "GMGEO GMINTER GMGEO gmstory2 GMTACTIC GMDEBGOO GMLOSE GMGEO", alsoMuted: false, output);
