using Oxce.Core.Random;
using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Engine;

/// <summary>The drawing routines of the civilians and the larger sheets, the unit between two tiles, the marks over bodies and the breath (Phase 8 branch 3 S14).</summary>
public sealed partial class BattleUnitSpriteTests
{
    /// <summary>All eight directions, as the reference draws them (its own sprites of these routines are compared by <c>PrivateBattleMapTests</c>, on the armors of the plain games).</summary>
    [Theory]
    [InlineData("CIVILIAN", 0, null, null, "T0 | T1 | T2 | T3 | T4 | T5 | T6 | T7")]
    [InlineData("DIVING_CIVILIAN", 0, null, null, "T67 | T66 | T65 | T64 | T71 | T70 | T69 | T68")]
    [InlineData("OTHER_CIVILIAN", 0, "STR_PISTOL", null, "r0 T140 | T141 r1 | T142 r2 | T143 r3 | T144 r4 | r5 T145 | r6 T146 | r7 T147")]
    [InlineData("CIVILIAN", 0, "STR_PISTOL", "STR_PISTOL", "l0@-8,1 r0 T0 | l1@3,-4 T1 r1 | T2 l2@5,-2 r2 | T3 r3 l3@12,0 | T4 r4 l4@6,3 | r5 T5 l5@-1,3 | r6 T6 l6@-5,5 | r7 l7@-13,0 T7")]
    [InlineData("CIVILIAN", 0, "STR_PISTOL", "STR_RIFLE", "l8 T0 | l9 T1 | T2 l10 | T3 l11 | T4 l12 | T5 l13 | T6 l14 | l15 T7")]
    [InlineData("CIVILIAN", 4, "STR_RIFLE", null, "r10@8,-6 T0 | T1 r11@10,-3 | T2 r12@7,0 | T3 r13@4,2 | T4 r14@-9,0 | r15@-11,-4 T5 | r8@-7,-7 T6 | r9@-3,-9 T7")]
    [InlineData("CIVILIAN", 4, null, "STR_RIFLE", "l10@0,-4 T0 | l11@6,-4 T1 | T2 l12@6,-1 | T3 l13@12,0 | T4 l14@-4,5 | T5 l15@-5,0 | T6 l8@-5,1 | l9@-13,0 T7")]
    [InlineData("CIVILIAN", 1, "STR_RIFLE", null, "r8 T11 | T19 r9 | T27 r10 | T35 r11 | T43 r12 | r13 T51 | r14 T59 | r15 T67")]
    [InlineData("CIVILIAN", 0, "STR_BUILT_IN_SHOWN", null, "T0 | T1 | T2 | T3 | T4 | T5 | T6 | T7")]
    [InlineData("SNAKEMAN", 0, null, null, "L0 G16 T24 R8 | L1 G17 T25 R9 | L2 G18 T26 R10 | G19 T27 L3 R11 | R12 G20 T28 L4 | R13 G21 T29 L5 | R14 G22 T30 L6 | L7 R15 G23 T31")]
    [InlineData("SNAKEMAN", 0, "STR_PISTOL", "STR_PISTOL", "r0@0,2 l0@-8,1 L107 G16 T24 R99 | L108 G17 l1@2,-4 T25 r1@0,1 R100 | L109 G18 T26 R101 r2@0,1 l2@7,-2 | G19 T27 L110 R102 r3 l3@13,0 | R103 G20 T28 L111 r4 l4@7,3 | R104 G21 T29 L112 r5 l5@0,3 | R105 G22 r6 l6@-3,5 T30 L113 | r7 l7@-15,0 L114 R106 G23 T31")]
    [InlineData("SNAKEMAN", 0, "STR_RIFLE", null, "r8 L107 G16 T24 R115 | L108 G17 T25 r9 R116 | L109 G18 T26 R117 r10 | G19 T27 L110 R118 r11 | R119 G20 T28 L111 r12 | R120 G21 T29 L112 r13 | R121 G22 r14 T30 L113 | r15 L114 R122 G23 T31")]
    [InlineData("SNAKEMAN", 4, "STR_RIFLE", null, "r10@8,-6 L107 G16 T24 R123 | L108 G17 T25 r11@10,-3 R124 | L109 G18 T26 R125 r12@5,0 | G19 T27 L110 R126 r13@2,0 | R127 G20 T28 L111 r14@-8,2 | R128 G21 T29 L112 r15@-10,-3 | R129 G22 r8@-5,-7 T30 L113 | r9@-2,-9 L114 R130 G23 T31")]
    [InlineData("SNAKEMAN", 4, null, "STR_RIFLE", "l10@0,-4 L107 G16 T24 R123 | L108 G17 l11@6,-4 T25 R124 | L109 G18 T26 R125 l12@6,-1 | G19 T27 L110 R126 l13@12,0 | R127 G20 T28 L111 l14@-4,5 | R128 G21 T29 L112 l15@-5,0 | R129 G22 l8@-5,1 T30 L113 | l9@-13,0 L114 R130 G23 T31")]
    [InlineData("SNAKEMAN", 1, "STR_PISTOL", null, "r0@0,1 L0@2,1 G35 T24@2,1 R99@2,1 | L1@2,1 G43 T25@2,1 r1@0,1 R100@2,1 | L2@2,1 G51 T26@2,1 R101@2,1 r2@0,1 | G59 T27@0,1 L3@0,1 R102@0,1 r3@0,1 | R103@-2,1 G67 T28@-2,1 L4@-2,1 r4@0,1 | R104@-2,1 G75 T29@-2,1 L5@-2,1 r5@0,1 | R105@-2,1 G83 r6@0,1 T30@-2,1 L6@-2,1 | r7@0,1 L7@0,1 R106@0,1 G91 T31@0,1")]
    [InlineData("SNAKEMAN", 1, null, "STR_RIFLE", "l8@0,2 L107@2,1 G35 T24@2,1 R115@2,1 | L108@2,1 G43 l9@0,-3 T25@2,1 R116@2,1 | L109@2,1 G51 T26@2,1 R117@2,1 l10@0,-1 | G59 T27@0,1 L110@0,1 R118@0,1 l11@0,1 | R119@-2,1 G67 T28@-2,1 L111@-2,1 l12@0,4 | R120@-2,1 G75 T29@-2,1 L112@-2,1 l13@0,4 | R121@-2,1 G83 l14@0,6 T30@-2,1 L113@-2,1 | l15@0,1 L114@0,1 R122@0,1 G91 T31@0,1")]
    [InlineData("CHRYSSALID", 0, null, null, "L0 G16 T24 R8 | L1 G17 T25 R9 | L2 G18 T26 R10 | G19 T27 L3 R11 | R12 G20 T28 L4 | R13 G21 T29 L5 | R14 G22 T30 L6 | L7 R15 G23 T31")]
    [InlineData("CHRYSSALID", 1, null, null, "L35 G51 T24 R43 | L59 G75 T25 R67 | L83 G99 T26 R91 | G123 T27 L107 R115 | R139 G147 T28 L131 | R163 G171 T29 L155 | R187 G195 T30 L179 | L203 R211 G219 T31")]
    [InlineData("TENTACULAT", 0, null, null, "T0 | T1 | T2 | T3 | T4 | T5 | T6 | T7")]
    [InlineData("TENTACULAT", 1, null, null, "T8 | T9 | T10 | T11 | T12 | T13 | T14 | T15")]
    public void EachRoutineHasItsPartsAndTheirOrder(string armor, int motion, string? right, string? left, string expected) =>
        Assert.Equal(expected, string.Join(" | ", Enumerable.Range(0, 8).Select(direction => Parts(Unit(armor, direction, right, left), Moves((BattleMotion)motion, motion == 1 ? 3 : 0)))));

