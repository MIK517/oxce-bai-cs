using Oxce.Engine.Battlescape;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// Phase 8 branch 4 S17: the windows after the debriefing (<c>CannotReequipState</c>, <c>PromotionsState</c>, <c>CommendationState</c> and <c>CommendationLateState</c> of <c>src/Battlescape</c>) through the
/// screen harness.
/// </summary>
public sealed class AfterDebriefingStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_OK"] = "OK",
        ["STR_KILLS"] = "KILLS {0}",
        ["STR_RACE"] = "SLAYER OF {0}",
        ["STR_SECTOID"] = "SECTOIDS",
        ["STR_ROOKIE"] = "ROOKIE",
        ["STR_A"] = "MEDAL A",
        ["STR_AWARD_0"] = "FIRST",
        ["STR_AWARD_1"] = "SECOND",
    };

    public enum Kind { Reequip, Promotions, Medals, Late }

    private static CommendationAward Medal(string type, string noun = CommendationAward.NoNoun, int level = 0, bool article = false, bool last = false) => new(type, noun, level, "STR_AWARD_" + level, article, last);

    private static CommendedSoldier Soldier(string name, params CommendationAward[] awards) => new(1, name, "STR_ROOKIE", 7, awards);

    private static DebriefingWindowState Create(Kind kind, ScreenContext context, Action closed, Func<string, bool>? isResearched = null, Func<bool>? isBusy = null) => kind switch
    {
        Kind.Reequip => new CannotReequipState(context, [new("STR_GUN", 2, "SHIP", 1)], closed, isResearched, isBusy),
        Kind.Promotions => new PromotionsState(context, [new(1, "Ann", "STR_ROOKIE", "Base A"), new(2, "Bob", "STR_X", "Base B")], closed, isResearched, isBusy),
        Kind.Medals => new CommendationState(context, [Soldier("Ann", Medal("STR_A"))], closed, isResearched, isBusy),
        _ => new CommendationLateState(context, [Soldier("Ann")], closed, isResearched, isBusy),
    };

    private static (ScreenHarness Harness, T State) Show<T>(Func<ScreenContext, T> create)
        where T : ScreenState
    {
        var harness = new ScreenHarness(strings: Strings);
        return (harness, harness.Push(create));
    }

    /// <summary>A window over the screen grows before its button takes a press.</summary>
    private static void Grow(ScreenHarness harness)
    {
        for (var step = 0; step < 30; step++) harness.Advance(20);
    }

    private static (int, int, int, int) Place(Surface surface) => (surface.X, surface.Y, surface.Width, surface.Height);

    private static string[] Rows(TextList list) =>
        [.. Enumerable.Range(0, list.TextRowCount).Select(row => string.Join('|', Enumerable.Range(0, list.CellCount(row)).Select(column => list.GetCellText(row, column).TrimEnd('.'))))];

    private static TextButton OkOf(DebriefingWindowState state) => state switch
    {
        CannotReequipState reequip => reequip.Ok,
        PromotionsState promotions => promotions.Ok,
        MedalWindowState medals => medals.Ok,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    [Theory]
    [InlineData(Kind.Reequip, 130, 133)]
    [InlineData(Kind.Promotions, 135, 138)]
    [InlineData(Kind.Medals, 140, 143)]
    [InlineData(Kind.Late, 146, 148)]
    public void EachWindowIsLaidOutAsInTheReferenceAndLooksByItsCategory(Kind kind, int window, int list)
    {
        var (_, state) = Show(context => Create(kind, context, static () => { }));
        Surface[] expected = state switch
        {
            CannotReequipState s => [s.Window, s.Manufacture, s.Purchase, s.Ok, s.Title, s.Item, s.Quantity, s.Craft, s.Items],
            PromotionsState s => [s.Window, s.Ok, s.Title, s.Name, s.Rank, s.Base, s.Soldiers],
            MedalWindowState s => [s.Window, s.Ok, s.Title, s.Soldiers],
            _ => [],
        };
        Assert.Equal(expected, state.Surfaces);
        (int, int, int, int)[] places = kind switch
        {
            Kind.Reequip => [(0, 0, 320, 200), (10, 178, 128, 14), (144, 178, 128, 14), (278, 178, 34, 14), (50, 8, 220, 32), (10, 50, 142, 9), (152, 50, 88, 9), (218, 50, 74, 9), (8, 58, 288, 112)],
            Kind.Promotions => [(0, 0, 320, 200), (16, 176, 288, 16), (10, 8, 300, 17), (16, 32, 114, 9), (130, 32, 90, 9), (220, 32, 80, 9), (8, 40, 288, 128)],
            _ => [(0, 0, 320, 200), (16, 176, 288, 16), (10, 8, 300, 16), (8, 32, 288, 128)],
        };
        Assert.Equal(places, state.Surfaces.Select(Place));
        Assert.Equal((window, list), (((Window)state.Surfaces[0]).Color, ((TextList)state.Surfaces[^1]).Color));
        Assert.Equal("OK", OkOf(state).Content);
        var title = Assert.IsType<Text>(expected.First(static surface => surface is Text));
        Assert.Same(ScreenHarness.PublicContent.GetFont("FONT_BIG"), title.Font);
        Assert.Equal((TextHorizontalAlign.Center, kind switch
        {
            Kind.Reequip => "STR_NOT_ENOUGH_EQUIPMENT_TO_FULLY_RE_EQUIP_SQUAD",
            Kind.Promotions => "STR_PROMOTIONS",
            Kind.Medals => "STR_MEDALS",
            _ => "STR_LOST_IN_SERVICE",
        }), (title.Align, title.Content));

        var harness = new ScreenHarness(strings: Strings, baseWidth: 640, baseHeight: 400);
        var large = harness.Push(context => Create(kind, context, static () => { }));
        Assert.Equal(places.Select(static place => (place.Item1 + 160, place.Item2 + 100, place.Item3, place.Item4)), large.Surfaces.Select(Place));
    }

    [Theory]
    [InlineData(Kind.Reequip)]
    [InlineData(Kind.Promotions)]
    [InlineData(Kind.Medals)]
    [InlineData(Kind.Late)]
    public void OkByTheButtonAndTheKeysLeadsOnUnlessTheHostIsBusyAndAResearchMayChangeTheBackground(Kind kind)
    {
        foreach (var key in new[] { "", "keyOk", "keyCancel" })
        {
            var harness = new ScreenHarness(strings: Strings);
            var (busy, closed) = (true, new List<int>());
            var state = harness.Push(context => Create(kind, context, () => closed.Add(harness.Compositor.States.Count), static id => id == "STR_NEW_BACKGROUND", () => busy));
            Assert.Same(ScreenHarness.PublicContent.GetSurface("BACK01.SCR"), ((Window)state.Surfaces[0]).Background);
            void Press()
            {
                if (key.Length == 0) harness.Click(OkOf(state));
                else harness.Key(key);
            }
            Press();
            Grow(harness);
            var message = Assert.IsType<ErrorMessageState>(harness.Top);
            Assert.Equal((SessionReasons.CommandRunning, OkOf(state).Color, 0), (message.Message.Content, message.Message.Color, closed.Count));
            // The refusal has the window's own block of the palette.
            Assert.Equal(state.Palette[224], message.Palette[224]);
            harness.Key("keyOk");
            Assert.Same(state, harness.Top);
            busy = false;
            Press();
            // The state has gone before what follows it comes.
            Assert.Equal([0], closed);
        }
    }

    [Fact]
    public void TheMissingItemsAreListedAnewWithTheCraftsNameAndTheTwoButtonsNameTheirBranch()
    {
        List<ReportMissingItem> missing = [new("STR_GUN", 12, "SHIP", 3), new("STR_NONE", 0, "SHIP", 3), new("STR_CLIP", 1, "SHIP", 3, "Eagle")];
        var (harness, state) = Show(context => new CannotReequipState(context, missing, static () => { }));
        Assert.Equal(["STR_GUN|12|SHIP-3", "STR_CLIP|1|Eagle"], Rows(state.Items));
        foreach (var (button, code) in new[] { (state.Manufacture, CannotReequipState.ManufactureCode), (state.Purchase, CannotReequipState.PurchaseCode) })
        {
            harness.Click(button);
            Grow(harness);
            Assert.Equal(code, Assert.IsType<ErrorMessageState>(harness.Top).Message.Content);
            missing.RemoveAt(0);
            harness.Key("keyOk");
            Assert.Same(state, harness.Top);
            Assert.Equal(["STR_CLIP|1|Eagle"], Rows(state.Items));
        }
    }

    [Fact]
    public void ThePromotedAreListedWithTheirRankAndBase()
    {
        var (_, state) = Show(static context => Create(Kind.Promotions, context, static () => { }));
        Assert.Equal(["Ann|ROOKIE|Base A", "Bob|STR_X|Base B"], Rows(((PromotionsState)state).Soldiers));
    }

    /// <summary>The medals in the order of their names' bytes; the soldiers with one medal share its row, but each medal with a noun has its own, and an empty row waits after all but the mod's last.</summary>
    [Fact]
    public void TheMedalsAreListedWithTheirSoldiersBelowThem()
    {
        var (_, state) = Show(static context => new CommendationState(context,
            [Soldier("Ann", Medal("STR_Z", last: true), Medal("STR_RACE", "STR_SECTOID"), Medal("STR_RACE", "STR_OTHER", 1), Medal("STR_A")), Soldier("Bob", Medal("STR_RACE", "STR_SECTOID"), Medal("STR_A", level: 1))],
            static () => { }));
        Assert.Equal(
        [
            "MEDAL A|", "   Ann|FIRST", "   Bob|SECOND", "SLAYER OF SECTOIDS|", "   Ann|FIRST", "SLAYER OF STR_OTHER|", "   Ann|SECOND", "SLAYER OF SECTOIDS|", "   Bob|FIRST", "STR_Z|", "   Ann|FIRST",
        ], Rows(state.Soldiers));
        Assert.Equal((144, 143), (state.Soldiers.Cell(0, 0).Color, state.Soldiers.Cell(1, 0).Color));
    }

    [Theory]
    [InlineData(CommendationAward.NoNoun, false, true)]
    [InlineData(CommendationAward.NoNoun, true, false)]
    [InlineData("STR_SECTOID", true, true)]
    public void AnEmptyRowFollowsTheMedalsUnlessTheLastIsTheModsLastWithoutANoun(string noun, bool last, bool empty)
    {
        var (_, state) = Show(context => new CommendationState(context, [Soldier("Ann", Medal("STR_A", noun, last: last))], static () => { }));
        Assert.Equal(empty ? 3 : 2, state.Soldiers.TextRowCount);
    }

    /// <summary>A row can hold a medal without a noun and then one with, whose name it gets: the first soldiers of a campaign have such a medal of their own.</summary>
    [Fact]
    public void AMedalWithANounEndsTheRowOfThoseWithout()
    {
        var (_, state) = Show(static context => new CommendationState(context,
            [Soldier("Ann", Medal("STR_RACE")), Soldier("Bob", Medal("STR_RACE", "STR_SECTOID")), Soldier("Cid", Medal("STR_RACE"))], static () => { }));
        Assert.Equal(["SLAYER OF SECTOIDS|", "   Ann|FIRST", "   Bob|FIRST", "SLAYER OF {0}|", "   Cid|FIRST", "|"], Rows(state.Soldiers));
    }

    [Fact]
    public void TheLostAreListedWithRankKillsAndMedals()
    {
        var (_, state) = Show(static context => new CommendationLateState(context, [Soldier("Ann", Medal("STR_RACE", "STR_SECTOID", 1), Medal("STR_A")), Soldier("Bob")], static () => { }));
        Assert.Equal(["Ann|ROOKIE|KILLS 7", "   MEDAL A||FIRST", "   SLAYER OF SECTOIDS||SECOND", "||", "Bob|ROOKIE|KILLS 7", "||"], Rows(state.Soldiers));
        Assert.Equal((149, 148, 149), (state.Soldiers.Cell(0, 0).Color, state.Soldiers.Cell(1, 0).Color, state.Soldiers.Cell(4, 2).Color));
        Assert.True(state.Soldiers.Flooding);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickOnAMedalOpensItsArticleWhereThePlayerHasIt(bool late)
    {
        CommendedSoldier[] soldiers = [Soldier("Ann", Medal("STR_A", article: true), Medal("STR_B"))];
        var (harness, state) = Show(context => late ? (MedalWindowState)new CommendationLateState(context, soldiers, static () => { }) : new CommendationState(context, soldiers, static () => { }));
        // Among the living the medal is above the soldier, among the lost below.
        var medal = late ? 1 : 0;
        foreach (var row in Enumerable.Range(0, state.Soldiers.TextRowCount))
        {
            harness.Click(state.Soldiers.X + 40, state.Soldiers.GetRowY(row) + 4);
            Grow(harness);
            if (row != medal)
            {
                Assert.Same(state, harness.Top);
                continue;
            }
            Assert.Equal(BattleViewModel.UfopaediaCode, Assert.IsType<ErrorMessageState>(harness.Top).Message.Content);
            harness.Key("keyOk");
        }
    }
}
