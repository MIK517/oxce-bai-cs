using Oxce.Core.Options;
using Oxce.Engine;
using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleAbortTests;
using static Oxce.CompatibilityTests.BattleOutcomeTestSupport;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// What a client hears of a battle (Phase 8 branch 5 S7), by the cue log of a game without a device: the sounds of its screens, its music and its terrain's ambience. The reference: <c>BattlescapeState</c>'s constructor,
/// <c>init</c> and <c>finishBattle</c>, <c>BriefingState::btnOkClick</c>, <c>Map::animate</c>, <c>SavedBattleGame::playRandomAmbientSound</c>, <c>Mod::getSoundByDepth</c>.
/// </summary>
public sealed class BattleHeardTests : IDisposable
{
    private const uint Enter = 13, Escape = 27, AbortKey = 'a', EndTurnKey = 8;
    private static readonly UserOptions Late = UserOptions.Defaults.With("oxcePlayBriefingMusicDuringEquipment", "true");

    private readonly AudioService _audio = new(static () => null);

    public void Dispose() => _audio.Dispose();

    private string[] Music => [.. _audio.Cues.Where(static cue => cue.Kind == AudioCueKind.LoopedTrack).Select(static cue => cue.Set)];

    private (AudioCueKind Kind, string Set, int Index)[] Ambience => [.. _audio.Cues.Where(static cue => cue.Bus == AudioBus.Ambient).Select(static cue => (cue.Kind, cue.Set, cue.Index))];

    private BattleUiContext Context(CampaignState campaign, UserOptions? options = null, params string[] others)
    {
        var context = BattleScreenMods.Context(campaign, options: options, others: others);
        context.Layer.Audio = _audio;
        return context;
    }

    /// <summary>A battle under way on the screen, as a loaded one.</summary>
    private BattleUiContext Shown(Arena arena, UserOptions? options = null, params string[] others)
    {
        var context = Context(arena.Campaign, options, others);
        Assert.True(context.Open());
        Run(context);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        return context;
    }

    private static (CampaignState Campaign, BattleState Battle) Landed(bool crash = false)
    {
        var (campaign, _) = Requested(Rules, "UFO_SUITED");
        Started(campaign);
        var battle = Battle(campaign);
        if (crash) foreach (var unit in battle.Units.Where(static unit => unit.OriginalFaction == BattleFaction.Hostile)) unit.Status = BattleUnitStatus.Dead;
        return (campaign, battle);
    }

