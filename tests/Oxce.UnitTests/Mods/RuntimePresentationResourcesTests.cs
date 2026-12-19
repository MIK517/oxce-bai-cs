using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Mods;

/// <summary>The presentation projection's fonts, constants, surfaces and globe surface sets (Phase 8 branch 1 S5).</summary>
public sealed class RuntimePresentationResourcesTests
{
    private static string FontFile(string lastId) => $$"""
        fonts:
          - id: FONT_A
            width: 4
            height: 2
            spacing: 1
            images:
              - file: A.bmp
                chars: "AB?"
              - file: B.bmp
                width: 2
                spacing: 3
                chars: "€"
          - id: FONT_MONO
            width: 4
            height: 2
            spacing: 1
            monospace: true
            images:
              - file: A.bmp
                chars: "XYZ"
          - id: {{lastId}}
            width: 4
            height: 2
            images:
              - file: A.bmp
                chars: "AB?"
        """;

    [Fact]
    public void FontsReadTheFontFileAndScanEachCellForItsGlyph()
    {
        using var fixture = new TemporaryModFixture("fontName: Fonts.dat\n");
        Write(fixture, "Language/Fonts.dat", System.Text.Encoding.UTF8.GetBytes(FontFile("FONT_C")));
        // An 8x4 image of 4x2 cells: A has pixels in columns 1 and 2, B is empty, ? fills column 3 of row 1's first cell.
        var pixels = new byte[8 * 4];
        pixels[0 * 8 + 1] = 5;
        pixels[1 * 8 + 2] = 5;
        pixels[2 * 8 + 3] = 7;
        Write(fixture, "Language/A.bmp", Bmp(8, 4, pixels));
        Write(fixture, "Language/B.bmp", Bmp(2, 2, [1, 1, 1, 1]));
        var presentation = Build(fixture);

        var font = presentation.GetFont("FONT_A");
        Assert.Equal((4, 2, 1, false), (font.Width, font.Height, font.Spacing, font.Monospace));
        Assert.Equal(new RuntimeFontGlyph(0, 1, 0, 2, 2), font.GetChar('A'));
        Assert.Equal(new RuntimeFontGlyph(0, -1, 0, 1, 2), font.GetChar('B'));
        Assert.Equal(new RuntimeFontGlyph(0, 3, 2, 1, 2), font.GetChar('?'));
        Assert.Equal(new RuntimeFontGlyph(1, 0, 0, 2, 2), font.GetChar('€'));
        Assert.Equal(font.GetChar('?'), font.GetChar('Q'));
        // A printable glyph adds its own image's spacing; blanks are fractions of the first image's width.
        Assert.Equal((5, 5), font.GetCharSize('€'));
        Assert.Equal((3, 3), font.GetCharSize('A'));
        Assert.Equal((2, 3), font.GetCharSize(' '));
        Assert.Equal((1, 3), font.GetCharSize(RuntimeFont.NonBreakingSpace));
        Assert.Equal((3, 3), font.GetCharSize('\t'));

        var mono = presentation.GetFont("FONT_MONO");
        Assert.Equal(new RuntimeFontGlyph(0, 4, 0, 4, 2), mono.GetChar('Y'));
        Assert.Equal(new RuntimeFontGlyph(0, 0, 2, 4, 2), mono.GetChar('Z'));
        // A monospace blank is a whole cell and the spacing.
        Assert.Equal((5, 3), mono.GetCharSize(' '));
        Assert.Equal(0, presentation.GetFont("FONT_C").Spacing);
        Assert.Equal("Font NONE not found", Assert.Throws<InvalidOperationException>(() => presentation.GetFont("NONE")).Message);
    }

    [Fact]
    public void ALaterFontOfTheSameIdReplacesTheEarlierAndAMissingFontFileLeavesNoFonts()
    {
        using var fixture = new TemporaryModFixture("fontName: Fonts.dat\n");
        Write(fixture, "Language/Fonts.dat", System.Text.Encoding.UTF8.GetBytes(FontFile("FONT_A")));
        Write(fixture, "Language/A.bmp", Bmp(8, 4, new byte[32]));
        Write(fixture, "Language/B.bmp", Bmp(2, 2, new byte[4]));

        Assert.Equal(0, Build(fixture).GetFont("FONT_A").Spacing);
        Assert.Empty(Build("constants: {}\n").Fonts);
    }

