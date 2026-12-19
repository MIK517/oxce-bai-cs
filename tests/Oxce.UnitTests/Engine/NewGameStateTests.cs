using Oxce.Engine.Menus;
using Oxce.Gameplay.Campaigns;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The new campaign's difficulty (Phase 8 branch 2 S5).</summary>
public sealed class NewGameStateTests
{
    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_1_BEGINNER"] = "BEGINNER",
        ["STR_2_EXPERIENCED"] = "EXPERIENCED",
        ["STR_3_VETERAN"] = "VETERAN",
        ["STR_4_GENIUS"] = "GENIUS",
        ["STR_5_SUPERHUMAN"] = "SUPERHUMAN",
        ["STR_IRONMAN"] = "IRONMAN",
        ["STR_IRONMAN_DESC"] = "ONE SAVE",
        ["STR_SELECT_DIFFICULTY_LEVEL"] = "SELECT",
        ["STR_OK"] = "OK",
        ["STR_CANCEL"] = "CANCEL",
    };

    private readonly MenuApplication _application = new();
    private readonly ScreenHarness _harness = new(strings: Strings);

    [Fact]
    public void TheScreenIsTheReferencesLayoutInItsCategorysColours()
    {
        var state = Open();
        Assert.Equal(
        [
            "#0 window Window 64,10 192x180 visible color=36 innerColor=0",
            "#1 button TextButton 80,32 160x18 visible color=37 textColor=38 \"BEGINNER\"",
            "#2 button TextButton 80,52 160x18 visible color=37 textColor=38 \"EXPERIENCED\"",
            "#3 button TextButton 80,72 160x18 visible color=37 textColor=38 \"VETERAN\"",
            "#4 button TextButton 80,92 160x18 visible color=37 textColor=38 \"GENIUS\"",
            "#5 button TextButton 80,112 160x18 visible color=37 textColor=38 \"SUPERHUMAN\"",
            "#6 ironman ToggleTextButton 80,138 78x18 visible color=40 textColor=40 \"IRONMAN\"",
            "#7 button TextButton 80,164 78x16 visible color=37 textColor=38 \"OK\"",
            "#8 button TextButton 162,164 78x16 visible color=37 textColor=38 \"CANCEL\"",
            "#9 text Text 64,20 192x9 visible color=39 secondaryColor=39 \"SELECT\"",
            "#10 ironman Text 162,135 90x24 visible color=40 secondaryColor=40 \"ONE SAVE\"",
        ], _harness.Dump().Split('\n').Where(static line => line.StartsWith('#')));
        Assert.True(state.IsScreen);
        _harness.MatchSnapshot(TestFixtures.RepositoryPath("tests", "Oxce.UnitTests", "Engine", "Snapshots", "NewGame.png"));
    }

    [Theory]
    [InlineData(-1, CampaignDifficulty.Beginner)]
    [InlineData(0, CampaignDifficulty.Beginner)]
    [InlineData(1, CampaignDifficulty.Experienced)]
    [InlineData(2, CampaignDifficulty.Veteran)]
    [InlineData(3, CampaignDifficulty.Genius)]
    [InlineData(4, CampaignDifficulty.Superhuman)]
    [InlineData(5, CampaignDifficulty.Beginner)]
    public void TheRulesChooseTheFirstDifficultyAndOkStartsIt(int rule, CampaignDifficulty difficulty)
    {
        _application.StartingDifficulty = rule;
        Open();
        _harness.Key("keyOk");
        Assert.Equal([difficulty], _application.Started);
    }

    [Fact]
    public void AClickChoosesADifficulty()
    {
        var state = Open();
        for (var index = 4; index >= 0; index--)
        {
            _harness.Click(state.Difficulties[index]);
            _harness.Click(state.Ok);
            Assert.Equal((CampaignDifficulty)index, _application.Started[^1]);
        }
        Assert.Equal(5, _application.Started.Count);
        Assert.Same(state, _harness.Top);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancelReturnsWithoutACampaign(bool key)
    {
        var below = _harness.Push(context => new MainMenuState(context, _application));
        var state = Open();
        if (key) _harness.Key("keyCancel");
        else _harness.Click(state.Cancel);
        Assert.Same(below, _harness.Top);
        Assert.Empty(_application.Started);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void IronmanIsRefusedByNameAndStaysOff(byte button)
    {
        var state = Open();
        _harness.Click(state.Ironman.X + 5, state.Ironman.Y + 5, button);
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.Equal("Not available yet: " + NewGameState.IronmanCode, Assert.IsType<ErrorMessageState>(_harness.Top).Message.Content);
        Assert.False(state.Ironman.IsPressed);
        _harness.Key("keyOk");
        Assert.Same(state, _harness.Top);
    }

    [Fact]
    public void AFailureIsShownOverTheScreen()
    {
        _application.StartFailure = "NO COUNTRY";
        var state = Open();
        _harness.Click(state.Ok);
        ErrorMessageStateTests.OpenWindow(_harness);
        Assert.Equal("NO COUNTRY", Assert.IsType<ErrorMessageState>(_harness.Top).Message.Content);
        _harness.Key("keyOk");
        Assert.Same(state, _harness.Top);
    }

    private NewGameState Open()
    {
        var state = _harness.Push(context => new NewGameState(context, _application));
        ErrorMessageStateTests.OpenWindow(_harness);
        return state;
    }
}
