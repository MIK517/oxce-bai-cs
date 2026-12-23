using Oxce.Core.Options;
using Oxce.Engine.Battlescape;
using Oxce.FixtureSupport;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.TestSupport;
using Oxce.UnitTests.Formats;
using Xunit;
using static Oxce.UnitTests.Mods.RuntimePresentationResourcesTests;

namespace Oxce.UnitTests.Mods;

/// <summary>The surface sets and the battlescape's panels (Phase 8 branch 3 S7).</summary>
public sealed class RuntimeSurfaceSetTests
{
    [Theory]
    [InlineData("BASEBITS.PCK", "GEOGRAPH", 32, 40)]
    [InlineData("INTICON.PCK", "GEOGRAPH", 32, 40)]
    [InlineData("CURSOR.PCK", "UFOGRAPH", 32, 40)]
    [InlineData("SMOKE.PCK", "UFOGRAPH", 32, 40)]
    [InlineData("HIT.PCK", "UFOGRAPH", 32, 40)]
    [InlineData("X1.PCK", "UFOGRAPH", 128, 64)]
    [InlineData("BLANKS.PCK", "TERRAIN", 32, 40)]
    [InlineData("BIGOBS.PCK", "UNITS", 32, 48)]
    [InlineData("SECTOID.PCK", "UNITS", 32, 40)]
    [InlineData("TEXTURE.DAT", "GEOGRAPH", 32, 32)]
    [InlineData("SCANG.DAT", "GEODATA", 4, 4)]
    [InlineData("SPICONS.DAT", "UFOGRAPH", 32, 24)]
    [InlineData("MEDIBITS.DAT", "UFOGRAPH", 52, 58)]
    [InlineData("DETBLOB.DAT", "UFOGRAPH", 16, 16)]
    public void AGameSetReadsItsFileAtItsFramesSize(string name, string folder, int width, int height)
    {
        var files = new Files();
        if (name.EndsWith(".DAT", StringComparison.Ordinal))
        {
            var data = new byte[width * height * 2 + 1];
            data[width * height + width] = 7;
            files.Add($"{folder}/{name}", data);
        }
        else
        {
            files.AddPck($"{folder}/{name}", [], [(width, 7)]);
        }
        var set = files.Loader().Load(name, true)!;

        Assert.Equal((name, 2), (set.Name, set.Indexes.Count));
        var frame = set.Find(1)!;
        Assert.Equal((width, height, 7), (frame.Width, frame.Height, frame.GetPixel(0, 1)));
        Assert.Equal(0, set.Find(0)!.GetPixel(0, 1));
        Assert.Null(set.Find(2));
        // Without the file: the reference's own words.
        var missing = Assert.Throws<InvalidOperationException>(() => new Files().Loader().Load(name == "SECTOID.PCK" ? "CURSOR.PCK" : name, true)).Message;
        Assert.Equal(name switch
        {
            "BIGOBS.PCK" => "Surface set BIGOBS.PCK not found.",
            "SECTOID.PCK" => "FileRecord::at(UFOGRAPH/CURSOR.TAB): requested file not found.",
            _ => $"FileRecord::at({folder}/{(name.EndsWith(".PCK", StringComparison.Ordinal) ? name[..^3] + "TAB" : name)}): requested file not found.",
        }, missing);
    }

    [Fact]
    public void AnUnknownSetIsTheReferencesExceptionOrNothing()
    {
        using var fixture = new TemporaryModFixture("fontName: Font.dat\n");
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var presentation = content.Presentation;

        Assert.Equal("Sprite Set Pathfinding not found", Assert.Throws<InvalidOperationException>(() => presentation.GetSurfaceSet("Pathfinding")).Message);
        Assert.Null(presentation.FindSurfaceSet("Pathfinding"));
        Assert.Empty(presentation.GetSurfaceSet("Projectiles").Indexes);
        var sprites = new BattleSprites(presentation, content.BattleLook, hairBleach: true);
        Assert.Null(sprites.Find("Pathfinding"));
        Assert.Equal("Sprite Set Pathfinding not found", Assert.Throws<InvalidOperationException>(() => sprites.Set("Pathfinding")).Message);
    }

