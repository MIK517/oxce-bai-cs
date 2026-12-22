# Battle map status

Phase 8 branch 3 (`claude/battle-map`), from `main` after PR #88 (menus, saves and options, `9a4ee03c`). Plan: [Phase 8
branch 3](phase-8-plan.md#branch-3--the-battle-map). Decisions: [ADR 0055](decisions/0055-battle-map.md) (this branch's
own), [ADR 0050](decisions/0050-battle-presentation.md), [ADR 0038](decisions/0038-battle-aggregate.md), [ADR
0049](decisions/0049-presentation-layer.md), [ADR 0051](decisions/0051-input-actions-and-display.md), [ADR
0053](decisions/0053-client-session-port.md); [ADR 0037](decisions/0037-host-authoritative-session.md) for the session
rules.

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-22): the slices, ADR 0055, this record |
| S1 shared battle builders, the change counter, script tags given to the host (TD3, BA6, BA8) | Done, audited (2026-12-22) |
| S2 the map and sight component (BA1) | Done, audited (2026-12-22) |
| S3 the map's events | Not started |
| S4 the items' events, event delivery (UI8) | Not started |
| S4b the units' events | Not started |
| S5 shot and throw payloads | Not started |
| S6 the other payloads | Not started |
| S7 the battlescape's resources | Not started |
| S8 the presentation views and the client model | Not started |
| S9 the battle on the application's stack | Not started |
| S10 `Camera` and the map widget's frame | Not started |
| S11 the terrain drawn | Not started |
| S12 the presentation scripts' runner | Not started |
| S13 `UnitSprite`, first part, and `ItemSprite` | Not started |
| S14 `UnitSprite`, the other routines, and units on the map | Not started |
| S15 the cursor and the previews | Not started |
| S16 `BattlescapeState`'s panel | Not started |
| S17 `BattlescapeState` takes the game over | Not started |
| S18 the unit buttons, night vision and the remaining keys | Not started |
| S19 the sequencer and the units' steps | Not started |
| S20 projectiles | Not started |
| S21 explosions and attacks | Not started |
| S22 the other side's turn | Not started |
| S23 the end of the old client, options, cost, acceptance | Not started |
| S24 branch audit | Not started |

## S0 — Planning (2026-12-22)

The scope of each slice is in the [plan](phase-8-plan.md#branch-3--the-battle-map), the decisions in [ADR
0055](decisions/0055-battle-map.md).

**Sizes.** Estimates in changed lines of source and tests together, from the reference's line counts (`Map.cpp` 2,909,
`BattlescapeState.cpp` 4,619, `UnitSprite.cpp` 1,489, `Camera.cpp` 641, the nine animation states 3,541) and the size of
the earlier branches' slices:

| Slice | Estimate | Slice | Estimate | Slice | Estimate |
|---|---|---|---|---|---|
| S1 | 1,300, mostly moves | S9 | 1,100 | S17 | 1,400 |
| S2 | 1,300, mostly moves | S10 | 1,200 | S18 | 1,100 |
| S3 | 1,250 | S11 | 1,250 | S19 | 1,200 |
| S4, S4b | 1,100 each | S12 | 1,300 | S20 | 1,200 |
| S5 | 1,300 | S13 | 1,200 | S21 | 1,200 |
| S6 | 1,150 | S14 | 1,250 | S22 | 1,000 |
| S7 | 1,250 | S15 | 1,250 | S23 | 1,000 written, more deleted |
| S8 | 1,300 | S16 | 1,300 | S24 | by its findings |

**Order.** S1 comes first because every later slice's tests use the builders. S2 comes before S3 so that the map events
are raised in one place. S3 to S6 are headless and give S8 what its model applies; S4b is a slice of its own because the
units' values change at many sites. S9 comes before the drawing so that the map is drawn at the battlescape's scale from
the start. S11 needs S7, S8 and S10; S13 and S14 need S12, as almost every unit of the large mods is drawn through a
script. S17 needs S15 and S16. S19 to S21 need S5, S6 and S17.

**Found in the code while planning**, for the slices named:

- Nothing is raised at `BattleDoors`' `SetPart` and `SetDoorFrame`, `BattleFire`'s smoke, fire and `DestroyPart`, or
  `BattleExplosions`' part changes (S3). `BattleMap` and `BattleSight` are already classes of their own; the lighting,
  the field of view, the doors and the fire are still parts of `BattleState` (S2).
- `BattleSessionFeed.OnEvents` drops every batch that has a command, and a battle command clears the stamps of the
  events before it (`BattleEvents`), so an event filtered later loses its audience (S4).
