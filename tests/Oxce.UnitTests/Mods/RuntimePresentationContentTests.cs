using System.Text;
using Oxce.Core.Graphics;
using Oxce.FixtureSupport;
using Oxce.Mods;
using Oxce.Mods.Rulesets;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

public sealed class RuntimePresentationContentTests
{
    [Fact]
    public void InterfacesProjectElementsWithUnsetValuesAsNull()
    {
        const string yaml = """
            interfaces:
              - type: IFACE
                palette: PAL_BASESCAPE
                parent: PARENT
                backgroundImage: BACK01.SCR
                altBackgroundImage: TAC00.SCR
                upgBackgroundImage: [[STR_A, A.SCR], [STR_B, B.SCR]]
                music: GMGEO
                sound: 7
                elements:
                  - id: window
                    pos: [8, 16]
                    color: 5
                    border: 7
                  - id: text
                    size: [100, 9]
                    color2: 3
                    custom: 2
                    TFTDMode: true
              - type: BARE
            """;
        var presentation = Build(yaml);

        var rule = presentation.GetInterface("IFACE");
        Assert.Equal(("PAL_BASESCAPE", "PARENT", "TAC00.SCR", "GMGEO"), (rule.Palette, rule.Parent, rule.AlternateBackgroundImage, rule.Music));
        // The fixture has no GEO.CAT, so none of its sounds is shared, and the first mod's range starts at 0.
        Assert.Equal((7, RuntimeInterfaceSounds.None), (rule.Sound, presentation.GetInterface("BARE").Sound));
        Assert.Equal(new RuntimeInterfaceElement(8, 16, null, null, 5, null, 7, 0, false), rule.GetElement("window"));
        Assert.Equal(new RuntimeInterfaceElement(null, null, 100, 9, null, 3, null, 2, true), rule.TryGetElement("text"));
        Assert.Null(rule.TryGetElement("missing"));
        Assert.Equal("Missing interface Element 'missing' in 'IFACE'",
            Assert.Throws<InvalidOperationException>(() => rule.GetElement("missing")).Message);
        Assert.Equal("Interface NONE not found", Assert.Throws<InvalidOperationException>(() => presentation.GetInterface("NONE")).Message);
    }

    [Fact]
    public void BackgroundImageTakesTheFirstResearchedUpgradeOnlyWithASave()
    {
        var rule = Build("interfaces: [{type: IFACE, backgroundImage: BACK.SCR, upgBackgroundImage: [[STR_A, A.SCR], [STR_B, B.SCR]]}]\n")
            .GetInterface("IFACE");

        Assert.Equal("BACK.SCR", rule.GetBackgroundImage(null));
        Assert.Equal("BACK.SCR", rule.GetBackgroundImage(static _ => false));
        Assert.Equal("B.SCR", rule.GetBackgroundImage(static research => research == "STR_B"));
        Assert.Equal("A.SCR", rule.GetBackgroundImage(static _ => true));
    }

    [Fact]
    public void ContentReadsTheGamePalettesFromTheModFiles()
    {
        using var fixture = new TemporaryModFixture("customPalettes: [{type: CUSTOM, target: PAL_NEW, palette: {1: [10, 20, 30]}}]\n");
        WriteBytes(fixture, "GEODATA/PALETTES.DAT", PalettesDat());
        var presentation = Snapshot(fixture);

        Assert.Equal(new Rgba32(4, 8, 12), presentation.GetPalette("PAL_BASESCAPE").Colors[1]);
        Assert.Equal(new Rgba32(10, 20, 30), presentation.GetPalette("PAL_NEW").Colors[1]);
        Assert.True(presentation.Palettes.ContainsKey("BACKUP_PAL_NEW"));
        Assert.False(presentation.Palettes.ContainsKey(RuntimePalettes.BackgroundPalettes));
        Assert.Equal("Palette NONE not found", Assert.Throws<InvalidOperationException>(() => presentation.GetPalette("NONE")).Message);
    }

    [Fact]
    public void GamePalettesAreThePaletteFileInOrderWithTheBattlescapeGradient()
    {
        var palettes = RuntimePalettes.Load(Files(("GEODATA/PALETTES.DAT", PalettesDat()), ("GEODATA/BACKPALS.DAT", [1, 2, 3, 4, 5, 6])), []);

        for (var index = 0; index < RuntimePalettes.GamePalettes.Length; index++)
        {
            var colors = palettes[RuntimePalettes.GamePalettes[index]].Colors;
            Assert.Equal(256, colors.Length);
            Assert.Equal(new Rgba32((byte)(index * 4), 4, 0, 0), colors[0]);
            Assert.Equal(new Rgba32((byte)(index * 4), 8, 12), colors[1]);
        }
        var battlescape = palettes[RuntimePalettes.Battlescape].Colors;
        Assert.Equal(new Rgba32(16, 8, 12), battlescape[1]);
        Assert.Equal(new Rgba32(16, 4, 4), battlescape[239]);
        Assert.Equal(new Rgba32(140, 152, 148), battlescape[240]);
        Assert.Equal(new Rgba32(3, 3, 6), battlescape[255]);
        var background = palettes[RuntimePalettes.BackgroundPalettes].Colors;
        Assert.Equal(128, background.Length);
        Assert.Equal(new Rgba32(4, 8, 12, 0), background[0]);
        Assert.Equal(new Rgba32(16, 20, 24), background[1]);
        Assert.Equal(default, background[2]);
    }