    [Theory]
    [InlineData("SNAKEMAN", 1, "L1@0,3 G40 T25@0,3 R9@0,3 | L1@0,3 G41 T25@0,3 R9@0,3 | L1@1,2 G42 T25@1,2 R9@1,2 | L1@2,1 G43 T25@2,1 R9@2,1 | L1@3,0 G44 T25@3,0 R9@3,0 | L1@3,0 G45 T25@3,0 R9@3,0 | L1@2,1 G46 T25@2,1 R9@2,1 | L1@1,2 G47 T25@1,2 R9@1,2")]
    [InlineData("SNAKEMAN", 5, "R13@0,3 G72 T29@0,3 L5@0,3 | R13@0,3 G73 T29@0,3 L5@0,3 | R13@-1,2 G74 T29@-1,2 L5@-1,2 | R13@-2,1 G75 T29@-2,1 L5@-2,1 | R13@-3,0 G76 T29@-3,0 L5@-3,0 | R13@-3,0 G77 T29@-3,0 L5@-3,0 | R13@-2,1 G78 T29@-2,1 L5@-2,1 | R13@-1,2 G79 T29@-1,2 L5@-1,2")]
    [InlineData("SNAKEMAN", 3, "G56 T27@0,3 L3@0,3 R11@0,3 | G57 T27@0,3 L3@0,3 R11@0,3 | G58 T27@0,2 L3@0,2 R11@0,2 | G59 T27@0,1 L3@0,1 R11@0,1 | G60 T27 L3 R11 | G61 T27 L3 R11 | G62 T27@0,1 L3@0,1 R11@0,1 | G63 T27@0,2 L3@0,2 R11@0,2")]
    [InlineData("CHRYSSALID", 0, "L32 G48 T24@0,1 R40 | L33 G49 T24 R41 | L34 G50 T24@0,-1 R42 | L35 G51 T24 R43 | L36 G52 T24@0,1 R44 | L37 G53 T24 R45 | L38 G54 T24@0,-1 R46 | L39 G55 T24 R47")]
    [InlineData("CIVILIAN", 2, "T24 | T25 | T26 | T27 | T28 | T29 | T30 | T31")]
    [InlineData("DIVING_CIVILIAN", 0, "T0 | T1 | T2 | T3 | T4 | T5 | T6 | T7")]
    [InlineData("OTHER_CIVILIAN", 0, "T76 | T77 | T78 | T79 | T80 | T81 | T82 | T83")]
    public void EachPhaseOfAWalkHasItsFrames(string armor, int direction, string expected) =>
        Assert.Equal(expected, string.Join(" | ", Enumerable.Range(0, 8).Select(phase => Parts(Unit(armor, direction), Moves(BattleMotion.Walking, phase)))));