- `RuntimeSurfaces.BattlescapeSurfaces` refuses `TAC01.SCR`, `DETBORD.PCK`, `DETBORD2.PCK`, `ICONS.PCK`, `MEDIBORD.PCK`,
  `SCANBORD.PCK` and `UNIBORD.PCK`; the surface sets other than the globe's are refused too. The codecs exist (S7).
- The item and armor rules parse the sprite, sound and animation keys, but the runtime projection leaves most of them
  out (S5, S6). `BattleMapData` has a part's sprites, offsets, terrain level and footstep sound already.
- The presentation scripts of the private corpus (40k, the Final Mod Pack, Rosigma) read, beside plain getters, an
  item's owner and ammunition, a tile's unit, `geoscape.isResearched` and the Alt key. `vaporParticleAmmo` has 71
  programs in Rosigma; no program of the corpus is a `vaporParticleWeapon` (S12).
- The script bindings run over the live `BattleState` only (`BattleScriptHost`), so the runner over views is new (S12).
- `BattleState.FactionsKnowing` stamps a fire for the side on turn whether it knows the tile or not, and `LevelView`
  does not (S3). `Sees`, which the views use, leaves out a unit in an `alwaysVisible` armor, and the events' stamps
  count it (S8).
- `ReviveUnconsciousUnits` raises nothing; only a medikit's use tells that the target woke (S4b).
- `BattleObstacle` is collected by `BattleSight` when the caller gives a list, and no caller outside the tests does
  (S5). A scanner does not record the turn it showed a unit (S15). The 1.0 data check of `CHRYS.PCK` is not ported (S7).
- `BattleUnitInfo` has `WoundedUnitIds` and `BurningUnitIds`, not the units passing out (S18). `CustomMarker` is saved
  and has no command; the personal light has its rule and no command (S18).
- `LayerScreenClient.CreateContext` fixes the base resolution at 320x200 (S9).
- The campaign's `toggleNightVision` and `toggleBrightness` (option type 2) are kept as unknown keys; the battle's (type
  1) are typed and saved (`BattleSnapshot`). Neither has a write from a client (S18).
- Twelve test files, 7,333 lines, name `BattlescapeClient`; S17 leaves them on the old client and S23 moves what they
  test.

**Not settled here**, for the slices to decide from measurement: how many events a turn of a large battle gets from
S3 to S4b, and whether they need joining; whether the map must be drawn in parts to stay in the frame budget on Rosigma
(S11 measures it, S23 brings it into budget).

## S1 — Ground work (2026-12-22)

**TD3.** `BattleScenario` (`tests/Oxce.CompatibilityTests`, three files: the battles, the terrain, the rules) holds what
other classes took from four test classes: `Arena`, `Flat`, `SightRules` and the TESTSET parts (`BattleSightTests`),
`Duel`, `Shot`, `Hurt` and `Plain` (`BattleDamageTests`), `Rules`, `TerrainFiles`, `Requested`, `Started` and `Battle`
(`BattleStartTests`), `Open`, `Place`, `Set` and `East` (`BattleMovementGroundworkTests`). They were moved as they were, so
no test's setup changed; their users' `using static` lines and qualified names follow. The builders that a few files take
from other test classes (`BattleAbortTests`, `BattleNextStageTests`, `BattleSkillTests` and so on) stay there.

**BA6.** `BattleState.Changes` reads a `BattleChangeCounter` that the battle hands to its map, units and items. It moves
with each `MarkChanged` and with each setter that replaces a value by another one: the saved and shown values of units
and items, the map's parts, doors, smoke, fire, explosives, units and discovery, and the battle's own selection, side,
turn, reserves and tallies; what each side last saw of a unit (`BattleCountedValues`) and its melee attackers count too.
Left out: what no save and no client sees (a search's results, the sight's visibility counts and lists), the state of a
unit's AI module (saved, but written only by the AI's thinking and by a hit, whose attack marks), values only the creation or a
load sets, and the contents of lists and script values, whose writers mark the battle.
- The runtime's guard now faults a battle whose rule changed a value without marking it and then refused.
- `BattleSkills` sees a script's write also when the command had marked the battle before the script ran; `Revision`
  does not move a second time then.
- A throw sent with a skill arms the grenade and puts the fuse back when it is refused. That is no change:
  `BattleItem.SetTrialFuse` does not count.
- A turn that cannot be paid sets the unit's status and puts it back before its command is refused (found by
  `PrivateBattleOutcomeAcceptanceTests`): going between standing, walking, flying, turning and aiming does not count.

