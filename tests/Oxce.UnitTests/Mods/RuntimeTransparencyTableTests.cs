using Oxce.Core.Graphics;
using Oxce.FixtureSupport;
using Oxce.Formats.Yaml;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;
using static Oxce.UnitTests.Mods.RuntimeSurfaceSetTests;

namespace Oxce.UnitTests.Mods;

/// <summary>The <c>transparencyLUTs</c> rule and the tables made from it (Phase 8 branch 3 S7).</summary>
public sealed class RuntimeTransparencyTableTests
{
    private const string Config = "resourceConfig: Ruleset/rules.rul\n";

    [Fact]
    public void ATintHasFourLevelsComputedOrWrittenOut()
    {
        var mod = Assert.Single(Transparencies("""
            transparencyLUTs:
              - colors:
                  - [8, 0, 12, 20]
                  - [1, 200, 3]
              - colors:
                  - [[1, 2, 3, 4], [5, 6, 7, 8], [9, 10, 11, 12], [13, 14, 15, 255]]
            """));

        Assert.Equal(("addon", 10), (mod.ModId, mod.Limit));
        Assert.Equal(
        [
            // 20, 40, 60 and at most 64 parts of the tint, and 255 * (1 - (parts / 64)^2) of the colour.
            new(160, 0, 240, 230), new(255, 0, 255, 155), new(255, 0, 255, 30), new(255, 0, 255, 0),
            // Without a strength: 2, 4, 6 and 8 parts.
            new(2, 255, 6, 254), new(4, 255, 12, 254), new(6, 255, 18, 252), new(8, 255, 24, 251),
            // Written out from the most opaque level to the least.
            new(13, 14, 15, 0), new(9, 10, 11, 243), new(5, 6, 7, 247), new(1, 2, 3, 251),
        ], mod.Levels);
    }

    [Theory]
    [InlineData("[{colors: 5}]", "unknown transparencyLUTs node type")]
    [InlineData("[5]", "unknown transparencyLUTs node type")]
    [InlineData("{colors: [[1, 2, 3]]}", "unknown transparencyLUTs node type")]
    [InlineData("[{colors: [[1, 256, 3]]}]", "value outside allowed range")]
    [InlineData("[{colors: [[1, 2]]}]", "value outside allowed range")]
    [InlineData("[{colors: [[1, 2, 3, -1]]}]", "value outside allowed range")]
    [InlineData("[{colors: [[[1, 2, 3, 4], [1, 2, 3, 4], [1, 2, 3, 4]]]}]", "four levels")]
    [InlineData("[{colors: [[0,0,0],[0,0,0],[0,0,0],[0,0,0],[0,0,0],[0,0,0],[0,0,0],[0,0,0],[0,0,0],[0,0,0],[0,0,0]]}]", "transparencyLUTs mod limit reach")]
    public void AMalformedRuleStopsTheLoad(string value, string message) =>
        Assert.Contains(message, Assert.Throws<YamlFormatException>(() => Transparencies($"transparencyLUTs: {value}\n")).Message, StringComparison.Ordinal);

    [Fact]
    public void OnlyAModsResourceConfigIsRead()
    {
        const string rule = "transparencyLUTs: [{colors: [[1, 2, 3]]}]\n";
        Assert.Empty(Transparencies(rule, metadata: ""));
        Assert.Single(Transparencies(rule));
        Assert.Null(Tables(rule, metadata: "").FindTransparencies(0));
    }

    [Fact]
    public void ATableFindsThePalettesNearestColour()
    {
        // The palette is black but for a few colours; the add-on's tints start at 1000 / 100 = 10.
        var tables = Tables("""
            customPalettes:
              - type: BATTLE
                target: PAL_BATTLESCAPE
                palette: {1: [100, 0, 0], 2: [100, 40, 0], 3: [100, 79, 0], 4: [0, 0, 200], 5: [100, 40, 0], 6: [0, 0, 0]}
            transparencyLUTs:
              - colors:
                  - [[0, 40, 0, 0], [0, 0, 0, 255], [0, 40, 0, 0], [0, 70, 0, 0]]
            """, palettes: true);
        var table = tables.FindTransparencies(0)!;

        Assert.Equal(20, table.Tints);
        // 100,0,0 with 70 of green is nearest to 100,79,0; with 40 to the first of two equal colours.
        Assert.Equal((3, 2), (table.Colors(10, 0)[1], table.Colors(10, 1)[1]));
        // Nothing left of the colour is no tint at all; the transparent colour stays; an unset tint changes nothing.
        Assert.Equal(1, table.Colors(10, 2)[1]);
        Assert.Equal(0, table.Colors(10, 0)[0]);
        Assert.Equal(Enumerable.Range(0, 256).Select(static color => (byte)color), table.Colors(9, 0).ToArray());
        Assert.Equal(Enumerable.Range(0, 256).Select(static color => (byte)color), table.Colors(11, 3).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Colors(20, 0).Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Colors(0, 4).Length);
        // UFO has the surface only.
        Assert.Null(tables.FindTransparencies(1));
        Assert.Null(tables.FindTransparencies(-1));
        Assert.Same(table, tables.FindTransparencies(0));
    }