    [Theory]
    [InlineData("GlobeMarkers", 3, 3)]
    [InlineData("CustomArmorPreviews", 12, 20)]
    [InlineData("CustomItemPreviews", 12, 20)]
    [InlineData("TinyRanks", 7, 7)]
    [InlineData("Touch", 32, 24)]
    [InlineData("Projectiles", 3, 3)]
    [InlineData("UnderwaterProjectiles", 3, 3)]
    [InlineData("Pathfinding", 0, 0)]
    public void AnEmptySetTakesTheSizeOfThePackThatFillsIt(string name, int width, int height)
    {
        var files = new Files();
        files.Add("cells.bmp", Bmp(4, 2, [1, 2, 3, 4, 5, 6, 7, 8]));
        if (width != 0) Assert.Empty(files.Loader().Load(name, true)!.Indexes);
        else Assert.Null(files.Loader().Load(name, true));

        // The first pack's cells are 2x2; the second's 1x2 cells are drawn into frames of the set's size, which it no longer changes.
        var set = files.Loader(Pack(name, 4, 2, 2, 2, (0, "cells.bmp")), Pack(name, 4, 2, 1, 2, (2, "cells.bmp"))).Load(name, true)!;

        Assert.Equal([1, 2, 5, 6], set.Find(0)!.Pixels.ToArray());
        Assert.Equal([3, 4, 7, 8], set.Find(4)!.Pixels.ToArray());
        Assert.Equal(6, set.Indexes.Count);
        Assert.NotEqual((width, height), (set.Find(0)!.Width, set.Find(0)!.Height));
    }

    [Fact]
    public void AModsImagesAreReadWhenAFrameIsAskedForAndASheetOnce()
    {
        var files = new Files();
        files.AddPck("UNITS/sheet.pck", [(0, 9)], [(0, 9)], [(0, 9)]);
        files.Add("cells.bmp", Bmp(4, 1, [1, 2, 3, 4]));
        files.Add("whole.bmp", Bmp(2, 1, [5, 6]));
        files.Add("late.bmp", Bmp(2, 1, [7, 8]));
        var set = files.Loader(
            Pack("SHEET.PCK", 4, 1, 1, 1, (1, "cells.bmp")),
            Pack("SHEET.PCK", 32, 40, 0, 0, (2, "whole.bmp")),
            Pack("SHEET.PCK", 2, 1, 1, 1, (2, "late.bmp"))).Load("SHEET.PCK", true)!;

        Assert.Equal(["UNITS/sheet.TAB", "UNITS/sheet.pck"], files.Read);
        files.Read.Clear();
        Assert.Equal(9, set.Find(0)!.GetPixel(0, 0));
        // A cell is drawn into the game's frame, or into a new one of the set's size.
        foreach (var index in new[] { 1, 4 })
            Assert.Equal((32, 40, index), (set.Find(index)!.Width, set.Find(index)!.Height, set.Find(index)!.GetPixel(0, 0)));
        Assert.Same(set.Find(4), set.Find(4));
        Assert.Equal(["cells.bmp"], files.Read);
        // Frame 2 was a cell, then a whole image of its own size, whose size the last cell keeps.
        Assert.Equal((2, 1, 7), (set.Find(2)!.Width, set.Find(2)!.Height, set.Find(2)!.GetPixel(0, 0)));
        Assert.Equal((32, 40, 8), (set.Find(3)!.Width, set.Find(3)!.Height, set.Find(3)!.GetPixel(0, 0)));
    }

    [Fact]
    public void AFoldersImagesComeInNaturalOrderAndAnUnreadableOneTakesNoFrame()
    {
        var files = new Files();
        files.Add("Folder/walk10.bmp", Bmp(1, 1, [10]));
        files.Add("Folder/walk2.bmp", Bmp(1, 1, [2]));
        files.Add("Folder/walk1.bmp", [1, 2, 3]);
        files.Add("Folder/walk3.txt", [1]);
        files.Add("Folder/walk11.bmp", [1, 2, 3]);
        // A PCX image is one of the reference's; a TGA image is not found out by its library and a TIFF image is never 8-bit there.
        files.Add("Folder/walk4.pcx", IndexedImageCodecTests.Pcx(1, 1, 8, 1, 1, 1, [4]));
        files.Add("Folder/walk5.tga", [0, 1, 1, 0]);
        files.Add("Folder/walk6.tif", [.. "II*"u8, 0]);
        // It ends before its second row.
        files.Add("Folder/walk7.png", IndexedPngCodecTests.Png(1, 2, 8, 3, "0001", "0A0B0C0D0E0F"));
        files.AddPck("UNITS/SHEET.PCK", [(0, 9)], [(0, 9)], [(0, 9)], [(0, 9)], [(0, 9)]);

        var set = files.Loader(Pack("SHEET.PCK", 1, 1, 0, 0, (1, "Folder/"))).Load("SHEET.PCK", true)!;

        Assert.Equal([9, 2, 4, 10], Enumerable.Range(0, 4).Select(index => (int)set.Find(index)!.GetPixel(0, 0)));
        // The last image's frame was cleared for it, and it could not be read.
        Assert.Null(set.Find(4));
        // The reference logs each one by its file.
        Assert.Equal(["Folder/walk1.bmp", "Folder/walk5.tga", "Folder/walk6.tif", "Folder/walk7.png", "Folder/walk11.bmp"], files.Warnings.Select(static line => line.Split(':')[0]));
    }