    [Theory]
    [InlineData("SILACOID", "T0 | T1 | T2 | T3 | T4 | T3 | T2 | T1 | T0")]
    [InlineData("CELATID", "T0 | T1 | T2 | T3 | T4 | T5 | T6 | T7 | T0")]
    [InlineData("BIODRONE", "T0 | T1 | T2 | T3 | T4 | T5 | T6 | T7 | T0")]
    [InlineData("HALLUCINOID", "B0:0 | B0:1 | B0:2 | B0:3 | B0:4 | B0:5 | B0:6 | B0:7 | B0:0")]
    [InlineData("XARQUID", "B0:32 | B0:33 | B0:34 | B0:35 | B0:32 | B0:33 | B0:34 | B0:35 | B0:32")]
    public void SomeUnitsPulseWithTheMap(string armor, string expected) =>
        Assert.Equal(expected, string.Join(" | ", Enumerable.Range(0, 9).Select(frame => Parts(Unit(armor, 2), tile: frame % Look(armor).Size, frame: frame))));

    [Theory]
    [InlineData("SECTOPOD", false, -1, "B0:2 | B0:66 | B1:10 | B1:70 | B2:18 | B2:74 | B3:26 | B3:78")]
    [InlineData("TRISCENE", false, -1, "B0:40 | B0:42 | B1:45 | B1:47 | B2:50 | B2:52 | B3:55 | B3:57")]
    [InlineData("DEPTHS_TANK", false, 1, "B0:32@0,4 U269@-5,0 | B0:33@0,4 U269@-5,0 | B1:36@0,4 | B1:37@0,4 | B2:40@0,4 | B2:41@0,4 | B3:44@0,4 U269@-5,-16 | B3:45@0,4 U269@-5,-16")]
    [InlineData("DEPTHS_TANK", true, 1, "B0:162@0,4 U269@-5,0 | B0:162@0,4 U269@-5,0 | B1:166@0,4 | B1:166@0,4 | B2:170@0,4 | B2:170@0,4 | B3:174@0,4 U269@-5,-16 | B3:174@0,4 U269@-5,-16")]
    [InlineData("XARQUID", false, -1, "B0:34 | B0:34 | B1:38 | B1:38 | B2:42 | B2:42 | B3:46 | B3:46")]
    public void ALargeUnitWalksTileByTile(string armor, bool hovers, int turret, string expected)
    {
        var unit = Unit(armor, 2) with { TurretDirection = 5, Look = Look(armor, 2) with { OriginallyFlies = hovers, TurretType = turret } };
        Assert.Equal(expected, string.Join(" | ", Enumerable.Range(0, 4).SelectMany(tile => new[] { Parts(unit, tile: tile, frame: 6), Parts(unit, Moves(BattleMotion.Walking, 5), tile, frame: 6) })));
    }

    [Fact]
    public void ATurretOfTheDepthsLiesOverItsTilesAndUnderAFloor()
    {
        Assert.Equal("B0:0@0,4 U256@-2,5 | B3:12@0,4 U256@-2,-11 | B0:16@0,4 U256@-6,3 | B3:28@0,4 U256@-6,-13 | B0:32@0,4 U256@-5,0 | B3:44@0,4 U256@-5,-16 | B0:48@0,4 U256 | B3:60@0,4 U256@0,-16 | B0:64@0,4 U256@5,0 | B3:76@0,4 U256@5,-16 | B0:80@0,4 U256@6,3 | B3:92@0,4 U256@6,-13 | B0:96@0,4 U256@2,5 | B3:108@0,4 U256@2,-11 | B0:112@0,4 U256@0,4 | B3:124@0,4 U256@0,-12", string.Join(" | ", Enumerable.Range(0, 16).Select(static index => Parts(Tank(index / 2), tile: index % 2 * 3))));
        Assert.DoesNotContain('U', Parts(Tank(0), new BattleUnitMotion(BattleMotion.None, FloorAbove: true), tile: 3));

        static BattleUnitView Tank(int direction) => Unit("DEPTHS_TANK", direction) with { Look = Look("DEPTHS_TANK", 2) with { TurretType = 0 } };
    }