**BA8.** `ScriptTagTable` is public and made by `GameContent` with the loaded content. `GameSession.CreateCampaign` and
`Read` give it to the campaign (`CampaignFactory.Create`, `CampaignState.Restore`, `OxceSaveLoadOptions.ScriptTags`);
`CampaignState.ScriptTags` is what the battle's hooks and the detection scripts use, and what a shadow, a trial copy and
the staged ticks' comparison take. A campaign given none makes its own when a script first needs it, and a table of other
content is refused. `Shared` and `For` are gone. The price and country scripts, which read the rules' initial values from
a copy of their own (`CampaignPriceTags`), read the table now, so a battle script's write to a `RuleMod` or `RuleSkill`
tag reaches them as it does in the reference.

**Audit (2026-12-22).** No High, two Medium, three Low findings, all closed: the saved values that did not count (what
each side last saw of a unit, the notification shown, the melee attackers, the cheating AI) count now, a test shows
that the detection scripts read a written tag, and a test covers the skill click whose turn cannot be paid.

## S2 — The map and sight component (2026-12-22)

`BattleField` (`BattleState.Field`) owns the battle's map and most of `TileEngine` and `Tile` that knows no command (what is left
out is below). The ADR calls it runtime-owned with the units' places as its input; it is made and owned by the battle, not
by `BattleRuntime`, so that a trial copy or a shadow has its own, and its input is wider:

- `BattleField.cs`: the units' places (`Occupy`, `Leave`, `UnitOnTile`, `UpdateTileFloorState`) and `ReplaceMap`, which keeps
  the battle's change counter.
- `BattleField.Doors.cs`: what a part answers a unit (`AskDoor`), `OpenDoor`, `OpenAdjacentDoors`, `CloseUfoDoors`.
- `BattleField.Lighting.cs`: the light passes, `PersonalLighting`, `TileShade`.
- `BattleField.FieldOfView.cs`: `RecalculateFov`, `OverlappingUnit`, `AddToVisibleTiles`, the line of fire templates and the
  AI's tile sight with its cache, `ClearVisibleTiles`. `Sight()` makes the `BattleSight` of one operation, which now works on the field.
- `BattleField.Tiles.cs`: `Tile`'s changes (`Ignite`, `SetFire`, `SetSmoke`, `AddSmoke`, `DestroyPart`, `DamagePart` and so on).

**Input and output.** The field knows no `BattleState`. It reads `IBattleFieldInput` (the units and where they stand, the
items' light and weight, the side, turn, shade and options, whether the units are on their tiles yet, the visibility
script) and answers through `IBattleFieldOutput` (a unit
spotted by a side, a unit that saw new ones, an event, the change mark). Beside that it writes the units' sight lists,
spotting fields and floor state, as `TileEngine` does. `BattleState` implements both (`BattleStateField.cs`);
`BattleFieldTests` runs the field without a battle.

**What stayed in the battle.** Rules of a unit or an item: a door's cost and reserve (`UnitOpensDoor`), the glow of an item
and where the personal light's toggle is kept (`BattleLighting.cs`), the hits, the smoke's damage (`BattleFire.cs`), a
unit's flying or walking after a step (`SetTile`). Rules of the map that also reach units and items, or run as part of a
command: the spread of fire and `Tile::isVoid` (`TileIsVoid`, `BattleFire.cs`), the gravity (`BattleGravity.cs`), the blasts
(`BattleExplosions.cs`). They change parts, fire and smoke through the field.