    [Fact]
    public void AFontImageTheFilesLackStopsTheFontsLoad()
    {
        using var fixture = new TemporaryModFixture("fontName: Fonts.dat\n");
        Write(fixture, "Language/Fonts.dat", "fonts: [{id: F, width: 2, height: 2, images: [{file: none.bmp, chars: A}]}]\n"u8.ToArray());

        Assert.Equal("FileRecord::at(Language/none.bmp): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => Build(fixture).Fonts).Message);
    }

    [Theory]
    [InlineData("{id: F, width: 2, height: 2, images: []}", "Font F has no images.")]
    [InlineData("{id: F, width: 0, height: 2, images: [{file: A.bmp, chars: A}]}", "A font image needs a positive cell size, not 0x2.")]
    [InlineData("{id: F, width: 2, height: -1, images: [{file: A.bmp, chars: A}]}", "A font image needs a positive cell size, not 2x-1.")]
    [InlineData("{id: F, width: 3, height: 2, images: [{file: A.bmp, chars: A}]}", "A font image of width 2 holds no 3-pixel cell.")]
    public void AFontTheReferenceCrashesOnIsRefused(string font, string message)
    {
        using var fixture = new TemporaryModFixture("fontName: Fonts.dat\n");
        Write(fixture, "Language/Fonts.dat", System.Text.Encoding.UTF8.GetBytes($"fonts: [{font}]\n"));
        Write(fixture, "Language/A.bmp", Bmp(2, 2, [1, 1, 1, 1]));

        Assert.Equal(message, Assert.Throws<InvalidDataException>(() => Build(fixture).GetFont("F")).Message);
    }

    [Fact]
    public void ACharacterOfAFontThatMapsNeitherItNorAQuestionMarkIsRefused()
    {
        using var fixture = new TemporaryModFixture("fontName: Fonts.dat\n");
        Write(fixture, "Language/Fonts.dat", "fonts: [{id: F, width: 2, height: 2, images: [{file: A.bmp, chars: A}]}]\n"u8.ToArray());
        Write(fixture, "Language/A.bmp", Bmp(2, 2, [1, 1, 1, 1]));
        var font = Build(fixture).GetFont("F");

        Assert.Equal(0, font.GetChar('A').Image);
        Assert.Equal("Font F maps neither U+0042 nor '?'.", Assert.Throws<InvalidOperationException>(() => font.GetChar('B')).Message);
        Assert.Throws<InvalidOperationException>(() => font.GetCharSize('B'));
    }

    [Fact]
    public void AnUnmappedPrintableCharacterIsSizedAsTheQuestionMarkWithItsImagesSpacing()
    {
        using var fixture = new TemporaryModFixture("fontName: Fonts.dat\n");
        Write(fixture, "Language/Fonts.dat",
            "fonts: [{id: F, width: 2, height: 2, spacing: 1, images: [{file: A.bmp, chars: A}, {file: B.bmp, spacing: 4, chars: '?'}]}]\n"u8.ToArray());
        Write(fixture, "Language/A.bmp", Bmp(2, 2, [1, 1, 1, 1]));
        Write(fixture, "Language/B.bmp", Bmp(2, 2, [0, 1, 0, 1]));

        Assert.Equal((5, 6), Build(fixture).GetFont("F").GetCharSize('Q'));
    }

    [Fact]
    public void AMissingGameFileIsTheReferencesExceptionWhenItsResourceIsAskedFor()
    {
        var presentation = Build("fontName: Font.dat\n");

        // The reference opens these two by name, and takes the other three from a folder listing and then misses the sprite
        // (modResources' getSurface), also for the two surfaces it makes from them.
        foreach (var (name, message) in new[]
                 {
                     ("INTERWIN.DAT", "FileRecord::at(GEODATA/INTERWIN.DAT): requested file not found."),
                     ("TAC00.SCR", "FileRecord::at(UFOGRAPH/TAC00.SCR): requested file not found."),
                     ("GEOBORD.SCR", "Sprite GEOBORD.SCR not found"), ("ALTGEOBORD.SCR", "Sprite GEOBORD.SCR not found"),
                     ("BACK07.SCR", "Sprite BACK07.SCR not found"), ("ALTBACK07.SCR", "Sprite BACK07.SCR not found"),
                     ("BACK06.SCR", "Sprite BACK06.SCR not found"),
                 })
            Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => presentation.GetSurface(name)).Message);
        Assert.Equal("FileRecord::at(Language/Font.dat): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => presentation.GetFont("FONT_BIG")).Message);
        Assert.Equal("FileRecord::at(GEOGRAPH/TEXTURE.DAT): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => presentation.GetSurfaceSet(RuntimeSurfaces.TextureSet)).Message);
    }

    [Fact]
    public void ConstantsReadTheCursorsSoundsAndCurrencyOverTheReferenceDefaults()
    {
        Assert.Equal(PresentationConstants.Default, Build("fontName: Font.dat\n").Constants);
        var constants = Build("""
            constants:
              - geoscapeCursor: 1
                windowPopup: [4, {index: 9, mod: master}]
              - windowPopup: [1, 2, 3, 4]
              - battlescapeCursor: 2
                buttonPress: 6
                extendedCurrencySymbol: "£"
            """).Constants;

        Assert.Equal((1, 252, 2, 252, 252), (constants.GeoscapeCursor, constants.BasescapeCursor, constants.BattlescapeCursor,
            constants.UfopaediaCursor, constants.GraphsCursor));
        Assert.Equal(new RuleIndexReference(6, "fixture"), constants.ButtonPress);
        // The later mapping's four sounds: only the first three are read.
        Assert.Equal([new RuleIndexReference(1, "fixture"), new RuleIndexReference(2, "fixture"), new RuleIndexReference(3, "fixture")],
            constants.WindowPopup);
        Assert.Equal([new RuleIndexReference(4, "fixture"), new RuleIndexReference(9, "master"), null], Build("""
            constants:
              windowPopup: [4, {index: 9, mod: master}]
            """).Constants.WindowPopup);
        Assert.Equal("£", constants.CurrencySymbol);
        Assert.Equal(144, PresentationConstants.Default.BattlescapeCursor);
    }

    [Fact]
    public void SurfacesLoadTheGeographImagesAndSingleImageSprites()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: BACK01.SCR
                singleImage: true
                width: 320
                height: 200
                files: {0: Resources/back.bmp}
            """);
        Write(fixture, "GEOGRAPH/back02.scr", [1, 2, 3]);
        Write(fixture, "GEOGRAPH/BACK01.SCR", [1]);
        Write(fixture, "GEOGRAPH/UP.SPK", [0xFE, 0xFF, 0x01, 0x00, 8, 9, 0xFD, 0xFF]);
        Write(fixture, "GEOGRAPH/LOW.BDY", [0xFF, 4]);
        Write(fixture, "GEODATA/INTERWIN.DAT", [6]);
        Write(fixture, "Resources/back.bmp", Bmp(2, 1, [3, 4]));
        var presentation = Build(fixture);

        var raw = presentation.GetSurface("BACK02.SCR");
        Assert.Equal((320, 200, 1, 3, 0), (raw.Width, raw.Height, raw.GetPixel(0, 0), raw.GetPixel(2, 0), raw.GetPixel(3, 0)));
        Assert.Equal((2, 1, 4), (presentation.GetSurface("BACK01.SCR").Width, presentation.GetSurface("BACK01.SCR").Height,
            presentation.GetSurface("BACK01.SCR").GetPixel(1, 0)));
        Assert.Equal((8, 9, 0), (presentation.GetSurface("UP.SPK").GetPixel(0, 0), presentation.GetSurface("UP.SPK").GetPixel(1, 0),
            presentation.GetSurface("UP.SPK").GetPixel(2, 0)));
        Assert.Equal((4, 4, 0), (presentation.GetSurface("LOW.BDY").GetPixel(0, 0), presentation.GetSurface("LOW.BDY").GetPixel(1, 0),
            presentation.GetSurface("LOW.BDY").GetPixel(2, 0)));
        Assert.Equal((160, 600, 6), (presentation.GetSurface("INTERWIN.DAT").Width, presentation.GetSurface("INTERWIN.DAT").Height,
            presentation.GetSurface("INTERWIN.DAT").GetPixel(0, 0)));
        Assert.Equal("Sprite NONE.SCR not found",
            Assert.Throws<InvalidOperationException>(() => presentation.GetSurface("NONE.SCR")).Message);
    }

    [Fact]
    public void TheBattlescapeSurfacesAreRefused()
    {
        using var fixture = new TemporaryModFixture("fontName: Font.dat\n");
        Write(fixture, "UFOGRAPH/MAN_0F0.BDY", [0xFF, 1]);
        Write(fixture, "UFOGRAPH/MAN_1M0.SPK", [0xFD, 0xFF]);
        Write(fixture, "UFOGRAPH/TAC01.BDY", [0xFF, 1]);
        Write(fixture, "UFOGRAPH/X.BDY", [0xFF, 1]);
        Write(fixture, "GEOGRAPH/X.SCR", [1]);
        var presentation = Build(fixture);

        Assert.Equal(1, presentation.GetSurface("X.SCR").GetPixel(0, 0));
        Assert.Throws<InvalidOperationException>(() => presentation.GetSurface("X.SPK"));
        // TAC01.BDY names TAC01.SCR, not TAC01.PCK.
        Assert.Throws<InvalidOperationException>(() => presentation.GetSurface("TAC01.PCK"));
        foreach (var name in new[] { "UNIBORD.PCK", "MAN_0F0.SPK", "MAN_1M0.SPK", "TAC01.SCR", "X.PCK" })
            Assert.Equal($"Surface {name} requires the battlescape resources (Phase 8 branch 3).",
                Assert.Throws<NotSupportedException>(() => presentation.GetSurface(name)).Message);
        // TAC00.SCR, the battle's window background, is the screens' (S16): without its game file it is the file map's.
        Assert.Equal("FileRecord::at(UFOGRAPH/TAC00.SCR): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => presentation.GetSurface("TAC00.SCR")).Message);
    }

    [Fact]
    public void TheBattlesWindowBackgroundIsLoadedRawFromUfograph()
    {
        using var fixture = new TemporaryModFixture("fontName: Font.dat\n");
        var tac00 = new byte[320 * 200];
        tac00[0] = 7;
        tac00[199 * 320 + 319] = 3;
        Write(fixture, "UFOGRAPH/TAC00.SCR", tac00);
        var surface = Build(fixture).GetSurface("TAC00.SCR");
        Assert.Equal((320, 200, 7, 3), (surface.Width, surface.Height, surface.GetPixel(0, 0), surface.GetPixel(319, 199)));
    }

    [Fact]
    public void ModResourcesMirrorsGeobordMovesBack07RowsAndRedrawsBack06ForTheManaSetting()
    {
        foreach (var mana in new[] { false, true })
        {
            using var fixture = new TemporaryModFixture(mana ? "mana: {enabled: true}\n" : "mana: {enabled: false}\n");
            var geobord = new byte[320 * 200];
            geobord[0] = 9;
            Write(fixture, "GEOGRAPH/GEOBORD.SCR", geobord);
            var back07 = new byte[320 * 200];
            back07[172 * 320 + 5] = 3;
            back07[109 * 320 + 314] = 2;
            Write(fixture, "GEOGRAPH/BACK07.SCR", back07);
            var back06 = new byte[320 * 200];
            back06[93 * 320] = 4;
            back06[199 * 320] = 6;
            back06[73 * 320 + 300] = 8;
            Write(fixture, "GEOGRAPH/BACK06.SCR", back06);
            var presentation = Build(fixture);

            if (!mana) AModsAltSurfacesAreKept(geobord, back07);
            var alt = presentation.GetSurface("ALTGEOBORD.SCR");
            Assert.Equal((768, 600), (alt.Width, alt.Height));
            Assert.All(new[] { (256, 200), (255, 200), (767, 200), (256, 199), (255, 199), (767, 199), (256, 599), (255, 599), (767, 599) },
                point => Assert.Equal(9, alt.GetPixel(point.Item1, point.Item2)));
            var alt07 = presentation.GetSurface("ALTBACK07.SCR");
            // Row 172 moves to 176 and row 168 then moves onto 172.
            Assert.Equal((3, 0, 2), (alt07.GetPixel(5, 176), alt07.GetPixel(5, 172), alt07.GetPixel(314, 119)));
            Assert.Equal(3, presentation.GetSurface("BACK07.SCR").GetPixel(5, 172));
            var info = presentation.GetSurface("BACK06.SCR");
            Assert.Equal(6, info.GetPixel(0, 89));
            Assert.Equal(4, info.GetPixel(0, 91));
            Assert.Equal(mana ? 6 : 0, info.GetPixel(0, 99));
            Assert.Equal(mana ? 0 : 6, info.GetPixel(0, 100));
            Assert.Equal(mana ? 0 : 8, info.GetPixel(300, 72));
        }
    }

    [Fact]
    public void AltBack07NeedsTheGamesFileEvenWhenAModReplacesBack07()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: BACK07.SCR
                singleImage: true
                files: {0: Resources/b07.bmp}
            """);
        Write(fixture, "Resources/b07.bmp", Bmp(1, 1, [2]));
        var presentation = Build(fixture);

