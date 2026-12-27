using Oxce.Engine.Battlescape;
using Oxce.FixtureSupport;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Xunit;

namespace Oxce.TestSupport;

/// <summary>The harness's mod with what the battle's panel needs: each frame of a set is filled with one colour, its number after the set's first.</summary>
internal static class BattlePanelFixture
{
    internal const byte IconPixel = 9, OwnGreen = 36, OwnRed = 52;

    /// <summary>The action menu's colours.</summary>
    internal const byte MenuText = 5, MenuFill = 112, MenuBorder = 97;

    /// <summary>The colours of the buttons of the units in sight.</summary>
    internal const byte SquadSight = 54, Wounded = 134, PassingOut = 166;

    /// <summary>The inventory's colours.</summary>
    internal const byte Grid = 44, SlotText = 7, StackNumber = 70, WoundNumber = 90, WeightNumber = 71, OverweightNumber = 91;

    /// <summary>The colours of the inventory's background, of the paperdoll of any armor and of the buttons that are pictures of their own.</summary>
    internal const byte Backdrop = 10, Paperdoll = 11, CopyButton = 12, PasteButton = 13, LinksButton = 14, CopiedButton = 72, PasteTemplateButton = 73;

    /// <summary>The images of the medikit's and the scanner's screens.</summary>
    internal const byte MedikitBorder = 15, ScannerBorder = 26, ScannerBackground = 27;

    /// <summary>The border of the minimap, the first frame of <c>SCANG.DAT</c>, and that of the space outside the map.</summary>
    internal const byte MinimapBorder = 28, Scan = 80, EmptySpace = 58;

    /// <summary>The first frame of <c>DETBLOB.DAT</c>, and a pixel of <c>MEDIBITS.DAT</c>, whose frames each have nine rows of their own and all have the last column.</summary>
    internal const byte Blob = 208, BodyPixel = 5;
    internal const int BodyPartRows = 9;

    private static readonly (string Name, int Width, int Height, int Count, byte First)[] Sets =
    [
        ("SPICONS.DAT", 32, 24, 8, 1), ("KneelButton", 32, 16, 2, 40), ("Touch", 32, 24, 10, 60), ("SCANG.DAT", 4, 4, 60, Scan), ("BIGOBS.PCK", 32, 48, 6, 100), ("SMOKE.PCK", 32, 40, 30, 120),
        ("TinyRanks", 7, 7, 4, 160), ("BLANKS.PCK", 32, 40, 1, 1), ("CURSOR.PCK", 32, 40, 17, 1),
        ("HIT.PCK", 32, 40, 12, 180), ("X1.PCK", 128, 64, 8, 200), ("DETBLOB.DAT", 16, 16, 15, 208),
    ];

    /// <summary>Those that are the game's own files; the others are a mod's images.</summary>
    private static readonly Dictionary<string, string> Files = new()
    {
        ["SPICONS.DAT"] = "UFOGRAPH",
        ["SCANG.DAT"] = "GEODATA",
        ["BIGOBS.PCK"] = "UNITS",
        ["SMOKE.PCK"] = "UFOGRAPH",
        ["BLANKS.PCK"] = "TERRAIN",
        ["CURSOR.PCK"] = "UFOGRAPH",
        ["HIT.PCK"] = "UFOGRAPH",
        ["X1.PCK"] = "UFOGRAPH",
        ["DETBLOB.DAT"] = "UFOGRAPH",
    };

    /// <summary>The mod, with more images.</summary>
    internal static (RuntimePresentationContent Content, BattleSprites Sprites) Load((string Name, int Width, int Height, byte Color)[] images, string layers = "{M0: [ONE, TWO], F0: [ONE]}")
    {
        using var fixture = Write(images, layers);
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var sprites = new BattleSprites(content.Presentation, content.BattleLook, hairBleach: true);
        // Read while the files are there.
        foreach (var set in Sets) Assert.NotNull(sprites.Set(set.Name).Frame(set.Count - 1));
        foreach (var image in images) Assert.NotNull(content.Presentation.GetSurface(image.Name));
        Assert.NotNull(content.Presentation.GetSurface("ICONS.PCK"));
        foreach (var font in new[] { "FONT_BIG", "FONT_SMALL" }) Assert.NotNull(content.Presentation.GetFont(font));
        return (content.Presentation, sprites);
    }

