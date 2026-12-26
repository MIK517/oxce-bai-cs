using Oxce.Core.Options;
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
using static Oxce.CompatibilityTests.BattlePanicTests;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>
/// The turns of a battle on the battlescape (Phase 7 branch 6 S26, Phase 8 branch 3): the next-turn screens of the side changes and what the rules raise for them, the infoboxes of panics and
/// casualties, the client while the AI's turn runs, the zero time units and deselect keys, the pending outcome and what the feed heard before the screen existed.
/// </summary>
public sealed class BattleTurnScreenTests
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
    private static (SessionHandle Handle, BattleUiContext Context, BattlescapeState Screen) Attached(Arena arena, CampaignSession? existing = null,
        IReadOnlyDictionary<string, string>? strings = null)
    {
        var session = existing ?? new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(arena.Campaign);
        var handle = session.Attach(PlayerId.Local);
        var feed = new BattleSessionFeed(handle);
        var ui = CampaignUiSession.ForCampaign(handle, handle, handle);
        var content = BattleScreenMods.Shared.Of(arena.Campaign);
        var context = new BattleUiContext(ui.Commands, ui.Battle!, ScreenHarness.BattleLayer(strings, content: content.Presentation)) { Feed = feed, Content = content.Screen };
        Assert.True(context.Open());
        context.Screens.Cycle();
        var screen = Assert.IsType<BattlescapeState>(context.Screens.Top);
        Assert.True(context.Model.Select(arena.Soldier.Id));
        Run(context);
        return (handle, context, screen);
    }

    /// <summary>The next-turn screens alone, over the strings and pictures of <see cref="ScreenHarness.PublicContent"/> or of <paramref name="layer"/>.</summary>
    private static BattleUiContext Bare(Arena arena, ScreenContext? layer = null)
    {
        var context = new BattleUiContext(arena.Campaign, BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer), layer ?? ScreenHarness.BattleLayer());
        context.Model.Refresh();
        return context;
    }

    private static NextTurnState Notice(BattleUiContext context) => ScreenHarness.LayerTop<NextTurnState>(context.Screens);

    /// <summary>A notice's parts (the record's own equality would compare its list by reference).</summary>
    private static void AssertNotice(BattleTurnNotice? actual, int turn, BattleFaction side, bool reinforcements, params BattleEnvironmentLine[] environment)
    {
        Assert.NotNull(actual);
        Assert.Equal((turn, side, reinforcements), (actual.Turn, actual.Side, actual.Reinforcements));
        Assert.Equal(environment, actual.Environment);
    }

    // The defaults of keyBattleEndTurn and keyBattleZeroTUs.
    private const uint EndTurnKey = 8, ZeroKey = 127;

    private static GameInputEvent Click(int x, int y, byte button = 1) => GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, x, y, button, 1);

    // ---- the end turn button and the screens ----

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
    public void WhileTheAiTurnRunsOffTheFrameTheClientKeepsItsLastViewAndTheTurnIsPlayedWhenItEnds()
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
        var overview = context.Model.Overview;

        context.Screens.HandleInput(Key(EndTurnKey));

        // The run is queued: the session is busy, the view is the last one, and input is swallowed.
        Assert.True(handle.Busy);
        Assert.True(context.Model.EndTurnOpen);
        Assert.Same(overview, context.Model.Overview);
        Assert.Null(handle.Battle!.QueryBattle());
        Assert.Equal(SessionReasons.CommandRunning, handle.Battle.Refusal?.Code);
        Assert.False(context.Model.Refresh());
        Press(context, EndTurnKey);
        Assert.True(context.Model.EndTurnOpen);
        Assert.Equal(1, scheduler.Pending);
        Assert.Same(screen, context.Screens.Top);

        Assert.True(scheduler.RunNext());
        // Finished is not completed: the frame thread's tick completes it and plays the aliens' turn screen.
        Assert.True(handle.Busy);
        Run(context);
        Assert.False(handle.Busy);
        Assert.False(context.Model.EndTurnOpen);
        Assert.Equal(BattleFaction.Hostile, AssertNoticeSide(context));
        // The progress the AI published was readable meanwhile, its counts hidden from X-COM (the number of aliens left is not X-COM's to know).
        var seen = Assert.Single(reader.Seen);
        Assert.Equal(new BattleAiProgress(BattleFaction.Hostile, 1, 0), seen.Raw);
        Assert.Equal(new BattleAiProgress(BattleFaction.Hostile, -1, -1), seen.Shown);
        // A viewer whose faction plays the side is told the counts.
        Assert.Equal(new BattleAiProgress(BattleFaction.Hostile, 1, 0), Assert.Single(reader.SeenByHostile));
    }

    [Fact]
    public void ATurnRunOnTheThreadSchedulerEndsAsTheInlineRunDoesAndTheTurnIsPlayedAsBefore()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new Walker(new BattlePosition(18, 10, 0));
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero) { Scheduler = new ThreadSessionScheduler() };
        var (handle, context, screen) = Attached(arena, session);
        using var _ = handle;

        context.Screens.HandleInput(Key(EndTurnKey));
        // The worker is waited for with the session's own call (no clock, no polling); the frame's tick then takes the completed run.
        Assert.Null(session.WaitForRun());
        Run(context);

        Assert.False(context.Model.EndTurnOpen);
        Assert.False(handle.Busy);
        AssertNotice(Notice(context).Notice, 1, BattleFaction.Hostile, false);
        Press(context, ' ');
        Assert.Equal(new BattlePosition(18, 10, 0), screen.Map.Model.Units[arena.Alien.Id].Position);
        AssertNotice(Notice(context).Notice, 2, BattleFaction.Player, false);
    }

    private static BattleFaction AssertNoticeSide(BattleUiContext context) => Notice(context).Notice.Side;

    [Fact]
    public void AnAliensWalkOutOfSightReachesNoClient()
    {
        var arena = Alive();
        arena.Stand(arena.Alien, 29, 29, 6);
        arena.Battle.SetSpotted(arena.Alien, BattleFaction.Player, false);
        arena.Battle.AiDecider = new Walker(new BattlePosition(28, 29, 0));
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        Press(context, EndTurnKey);
        Assert.Equal(new BattlePosition(28, 29, 0), arena.Alien.RequiredPosition);
        // The walk reached the battle, not the viewer: its steps are in no event, and the screens still come.
        Assert.DoesNotContain(context.Model.LastEvents, static raised => raised is UnitStepped or UnitWalkEnded);
        Assert.Equal(BattleFaction.Hostile, Notice(context).Notice.Side);
        Press(context, ' ');
        Assert.DoesNotContain(arena.Alien.Id, screen.Map.Model.Units.Keys);
        Assert.Equal(BattleFaction.Player, Notice(context).Notice.Side);
    }

    private static string Plain(string key) => key;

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
        ICampaignEvent[] panics =
        [
            new UnitPanicked(7, false, true) { UnitType = "STR_SECTOID" }, new UnitPanicked(8, true, false) { UnitType = "STR_SECTOID" },
            new UnitPanicked(9, false, false) { Gender = 1 }, new UnitPanicked(10, true, false) { Gender = 1, Name = "Ann", Position = new(3, 4, 1) },
        ];
        // The reference's infobox has no "flees": the flight is not part of the message. An alien is named by its localized type; a soldier by its name, or its ID when no campaign named it.
        // The infobox keeps the language's line break: InfoboxState shows the name and "has panicked" on two centred lines.
        Assert.Equal([new("Sectoid\nhas Panicked"), new("Sectoid\nhas gone Berserk"), new("Unit 9\nhas Panicked (she)"), new("Ann\nhas gone Berserk (she)", CenterOn: new(3, 4, 1))],
            panics.Select(raised => BattleInfobox.Of(raised, Localize)));
        // Without a localizer the keys stand in for the strings.
        Assert.Equal(new("Unit 7 STR_HAS_PANICKED_MALE"), BattleInfobox.Of(new UnitPanicked(7, false, false), Plain));
        Assert.Null(BattleInfobox.Of(new UnitKneeled(7, true, 0), Plain));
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
        Assert.All(panics, static raised => Assert.Equal((true, new BattlePosition(1, 2, 0)), BattleInfobox.Of(raised, Plain) is var box ? (box!.Text.Length != 0, box.CenterOn) : default));
        // On: an unseen unit with a sound is an empty infobox (a pause) with the camera left alone; one without is nothing.
        Assert.Equal([new(""), null, new("STR_SECTOID STR_HAS_PANICKED_MALE", CenterOn: new(1, 2, 0))], panics.Select(static raised => BattleInfobox.Of(raised, Plain, hideUnseenPanics: true)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheScreenHidesAnUnseenPanicWhenTheOptionSaysSo(bool hides)
    {
        var (handle, context, screen) = Attached(Alive());
        using var _ = handle;
        context.HideUnseenPanics = hides;
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null, [new UnitPanicked(-1, false, false) { UnitType = "STR_SECTOID", Seen = false, Position = new(1, 2, 0) }]));
        Run(context);
        if (hides) Assert.Same(screen, context.Screens.Top);
        else Assert.Contains("STR_HAS_PANICKED_MALE", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content, StringComparison.Ordinal);
    }

    [Fact]
    public void ACasualtysNoticeIsAnInfoboxWithAnOkButtonButForAKilledSoldiers()
    {
        ICampaignEvent[] casualties =
        [
            new UnitCasualtyNoticed(1, BattleCasualtyNotice.FatalWound) { Name = "Ann", Gender = 1 },
            new UnitCasualtyNoticed(2, BattleCasualtyNotice.Unconscious) { UnitType = "STR_TANK" },
            new UnitCasualtyNoticed(3, BattleCasualtyNotice.Killed) { Name = "Bob" },
        ];
        Assert.Equal([new("Ann\ndied", NeedsOk: true), new("STR_TANK STR_HAS_BECOME_UNCONSCIOUS_MALE", NeedsOk: true), new("Bob STR_HAS_BEEN_KILLED_MALE")],
            casualties.Select(static raised => BattleInfobox.Of(raised, static key => key == "STR_HAS_DIED_FROM_A_FATAL_WOUND_FEMALE" ? "{0}\ndied" : key)));
    }

    [Fact]
    public void TheBattleWaitsUnderTheFatalWoundsInfoboxUntilItsButton()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
            [new UnitDied(arena.Soldier.Id, -1), new UnitCasualtyNoticed(arena.Soldier.Id, BattleCasualtyNotice.FatalWound) { Name = "Ann" }]));
        Run(context);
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
        var context = Bare(arena);
        context.VersionDisplay = "7.5";
        context.HiddenMovementBackgroundChangeFrequency = 2;
        var draws = new ScriptedDraws(1, 0, 1);
        context.Seedless = draws;
        var content = ScreenHarness.PublicContent;
        NextTurnState Open(int turn, BattleFaction side)
        {
            context.ShowNextTurn(new BattleTurnNotice(turn, side, [], false));
            var state = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
            context.Screens.HandleInput(Key(' '));
            return state;
        }
        // The battle's first background is drawn when it is first shown; only X-COM's turns that are multiples of the frequency change it.
        var first = Open(2, BattleFaction.Hostile);
        Assert.Same(content.GetSurface("BACK_HARNESS"), first.Window.Background);
        Assert.Equal((2, 15), (context.Model.Overview!.Depth, (int)first.Background.Buffer!.GetPixel(0, 0)));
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
        var bare = Bare(Alive(), ScreenHarness.BattleLayer(content: plain));
        bare.HiddenMovementBackgroundChangeFrequency = 1;
        bare.Seedless = draws;
        bare.ShowNextTurn(new BattleTurnNotice(9, BattleFaction.Player, [], false));
        Assert.Same(plain.GetSurface("TAC00.SCR"), ScreenHarness.LayerTop<NextTurnState>(bare.Screens).Window.Background);
        Assert.Equal(3, draws.Calls.Count);
    }

    [Fact]
    public void TheNextTurnScreenShowsTheEnviroEffectsMapColourAndTheMastersVersion()
    {
        var arena = BattleScenario.Duel(more: static rules => BattleTestSupport.Replaced(rules, "    armorTransformations: {ARMOR: SUIT}\n",
            "    armorTransformations: {ARMOR: SUIT}\n    mapBackgroundColor: 33\n"));
        arena.Battle.EnviroEffectsId = "ENV_SUIT";
        var context = Bare(arena, ScreenHarness.BattleLayer(new Dictionary<string, string> { ["STR_OPENXCOM"] = "OXCE {0}" }));
        context.VersionDisplay = "7.5";
        context.ShowNextTurn(new BattleTurnNotice(2, BattleFaction.Player, [], false));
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
        var deep = context.Layer.Content.GetPalette("PAL_BATTLESCAPE_2").Colors[15];
        Assert.NotEqual(context.Layer.Content.GetPalette("PAL_BATTLESCAPE").Colors[15], deep);
        void Windowed<T>(uint close) where T : ScreenState
        {
            Run(context);
            Assert.Equal(deep, ScreenHarness.LayerTop<T>(context.Screens).Palette[15]);
            // The window is a state above the battlescape's, drawn over its frame, and shows the game's cursor.
            Assert.Same(screen, context.Layer.Screens!.States[^2]);
            context.Screens.Cycle();
            Assert.True(context.Layer.Screens.Cursor.Visible);
            context.Screens.HandleInput(Key(close));
            Assert.Same(screen, context.Screens.Top);
        }
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
            [new NextTurnScreenPushed(3, BattleFaction.Player), new UnitPanicked(arena.Alien.Id, false, false), new UnitCasualtyNoticed(arena.Soldier.Id, BattleCasualtyNotice.Unconscious) { Name = "Ann" }, new EndMissionConfirmationAsked(2)]));
        Windowed<NextTurnState>(13);
        Windowed<InfoboxState>(13);
        Windowed<InfoboxOKState>(13);
        Windowed<ConfirmEndMissionState>(27);
        context.Screens.HandleInput(Key('a'));
        Windowed<AbortMissionState>(27);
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
        Run(context);
        Notice(context);
        Press(context, ' ');
        ScreenHarness.LayerTop<ConfirmEndMissionState>(context.Screens);
    }

    [Fact]
    public void ATurnsScreensHaveWhatTheRulesRaisedForThemAndNothingOfTheOtherSides()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        // What the end of X-COM's turn did after the side change comes before the screen that the reference pushes at the end of endTurn; the neutral side has no screen (the rules raise none:
        // no battle is over).
        context.Feed!.OnEvents(new SessionEvents(new PlayerId(1), null,
        [
            new BattleSideChanged(4, BattleFaction.Hostile), new UnitPanicked(arena.Soldier.Id, true, false),
            new NextTurnScreenPushed(4, BattleFaction.Hostile), new EnvironmentalConditionApplied(BattleFaction.Hostile, "STR_FIRE", 12),
            new EnvironmentalConditionApplied(BattleFaction.Neutral, "STR_GAS", 3), new ReinforcementsArrived(4, ScreenHarness.WaveBriefing), new UnitPanicked(5, false, false),
            new BattleSideChanged(4, BattleFaction.Neutral), new BattleSideChanged(5, BattleFaction.Player), new NextTurnScreenPushed(5, BattleFaction.Player),
        ]));
        Run(context);
        Assert.Contains("BERSERK", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content, StringComparison.Ordinal);
        Press(context, ' ');
        AssertNotice(Notice(context).Notice, 4, BattleFaction.Hostile, true, new(BattleFaction.Hostile, "STR_FIRE", 12), new(BattleFaction.Neutral, "STR_GAS", 3));
        Assert.Same(ScreenHarness.WaveBriefing, Notice(context).Notice.ReinforcementBriefing);
        Press(context, ' ');
        Assert.Equal("Unit 5 STR_HAS_PANICKED_MALE", ScreenHarness.LayerTop<InfoboxState>(context.Screens).Text.Content);
        Press(context, ' ');
        AssertNotice(Notice(context).Notice, 5, BattleFaction.Player, false);
        Assert.Null(Notice(context).Notice.ReinforcementBriefing);
        Press(context, ' ');
        Assert.Same(screen, context.Screens.Top);
        // A first-turn wave's briefing comes without the alert: the button shows, the alert line does not.
        var first = BattleTurnNotice.From(0, BattleFaction.Player, [new ReinforcementsArrived(0, ScreenHarness.WaveBriefing, Alert: false)]);
        Assert.Equal((false, ScreenHarness.WaveBriefing), (first.Reinforcements, first.ReinforcementBriefing));
    }

    [Fact]
    public void TheNextTurnScreenShowsTheTurnLimitTheMessagesAndTheReinforcementAlert()
    {
        var arena = Alive();
        arena.Battle.TurnLimit = 20;
        var context = Bare(arena);
        context.ShowNextTurn(new BattleTurnNotice(7, BattleFaction.Hostile, [new(BattleFaction.Hostile, "STR_FIRE", 12), new(BattleFaction.Neutral, "", 3)], true));
        var layer = context.Layer.Screens!;
        var screen = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        // The alert comes first; a condition with no message adds no line; the limit follows the turn.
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
        // The next turn screen is a full screen of the base resolution.
        Assert.False(layer.LegacyFrame);
        Assert.Equal((320, 200), (context.Screens.Frame.Width, context.Screens.Frame.Height));
        // The release of the click that ended the turn does not close it, nor a key repeat; a press does.
        context.Screens.HandleInput(GameInputEvent.PointerButtonChange(GameInputEventKind.PointerReleased, 0, 0, 5, 5, 1, 1));
        Assert.Same(screen, context.Screens.Top);
        context.Screens.HandleInput(Key('x') with { IsRepeat = true });
        Assert.Same(screen, context.Screens.Top);
        context.Screens.HandleInput(Click(5, 5));
        Assert.Equal(0, context.Screens.Count);
        // Within three turns of the limit the turn line takes the warning colour, the alert's (NextTurnState: turnLimit - turn <= 3).
        context.ShowNextTurn(new BattleTurnNotice(17, BattleFaction.Hostile, [], true));
        var warned = ScreenHarness.LayerTop<NextTurnState>(context.Screens);
        Assert.Equal(warned.Reinforcements.Color, warned.Turn.Color);
    }

    [Fact]
    public void TheTellMeMoreButtonOfAWaveWithABriefingOpensItAndDoesNotCloseTheScreen()
    {
        var arena = Alive();
        var context = Bare(arena);
        context.ShowNextTurn(new BattleTurnNotice(3, BattleFaction.Hostile, [], true, ScreenHarness.WaveBriefing));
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
        Assert.Equal(0, context.Screens.Count);
        // A screen with no briefing has no such button: the same click closes it.
        context.ShowNextTurn(new BattleTurnNotice(3, BattleFaction.Hostile, [], true));
        Assert.False(ScreenHarness.LayerTop<NextTurnState>(context.Screens).BriefingButton.Visible);
        context.Screens.HandleInput(button);
        Assert.Equal(0, context.Screens.Count);
    }

    [Fact]
    public void AnEndTurnTheRulesRefuseLeavesItsCodeInTheModelAndPlaysNothing()
    {
        var arena = Alive();
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        arena.Battle.Side = BattleFaction.Hostile;
        arena.Battle.MarkChanged();
        context.Model.BeginEndTurn();
        Assert.True(context.Model.TryFinishEndTurn(out var ran));
        Assert.False(ran);
        Assert.NotEqual("", context.Model.Message);
        Press(context, EndTurnKey);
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
        Press(context, EndTurnKey);
        // Turn 5 is X-COM's start with the autosave frequency of 5. The aliens' turn is shown first, and nothing is asked for yet.
        Assert.Equal((BattleFaction.Player, 5), (arena.Battle.Side, arena.Battle.Turn));
        AssertNotice(Notice(context).Notice, 4, BattleFaction.Hostile, false);
        Assert.Empty(tops);
        Press(context, ' ');
        // NextTurnState::close sets the save and BattlescapeState::init opens it: over the battlescape, below X-COM's screen.
        AssertNotice(Notice(context).Notice, 5, BattleFaction.Player, false);
        Assert.Same(screen, Assert.Single(tops));
        Press(context, ' ');
        Assert.Same(screen, context.Screens.Top);
        Assert.Single(tops);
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
            var (handle, context, _) = Attached(arena);
            using var attached = handle;
            Press(context, EndTurnKey);
            // The turn limit is passed only at the end of the neutral side's turn, after the aliens' screen; a destroyed objective is found at the end of X-COM's own turn.
            var shown = new List<(int, BattleFaction)>();
            while (ScreenHarness.IsLayerTop<NextTurnState>(context.Screens))
            {
                shown.Add((Notice(context).Notice.Turn, Notice(context).Notice.Side));
                Press(context, ' ');
            }
            (int, BattleFaction)[] expected = limit ? [(1, BattleFaction.Hostile)] : [];
            Assert.Equal(expected, shown);
            Assert.NotNull(arena.Battle.PendingOutcome);
            Assert.Equal(limit ? 2 : 1, arena.Battle.Turn);
            // Once the turn has been shown the client sends FinishBattle and the debriefing takes the battlescape's place; the battle is gone.
            Assert.IsType<BattleDebriefingScreen>(context.Screens.Top);
            Assert.Equal(1, context.Screens.Count);
            Assert.Null(context.Queries.QueryBattle());
        }
    }

    // ---- the zero time units button and the deselect key ----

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
    public void TheDeselectKeyIsNextAndStopByListOrderAndItsMiddleClickByDistance()
    {
        var (handle, context, _, far, soldier) = ThreeSoldiers();
        using (handle)
        {
            Assert.Equal(soldier.Id, context.Model.SelectedUnitId);
            Press(context, '\\');
            // btnNextStopLClick: the unit may not be reselected and the next one in the list is selected, though another stands nearer.
            Assert.Equal(far.Id, context.Model.SelectedUnitId);
            Assert.True(soldier.DontReselect);
        }
        // The same arena with the button's middle click (btnNextStopMClick) picks the near unit instead: the key above is told apart from it.
        var (otherHandle, otherContext, other, otherFar, _) = ThreeSoldiers();
        using (otherHandle)
        {
            var press = ScreenHarness.LayerPress(otherContext.Layer, other.NextStopButton.X + 3, other.NextStopButton.Y + 3) with { PointerButton = 2 };
            otherContext.Screens.HandleInput(press);
            otherContext.Screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
            Run(otherContext);
            Assert.NotEqual(otherFar.Id, otherContext.Model.SelectedUnitId);
            Assert.Equal(52, otherContext.Model.SelectedUnitId);
        }
    }

    /// <summary>The soldier at (10, 10), the next in the list far away (51) and the one after it (52) next to the soldier.</summary>
    private static (SessionHandle Handle, BattleUiContext Context, BattlescapeState Screen, BattleUnit Far, BattleUnit Soldier) ThreeSoldiers()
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
    public void WhatTheFeedHeardBeforeTheBattleScreenExistedIsNotShownByIt()
    {
        var arena = Alive();
        var session = new CampaignSession(arena.Campaign, arena.Campaign, static () => TimeSpan.Zero);
        session.UseCampaign(arena.Campaign);
        using var handle = session.Attach(PlayerId.Local);
        var feed = new BattleSessionFeed(handle);
        // Another player's turn heard on the geoscape (or in an earlier battle), before any battle screen.
        feed.OnEvents(new SessionEvents(new PlayerId(1), null, [new BattleSideChanged(3, BattleFaction.Player), new NextTurnScreenPushed(3, BattleFaction.Player)]));
        var ui = CampaignUiSession.ForCampaign(handle, handle, handle);
        var content = BattleScreenMods.Shared.Of(arena.Campaign);
        var context = new BattleUiContext(ui.Commands, ui.Battle!, ScreenHarness.BattleLayer(content: content.Presentation)) { Feed = feed, Content = content.Screen };
        Assert.True(context.Open());
        var screen = Assert.IsType<BattlescapeState>(context.Screens.Top);
        Run(context);
        Assert.Same(screen, context.Screens.Top);
        Assert.False(screen.IsPlaying);
    }

    [Fact]
    public void KeysDoNothingInATurnThatIsStillShown()
    {
        var arena = Alive();
        arena.Battle.AiDecider = new Walker(new BattlePosition(18, 10, 0));
        var (handle, context, screen) = Attached(arena);
        using var _ = handle;
        Press(context, EndTurnKey);
        context.Screens.HandleInput(Key(' '));
        // The aliens' walk is shown: the rules are already in X-COM's turn 2, which no key may end before its screen was shown.
        context.Screens.Tick(TimeSpan.FromMilliseconds(16));
        Assert.True(screen.IsPlaying);
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        // By default a key only speeds the walk up, and by the option it shows all that was left at once, up to the next screen.
        context.Screens.HandleInput(Key(EndTurnKey));
        Assert.Equal((true, true, BattleFaction.Player, 2), (screen.IsPlaying, context.Layer.Ui.QuickAliens, arena.Battle.Side, arena.Battle.Turn));
        context.Layer.Ui.Apply(UserOptions.Defaults.With(UserOptionCatalog.OthersPlayPressId, "2"));
        context.Screens.HandleInput(Key(EndTurnKey));
        Assert.Equal((BattleFaction.Player, 2), (arena.Battle.Side, arena.Battle.Turn));
        AssertNotice(Notice(context).Notice, 2, BattleFaction.Player, false);
        // The key that closes the screen is not the battlescape's.
        Press(context, ZeroKey);
        Assert.Same(screen, context.Screens.Top);
        Assert.True(arena.Soldier.TimeUnits > 0);
        // The run is over: the keys act again.
        Press(context, ZeroKey);
        Assert.Equal(0, arena.Soldier.TimeUnits);
    }

    [Fact]
    public void TheZeroTimeUnitsButtonWithNothingSelectedIsASilentNoOp()
    {
        var arena = Alive();
        arena.Battle.SelectedUnitId = null;
        // No battlescape is opened (its opening selects a unit): the model alone, with the rules' selection empty.
        var context = Bare(arena);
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
        Assert.Equal("", screen.Debug.Content);
        Press(context, EndTurnKey);
        var aliens = Notice(context);
        AssertNotice(aliens.Notice, 1, BattleFaction.Hostile, false, new BattleEnvironmentLine(BattleFaction.Hostile, "STR_GAS", 12));
        Assert.Equal(["STR_OPENXCOM", "STR_TURN 1", "STR_SIDE STR_ALIENS", "STR_PRESS_BUTTON_TO_CONTINUE", "STR_GAS"], ScreenHarness.NextTurnLines(aliens));
        Assert.Equal(12, aliens.Message2.Color);
        Press(context, ' ');
        Press(context, ' ');
        // X-COM's turn started with the mode on: the battlescape says so in its top left corner.
        Assert.Equal("STR_BUG_HUNT_ACTIVATED", screen.Debug.Content);
    }
}