    [Fact]
    public void AnImageThatCannotBeReadFailsForItsOwnFramesAlone()
    {
        var files = new Files();
        files.AddPck("UNITS/SHEET.PCK", [(0, 9)], [(0, 9)]);
        files.Add("good.bmp", Bmp(1, 1, [4]));
        files.Add("whole.bmp", [1, 2, 3]);
        files.Add("cells.bmp", [1, 2, 3]);
        var set = files.Loader(
            Pack("SHEET.PCK", 1, 1, 0, 0, (1, "good.bmp"), (2, "whole.bmp")),
            Pack("SHEET.PCK", 2, 1, 1, 1, (3, "cells.bmp"))).Load("SHEET.PCK", true)!;
        files.Read.Clear();

        // Asked for again, it is not read again.
        foreach (var (index, file) in new[] { (2, "whole.bmp"), (2, "whole.bmp"), (3, "cells.bmp"), (4, "cells.bmp"), (3, "cells.bmp") })
            Assert.StartsWith(file + ": ", Assert.Throws<InvalidDataException>(() => set.Find(index)).Message, StringComparison.Ordinal);
        Assert.Equal(["whole.bmp", "cells.bmp"], files.Read);
        Assert.Equal([9, 4], Enumerable.Range(0, 2).Select(index => (int)set.Find(index)!.GetPixel(0, 0)));
        Assert.Empty(files.Warnings);
    }

    [Theory]
    // Above the mod's thousand frames, which count only in a set with a limit; the highest integer is a limit, though.
    [InlineData("SHEET.PCK", 999, true)]
    [InlineData("SHEET.PCK", 5000, true)]
    [InlineData("SHEET.PCK", int.MaxValue - 2, true)]
    [InlineData("SHEET.PCK", int.MaxValue - 1, false)]
    [InlineData("SHEET.PCK", -1, false)]
    [InlineData("HANDOB.PCK", 998, true)]
    [InlineData("HANDOB.PCK", 999, false)]
    public void ASubdividedImagesLastFrameIsHeldAgainstTheModsRangeInACountedSetOnly(string name, int first, bool loads)
    {
        using var fixture = new TwoMods($"extraSprites:\n  - {{type: {name}, width: 2, height: 1, subX: 1, subY: 1, files: {{{first}: b.bmp}}}}\n");
        fixture.Write("addon", "b.bmp", Bmp(2, 1, [5, 6]));
        var (pck, tab) = Pck([(0, 1)]);
        fixture.Write("game", "UNITS/HANDOB.PCK", pck);
        fixture.Write("game", "UNITS/HANDOB.TAB", tab);
        var snapshot = ContentSnapshotBuilder.Build(fixture.Plan());

        Assert.Equal(loads, snapshot.Capabilities.Has(Oxce.Mods.Rulesets.ContentLoadStage.ResourcesResolved));
        if (!loads)
        {
            Assert.Equal(Oxce.Mods.ModDiagnosticCodes.InvalidResourceDescriptor, Assert.Single(snapshot.Diagnostics).Code);
            return;
        }
        var offset = name == "HANDOB.PCK" ? 1000 : 0;
        var set = snapshot.Content.Presentation.GetSurfaceSet(name);
        Assert.Equal([5, 6], new[] { first + offset, first + offset + 1 }.Select(index => (int)set.Find(index)!.GetPixel(0, 0)));
    }

