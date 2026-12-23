using Oxce.Engine;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleClientMovementTests;
using static Oxce.CompatibilityTests.BattlePanicTests;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>
/// Phase 7 branch 6 S26: the battlescape client's turn. The end turn button and key (<see cref="EndTurn"/>), the next-turn screens of the side changes and what happened
/// between them, the replay of a seen alien's walk (and none of an unseen one's), the panic notice, the zero time units button, the deselect key, the pending outcome, and
/// the session client that replays the turns other players end.
/// </summary>
public sealed class BattleClientTurnTests
{
    /// <summary>A decision that walks the unit to a tile with its first think and then idles.</summary>
    private sealed class Walker(BattlePosition to) : IBattleAiDecider
    {
        public void Think(BattleState battle, BattleAiAction action)
        {
            action.Target = action.Actor.RequiredPosition;
            if (action.Number == 1) (action.Type, action.Target) = (BattleActionType.Walk, to);
        }
    }

    private static Arena Alive()
    {
        var arena = Make();
        arena.Alien.Stats = arena.Alien.Stats with { TimeUnits = 60, Stamina = 60, Strength = 200 };
        arena.Alien.TimeUnits = 60;
        arena.Alien.Energy = 60;
        return arena;
    }

    /// <summary>The client of the local player through a session, with the feed it is attached with.</summary>
    private static (SessionHandle Handle, BattleUiContext Context, BattlescapeClient Screen) Attached(Arena arena, CampaignSession? existing = null, Func<string, string>? localize = null,
        IReadOnlyDictionary<string, string>? strings = null, ScreenContext? layer = null)
    {
        var session = existing ?? new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(arena.Campaign);
        var handle = session.Attach(PlayerId.Local);
        var feed = new BattleSessionFeed(handle);
        var ui = CampaignUiSession.ForCampaign(handle, handle, handle);
        var context = new BattleUiContext(ui.Commands, ui.Battle!, layer ?? ScreenHarness.BattleLayer(strings), localize: localize) { Feed = feed };
        Assert.True(context.Open());
        context.Screens.Cycle();
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Assert.True(screen.Model.Select(arena.Soldier.Id));
        screen.Model.Camera.SetViewLevel(0);
        screen.Model.Refresh();
        return (handle, context, screen);
    }

    private static NextTurnState Notice(BattleUiContext context) => ScreenHarness.LayerTop<NextTurnState>(context.Screens);

    /// <summary>A notice's parts (the record's own equality would compare its list by reference).</summary>
    private static void AssertNotice(BattleTurnNotice? actual, int turn, BattleFaction side, bool reinforcements, params BattleEnvironmentLine[] environment)
    {
        Assert.NotNull(actual);
        Assert.Equal((turn, side, reinforcements), (actual.Turn, actual.Side, actual.Reinforcements));
        Assert.Equal(environment, actual.Environment);
    }