    [Fact]
    public void TftdImagesReplaceTheBattlescapePaletteWithTheirOwnAndABackColour()
    {
        var image = Lbm([(0, 0, 0), (9, 9, 9)], 20, (0, 0, 0));
        var palettes = RuntimePalettes.Load(Files(("GEODATA/PALETTES.DAT", PalettesDat()), ("UFOGRAPH/D0.LBM", image),
            ("UFOGRAPH/D2.LBM", image)), []);

        var battlescape = palettes[RuntimePalettes.Battlescape].Colors;
        Assert.Equal(new Rgba32(0, 0, 0, 0), battlescape[0]);
        Assert.Equal(new Rgba32(9, 9, 9), battlescape[1]);
        Assert.Equal(new Rgba32(0, 0, 0), battlescape[2]);
        Assert.Equal(new Rgba32(1, 1, 1), battlescape[20]);
        Assert.Equal(new Rgba32(1, 1, 1), battlescape[30]);
        Assert.Equal(new Rgba32(0, 5, 4), battlescape[255]);
        Assert.Equal(new Rgba32(2, 9, 24), palettes["PAL_BATTLESCAPE_2"].Colors[255]);
        Assert.False(palettes.ContainsKey("PAL_BATTLESCAPE_1"));
        Assert.False(palettes.ContainsKey("PAL_BATTLESCAPE_3"));
    }

    [Fact]
    public void BattlescapeStaysWithoutTheFirstTftdImage()
    {
        var palettes = RuntimePalettes.Load(Files(("GEODATA/PALETTES.DAT", PalettesDat()),
            ("UFOGRAPH/D1.LBM", Lbm([(0, 0, 0)], 20, (0, 0, 0)))), []);

        Assert.Equal(new Rgba32(140, 152, 148), palettes[RuntimePalettes.Battlescape].Colors[240]);
        Assert.Equal(new Rgba32(0, 10, 34), palettes["PAL_BATTLESCAPE_1"].Colors[255]);
    }

    [Fact]
    public void CustomPalettesCreateBlackTargetsAndSetColoursWithTheBlackDisambiguation()
    {
        var palettes = RuntimePalettes.Load(Files(("GEODATA/PALETTES.DAT", PalettesDat())),
        [
            Custom("PAL_GEOSCAPE", (1, 50, 60, 70), (20, 0, 4, 0), (2, 300, 0, 0)),
            Custom("NEW", (17, 0, 0, 0), (3, 0, 0, 0)),
        ]);

        var geoscape = palettes["PAL_GEOSCAPE"].Colors;
        Assert.Equal(new Rgba32(50, 60, 70), geoscape[1]);
        Assert.Equal(new Rgba32(1, 5, 1), geoscape[20]);
        Assert.Equal(new Rgba32(44, 0, 0), geoscape[2]);
        var created = palettes["NEW"].Colors;
        Assert.Equal(256, created.Length);
        Assert.Equal(new Rgba32(0, 0, 0, 0), created[0]);
        Assert.Equal(new Rgba32(1, 1, 1), created[17]);
        Assert.Equal(new Rgba32(0, 0, 0), created[3]);
        Assert.Equal(new Rgba32(0, 0, 0), created[200]);
        Assert.False(palettes.ContainsKey("BACKUP_NEW"));
    }

    [Fact]
    public void CustomPaletteOutsideThePaletteIsRefused()
    {
        var error = Assert.Throws<InvalidDataException>(() => RuntimePalettes.Load(
            Files(("GEODATA/BACKPALS.DAT", new byte[384])), [Custom(RuntimePalettes.BackgroundPalettes, (128, 1, 1, 1))]));

        Assert.Equal("Custom palette colour 128 is outside palette 'BACKPALS.DAT' of 128 colours.", error.Message);
        Assert.Throws<InvalidDataException>(() => RuntimePalettes.Load(Files(), [Custom("NEW", (-1, 1, 1, 1))]));
    }