    [Fact]
    public void OnlyTheCountedSetsMoveAModsFramesIntoItsRange()
    {
        // SurfaceSet's shared frames: the counts of loadVanillaResources, and no limit for any other set, such as a unit's sheet.
        using var fixture = new TwoMods("""
            extraSprites:
              - {type: HANDOB.PCK, width: 1, height: 1, files: {0: a.bmp, 1: a.bmp}}
              - {type: X1.PCK, width: 1, height: 1, files: {1: a.bmp, 2: a.bmp}}
              - {type: Projectiles, width: 1, height: 1, files: {384: a.bmp, 385: a.bmp}}
              - {type: SHEET.PCK, width: 1, height: 1, files: {0: a.bmp, 5: a.bmp, 2000: a.bmp}}
              - {type: NEW, width: 2, height: 1, subX: 1, subY: 1, files: {3: b.bmp}}
              - {type: FOLDER, width: 1, height: 1, files: {4: walk/}}
            """);
        fixture.Write("addon", "a.bmp", Bmp(1, 1, [4]));
        fixture.Write("addon", "b.bmp", Bmp(2, 1, [5, 6]));
        fixture.Write("addon", "walk/w10.bmp", Bmp(1, 1, [10]));
        fixture.Write("addon", "walk/w9.bmp", Bmp(1, 1, [9]));
        foreach (var (path, frames) in new[] { ("UNITS/HANDOB.PCK", 1), ("UNITS/SHEET.PCK", 1), ("UFOGRAPH/SMOKE.PCK", 2), ("UFOGRAPH/X1.PCK", 1) })
        {
            var (pck, tab) = Pck([.. Enumerable.Repeat<(int, byte)[]>([(0, 1)], frames)]);
            fixture.Write("game", path, pck);
            fixture.Write("game", Path.ChangeExtension(path, ".TAB"), tab);
        }
        var snapshot = ContentSnapshotBuilder.Build(fixture.Plan());
        Assert.True(snapshot.Capabilities.Has(Oxce.Mods.Rulesets.ContentLoadStage.RuntimeLinked), string.Join("\n", snapshot.Diagnostics.Select(static item => item.Message)));

        Check("HANDOB.PCK", [0, 1001], [0, 1001]);
        Check("X1.PCK", [0, 1, 1002], [1, 1002]);
        Check("Projectiles", [384, 1385], [384, 1385]);
        Check("SHEET.PCK", [0, 5, 2000], [0, 5, 2000]);
        Check("NEW", [3, 4], [3, 4]);
        Check("FOLDER", [4, 5], [4, 5]);
        Assert.Equal(4, snapshot.Content.Presentation.GetSurfaceSet("HANDOB.PCK").Find(0)!.GetPixel(0, 0));
        Assert.Equal(9, snapshot.Content.Presentation.GetSurfaceSet("FOLDER").Find(4)!.GetPixel(0, 0));
        Assert.EndsWith("w9.bmp", snapshot.Content.Resources.Descriptors.Single(static item => item.OwnerId == "FOLDER" && item.RuntimeIndex == 4).CanonicalPath,
            StringComparison.OrdinalIgnoreCase);

        void Check(string name, int[] frames, int[] descriptors)
        {
            Assert.Equal(frames, snapshot.Content.Presentation.GetSurfaceSet(name).Indexes.Order());
            Assert.Equal(descriptors, snapshot.Content.Resources.Descriptors.Where(item => item.Kind == ResourceKind.Sprite && item.OwnerId == name)
                .Select(static item => item.RuntimeIndex!.Value).Order());
        }
    }

