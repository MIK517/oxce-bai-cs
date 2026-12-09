# ADR 0047: The realistic accuracy's undefined behaviour

Status: accepted for Phase 7 branch 8 (created by S19b3, 2026-12-09).

## Context

Three places of the realistic accuracy (`battleRealisticAccuracy`) have behaviour the C++ standard leaves undefined. The port chooses a
deterministic behaviour for each (AGENTS.md: "where its behavior is a bug (a crash or undefined behavior), choose a deterministic behavior and
record it in an ADR").

## A shooter straight above or below its target (`TileEngine::checkVoxelExposure`, `TileEngine.cpp:2174-2176`)

With the realistic origin a size-1 shooter's origin is the middle of its tile, which has the same x and y as the centre of a size-1 target on
the tile straight below it. The horizontal distance is 0, `testRadius / sqrt(0)` is infinite and `0 * inf` is NaN. The reference converts it with
`(int)floor(NaN)`, which is undefined; the pinned MSVC x64 build gives `INT_MIN` (the `cvttsd2si` "integer indefinite" value). .NET's conversion
of a NaN is 0, which the port would not tell from a real offset of 0.

Decision: `BattleSight.FloorToInt` returns `int.MinValue` for a NaN or a value outside the range of an int, as the pinned build does. The sums with
it use the unchecked wrapping of both languages' two's complement (`-INT_MIN` is `INT_MIN`). The scan voxel is a `Position`, whose members are
`Sint16` (`Position.h:37`): `targetVoxel.x + INT_MIN` keeps only its low 16 bits, which are the target's own, so every slice of the cylinder scans
the centre column, not a voxel outside the map. `BattleSight.Wrap16` is that store, used for every scan voxel (the slices and the near and far
points) and for the deviated voxel of `calculateMissingTrajectoryRA`.

## The coverEfficiency index (`Map.cpp:1647`)

`Options::battleRealisticCoverEfficiency` indexes the array of five efficiencies. The reference does not range-check an `options.cfg` value, so
another value reads out of bounds. The port clamps it to 0 to 4 (`BattleState.RealisticCursor`).

## A simple mode scan of a unit of radius 0 (`TileEngine.cpp:2220`)

The simple mode (the units under AI control) selects the voxels whose `(height + j) % divider` is 0, the divider being the unit's radius (4 for a
size-2 unit). A unit of a loftemps with radius 0 divides by zero: undefined in the reference, an exception in .NET. The port treats a divider
of 0 as 1 (every voxel), so the scan counts the whole cylinder (a radius of 0 has one column).

## A negative deviation of the missing trajectory (`RNG::generate`, `RNG.cpp:90-93`, used by `Projectile::calculateMissingTrajectoryRA`)

A shooter whose firing skill makes the deviation negative (two-handed and kneeling with a firing of 120 or more under the defaults, or a mod's
negative slot values) calls `generate(-h, h)` with `h < 0`. The reference computes `next() % (max - min + 1) + min` with a negative `int` range,
which is converted to an unsigned 64 bit number that is huge, so the draw is a value of the whole 32 bit range, added to a `Sint16` coordinate that
wraps: the deviated point is a random voxel of the 16 bit range, nearly always off the map (the try is wasted), and the deviation grows by one a
round until it is not negative. The standard defines it, so the port reproduces it: `BattleProjectile.Generate` draws from the whole range of an
int for a minimum above the maximum, and the sum is stored by `BattleSight.Wrap16`. (The generator's stream is not the reference's; the
distribution is.)

## The shot dispersion option (`Projectile.cpp:184`)

`Options::battleRealisticShotDispersion` indexes an array of two slots without a range check, as the cover efficiency does. The port reads the
realistic slot for 0 and the normal slot for any other value.