    [Fact]
    public void RefusedCustomPalettesAreReportedAndSkippedWhole()
    {
        var refused = new List<(string Id, string Reason)>();
        var palettes = RuntimePalettes.Load(Files(("GEODATA/BACKPALS.DAT", new byte[384])),
        [
            Custom("A", "NEW", (1, 9, 9, 9), (256, 1, 1, 1)),
            KeyValuePair.Create("B", new CustomPaletteRule(RuntimePalettes.BackgroundPalettes, "p.pal", new Dictionary<int, PaletteColor>())),
            KeyValuePair.Create("C", new CustomPaletteRule("PAL_C", "missing.pal", new Dictionary<int, PaletteColor>())),
        ], (id, reason) => refused.Add((id, reason)));

        Assert.Equal(
        [
            ("A", "Custom palette colour 256 is outside palette 'NEW' of 256 colours."),
            ("B", "Custom palette file 'p.pal' sets 256 colours of palette 'BACKPALS.DAT' of 128 colours."),
            ("C", "Custom palette file 'missing.pal' for palette 'PAL_C' is missing."),
        ], refused);
        Assert.False(palettes.ContainsKey("NEW"));
        Assert.False(palettes.ContainsKey("PAL_C"));
    }

    [Fact]
    public void ARefusedCustomPaletteIsAnErrorDiagnosticOfTheContentBuild()
    {
        using var fixture = new TemporaryModFixture("customPalettes: [{type: CUSTOM, target: PAL_NEW, palette: {300: [1, 2, 3]}}]\n");
        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));

        Assert.False(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked));
        var diagnostic = Assert.Single(snapshot.Diagnostics, static d => d.Code == ModDiagnosticCodes.RefusedPresentationRule);
        Assert.Equal("Presentation customPalettes rule 'CUSTOM' is refused: Custom palette colour 300 is outside palette 'PAL_NEW' of 256 colours.",
            diagnostic.Message);
        Assert.Equal(1, snapshot.Content.Presentation.RefusedRules);
    }

    [Fact]
    public void CustomPalettesApplyInRuleIdOrder()
    {
        var palettes = RuntimePalettes.Load(Files(), [Custom("B", "PAL_X", (1, 2, 2, 2)), Custom("A", "PAL_X", (1, 1, 1, 1))]);

        Assert.Equal(new Rgba32(2, 2, 2), palettes["PAL_X"].Colors[1]);
    }

    [Fact]
    public void AMissingGamePaletteFileIsTheFileMapsErrorWhenAsked()
    {
        var presentation = Build("interfaces: []\n");

        Assert.Equal("FileRecord::at(GEODATA/PALETTES.DAT): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => presentation.GetPalette("BACKUP_PAL_GEOSCAPE")).Message);
        Assert.Equal("FileRecord::at(GEODATA/BACKPALS.DAT): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => presentation.GetPalette("BACKPALS.DAT")).Message);
    }

    [Fact]
    public void JascFilesSetEveryColourAsTheReferenceStreamReadsThem()
    {
        var text = "JASC-PAL\r\n0100\r\n256\r\n0 0 0\r\n1 2 3\r\n4 5\r\nx 7 8\r\n 9\t10 11 trailing\r\n99999999999 -2 1\r\n";
        var palettes = RuntimePalettes.Load(Files(("Resources/pal.pal", Encoding.ASCII.GetBytes(text))),
            [KeyValuePair.Create("JASC", new CustomPaletteRule("PAL_JASC", "Resources/pal.pal", new Dictionary<int, PaletteColor>()))]);

        var colors = palettes["PAL_JASC"].Colors;
        Assert.Equal(new Rgba32(0, 0, 0, 0), colors[0]);
        Assert.Equal(new Rgba32(1, 2, 3), colors[1]);
        Assert.Equal(new Rgba32(4, 5, 3), colors[2]);
        Assert.Equal(new Rgba32(0, 5, 3), colors[3]);
        Assert.Equal(new Rgba32(9, 10, 11), colors[4]);
        Assert.Equal(new Rgba32(255, 10, 11), colors[5]);
        Assert.Equal(new Rgba32(255, 10, 11), colors[6]);
        Assert.Equal(new Rgba32(255, 10, 11), colors[255]);
        Assert.Equal(new Rgba32(7, 0, 0), RuntimePalettes.Load(Files(("p.pal", Encoding.Latin1.GetBytes("a\nb\nc\n7\u00a08 9\n"))),
            [KeyValuePair.Create("J", new CustomPaletteRule("PAL_J", "p.pal", new Dictionary<int, PaletteColor>()))])["PAL_J"].Colors[0] with
        { Alpha = 255 });
        Assert.Equal("Custom palette file 'Resources/missing.pal' for palette 'PAL_JASC' is missing.",
            Assert.Throws<InvalidDataException>(() => RuntimePalettes.Load(Files(),
                [KeyValuePair.Create("JASC", new CustomPaletteRule("PAL_JASC", "Resources/missing.pal", new Dictionary<int, PaletteColor>()))])).Message);
    }

    [Fact]
    public void BackupsCopyEveryPalPaletteAfterTheCustomPalettesIntoBlackPalettes()
    {
        var palettes = RuntimePalettes.Load(Files(("GEODATA/PALETTES.DAT", PalettesDat()), ("GEODATA/BACKPALS.DAT", new byte[384])),
            [Custom("PAL_GEOSCAPE", (1, 50, 60, 70))]);

        var backup = palettes["BACKUP_PAL_GEOSCAPE"].Colors;
        Assert.Equal(new Rgba32(0, 4, 0, 0), backup[0]);
        Assert.Equal(new Rgba32(50, 60, 70), backup[1]);
        Assert.Equal(new Rgba32(0, 4, 4), backup[239]);
        var battlescapeBackup = palettes["BACKUP_PAL_BATTLESCAPE"].Colors;
        Assert.Equal(new Rgba32(140, 152, 148), battlescapeBackup[240]);
        Assert.False(palettes.ContainsKey("BACKUP_BACKPALS.DAT"));
        Assert.Equal(13, palettes.Count);
    }

    private static RuntimePresentationContent Build(string yaml)
    {
        using var fixture = new TemporaryModFixture(yaml);
        // The images the rules name are not written: their missing-resource errors stop the runtime link, not the projection.
        return ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation;
    }

    private static RuntimePresentationContent Snapshot(TemporaryModFixture fixture)
    {
        var snapshot = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root));
        Assert.True(snapshot.Capabilities.Has(ContentLoadStage.RuntimeLinked),
            string.Join(Environment.NewLine, snapshot.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        return snapshot.Content.Presentation;
    }

    private static void WriteBytes(TemporaryModFixture fixture, string path, byte[] data)
    {
        var full = Path.Combine(fixture.ModRoot, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }

    private static Func<string, byte[]?> Files(params (string Path, byte[] Data)[] files) =>
        path => files.FirstOrDefault(file => file.Path == path).Data;

    private static KeyValuePair<string, CustomPaletteRule> Custom(string target, params (int Index, int Red, int Green, int Blue)[] colors) =>
        Custom(target, target, colors);

    private static KeyValuePair<string, CustomPaletteRule> Custom(string id, string target, params (int Index, int Red, int Green, int Blue)[] colors) =>
        KeyValuePair.Create(id, new CustomPaletteRule(target, string.Empty,
            colors.ToDictionary(static c => c.Index, static c => new PaletteColor(c.Red, c.Green, c.Blue))));

    /// <summary>
    /// Five palettes of 6-bit colours, each followed by the 6-byte separator: palette p has colour 0 (p, 1, 0),
    /// colour 1 (p, 2, 3) and every other colour (p, 1, 1).
    /// </summary>
    internal static byte[] PalettesDat()
    {
        var data = new byte[5 * (768 + 6)];
        for (var palette = 0; palette < 5; palette++)
        {
            var offset = palette * (768 + 6);
            for (var color = 0; color < 256; color++)
            {
                data[offset + color * 3] = (byte)palette;
                data[offset + color * 3 + 1] = (byte)(color == 1 ? 2 : 1);
                data[offset + color * 3 + 2] = (byte)(color switch { 0 => 0, 1 => 3, _ => 1 });
            }
        }
        return data;
    }

    /// <summary>A 1x1 PBM whose CMAP has the given colours, padded with <paramref name="fill"/> up to <paramref name="count"/>.</summary>
    internal static byte[] Lbm((byte R, byte G, byte B)[] colors, int count, (byte R, byte G, byte B) fill)
    {
        var map = new List<byte>();
        for (var index = 0; index < count; index++)
        {
            var color = index < colors.Length ? colors[index] : fill;
            map.AddRange([color.R, color.G, color.B]);
        }
        byte[] header = [0, 1, 0, 1, 0, 0, 0, 0, 8, 0, 0, 0, 0, 0, 1, 1, 0, 1, 0, 1];
        var body = new List<byte>();
        body.AddRange("PBM "u8.ToArray());
        Chunk(body, "BMHD", header);
        Chunk(body, "CMAP", [.. map]);
        Chunk(body, "BODY", new byte[16]);
        var file = new List<byte>();
        Chunk(file, "FORM", [.. body]);
        return [.. file];
    }

    private static void Chunk(List<byte> output, string id, byte[] data)
    {
        output.AddRange(Encoding.ASCII.GetBytes(id));
        output.AddRange([(byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length]);
        output.AddRange(data);
        if (data.Length % 2 != 0) output.Add(0);
    }
}