    [Fact]
    public void TheHairOfThePersonalArmorIsBleachedInTheGamesFramesOnly()
    {
        // Rows 6 to 8 above Face + 5, row 9 above Face + 6; the fall's columns 11 to 19 of rows 0 to 23 above Face + 6.
        (int X, int Y, byte Color, byte Bleached)[] chest =
            [(0, 5, 0x68, 0x68), (0, 6, 0x65, 0x65), (31, 6, 0x66, 0x90), (4, 8, 0x6F, 0x99), (4, 9, 0x66, 0x66), (5, 9, 0x67, 0x91), (6, 8, 0x70, 0x70), (5, 10, 0x68, 0x68)];
        (int X, int Y, byte Color, byte Bleached)[] fall =
            [(10, 0, 0x68, 0x68), (11, 0, 0x68, 0x92), (12, 0, 0x66, 0x66), (19, 23, 0x6F, 0x99), (20, 23, 0x68, 0x68), (11, 24, 0x68, 0x68)];
        var files = new Files();
        files.AddPck("UNITS/XCOM_1.PCK", Frames(267, index => index is 31 or >= 32 and < 40 or 40 ? chest : index is >= 263 ? fall : []));
        files.Add("mod.bmp", Bmp(1, 7, [0, 0, 0, 0, 0, 0, 0x68]));

        var set = files.Loader(Pack("XCOM_1.PCK", 1, 7, 0, 0, (33, "mod.bmp"))).Load("XCOM_1.PCK", hairBleach: true)!;
        foreach (var index in new[] { 32, 39 }) Check(set, index, chest, bleached: true);
        foreach (var index in new[] { 264, 266 }) Check(set, index, fall, bleached: true);
        foreach (var index in new[] { 31, 40 }) Check(set, index, chest, bleached: false);
        Check(set, 263, fall, bleached: false);
        Assert.Equal(0x68, set.Find(33)!.GetPixel(0, 6));
        Check(files.Loader().Load("XCOM_1.PCK", hairBleach: false)!, 32, chest, bleached: false);

        // A sheet that is too short is left as it is; the reference reads a null frame.
        var brief = new Files();
        brief.AddPck("UNITS/XCOM_1.PCK", chest.Select(static pixel => (pixel.X + pixel.Y * 32, pixel.Color)).ToArray());
        Assert.Single(brief.Loader().Load("XCOM_1.PCK", hairBleach: true)!.Indexes);
    }

    [Theory]
    [InlineData("TDXCOM_0.PCK", false)]
    [InlineData("TDXCOM_1.PCK", false)]
    [InlineData("TDXCOM_2.PCK", true)]
    public void TheHairOfTftdsArmorsIsBleached(string name, bool ion)
    {
        // Only the ion armor's own colours are moved in every frame, after the rest: 153, 151, 148, 147 and the women's hair colours.
        byte Body(byte color) => !ion ? color : (byte)(color switch { 153 => 0x8C, 151 => 0x8A, 148 => 0x84, 147 => 0x82, >= 0x10 and < 0x20 => 0x80 + (color & 15), _ => color });
        (int X, int Y, byte Color, byte Bleached)[] woman =
            [(0, 5, 0x13, Body(0x13)), (0, 6, 0x13, 0x43), (31, 17, 0x1F, 0x4F), (0, 18, 0x13, Body(0x13)), (1, 6, 0x20, 0x20), (1, 0, 0xA5, 0xE5), (1, 39, 0xAF, 0xEF), (2, 0, 153, Body(153))];
        (int X, int Y, byte Color, byte Bleached)[] man = [(0, 6, 0x13, Body(0x13)), (1, 39, 0xA0, 0xE0), (2, 0, 148, Body(148)), (3, 0, 147, Body(147))];
        (int X, int Y, byte Color, byte Bleached)[] fall =
            [(0, 0, 151, 0xE9), (1, 16, 0x8F, 0xEF), (2, 16, 0x80, 0xE0), (0, 17, 151, Body(151)), (1, 17, 0x81, 0x81), (2, 30, 0xA1, 0xE1)];
        (int X, int Y, byte Color, byte Bleached)[] other = [(0, 6, 0x13, Body(0x13)), (1, 6, 0xA5, 0xA5), (2, 6, 153, Body(153)), (3, 6, 0x82, 0x82)];
        var files = new Files();
        files.AddPck("UNITS/" + name, Frames(279, index => index is 256 or 257 ? fall : index is >= 262 and < 270 ? woman : index is >= 270 and < 278 ? man : other));

        var set = files.Loader().Load(name, hairBleach: true)!;
        foreach (var index in new[] { 0, 255, 258, 261, 278 }) Check(set, index, other, bleached: true);
        foreach (var index in new[] { 256, 257 }) Check(set, index, fall, bleached: true);
        foreach (var index in new[] { 262, 269 }) Check(set, index, woman, bleached: true);
        foreach (var index in new[] { 270, 277 }) Check(set, index, man, bleached: true);
        // Three pixels of the ion armor that the women's hair took: 16 and 20 become the armor's.
        foreach (var (index, x, y, color) in new[] { (262, 18, 14, 0x80), (265, 19, 12, 0x84), (268, 13, 14, 0x80) })
            Assert.Equal(ion ? color : 0, set.Find(index)!.GetPixel(x, y));
        Check(files.Loader().Load(name, hairBleach: false)!, 262, woman, bleached: false);
    }