    /// <summary>The mod's files over the harness's, which stay until the fixture is disposed.</summary>
    internal static TemporaryModFixture Write((string Name, int Width, int Height, byte Color)[] images, string layers = "{}")
    {
        var fixture = new TemporaryModFixture(("battle.rul", Rules(images, layers)));
        // The harness's own is used.
        File.Delete(Path.Combine(fixture.ModRoot, "metadata.yml"));
        TestFixtures.CopyDirectory(Path.Combine(TestFixtures.PublicModsPath("screen-harness"), "fixture"), fixture.ModRoot);
        WriteImages(fixture.ModRoot, images);
        return fixture;
    }

    internal static string Rules((string Name, int Width, int Height, byte Color)[] images, string layers = "{}")
    {
        var pictures = string.Join('\n', [
            .. Sets.Where(static set => !Files.ContainsKey(set.Name)).Select(static set => $"  - {{type: {set.Name}, width: {set.Width}, height: {set.Height * set.Count}, subX: {set.Width}, subY: {set.Height}, files: {{0: {set.Name}.png}}}}"),
            .. Singles(images).Select(static image => $"  - {{typeSingle: {image.Name}, fileSingle: {image.Name}.png}}"),
        ]);
        return $$"""
            interfaces:
              - type: battlescape
                elements:
                  - {id: visibleUnits, pos: [300, -16], color: 16}
                  - {id: squadsightUnits, color: {{SquadSight}} }
                  - {id: woundedUnits, color: {{Wounded}} }
                  - {id: passingOutUnits, color: {{PassingOut}} }
                  - {id: warning, color: 16, color2: 32}
                  - {id: twoHandedGreen, color: {{OwnGreen}} }
                  - {id: twoHandedRed, color: {{OwnRed}} }
                  - {id: textTooltip, color: 7}
                  - {id: medikitRed, color: 2}
                  - {id: medikitGreen, color: 4}
                  - {id: medikitBlue, color: 13}
                  - {id: medikitOrange, color: 6}
                  - {id: barHealth, color: 21, color2: 30}
                  - {id: rank, size: [20, 20]}
                  - {id: actionMenu, color: {{MenuText}}, color2: {{MenuFill}}, border: {{MenuBorder}} }
                  - {id: grenadeMenu, color: 3, color2: 48, border: 40}
                  - {id: grenadeBackground, color: 60, color2: 61, border: 62}
              - type: inventory
                elements:
                  - {id: grid, color: {{Grid}} }
                  - {id: textSlots, color: {{SlotText}} }
                  - {id: numStack, color: {{StackNumber}}, color2: {{WoundNumber}} }
                  - {id: weight, color: {{WeightNumber}}, color2: {{OverweightNumber}} }
                  - {id: textWeight, color: {{SlotText}} }
                  - {id: textTUs, color: {{SlotText}} }
                  - {id: textName, color: {{SlotText}} }
                  - {id: textItem, color: {{SlotText}} }
                  - {id: textAmmo, color: {{SlotText}} }
                  - {id: textSlot, color: {{SlotText}} }
                  - {id: textStatLine1, color: {{SlotText}}, custom: 1}
                  - {id: textStatLine2, color: {{SlotText}}, custom: 2}
                  - {id: textStatLine3, color: {{SlotText}}, custom: 3}
                  - {id: textStatLine4, color: {{SlotText}}, custom: 4}
                  - {id: buttonLinks, TFTDMode: true}
              - type: stats
                elements:
                  - {id: numMaxHealth, pos: [278, 0], color: 108, custom: 2}
                  - {id: textName, color: 109}
                  - {id: text, color: 110, color2: 111}
                  - {id: button, color: 107}
                  - {id: barTUs, color: 112}
                  - {id: barEnergy, color: 117}
                  - {id: barHealth, color: 122, color2: 9}
                  - {id: barWounds, color: 127}
                  - {id: barBravery, color: 132}
                  - {id: barMorale, color: 137}
                  - {id: barReactions, color: 142}
                  - {id: barFiring, color: 147}
                  - {id: barThrowing, color: 152}
                  - {id: barMelee, color: 157}
                  - {id: barStrength, color: 162}
                  - {id: barMana, color: 167}
                  - {id: barPsiStrength, color: 172}
                  - {id: barPsiSkill, color: 177}
                  - {id: barFrontArmor, color: 182}
                  - {id: barLeftArmor, color: 187}
                  - {id: barRightArmor, color: 192}
                  - {id: barRearArmor, color: 197}
                  - {id: barUnderArmor, color: 202}
              - type: minimap
                elements:
                  - {id: emptySpace, color: {{EmptySpace}} }
                  - {id: textLevel, color: 103}
              - type: oxceLinks
                backgroundImage: TAC00.SCR
                elements:
                  - {id: window, color: 100}
                  - {id: text, color: 101}
                  - {id: button, color: 102}
            invs:
              - {id: STR_GROUND, type: 2, x: 0, y: 152, costs: {STR_RIGHT_HAND: 8, STR_LEFT_HAND: 8, STR_BELT: 6}, listOrder: 40}
              - {id: STR_RIGHT_HAND, type: 1, x: 16, y: 40, costs: {STR_LEFT_HAND: 4, STR_BELT: 3, STR_GROUND: 2}, listOrder: 10}
              - {id: STR_LEFT_HAND, type: 1, x: 112, y: 40, costs: {STR_RIGHT_HAND: 4, STR_GROUND: 2}, listOrder: 20}
              - {id: STR_BELT, type: 0, x: 192, y: 72, slots: [[0, 0], [1, 0], [3, 1]], costs: {STR_RIGHT_HAND: 4, STR_LEFT_HAND: 4, STR_GROUND: 2}, listOrder: 30}
            extraSprites:
            {{pictures}}
            items:
              - {type: STR_GUN, battleType: 1, bigSprite: 1, invWidth: 2, invHeight: 3, twoHanded: true, compatibleAmmo: [STR_CLIP], accuracySnap: 50, tuSnap: 20, specialIconSprite: 5, reloadSound: 14}
              - {type: STR_CLIP, battleType: 2, bigSprite: 0, invWidth: 1, invHeight: 1, clipSize: 20, reloadSound: 13}
              - {type: STR_KIT, battleType: 6, bigSprite: 2, invWidth: 1, invHeight: 2, reloadSound: -1}
              - {type: STR_GRENADE, battleType: 4, bigSprite: 3, invWidth: 1, invHeight: 1, primeSound: 11, unprimeSound: 12, primeActionMessage: STR_ARMED, unprimeActionMessage: STR_DISARMED}
              - {type: STR_CANNON, battleType: 1, bigSprite: 4, invWidth: 2, invHeight: 3, twoHanded: true, blockBothHands: true, clipSize: 7, accuracySnap: 50, tuSnap: 20}
              - {type: STR_LANCE, battleType: 3, clipSize: -1, bigSprite: -1, invWidth: 1, invHeight: 3, specialIconSprite: 6, reloadSound: [21, 22, 23]}
              - {type: STR_MANY, battleType: 1, bigSprite: 4, invWidth: 2, invHeight: 3, clipSize: 5, ammo: {0: {compatibleAmmo: [STR_CLIP]}, 2: {compatibleAmmo: [STR_CLIP]} }, confAuto: {ammoSlot: 1}, confSnap: {ammoSlot: 2}, confAimed: {ammoSlot: 3} }
              - {type: STR_BROKEN, battleType: 0, bigSprite: 77}
              - {type: STR_PLATE, battleType: 0, bigSprite: 2, invWidth: 1, invHeight: 1, fixedWeapon: true}
            armors:
              - {type: STR_PLAIN, corpseBattle: [STR_BROKEN], loftempsSet: [0], spriteInv: MAN_}
              - {type: STR_WHOLE, corpseBattle: [STR_BROKEN], loftempsSet: [0], spriteInv: WHOLE}
              - {type: STR_LAYERED, corpseBattle: [STR_BROKEN], loftempsSet: [0], spriteInv: MAN_, layersDefaultPrefix: LAY, layersDefinition: {{layers}} }
            soldiers:
              - {type: STR_SOLDIER, armor: STR_PLAIN, minStats: {tu: 50}, maxStats: {tu: 60}, statCaps: {tu: 80}, skillIconSprite: 3}
              - {type: STR_MASKED, armor: STR_PLAIN, minStats: {tu: 50}, maxStats: {tu: 60}, statCaps: {tu: 80}, armorForAvatar: STR_LAYERED, avatarOffsetX: 0, avatarOffsetY: 50}
            enviroEffects:
              - type: STR_FOG
                paletteTransformations: {PAL_UFOPAEDIA: PAL_BATTLESCAPE, PAL_GEOSCAPE: PAL_BASESCAPE, PAL_BATTLESCAPE: PAL_GEOSCAPE, PAL_BASESCAPE: PAL_MISSING, PAL_A_MISSING: PAL_BATTLESCAPE}
              - {type: STR_CHILL, inventoryShockIndicator: BigChill}
              - type: STR_SHORT
                paletteTransformations: {PAL_GEOSCAPE: BACKPALS.DAT}
            """;
    }

