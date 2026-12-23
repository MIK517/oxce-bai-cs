using static Oxce.CompatibilityTests.BattleTestTerrain;

namespace Oxce.CompatibilityTests;

/// <summary>The arena's terrain: the parts by their MAP IDs in TESTSET, and the file with their records.</summary>
internal static partial class BattleScenario
{
    // TESTSET's records after the three the battle generator uses.
    internal const int Floor = 3; // a solid walkable floor
    internal const int Wall = 4; // fills its tile for lines of fire (template 1 in every layer) and stops sight
    internal const int LowWall = 5; // fills the lower six layers (12 voxels), does not stop sight
    internal const int SlabNorth = 50; // fills the voxel rows 0 to 9 of its tile (template 5 in every layer), does not stop sight: blocks the centre and the left of a soldier facing east
    internal const int SlabSouth = 51; // fills the rows 6 to 15 (template 6): blocks the centre and the right of a soldier facing east
    internal const int Slope = 52; // a walkable floor with a terrain level of -16 that is no grav lift, as the ramps are
    internal const int Post = 6; // a thin slit along the middle of the tile (template 4 in every layer), does not stop sight

    private static byte[] Solid(byte template, int layers, bool stopsSight)
    {
        var values = Enumerable.Range(8, layers).Select(offset => (offset, template)).ToList();
        if (stopsSight) values.Add((31, (byte)1));
        return Record([.. values]);
    }

    internal const int GravLift = 7; // a grav lift floor
    internal const int UfoDoor = 8; // a UFO door filling its tile for lines of fire