    [Fact]
    public void ThePanelsAndTheInventorysImagesComeFromUfograph()
    {
        using var fixture = new TemporaryModFixture("""
            extraSprites:
              - {type: SCANBORD.PCK, singleImage: true, files: {0: scan.bmp}}
            """);
        byte[] Spk(byte color) => [0xFE, 0xFF, 0x01, 0x00, color, 9, 0xFD, 0xFF];
        Write(fixture, "UFOGRAPH/ICONS.PCK", Spk(1));
        Write(fixture, "UFOGRAPH/tac01.scr", Spk(2));
        Write(fixture, "UFOGRAPH/TAC01.BDY", [0xFF, 3]);
        Write(fixture, "UFOGRAPH/MAN_0F0.BDY", [0xFF, 4]);
        Write(fixture, "UFOGRAPH/MAN_1M0.BDY", [0xFF, 5]);
        Write(fixture, "UFOGRAPH/man_1m0.spk", Spk(6));
        Write(fixture, "UFOGRAPH/DETBORD.BDY", [0xFF, 7]);
        Write(fixture, "UFOGRAPH/SCANBORD.PCK", Spk(8));
        Write(fixture, "UFOGRAPH/OTHER.PCK", Spk(9));
        Write(fixture, "GEOGRAPH/MAN_0F0.SPK", Spk(10));
        Write(fixture, "GEOGRAPH/X.SCR", [11]);
        Write(fixture, "scan.bmp", Bmp(1, 1, [12]));
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var presentation = content.Presentation;
        var sprites = new BattleSprites(presentation, content.BattleLook, hairBleach: true);

        // The battle's images replace the geoscape's, BDY the SPK panels, an SPK image a BDY one, and a mod's all of them.
        foreach (var (name, color) in new[] { ("ICONS.PCK", 1), ("TAC01.SCR", 3), ("MAN_0F0.SPK", 4), ("MAN_1M0.SPK", 6), ("DETBORD.PCK", 7), ("SCANBORD.PCK", 12), ("X.SCR", 11) })
            Assert.Equal(color, sprites.Surface(name).GetPixel(0, 0));
        Assert.Equal((320, 200, 9), (sprites.Surface("ICONS.PCK").Width, sprites.Surface("ICONS.PCK").Height, sprites.Surface("ICONS.PCK").GetPixel(1, 0)));
        foreach (var name in new[] { "UNIBORD.PCK", "MEDIBORD.PCK", "DETBORD2.PCK", "TAC01.PCK", "OTHER.PCK", "MAN_0F0.PCK" })
            Assert.Equal($"Sprite {name} not found", Assert.Throws<InvalidOperationException>(() => presentation.GetSurface(name)).Message);
        // TAC00.SCR is opened by name.
        Assert.Equal("FileRecord::at(UFOGRAPH/TAC00.SCR): requested file not found.",
            Assert.Throws<InvalidOperationException>(() => presentation.GetSurface("TAC00.SCR")).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheUnitInfoScreensRowsAreRedrawnForTheManaSetting(bool mana)
    {
        using var fixture = new TemporaryModFixture($"mana: {{enabled: {(mana ? "true" : "false")}}}\nextraSprites:\n  - {{type: UNIBORD.PCK, singleImage: true, files: {{0: info.bmp}}}}\n");
        // Each row has its number for a colour, which shows the row that each pixel was copied from.
        var pixels = new byte[320 * 200];
        for (var index = 0; index < pixels.Length; index++) pixels[index] = (byte)(index / 320);
        Write(fixture, "info.bmp", Bmp(320, 200, pixels));
        var info = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content.Presentation.GetSurface("UNIBORD.PCK");

        // The old lines, the new ones, then without mana the graph's top eight rows further down and with it the last row's line gone.
        var left = Enumerable.Range(0, 200).Select(static row => (byte)row).ToArray();
        for (var row = 39; row < 199; row += 10) left[row] = 30;
        var right = Enumerable.Range(0, 200).Select(static row => (byte)row).ToArray();
        int[] lines = mana ? [191, 182, 173, 164, 155, 146, 137, 128, 119, 110, 101, 92, 83, 74, 65, 56, 47, 38, 29] : [190, 181, 172, 163, 154, 145, 136, 127, 118, 109, 100, 91, 82, 73, 64, 55, 46];
        foreach (var row in lines) left[row] = 199;
        foreach (var rows in new[] { left, right })
        {
            if (mana)
            {
                rows[199] = 30;
                continue;
            }
            for (var row = 30; row <= 37; row++) rows[row] = (byte)(row - 8);
            for (var row = 22; row <= 29; row++) rows[row] = 0;
        }
        Assert.Equal(left, Enumerable.Range(0, 200).Select(row => info.GetPixel(168, row)));
        Assert.Equal(right, Enumerable.Range(0, 200).Select(row => info.GetPixel(169, row)));
        Assert.Equal(right, Enumerable.Range(0, 200).Select(row => info.GetPixel(319, row)));
    }

    [Fact]
    public void TheServiceGivesFramesAndTerrainsAsSurfacesUntilTheBattleEnds()
    {
        using var fixture = new TemporaryModFixture("extraSprites:\n  - {type: ROCKS.PCK, width: 1, height: 1, files: {0: a.bmp}}\n");
        Write(fixture, "a.bmp", Bmp(1, 1, [4]));
        (int, byte)[] hair = [(6 * 32, 0x66)];
        foreach (var (path, frames) in new (string, (int, byte)[][])[] { ("TERRAIN/ROCKS", [[], [(33, 7)]]), ("UNITS/XCOM_1", [.. Enumerable.Repeat(hair, 33)]) })
        {
            var (pck, tab) = Pck(frames);
            Write(fixture, path + ".PCK", pck);
            Write(fixture, path + ".TAB", tab);
        }
        Write(fixture, "TERRAIN/ROCKS.MCD", new byte[62]);
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var presentation = content.Presentation;
        var sprites = new BattleSprites(presentation, content.BattleLook, hairBleach: true);

        var rocks = sprites.Terrain("ROCKS");
        Assert.Equal((32, 40, 7), (rocks.Frame(1)!.Width, rocks.Frame(1)!.Height, rocks.Frame(1)!.GetPixel(1, 1)));
        Assert.Same(rocks.Frame(1), rocks.Frame(1));
        // Drawn from the set's image, not from a copy; the option loads no second one of a set that it does not change.
        Assert.True(sprites.Set("ROCKS.PCK").Frame(0)!.Pixels.Overlaps(presentation.GetSurfaceSet("ROCKS.PCK").Find(0)!.Pixels));
        Assert.Same(presentation.GetSurfaceSet("ROCKS.PCK", hairBleach: false), presentation.GetSurfaceSet("ROCKS.PCK"));
        Assert.NotSame(presentation.GetSurfaceSet("XCOM_1.PCK", hairBleach: false), presentation.GetSurfaceSet("XCOM_1.PCK"));
        // No extraSprites change a terrain, and an index without a sprite draws nothing.
        Assert.Equal(32, rocks.Frame(0)!.Width);
        Assert.Null(rocks.Frame(2));
        Assert.Same(rocks, sprites.Terrain("ROCKS"));
        var rock = sprites.TerrainObject("ROCKS", 0);
        Assert.Same(rock, sprites.TerrainObject("ROCKS", 0));
        sprites.ReleaseTerrains();
        Assert.NotSame(rocks, sprites.Terrain("ROCKS"));
        // The objects hold the sprites, so they go too, and are read again.
        Assert.NotSame(rock, sprites.TerrainObject("ROCKS", 0));
        Assert.Equal("FileRecord::at(TERRAIN/NONE.TAB): requested file not found.", Assert.Throws<InvalidOperationException>(() => sprites.Terrain("NONE")).Message);
        // The option reaches the soldiers' sheet.
        Assert.Same(sprites.Set("XCOM_1.PCK"), sprites.Find("XCOM_1.PCK"));
        Assert.Equal(0x90, sprites.Set("XCOM_1.PCK").Frame(32)!.GetPixel(0, 6));
        // The application gives the service the option as it was at the load, whatever the player chooses later.
        foreach (var bleach in new[] { true, false })
        {
            var loaded = new GameContent(content, null!, UserOptions.Defaults.With("battleHairBleach", bleach ? "true" : "false"), "fixture", ["fixture"]) { LanguageWarnings = null! };
            var later = loaded with { Options = UserOptions.Defaults.With("battleHairBleach", bleach ? "false" : "true") };
            Assert.Equal(bleach ? 0x90 : 0x66, later.BattleSprites.Set("XCOM_1.PCK").Frame(32)!.GetPixel(0, 6));
        }
    }

    private static void Check(RuntimeSurfaceSet set, int index, (int X, int Y, byte Color, byte Bleached)[] pixels, bool bleached)
    {
        foreach (var (x, y, color, changed) in pixels)
            Assert.True((bleached ? changed : color) == set.Find(index)!.GetPixel(x, y), $"Frame {index} at {x},{y}: {set.Find(index)!.GetPixel(x, y):X2}");
    }

    private static (int, byte)[][] Frames(int count, Func<int, (int X, int Y, byte Color, byte Bleached)[]> pixels) =>
        [.. Enumerable.Range(0, count).Select(index => pixels(index).Select(static pixel => (pixel.X + pixel.Y * 32, pixel.Color)).ToArray())];

    private static ExtraSpriteDeclaration Pack(string type, int width, int height, int subX, int subY, params (int Index, string File)[] files) =>
        new(type, width, height, false, subX, subY, files.ToDictionary(static file => file.Index, static file => file.File), null!);

    /// <summary>A PCK file and its offsets; each frame's pixels by position.</summary>
    private static (byte[] Pck, byte[] Tab) Pck(params (int Position, byte Color)[][] frames)
    {
        var data = new List<byte>();
        foreach (var frame in frames)
        {
            data.Add(0);
            var at = 0;
            foreach (var (position, color) in frame.OrderBy(static pixel => pixel.Position))
            {
                for (var skip = position - at; skip > 0; skip -= 255) data.AddRange([254, (byte)Math.Min(skip, 255)]);
                data.Add(color);
                at = position + 1;
            }
            data.Add(255);
        }
        var tab = new byte[frames.Length * 2];
        // The first four bytes tell two-byte offsets from four-byte ones.
        Array.Fill(tab, (byte)1);
        return ([.. data], tab);
    }

    /// <summary>A virtual file system in memory, which notes what is read.</summary>
    private sealed class Files
    {
        private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Read { get; } = [];

        public List<string> Warnings { get; } = [];

        public void Add(string path, byte[] data) => _files.Add(path, data);

        public void AddPck(string path, params (int Position, byte Color)[][] frames)
        {
            var (pck, tab) = Pck(frames);
            Add(path, pck);
            Add(Path.ChangeExtension(path, ".TAB"), tab);
        }

        public RuntimeSurfaceSetLoader Loader(params ExtraSpriteDeclaration[] packs) => new(
            path =>
            {
                Read.Add(path);
                return _files.GetValueOrDefault(path);
            },
            folder => [.. _files.Keys.Where(path => path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)],
            packs.GroupBy(static pack => pack.Type).ToDictionary(static group => group.Key, static group => (IReadOnlyList<ExtraSpriteDeclaration>)[.. group]), null, warn: Warnings.Add);
    }

    /// <summary>A master and an add-on of one reserved space each, so the add-on's range starts at 1000.</summary>
    internal sealed class TwoMods : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"oxce-surface-sets-{Guid.NewGuid():N}");

        public TwoMods(string addonRules, string masterRules = "", string masterMetadata = "", string addonMetadata = "")
        {
            Write("game", "metadata.yml", System.Text.Encoding.UTF8.GetBytes("id: game\nname: game\nversion: 1.0\nisMaster: true\n" + masterMetadata));
            Write("game", "Ruleset/rules.rul", System.Text.Encoding.UTF8.GetBytes(masterRules));
            Write("addon", "metadata.yml", System.Text.Encoding.UTF8.GetBytes("id: addon\nname: addon\nversion: 1.0\nmaster: game\n" + addonMetadata));
            Write("addon", "Ruleset/rules.rul", System.Text.Encoding.UTF8.GetBytes(addonRules));
        }

        public void Write(string mod, string path, byte[] data)
        {
            var full = Path.Combine(_root, mod, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, data);
        }

        public Oxce.Mods.Loading.ModLoadPlan Plan() => TestFixtures.CreatePlan(_root, "game", ["game", "addon"]);

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