    internal static void WriteImages(string root, (string Name, int Width, int Height, byte Color)[] images)
    {
        foreach (var set in Sets)
        {
            if (Files.TryGetValue(set.Name, out var folder))
            {
                var path = Path.Combine(root, folder, set.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var packed = set.Name.EndsWith(".PCK", StringComparison.Ordinal);
                var frames = Enumerable.Range(0, set.Count).Select(frame => Enumerable.Repeat((byte)(set.First + frame), set.Width * set.Height));
                File.WriteAllBytes(path, [.. frames.SelectMany(frame => packed ? [0, .. frame, 255] : frame)]);
                if (packed) File.WriteAllBytes(Path.ChangeExtension(path, ".TAB"), [.. Enumerable.Repeat((byte)1, set.Count * 2)]);
                continue;
            }
            var picture = new IndexedSurface(set.Width, set.Height * set.Count);
            for (var frame = 0; frame < set.Count; frame++) picture.FillRectangle(0, frame * set.Height, set.Width, set.Height, (byte)(set.First + frame));
            Save(set.Name, picture);
        }
        var bits = Enumerable.Range(0, 6).SelectMany(static part => Enumerable.Range(0, 52 * 58).Select(at => at / 52 / BodyPartRows == part || at % 52 == 51 ? BodyPixel : (byte)0));
        File.WriteAllBytes(Path.Combine(root, "UFOGRAPH", "MEDIBITS.DAT"), [.. bits]);
        foreach (var image in Singles(images))
        {
            var picture = new IndexedSurface(image.Width, image.Height);
            picture.Clear(image.Color);
            Save(image.Name, picture);
        }

        void Save(string name, IndexedSurface picture) => File.WriteAllBytes(Path.Combine(root, name + ".png"), ScreenHarness.EncodePng(picture, new ScreenHarness().Compositor.Palette));
    }

    private static (string Name, int Width, int Height, byte Color)[] Singles((string Name, int Width, int Height, byte Color)[] images) =>
    [
        ("ICONS.PCK", 320, 200, IconPixel), ("TAC01.SCR", 320, 200, Backdrop), ("UNIBORD.PCK", 320, 200, Backdrop), ("MEDIBORD.PCK", 320, 200, MedikitBorder), ("SCANBORD.PCK", 320, 200, MinimapBorder), ("DETBORD.PCK", 320, 200, ScannerBorder), ("DETBORD2.PCK", 320, 200, ScannerBackground), ("InvCopy", 32, 22, CopyButton), ("InvPasteEmpty", 32, 22, PasteButton), ("InvCopyActive", 32, 22, CopiedButton), ("InvPaste", 32, 22, PasteTemplateButton), ("oxceLinksInv", 23, 22, LinksButton),
        .. images.Any(static image => image.Name == "MAN_") ? images : [("MAN_", 40, 70, Paperdoll), .. images],
    ];
}