    private static byte[] UfoDoorRecord() => Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (30, (byte)1)]);

    internal static void Terrain(Dictionary<string, byte[]> files) => files["TERRAIN/TESTSET.MCD"] = Mcd([Record((42, 2)), Record((42, 3)),
        Record((42, 4), (59, 2)), Record((39, 4), (40, 4), (41, 4)), Solid(1, 12, true), Solid(1, 6, false), Solid(4, 12, false), Record((34, 1), (39, 4)), UfoDoorRecord(), Record((35, 1), (46, 0)), Record((34, 1), (39, 4), (48, unchecked((byte)-24))),
        .. DoorRecords, .. FireRecords, .. MeleeRecords, Solid(5, 12, false), Solid(6, 12, false), Record((39, 4), (40, 4), (41, 4), (48, unchecked((byte)-16)))]);

    internal const int SwingDoor = 9; // a swinging door (its alternative is the first record)
    internal const int StairFloor = 10; // a floor with a terrain level of -24

    // The door tests' records (S6). A west wall door opens into an object of the north wall type, as vanilla doors do.
    internal const int SwingDoorCost = 11; // a swinging door that costs 5 to walk, fly and slide through, opening into OpenDoorPart
    internal const int OpenDoorPart = 12; // the open door: a north wall of 3 time units
    internal const int UfoDoorCost = 13; // a UFO door that stops sight and costs 6 to walk through, 8 to slide and 10 to fly
    internal const int SwingDoorFree = 14; // a swinging door that costs 0, opening into CostlyOpenDoor
    internal const int CostlyOpenDoor = 15; // a north wall of 8 time units
    internal const int SwingDoorSameWall = 16; // a swinging door whose alternative is of its own part (west wall)
    internal const int PlainWestWall = 17; // a west wall with no cost
    internal const int SwingDoorNowhere = 18; // a swinging door whose alternative lies past the data set's end
    internal const int RampLow = 19; // a floor with a terrain level of -8, the first step of a stair
    internal const int DeathTrapFloor = 21; // a walkable floor of special type 200 (a death trap)
    internal const int RampHigh = 20; // a floor with a terrain level of -16, the second step: a unit on it goes up a level

    // The fire tests' records (S9). Loft layer 0 (offset 8) is the voxel layer a unit's burning hit reaches.
    internal const int BurnFloor = 22; // a walkable floor with a loft: armor 100, flammable 10, fuel 3
    internal const int BrittleFloor = 23; // like it, armor 0 (a hit of 0 destroys it), flammable 20, fuel 2
    internal const int Crate = 24; // an object (solid) of armor 100, flammable 10, fuel 4 that burns down to Rubble
    internal const int Rubble = 25; // an object that does not burn or break (flammable and armor 255)
    internal const int Barrel = 26; // a solid object of armor 0, flammable 10, fuel 2, that explodes with strength 20
    internal const int Objective = 27; // a solid object of armor 0, flammable 10, fuel 2, special type 7
    internal const int Sturdy = 28; // a walkable floor with a loft, armor 255 and flammable 255: fire stays and destroys nothing
    internal const int Brick = 29; // a west wall that stops smoke and fire (block values 255), armor 255, flammable 255
    internal const int Chaff = 30; // a floor with a loft whose fuel is 255 (the fire timer wraps), flammable 0
    internal const int BaseModule = 32; // a solid object of armor 0 that is part of an X-COM base module
    internal const int PowderFloor = 33; // a floor with a loft: armor 0, flammable 10, fuel 2, explosive 20
    internal const int Fuse = 34; // an object of armor 0, flammable 10, fuel 2, whose dead form is PowderFloor (a floor part)
    internal const int Dud = 31; // a floor with a loft, armor 0, a dead form that lies past the data set (die 200)

    // The explosion tests' records (S5): west walls with a high explosive block of 40.
    internal const int BlastWall = 35; // a west wall of armor 255 that blocks 40 of a blast and breaks under nothing
    internal const int BlastDoor = 36; // a UFO door on a west wall of armor 255 that blocks 40 of a blast until it is open
    internal const int ThinWall = 37; // a west wall of armor 30 that blocks 40 of a blast and breaks under an explosive of 30
    internal const int DiagWall = 39; // an object of armor 255 on a diagonal big wall (2, north-east to south-west) that blocks 40 of a blast
    internal const int Powder = 38; // like the barrel (armor 0, flammable 10, fuel 2, explosive 20) but of explosive type 0: a high explosive one

    // The terrain melee tests' records (S6): every one fills its tile for lines of fire (template 1 in every layer).
    internal const int SolidWall = 40; // walking, sliding and flying through it cost 255
    internal const int DoorWall = 41; // a door that costs nothing to walk through
    internal const int BigNorth = 42; // an object on a big wall of the north kind
    internal const int BigEast = 43;
    internal const int BigSouth = 44;
    internal const int BigWest = 45;
    internal const int BigWestNorth = 46;
    internal const int BigNesw = 47; // an object on a diagonal big wall, north-east to south-west
    internal const int BigNwse = 48; // north-west to south-east
    internal const int BigEastSouth = 49;

    private static byte[] Filled(params (int Offset, byte Value)[] more) => Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), .. more]);

    private static readonly byte[][] MeleeRecords =
    [
        Filled((39, 255), (40, 255), (41, 255)),
        Filled((35, 1)),
        Filled((33, 5)),
        Filled((33, 6)),
        Filled((33, 7)),
        Filled((33, 4)),
        Filled((33, 9)),
        Filled((33, 2)),
        Filled((33, 3)),
        Filled((33, 8)),
    ];

    private static readonly byte[][] FireRecords =
    [
        Record((8, 1), (39, 4), (40, 4), (41, 4), (42, 100), (45, 10), (57, 3)),
        Record((8, 1), (39, 4), (40, 4), (41, 4), (42, 0), (45, 20), (57, 2)),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (39, (byte)4), (42, (byte)100), (44, (byte)25), (45, (byte)10), (53, (byte)3), (57, (byte)4)]),
        Record((53, 3), (42, 255), (45, 255)),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (39, (byte)4), (42, (byte)0), (45, (byte)10), (53, (byte)3), (54, (byte)1), (55, (byte)20), (57, (byte)2)]),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (39, (byte)4), (42, (byte)0), (45, (byte)10), (53, (byte)3), (57, (byte)2), (59, (byte)7)]),
        Record((8, 1), (39, 4), (40, 4), (41, 4), (42, 255), (45, 255)),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (39, (byte)4), (42, (byte)255), (43, (byte)255), (45, (byte)255), (53, (byte)1), (37, (byte)1)]),
        Record((8, 1), (39, 4), (40, 4), (41, 4), (42, 100), (45, 0), (57, 255)),
        Record((8, 1), (39, 4), (40, 4), (41, 4), (42, 0), (44, 200), (45, 255)),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (39, (byte)4), (42, (byte)0), (45, (byte)255), (53, (byte)3), (60, (byte)1)]),
        Record((8, 1), (39, 4), (40, 4), (41, 4), (42, 0), (45, 10), (54, 1), (55, 20), (57, 2)),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (39, (byte)4), (42, (byte)0), (44, (byte)33), (45, (byte)10), (53, (byte)3), (57, (byte)2)]),
        Record((42, 255), (43, 40), (53, 1)),
        Record((30, 1), (42, 255), (43, 40), (53, 1)),
        Record((42, 30), (43, 40), (45, 255), (53, 1)),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (39, (byte)4), (42, (byte)0), (45, (byte)10), (53, (byte)3), (54, (byte)0), (55, (byte)20), (57, (byte)2)]),
        Record((33, 2), (42, 255), (43, 40), (53, 3)),
    ];

    private static readonly byte[][] DoorRecords =
    [
        Record((35, 1), (39, 5), (40, 5), (41, 5), (46, 12), (53, 1)),
        Record((39, 3), (40, 3), (41, 3), (53, 2)),
        Record([.. Enumerable.Range(8, 12).Select(offset => (offset, (byte)1)), (30, (byte)1), (31, (byte)1), (39, (byte)6), (40, (byte)8), (41, (byte)10), (53, (byte)1)]),
        Record((35, 1), (46, 15), (53, 1)),
        Record((39, 8), (40, 8), (41, 8), (53, 2)),
        Record((35, 1), (39, 4), (46, 17), (53, 1)),
        Record((53, 1)),
        Record((35, 1), (46, 200), (53, 1)),
        Record((34, 1), (39, 4), (48, unchecked((byte)-8))),
        Record((34, 1), (39, 4), (48, unchecked((byte)-16))),
        Record((39, 4), (40, 4), (41, 4), (59, 200)),
    ];
}
