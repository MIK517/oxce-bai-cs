using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Geoscape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>Phase 8 branch 4 S15: <c>ExtendedBattlescapeLinksState</c> over the battlescape, and the briefing that is read again in the battle (<c>BriefingState</c> with <c>infoOnly</c>).</summary>
public sealed partial class BattlescapePlayTests
{
    private static ExtendedBattlescapeLinksState OpenLinks(Playing play)
    {
        play.Click(play.Screen.LayersButton);
        var window = Assert.IsType<ExtendedBattlescapeLinksState>(play.Top);
        // The window has to grow before it takes a click.
        for (var guard = 0; guard < 100 && window.Surfaces.Any(static surface => surface.Hidden); guard++) play.Tick();
        return window;
    }

    private static UserOptions Linked(params (string Id, string Value)[] more) => With([("oxceLinks", "true"), .. more]);

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, true)]
    public void TheLinksOfTheBattlescapeAreLaidOutAsInTheReference(bool large, bool debug, bool replaced)
    {
        using var play = new Playing(mods, Armed(), Linked(("oxceFatFingerLinks", large ? "true" : "false"), ("debug", debug ? "true" : "false"), ("oxceReplaceNotesLink", replaced ? "true" : "false")));
        var window = OpenLinks(play);
        string[] texts =
        [
            "STR_OK", "STR_TOGGLE_TOUCH_BUTTONS", "STR_TOGGLE_NIGHT_VISION", "STR_TOGGLE_PERSONAL_LIGHTING", "STR_TOGGLE_BRIGHTNESS", "STR_HIT_LOG", "STR_BRIEFING",
            replaced ? "STR_NO_EXPERIENCE_YET" : "STR_NOTES", "STR_SELECT_MUSIC_TRACK", debug ? "STR_TOGGLE_DEBUG_MODE" : "STR_MULTI_LEVEL_VIEW",
        ];
        (int, int, int, int)[] places = large
            ? [(161, 154, 116, 25), (44, 50, 116, 25), (161, 50, 116, 25), (44, 76, 116, 25), (161, 76, 116, 25), (44, 102, 116, 25), (161, 102, 116, 25), (44, 128, 116, 25), (161, 128, 116, 25), (44, 154, 116, 25)]
            : [(50, 167, 220, 12), .. Enumerable.Range(0, 9).Select(static place => (50, 50 + 13 * place, 220, 12))];
        var (dx, dy) = ((play.Context.Layer.BaseWidth - 320) / 2, (play.Context.Layer.BaseHeight - 200) / 2);
        Assert.Equal([(32, 10, 256, 180), (50, 33, 220, 17), .. places], window.Surfaces.Select(surface => (surface.X - dx, surface.Y - dy, surface.Width, surface.Height)));
        Assert.Equal(["STR_EXTENDED_LINKS", .. texts], window.Surfaces.Skip(1).Select(static surface => surface is TextButton button ? button.Content : ((Text)surface).Content));
        Assert.All(window.Surfaces, static surface => Assert.True(surface.Visible));
        Assert.Equal((TextHorizontalAlign.Center, true, false, WindowPopup.Both), (window.Title.Align, window.Title.HighContrast, window.IsScreen, window.Window.Popup));
        Assert.Same(play.Context.Layer.Content.GetFont("FONT_BIG"), window.Title.Font);
        Assert.Same(play.Context.Layer.Content.GetSurface("TAC00.SCR"), window.Window.Background);
        play.Click(window.Ok);
        Assert.Same(play.Screen, play.Top);
    }

    [Fact]
    public void EachLinkOfTheBattlescapeClosesTheWindowAndDoesWhatItSays()
    {
        var (play, sent) = Listed(Armed(), Linked());
        using var _ = play;
        var (screen, map) = (play.Screen, play.Screen.Map);
        play.Click(OpenLinks(play).TouchButtons);
        Assert.Equal((screen, true, true), (play.Top, screen.CtrlButton.Visible, play.Context.Layer.Ui.TouchButtons));
        play.Click(OpenLinks(play).TouchButtons);
        Assert.Equal((false, false), (screen.CtrlButton.Visible, play.Context.Layer.Ui.TouchButtons));

        play.Click(OpenLinks(play).NightVision);
        Assert.Equal((screen, new BattleMapVision(true, 0)), (play.Top, map.Vision));
        play.Click(OpenLinks(play).Brightness);
        Assert.Equal((screen, new BattleMapVision(false, 1)), (play.Top, map.Vision));

        sent.Clear();
        play.Click(OpenLinks(play).PersonalLights);
        Assert.Same(screen, play.Top);
        Assert.IsType<SetPersonalLight>(Assert.Single(sent, static command => command is SetPersonalLight));

        play.Context.HitLog.BeginTurn("");
        play.Click(OpenLinks(play).TurnDiary);
        Assert.Equal(["STR_HIT_LOG_NEW_TURN"], RowsOf(Assert.IsType<TurnDiaryState>(play.Top).List));
        play.Key("keyCancel");
        play.Click(OpenLinks(play).Briefing);
        Assert.IsType<BriefingState>(play.Top);
        play.Key("keyOk");
        Assert.Same(screen, play.Top);

        play.Click(OpenLinks(play).Notes);
        Assert.Equal((screen, InventoryState.NotesCode), (play.Top, play.Warning));
        play.Click(OpenLinks(play).Music);
        Assert.IsType<SelectMusicTrackState>(play.Top);
        play.Key("keyCancel");
        Assert.Same(screen, play.Top);
        play.Click(OpenLinks(play).Last);
        Assert.Equal((screen, true, (uint)play.Arena.Battle.Map.Height), (play.Top, map.Camera.ShowAllLayers, screen.LayerNumber.Value));
    }

    /// <summary>SMT_BATTLESCAPE: opened from the battle, the track window has the battle's place and the palette of its depth.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTrackWindowOfTheBattlescapeIsTheBattles(bool key)
    {
        var arena = Armed();
        arena.Battle.Depth = 2;
        using var play = new Playing(mods, arena, Linked());
        if (key) play.Key("keySelectMusicTrack");
        else play.Click(OpenLinks(play).Music);
        var window = Assert.IsType<SelectMusicTrackState>(play.Top);
        var content = play.Context.Layer.Content;
        Assert.NotEqual(content.GetPalette("PAL_BATTLESCAPE").Colors[15], content.GetPalette("PAL_BATTLESCAPE_2").Colors[15]);
        Assert.Equal((52, content.GetPalette("PAL_BATTLESCAPE_2").Colors[15]), (window.Window.X - (play.Context.Layer.BaseWidth - 320) / 2, window.Palette[15]));
    }

    [Fact]
    public void TheOptionsChangeWhatTheLinksOpen()
    {
        using var play = new Playing(mods, Armed(), Linked(("debug", "true"), ("oxceReplaceNotesLink", "true"), ("oxceDisableHitLog", "true")));
        play.Click(OpenLinks(play).Last);
        Assert.Equal((play.Screen, false, BattlescapeState.DebugModeCode), (play.Top, play.Screen.Map.Camera.ShowAllLayers, play.Warning));
        play.Click(OpenLinks(play).Notes);
        Assert.IsType<NoExperienceState>(play.Top);
        play.Key("keyCancel");
        play.Click(OpenLinks(play).TurnDiary);
        Assert.Equal("STR_THIS_FEATURE_IS_DISABLED_4", TextOf(play.Top));
    }

    /// <summary>The window asks for no turn, as its button; of what it does only the night vision, the lights and the music ask allowButtons.</summary>
    [Fact]
    public void InAnotherSidesTurnTheLinksDoWhatNeedsNoTurn()
    {
        var (play, sent) = Listed(Armed(), Linked());
        using var _ = play;
        play.Context.HitLog.BeginTurn("");
        play.Hear(new BattleSideChanged(1, BattleFaction.Hostile));
        play.Finish();
        sent.Clear();
        var before = play.Screen.Map.Vision;
        play.Click(OpenLinks(play).NightVision);
        play.Click(OpenLinks(play).PersonalLights);
        play.Click(OpenLinks(play).Music);
        Assert.Equal((play.Screen, before, ""), (play.Top, play.Screen.Map.Vision, play.Warning));
        Assert.DoesNotContain(sent, static command => command is SetPersonalLight);
        play.Click(OpenLinks(play).Brightness);
        Assert.Equal((before.Brightness + 1) % 3, play.Screen.Map.Vision.Brightness);
        play.Click(OpenLinks(play).TurnDiary);
        Assert.IsType<TurnDiaryState>(play.Top);
    }

    // ---- the briefing again ----

    [Fact]
    public void TheBriefingIsReadAgainAtTheGeoscapesResolutionWithTheMissionsLines()
    {
        var arena = Armed();
        (arena.Battle.TargetName, arena.Battle.CraftOrBaseName) = ("UFO-7", "Craft: SHIP-1");
        using var play = new Playing(mods, arena, Linked(("battlescapeScale", "2")));
        var layer = play.Context.Layer;
        var battlescape = (layer.BaseWidth, layer.BaseHeight);
        Assert.NotEqual((320, 200), battlescape);
        foreach (var byKey in new[] { true, false })
        {
            var revision = arena.Battle.Revision;
            if (byKey) play.Key('b', Ctrl);
            else play.Click(OpenLinks(play).Briefing);
            var state = Assert.IsType<BriefingState>(play.Top);
            Assert.Equal((play.Context.Queries.QueryBriefingAgain(byKey), true), (state.Briefing, state.DisablesCutsceneAndMusic));
            Assert.Equal(("UFO-7", "Craft: SHIP-1", (320, 200)), (state.Target.Content, state.Craft.Content, (layer.BaseWidth, layer.BaseHeight)));
            play.Click(state.Ok);
            Assert.Equal((play.Screen, battlescape), (play.Top, (layer.BaseWidth, layer.BaseHeight)));
            Assert.Equal((revision, BattlePhase.InProgress), (arena.Battle.Revision, arena.Battle.Phase));
        }
    }
}
