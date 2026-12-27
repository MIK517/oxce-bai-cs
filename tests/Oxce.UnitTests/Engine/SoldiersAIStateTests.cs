using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Phase 8 branch 4 S19: <c>SoldiersAIState</c> of <c>src/Basescape</c> through the screen harness. The rows' units are whoever's opens it.</summary>
public sealed class SoldiersAIStateTests
{
    private static readonly Dictionary<string, string> Strings = new() { ["STR_OK"] = "OK", ["STR_ROOKIE"] = "ROOKIE", ["True"] = "yes", ["False"] = "no" };

    private static readonly SoldiersAIRow[] Rows = [new("Ann", "STR_ROOKIE", true, false), new("Bob", "STR_ROOKIE", false, true)];

    private static (ScreenHarness Harness, SoldiersAIState State) Show(Func<int, bool, (bool, bool)?>? toggle = null, int width = 320, int height = 200)
    {
        var harness = new ScreenHarness(strings: Strings, baseWidth: width, baseHeight: height);
        return (harness, harness.Push(context => new SoldiersAIState(context, Rows, toggle ?? (static (_, _) => null))));
    }

    private static string Row(SoldiersAIState state, int row) => string.Join('|', Enumerable.Range(0, 4).Select(column => state.Units.GetCellText(row, column).TrimEnd('.')));

    [Fact]
    public void TheWindowIsLaidOutAsInTheReferenceAndLooksByItsCategory()
    {
        var (_, state) = Show();
        Assert.Equal([state.Window, state.Ok, state.Title, state.Name, state.Rank, state.Controlled, state.Aggressiveness, state.Units], state.Surfaces);
        (int X, int Y, int Width, int Height)[] places =
            [(0, 0, 320, 200), (164, 176, 148, 16), (16, 7, 300, 17), (16, 32, 110, 9), (130, 32, 60, 9), (194, 32, 55, 9), (253, 32, 30, 9), (8, 40, 288, 128)];
        Assert.Equal(places, state.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.Equal((151, 155, 152, 152, 153, 154), (state.Window.Color, state.Ok.Color, state.Title.Color, state.Aggressiveness.Color, state.Units.Color, state.Units.SecondaryColor));
        Assert.Equal(("OK", "STR_SELECT_SOLDIERS_AI", "STR_NAME_UC", "STR_RANK", "STR_AI_CONTROLLED", "STR_PER_UNIT_AGGRESSION"),
            (state.Ok.Content, state.Title.Content, state.Name.Content, state.Rank.Content, state.Controlled.Content, state.Aggressiveness.Content));
        Assert.Same(ScreenHarness.PublicContent.GetFont("FONT_BIG"), state.Title.Font);
        Assert.Equal(TextHorizontalAlign.Left, state.Title.Align);
        Assert.Same(ScreenHarness.PublicContent.GetSurface("BACK_HARNESS"), state.Window.Background);
        Assert.Equal(["Ann|ROOKIE|yes|no", "Bob|ROOKIE|no|yes"], [Row(state, 0), Row(state, 1)]);
        // A row that the AI may play has the second colour.
        Assert.Equal((154, 153), (state.Units.Cell(0, 0).Color, state.Units.Cell(1, 0).Color));

        var (_, large) = Show(width: 640, height: 400);
        Assert.Equal(places.Select(static place => (place.X + 160, place.Y + 100, place.Width, place.Height)), large.Surfaces.Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
    }

    [Fact]
    public void TheLeftButtonTurnsWhomTheAiPlaysAndTheRightOneWhoCharges()
    {
        var asked = new List<(int, bool)>();
        (bool, bool)? answer = (false, true);
        var (harness, state) = Show((row, leeroy) =>
        {
            asked.Add((row, leeroy));
            return answer;
        });
        Click(0, InteractiveSurface.LeftButton);
        // Only the cell of the button is shown anew, as in the reference.
        Assert.Equal(("Ann|ROOKIE|no|no", 153), (Row(state, 0), state.Units.Cell(0, 0).Color));
        Click(0, InteractiveSurface.RightButton);
        Assert.Equal(("Ann|ROOKIE|no|yes", 153), (Row(state, 0), state.Units.Cell(0, 0).Color));
        answer = (true, false);
        Click(1, InteractiveSurface.LeftButton);
        Assert.Equal(("Bob|ROOKIE|yes|yes", 154), (Row(state, 1), state.Units.Cell(1, 0).Color));
        // One that could not be turned stays.
        answer = null;
        Click(1, InteractiveSurface.LeftButton);
        Assert.Equal("Bob|ROOKIE|yes|yes", Row(state, 1));
        Assert.Equal([(0, false), (0, true), (1, false), (1, false)], asked);
        Click(1, 2);
        harness.Click(state.Units.X + 40, state.Units.Y + 100);
        Assert.Equal(4, asked.Count);

        void Click(int row, byte button) => harness.Click(state.Units.X + 40, state.Units.GetRowY(row) + 2, button);
    }

    [Theory]
    [InlineData("")]
    [InlineData("keyCancel")]
    public void OkByItsButtonAndTheCancelKeyCloseIt(string key)
    {
        var (harness, state) = Show();
        harness.Key("keyOk");
        Assert.Same(state, harness.Top);
        if (key.Length == 0) harness.Click(state.Ok);
        else harness.Key(key);
        Assert.NotSame(state, harness.Compositor.Top);
    }
}
