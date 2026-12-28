using Oxce.Engine.Battlescape;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns.World;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>Phase 8 branch 4 S15: <c>BriefingLightState</c> (<c>src/Battlescape/BriefingLightState.cpp</c>) through the screen harness, over what the host tells of a mission.</summary>
public sealed class BriefingLightStateTests
{
    private const byte Middle = 2;

    private static readonly Dictionary<string, string> Strings = new()
    {
        ["STR_OK"] = "OK",
        ["STR_WHAT_CAN_I_WEAR"] = "WEAR",
        ["STR_SITE"] = "SITE",
        ["STR_SITE_ALERT"] = "GO THERE",
        ["STR_STARTING_CONDITION_ARMORS_FORBIDDEN"] = "NOT {0}THESE",
        ["STR_STARTING_CONDITION_ARMORS_ALLOWED"] = "ONLY {0}THESE",
        ["STR_UNKNOWN"] = "UNKNOWN",
        ["A"] = "SUIT 10",
        ["B"] = "SUIT 9",
        ["C"] = "ALPHA",
    };

    private static MissionInfoView Mission(bool forbidden, params MissionArmorView[]? armors) => new("STR_SITE", "STR_SITE_ALERT", 1, "BACK_HARNESS", forbidden, armors);

    private static (ScreenHarness Harness, BriefingLightState State, List<string> Opened) Show(MissionInfoView mission)
    {
        var harness = new ScreenHarness(strings: Strings);
        var opened = new List<string>();
        return (harness, harness.Push(context => new BriefingLightState(context, mission, opened.Add)), opened);
    }

    private static string[] Rows(BriefingLightState state) => [.. Enumerable.Range(0, state.Armors.TextRowCount).Select(row => $"{state.Armors.GetCellText(row, 0)}|{state.Armors.GetCellText(row, 1)}")];

    [Fact]
    public void AMissionIsToldOnItsBriefingsBackground()
    {
        var (harness, state, _) = Show(Mission(false, null));
        Assert.True(state.IsScreen);
        var drawn = state.Surfaces.Select(static (surface, index) => ScreenHarness.Describe(index, surface)).ToArray();
        Assert.Equal(
        [
            "#0 window Window 0,0 320x200 visible color=21 innerColor=0",
            "#1 button TextButton 164,164 140x18 visible color=22 textColor=23 \"OK\"",
        ], drawn.Take(2));
        Assert.Equal([(16, 164, 140, 18), (16, 24, 300, 32), (16, 56, 288, 104), (16, 56, 288, 25), (8, 81, 288, 80)], state.Surfaces.Skip(2).Select(static surface => (surface.X, surface.Y, surface.Width, surface.Height)));
        Assert.Equal([false, true, true, false, false], state.Surfaces.Skip(2).Select(static surface => surface.Visible));
        Assert.Equal(("WEAR", "SITE", "GO THERE"), (state.ArmorsButton.Content, state.Title.Content, state.Description.Content));
        Assert.Equal((true, true), (state.Description.WordWrap, state.ArmorsText.WordWrap));
        Assert.Equal(((byte)24, (byte)24, (byte)24), (state.Title.Color, state.ArmorsText.Color, state.Armors.Color));
        Assert.Same(harness.Context.Content.GetFont("FONT_BIG"), state.Title.Font);
        Assert.Same(ScreenHarness.PublicContent.GetSurface("BACK_HARNESS"), state.Window.Background);
        // The geoscape's palette with the briefing's block.
        Assert.Equal(ScreenHarness.PublicContent.GetPalette("BACKPALS.DAT").Colors[16], state.Palette[224]);
        harness.Click(state.Ok);
        Assert.Empty(harness.Compositor.States);
    }

    [Theory]
    [InlineData("keyOk")]
    [InlineData("keyCancel")]
    public void ItsKeysCloseIt(string key)
    {
        var (harness, _, _) = Show(Mission(false, null));
        harness.Key(key);
        Assert.Empty(harness.Compositor.States);
    }

    [Theory]
    [InlineData(true, "NOT THESE")]
    [InlineData(false, "ONLY THESE")]
    public void TheButtonShowsTheArmorsInTheTextsPlaceAndTakesThemAwayAgain(bool forbidden, string text)
    {
        var (harness, state, _) = Show(Mission(forbidden, new("A", "PEDIA_A"), new("B", "PEDIA_B"), new("C", "PEDIA_C")));
        // In the order of people, down the first column and then down the second, whose last place is empty.
        Assert.Equal(["ALPHA|SUIT 10", "SUIT 9|"], Rows(state));
        Assert.Equal((text, true), (state.ArmorsText.Content, state.ArmorsButton.Visible));
        foreach (var shown in new[] { true, false })
        {
            harness.Click(state.ArmorsButton);
            Assert.Equal((shown, shown, !shown), (state.Armors.Visible, state.ArmorsText.Visible, state.Description.Visible));
        }
    }

    /// <summary><c>setColumns(2, 148, 132)</c> and <c>setMargin(8)</c>: a name that is too long is cut at its column's end, that of the second one at the list's.</summary>
    [Theory]
    [InlineData(false, 8, 8 + 148)]
    [InlineData(true, 8 + 148, 8 + 148 + 132)]
    public void TheArmorsAreInTwoColumns(bool second, int left, int right)
    {
        var name = new string('M', 400);
        // The place beside an only name is empty.
        var (harness, state, _) = Show(Mission(true, second ? [new(" ", ""), new(name, "")] : [new(name, "")]));
        Assert.Equal((8 + 8, 8 + 8 + 148), (state.Armors.GetColumnX(0), state.Armors.GetColumnX(1)));
        harness.Click(state.ArmorsButton);
        state.Armors.Draw();
        var pixels = state.Armors.Buffer!;
        var drawn = Enumerable.Range(0, pixels.Width).Where(x => Enumerable.Range(0, pixels.Height).Any(y => pixels.GetPixel(x, y) != 0)).ToArray();
        var glyph = harness.Context.Content.GetFont("FONT_SMALL").GetChar('M').Width;
        Assert.InRange(drawn[0], left, left + 2);
        Assert.InRange(drawn[^1], right - glyph, right - 1);
    }

    [Fact]
    public void AMiddleClickOnAnArmorOpensItsArticle()
    {
        var (harness, state, opened) = Show(Mission(true, new("A", "PEDIA_A"), new("B", "PEDIA_B"), new("C", "")));
        harness.Click(state.ArmorsButton);
        Click(0, 170, Middle);
        Click(1, 20, Middle);
        // A name that is no armor's, the empty place and the left button open nothing.
        Click(0, 20, Middle);
        Click(1, 170, Middle);
        Click(1, 20, 1);
        Assert.Equal(["PEDIA_A", "PEDIA_B"], opened);

        void Click(int row, int x, byte button) => harness.Click(x, state.Armors.GetRowY(row) + 2, button);
    }

    [Fact]
    public void WithoutAnArmorThatIsKnownTheListSaysSo()
    {
        var (harness, state, opened) = Show(Mission(false, []));
        Assert.Equal((true, "UNKNOWN|"), (state.ArmorsButton.Visible, Assert.Single(Rows(state))));
        harness.Click(state.ArmorsButton);
        harness.Click(20, state.Armors.GetRowY(0) + 2, Middle);
        Assert.Empty(opened);
    }
}
