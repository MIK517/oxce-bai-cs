# ADR 0047: The realistic accuracy's undefined behaviour

Status: accepted for Phase 7 branch 8 (created by S19b3, 2026-12-09).

## Context

Three places of the realistic accuracy (`battleRealisticAccuracy`) have behaviour the C++ standard leaves undefined. The port chooses a
deterministic behaviour for each (AGENTS.md: "where its behavior is a bug (a crash or undefined behavior), choose a deterministic behavior and
record it in an ADR").

## A shooter straight above or below its target (`TileEngine::checkVoxelExposure`, `TileEngine.cpp:2174-2176`)

With the realistic origin a size-1 shooter's origin is the middle of its tile, which has the same x and y as the centre of a size-1 target on
the tile straight below it. The horizontal distance is 0, `testRadius / sqrt(0)` is infinite and `0 * inf` is NaN. The reference converts it with
`(int)floor(NaN)`, which is undefined; the pinned MSVC x64 build gives `INT_MIN` (the `cvttsd2si` "integer indefinite" value), so every side
slice of the cylinder is aimed at a voxel far outside the map and counts as cover, and only the centre column is exposed. .NET's conversion of a
NaN is 0, which would scan the centre column on every slice and report full exposure.

Decision: `BattleSight.FloorToInt` returns `int.MinValue` for a NaN or a value outside the range of an int, as the pinned build does. The sums with
it use the unchecked wrapping of both languages' two's complement (`-INT_MIN` is `INT_MIN`).

## The coverEfficiency index (`Map.cpp:1647`)

`Options::battleRealisticCoverEfficiency` indexes the array of five efficiencies. The reference does not range-check an `options.cfg` value, so
another value reads out of bounds. The port clamps it to 0 to 4 (`BattleState.RealisticCursor`).

## A simple mode scan of a unit of radius 0 (`TileEngine.cpp:2220`)

The simple mode (the units under AI control) selects the voxels whose `(height + j) % divider` is 0, the divider being the unit's radius (4 for a
size-2 unit). A unit of a loftemps with radius 0 divides by zero: undefined in the reference, an exception in .NET. The port treats a divider
of 0 as 1 (every voxel), so the scan counts the whole cylinder (a radius of 0 has one column).