    [Theory]
    [InlineData("CIVILIAN", 74)]
    [InlineData("DIVING_CIVILIAN", 74)]
    [InlineData("OTHER_CIVILIAN", 150)]
    [InlineData("SNAKEMAN", 98)]
    [InlineData("CHRYSSALID", 226)]
    [InlineData("SILACOID", 8)]
    [InlineData("CELATID", 27)]
    [InlineData("BIODRONE", 10)]
    [InlineData("TENTACULAT", 18)]
    public void EachSheetHasItsFramesOfAFall(string armor, int frame) => Assert.Equal($"C{frame}", Parts(Unit(armor, 3, "STR_PISTOL"), new BattleUnitMotion(BattleMotion.Collapsing, FallingPhase: 2)));

    [Fact]
    public void ASilacoidStiffensToAim() => Assert.Equal("T5", Parts(Unit("SILACOID", 3), Moves(BattleMotion.Aiming), frame: 2));

    /// <summary>Of two weapons for two hands the left hand's lies at the left hand's place, though it is drawn as the right one.</summary>
    [Fact]
    public void ACivilianHoldsTheActiveLeftRifleAtTheLeft()
    {
        var both = Unit("CIVILIAN", 0, "STR_RIFLE", "STR_CANNON");
        Assert.Equal("r8 T0", Parts(both));
        Assert.Equal("r16@-8,1 T0", Parts(both with { LeftHandActive = true }));
    }

    // ---- between two tiles ----

    private static readonly BattlePosition Center = new(1, 1, 0);

    /// <summary>A walk of the solid unit from the middle tile, as the model has it at a phase: the unit is on its new tile from the middle of the step on.</summary>
    private static Map Walking(int direction, int phase, BattlePosition to, bool registered = true, int vertical = 0, BattlePosition? start = null, bool large = false, params BattleTileView[] others)
    {
        var from = start ?? Center;
        var middle = vertical != 0 ? 4 : large ? LargeMiddles[direction] : 4 + 4 * (direction % 2);
        var unit = Unit("BLOCK", direction) with { Position = phase < middle ? from : to };
        if (large) unit = unit with { Look = Look("BIG_BLOCK", 2) };
        var tiles = new Dictionary<BattlePosition, BattleTileView>();
        for (var index = 0; index < 16; index++) tiles.Add(new(index % 4, index / 4, 0), Tile(new(index % 4, index / 4, 0), parts: 0));
        foreach (var other in others) tiles[other.Position] = other;
        for (var part = 0; part < (large ? 4 : 1); part++)
        {
            var under = unit.Position!.Value with { X = unit.Position.Value.X + part % 2, Y = unit.Position.Value.Y + part / 2 };
            tiles[under] = (tiles.GetValueOrDefault(under) ?? Tile(under)) with { UnitId = unit.Id };
        }
        var map = NewMap(unit, [.. tiles.Values]);
        map.Model.SetMotion(unit.Id, new BattleUnitMotion(vertical != 0 ? BattleMotion.Flying : BattleMotion.Walking, phase % 8) { DiagonalPhase = phase / 8 * 8, VerticalDirection = vertical, Destination = to, LastPosition = from });
        map.MovingUnitId = registered ? unit.Id : null;
        map.Camera.ToggleShowAllLayers();
        return map;
    }

    /// <summary>The phase in which a large unit is on its new tiles (<c>BattleUnit::keepWalking</c>): for 0, 6 and 7 the end of the step, so never before it.</summary>
    private static readonly int[] LargeMiddles = [8, 5, 1, 1, 1, 12, 8, 16];

    private static BattlePosition Ahead(int direction, BattlePosition of) =>
        new(of.X + (direction is 1 or 2 or 3 ? 1 : direction is 5 or 6 or 7 ? -1 : 0), of.Y + (direction is 3 or 4 or 5 ? 1 : direction is 7 or 0 or 1 ? -1 : 0), of.Z);