    private static void Hear(BattleUiContext context, params ICampaignEvent[] events)
    {
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, events));
        Run(context);
    }

    // ---- the sounds ----

    [Theory]
    [InlineData(0, "", "BATTLE.CAT")]
    [InlineData(2, "", "BATTLE2.CAT")]
    [InlineData(2, "disableUnderwaterSounds: true\n", "BATTLE.CAT")]
    public void ASoundOfTheBattleIsHeardFromItsPlaceInTheSetOfTheDepth(int depth, string changes, string set)
    {
        var arena = Duel();
        arena.Battle.Depth = depth;
        var context = BattleScreenMods.Context(arena.Campaign, changes: changes);
        context.Layer.Audio = _audio;
        Assert.True(context.Open());
        Run(context);
        var screen = Assert.IsType<BattlescapeState>(context.Screens.Top);
        var angle = screen.Map.SoundAngle(3);
        Hear(context, new BattleSoundHeard(new BattleSound(7, null)), new BattleSoundHeard(new BattleSound(8, 3)));
        Assert.NotEqual(Map.MiddleAngle, angle);
        Assert.Equal([new(AudioCueKind.Sound, set, 7, AudioBus.Effects, Map.MiddleAngle, AudioCueOutcome.Muted), new AudioCue(AudioCueKind.Sound, set, 8, AudioBus.Effects, angle, AudioCueOutcome.Muted)],
            _audio.Cues.Where(static cue => cue.Kind == AudioCueKind.Sound));
    }

    [Fact]
    public void TheInventoryBeforeTheBattleIsHeardInTheSetOfTheDepthToo()
    {
        var (campaign, battle) = Landed();
        battle.Depth = 1;
        var context = Context(campaign);
        Assert.True(context.Open());
        Press(context, Enter);
        Assert.IsType<InventoryState>(context.Screens.Top);
        // The items that are put down.
        Press(context, unchecked((uint)context.Layer.Keys["keyInvClear"]));
        Assert.Equal(("BATTLE2.CAT", AudioBus.Effects, Map.MiddleAngle), (_audio.Cues[^1].Set, _audio.Cues[^1].Bus, _audio.Cues[^1].Angle));
    }

    /// <summary><c>InventoryState::btnUnloadClick</c> takes the surface's drop (<c>getSoundByDepth(0, Mod::ITEM_DROP)</c>), the Shift click's unload the depth's.</summary>
    [Theory]
    [InlineData(true, "BATTLE.CAT")]
    [InlineData(false, "BATTLE2.CAT")]
    public void TheUnloadButtonIsHeardAsOnTheSurfaceAndTheShiftClickInTheSetOfTheDepth(bool button, string set)
    {
        var arena = Duel();
        (arena.Battle.Phase, arena.Battle.Depth) = (BattlePhase.Inventory, 1);
        // The other hand is free for the clip.
        foreach (var item in arena.Battle.InventoryOf(arena.Soldier).Where(static item => item.Slot == "STR_LEFT_HAND").ToArray()) arena.Battle.RemoveItem(item);
        arena.Battle.SelectedUnitId = arena.Soldier.Id;
        arena.Battle.MarkChanged();
        var context = Context(arena.Campaign);
        Assert.True(context.Open());
        Run(context);
        var screen = Assert.IsType<InventoryState>(context.Screens.Top);
        // The gun in the right hand.
        ClickAt(30, 60, button ? InputKeyModifiers.None : InputKeyModifiers.Shift);
        Assert.Equal(button, screen.Items.HeldItem is not null);
        if (button) ClickAt(screen.UnloadButton.X + 5, screen.UnloadButton.Y + 5, InputKeyModifiers.None);
        Assert.Null(screen.Items.HeldItem);
        Assert.Equal(set, Assert.Single(_audio.Cues, static cue => cue.Kind == AudioCueKind.Sound && cue.Set.StartsWith("BATTLE", StringComparison.Ordinal)).Set);

        void ClickAt(int x, int y, InputKeyModifiers keys)
        {
            var press = ScreenHarness.LayerPress(context.Layer, x, y);
            context.Screens.HandleInput(GameInputEvent.PointerMotion(0, 0, press.X, press.Y, 1, 1, 0));
            context.Layer.Modifiers = keys;
            context.Screens.HandleInput(press);
            context.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
            context.Layer.Modifiers = InputKeyModifiers.None;
        }
    }

    /// <summary>Before the first turn no battlescape is on the stack: the inventory alone wants its sounds.</summary>
    [Fact]
    public void ASoundThatIsReadyOverTheInventoryBeforeTheBattleIsHeard()
    {
        var (campaign, _) = Landed();
        var loads = new Held();
        using var audio = new AudioService(static () => new Device(), loads: loads);
        var context = Context(campaign);
        context.Layer.Audio = audio;
        audio.SetContent(new SoundLibrary(context.Layer.Content.LoadSoundSets(UserOptions.Defaults)), RuntimeInterfaceSounds.Default);
        Assert.True(context.Open());
        Press(context, Enter);
        Assert.IsType<InventoryState>(context.Screens.Top);
        Assert.DoesNotContain(context.Layer.Screens!.States, static state => state is BattlescapeState);
        Press(context, unchecked((uint)context.Layer.Keys["keyInvClear"]));
        loads.Run();
        audio.Update();
        // No set has any sound here: one that is looked for is missing, not dropped.
        Assert.Equal(AudioCueOutcome.Missing, Assert.Single(audio.Cues, static cue => cue.Set == "BATTLE.CAT").Outcome);
    }

    /// <summary>A sound that has to be loaded first is not heard over what follows the battle; one of a window that is closed since is.</summary>
    [Theory]
    [InlineData(false, AudioCueOutcome.Missing)]
    [InlineData(true, AudioCueOutcome.Dropped)]
    public void ASoundThatIsReadyAfterTheBattleIsDropped(bool over, AudioCueOutcome outcome)
    {
        var arena = Areas();
        (arena.Battle.AmbienceRandom, arena.Battle.CurrentAmbienceDelay) = ([4], 1);
        var loads = new Held();
        using var audio = new AudioService(static () => new Device(), loads: loads);
        var context = Context(arena.Campaign);
        context.Layer.Audio = audio;
        // No set has any sound here: one that is looked for is missing.
        audio.SetContent(new SoundLibrary(context.Layer.Content.LoadSoundSets(UserOptions.Defaults)), RuntimeInterfaceSounds.Default);
        Assert.True(context.Open());
        Run(context);
        ((BattlescapeState)context.Screens.Top!).Animate();
        context.PlaySound!(new BattleSoundCue(7, Map.MiddleAngle));
        Press(context, AbortKey);
        if (over)
        {
            Press(context, Enter);
            Assert.IsType<DebriefingState>(context.Screens.Top);
        }
        loads.Run();
        audio.Update();
        Assert.Equal([(4, AudioBus.Ambient, outcome), (7, AudioBus.Effects, outcome)],
            audio.Cues.Where(static cue => cue.Kind == AudioCueKind.Sound && cue.Set == "BATTLE.CAT").Select(static cue => (cue.Index, cue.Bus!.Value, cue.Outcome)));
    }

    // ---- the music ----

    [Theory]
    [InlineData("", "GMTACTIC")]
    [InlineData("GMOWN", "GMOWN")]
    public void ALoadedBattlePlaysItsMusicOrTheUsualOne(string music, string played)
    {
        foreach (var options in new[] { UserOptions.Defaults, Late })
        {
            var arena = Duel();
            arena.Battle.Music = music;
            var context = Context(arena.Campaign, options);
            var before = Music.Length;
            _audio.PlayMusic("BEFORE");
            Assert.True(context.Open());
            // The constructor plays it, or with the option the first init, when the screen is the top.
            Assert.Equal(options == Late ? ["BEFORE"] : ["BEFORE", played], Music.Skip(before));
            Run(context);
            Assert.Equal(["BEFORE", played], Music.Skip(before));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBattlesMusicBeginsWithTheInventoryOrAfterItWithTheOption(bool late)
    {
        var (campaign, battle) = Landed();
        battle.Music = "GMOWN";
        var context = Context(campaign, late ? Late : null);
        Assert.True(context.Open());
        Run(context);
        var briefing = Assert.Single(Music);
        Assert.NotEqual("GMOWN", briefing);
        Press(context, Enter);
        Assert.IsType<InventoryState>(context.Screens.Top);
        Assert.Equal(late ? [briefing] : [briefing, "GMOWN"], Music);
        Press(context, Escape);
        // The battlescape is initialised when the turn's screen above it has closed.
        ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Equal(late ? [briefing] : [briefing, "GMOWN"], Music);
        Press(context, Escape);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal([briefing, "GMOWN"], Music);
    }

    /// <summary>The inventory of a mod with music of its own keeps it: the battlescape was made before it.</summary>
    [Fact]
    public void WhatTheInventoryPlaysGoesOnInTheBattle()
    {
        var (campaign, _) = Landed();
        var context = Context(campaign);
        Assert.True(context.Open());
        Press(context, Enter);
        _audio.PlayMusic("INVENTORY");
        Press(context, Escape);
        Press(context, Escape);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal("INVENTORY", Music[^1]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ACrashWithoutAnAlienLeftPlaysTheBattlesMusicWithItsWindow(bool late, bool another)
    {
        var (campaign, battle) = Landed(crash: true);
        battle.Music = "GMOWN";
        var context = Context(campaign, late ? Late : null);
        Assert.True(context.Open());
        Run(context);
        if (another) campaign.Execute(new ConfirmBriefing());
        Press(context, Enter);
        Assert.IsType<AliensCrashState>(context.Screens.Top);
        Assert.Equal(late ? [] : ["GMOWN"], Music.Skip(1));
    }

    [Theory]
    [InlineData(BattlePhase.Inventory)]
    [InlineData(BattlePhase.InProgress)]
    public void ABattleThatAnotherPlayerConfirmedPlaysItsMusicWhereItIs(BattlePhase phase)
    {
        var (campaign, battle) = Landed();
        battle.Music = "GMOWN";
        var context = Context(campaign);
        Assert.True(context.Open());
        Run(context);
        campaign.Execute(new ConfirmBriefing());
        if (phase == BattlePhase.InProgress) campaign.Execute(new StartFirstTurn());
        Press(context, Enter);
        Assert.Equal((phase, 2, "GMOWN"), (battle.Phase, Music.Length, Music[^1]));
    }

    /// <summary>OptionsBaseState::restart, which only the OK comes to: Cancel gives the interface the saved options and leaves the music.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyTheOptionsOkPlaysTheBattlesMusicAgain(bool late)
    {
        var options = late ? Late : UserOptions.Defaults;
        var context = Shown(Duel(), options);
        var screen = (BattlescapeState)context.Screens.Top!;
        _audio.PlayMusic("OTHER");
        screen.Init();
        Assert.Equal(["GMTACTIC", "OTHER"], Music);
        context.Layer.Ui.Apply(options);
        screen.Init();
        Assert.Equal(["GMTACTIC", "OTHER"], Music);
        screen.Remake();
        screen.Init();
        Assert.Equal(["GMTACTIC", "OTHER", "GMTACTIC"], Music);
        _audio.PlayMusic("OTHER");
        screen.Init();
        Assert.Equal("OTHER", Music[^1]);
    }

    [Fact]
    public void TheNextStageHasItsOwnMusicAndAmbience()
    {
        var arena = Areas("ABORT_STAGE");
        (arena.Battle.Music, arena.Battle.Ambience, arena.Battle.AmbientVolume) = ("GMFIRST", 5, 1.2);
        var context = Shown(arena);
        KillByXcom(arena.Alien);
        Press(context, EndTurnKey);
        for (var guard = 0; guard < 20 && context.Screens.Top is not BriefingState; guard++) Press(context, ' ');
        Assert.IsType<BriefingState>(context.Screens.Top);
        Assert.Equal((AudioCueKind.Stop, "", 0), Ambience[^1]);
        Assert.Null(_audio.AmbientVolume);
        var stage = Battle(arena.Campaign);
        (stage.Music, stage.Ambience, stage.AmbientVolume, stage.Depth) = ("GMSECOND", 6, 0.3, 1);
        Press(context, Enter);
        Assert.Equal(("GMFIRST", "GMSECOND"), (Music[0], Music[^1]));
        Press(context, Escape);
        Press(context, Escape);
        Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.Equal((AudioCueKind.Loop, "BATTLE2.CAT", 6), Ambience[^1]);
        Assert.Equal(0.3, _audio.AmbientVolume);
    }

    // ---- the ambience ----

    [Fact]
    public void TheTerrainsSoundIsAskedForEachTimeTheBattlescapeIsTheTopAndStopsWithTheBattle()
    {
        var arena = Areas();
        // The delay of random sounds that it does not have.
        (arena.Battle.Ambience, arena.Battle.AmbientVolume, arena.Battle.Depth, arena.Battle.CurrentAmbienceDelay) = (5, 0.8, 1, 1);
        var context = Shown(arena);
        ((BattlescapeState)context.Screens.Top!).Animate();
        Assert.Equal([(AudioCueKind.Loop, "BATTLE2.CAT", 5)], Ambience);
        Assert.Equal(0.8, _audio.AmbientVolume);
        Press(context, AbortKey);
        Assert.Single(Ambience);
        Press(context, Escape);
        Assert.Equal(2, Ambience.Length);
        Press(context, AbortKey);
        Press(context, Enter);
        Assert.IsType<DebriefingState>(context.Screens.Top);
        Assert.Equal((AudioCueKind.Stop, "", 0), Ambience[^1]);
        Assert.Single(Ambience, static cue => cue.Kind == AudioCueKind.Stop);
        Assert.Null(_audio.AmbientVolume);
    }

    [Fact]
    public void TheTerrainsRandomSoundsComeAfterTheSavedDelayAndThenAfterOnesOfTheClientsOwn()
    {
        var arena = Areas();
        var battle = arena.Battle;
        (battle.AmbienceRandom, battle.MinimumAmbienceRandomDelay, battle.MaximumAmbienceRandomDelay, battle.CurrentAmbienceDelay, battle.AmbientVolume, battle.Depth) = ([11, 12, 13], 1, 2, 3, 0.7, 1);
        var context = Shown(arena);
        // The first draw is the delay, 10 to 20 steps, the second the sound.
        var draws = new ScriptedDraws(12, 2, 0, 0);
        context.Seedless = draws;
        var screen = (BattlescapeState)context.Screens.Top!;
        Assert.Empty(Ambience);
        Assert.Equal(0.7, _audio.AmbientVolume);
        Steps(2, 0);
        Steps(1, 1);
        Assert.Equal((AudioCueKind.Sound, "BATTLE2.CAT", 13), Ambience[^1]);
        Steps(11, 1);
        // New options are no new battle.
        context.Layer.Ui.Apply(UserOptions.Defaults);
        screen.Init();
        Steps(1, 2);
        Assert.Equal(11, Ambience[^1].Index);
        Assert.Equal([(10, 20, 12), (0, 2, 2), (10, 20, 10), (0, 2, 0)], draws.Calls);
        // The host's own stays as it was saved.
        Assert.Equal(3, battle.CurrentAmbienceDelay);
        Press(context, AbortKey);
        Press(context, Enter);
        Assert.IsType<DebriefingState>(context.Screens.Top);
        // The last one is heard to its end.
        Assert.Equal(2, Ambience.Length);
        Assert.Null(_audio.AmbientVolume);

        void Steps(int count, int heard)
        {
            for (var step = 0; step < count; step++) screen.Animate();
            Assert.Equal(heard, Ambience.Length);
        }
    }

    [Fact]
    public void TheHostTellsEveryPlayerTheMusicAndTheAmbience()
    {
        var battle = Duel().Battle;
        (battle.Music, battle.Ambience, battle.AmbientVolume, battle.AmbienceRandom) = ("GMOWN", 5, 1.2, [6, 7]);
        (battle.MinimumAmbienceRandomDelay, battle.MaximumAmbienceRandomDelay, battle.CurrentAmbienceDelay) = (3, 4, 35);
        foreach (var faction in new[] { BattleFaction.Player, BattleFaction.Hostile })
        {
            var told = battle.Overview(new BattleViewer(faction));
            Assert.Equal(("GMOWN", 5, 1.2, 3, 4, 35), (told.Music, told.Ambience.Loop, told.Ambience.Volume, told.Ambience.MinimumDelay, told.Ambience.MaximumDelay, told.Ambience.CurrentDelay));
            Assert.Equal([6, 7], told.Ambience.Random);
        }
    }

    /// <summary>Runs what is queued only when it is told to.</summary>
    internal sealed class Held : TaskScheduler
    {
        private readonly Queue<Task> _loads = new();

        public void Run()
        {
            while (_loads.TryDequeue(out var load)) TryExecuteTask(load);
        }

        protected override void QueueTask(Task task) => _loads.Enqueue(task);

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => TryExecuteTask(task);

        protected override IEnumerable<Task> GetScheduledTasks() => _loads;
    }

    internal sealed class Device : IAudioDevice
    {
        public IAudioOutput Output => NullAudioOutput.Instance;

        public bool HasFailed => false;

        public void Dispose()
        {
        }
    }
}