**One writer.** `NamespaceLayeringTests.OnlyTheMapComponentWritesTheMapsTiles` reads the compiled code: only the field, its
sight, the map generator and `BattleState.RestoreMap` call the map's setters for parts, door frames, smoke, fire, unit places,
discovery, explored turns, light and visibility (how many of the player's units see a tile). `BattleField.ClearVisibleTiles`
is therefore the one way a unit's seen tiles are forgotten; beside the sight passes a death (`BattleCasualties`) and the
next stage (`BattleNextStageUnits`) call it. Not watched, as no client sees them, and written by the battle directly: a
tile's virtual explosive, its overlaps and the AI's danger flag (`BattleExplosions`, `BattleFire`, `BattleTurns`, the AI).

No rule changed. Two differences that no battle shows: a new stage's map starts with an empty tile sight cache, as the
reference's new `TileEngine` does (the stage runs on a copy of the battle whose cache is empty already), and `Occupy` skips
tiles outside the map in the first turn and the next stage too, where a validated battle has no unit.

**Audit (2026-12-22).** One High, two Medium, five Low findings, all closed: in a run of UFO doors a neighbour that is a
swinging door too swings again, uncounted, as `Tile::openDoor` does (no known content has such a part); a test for a burning
body in either hand; the visibility and light setters watched by the layering test, with `ClearVisibleTiles` moved to the
field; tests for the map's edge and for a new map's squishyness; this section's lists.

## Left to build on

From branch 1 (its [status record](presentation-foundation-status.md#next) has the details) and branch 2 ([its
own](menus-saves-options-status.md#left-to-build-on)):

- **S1:** `BattleScenario` for a battle test's setup; `BattleState.Changes` to ask whether anything was written between two
  points (S4b's values' event can start from the same setters);
  `CampaignState.ScriptTags` for the tag values in the views (S8, S12).
- **S2:** `BattleField` for every change of a tile and of what a side sees (S3), `IBattleFieldOutput.Raise` for its events;
  `BattleFieldTests`' `World` for a field without a battle.
- **Host and stack (S9, S17):** `ScreenApp`, `ScreenCompositor`, `LegacyLoopState`, `Display.UpdateBattlescapeScale`,
  `GameApplication` (`ShowCampaign`, `OpenMenu`), `GameSession`, `CampaignComposition` (`AttachLocal`, `UseOptions`).
- **Until S9 replaces it:** `LayerScreenClient`, `LegacyClientState`.
- **The battle's client (S9, S15 to S22):** `BattleUiContext` (`Layer`, `HiddenMovementBackground`, `MessageY`,
  `HideUnseenPanics`, `Menu`, `Feed`), `BattleViewModel` (commands, selection, aim, path, the end turn's run),
  `BattleTurnPlan`, `BattleReplay`, `BattleTurnNotice`, `BattleOverview.Depth` and `MapBackgroundColor`.
- **Events and queries (S3 to S8):** `BattleEventAudience`, `BattleEvents`, `BattleEventFilterTests`,
  `IBattleViewQuery`, `BattleAimQueries`.
- **Widgets and input (S10, S16 to S18):** `BattlescapeButton` (`InitSurfaces`), `Bar`, `NumberText`,
  `ToggleTextButton`, `ProgressBar`, `UiOptions`' wheel and drag-scroll options, `KeyBindings`, `ScreenContext`
  (`HeldButtons`, `Modifiers`, `WarpMouse`, `CursorPosition`, `InitCursor`), `ScreenState.SetPaletteByDepth`.
- **Resources (S7):** `RuntimeSurfaceCatalog`, `RuntimeSurfaces.LoadGlobeSet` as the model of a surface set,
  `PckSpriteSetCodec`, `McdTerrainCodec`, `SpkImageCodec`, `BdyImageCodec`, `IndexedSurface.BlitShaded`.
- **Options (S10, S15 to S23):** `UserOptions`, `UserOptionCatalog`, `BattleOptions.For`; a client reads the options it
  was given by `CampaignComposition.UseOptions`, which follow the options screen.
- **Tests:** `ScreenHarness`, the `screen-harness` fixture's `battlescape` category, the ported table of
  `tools/generate-screen-inventory.py`; `GameCommand.Run`'s smoke states.

## Next

**S3 — the map's events**, about 1,250 lines. Its scope is in the [plan](phase-8-plan.md#branch-3--the-battle-map), the
events and their audiences in [ADR 0055](decisions/0055-battle-map.md) ("The event list").

- Raise them in `BattleField` through `IBattleFieldOutput.Raise`: a part changed (`DestroyPart`), a door opened or closed
  (`OpenDoor`, `CloseUfoDoors`), smoke and fire (`Ignite`, `SetFire`, `SetSmoke`, `SetAlight`, `AddSmoke`, `AverageSmoke`).
  `SetFire` and `SetSmoke` are often called together, or several times for one tile in a turn's spread: decide what
  joins into one event.
- What a side sees changed comes from the passes of `BattleField` and `BattleSight`: `CalculateLighting`, `CalculateFov`
  (both forms), `RecalculateFov`, `AddToVisibleTiles`, `SetDiscovered`, `ClearVisibleTiles` (a death calls it too), and
  `IBattleFieldOutput.SetSpotted` for the units. Only for the sides that a player controls; collected from the tiles a
  pass touched.
- `TileIgnited` takes the audience of a discovered floor: `BattleState.FactionsKnowing` loses its exception for the
  side on turn.
- A script's `makeDiscovered` (`BattleField.MakeDiscovered`) also changes what the player's side sees.
- Nothing may be raised for the generation, a load or a trial copy that a client could read.
- The reference battle oracle (one deployment or two) and `BattleEventFilterTests`; the cost of a turn before and after.

Then S4, the items' events.

Low findings of branch 2, cheap for whoever touches the code: its [Next](menus-saves-options-status.md#next) lists
them (S10 A6 with S9 or S23, which touch the smoke runs).

Open for the maintainer: ADR 0055 keeps a walk that cannot be stopped half-way (ADR 0037), where the reference's right
click stops the unit at the next tile and saves its time units.

Uses from "Left to build on": S2's entry, "Events and queries".