    [Theory]
    [InlineData(2, 2, 1, "0,0,32,40 4,2,36,42 8,4,40,44 12,6,44,46")]
    [InlineData(6, 0, 1, "0,0,32,40 -4,-2,28,38 -8,-4,24,36 -12,-6,20,34")]
    [InlineData(4, 1, 2, "0,0,32,40 -4,2,28,42 -8,4,24,44 -12,6,20,46")]
    [InlineData(1, 2, 0, "0,0,32,40 4,0,36,40 8,0,40,40 12,0,44,40 16,0,48,40 24,0,56,40 30,0,62,40")]
    [InlineData(5, 0, 2, "0,0,32,40 -4,0,28,40 -8,0,24,40 -12,0,20,40 -16,0,16,40 -24,0,8,40 -30,0,2,40")]
    [InlineData(3, 2, 2, "0,0,32,40 0,2,32,42 0,4,32,44 0,6,32,46 0,8,32,48 0,12,32,52 0,15,32,55")]
    [InlineData(7, 0, 0, "0,0,32,40 0,-2,32,38 0,-4,32,36 0,-6,32,34 0,-8,32,32 0,-12,32,28 0,-15,32,25")]
    public void AWalkingUnitGoesEvenlyFromTileToTile(int direction, int x, int y, string expected) =>
        Assert.Equal(expected, string.Join(' ', ShownPhases.Where(phase => direction % 2 != 0 || phase < 8).Select(phase => RectangleOf(Walking(direction, phase, new(x, y, 0))))));

    private static readonly int[] ShownPhases = [0, 2, 4, 6, 8, 12, 15];

    private static string RectangleOf(Map map) => Block(map, Center) is var block ? FormattableString.Invariant($"{block.Left},{block.Top},{block.Right},{block.Bottom}") : "";

    /// <summary>So it shows the part that each tile draws in either half of the step.</summary>
    [Theory]
    [InlineData(0, "4,-2,32,38 32,-6,44,32")]
    [InlineData(1, "8,0,16,40 48,0,56,40")]
    [InlineData(2, "4,2,16,40 16,6,44,46")]
    [InlineData(3, "0,0,0,0 0,12,32,52")]
    [InlineData(4, "16,2,28,40 -12,6,16,46")]
    [InlineData(5, "16,0,24,40 -24,0,-16,40")]
    [InlineData(6, "0,-2,28,38 -12,-6,0,32")]
    [InlineData(7, "0,-4,32,36 0,0,0,0")]
    public void AUnitInMotionThatDoesNotWalkIsDrawnByItsOwnTileAlone(int direction, string expected) =>
        Assert.Equal(expected, string.Join(' ', Enumerable.Range(0, 2).Select(half => RectangleOf(Walking(direction, (2 + 4 * half) * (1 + direction % 2), Ahead(direction, Center), registered: false)))));

    /// <summary>The last phase on the old tiles and the first on the new, two pixels apart.</summary>
    [Theory]
    [InlineData(0, "-2,-7,62,49")]
    [InlineData(1, "-8,0,56,56 -6,0,58,56")]
    [InlineData(2, "-16,0,48,56 -14,1,50,57")]
    [InlineData(3, "-16,0,48,56 -16,1,48,57")]
    [InlineData(4, "-16,0,48,56 -18,1,46,57")]
    [InlineData(5, "-38,0,26,56 -40,0,24,56")]
    [InlineData(6, "-30,-7,34,49")]
    [InlineData(7, "-16,-15,48,41")]
    public void ALargeUnitGoesEvenlyToo(int direction, string expected) =>
        Assert.Equal(expected, string.Join(' ', new[] { LargeMiddles[direction] - 1, LargeMiddles[direction] }.Where(phase => phase < 8 + 8 * (direction % 2)).Select(phase => RectangleOf(Walking(direction, phase, Ahead(direction, Center), large: true)))));

    [Fact]
    public void AUnitGoesUpAndDownInItsColumn()
    {
        BattlePosition above = new(1, 1, 1);
        Assert.Equal("0,0,32,40 0,-3,32,37 0,-6,32,34 0,-9,32,31 0,-12,32,28 0,-15,32,25 0,-18,32,22 0,-21,32,19", string.Join(' ', Enumerable.Range(0, 8).Select(phase => RectangleOf(Walking(2, phase, above, vertical: 8)))));
        // Up to raised ground, and from raised ground to the level above.
        Assert.Equal("0,0,32,40 2,-1,34,39 4,-2,36,38 6,-3,38,37 8,-4,40,36 10,-5,42,35 12,-6,44,34 14,-7,46,33", string.Join(' ', Enumerable.Range(0, 8).Select(phase => RectangleOf(Walking(2, phase, new(2, 1, 0), others: Tile(new(2, 1, 0), level: -16, parts: 2))))));
        Assert.Equal("0,-16,32,24 2,-16,34,24 4,-16,36,24 6,-16,38,24 8,-16,40,24 10,-16,42,24 12,-16,44,24 14,-16,46,24", string.Join(' ', Enumerable.Range(0, 8).Select(phase => RectangleOf(Walking(2, phase, new(2, 1, 1), others: Tile(Center, level: -16, parts: 2))))));
        // Down again, straight and by a step.
        Assert.Equal("0,-24,32,16 0,-21,32,16 0,-18,32,16 0,-15,32,16 0,-12,32,28 0,-9,32,31 0,-6,32,34 0,-3,32,37", string.Join(' ', Enumerable.Range(0, 8).Select(phase => RectangleOf(Walking(2, phase, Center, vertical: 9, start: above)))));
        Assert.Equal("0,-24,32,16 2,-20,34,20 4,-16,36,24 6,-12,38,24 8,-8,40,32 10,-4,42,36 12,0,44,40 14,4,46,44", string.Join(' ', Enumerable.Range(0, 8).Select(phase => RectangleOf(Walking(2, phase, new(2, 1, 0), start: above)))));
    }

