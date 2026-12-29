using Oxce.Engine.Audio;
using Oxce.Engine.Battlescape;
using Oxce.Engine.Menus;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Phase 8 branch 4 S16: <c>DebriefingState</c> (<c>src/Battlescape/DebriefingState.cpp</c>) through the screen harness, over reports of the host.</summary>
public sealed class DebriefingStateTests
{
    private const char Flip = '\x01';

    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_OK"] = "OK",
        ["STR_STATS"] = "STATS",
        ["STR_LOOT"] = "LOOT",
        ["STR_SCORE"] = "SCORE",
        ["STR_SELL"] = "SELL",
        ["STR_TRANSFER_UC"] = "TRANSFER",
        ["STR_LIST_ITEM"] = "ITEM",
        ["STR_QUANTITY_UC"] = "QUANTITY",
        ["STR_NAME_UC"] = "NAME",
        ["STR_WON"] = "WON",
        ["STR_RATING"] = "RATING: {0}",
        ["STR_RATING_OK"] = "FAIR",
        ["STR_TOTAL_UC"] = "TOTAL",
        ["STR_BOUNTY"] = "BOUNTY",
        ["STR_UFO_RECOVERY"] = "RECOVERY",
        ["STR_KILLED"] = "KILLED",
        ["STR_ALLOYS"] = "ALLOYS",
        ["STR_GUN"] = "GUN",
        ["STR_CLIP"] = "CLIP",
        ["STR_TIME_UNITS"] = "TIME",
        ["STR_STAMINA"] = "ENERGY",
        ["STR_MANA_POOL"] = "MANA POOL",
        ["STR_PSIONIC_STRENGTH"] = "PSI",
    };

    private static MissionDebriefReport Report(int stats = 1, int recovered = 0) => new(
        "STR_WON", true, false, "STR_RATING_OK", 45, true,
        [.. Enumerable.Repeat(new ReportRow("STR_KILLED", 3, 30, false), stats), .. Enumerable.Repeat(new ReportRow("STR_ALLOYS", 5, 15, true), recovered)],
        "STR_UFO_RECOVERY", new ReportMission("", "", "", "", "", true, 45, "", "", 0, false, 0, new Dictionary<int, int>()), false, false, false, 1, [], [], false, [], [],
        new Dictionary<int, int>(), [], "", "", false, null, [], false, HasOtherBase: true);

    private static (ScreenHarness Harness, DebriefingState State, List<int> Closed) Show(MissionDebriefReport report, Func<string, bool>? isResearched = null)
    {
        var harness = new ScreenHarness(strings: Strings);
        var closed = new List<int>();
        return (harness, harness.Push(context => new DebriefingState(context, report, () => closed.Add(harness.Compositor.States.Count), isResearched)), closed);
    }

    /// <summary>A window over the screen grows before its button takes a press.</summary>
    private static void Grow(ScreenHarness harness)
    {
        for (var step = 0; step < 30; step++) harness.Advance(20);
    }

    private static (int, int, int, int) Place(Surface surface) => (surface.X, surface.Y, surface.Width, surface.Height);

    private static string Cells(TextList list, int row) => string.Join('|', Enumerable.Range(0, list.CellCount(row)).Select(column => list.GetCellText(row, column).Replace(Flip, '*').Trim('.')));

    [Fact]
    public void TheScreenIsLaidOutAsInTheReference()
    {
        var (_, state, _) = Show(Report());
        Assert.True(state.IsScreen);
        Assert.Equal(new Surface[]
        {
            state.Window, state.Ok, state.Stats, state.Sell, state.Transfer, state.Title, state.Item, state.Quantity, state.Score, state.Recovery, state.Rating, state.StatRows, state.RecoveryRows, state.Total,
            state.Soldier,
        }.Concat(state.Columns).Concat([state.SoldierRows, state.Tooltip, state.ItemRows]), state.Surfaces);
        Assert.Equal(
        [
            (0, 0, 320, 200), (16, 180, 40, 12), (244, 180, 60, 12), (176, 180, 60, 12), (88, 180, 80, 12), (16, 8, 300, 17), (16, 24, 180, 9), (204, 24, 50, 9), (254, 24, 50, 9), (16, 60, 180, 9), (64, 180, 200, 9),
            (16, 32, 288, 80), (16, 32, 288, 80),
        ], state.Surfaces.Take(13).Select(Place));
        Assert.Equal((16, 24, 90, 9), Place(state.Soldier));
        Assert.Equal(Enumerable.Range(0, 11).Select(static column => (106 + 18 * column, 24, 18, 9)), state.Columns.Select(Place));
        Assert.Equal([(16, 32, 288, 144), (64, 180, 200, 9), (16, 32, 288, 144)], new Surface[] { state.SoldierRows, state.Tooltip, state.ItemRows }.Select(Place));
        Assert.Equal((120, 126, 121, 122, 123, 125, 122, 123, 123), (state.Window.Color, state.Ok.Color, state.Title.Color, state.Rating.Color, state.StatRows.Color, state.Total.Color, state.Columns[0].Color,
            state.SoldierRows.Color, state.ItemRows.Color));
        Assert.Equal(("OK", "SELL", "TRANSFER", "WON", "RATING: FAIR"), (state.Ok.Content, state.Sell.Content, state.Transfer.Content, state.Title.Content, state.Rating.Content));
        Assert.Equal(("ITEM", "QUANTITY", "SCORE", "NAME"), (state.Item.Content, state.Quantity.Content, state.Score.Content, state.Soldier.Content));
        Assert.Same(ScreenHarness.PublicContent.GetFont("FONT_BIG"), state.Title.Font);
        Assert.All(state.Columns.Concat([state.Quantity, state.Score]), static text => Assert.Equal(TextHorizontalAlign.Right, text.Align));
        // The geoscape's palette with the debriefing's block.
        Assert.Equal(ScreenHarness.PublicContent.GetPalette("BACKPALS.DAT").Colors[16], state.Palette[224]);
    }

    [Theory]
    [InlineData(true, "GMGOOD")]
    [InlineData(false, "GMBAD")]
    public void TheMusicIsThatOfTheScoreOnce(bool positive, string music)
    {
        using var audio = new AudioService(static () => null);
        var harness = new ScreenHarness(strings: Strings);
        harness.Context.Audio = audio;
        // The fixture's rules name both.
        var state = harness.Push(context => new DebriefingState(context, Report() with { PositiveScore = positive }, static () => { }));
        audio.PlayMusic("GMOTHER");
        state.Init();
        Assert.Equal([music, "GMOTHER"], audio.Cues.Where(static cue => cue.Bus == AudioBus.Music).Select(static cue => cue.Set));
    }

    /// <summary>The rows' heading and the total, which are placed below the rows, move with the rest.</summary>
    [Fact]
    public void TheScreenIsInTheMiddleOfALargerBase()
    {
        var harness = new ScreenHarness(strings: Strings, baseWidth: 640, baseHeight: 400);
        var state = harness.Push(static context => new DebriefingState(context, Report(stats: 2, recovered: 3), static () => { }));
        var original = Show(Report(stats: 2, recovered: 3)).State;
        Assert.Equal(original.Surfaces.Select(static surface => (surface.X + 160, surface.Y + 100, surface.Width, surface.Height)), state.Surfaces.Select(Place));
    }

    [Theory]
    [InlineData(null, "BACK_HARNESS")]
    [InlineData("STR_OTHER", "BACK_HARNESS")]
    [InlineData("STR_NEW_BACKGROUND", "BACK01.SCR")]
    public void AResearchMayChangeTheBackground(string? researched, string background)
    {
        var (_, state, _) = Show(Report(), researched is null ? null : id => id == researched);
        Assert.Same(ScreenHarness.PublicContent.GetSurface(background), state.Window.Background);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheButtonTurnsThreePagesAndSellAndTransferAreOnTheLast(bool sells, bool otherBase)
    {
        var (harness, state, _) = Show(Report(recovered: 1) with { SellShown = sells, HasOtherBase = otherBase });
        Surface[] score = [state.Quantity, state.Score, state.Recovery, state.Rating, state.StatRows, state.RecoveryRows, state.Total], soldiers = [state.Soldier, .. state.Columns, state.SoldierRows, state.Tooltip];
        foreach (var (page, label) in new[] { (0, "STATS"), (1, "LOOT"), (2, "SCORE"), (0, "STATS") })
        {
            Assert.Equal(label, state.Stats.Content);
            Assert.All(score, surface => Assert.Equal(page == 0, surface.Visible));
            Assert.All(soldiers, surface => Assert.Equal(page == 1, surface.Visible));
            Assert.Equal((page != 1, page == 2, page == 2 && sells, page == 2 && sells && otherBase), (state.Item.Visible, state.ItemRows.Visible, state.Sell.Visible, state.Transfer.Visible));
            Assert.All(new Surface[] { state.Window, state.Ok, state.Stats, state.Title }, static surface => Assert.True(surface.Visible));
            harness.Click(state.Stats);
        }
    }

    [Fact]
    public void SellAndTransferNameTheBranchThatHasThem()
    {
        var (harness, state, _) = Show(Report());
        harness.Click(state.Stats);
        harness.Click(state.Stats);
        foreach (var (button, code) in new[] { (state.Sell, DebriefingState.SellCode), (state.Transfer, DebriefingState.TransferCode) })
        {
            harness.Click(button);
            Grow(harness);
            var message = Assert.IsType<ErrorMessageState>(harness.Top);
            Assert.Equal((code, (byte)127), (message.Message.Content, message.Message.Color));
            // The reference's own look of it: its background, by the category's errorPalette, whose block is another than the screen's.
            Assert.Same(ScreenHarness.PublicContent.GetSurface("BACK01.SCR"), message.Window.Background);
            Assert.Equal(ScreenHarness.PublicContent.GetPalette("BACKPALS.DAT").Colors[32], message.Palette[224]);
            harness.Key("keyOk");
            Assert.Same(state, harness.Top);
        }
    }

    [Fact]
    public void ACutsceneOfTheDeploymentIsNamedOnceBeforeTheScreen()
    {
        var (harness, state, _) = Show(Report() with { Cutscene = "plainVideo" });
        Grow(harness);
        Assert.Equal(DebriefingState.CutsceneCode + ": plainVideo", Assert.IsType<ErrorMessageState>(harness.Top).Message.Content);
        harness.Key("keyOk");
        Grow(harness);
        Assert.Same(state, harness.Top);
    }

    [Theory]
    [InlineData("")]
    [InlineData("keyOk")]
    [InlineData("keyCancel")]
    public void OkTakesTheScreenAwayBeforeWhatFollows(string key)
    {
        var (harness, state, closed) = Show(Report());
        if (key.Length == 0) harness.Click(state.Ok);
        else harness.Key(key);
        Assert.Equal([0], closed);
        Assert.Empty(harness.Compositor.States);
    }

    /// <summary>What follows OK asks the host, which answers nothing while it runs a command.</summary>
    [Fact]
    public void OkIsRefusedWhileTheHostIsBusy()
    {
        var harness = new ScreenHarness(strings: Strings);
        var (busy, closed) = (true, 0);
        var state = harness.Push(context => new DebriefingState(context, Report(), () => closed++, isBusy: () => busy));
        harness.Click(state.Ok);
        Grow(harness);
        Assert.Equal((SessionReasons.CommandRunning, 0), (Assert.IsType<ErrorMessageState>(harness.Top).Message.Content, closed));
        harness.Key("keyOk");
        Assert.Same(state, harness.Top);
        busy = false;
        harness.Key("keyOk");
        Assert.Equal(1, closed);
        Assert.Empty(harness.Compositor.States);
    }

    [Fact]
    public void TheScoreHasTheRowsAndTheTotalWithTheNumbersInTheOtherColour()
    {
        var (_, state, _) = Show(Report(stats: 2, recovered: 1));
        Assert.Equal((2, 1, 1), (state.StatRows.TextRowCount, state.RecoveryRows.TextRowCount, state.Total.TextRowCount));
        Assert.Equal(("KILLED|*3*|*30", "ALLOYS|*5*|*15", "TOTAL|45"), (Cells(state.StatRows, 1), Cells(state.RecoveryRows, 0), Cells(state.Total, 0)));
        Assert.Equal([16, 16 + 188, 16 + 188 + 50], Enumerable.Range(0, 3).Select(state.StatRows.GetColumnX));
        Assert.Equal([16, 16 + 188, 16 + 188 + 50], Enumerable.Range(0, 3).Select(state.RecoveryRows.GetColumnX));
        Assert.Equal([16, 16 + 238], Enumerable.Range(0, 2).Select(state.Total.GetColumnX));
        Assert.Equal([TextHorizontalAlign.Left, TextHorizontalAlign.Right, TextHorizontalAlign.Right], Enumerable.Range(0, 3).Select(column => state.StatRows.Cell(0, column).Align));
        // Dots fill the columns.
        Assert.EndsWith("..", state.StatRows.GetCellText(0, 0), StringComparison.Ordinal);
        Assert.EndsWith("..", state.RecoveryRows.GetCellText(0, 0), StringComparison.Ordinal);
        Assert.EndsWith("..", state.Total.GetCellText(0, 0), StringComparison.Ordinal);
    }

    /// <summary>The rows have eight lines each; a list has at most 80, and both together 120.</summary>
    [Theory]
    [InlineData(2, 0, 80, -1, 53)]
    [InlineData(0, 0, 80, -1, 37)]
    [InlineData(2, 3, 80, 53, 90)]
    [InlineData(12, 0, 80, -1, 117)]
    [InlineData(5, 10, 80, 77, 170)]
    [InlineData(6, 10, 72, 85, 170)]
    [InlineData(10, 6, 40, 117, 170)]
    [InlineData(12, 12, 40, 117, 170)]
    [InlineData(2, 12, 80, 53, 146)]
    public void TheRecoveryAndTheTotalFollowTheRowsAbove(int stats, int recovered, int height, int heading, int total)
    {
        var (_, state, _) = Show(Report(stats, recovered));
        Assert.Equal((height, total), (state.RecoveryRows.Height, state.Total.Y));
        Assert.Equal(heading < 0 ? "" : "RECOVERY", state.Recovery.Content);
        if (heading >= 0) Assert.Equal((heading, heading + 8), (state.Recovery.Y, state.RecoveryRows.Y));
    }

    [Fact]
    public void ARecoveryWithoutANameIsTheBounty() => Assert.Equal("BOUNTY", Show(Report(recovered: 1) with { RecoveryHeading = "" }).State.Recovery.Content);

    [Theory]
    [InlineData(false, "+4", "PSI", "STR_PSIONIC_STRENGTH_ABBREVIATION")]
    [InlineData(true, "+5", "MANA POOL", "STR_MANA_ABBREVIATION")]
    public void TheSoldiersPageHasWhatEachHasLearnt(bool mana, string shown, string tooltip, string heading)
    {
        string[] names = ["tu", "stamina", "health", "bravery", "reactions", "firing", "throwing", "melee", "strength", "psiSkill"];
        var growth = names.Select(static (name, index) => (name, index)).ToDictionary(static pair => pair.name, static pair => pair.index + 10);
        (growth["health"], growth["psiStrength"], growth["mana"]) = (0, 4, 5);
        var (harness, state, _) = Show(Report() with { ManaEnabled = mana, SoldierStats = [new("ANN", growth), new("BOB", new Dictionary<string, int>())] });
        // An empty column on the right carries the dots on to the line's end.
        Assert.Equal($"ANN|*+10*|*+11*||*+13*|*+14*|*+15*|*+16*|*+17*|*+18*|*{shown}*|*+19*|", Cells(state.SoldierRows, 0));
        Assert.Equal("BOB||||||||||||", Cells(state.SoldierRows, 1));
        Assert.Equal([16, .. Enumerable.Range(0, 12).Select(static column => 106 + 18 * column)], Enumerable.Range(0, 13).Select(state.SoldierRows.GetColumnX));
        Assert.Equal([TextHorizontalAlign.Left, TextHorizontalAlign.Right, TextHorizontalAlign.Right], Enumerable.Range(0, 3).Select(index => state.SoldierRows.Cell(0, index * 6).Align));
        Assert.EndsWith("..", state.SoldierRows.GetCellText(0, 0), StringComparison.Ordinal);
        Assert.Equal(
        [
            "STR_TIME_UNITS_ABBREVIATION", "STR_STAMINA_ABBREVIATION", "STR_HEALTH_ABBREVIATION", "STR_BRAVERY_ABBREVIATION", "STR_REACTIONS_ABBREVIATION", "STR_FIRING_ACCURACY_ABBREVIATION",
            "STR_THROWING_ACCURACY_ABBREVIATION", "STR_MELEE_ACCURACY_ABBREVIATION", "STR_STRENGTH_ABBREVIATION", heading, "STR_PSIONIC_SKILL_ABBREVIATION",
        ], state.Columns.Select(static column => column.Content));
        Assert.Equal(
        [
            "STR_TIME_UNITS", "STR_STAMINA", "STR_HEALTH", "STR_BRAVERY", "STR_REACTIONS", "STR_FIRING_ACCURACY", "STR_THROWING_ACCURACY", "STR_MELEE_ACCURACY", "STR_STRENGTH",
            mana ? "STR_MANA_POOL" : "STR_PSIONIC_STRENGTH", "STR_PSIONIC_SKILL",
        ], state.Columns.Select(static column => column.Tooltip));
        harness.Click(state.Stats);
        foreach (var (column, text) in new[] { (0, "TIME"), (1, "ENERGY"), (9, tooltip) })
        {
            harness.Move(state.Columns[column].X + 9, state.Columns[column].Y + 4);
            Assert.Equal(text, state.Tooltip.Content);
        }
        harness.Move(10, 100);
        Assert.Equal("", state.Tooltip.Content);
    }

    [Fact]
    public void TheItemsPageHasWhatTheStoresGainedWithTheAmmunitionIndentedInTheTotalsColour()
    {
        var (_, state, _) = Show(Report() with { RecoveredItems = [new("STR_GUN", 2), new("STR_CLIP", 7, IsAmmunition: true), new("STR_GUN", 1)] });
        Assert.Equal(["GUN|*2*", "  CLIP|*7*", "GUN|*1*"], Enumerable.Range(0, 3).Select(row => Cells(state.ItemRows, row).TrimEnd()));
        Assert.Equal([123, 125, 123], Enumerable.Range(0, 3).Select(row => (int)state.ItemRows.Cell(row, 0).Color));
        // Dots fill the columns.
        Assert.EndsWith("..", state.ItemRows.GetCellText(0, 0), StringComparison.Ordinal);
        // The interface's custom value is the first column's width.
        Assert.Equal((16, 16 + 200), (state.ItemRows.GetColumnX(0), state.ItemRows.GetColumnX(1)));
        Assert.Equal([TextHorizontalAlign.Left, TextHorizontalAlign.Left], Enumerable.Range(0, 2).Select(column => state.ItemRows.Cell(0, column).Align));
    }

    [Fact]
    public void WithoutACustomWidthTheItemsHaveTheNarrowestColumn()
    {
        var harness = new ScreenHarness(ScreenHarness.RestyledContent, strings: Strings);
        var state = harness.Push(context => new DebriefingState(context, Report() with { RecoveredItems = [new("STR_GUN", 2)] }, static () => { }));
        Assert.Equal(16 + 90, state.ItemRows.GetColumnX(1));
        // One of the other mods' colours, too.
        Assert.Equal(40, state.StatRows.Color);
    }

    [Fact]
    public void AWiderColumnThanTheScreenAllowsIsCut()
    {
        using var mod = BattlePanelFixture.Write([]);
        var rules = Path.Combine(mod.ModRoot, "Ruleset", "fixture.rul");
        var text = File.ReadAllText(rules);
        Assert.Equal(2, text.Split("custom: 200").Length);
        File.WriteAllText(rules, text.Replace("custom: 200", "custom: 300", StringComparison.Ordinal));
        var harness = new ScreenHarness(ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(mod.Root)).Content.Presentation, strings: Strings);
        var state = harness.Push(static context => new DebriefingState(context, Report() with { RecoveredItems = [new("STR_GUN", 2)] }, static () => { }));
        Assert.Equal(16 + 254, state.ItemRows.GetColumnX(1));
    }
}
