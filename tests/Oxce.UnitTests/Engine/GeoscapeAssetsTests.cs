using Oxce.Engine.Geoscape;
using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.TestSupport;
using Oxce.UnitTests.Mods;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary><see cref="GeoscapeAssets.Load"/> from the presentation projection (Phase 8 branch 1 S5).</summary>
public sealed class GeoscapeAssetsTests
{
    [Fact]
    public void LoadReadsThePaletteZeroTexturesAndMarkersFromThePresentation()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: GlobeMarkers
                width: 3
                height: 3
                files: {1: Resources/marker.bmp}
            """);
        RuntimePresentationResourcesTests.Write(fixture, "GEODATA/PALETTES.DAT", RuntimePresentationContentTests.PalettesDat());
        var textures = new byte[32 * 32];
        textures[5] = 9;
        RuntimePresentationResourcesTests.Write(fixture, "GEOGRAPH/TEXTURE.DAT", textures);
        RuntimePresentationResourcesTests.Write(fixture, "Resources/marker.bmp", RuntimePresentationResourcesTests.Bmp(3, 3, [0, 0, 0, 0, 4, 0, 0, 0, 0]));
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;

        var assets = GeoscapeAssets.Load(content.Presentation, content.RuntimeRules.Campaign.Globe);

        Assert.Equal(content.Presentation.GetPalette("PAL_GEOSCAPE").Colors[1], assets.Palette[1]);
        Assert.NotEqual(content.Presentation.GetPalette("PAL_BASESCAPE").Colors[1], assets.Palette[1]);
        Assert.Equal([0], assets.Textures.Keys);
        Assert.Equal(9, assets.Textures[0].Pixels[5]);
        Assert.Equal((3, 3, 4), (assets.Markers[1].Width, assets.Markers[1].Height, assets.Markers[1].Pixels[4]));
    }

    [Fact]
    public void LoadWithoutTheGamePalettesIsTheFileMapsException()
    {
        using var fixture = new TemporaryModFixture("fontName: Font.dat\n");
        RuntimePresentationResourcesTests.Write(fixture, "GEOGRAPH/TEXTURE.DAT", new byte[32 * 32]);
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;

        Assert.Equal("FileRecord::at(GEODATA/PALETTES.DAT): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => GeoscapeAssets.Load(content.Presentation, content.RuntimeRules.Campaign.Globe)).Message);
    }
}