    [Fact]
    public void TheHeightOfUndiscoveredGroundIsItsBlackShapes()
    {
        BattlePosition to = new(2, 1, 0);
        var parts = Enumerable.Repeat(BattleDarkPart.None, 4 * 4 * 3 * 4).ToArray();
        parts[(1 * 4 + 2) * 4] = new BattleDarkPart(0, false, 2);
        var unit = Unit("BLOCK", 2);
        var tile = Tile(Center, 1);
        var sight = new BattleTileSight[48];
        sight[5] = tile.Sight;
        var overview = new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 3, 1, BattleFaction.Player, 0, 0, [unit]) { MapBackgroundColor = Background };
        var model = new BattlePresentationModel(BattleViewer.LocalPlayer, overview, [new BattleLevelView(0, 4, 4, 3, [tile], 0)], [], new BattleDarkTerrain(["ROOM"], parts, Enumerable.Repeat(BattleDarkItem.None, 48).ToArray(), sight));
        var map = new Map(new ScreenHarness().Context, Sprites.Value, new PlainBattleScripts(), model, false, 320, 200);
        map.Init();
        map.SetCursorType(CursorType.None);
        map.Camera.CenterOnPosition(Center);
        model.SetMotion(1, new BattleUnitMotion(BattleMotion.Walking, 3) { Destination = to, LastPosition = Center });
        // Three eighths of the way up to 16, and as far into the dark: a quarter of it is above the tile that the unit leaves, all of it where it goes.
        map.Invalidate();
        map.Draw();
        var (x, y) = map.Camera.ConvertMapToScreen(Center);
        Assert.Equal(Solid + (4 * 10 + 16 * 6) / 16, map.Buffer!.GetPixel(x + map.Camera.MapOffset.X + 10, y + map.Camera.MapOffset.Y + 3 - 6));
    }

    /// <summary>The model holds a tile that lost its last part as it was, but it is as low as any empty one (<c>Tile::setMapData</c>), for a unit that comes there and for the floor that its top was to the tile above.</summary>
    [Fact]
    public void ATileThatLostItsLastPartHasNoHeight()
    {
        BattlePosition to = new(2, 1, 0), above = new(1, 1, 1);
        string Steps(bool destroyed, bool leaves) => string.Join(' ', Enumerable.Range(0, 8).Select(phase =>
        {
            var place = leaves ? Center : to;
            var map = Walking(2, phase, to, others: Tile(place, level: -16, parts: 0));
            if (destroyed) map.Model.Apply(new TilePartChanged(place, BattleTilePart.Floor, null));
            return RectangleOf(map);
        }));
        const string Even = "0,0,32,40 2,1,34,41 4,2,36,42 6,3,38,43 8,4,40,44 10,5,42,45 12,6,44,46 14,7,46,47";
        Assert.Equal(Even, Steps(destroyed: true, leaves: false));
        Assert.Equal(Even, Steps(destroyed: true, leaves: true));
        Assert.NotEqual(Even, Steps(destroyed: false, leaves: false));
        Assert.NotEqual(Even, Steps(destroyed: false, leaves: true));

        // The unit that has just gone up is still drawn by the tile it left, once no stair closes that off.
        string Up(bool destroyed)
        {
            var map = Walking(2, 4, above, vertical: 8, others: Tile(Center, level: -24, parts: 0));
            if (destroyed) map.Model.Apply(new TilePartChanged(Center, BattleTilePart.Floor, null));
            return RectangleOf(map);
        }
        Assert.Equal(RectangleOf(Walking(2, 4, above, vertical: 8, others: Tile(Center, level: 0))), Up(destroyed: true));
        Assert.NotEqual(Up(destroyed: false), Up(destroyed: true));
    }

    /// <summary>The step alone moves the unit, as <c>BattleUnit::keepWalking</c> does, whether the side's sight has told the tile or not: the air has no view.</summary>
    [Fact]
    public void AUnitThatFliesIsDrawnBeforeItsNewTileIsTold()
    {
        BattlePosition from = new(1, 1, 1), to = new(2, 1, 1);
        Assert.Equal(Flight(told: true), Flight(told: false));
        Assert.DoesNotContain("0,0,0,0", Flight(told: false), StringComparison.Ordinal);

        string Flight(bool told)
        {
            var map = NewMap(Unit("BLOCK", 2) with { Position = from }, Tile(from, 1));
            map.Camera.ToggleShowAllLayers();
            map.MovingUnitId = 1;
            var shown = new List<string>();
            for (var phase = 0; phase < 8; phase++)
            {
                if (phase == 4)
                {
                    map.Model.Apply(new UnitStepped(1, from, to, 0, 0, 0));
                    Assert.Null(map.Model.Tile(to));
                    if (told) map.Model.Apply(new BattleSightChanged(BattleFaction.Player, [Tile(to, 1)], [], []));
                }
                map.Model.SetMotion(1, new BattleUnitMotion(BattleMotion.Flying, phase) { Destination = to, LastPosition = from });
                shown.Add(RectangleOf(map));
            }
            return string.Join(' ', shown);
        }
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 5)]
    // It has come to its new tile, and the reference shades it as there.
    [InlineData(4, 14)]
    [InlineData(6, 14)]
    public void AWalkingUnitTakesTheShadeOfWhereItIs(int phase, int expected)
    {
        BattlePosition to = new(2, 1, 0);
        Assert.Equal(expected, Block(Walking(2, phase, to, others: [Tile(Center, shade: 2), Tile(to, shade: 14)]), Center).Shade);
    }

    // ---- the marks ----

    [Theory]
    [InlineData(BattleBodyMark.None, "", 0)]
    [InlineData(BattleBodyMark.Burning, "STR_COLD", 0x41)]
    [InlineData(BattleBodyMark.Wounded, "", 0x42)]
    [InlineData(BattleBodyMark.Shocked, "", 0x43)]
    [InlineData(BattleBodyMark.Shocked, "STR_COLD", 0x45)]
    [InlineData(BattleBodyMark.Shocked, "STR_UNKNOWN", 0x43)]
    [InlineData(BattleBodyMark.Stunned, "", 0x44)]
    public void AMarkLiesOverABodyInTheTilesShade(BattleBodyMark mark, string enviroEffects, int color)
    {
        var body = new BattleItemView(11, "STR_PISTOL", null) { Mark = mark };
        var tile = Tile(Center, shade: 3, level: -4) with { Items = [new(11, "STR_PISTOL", Top: true)] };
        var parts = Enumerable.Repeat(BattleDarkPart.None, 48 * 4).ToArray();
        // On the tile beside it lies one that the side does not know, which is black, with no image of its own.
        var dark = Enumerable.Repeat(BattleDarkItem.None, 48).ToArray();
        dark[6] = new BattleDarkItem(-1, -4, mark);
        var sight = new BattleTileSight[48];
        sight[5] = tile.Sight;
        var overview = new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 3, 1, BattleFaction.Player, 0, 0, []) { MapBackgroundColor = Background, EnviroEffectsId = enviroEffects };
        var model = new BattlePresentationModel(BattleViewer.LocalPlayer, overview, [new BattleLevelView(0, 4, 4, 3, [tile], 0)], [body], new BattleDarkTerrain(["ROOM"], parts, dark, sight));
        var map = new Map(new ScreenHarness().Context, Sprites.Value, new PlainBattleScripts(), model, false, 320, 200);
        map.Init();
        map.SetCursorType(CursorType.None);
        map.Camera.CenterOnPosition(Center);
        map.Invalidate();
        map.Draw();
        Assert.Equal(mark == BattleBodyMark.None ? Background : color + 3, At(Center));
        Assert.Equal(mark == BattleBodyMark.None ? Background : 15, At(new(2, 1, 0)));

        int At(BattlePosition place)
        {
            var (x, y) = map.Camera.ConvertMapToScreen(place);
            return map.Buffer!.GetPixel(x + map.Camera.MapOffset.X + 6, y + map.Camera.MapOffset.Y + 10 - 4);
        }
    }

    /// <summary>The next stage of a mission may have other effects.</summary>
    [Fact]
    public void AModelThatGoesOnFromAnotherViewTakesItsEnviroEffects()
    {
        var model = With("");
        Assert.True(model.Take(With("STR_COLD")).Battle);
        Assert.Equal("STR_COLD", model.EnviroEffectsId);
        Assert.True(model.Take(With("STR_COLD")).IsEmpty);

        static BattlePresentationModel With(string enviroEffects) =>
            new(BattleViewer.LocalPlayer, new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 3, 1, BattleFaction.Player, 0, 0, []) { EnviroEffectsId = enviroEffects }, [], []);
    }

    // ---- the breath ----

    /// <summary>The client's draws, one after the other.</summary>
    private sealed class Draws(params int[] values) : IRandomSource
    {
        private int _next;
        public int Count => _next;
        public int NextExclusive(int exclusiveMaximum) => throw new NotSupportedException();
        public double NextUnit() => throw new NotSupportedException();
        public int NextInclusive(int minimum, int maximum)
        {
            Assert.Equal((0, 99), (minimum, maximum));
            return values[_next++];
        }
    }

    [Fact]
    public void AUnitThatBreathesDoesSoAgainAtRandom()
    {
        var map = NewMap(Unit("SOLDIER") with { BreathChance = 40 }, Tile(Center, 1));
        var draws = new Draws([40, 39, .. Enumerable.Repeat(99, 40)]);
        map.Seedless = draws;
        Assert.Equal((-1, -1), Step());
        Assert.Equal([(-1, 2), (-1, 1), (0, 0)], [Step(), Step(), Step()]);
        for (var frame = 1; frame <= 15; frame++) Assert.Equal((frame, -1), Step());
        Assert.Equal(2, draws.Count);
        // The breath is over, and the next is drawn for only at the step after.
        Assert.Equal((-1, -1), Step());
        Assert.Equal(2, draws.Count);
        Assert.Equal((-1, -1), Step());
        Assert.Equal(3, draws.Count);

        (int, int) Step()
        {
            map.Animate(false);
            return (map.Model.MotionOf(1).BreathExhaleFrame, map.Model.MotionOf(1).BreathInhaleFrame);
        }
    }

    [Fact]
    public void AStepOrAFallEndsTheBreathAndOtherUnitsHaveNone()
    {
        var unit = Unit("SOLDIER") with { BreathChance = 100 };
        var map = NewMap(unit, Tile(Center, 1));
        Assert.Equal(2, Inhales());
        map.HoldBreath(1);
        Assert.Equal(-1, map.Model.MotionOf(1).BreathInhaleFrame);
        Assert.Equal(2, Inhales());
        // One that flies breathes on, though its step held the breath it had.
        map.Model.SetMotion(1, map.Model.MotionOf(1) with { Motion = BattleMotion.Flying });
        Assert.Equal(1, Inhales());
        map.Model.SetMotion(1, map.Model.MotionOf(1) with { Motion = BattleMotion.Walking });
        Assert.Equal(-1, Inhales());
        Assert.Equal(BattleMotion.Walking, map.Model.MotionOf(1).Motion);
        map.Model.SetMotion(1, BattleUnitMotion.Rest);
        Assert.Equal(2, Inhales());
        map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [unit with { BreathChance = null }]));
        Assert.Equal(-1, Inhales());

        int Inhales()
        {
            map.Animate(false);
            return map.Model.MotionOf(1).BreathInhaleFrame;
        }
    }

    [Theory]
    [InlineData(1, 1, 0, true)]
    [InlineData(1, 1, 1, false)]
    [InlineData(1, 0, 0, false)]
    [InlineData(0, 1, 0, false)]
    public void AFloorBetweenAUnitAndTheLevelShownHidesItsBubbles(int depth, int viewLevel, int floor, bool hidden)
    {
        var overview = new BattleOverview("STR_MISSION", "STR_DEPLOYMENT", 4, 4, 3, 1, BattleFaction.Player, 0, 0, [Unit("SOLDIER")]) { MapBackgroundColor = Background, Depth = depth };
        BattleTileView above = Tile(new(1, 1, 1)) with { Parts = [new(BattleTilePart.Floor, "ROOM", floor)] };
        var map = new Map(new ScreenHarness().Context, Sprites.Value, new PlainBattleScripts(), new BattlePresentationModel(BattleViewer.LocalPlayer, overview, [new BattleLevelView(0, 4, 4, 3, [Tile(Center, 1), above], 0)], []), false, 320, 200);
        map.Init();
        map.Camera.CenterOnPosition(new(1, 1, viewLevel));
        map.Draw();
        map.Animate(false);
        Assert.Equal(hidden, map.Model.MotionOf(1).FloorAbove);
    }

    [Fact]
    public void AFrameWithAMovingUnitAllocatesNothing()
    {
        var map = Walking(1, 3, new(2, 0, 0));
        map.Model.Apply(new BattleUnitsChanged(BattleFaction.Player, [map.Model.Units[1] with { BreathChance = 60 }]));
        for (var step = 0; step < 64; step++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var step = 0; step < 64; step++) Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Frame()
        {
            map.Animate(true);
            map.Draw();
        }
    }
}
