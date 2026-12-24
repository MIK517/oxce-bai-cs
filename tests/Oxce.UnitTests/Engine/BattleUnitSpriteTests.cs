using System.Globalization;
using Oxce.Engine.Battlescape;
using Oxce.FixtureSupport;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Content;
using Oxce.Rendering;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>
/// The units and items as <c>UnitSprite</c> and <c>ItemSprite</c> draw them (Phase 8 branch 3 S13), and the units on the map (<c>Map::drawUnit</c>). The expected parts are worked out by hand from the
/// reference's drawing routines; <c>PrivateBattleMapTests</c> compares thousands of real ones with the reference's own pixels.
/// </summary>
[Collection(AllocationMeasurement.Name)]
public sealed partial class BattleUnitSpriteTests
{
    private const byte Background = 77;
    private const byte Solid = 0x21;

    // The first frames of HANDOB.PCK of the weapons.
    private const int Pistol = 0, Rifle = 8, Cannon = 16;

    private static readonly Lazy<BattleSprites> Sprites = new(static () =>
    {
        using var fixture = new TemporaryModFixture("""
            armors:
              - {type: SOLDIER, spriteSheet: SHEET.PCK, drawingRoutine: 0, drawBubbles: true}
              - {type: MAN, spriteSheet: SHEET.PCK, drawingRoutine: 0, forcedTorso: 1}
              - {type: WOMAN, spriteSheet: SHEET.PCK, drawingRoutine: 0, forcedTorso: 2}
              - {type: MUTON, spriteSheet: SHEET.PCK, drawingRoutine: 10}
              - {type: DIVER, spriteSheet: SHEET.PCK, drawingRoutine: 13}
              - {type: DIVER_MAN, spriteSheet: SHEET.PCK, drawingRoutine: 13, forcedTorso: 1}
              - {type: DIVER_WOMAN, spriteSheet: SHEET.PCK, drawingRoutine: 13, forcedTorso: 2}
              - {type: GILLMAN, spriteSheet: SHEET.PCK, drawingRoutine: 14}
              - {type: AQUATOID, spriteSheet: SHEET.PCK, drawingRoutine: 15}
              - {type: FLOATER, spriteSheet: SHEET.PCK, drawingRoutine: 1}
              - {type: TANK, spriteSheet: SHEET.PCK, drawingRoutine: 2, size: 2}
              - {type: DISC, spriteSheet: SHEET.PCK, drawingRoutine: 3, size: 2}
              - {type: COPTER, spriteSheet: SHEET.PCK, drawingRoutine: 22, size: 2}
              - {type: SHORT, spriteSheet: SHORT.PCK, drawingRoutine: 0}
              - {type: CIVILIAN, spriteSheet: SHEET.PCK, drawingRoutine: 4}
              - {type: DIVING_CIVILIAN, spriteSheet: SHEET.PCK, drawingRoutine: 17}
              - {type: OTHER_CIVILIAN, spriteSheet: SHEET.PCK, drawingRoutine: 18}
              - {type: SECTOPOD, spriteSheet: SHEET.PCK, drawingRoutine: 5, size: 2}
              - {type: SNAKEMAN, spriteSheet: SHEET.PCK, drawingRoutine: 6}
              - {type: CHRYSSALID, spriteSheet: SHEET.PCK, drawingRoutine: 7}
              - {type: SILACOID, spriteSheet: SHEET.PCK, drawingRoutine: 8}
              - {type: CELATID, spriteSheet: SHEET.PCK, drawingRoutine: 9}
              - {type: DEPTHS_TANK, spriteSheet: SHEET.PCK, drawingRoutine: 11, size: 2}
              - {type: HALLUCINOID, spriteSheet: SHEET.PCK, drawingRoutine: 12, size: 2}
              - {type: BIODRONE, spriteSheet: SHEET.PCK, drawingRoutine: 16}
              - {type: TENTACULAT, spriteSheet: SHEET.PCK, drawingRoutine: 19}
              - {type: TRISCENE, spriteSheet: SHEET.PCK, drawingRoutine: 20, size: 2}
              - {type: XARQUID, spriteSheet: SHEET.PCK, drawingRoutine: 21, size: 2}
              - {type: NO_ROUTINE, spriteSheet: SHEET.PCK, drawingRoutine: 23}
              - {type: BELOW_ROUTINES, spriteSheet: SHEET.PCK, drawingRoutine: -1}
              - {type: BLOCK, spriteSheet: SOLID.PCK, drawingRoutine: 3}
              - {type: BIG_BLOCK, spriteSheet: SOLID.PCK, drawingRoutine: 3, size: 2}
            items:
              - {type: STR_PISTOL, handSprite: 0, floorSprite: 1}
              - {type: STR_RIFLE, handSprite: 8, twoHanded: true}
              - {type: STR_CANNON, handSprite: 16, twoHanded: true}
              - {type: STR_BUILT_IN, handSprite: 0, fixedWeapon: true}
              - {type: STR_BUILT_IN_SHOWN, handSprite: 0, fixedWeapon: true, fixedWeaponShow: true}
              - {type: STR_NO_HANDOB, handSprite: 20, floorSprite: 2}
            MCDPatches:
              - {type: ROOM, data: [{MCDIndex: 1, noFloor: true}, {MCDIndex: 2, terrainHeight: -16}, {MCDIndex: 3, terrainHeight: -20}, {MCDIndex: 4, terrainHeight: -24}]}
            enviroEffects:
              - {type: STR_COLD, mapShockIndicator: ColdMark}
            extraSprites:
              - {type: FloorBurnIndicator, singleImage: true, files: {0: burn.png}}
              - {type: FloorWoundIndicator, singleImage: true, files: {0: wound.png}}
              - {type: FloorShockIndicator, singleImage: true, files: {0: shock.png}}
              - {type: FloorStunIndicator, singleImage: true, files: {0: stun.png}}
              - {type: ColdMark, singleImage: true, files: {0: cold.png}}
            """);
        var root = Path.Combine(fixture.Root, "fixture");
        // The first pixel tells where the part lies by what is under it, the second how high.
        byte[] coded = new byte[32 * 40];
        (coded[4 * 32], coded[36 * 32]) = (1, 2);
        Write("UNITS/SHEET", 330, coded);
        Write("UNITS/HANDOB", 24, coded);
        Write("UNITS/SHORT", 32, coded);
        Write("UNITS/SOLID", 64, [.. Enumerable.Repeat(Solid, 32 * 40)]);
        Write("UNITS/FLOOROB", 3, Dot(0));
        Write("UNITS/BREATH-1", 16, Dot(1));
        Write("UFOGRAPH/SMOKE", 16, Dot(2));
        Write("UFOGRAPH/CURSOR", 11, Dot(3));
        Write("TERRAIN/BLANKS", 1, Dot(4));
        Write("TERRAIN/ROOM", 1, Dot(5));
        // A floor that holds, one that a patch makes a hole and three that it raises.
        File.WriteAllBytes(Path.Combine(root, "TERRAIN", "ROOM.MCD"), new byte[62 * 5]);
        foreach (var (name, color) in new[] { ("burn", 0x41), ("wound", 0x42), ("shock", 0x43), ("stun", 0x44), ("cold", 0x45) })
        {
            var mark = new IndexedSurface(32, 40);
            mark.SetPixel(6, 10, (byte)color);
            File.WriteAllBytes(Path.Combine(root, name + ".png"), ScreenHarness.EncodePng(mark, new ScreenHarness().Compositor.Palette));
        }
        File.WriteAllBytes(Path.Combine(root, "UFOGRAPH", "DETBLOB.DAT"), [.. Enumerable.Range(0, 16).SelectMany(static frame => Enumerable.Repeat((byte)(0x10 + frame), 256))]);
        var content = ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(fixture.Root)).Content;
        var sprites = new BattleSprites(content.Presentation, content.BattleLook, hairBleach: true);
        foreach (var name in new[] { "SHEET.PCK", "HANDOB.PCK", "SHORT.PCK", "SOLID.PCK", "FLOOROB.PCK", "BREATH-1.PCK", "SMOKE.PCK", "CURSOR.PCK", "BLANKS.PCK", "DETBLOB.DAT" })
        {
            var set = sprites.Set(name);
            for (var frame = 0; frame < 330; frame++) set.Frame(frame);
        }
        sprites.TerrainObject("ROOM", 0);
        sprites.BodyMark(BattleBodyMark.Shocked, "STR_COLD");
        foreach (var mark in new[] { BattleBodyMark.Burning, BattleBodyMark.Wounded, BattleBodyMark.Shocked, BattleBodyMark.Stunned }) sprites.BodyMark(mark, "");
        return sprites;

        static byte[] Dot(int column)
        {
            var pixels = new byte[32 * 40];
            pixels[10 * 32 + column] = (byte)(0x31 + column);
            return pixels;
        }

        void Write(string name, int count, byte[] pixels)
        {
            var path = Path.Combine(root, name + ".PCK");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var data = new List<byte>();
            for (var frame = 0; frame < count; frame++)
            {
                data.Add(0);
                for (var at = 0; at < pixels.Length; at++)
                {
                    var skip = 0;
                    while (at < pixels.Length && pixels[at] == 0 && skip < 255) (at, skip) = (at + 1, skip + 1);
                    if (skip != 0) data.AddRange([254, (byte)skip]);
                    // The pixel after a gap of 255 may be the next gap's.
                    if (at < pixels.Length && pixels[at] != 0) data.Add(pixels[at]);
                    else at--;
                }
                data.Add(255);
            }
            File.WriteAllBytes(path, [.. data]);
            var tab = new byte[count * 2];
            Array.Fill(tab, (byte)1);
            File.WriteAllBytes(Path.ChangeExtension(path, ".TAB"), tab);
        }
    });

    private static BattleUnitLook Look(string armor, int size = 1) => new(armor, size, -1, false, BattleFaction.Player, false, false, 22, 14, 0, []);

    private static BattleUnitView Unit(string armor, int direction = 0, string? right = null, string? left = null) => new(1, BattleFaction.Player, new(1, 1, 0))
    {
        Look = Look(armor),
        Direction = direction,
        RightHand = right is null ? null : new(11, right),
        LeftHand = left is null ? null : new(12, left),
    };

    private static BattleUnitMotion Moves(BattleMotion motion, int walk = 0) => new(motion, walk);

    /// <summary>The parts in the order they are drawn: a letter, the frame and, where it is not 0, the place.</summary>
    private static string Parts(BattleUnitView unit, BattleUnitMotion? motion = null, int tile = 0, bool underwater = false, int frame = 0, List<string>? items = null)
    {
        const int left = 40, top = 40;
        var chosen = new Dictionary<int, int>();
        var drawn = new List<string>();
        var x = 0;
        var scripts = new PlainBattleScripts
        {
            Select = (part, sprite, offset) => chosen[part] = sprite + offset,
            Color = (part, item, pixel, under, _, _) =>
            {
                if (pixel == 1) x = under - left;
                else
                {
                    var y = under - 100 - top;
                    var name = part switch { 1 => "T", 2 => "R", 3 => "L", 6 => "G", 7 => "C", 8 => "r", 9 => "l", 20 => "U", >= 16 => $"P{part - 16}:", _ => $"B{part - 12}:" };
                    drawn.Add(string.Create(CultureInfo.InvariantCulture, $"{name}{chosen[part]}{((x, y) == (0, 0) ? "" : $"@{x},{y}")}"));
                    if (item is { } id) items?.Add($"{name}{id}");
                }
                return 0;
            },
        };
        // The upper rows tell the column, the lower ones the row where the sprite begins.
        var target = new IndexedSurface(100, 100);
        for (var row = 0; row < 100; row++)
            for (var column = 0; column < 100; column++) target.SetPixel(column, row, (byte)(row < 60 ? column : row - 36 + 100));
        new UnitSprite(Sprites.Value, scripts, underwater, false).Draw(target, unit, motion ?? BattleUnitMotion.Rest, tile, left, top, 0, new SurfaceRegion(0, 0, 100, 100), false, frame);
        return string.Join(' ', drawn);
    }

    [Theory]
    // Nothing in the hands: the order by the direction.
    [InlineData(0, null, null, "L0 G16 T32 R8")]
    [InlineData(1, null, null, "L1 G17 T33 R9")]
    [InlineData(3, null, null, "G19 T35 L3 R11")]
    [InlineData(4, null, null, "G20 R12 T36 L4")]
    [InlineData(5, null, null, "R13 G21 T37 L5")]
    [InlineData(6, null, null, "R14 G22 T38 L6")]
    [InlineData(7, null, null, "L7 R15 G23 T39")]
    // A weapon for one hand, in the right, the left and both.
    [InlineData(0, "STR_PISTOL", null, "r0 L0 G16 T32 R232")]
    [InlineData(1, "STR_PISTOL", "STR_PISTOL", "L241 G17 l1@3,-4 T33 r1 R233")]
    [InlineData(2, null, "STR_PISTOL", "L242 G18 T34 l2@5,-2 R10")]
    [InlineData(3, "STR_PISTOL", null, "G19 T35 L3 R235 r3")]
    [InlineData(5, "STR_PISTOL", null, "R237 G21 r5 T37 L5")]
    [InlineData(6, "STR_PISTOL", "STR_PISTOL", "R238 r6 l6@-5,5 G22 T38 L246")]
    [InlineData(7, "STR_PISTOL", null, "r7 L7 R239 G23 T39")]
    // A weapon for two hands has other orders.
    [InlineData(1, "STR_RIFLE", null, "L241 G17 T33 r9 R249")]
    [InlineData(3, "STR_RIFLE", null, "G19 T35 L243 r11 R251")]
    [InlineData(5, null, "STR_RIFLE", "R253 G21 T37 L245 l13")]
    [InlineData(7, "STR_RIFLE", null, "R255 r15 L247 G23 T39")]
    // Of a weapon for two hands and another item the first is drawn.
    [InlineData(0, "STR_RIFLE", "STR_PISTOL", "r8 L240 G16 T32 R248")]
    [InlineData(0, "STR_PISTOL", "STR_RIFLE", "l8 L240 G16 T32 R248")]
    // A built-in weapon is not drawn unless its rule says so.
    [InlineData(0, "STR_BUILT_IN", "STR_BUILT_IN", "L0 G16 T32 R8")]
    [InlineData(0, "STR_BUILT_IN_SHOWN", null, "r0 L0 G16 T32 R232")]
    public void ASoldierIsDrawnByHisDirectionAndWhatHeHolds(int direction, string? right, string? left, string expected) => Assert.Equal(expected, Parts(Unit("SOLDIER", direction, right, left)));

    [Theory]
    [InlineData("SOLDIER", 3, "STR_RIFLE", null, "G19 T35 L243 R259 r13@4,2")]
    [InlineData("SOLDIER", 4, null, "STR_RIFLE", "G20 R260 T36 L244 l14@-4,5")]
    [InlineData("SOLDIER", 7, "STR_RIFLE", null, "r9@-3,-9 L247 R263 G23 T39")]
    [InlineData("SOLDIER", 2, "STR_RIFLE", "STR_PISTOL", "L242 G18 T34 l2@5,-2 r12@7,0 R258")]
    [InlineData("SOLDIER", 0, "STR_PISTOL", null, "r0 L0 G16 T32 R232")]
    [InlineData("MUTON", 2, null, "STR_RIFLE", "L242 G18 T34 l12@8,-1 R258")]
    [InlineData("GILLMAN", 1, "STR_RIFLE", null, "L233 G17 T33 r11@10,-3 R241")]
    [InlineData("FLOATER", 3, "STR_RIFLE", null, "T19 L70 R86 r13@4,2")]
    [InlineData("FLOATER", 0, null, "STR_RIFLE", "l10@0,-4 L67 T16 R83")]
    public void AWeaponForTwoHandsIsTurnedToAim(string armor, int direction, string? right, string? left, string expected) =>
        Assert.Equal(expected, Parts(Unit(armor, direction, right, left), Moves(BattleMotion.Aiming)));

    [Theory]
    [InlineData("SOLDIER", 1, 2, "STR_PISTOL", null, "L66 G82 T33@0,-1 r1@0,-1 R233@0,-1")]
    [InlineData("SOLDIER", 0, 4, "STR_RIFLE", null, "r8@0,1 L240@0,1 G60 T32@0,1 R248@0,1")]
    [InlineData("SOLDIER", 0, 0, null, "STR_PISTOL", "l0@-8,2 L240@0,1 G56 T32@0,1 R48")]
    [InlineData("SOLDIER", 0, 0, null, "STR_RIFLE", "l8@0,1 L240@0,1 G56 T32@0,1 R248@0,1")]
    [InlineData("MUTON", 2, 0, null, null, "L88 G104 T34@0,1 R96@-6,0")]
    [InlineData("MUTON", 3, 2, null, null, "G130 T35 L114@0,-1 R122")]
    [InlineData("MUTON", 2, 0, "STR_PISTOL", null, "L88 G104 T34@0,1 r2@1,0 R250@0,1")]
    [InlineData("DIVER", 0, 0, null, null, "L40 G56 T270@0,2 R48")]
    [InlineData("GILLMAN", 0, 2, null, null, "L42 G58 T32 R50")]
    [InlineData("AQUATOID", 0, 4, null, null, "L44 G60 T32@0,2 R52")]
    [InlineData("AQUATOID", 0, 3, null, null, "L43 G59 T32@0,1 R51")]
    [InlineData("FLOATER", 2, 7, null, null, "L10 T38 R2")]
    [InlineData("FLOATER", 0, 3, "STR_RIFLE", null, "r8 L67 T25 R75")]
    public void AWalkMovesAllButTheLegsUpAndDown(string armor, int direction, int phase, string? right, string? left, string expected) =>
        Assert.Equal(expected, Parts(Unit(armor, direction, right, left), Moves(BattleMotion.Walking, phase)));

    [Theory]
    [InlineData("MUTON", 0, "STR_PISTOL", null, "r0@-1,1 L0 G16 T32 R248")]
    [InlineData("MUTON", 3, "STR_RIFLE", null, "G19 T35 L243 r11@2,-1 R251")]
    [InlineData("MUTON", 1, null, "STR_PISTOL", "L241 G17 l1@2,-3 T33 R9")]
    [InlineData("GILLMAN", 0, "STR_RIFLE", null, "r8 L232 G16 T32 R240")]
    [InlineData("GILLMAN", 4, "STR_PISTOL", null, "G20 R252 T36 L4 r4")]
    [InlineData("FLOATER", 0, null, null, "L8 T16 R0")]
    [InlineData("FLOATER", 1, "STR_RIFLE", null, "L68 T17 R76 r9")]
    [InlineData("FLOATER", 4, null, "STR_PISTOL", "T20 L71 R4 l4@6,3")]
    [InlineData("FLOATER", 5, "STR_PISTOL", null, "R96 T21 L13 r5")]
    [InlineData("FLOATER", 6, "STR_PISTOL", null, "R97 r6 T22 L14")]
    [InlineData("FLOATER", 7, "STR_PISTOL", null, "R98 r7 L15 T23")]
    public void OtherSheetsHaveOtherArmsAndPlaces(string armor, int direction, string? right, string? left, string expected) => Assert.Equal(expected, Parts(Unit(armor, direction, right, left)));

    /// <summary>The tables of <c>drawRoutine0</c> and <c>drawRoutine1</c> as the reference has them (<c>offX</c> to <c>offX7</c>, <c>offY</c> to <c>offY7</c>), for all eight directions.</summary>
    [Theory]
    [InlineData("SOLDIER", true, "STR_RIFLE", null, "8,-6 10,-3 7,0 4,2 -9,0 -11,-4 -7,-7 -3,-9")]
    [InlineData("SOLDIER", true, null, "STR_RIFLE", "0,-4 6,-4 6,-1 12,0 -4,5 -5,0 -5,1 -13,0")]
    [InlineData("SOLDIER", false, null, "STR_PISTOL", "-8,1 3,-4 5,-2 12,0 6,3 -1,3 -5,5 -13,0")]
    [InlineData("SOLDIER", false, "STR_RIFLE", null, "0,0 0,0 0,0 0,0 0,0 0,0 0,0 0,0")]
    [InlineData("MUTON", true, "STR_RIFLE", null, "8,-6 10,-3 7,0 4,2 -9,0 -11,-4 -7,-7 -3,-9")]
    [InlineData("MUTON", true, null, "STR_RIFLE", "0,-4 6,-6 8,-1 12,0 2,3 -5,0 -5,1 -13,0")]
    [InlineData("MUTON", false, "STR_RIFLE", null, "0,-3 0,-3 2,-1 2,-1 0,-1 0,-3 0,-3 0,-2")]
    [InlineData("MUTON", false, "STR_PISTOL", null, "-1,1 1,-1 1,-1 2,-1 0,-1 -1,-1 0,-3 0,0")]
    [InlineData("MUTON", false, null, "STR_PISTOL", "-8,-3 2,-3 7,-1 14,0 7,3 -2,3 -4,0 -8,1")]
    [InlineData("FLOATER", true, "STR_RIFLE", null, "8,-6 10,-3 7,0 4,2 -9,0 -11,-4 -7,-7 -3,-9")]
    [InlineData("FLOATER", true, null, "STR_RIFLE", "0,-4 6,-4 6,-1 12,0 -4,5 -5,0 -5,1 -13,0")]
    [InlineData("FLOATER", false, null, "STR_PISTOL", "-8,1 3,-4 7,-1 13,0 6,3 -3,3 -5,5 -13,0")]
    public void AWeaponLiesWhereTheReferencesTablesPutIt(string armor, bool aims, string? right, string? left, string expected) =>
        Assert.Equal(expected, string.Join(' ', Enumerable.Range(0, 8).Select(direction =>
            PlaceOf(Parts(Unit(armor, direction, right, left), aims ? Moves(BattleMotion.Aiming) : null), right is null ? 'l' : 'r'))));

    [Theory]
    [InlineData("SOLDIER", "1 0 -1 0 1 0 -1 0")]
    [InlineData("MUTON", "1 1 0 0 1 1 0 0")]
    [InlineData("DIVER", "2 1 0 1 2 1 0 1")]
    [InlineData("GILLMAN", "2 1 0 1 2 1 0 1")]
    [InlineData("AQUATOID", "1 0 0 1 2 1 0 0")]
    [InlineData("FLOATER", "0 0 0 0 0 0 0 0")]
    public void ATorsoBobsWithThePhaseOfTheWalk(string armor, string expected) =>
        Assert.Equal(expected, string.Join(' ', Enumerable.Range(0, 8).Select(phase => PlaceOf(Parts(Unit(armor), Moves(BattleMotion.Walking, phase)), 'T').Split(',')[1])));

    private static string PlaceOf(string parts, char name) => parts.Split(' ').Single(part => part[0] == name).Split('@') is [_, var place] ? place : "0,0";

    [Fact]
    public void ThePoseChoosesTheTorsoAndTheLegs()
    {
        BattleUnitView Woman(string armor) => Unit(armor) with { Look = Look(armor) with { Female = true } };
        foreach (var (unit, underwater, torso) in new[]
        {
            (Woman("SOLDIER"), false, 267), (Woman("MAN"), false, 32), (Unit("WOMAN"), false, 267), (Woman("GILLMAN"), false, 262), (Woman("DIVER"), false, 262), (Woman("DIVER"), true, 32),
            // On land the armor forces nothing.
            (Unit("DIVER_WOMAN"), false, 270), (Unit("DIVER_WOMAN"), true, 286), (Woman("DIVER_MAN"), false, 262), (Woman("DIVER_MAN"), true, 32),
        })
            Assert.Equal($"L0 G16 T{torso} R8", Parts(unit, underwater: underwater));

        var pistol = Unit("SOLDIER", right: "STR_PISTOL");
        Assert.Equal("r0@0,4 L0@0,4 G24 T32@0,4 R232@0,4", Parts(pistol with { Kneeled = true }));
        Assert.Equal("L0@0,5 G24 T270@0,5 R8@0,5", Parts(Unit("DIVER") with { Kneeled = true }));
        // A smaller unit holds it lower.
        Assert.Equal("r0@0,6 L0 G16 T32 R232", Parts(pistol with { Look = Look("SOLDIER") with { StandHeight = 16 } }));
        var floats = Unit("SOLDIER") with { Floating = true };
        Assert.Equal("L0 G16 T32 R8", Parts(floats));
        Assert.Equal("L0 G275 T32 R8", Parts(floats with { Look = Look("SOLDIER") with { Flies = true } }));
        Assert.Equal("L0 G294 T32 R8", Parts(floats with { Look = Look("GILLMAN") with { Flies = true } }));
        Assert.Equal("L0@0,4 G24 T32@0,4 R8@0,4", Parts(floats with { Kneeled = true, Look = Look("SOLDIER") with { Flies = true } }));
    }

    [Theory]
    [InlineData("SOLDIER", false, 266)]
    [InlineData("MUTON", false, 266)]
    [InlineData("DIVER", false, 258)]
    [InlineData("DIVER", true, 261)]
    [InlineData("GILLMAN", true, 258)]
    [InlineData("FLOATER", false, 66)]
    public void AUnitThatCollapsesIsOneSprite(string armor, bool underwater, int frame) =>
        Assert.Equal($"C{frame}", Parts(Unit(armor, 3, "STR_RIFLE"), new BattleUnitMotion(BattleMotion.Collapsing, FallingPhase: 2), underwater: underwater));

    [Fact]
    public void OfTwoWeaponsForTwoHandsTheActiveHandsIsDrawn()
    {
        var both = Unit("SOLDIER", 0, "STR_RIFLE", "STR_CANNON");
        var items = new List<string>();
        Assert.Equal("r8 L240 G16 T32 R248", Parts(both, items: items));
        Assert.Equal("r16 L240 G16 T32 R248", Parts(both with { LeftHandActive = true }, items: items));
        // The colours are the item's that is drawn, though it lies in the other hand.
        Assert.Equal(["r11", "r12"], items);
    }

    [Theory]
    [InlineData("TANK", 0, false, 1, "B0:2")]
    [InlineData("TANK", 3, false, 1, "B3:26 U77@0,-4")]
    [InlineData("TANK", 3, false, -1, "B3:26")]
    [InlineData("TANK", 0, true, 1, "B0:34")]
    [InlineData("TANK", 1, true, 1, "P1:107 B1:42")]
    [InlineData("TANK", 3, true, 1, "P3:123 B3:58 U77@-5,-8")]
    [InlineData("DISC", 0, false, -1, "B0:2")]
    [InlineData("DISC", 2, false, -1, "P2:43 B2:18")]
    [InlineData("COPTER", 2, false, -1, "B2:18 P2:43")]
    public void ALargeUnitIsDrawnTileByTile(string armor, int tile, bool hovers, int turret, string expected) =>
        Assert.Equal(expected, Parts(Unit(armor, 2) with { TurretDirection = 5, Look = Look(armor, 2) with { OriginallyFlies = hovers, TurretType = turret } }, tile: tile, frame: 11));

    [Fact]
    public void AScriptMayGiveAPartThatTheRoutineDoesNotAndTakeOneAway()
    {
        var asked = new List<(int Part, int Sprite, int Offset)>();
        var scripts = new PlainBattleScripts
        {
            Select = (part, sprite, offset) =>
            {
                asked.Add((part, sprite, offset));
                return part == 16 ? 5 : 1000;
            },
        };
        var target = Clear();
        new UnitSprite(Sprites.Value, scripts, false, false).Draw(target, Unit("DISC", 2), BattleUnitMotion.Rest, 0, 0, 0, 0, new SurfaceRegion(0, 0, 32, 40), false, 11);
        Assert.Equal([(16, -256, 3), (12, 0, 2)], asked);
        Assert.Equal([1, 2], target.Pixels.ToArray().Where(static pixel => pixel != Background));
    }

    [Fact]
    public void WhatASheetLacksIsNamed()
    {
        Assert.Equal("Frame(s) missing in 'SHORT.PCK' for armor 'SHORT'", Assert.Throws<InvalidOperationException>(() => Parts(Unit("SHORT"))).Message);
        Assert.Equal("Frame(s) missing in 'HANDOB.PCK' for item 'STR_NO_HANDOB'", Assert.Throws<InvalidOperationException>(() => Parts(Unit("SOLDIER", 5, "STR_NO_HANDOB"))).Message);
        Assert.Equal("", Parts(Unit("SNAKEMAN") with { IsOut = true }));
        // A number that the reference has no routine for.
        Assert.Equal("Armor 'NO_ROUTINE' has the drawing routine 23, and there are only 0 to 22.", Assert.Throws<InvalidOperationException>(() => Parts(Unit("NO_ROUTINE"))).Message);
        Assert.Equal("Armor 'BELOW_ROUTINES' has the drawing routine -1, and there are only 0 to 22.", Assert.Throws<InvalidOperationException>(() => Parts(Unit("BELOW_ROUTINES"))).Message);
    }

    [Fact]
    public void AKilledUnitBurnsAsItFalls()
    {
        foreach (var (overkill, phase, expected) in new[] { (0, 2, 0), (15, 0, 2), (15, 2, 8), (30, 2, 16), (90, 2, 16), (90, 0, 5) })
        {
            var burns = -1;
            var scripts = new PlainBattleScripts { Color = (_, _, pixel, _, _, burn) => burns = burn };
            new UnitSprite(Sprites.Value, scripts, false, false).Draw(Clear(), Unit("SOLDIER"), new BattleUnitMotion(BattleMotion.Collapsing, FallingPhase: phase) { Overkill = overkill, MaxHealth = 30 }, 0, 0, 0, 0,
                new SurfaceRegion(0, 0, 32, 40), false, 0);
            Assert.Equal(expected, burns);
        }
    }

    [Fact]
    public void TheArrowOfTheSelectedUnitRisesWithItsHeight()
    {
        var (standing, kneeling) = (Top(Unit("SOLDIER")), Top(Unit("SOLDIER") with { Kneeled = true }));
        // 22 and 14 high, and two more for one that kneels.
        Assert.Equal(22 - 14 - 2, kneeling - standing);
        Assert.Equal(5, standing - Top(Unit("SOLDIER") with { Look = Look("SOLDIER") with { FloatHeight = 5 } }));

        // The first row of the map that the selection changes.
        static int Top(BattleUnitView unit)
        {
            var map = NewMap(unit, Tile(new(1, 1, 0), 0));
            map.SetCursorType(CursorType.Normal);
            map.Invalidate();
            map.Draw();
            var plain = map.Buffer!.Pixels.ToArray();
            map.Model.Screen = map.Model.Screen with { SelectedUnitId = unit.Id };
            map.Invalidate();
            map.Draw();
            var first = map.Buffer!.Pixels.ToArray().Zip(plain).ToList().FindIndex(static pair => pair.First != pair.Second);
            Assert.NotEqual(-1, first);
            // Only the side whose turn it is has the arrow.
            map.Model.Apply(new BattleSideChanged(1, BattleFaction.Hostile));
            map.Invalidate();
            map.Draw();
            Assert.Equal(plain, map.Buffer!.Pixels.ToArray());
            return first / map.Width;
        }
    }

    [Fact]
    public void FireBreathAndTheArrowLieOverTheUnit()
    {
        var whole = new SurfaceRegion(0, 0, 32, 40);
        var unit = Unit("SOLDIER") with { Fire = 1 };
        // The flames are never dark, and the breath has the unit's shade.
        Assert.Equal([(2, 10, 0x33)], Marks(unit, BattleUnitMotion.Rest));
        var breath = new BattleUnitMotion(BattleMotion.None, BreathExhaleFrame: 4);
        unit = unit with { Fire = 0, Kneeled = true };
        Assert.Equal([(1, 10 - 30 + 8 + 15, 0x32 + 3)], Marks(unit, breath, y: 15));
        Assert.Empty(Marks(unit, breath, underwater: false, y: 15));
        Assert.Empty(Marks(unit, breath with { FloorAbove = true }, y: 15));
        Assert.Empty(Marks(Unit("MUTON") with { Kneeled = true }, breath, y: 15));
        Assert.Empty(Marks(unit with { Fire = 1 }, breath, y: 15, mask: new(0, 0, 32, 3)));

        // DETBLOB.DAT's arrows start at its eighth sprite, the first of them to the north-west; the mask does not cut them.
        foreach (var (direction, faction, tftd, color) in new[]
        {
            (0, BattleFaction.Player, false, 0x18), (6, BattleFaction.Player, true, 0x1E), (7, BattleFaction.Player, false, 0x17),
            (0, BattleFaction.Hostile, false, 0xD8), (0, BattleFaction.Neutral, false, 0x28), (0, BattleFaction.Hostile, true, 0xF8), (0, BattleFaction.Neutral, true, 0xA8),
        })
        {
            var target = Clear();
            Draw(target, Unit("SOLDIER", direction) with { Look = Look("SOLDIER") with { OriginalFaction = faction } }, BattleUnitMotion.Rest, 0, new(0, 0, 1, 1), true, tftd, facing: true);
            Assert.Equal(color, target.GetPixel(15, 15));
            Assert.Equal(Background, target.GetPixel(16, 15));
        }

        List<(int X, int Y, int Color)> Marks(BattleUnitView drawn, BattleUnitMotion motion, bool underwater = true, int y = 0, SurfaceRegion? mask = null)
        {
            var target = Clear();
            Draw(target, drawn, motion, y, mask ?? whole, underwater, false, facing: false);
            return [.. Enumerable.Range(0, 32 * 40).Where(at => target.Pixels[at] != Background).Select(at => (at % 32, at / 32, (int)target.Pixels[at]))];
        }

        // The body's own pixels are left out.
        static void Draw(IndexedSurface target, BattleUnitView drawn, BattleUnitMotion motion, int y, SurfaceRegion mask, bool underwater, bool tftd, bool facing) =>
            new UnitSprite(Sprites.Value, new PlainBattleScripts { Color = static (_, _, _, _, _, _) => 0 }, underwater, tftd).Draw(target, drawn, motion, 0, 0, y, 3, mask, facing, 0);
    }

    [Fact]
    public void AnItemOnTheFloorHasItsScriptsSpriteOrElseItsOwn()
    {
        var chosen = 2;
        var parts = new List<(int Part, int Sprite)>();
        var scripts = new PlainBattleScripts
        {
            Select = (part, sprite, _) =>
            {
                parts.Add((part, sprite));
                return chosen;
            },
            Color = static (_, item, pixel, under, shade, _) => item == 11 ? pixel + shade + under : 0,
        };
        var item = new ItemSprite(Sprites.Value, scripts);
        var target = Clear();
        item.Draw(target, 11, "STR_PISTOL", 5, 6, 2, 0);
        Assert.Equal(0x31 + 2 + Background, target.GetPixel(5, 16));
        chosen = 99;
        item.Draw(target, 11, "STR_PISTOL", 7, 6, 2, 0);
        Assert.Equal(0x31 + 2 + Background, target.GetPixel(7, 16));
        // A shadow is black, whatever the colours' script says.
        item.DrawShadow(target, 11, "STR_PISTOL", 9, 6, 0);
        Assert.Equal(15, target.GetPixel(9, 16));
        Assert.All(parts, static part => Assert.Equal((10, 1), part));
    }

    // ---- on the map ----

    /// <summary>A tile the side knows; one with a height and no parts named has a floor, as only a part gives it one.</summary>
    private static BattleTileView Tile(BattlePosition at, int? unit = null, int shade = 0, int level = 0, params int[] parts) =>
        new(at, [.. (level != 0 && parts.Length == 0 ? [0] : parts).Select(static part => new BattleTilePartView((BattleTilePart)part, "ROOM", 0))], 0, 0, [], unit, shade, true, 1, level) { FloorKnown = true };

    private static Map NewMap(BattleUnitView unit, params BattleTileView[] tiles) => NewMap(null, unit, tiles);

    private static Map NewMap(BattleDarkTerrain? dark, BattleUnitView unit, params BattleTileView[] tiles)
    {
        var overview = new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 3, 1, BattleFaction.Player, 0, 0, [unit]) { MapBackgroundColor = Background };
        var map = new Map(new ScreenHarness().Context, Sprites.Value, new PlainBattleScripts(), new BattlePresentationModel(BattleViewer.LocalPlayer, overview, [new BattleLevelView(0, 4, 4, 3, tiles, 0)], [], dark), false, 320, 200);
        map.Init();
        map.SetCursorType(CursorType.None);
        map.Camera.CenterOnPosition(new(1, 1, 0));
        // The air is known, and lit.
        var given = tiles.Select(static tile => tile.Position).ToHashSet();
        for (var index = 0; index < 4 * 4 * 3; index++)
            if (new BattlePosition(index % 4, index / 4 % 4, index / 16) is var at && !given.Contains(at)) Air(map, at, 0);
        return map;
    }

    /// <summary>A tile without a view, of a shade, or with null of which the side knows nothing.</summary>
    private static void Air(Map map, BattlePosition at, int? shade) =>
        map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [], [], []) { BareTiles = [new(at, shade is { } known ? new(true, false, 1, Shade: known) : default)] });

    /// <summary>The rectangle of the unit's solid sprite and its shade.</summary>
    private static (int Left, int Top, int Right, int Bottom, int Shade) Block(Map map, BattlePosition at)
    {
        map.Invalidate();
        map.Draw();
        var (x, y) = map.Camera.ConvertMapToScreen(at);
        (x, y) = (x + map.Camera.MapOffset.X, y + map.Camera.MapOffset.Y);
        var found = Enumerable.Range(0, map.Width * map.Height).Where(index => map.Buffer!.Pixels[index] is not (Background or 0x36)).ToArray();
        if (found.Length == 0) return default;
        var shade = map.Buffer!.Pixels[found[0]] is 15 ? 16 : map.Buffer.Pixels[found[0]] - Solid;
        return (found.Min(index => index % map.Width) - x, found.Min(index => index / map.Width) - y, found.Max(index => index % map.Width) + 1 - x, found.Max(index => index / map.Width) + 1 - y, shade);
    }

    [Fact]
    public void AUnitIsDrawnInsideTheTilesThatItReaches()
    {
        BattlePosition at = new(1, 1, 0), above = new(1, 1, 1);
        var block = Unit("BLOCK");
        Assert.Equal((0, 0, 32, 40, 0), Block(NewMap(block, Tile(at, 1)), at));
        // Up to 16 rows above its tile where another tile lies over it, and 32 on the highest level shown.
        Assert.Equal((0, -24, 32, 16, 0), Block(NewMap(block, Tile(at, 1, level: -24)), at));
        var roofed = NewMap(block, Tile(at, 1, level: -20), Tile(above, parts: 0));
        roofed.Camera.ToggleShowAllLayers();
        Assert.Equal((0, -16, 32, 20, 0), Block(roofed, at));

        // Without a floor between them the tile above draws the rest: the unit's own ends 8 rows below its top, the other's begins 16 above its own.
        var open = NewMap(block, Tile(at, 1, level: -20));
        open.Camera.ToggleShowAllLayers();
        Assert.Equal((0, -20, 32, 20, 0), Block(open, at));
        var hole = NewMap(block, Tile(at, 1, level: -20), Tile(above) with { Parts = [new(BattleTilePart.Floor, "ROOM", 1)] });
        hole.Camera.ToggleShowAllLayers();
        Assert.Equal((0, -20, 32, 20, 0), Block(hole, at));
        // An object above, or a unit that stands at the very top, is as good as a floor.
        var blocked = NewMap(block, Tile(at, 1, level: -20), Tile(above, parts: 3));
        blocked.Camera.ToggleShowAllLayers();
        Assert.Equal((0, -16, 32, 20, 0), Block(blocked, at));
        var atTop = NewMap(block, Tile(at, 1, level: -24));
        atTop.Camera.ToggleShowAllLayers();
        Assert.Equal((0, -16, 32, 16, 0), Block(atTop, at));
    }

    [Theory]
    [InlineData(0, 4, 12, 4)]
    [InlineData(-12, 4, 12, 8)]
    [InlineData(-7, 4, 12, 6)]
    [InlineData(-24, 4, 12, 12)]
    // What the side does not know above is dark.
    [InlineData(-6, 4, null, 7)]
    public void AUnitThatStandsHighHasSomeOfTheShadeAbove(int level, int shade, int? above, int expected)
    {
        BattlePosition at = new(1, 1, 0);
        var map = NewMap(Unit("BLOCK"), Tile(at, 1, shade, level));
        Air(map, new(1, 1, 1), above);
        Assert.Equal(expected, Block(map, at).Shade);
        Assert.Equal(16, Block(NewMap(Unit("BLOCK"), Tile(at, 1, shade) with { FloorKnown = false }), at).Shade);
    }

    /// <summary>A side can see a unit without the floor under it: it is a black shape, as high as it stands (<c>getTerrainLevel</c> asks nobody what is discovered).</summary>
    [Fact]
    public void AUnitOnAFloorThatTheSideDoesNotKnowStandsAsHighAsItIs()
    {
        BattlePosition at = new(1, 1, 0);
        var raised = NewMap(Dark(3), Unit("BLOCK"), Tile(at, 1, level: -20) with { FloorKnown = false, Parts = [] });
        Air(raised, new(1, 1, 1), null);
        Assert.Equal((0, -20, 32, 20, 16), Block(raised, at));
        var atTop = NewMap(Dark(4), Unit("BLOCK"), Tile(at, 1, level: -24) with { FloorKnown = false, Parts = [] });
        Air(atTop, new(1, 1, 1), null);
        atTop.Camera.ToggleShowAllLayers();
        Assert.Equal((0, -16, 32, 16, 16), Block(atTop, at));

        // The host tells the shapes of all that the side has not discovered.
        BattleDarkTerrain Dark(int floor)
        {
            var parts = Enumerable.Repeat(BattleDarkPart.None, 4 * 4 * 3 * 4).ToArray();
            parts[(at.Y * 4 + at.X) * 4] = new BattleDarkPart(0, false, floor);
            return new BattleDarkTerrain(["ROOM"], parts, Enumerable.Repeat(BattleDarkItem.None, 48).ToArray(), new BattleTileSight[48]);
        }
    }

    /// <summary><c>_debugVisionMode</c>: 1 halves every shade and lets no unit be darker than the night vision does, 2 lights all that is discovered.</summary>
    [Theory]
    [InlineData(0, 12, true, 12)]
    [InlineData(1, 6, true, 3)]
    [InlineData(1, 12, true, 4)]
    [InlineData(1, 12, false, 4)]
    [InlineData(2, 12, true, 0)]
    [InlineData(2, 12, false, 16)]
    public void TheDebugVisionLightsAUnit(int mode, int shade, bool known, int expected)
    {
        BattlePosition at = new(1, 1, 0);
        var map = NewMap(Unit("BLOCK"), Tile(at, 1, shade) with { FloorKnown = known });
        map.Model.Screen = new BattleScreenState(0, DebugVision: mode);
        Assert.Equal(expected, Block(map, at).Shade);
    }

    [Fact]
    public void ALargeUnitStandsAsHighAsItsHighestTile()
    {
        BattlePosition at = new(1, 1, 0);
        var unit = Unit("BIG_BLOCK") with { Look = Look("BIG_BLOCK", 2) };
        var map = NewMap(unit, Tile(at, 1), Tile(new(2, 1, 0), 1), Tile(new(1, 2, 0), 1, level: -10), Tile(new(2, 2, 0), 1));
        // Its four tiles make a rectangle of 64 by 56, ten rows higher.
        Assert.Equal((-16, -10, 48, 46, 0), Block(map, at));
    }

    [Fact]
    public void WhatStoppedAShotAtAUnitPulsesAndAltShowsWhereItFaces()
    {
        BattlePosition at = new(1, 1, 0);
        var map = NewMap(Unit("BLOCK"), Tile(at, 1, shade: 9));
        map.MarkObstacles([new BattleObstacleView(at, null, 1)]);
        Assert.Equal(9, Block(map, at).Shade);
        map.EnableObstacles();
        foreach (var shade in new[] { 5, 7, 9, 7, 5 })
        {
            Assert.Equal(shade, Block(map, at).Shade);
            map.Animate(false);
        }
        foreach (var (alt, ctrl, shown) in new[] { (true, false, true), (true, true, false), (false, false, false) })
        {
            map.Model.Screen = new BattleScreenState(0, alt, ctrl);
            Block(map, at);
            Assert.Equal(shown, map.Buffer!.Pixels.Contains((byte)0x18));
        }
    }

    [Fact]
    public void AUnitLiesUnderTheSmokeAndOverTheItem()
    {
        BattlePosition at = new(1, 1, 0);
        var tile = Tile(at, 1) with { Items = [new(11, "STR_PISTOL", Top: true)] };
        var map = NewMap(Unit("BLOCK"), tile);
        var (x, y) = map.Camera.ConvertMapToScreen(at);
        (x, y) = (x + map.Camera.MapOffset.X, y + map.Camera.MapOffset.Y + 10);
        Block(map, at);
        Assert.Equal(Solid, map.Buffer!.GetPixel(x, y));
        map = NewMap(Unit("BLOCK"), tile with { Smoke = 1, Fire = 1 });
        Block(map, at);
        Assert.Equal((Solid, 0x33), (map.Buffer!.GetPixel(x, y), map.Buffer.GetPixel(x + 2, y)));
    }

    [Fact]
    public void AFrameWithUnitsAllocatesNothing()
    {
        BattlePosition at = new(1, 1, 0);
        var unit = Unit("SOLDIER", 3, "STR_RIFLE", "STR_PISTOL") with { Fire = 1 };
        var map = NewMap(unit, Tile(at, 1, level: -8) with { Items = [new(11, "STR_PISTOL", Top: true)] });
        map.Model.Screen = new BattleScreenState(0, Alt: true);
        for (var step = 0; step < 16; step++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 16; step++) Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Frame()
        {
            map.Animate(true);
            map.Draw();
        }
    }

    private static IndexedSurface Clear()
    {
        var target = new IndexedSurface(32, 40);
        target.Clear(Background);
        return target;
    }
}