    private static GameInputEvent Click(int x, int y, byte button = 1) => GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, button, 1);

    // ---- the end turn button and the screens ----

    [Fact]
    public void TheEndTurnKeyRunsTheAliensTurnAndShowsTheNextTurnScreenOfEachSide()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new Walker(new BattlePosition(18, 10, 0));
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Screens.HandleInput(Key('e'));
        // The aliens' turn started: its screen hides the map, with the turn, the side and the prompt.
        var aliens = Notice(context);
        AssertNotice(aliens.Notice, 1, BattleFaction.Hostile, false);
        Assert.Equal(["STR_OPENXCOM", "STR_TURN 1", "STR_SIDE STR_ALIENS", "STR_PRESS_BUTTON_TO_CONTINUE"], ScreenHarness.NextTurnLines(aliens));
        Assert.True(screen.TurnPlaying);
        // Any key closes it and what the aliens did follows: the soldier sees the alien walk, step by step.
        context.Screens.HandleInput(Key(' '));
        Assert.Same(screen, context.Screens.Top);
        var steps = screen.Replay.Where(static frame => frame.Position is not null).Select(static frame => frame.Position!.Value).ToArray();
        Assert.Equal([new BattlePosition(16, 10, 0), new BattlePosition(17, 10, 0), new BattlePosition(18, 10, 0)], steps);
        Play(screen);
        // Then X-COM's turn: the second screen, then the turn is the player's, with a unit selected.
        Tick(screen);
        var xcom = Notice(context);
        AssertNotice(xcom.Notice, 2, BattleFaction.Player, false);
        Assert.Equal("STR_SIDE STR_XCOM", ScreenHarness.NextTurnLines(xcom)[2]);
        context.Screens.HandleInput(Key(' '));
        Tick(screen);
        Assert.False(screen.TurnPlaying);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        Assert.Equal(arena.Soldier.Id, screen.Model.SelectedUnitId);
        Assert.Equal(new BattlePosition(10, 10, 0), screen.Model.Camera.Center with { Z = 0 });
    }

    /// <summary>A decision that reads the viewer's run progress while the AI thinks, as the frame thread would.</summary>
    private sealed class ProgressReader(Func<BattleAiProgress?> read, Func<BattleAiProgress?> raw, Func<BattleAiProgress?>? hostile = null) : IBattleAiDecider
    {
        public List<(BattleAiProgress? Shown, BattleAiProgress? Raw)> Seen { get; } = [];
        public List<BattleAiProgress?> SeenByHostile { get; } = [];

        public void Think(BattleState battle, BattleAiAction action)
        {
            Seen.Add((read(), raw()));
            if (hostile is not null) SeenByHostile.Add(hostile());
            action.Target = action.Actor.RequiredPosition;
        }
    }

    [Fact]
    public void WhileTheAiTurnRunsOffTheFrameTheClientKeepsItsLastViewWithTheHiddenMovementMessageAndTheTurnIsPlayedWhenItEnds()
    {
        var arena = Alive();
        var scheduler = new ManualSessionScheduler();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler };
        var (handle, context, screen) = Attached(arena, session);
        using var _ = handle;
        BattleAiProgress? raw() => arena.Campaign.GetQuery<IBattleAiProgressQuery>()!.QueryRunProgress();
        // A viewer of the hostile faction, as a second player who holds that side would be (busy, with its snapshot from the submit).
        var progressQuery = arena.Campaign.GetQuery<IBattleAiProgressQuery>();
        var hostileQueries = new BattlePlayerQueries(arena.Campaign.GetQuery<IBattleHostQueries>()!, static () => null, static () => true,
            static () => new BattleViewer(BattleFaction.Hostile), () => progressQuery);
        var reader = new ProgressReader(() => handle.Battle!.QueryRunProgress(), raw, hostileQueries.QueryRunProgress);
        arena.Battle.AiDecider = reader;
        var overview = screen.Model.Overview;
        var before = screen.PresentationRevision;

        context.Screens.HandleInput(Key('e'));

        // The run is queued: the session is busy, the view is the last one, the screen was redrawn once with the message, and input is swallowed.
        Assert.True(handle.Busy);
        Assert.True(screen.Model.EndTurnOpen);
        Assert.Same(overview, screen.Model.Overview);
        Assert.Equal(before + 1, screen.PresentationRevision);
        Assert.Null(handle.Battle!.QueryBattle());
        Assert.Equal(SessionReasons.CommandRunning, handle.Battle.Refusal?.Code);
        Assert.False(screen.Model.Refresh());
        context.Screens.HandleInput(Key('e'));
        Tick(screen);
        Assert.True(screen.Model.EndTurnOpen);
        Assert.Equal(1, scheduler.Pending);
        Assert.Equal(before + 1, screen.PresentationRevision);

        Assert.True(scheduler.RunNext());
        // Finished is not completed: the frame thread's tick completes it and plays the aliens' turn screen.
        Assert.True(handle.Busy);
        Tick(screen);
        Assert.False(handle.Busy);
        Assert.False(screen.Model.EndTurnOpen);
        Assert.Equal(BattleFaction.Hostile, AssertNoticeSide(context));
        // The progress the AI published was readable meanwhile, its counts hidden from X-COM (the number of aliens left is not X-COM's to know).
        var seen = Assert.Single(reader.Seen);
        Assert.Equal(new BattleAiProgress(BattleFaction.Hostile, 1, 0), seen.Raw);
        Assert.Equal(new BattleAiProgress(BattleFaction.Hostile, -1, -1), seen.Shown);
        // A viewer whose faction plays the side is told the counts.
        Assert.Equal(new BattleAiProgress(BattleFaction.Hostile, 1, 0), Assert.Single(reader.SeenByHostile));
    }

    /// <summary>
    /// The frozen view as drawn (<c>Map::draw</c>'s hidden movement branch blits <c>BattlescapeMessage</c> over the map while the battlescape's panel stays): while the
    /// run is open the message band carries STR_HIDDEN_MOVEMENT and STR_THINKING over the last view, every pixel outside it is the frame from before the end turn, and
    /// the band is gone once the run ends.
    /// </summary>
    [Fact]
    public void TheFrozenViewDrawsTheHiddenMovementMessageOverTheLastFrameOnlyWhileTheRunIsOpen()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new ProgressReader(static () => null, static () => null);
        var scheduler = new ManualSessionScheduler();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = scheduler };
        var (handle, context, screen) = Attached(arena, session);
        using var _ = handle;
        const int bandTop = 80, bandBottom = 150;
        static bool InBand(int x, int y) => x < BattlescapeClient.MapWidth && y is >= bandTop and < bandBottom;
        static byte[] Band(BattlescapeClient drawn) =>
            [.. Enumerable.Range(bandTop, bandBottom - bandTop).SelectMany(y => Enumerable.Range(0, BattlescapeClient.MapWidth).Select(x => drawn.Frame.GetPixel(x, y)))];
        var before = screen.Frame.Pixels.ToArray();
        var width = screen.Frame.Width;
        // The last view has the map in the band too (the alien's arena is drawn there), so a missing message would leave it as it was.
        Assert.Contains(Band(screen), static pixel => pixel != BattleUiContext.Color.Frame);

        context.Screens.HandleInput(Key('e'));

        Assert.True(screen.Model.EndTurnOpen);
        var frozen = screen.Frame.Pixels.ToArray();
        // Outside the band: the frame from before, the map and the panel alike.
        for (var index = 0; index < frozen.Length; index++)
            if (!InBand(index % width, index / width))
                Assert.True(before[index] == frozen[index], $"pixel ({index % width}, {index / width}) changed outside the message");
        // The band: the message's background with the two lines in their colours (the localizer's keys are drawn as given).
        var band = Band(screen);
        byte[] bandBefore = [.. before.Where((_, index) => InBand(index % width, index / width))];
        Assert.NotEqual(bandBefore, band);
        // The message's background hides the map above and below the lines; each line has its text (no progress line: none was published yet).
        byte[] Rows(int top, int bottom) => [.. Enumerable.Range(top, bottom - top).SelectMany(y => Enumerable.Range(0, BattlescapeClient.MapWidth).Select(x => screen.Frame.GetPixel(x, y)))];
        Assert.All(Rows(bandTop, 92), static pixel => Assert.Equal(BattleUiContext.Color.Frame, pixel));
        Assert.All(Rows(120, bandBottom), static pixel => Assert.Equal(BattleUiContext.Color.Frame, pixel));
        // Each line is its text in its colour group where Map::draw's message puts it: STR_HIDDEN_MOVEMENT orange at 92, STR_THINKING white at 106.
        var expected = new IndexedSurface(screen.Frame.Width, screen.Frame.Height);
        context.Font.DrawText(expected, context.Localize("STR_HIDDEN_MOVEMENT"), 16, 92, BattleUiContext.Color.Orange);
        context.Font.DrawText(expected, context.Localize("STR_THINKING"), 16, 106, BattleUiContext.Color.White);
        var glyphs = 0;
        for (var y = 92; y < 120; y++)
            for (var x = 0; x < BattlescapeClient.MapWidth; x++)
                if (expected.GetPixel(x, y) is var glyph and not 0)
                {
                    glyphs++;
                    Assert.True(glyph == screen.Frame.GetPixel(x, y), $"pixel ({x}, {y}) is not the message's text");
                }
        Assert.True(glyphs > 0);
        // A tick while the run is open keeps the same frame.
        Tick(screen);
        Assert.Equal(frozen, screen.Frame.Pixels.ToArray());

        Assert.True(scheduler.RunNext());
        Tick(screen);

        // The run is over: the screen's own frame no longer carries the message.
        Assert.False(screen.Model.EndTurnOpen);
        Assert.Equal(bandBefore, Band(screen));
    }

    [Fact]
    public void ATurnRunOnTheThreadSchedulerEndsAsTheInlineRunDoesAndTheTurnIsPlayedAsBefore()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new Walker(new BattlePosition(18, 10, 0));
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = new ThreadSessionScheduler() };
        var (handle, context, screen) = Attached(arena, session);
        using var _ = handle;

        context.Screens.HandleInput(Key('e'));
        // The worker is waited for with the session's own call (no clock, no polling); the frame's tick then takes the completed run.
        Assert.Null(session.WaitForRun());
        Tick(screen);

        Assert.False(screen.Model.EndTurnOpen);
        Assert.False(handle.Busy);
        AssertNotice(Notice(context).Notice, 1, BattleFaction.Hostile, false);
        context.Screens.HandleInput(Key(' '));
        var steps = screen.Replay.Where(static frame => frame.Position is not null).Select(static frame => frame.Position!.Value).ToArray();
        Assert.Equal([new BattlePosition(16, 10, 0), new BattlePosition(17, 10, 0), new BattlePosition(18, 10, 0)], steps);
    }

    private static BattleFaction AssertNoticeSide(BattleUiContext context) => Notice(context).Notice.Side;

    [Fact]
    public void AnAliensWalkOutOfSightIsNotReplayed()
    {
        var arena = Alive();
        arena.Stand(arena.Alien, 29, 29, 6);
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        arena.Battle.AiDecider = new Walker(new BattlePosition(28, 29, 0));
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Screens.HandleInput(Key('e'));
        Assert.Equal(new BattlePosition(28, 29, 0), arena.Alien.RequiredPosition);
        // The walk reached the battle, not the viewer: its steps are in no event and no frame, and the screens still come.
        Assert.DoesNotContain(screen.Model.LastEvents, static raised => raised is UnitStepped or UnitWalkEnded);
        Assert.Equal(BattleFaction.Hostile, Notice(context).Notice.Side);
        context.Screens.HandleInput(Key(' '));
        Assert.Empty(screen.Replay);
        Tick(screen);
        Assert.Equal(BattleFaction.Player, Notice(context).Notice.Side);
    }

    [Fact]
    public void ThePanicNoticeIsTheLocalizedGenderedInfoboxLineWithTheUnitsNameAndCentresTheCamera()
    {
        var strings = new Dictionary<string, string>
        {
            ["STR_HAS_PANICKED_MALE"] = "{0}\nhas Panicked",
            ["STR_HAS_PANICKED_FEMALE"] = "{0}\nhas Panicked (she)",
            ["STR_HAS_GONE_BERSERK_MALE"] = "{0}\nhas gone Berserk",
            ["STR_HAS_GONE_BERSERK_FEMALE"] = "{0}\nhas gone Berserk (she)",
            ["STR_SECTOID"] = "Sectoid",
        };
        string Localize(string key) => strings.GetValueOrDefault(key, key);
        var frames = BattleReplay.From(
        [
            new UnitPanicked(7, false, true) { UnitType = "STR_SECTOID" }, new UnitPanicked(8, true, false) { UnitType = "STR_SECTOID" },
            new UnitPanicked(9, false, false) { Gender = 1 }, new UnitPanicked(10, true, false) { Gender = 1, Name = "Ann", Position = new(3, 4, 1) },
        ], Localize);
        // The reference's infobox has no "flees": the flight is not part of the message. An alien is named by its localized type; a soldier by its name, or its ID when no campaign named it.
        Assert.Equal(["Sectoid has Panicked", "Sectoid has gone Berserk", "Unit 9 has Panicked (she)", "Ann has gone Berserk (she)"], frames.Select(static frame => frame.Text));
        Assert.Equal([7, 8, 9, 10], frames.Select(static frame => frame.UnitId));
        Assert.All(frames, static frame => Assert.True(frame.Infobox && !frame.NeedsOk));
        Assert.Equal([null, null, null, new BattlePosition(3, 4, 1)], frames.Select(static frame => frame.CenterOn));
        // The infobox keeps the language's line break: InfoboxState shows the name and "has panicked" on two centred lines.
        Assert.Equal("Sectoid\nhas Panicked", frames[0].InfoboxText);
        // Without a localizer the keys stand in for the strings.
        Assert.Equal("Unit 7 STR_HAS_PANICKED_MALE", BattleReplay.From([new UnitPanicked(7, false, false)])[0].Text);
    }

    [Fact]
    public void AnUnseenUnitsPanicIsAPauseOrNothingUnderNoAlienPanicMessages()
    {
        ICampaignEvent[] panics =
        [
            new UnitPanicked(-1, false, false) { UnitType = "STR_SECTOID", Seen = false, SoundPlayed = true, Position = new(1, 2, 0) },
            new UnitPanicked(-1, true, false) { UnitType = "STR_SECTOID", Seen = false, Position = new(1, 2, 0) },
            new UnitPanicked(7, false, false) { UnitType = "STR_SECTOID", Position = new(1, 2, 0) },
        ];
        // The option is off: the reference shows every panic, and centres on it.
        var shown = BattleReplay.From(panics);
        Assert.Equal(3, shown.Count);
        Assert.All(shown, static frame => Assert.Equal((true, new BattlePosition(1, 2, 0)), (frame.InfoboxText.Length != 0, frame.CenterOn)));
        // On: an unseen unit with a sound is an empty infobox (a pause) with the camera left alone; one without is nothing.
        var hidden = BattleReplay.From(panics, hideUnseenPanics: true);
        Assert.Equal([(-1, "", null), (7, "STR_SECTOID STR_HAS_PANICKED_MALE", new BattlePosition(1, 2, 0))],
            hidden.Select(static frame => (frame.UnitId, frame.InfoboxText, frame.CenterOn)));
        Assert.All(hidden, static frame => Assert.True(frame.Infobox));
        Assert.Equal(2, Assert.Single(BattleTurnPlan.From(panics, hideUnseenPanics: true)).Frames.Count);
    }

    [Fact]
    public void ACasualtysNoticeIsAnInfoboxWithAnOkButtonButForAKilledSoldiers()
    {
        var frames = BattleReplay.From(
        [
            new UnitCasualtyNoticed(1, BattleCasualtyNotice.FatalWound) { Name = "Ann", Gender = 1 },
            new UnitCasualtyNoticed(2, BattleCasualtyNotice.Unconscious) { UnitType = "STR_TANK" },
            new UnitCasualtyNoticed(3, BattleCasualtyNotice.Killed) { Name = "Bob" },
        ], static key => key == "STR_HAS_DIED_FROM_A_FATAL_WOUND_FEMALE" ? "{0}\ndied" : key);
        Assert.Equal([("Ann\ndied", true), ("STR_TANK STR_HAS_BECOME_UNCONSCIOUS_MALE", true), ("Bob STR_HAS_BEEN_KILLED_MALE", false)],
            frames.Select(static frame => (frame.InfoboxText, frame.NeedsOk)));
        Assert.All(frames, static frame => Assert.True(frame.Infobox && frame.CenterOn is null));
    }

    [Fact]
    public void TheReplayWaitsUnderTheFatalWoundsInfoboxUntilItsButton()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
            [new UnitDied(arena.Soldier.Id, -1), new UnitCasualtyNoticed(arena.Soldier.Id, BattleCasualtyNotice.FatalWound) { Name = "Ann" }]));
        Tick(screen);
        Tick(screen);
        Tick(screen);
        var box = ScreenHarness.LayerTop<InfoboxOKState>(context.Screens);
        Assert.Equal("Ann STR_HAS_DIED_FROM_A_FATAL_WOUND_MALE", box.Title.Content);
        context.Screens.HandleInput(Key(' '));
        Assert.Same(box, ScreenHarness.LayerTop<InfoboxOKState>(context.Screens));
        context.Screens.HandleInput(Key(13));
        Assert.Same(screen, context.Screens.Top);
    }

    [Fact]
    public void TheNextTurnScreenTakesTheBattlesDepthMapColourAndVersionAndItsBackgroundChangesAtXcomsTurns()
    {
        var arena = Alive();
        arena.Battle.Depth = 2;
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.VersionDisplay = "7.5";
        context.HiddenMovementBackgroundChangeFrequency = 2;
        var draws = new ScriptedDraws(1, 0, 1);
        context.Seedless = draws;
        var content = ScreenHarness.PublicContent;
        NextTurnState Open(int turn, BattleFaction side)
        {
            screen.OpenNextTurn(new BattleTurnNotice(turn, side, [], false));
            var state = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
            context.Screens.HandleInput(Key(' '));
            return state;
        }
        // The battle's first background is drawn when it is first shown; only X-COM's turns that are multiples of the frequency change it.
        var first = Open(2, BattleFaction.Hostile);
        Assert.Same(content.GetSurface("BACK_HARNESS"), first.Window.Background);
        Assert.Equal((2, 15), (screen.Model.Overview!.Depth, (int)first.Background.Buffer!.GetPixel(0, 0)));
        Assert.Equal(content.GetPalette("PAL_BATTLESCAPE_2").Colors[15], first.Palette[15]);
        Assert.Same(content.GetSurface("BACK_HARNESS"), Open(3, BattleFaction.Player).Window.Background);
        Assert.Same(content.GetSurface("TAC00.SCR"), Open(4, BattleFaction.Player).Window.Background);
        Assert.Same(content.GetSurface("TAC00.SCR"), Open(4, BattleFaction.Hostile).Window.Background);
        Assert.Same(content.GetSurface("BACK_HARNESS"), Open(6, BattleFaction.Player).Window.Background);
        context.HiddenMovementBackgroundChangeFrequency = 0;
        Assert.Same(content.GetSurface("BACK_HARNESS"), Open(8, BattleFaction.Player).Window.Background);
        Assert.Equal([(0, 1, 1), (0, 1, 0), (0, 1, 1)], draws.Calls);
        // A mod without the list has TAC00.SCR, with no draw.
        var plain = ScreenHarness.RestyledContent;
        Assert.Empty(plain.HiddenMovementBackgrounds);
        var (other, bare, map) = Attached(Alive(), layer: ScreenHarness.BattleLayer(content: plain));
        using var second = other;
        bare.HiddenMovementBackgroundChangeFrequency = 1;
        bare.Seedless = draws;
        map.OpenNextTurn(new BattleTurnNotice(9, BattleFaction.Player, [], false));
        Assert.Same(plain.GetSurface("TAC00.SCR"), ScreenHarness.LayerTop<NextTurnState>(bare.Screens).Window.Background);
        Assert.Equal(3, draws.Calls.Count);
    }

    [Fact]
    public void TheNextTurnScreenShowsTheEnviroEffectsMapColourAndTheMastersVersion()
    {
        var arena = BattleScenario.Duel(more: static rules => BattleTestSupport.Replaced(rules, "    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n    mapBackgroundColor: 33\n"));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        var (handle, context, screen) = Attached(arena, strings: new Dictionary<string, string> { ["STR_OPENXCOM"] = "OXCE {0}" });
        using var _ = handle;
        context.VersionDisplay = "7.5";
        screen.OpenNextTurn(new BattleTurnNotice(2, BattleFaction.Player, [], false));
        var state = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Equal((33, "OXCE 7.5"), ((int)state.Background.Buffer!.GetPixel(0, 0), state.Title.Content));
    }

    [Fact]
    public void EveryWindowTheBattlescapeOpensTakesThePaletteOfTheBattlesDepth()
    {
        var arena = Alive();
        arena.Battle.Depth = 2;
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        var deep = ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE_2").Colors[15];
        Assert.NotEqual(ScreenHarness.PublicContent.GetPalette("PAL_BATTLESCAPE").Colors[15], deep);
        void Windowed<T>(uint close) where T : ScreenState
        {
            for (var guard = 0; guard < 10 && context.Screens.Top == screen; guard++) Tick(screen);
            Assert.Equal(deep, ScreenHarness.LayerTop<T>(context.Screens).Palette[15]);
            // The window is a state above the battlescape's, drawn over its frame, and shows the game's cursor.
            Assert.Same(screen, Assert.IsType<LegacyLoopState>(context.Layer.Screens!.States[^2]).Client);
            context.Screens.Cycle();
            Assert.Equal((typeof(T) != typeof(NextTurnState), true), (context.Layer.Screens.LegacyFrame, context.Layer.Screens.Cursor.Visible));
            context.Screens.HandleInput(Key(close));
            Assert.Same(screen, context.Screens.Top);
        }
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
            [new NextTurnScreenPushed(3, BattleFaction.Player), new UnitPanicked(arena.Alien.Id, false, false), new UnitCasualtyNoticed(arena.Soldier.Id, BattleCasualtyNotice.Unconscious) { Name = "Ann" }, new EndMissionConfirmationAsked(2)]));
        Windowed<NextTurnState>(13);
        Windowed<InfoboxState>(13);
        Windowed<InfoboxOKState>(13);
        Windowed<ConfirmEndMissionState>(27);
        context.Screens.HandleInput(Key(BattlescapeClient.AbortKey));
        Windowed<AbortMissionState>(27);
    }

    [Fact]
    public void TheBattlescapeHidesUnseenPanicsUnderTheOptionInATurnsRunAndInACommandsReplay()
    {
        UnitPanicked Unseen(bool sound) => new(-1, false, false) { UnitType = "STR_SECTOID", Seen = false, SoundPlayed = sound, Position = new(17, 9, 0) };
        foreach (var hide in new[] { false, true })
        {
            var arena = Alive();
            var (handle, context, screen) = Attached(arena);
            using var _ = handle;
            context.HideUnseenPanics = hide;
            context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [Unseen(false), Unseen(true)]));
            for (var guard = 0; guard < 10 && context.Screens.Top == screen; guard++) Tick(screen);
            Assert.Equal(hide ? [""] : ["STR_SECTOID STR_HAS_PANICKED_MALE", "STR_SECTOID STR_HAS_PANICKED_MALE"], screen.Replay.Select(static frame => frame.InfoboxText));
            Assert.Equal(hide ? "" : "STR_SECTOID STR_HAS_PANICKED_MALE", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content);

            var own = Alive();
            var commanded = new BattleUiContext(new AddedEvents<KneelUnit>(own.Campaign, Unseen(false), Unseen(true)),
                BattlePlayerQueries.ForViewer(own.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), ScreenHarness.BattleLayer())
            { HideUnseenPanics = hide };
            Assert.True(commanded.Open());
            var battlescape = Assert.IsType<BattlescapeClient>(commanded.Screens.Top);
            Assert.True(battlescape.Model.Select(own.Soldier.Id));
            commanded.Screens.HandleInput(Key(BattlescapeClient.KneelKey));
            Assert.Equal(hide ? 1 : 2, battlescape.Replay.Count(static frame => frame.Infobox));
        }
    }

    /// <summary>The campaign's commands, with events added to the result of one kind.</summary>
    private sealed class AddedEvents<T>(ICampaignCommandTarget inner, params ICampaignEvent[] added) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            var result = inner.Execute(command);
            return command is T ? new CampaignCommandResult([.. result.Events, .. added]) : result;
        }
    }

    [Fact]
    public void ThePlayersCameraCentresOnAPanickingUnitWhenItsFramePlays()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena, localize: static key => key == "STR_HAS_PANICKED_MALE" ? "{0} flattened" : key,
            strings: new Dictionary<string, string> { ["STR_HAS_PANICKED_MALE"] = "{0}{NEWLINE}panics" });
        // The infobox is the layer's window and takes the layer's string, line break and all; the legacy screens' strings are flattened.
        using var _ = handle;
        screen.Model.Camera.CenterOn(new BattlePosition(25, 25, 0));
        Assert.Equal(new BattlePosition(25, 25, 0), screen.Model.Camera.Center with { Z = 0 });
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
            [new NextTurnScreenPushed(3, BattleFaction.Player), new UnitPanicked(-1, false, false) { UnitType = "STR_SECTOID", Seen = false, Position = new(17, 9, 0) }]));
        Tick(screen);
        context.Screens.HandleInput(Key(' '));
        Tick(screen);
        Assert.Equal("STR_SECTOID panics", screen.Message);
        // Where it was when it panicked, though the player sees no unit there (the run goes on and it may have moved since).
        Assert.Equal(new BattlePosition(17, 9, 0), screen.Model.Camera.Center);
        // The panic's InfoboxState opens on the layer over the battlescape, with the line; a press closes it and the battlescape shows again.
        Assert.Equal("STR_SECTOID\npanics", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content);
        Assert.True(context.Layer.Screens!.LegacyFrame);
        context.Screens.HandleInput(Key(' '));
        Assert.Same(screen, context.Screens.Top);
    }

    [Fact]
    public void TheFatalWoundsWindowARunAsksForOpensOnceTheRunHasBeenShown()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        // X-COM's turn starts and a death at its start leaves only wounded soldiers: battleAutoEnd's requestEndTurn asks for the window.
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
            [new BattleSideChanged(3, BattleFaction.Player), new NextTurnScreenPushed(3, BattleFaction.Player), new EndMissionConfirmationAsked(2)]));
        Tick(screen);
        Notice(context);
        context.Screens.HandleInput(Key(' '));
        Tick(screen);
        Tick(screen);
        Assert.False(screen.TurnPlaying);
        ScreenHarness.LayerTop<ConfirmEndMissionState>(context.Screens);
    }

    [Fact]
    public void TheFatalWoundsWindowAnotherPlayersCommandAskedForDoesNotOpenHere()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        // Another player ended the turn and was asked: the batch opens no turn of this viewer's, so its OK must not end one.
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new UnitKneeled(arena.Alien.Id, true, 0), new EndMissionConfirmationAsked(2)]));
        Tick(screen);
        Assert.NotEmpty(screen.Replay);
        for (var guard = 0; guard < 20; guard++)
        {
            Tick(screen);
            Assert.Same(screen, context.Screens.Top);
        }
        Assert.False(screen.TurnPlaying);
        Assert.False(screen.Replaying);
    }

    [Fact]
    public void APressDuringAReplaySkipsNoPanicsInfobox()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
            [new NextTurnScreenPushed(3, BattleFaction.Player), new UnitKneeled(arena.Alien.Id, true, 0), new UnitPanicked(arena.Alien.Id, false, false),
                new UnitPanicked(arena.Alien.Id, true, false)]));
        Tick(screen);
        context.Screens.HandleInput(Key(' '));
        Assert.True(screen.Replaying);
        // handlePanickingUnit always pushes its infobox: a press plays up to the first panic and opens it.
        context.Screens.HandleInput(Key(' '));
        Assert.Contains("STR_HAS_PANICKED_MALE", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content, StringComparison.Ordinal);
        Assert.Equal(2, screen.ReplayPlayed);
        context.Screens.HandleInput(Key(' '));
        Assert.Same(screen, context.Screens.Top);
        // The next press opens the second one, the berserk's.
        context.Screens.HandleInput(Key(' '));
        Assert.Contains("STR_HAS_GONE_BERSERK_MALE", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content, StringComparison.Ordinal);
        Assert.False(screen.Replaying);
    }

    [Fact]
    public void ATurnRunIsCutIntoItsScreensAndTheEventsBetweenThem()
    {
        ICampaignEvent[] run =
        [
            new UnitKneeled(3, false, 0), new BattleSideChanged(4, BattleFaction.Hostile),
            // What the end of X-COM's turn did after the side change (a blast, a death) comes before the screen the reference pushes at the end of endTurn.
            new UnitKneeled(9, true, 0),
            new NextTurnScreenPushed(4, BattleFaction.Hostile), new EnvironmentalConditionApplied(BattleFaction.Hostile, "STR_FIRE", 12),
            new EnvironmentalConditionApplied(BattleFaction.Neutral, "STR_GAS", 3), new ReinforcementsArrived(4, ScreenHarness.WaveBriefing), new UnitPanicked(5, false, false),
            new BattleSideChanged(4, BattleFaction.Neutral), new BattleSideChanged(5, BattleFaction.Player), new NextTurnScreenPushed(5, BattleFaction.Player),
        ];
        var steps = BattleTurnPlan.From(run);
        // The end of X-COM's own turn first (the kneel, then the blast after the side change), then the aliens' screen with its lines and what followed it; the neutral side has
        // no screen (the rules raise none: no battle is over).
        Assert.Equal(3, steps.Count);
        Assert.Null(steps[0].Notice);
        Assert.Equal(2, steps[0].Frames.Count);
        AssertNotice(steps[1].Notice, 4, BattleFaction.Hostile, true, new(BattleFaction.Hostile, "STR_FIRE", 12), new(BattleFaction.Neutral, "STR_GAS", 3));
        Assert.Same(ScreenHarness.WaveBriefing, steps[1].Notice!.ReinforcementBriefing);
        Assert.Equal(["Unit 5 STR_HAS_PANICKED_MALE"], steps[1].Frames.Select(static frame => frame.Text));
        AssertNotice(steps[2].Notice, 5, BattleFaction.Player, false);
        Assert.Null(steps[2].Notice!.ReinforcementBriefing);
        // A first-turn wave's briefing comes without the alert: the button shows, the alert line does not.
        var first = BattleTurnPlan.From([new NextTurnScreenPushed(0, BattleFaction.Player), new ReinforcementsArrived(0, ScreenHarness.WaveBriefing, Alert: false)]);
        Assert.Equal((false, ScreenHarness.WaveBriefing), (first[0].Notice!.Reinforcements, first[0].Notice!.ReinforcementBriefing));
        // A battle that is over shows the neutral side's screen too (the rules push NextTurnState at its start when the battle is complete).
        var over = BattleTurnPlan.From([.. run.Take(9), new NextTurnScreenPushed(4, BattleFaction.Neutral), .. run.Skip(9)]);
        Assert.Equal<BattleFaction?>([null, BattleFaction.Hostile, BattleFaction.Neutral, BattleFaction.Player], over.Select(static each => each.Notice?.Side));
        // A run the end check finished before NextTurnState (a turn limit, a destroyed objective) has no screen at the side change: the pending outcome follows the change.
        var limit = BattleTurnPlan.From([new UnitKneeled(3, false, 0), new BattleSideChanged(21, BattleFaction.Player), new BattleOutcomePending(true, false, 0)]);
        Assert.Null(Assert.Single(limit).Notice);
    }

    [Fact]
    public void TheNextTurnScreenShowsTheTurnLimitTheMessagesAndTheReinforcementAlert()
    {
        var arena = Alive();
        var context = new BattleUiContext(arena.Campaign, BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), ScreenHarness.BattleLayer());
        arena.Battle.TurnLimit = 20;
        Assert.True(context.Open());
        var battlescape = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        context.Model.Refresh();
        battlescape.OpenNextTurn(new BattleTurnNotice(7, BattleFaction.Hostile, [new(BattleFaction.Hostile, "STR_FIRE", 12), new(BattleFaction.Neutral, "", 3)], true));
        var layer = context.Layer.Screens!;
        var screen = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        // NextTurnState over the battlescape: the alert comes first; a condition with no message adds no line; the limit follows the turn.
        Assert.Equal(["STR_REINFORCEMENTS_ALERT", "STR_OPENXCOM", "STR_TURN 7/20", "STR_SIDE STR_ALIENS", "STR_PRESS_BUTTON_TO_CONTINUE", "STR_FIRE"], ScreenHarness.NextTurnLines(screen));
        // The condition's message in its colour; the turn line is far from the limit, so it keeps the window's colour, not the alert's.
        Assert.Equal(12, screen.Message2.Color);
        Assert.NotEqual(screen.Reinforcements.Color, screen.Turn.Color);
        // The map's message y of the battlescape's 320x200 base: the window at the top.
        Assert.Equal(0, screen.Window.Y);
        // Map::getMessageY on a taller base: the 200-high message centred in the 400 - 56 above the interface's icons (the fixture's icons element).
        (context.Layer.Display!.BaseWidth, context.Layer.Display.BaseHeight) = (320, 400);
        context.Layer.Display.ResetDisplay();
        Assert.Equal(72, BattleUiContext.MessageY(context.Layer));
        Assert.Equal(50, BattleUiContext.MessageY(400, 100));
        (context.Layer.Display.BaseWidth, context.Layer.Display.BaseHeight) = (320, 200);
        context.Layer.Display.ResetDisplay();
        // The next turn screen is a full screen: the battlescape is not drawn, and the frame is the base resolution's.
        Assert.False(layer.LegacyFrame);
        Assert.Equal((320, 200), (context.Screens.Frame.Width, context.Screens.Frame.Height));
        // The release of the click that ended the turn does not close it, nor a key repeat; a press does, and the battlescape shows again.
        context.Screens.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerReleased, 0, 0, 5, 5, 1, 1));
        Assert.Same(screen, context.Screens.Top);
        context.Screens.HandleInput(Key('x') with { IsRepeat = true });
        Assert.Same(screen, context.Screens.Top);
        context.Screens.HandleInput(Click(5, 5));
        Assert.Same(battlescape, context.Screens.Top);
        // Within three turns of the limit the turn line takes the warning colour, the alert's (NextTurnState: turnLimit - turn <= 3).
        battlescape.OpenNextTurn(new BattleTurnNotice(17, BattleFaction.Hostile, [], true));
        var warned = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Equal(warned.Reinforcements.Color, warned.Turn.Color);
    }

    [Fact]
    public void TheTellMeMoreButtonOfAWaveWithABriefingOpensItAndDoesNotCloseTheScreen()
    {
        var arena = Alive();
        var context = new BattleUiContext(arena.Campaign, BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), ScreenHarness.BattleLayer());
        Assert.True(context.Open());
        var battlescape = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        context.Model.Refresh();
        battlescape.OpenNextTurn(new BattleTurnNotice(3, BattleFaction.Hostile, [], true, ScreenHarness.WaveBriefing));
        var layer = context.Layer.Screens!;
        var screen = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.True(screen.BriefingButton.Visible);
        // A click on the button (in the 640x400 frame, mapped back to the layer) does not close the screen: the wave's briefing opens, custom and for information only.
        var button = ScreenHarness.LayerPress(context.Layer, screen.BriefingButton.X + 2, screen.BriefingButton.Y + 2);
        context.Screens.HandleInput(button);
        context.Screens.HandleInput(button with { Kind = GameInputEventKind.PointerReleased });
        var briefing = ScreenHarness.LayerTop<BriefingState>(context.Screens);
        Assert.Equal(("STR_WAVE", "STR_WAVE_BRIEFING", "ALPHA", false, false),
            (briefing.Title.Content, briefing.Description.Content, briefing.Target.Content, briefing.Craft.Visible, briefing.DisablesCutsceneAndMusic));
        // Its OK returns to the screen and starts nothing; the next press closes the screen.
        context.Screens.HandleInput(Key(13));
        Assert.Same(screen, layer.Top);
        context.Screens.HandleInput(Click(600, 380));
        Assert.Same(battlescape, context.Screens.Top);
        // A screen with no briefing has no such button: the same click closes it.
        battlescape.OpenNextTurn(new BattleTurnNotice(3, BattleFaction.Hostile, [], true));
        Assert.False(ScreenHarness.LayerTop<NextTurnState>(context.Screens).BriefingButton.Visible);
        context.Screens.HandleInput(button);
        Assert.Same(battlescape, context.Screens.Top);
    }

    [Fact]
    public void TheButtonOnThePanelEndsTheTurnWithALeftClickOnly()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new Walker(arena.Alien.RequiredPosition);
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Screens.HandleInput(Click(520, 260, 3));
        Assert.Equal(BattleFaction.Player, arena.Battle.Side);
        context.Screens.HandleInput(Click(460, 260, 3));
        Assert.Equal(1, arena.Battle.Turn);
        context.Screens.HandleInput(Click(460, 260));
        Assert.Equal(BattleFaction.Hostile, Notice(context).Notice.Side);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        Assert.True(screen.TurnPlaying);
    }

    [Fact]
    public void AnEndTurnTheRulesRefuseShowsItsCodeAndPlaysNothing()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        arena.Battle.Side = BattleFaction.Hostile;
        context.Screens.HandleInput(Key('e'));
        Assert.NotEqual("", screen.Message);
        Assert.False(screen.TurnPlaying);
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal((BattleFaction.Hostile, 1), (arena.Battle.Side, arena.Battle.Turn));
    }

    // ---- the autosave and the pending outcome ----

    [Fact]
    public void TheAutosaveTheEndTurnCommandAsksForReachesTheHost()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new Walker(arena.Alien.RequiredPosition);
        arena.Battle.Turn = 4;
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        List<object?> tops = [];
        context.AutosaveRequested = () => tops.Add(context.Screens.Top);
        context.Screens.HandleInput(Key('e'));
        // Turn 5 is X-COM's start with the autosave frequency of 5. The aliens' turn is shown first, and nothing is asked for yet.
        Assert.Equal((BattleFaction.Player, 5), (arena.Battle.Side, arena.Battle.Turn));
        AssertNotice(Notice(context).Notice, 4, BattleFaction.Hostile, false);
        Assert.Empty(tops);
        context.Screens.HandleInput(Key(' '));
        Play(screen);
        Assert.Empty(tops);
        Tick(screen);
        // NextTurnState::close sets the save and BattlescapeState::init opens it: over the battlescape, below X-COM's screen.
        AssertNotice(Notice(context).Notice, 5, BattleFaction.Player, false);
        Assert.Same(screen, Assert.Single(tops));
        context.Screens.HandleInput(Key(' '));
        Tick(screen);
        Assert.False(screen.TurnPlaying);
        Assert.Single(tops);
    }

    [Fact]
    public void ABattleOverAtTheTurnsEndIsFinishedIntoTheDebriefingOnceTheTurnHasBeenShown()
    {
        var arena = Alive();
        arena.Alien.Status = BattleUnitStatus.Dead;
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Screens.HandleInput(Key('e'));
        // The last alien is dead: the end check records the outcome, which the screen keeps.
        Assert.NotNull(screen.Outcome);
        Assert.Equal(arena.Battle.PendingOutcome!.Value.Count, screen.Outcome!.Count);
        Assert.Equal(arena.Battle.PendingOutcome.Value.SaveAborted, screen.Outcome.SaveAborted);
        while (ScreenHarness.IsLayerTop<NextTurnState>(context.Screens)) context.Screens.HandleInput(Key(' '));
        Tick(screen);
        // The turn has been shown: the client sent FinishBattle and the debriefing took the battlescape's place; the battle is gone.
        Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
        Assert.Equal(1, context.Screens.Count);
        Assert.Null(context.Queries.QueryBattle());
    }

    [Fact]
    public void ATurnLimitOrADestroyedObjectiveEndsTheBattleBeforeTheNextTurnScreenSoNoScreenIsShownForIt()
    {
        foreach (var limit in new[] { true, false })
        {
            var arena = Alive();
            arena.Battle.AiDecider = new Walker(arena.Alien.RequiredPosition);
            if (limit) arena.Battle.TurnLimit = 1;
            else (arena.Battle.ObjectiveType, arena.Battle.ObjectiveCount, arena.Battle.ObjectivesDestroyed) = (14, 1, 1);
            var (handle, context, screen) = Attached(arena);
            using var _ = handle;
            context.Screens.HandleInput(Key('e'));
            // The turn limit is passed only at the end of the neutral side's turn, after the aliens' screen; a destroyed objective is found at the end of X-COM's own turn.
            var shown = new List<(int, BattleFaction)>();
            for (var guard = 0; guard < 20 && (ScreenHarness.IsLayerTop<NextTurnState>(context.Screens) || screen.TurnPlaying); guard++)
            {
                if (ScreenHarness.IsLayerTop<NextTurnState>(context.Screens))
                {
                    shown.Add((Notice(context).Notice.Turn, Notice(context).Notice.Side));
                    context.Screens.HandleInput(Key(' '));
                }
                Play(screen);
                Tick(screen);
            }
            (int, BattleFaction)[] expected = limit ? [(1, BattleFaction.Hostile)] : [];
            Assert.Equal(expected, shown);
            Assert.NotNull(screen.Outcome);
            Assert.False(screen.TurnPlaying);
            Assert.Equal(limit ? 2 : 1, arena.Battle.Turn);
        }
    }

    // ---- the zero time units button and the deselect key ----

    [Fact]
    public void TheZeroTimeUnitsKeyAndRightClickClearTheSelectedUnitsTimeUnits()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        Assert.True(arena.Soldier.TimeUnits > 0);
        var revision = arena.Battle.Revision;
        context.Screens.HandleInput(Key('z'));
        Assert.Equal(0, arena.Soldier.TimeUnits);
        Assert.NotEqual(revision, arena.Battle.Revision);
        Assert.Equal(0, screen.Model.SelectedUnit!.TimeUnits);
        Assert.Contains(screen.Model.LastEvents, static raised => raised is TimeUnitsCleared);
        arena.Soldier.TimeUnits = 9;
        // The button answers the right click, the Delete key is the reference's key.
        context.Screens.HandleInput(Click(530, 260, 3));
        Assert.Equal(0, arena.Soldier.TimeUnits);
        arena.Soldier.TimeUnits = 9;
        context.Screens.HandleInput(Key(0x7f));
        Assert.Equal(0, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void TheZeroTimeUnitsCommandIsRefusedOffTurnForAnUnknownUnitAndChangesNothing()
    {
        var arena = Alive();
        var before = (arena.Battle.Revision, arena.Soldier.TimeUnits);
        Assert.Equal("battle.selection-unit-unknown", Blocked(arena.Campaign.Execute(new ClearTimeUnits(9999))));
        arena.Battle.Side = BattleFaction.Hostile;
        Assert.NotEqual("", Blocked(arena.Campaign.Execute(new ClearTimeUnits(arena.Soldier.Id))));
        Assert.Equal(before, (arena.Battle.Revision, arena.Soldier.TimeUnits));
        arena.Battle.Side = BattleFaction.Player;
        // An alien is no unit of the side on turn.
        Assert.NotEqual("", Blocked(arena.Campaign.Execute(new ClearTimeUnits(arena.Alien.Id))));
        var done = arena.Campaign.Execute(new ClearTimeUnits(arena.Soldier.Id));
        Assert.Equal(new TimeUnitsCleared(arena.Soldier.Id), done.Events[0]);
        Assert.Equal(0, Assert.Single(Assert.IsType<BattleUnitsChanged>(done.Events[1]).Units).Values!.TimeUnits);
        Assert.Equal(2, done.Events.Count);
    }

    private static string Blocked(CampaignCommandResult result) => Assert.IsType<CampaignActionBlocked>(Assert.Single(result.Events)).Code;

    [Fact]
    public void TheDeselectKeyIsNextAndStopByListOrderAndEscapeIsTheOptionsMenusNotADeselect()
    {
        var (handle, context, screen, far, soldier) = ThreeSoldiers();
        using (handle)
        {
            Assert.Equal(soldier.Id, screen.Model.SelectedUnitId);
            context.Screens.HandleInput(Key('\\'));
            // btnNextStopLClick: the unit may not be reselected and the next one in the list is selected, though another stands nearer.
            Assert.Equal(far.Id, screen.Model.SelectedUnitId);
            Assert.True(soldier.DontReselect);
            context.Screens.HandleInput(Key(27));
            Assert.Equal(BattlescapeClient.OptionsCode, screen.Message);
        }
        // The same arena with the by-distance key (btnNextStopMClick) picks the near unit instead: the key above is told apart from it.
        var (otherHandle, otherContext, other, otherFar, _) = ThreeSoldiers();
        using (otherHandle)
        {
            otherContext.Screens.HandleInput(Key('k', InputKeyModifiers.Shift));
            Assert.NotEqual(otherFar.Id, other.Model.SelectedUnitId);
            Assert.Equal(52, other.Model.SelectedUnitId);
        }
    }

    /// <summary>The soldier at (10, 10), the next in the list far away (51) and the one after it (52) next to the soldier.</summary>
    private static (SessionHandle Handle, BattleUiContext Context, BattlescapeClient Screen, BattleUnit Far, BattleUnit Soldier) ThreeSoldiers()
    {
        var arena = Alive();
        var far = new BattleUnit(51, BattleFaction.Player, arena.Soldier.Controller) { Stats = arena.Soldier.Stats, ArmorId = arena.Soldier.ArmorId, ArmorSize = 1, UnitType = arena.Soldier.UnitType, Health = 40 };
        var near = new BattleUnit(52, BattleFaction.Player, arena.Soldier.Controller) { Stats = arena.Soldier.Stats, ArmorId = arena.Soldier.ArmorId, ArmorSize = 1, UnitType = arena.Soldier.UnitType, Health = 40 };
        arena.Battle.AddUnit(far);
        arena.Battle.AddUnit(near);
        arena.Battle.SetTile(far, new BattlePosition(27, 27, 0));
        arena.Battle.SetTile(near, new BattlePosition(11, 10, 0));
        var (handle, context, screen) = Attached(arena);
        return (handle, context, screen, far, arena.Soldier);
    }

    // ---- the turns other players end ----

    [Fact]
    public void ATurnAnotherPlayerEndedIsReplayedFromTheSessionsFeed()
    {
        var arena = Alive();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        var (handle, context, screen) = Attached(arena, session);
        using var _ = handle;
        // The feed keeps what no command of this client caused, and nothing it did itself.
        var feed = context.Feed!;
        feed.OnEvents(new SessionEvents(PlayerId.Local, new SelectUnit(1), [new UnitSelected(1, true)]));
        Assert.Empty(feed.Take());
        var other = new SessionEvents(new PlayerId(1), null,
            [new BattleSideChanged(3, BattleFaction.Player), new NextTurnScreenPushed(3, BattleFaction.Player), new UnitPanicked(arena.Alien.Id, false, false),
                new CampaignSaveRequested(CampaignSaveKind.BattleTurnOne, 3)]);
        var saves = 0;
        context.AutosaveRequested = () => saves++;
        feed.OnEvents(other);
        Tick(screen);
        // X-COM's turn 3 starts: its screen, which hides the map until a key is pressed; the panic follows it.
        AssertNotice(Notice(context).Notice, 3, BattleFaction.Player, false);
        context.Screens.HandleInput(Key(' '));
        Assert.Equal([$"Unit {arena.Alien.Id} STR_HAS_PANICKED_MALE"], screen.Replay.Select(static frame => frame.Text));
        Play(screen);
        // The panic's infobox holds the run until it closes.
        Tick(screen);
        Assert.True(screen.TurnPlaying);
        ScreenHarness.LayerTop<InfoboxState>(context.Screens);
        context.Screens.HandleInput(Key(' '));
        Tick(screen);
        Assert.False(screen.TurnPlaying);
        Assert.Empty(feed.Take());
        // The player who ended the turn asks the host to save, not every client that hears of it.
        Assert.Equal(0, saves);
    }

    [Fact]
    public void WhatTheFeedHeardBeforeTheBattleScreenExistedIsNotReplayedByIt()
    {
        var arena = Alive();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(arena.Campaign);
        using var handle = session.Attach(PlayerId.Local);
        var feed = new BattleSessionFeed(handle);
        // Another player's turn heard on the geoscape (or in an earlier battle), before any battle screen.
        feed.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleSideChanged(3, BattleFaction.Player), new NextTurnScreenPushed(3, BattleFaction.Player)]));
        var ui = CampaignUiSession.ForCampaign(handle, handle, handle);
        var context = new BattleUiContext(ui.Commands, ui.Battle!, ScreenHarness.BattleLayer()) { Feed = feed };
        Assert.True(context.Open());
        var screen = Assert.IsType<BattlescapeClient>(context.Screens.Top);
        Tick(screen);
        Assert.Same(screen, context.Screens.Top);
        Assert.False(screen.TurnPlaying);
        Assert.Empty(feed.Take());
    }

    [Fact]
    public void AnotherPlayersWalkInTheFeedNeitherSelectsNorMovesTheCamera()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        screen.Model.Camera.CenterOn(new BattlePosition(25, 25, 0));
        var revision = arena.Battle.Revision;
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new UnitKneeled(arena.Alien.Id, true, 0)]));
        Tick(screen);
        Assert.Equal(["Kneels (0 TU)"], screen.Replay.Select(static frame => frame.Text));
        Play(screen);
        Tick(screen);
        Assert.False(screen.TurnPlaying);
        // The batch changed nothing of ours: no selection command was sent and the camera stays where the player put it.
        Assert.Equal(revision, arena.Battle.Revision);
        Assert.Equal(new BattlePosition(25, 25, 0), screen.Model.Camera.Center with { Z = 0 });
    }

    [Fact]
    public void KeysAndClicksAreHeldBetweenTheStepsOfATurnRun()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new Walker(new BattlePosition(18, 10, 0));
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Screens.HandleInput(Key('e'));
        context.Screens.HandleInput(Key(' '));
        Play(screen);
        // The aliens' frames are over and X-COM's screen has not been pushed yet: the rules are already in X-COM's turn 2, which no key may end before its screen was shown.
        Assert.True(screen.TurnPlaying);
        Assert.Same(screen, context.Screens.Top);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        context.Screens.HandleInput(Key('e'));
        context.Screens.HandleInput(Click(460, 260));
        context.Screens.HandleInput(Key('z'));
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        Assert.True(arena.Soldier.TimeUnits > 0);
        Assert.Same(screen, context.Screens.Top);
        Tick(screen);
        AssertNotice(Notice(context).Notice, 2, BattleFaction.Player, false);
        context.Screens.HandleInput(Key(' '));
        Tick(screen);
        Assert.False(screen.TurnPlaying);
        // The run is over: the keys act again.
        context.Screens.HandleInput(Key('z'));
        Assert.Equal(0, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void TheZeroTimeUnitsButtonWithNothingSelectedIsASilentNoOp()
    {
        var arena = Alive();
        arena.Battle.SelectedUnitId = null;
        var context = new BattleUiContext(arena.Campaign, BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), ScreenHarness.BattleLayer());
        // No battlescape client is opened (its opening selects a unit): the model alone, with the rules' selection empty.
        context.Model.Refresh();
        Assert.Null(context.Model.SelectedUnitId);
        var revision = arena.Battle.Revision;
        Assert.False(context.Model.ClearTimeUnits());
        Assert.Equal("", context.Model.Message);
        Assert.Equal(revision, arena.Battle.Revision);
    }

    // ---- what the environment and bug hunt show ----

    [Fact]
    public void TheAliensConditionTheRulesRaisedIsOnTheirScreenInItsColourAndBugHuntShowsOnTheBattlescape()
    {
        var arena = BattleEndTurnTests.WithEnviro(BattleEndTurnTests.EnviroOf("STR_HOSTILE", "chancePerTurn: 100, weaponOrAmmo: GRENADE, message: STR_GAS, color: 12"), (false, true, false));
        // The aliens are the AI's here (WithEnviro gives them a second player).
        arena.Alien.Controller = BattleController.Ai;
        arena.Alien.Health = 100;
        arena.Battle.AiDecider = new Walker(arena.Alien.RequiredPosition);
        arena.Battle.BughuntMode = true;
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        Assert.Equal("", screen.BugHuntMessage);
        context.Screens.HandleInput(Key('e'));
        var aliens = Notice(context);
        AssertNotice(aliens.Notice, 1, BattleFaction.Hostile, false, new BattleEnvironmentLine(BattleFaction.Hostile, "STR_GAS", 12));
        Assert.Equal(["STR_OPENXCOM", "STR_TURN 1", "STR_SIDE STR_ALIENS", "STR_PRESS_BUTTON_TO_CONTINUE", "STR_GAS"], ScreenHarness.NextTurnLines(aliens));
        Assert.Equal(12, aliens.Message2.Color);
        context.Screens.HandleInput(Key(' '));
        Play(screen);
        Tick(screen);
        context.Screens.HandleInput(Key(' '));
        Tick(screen);
        // X-COM's turn started with the mode on: the battlescape says so in its top left corner.
        Assert.Equal("STR_BUG_HUNT_ACTIVATED", screen.BugHuntMessage);
    }
}