        Assert.Equal(2, presentation.GetSurface("BACK07.SCR").GetPixel(0, 0));
        Assert.Equal("FileRecord::at(GEOGRAPH/BACK07.SCR): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => presentation.GetSurface("ALTBACK07.SCR")).Message);
    }

    private static void AModsAltSurfacesAreKept(byte[] geobord, byte[] back07)
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: ALTGEOBORD.SCR
                singleImage: true
                files: {0: Resources/geo.bmp}
              - type: ALTBACK07.SCR
                singleImage: true
                files: {0: Resources/b07.bmp}
            """);
        Write(fixture, "GEOGRAPH/GEOBORD.SCR", geobord);
        Write(fixture, "GEOGRAPH/BACK07.SCR", back07);
        Write(fixture, "Resources/geo.bmp", Bmp(1, 1, [1]));
        Write(fixture, "Resources/b07.bmp", Bmp(1, 1, [2]));
        var presentation = Build(fixture);

        Assert.Equal((1, 1, 1), (presentation.GetSurface("ALTGEOBORD.SCR").Width, presentation.GetSurface("ALTGEOBORD.SCR").Height,
            presentation.GetSurface("ALTGEOBORD.SCR").GetPixel(0, 0)));
        Assert.Equal((1, 2), (presentation.GetSurface("ALTBACK07.SCR").Width, presentation.GetSurface("ALTBACK07.SCR").GetPixel(0, 0)));
    }

    [Fact]
    public void ASingleImageReadsItsLowestKeyedFileAndALaterPackReplacesIt()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: BACK09.SCR
                singleImage: true
                files: {0: Resources/early.bmp}
              - type: BACK09.SCR
                singleImage: true
                files: {3: Resources/high.bmp, 1: Resources/low.bmp}
            """);
        Write(fixture, "Resources/early.bmp", Bmp(1, 1, [1]));
        Write(fixture, "Resources/high.bmp", Bmp(1, 1, [2]));
        Write(fixture, "Resources/low.bmp", Bmp(1, 1, [3]));

        Assert.Equal(3, Build(fixture).GetSurface("BACK09.SCR").GetPixel(0, 0));
    }

    [Fact]
    public void ASingleImageWithoutFilesIsRefused()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: BACK09.SCR
                singleImage: true
                files: {}
            """);

        Assert.Equal("Single image BACK09.SCR lists no files.",
            Assert.Throws<InvalidDataException>(() => Build(fixture).GetSurface("BACK09.SCR")).Message);
    }

    [Fact]
    public void ASurfaceThatCannotBeBuiltFailsForItselfOnlyAndAnotherIsReadOnce()
    {
        // Mod::lazyLoadSurface: only the asked-for surface's packs are loaded, so a bad image of one mod stops no other window.
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: BROKEN
                singleImage: true
                files: {0: Resources/broken.bmp}
              - type: EMPTY
                singleImage: true
                files: {}
              - type: GOOD
                singleImage: true
                files: {0: Resources/good.bmp}
            """);
        Write(fixture, "Resources/broken.bmp", [1, 2, 3]);
        Write(fixture, "Resources/good.bmp", Bmp(1, 1, [4]));
        Write(fixture, "UFOGRAPH/TAC00.SCR", [5]);
        var presentation = Build(fixture);

        Assert.Equal(5, presentation.GetSurface("TAC00.SCR").GetPixel(0, 0));
        Assert.Equal(4, presentation.GetSurface("GOOD").GetPixel(0, 0));
        Assert.Same(presentation.GetSurface("GOOD"), presentation.GetSurface("GOOD"));
        Assert.ThrowsAny<Exception>(() => presentation.GetSurface("BROKEN"));
        Assert.Throws<InvalidDataException>(() => presentation.GetSurface("EMPTY"));
        // Still answered after the failures.
        Assert.Equal(5, presentation.GetSurface("TAC00.SCR").GetPixel(0, 0));
    }

    [Fact]
    public void ASurfaceDecodesNoOtherPacksImage()
    {
        // The images of a large mod are hundreds of megabytes: a window's background reads its own file and no other.
        var read = new List<string>();
        static ExtraSpriteDeclaration Pack(string type) => new(type, 1, 1, true, 0, 0, new Dictionary<int, string> { [0] = type + ".bmp" }, null!);
        var catalog = new RuntimeSurfaceCatalog(path => { read.Add(path); return Bmp(1, 1, [4]); }, static _ => [],
            new Dictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> { ["A"] = [Pack("A")], ["B"] = [Pack("B")] }, manaEnabled: false);

        Assert.Equal(4, catalog.Find("A")!.GetPixel(0, 0));
        catalog.Find("A");
        Assert.Null(catalog.Find("C"));
        Assert.Equal(["A.bmp"], read);
    }

    [Fact]
    public void AWholeImageFrameOfAGlobeSetKeepsItsOwnSize()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: GlobeMarkers
                width: 2
                height: 1
                files: {4: Resources/marker.bmp}
            """);
        Write(fixture, "Resources/marker.bmp", Bmp(2, 1, [6, 7]));

        var frame = Build(fixture).GetSurfaceSet(RuntimeSurfaces.MarkerSet).Frames[4];
        Assert.Equal((2, 1, 6, 7), (frame.Width, frame.Height, frame.GetPixel(0, 0), frame.GetPixel(1, 0)));
    }

    [Fact]
    public void GlobeSetsReadTheTextureFramesAndTheModFrames()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: GlobeMarkers
                width: 6
                height: 3
                subX: 3
                subY: 3
                files: {2: Resources/markers.bmp}
            """);
        var textures = new byte[32 * 32 * 2 + 5];
        textures[32 * 32] = 7;
        Write(fixture, "GEOGRAPH/TEXTURE.DAT", textures);
        var cells = new byte[18];
        cells[3] = 5;
        Write(fixture, "Resources/markers.bmp", Bmp(6, 3, cells));
        var presentation = Build(fixture);

        var texture = presentation.GetSurfaceSet(RuntimeSurfaces.TextureSet);
        Assert.Equal([0, 1], texture.Frames.Keys.Order());
        Assert.Equal(7, texture.Frames[1].GetPixel(0, 0));
        var markers = presentation.GetSurfaceSet(RuntimeSurfaces.MarkerSet);
        Assert.Equal([2, 3], markers.Frames.Keys.Order());
        Assert.Equal((3, 3, 5), (markers.Frames[3].Width, markers.Frames[3].Height, markers.Frames[3].GetPixel(0, 0)));
        Assert.Same(markers, presentation.GetSurfaceSet(RuntimeSurfaces.MarkerSet));
        Assert.Equal("Surface set BASEBITS.PCK requires the geoscape's and basescape's surface sets (Phase 8 branches 7 and 8).",
            Assert.Throws<NotSupportedException>(() => presentation.GetSurfaceSet("BASEBITS.PCK")).Message);
        Assert.Equal("Surface set HANDOB.PCK requires the battlescape's surface sets (Phase 8 branch 3).",
            Assert.Throws<NotSupportedException>(() => presentation.GetSurfaceSet("HANDOB.PCK")).Message);
    }

    [Fact]
    public void ASubdividedFrameTakesTheSizeOfTheFrameItReplacesOrOfItsSet()
    {
        // ExtraSprites::loadSurfaceSet draws each cell into the set's frame: TEXTURE.DAT's stay 32x32, and GlobeMarkers takes its first pack's size.
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - type: TEXTURE.DAT
                width: 4
                height: 2
                subX: 2
                subY: 2
                files: {0: Resources/cells.bmp}
              - type: GlobeMarkers
                width: 3
                height: 2
                files: {0: Resources/marker.bmp}
              - type: GlobeMarkers
                width: 4
                height: 2
                subX: 2
                subY: 2
                files: {1: Resources/cells.bmp}
            """);
        var textures = new byte[32 * 32];
        textures[^1] = 7;
        Write(fixture, "GEOGRAPH/TEXTURE.DAT", textures);
        Write(fixture, "Resources/cells.bmp", Bmp(4, 2, [1, 2, 3, 4, 5, 6, 7, 8]));
        Write(fixture, "Resources/marker.bmp", Bmp(3, 2, [9, 9, 9, 9, 9, 9]));
        var presentation = Build(fixture);

        var texture = presentation.GetSurfaceSet(RuntimeSurfaces.TextureSet).Frames[0];
        // The image past the cell is drawn too, and the replaced frame's own pixels are cleared.
        Assert.Equal((32, 32, 1, 3, 0), (texture.Width, texture.Height, texture.GetPixel(0, 0), texture.GetPixel(2, 0), texture.GetPixel(31, 31)));
        var marker = presentation.GetSurfaceSet(RuntimeSurfaces.MarkerSet).Frames[2];
        Assert.Equal([3, 4, 0, 7, 8, 0], marker.Pixels.ToArray());
        Assert.Equal((3, 2), (marker.Width, marker.Height));
    }

    [Fact]
    public void DatFramesAreWholeRowMajorFramesAndIgnoreATrailingPartialFrame()
    {
        var data = new byte[2 * 4 + 3];
        for (var index = 0; index < data.Length; index++) data[index] = (byte)(index + 1);
        var frames = new Dictionary<int, RuntimeImage>();

        RuntimeImage.ReadDatFrames(data, 2, 2, frames);

        Assert.Equal([0, 1], frames.Keys.Order());
        Assert.Equal([1, 2, 3, 4], frames[0].Pixels.ToArray());
        Assert.Equal([5, 6, 7, 8], frames[1].Pixels.ToArray());
    }

    [Fact]
    public void CellsCopyFromTheImageAndPadPixelsOutsideIt()
    {
        // A 4x2 image declared as 6x2 with 3x2 cells: the second cell has one real column.
        byte[] image = [1, 2, 3, 4, 5, 6, 7, 8];

        Assert.Equal([1, 2, 3, 5, 6, 7], RuntimeImage.Copy(image, 4, 2, 0, 0, 3, 2).Pixels.ToArray());
        Assert.Equal([4, 0, 0, 8, 0, 0], RuntimeImage.Copy(image, 4, 2, 3, 0, 3, 2).Pixels.ToArray());
        Assert.Equal(image, RuntimeImage.Copy(image, 4, 2, 0, 0, 4, 2).Pixels.ToArray());
    }

    private static RuntimePresentationContent Build(string yaml)
    {
        using var fixture = new TemporaryModFixture(yaml);
        return Build(fixture);
    }

    private static RuntimePresentationContent Build(TemporaryModFixture fixture) =>
        ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation;

    internal static void Write(TemporaryModFixture fixture, string path, byte[] data)
    {
        var full = Path.Combine(fixture.ModRoot, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, data);
    }

    /// <summary>An uncompressed 8-bit BMP with a grey palette, rows stored bottom-up.</summary>
    internal static byte[] Bmp(int width, int height, byte[] pixels)
    {
        var stride = (width + 3) & ~3;
        var offset = 14 + 40 + 256 * 4;
        var data = new byte[offset + stride * height];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BitConverter.TryWriteBytes(data.AsSpan(2), data.Length);
        BitConverter.TryWriteBytes(data.AsSpan(10), offset);
        BitConverter.TryWriteBytes(data.AsSpan(14), 40);
        BitConverter.TryWriteBytes(data.AsSpan(18), width);
        BitConverter.TryWriteBytes(data.AsSpan(22), height);
        BitConverter.TryWriteBytes(data.AsSpan(26), (short)1);
        BitConverter.TryWriteBytes(data.AsSpan(28), (short)8);
        BitConverter.TryWriteBytes(data.AsSpan(46), 256);
        for (var color = 0; color < 256; color++)
            data[54 + color * 4] = data[55 + color * 4] = data[56 + color * 4] = (byte)color;
        for (var y = 0; y < height; y++)
            pixels.AsSpan(y * width, width).CopyTo(data.AsSpan(offset + (height - 1 - y) * stride));
        return data;
    }
}