    [Fact]
    public void TheDepthsNeedAllThreePalettes()
    {
        const string rule = "transparencyLUTs: [{colors: [[0, 9, 0]]}]\n";
        string Depths(params int[] depths) => rule + "customPalettes:\n" + string.Concat(depths.Select(static depth => $"  - {{type: D{depth}, target: PAL_BATTLESCAPE_{depth}, palette: {{{depth}: [0, 90, 0]}}}}\n"));

        var two = Tables(Depths(1, 3), palettes: true);
        Assert.Equal((true, false), (two.FindTransparencies(0) is not null, two.FindTransparencies(1) is not null));
        var three = Tables(Depths(1, 2, 3), palettes: true);
        // The green of each depth is that of its own palette.
        Assert.Equal([1, 2, 3], Enumerable.Range(1, 3).Select(depth => (int)three.FindTransparencies(depth)!.Colors(10, 3)[200]));
        Assert.Null(three.FindTransparencies(4));
        Assert.Null(Tables(rule.Replace("LUTs", "None", StringComparison.Ordinal), palettes: true).FindTransparencies(0));
    }

    [Fact]
    public void TftdsTablesAreMadeBeforeTheCustomPalettes()
    {
        // Mod::loadBattlescapeResources makes them with the images' palettes, before loadExtraResources changes those.
        var tables = Tables("""
            customPalettes:
              - {type: BATTLE, target: PAL_BATTLESCAPE, palette: {7: [0, 250, 0]}}
            transparencyLUTs: [{colors: [[[0, 250, 0, 0], [0, 250, 0, 0], [0, 250, 0, 0], [0, 250, 0, 0]]]}]
            """, palettes: true, files: [("UFOGRAPH/D0.LBM", Lbm(5)), ("UFOGRAPH/D2.LBM", Lbm(6))]);

        Assert.Equal(5, tables.FindTransparencies(0)!.Colors(10, 0)[1]);
        // One table for each image that is there, in their order.
        Assert.Equal(6, tables.FindTransparencies(1)!.Colors(10, 0)[1]);
        Assert.Null(tables.FindTransparencies(2));

        static byte[] Lbm(int green) => RuntimePresentationContentTests.Lbm(
            [.. Enumerable.Range(0, 20).Select(color => ((byte)0, (byte)(color == green ? 240 : 0), (byte)0))], 256, (0, 0, 0));
    }

    [Fact]
    public void TftdsTablesAreThereWithoutATint()
    {
        var tables = Tables("", files: [("UFOGRAPH/D0.LBM", RuntimePresentationContentTests.Lbm([], 256, (0, 0, 0)))]);
        Assert.Equal(0, tables.FindTransparencies(0)!.Tints);
    }

    private static IReadOnlyList<ModTransparencies> Transparencies(string rules, string metadata = Config)
    {
        using var mods = new TwoMods(rules, addonMetadata: metadata);
        return PresentationRuleCatalog.Load(mods.Plan()).Special.Transparencies;
    }

    private static RuntimePresentationContent Tables(string rules, string metadata = Config, bool palettes = false, (string Path, byte[] Data)[]? files = null)
    {
        using var mods = new TwoMods(rules, addonMetadata: metadata);
        // A black game: PALETTES.DAT of zeros.
        if (palettes) mods.Write("game", "GEODATA/PALETTES.DAT", new byte[5 * (768 + 6)]);
        foreach (var (path, data) in files ?? []) mods.Write("game", path, data);
        var presentation = ContentSnapshotBuilder.Build(mods.Plan()).Content.Presentation;
        // Read while the files are there.
        presentation.FindTransparencies(0);
        return presentation;
    }
}
