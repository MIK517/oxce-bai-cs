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
| S1 shared battle builders, the change counter, script tags given to the host (TD3, BA6, BA8) | Not started |
| S2 the map and sight component (BA1) | Not started |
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
- `BattleRuntime`'s "refused after it changed the battle" guard and `BattleSkills` read `Revision`, which only a marked
  change moves (S1).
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

## Left to build on

From branch 1 (its [status record](presentation-foundation-status.md#next) has the details) and branch 2 ([its
own](menus-saves-options-status.md#left-to-build-on)):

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

**S1 — the ground work**, about 1,300 lines, mostly moves. Its scope is in the
[plan](phase-8-plan.md#branch-3--the-battle-map). Three parts, in this order:

1. TD3: `BattleScenario` in `tests/Oxce.CompatibilityTests` with the arena and flat map of `BattleSightTests`, the
   builders other files take from `BattleDamageTests` and `BattleStartTests`, and those of
   `BattleMovementGroundworkTests` that they call (`Open`, `Place`); the `using static` lines of the 88 files that name
   these four classes moved to it. Not in `tests/Shared`: `Oxce.UnitTests` compiles that folder too and has none of the
   helpers. `BattleTestSupport` and `BattleTestTerrain` stay as they are. No test's setup changes. The other classes
   that files take by `using static` stay, unless the move is trivial.
2. BA6: a counter that only goes up, moved by `MarkChanged` and by the setters whose change can go unmarked today, read
   by `BattleRuntime`'s "refused after it changed" guard and `BattleSkills`' write check. `Revision` keeps its meaning
   for clients (one step for a committed change).
3. BA8: `ScriptTagTable` made by the application with the loaded content (`GameContent`) and given to each campaign it
   creates or loads (`CampaignFactory.Create`, `CampaignState.Restore`, `OxceSaveLoadOptions`; a shadow takes its
   campaign's), which passes it to `BattleScriptRunner`, `CampaignWorldDetectionBindings` and
   `CampaignWorldDetectionTags`; `ScriptTagTable.Shared` and `For` removed. A write still survives a load and a new
   campaign (ADR 0045, ADR 0055), so
   `BattleScriptGameWriteBindingTests.TheGameTheBattleTheCountryAndTheRulesTagsAreWrittenWhereTheyLive` keeps its
   assertions with the first campaign's table given to the restored one. New tests: two hosts with a table each over one
   content share no write; a load and a new campaign through `GameSession` keep one, and a restart does not.

If the three do not fit in one part, BA6 and BA8 go to a second one.

Then S2, the map and sight component.

Low findings of branch 2, cheap for whoever touches the code: its [Next](menus-saves-options-status.md#next) lists
them (S10 A6 with S9 or S23, which touch the smoke runs).

Open for the maintainer: ADR 0055 keeps a walk that cannot be stopped half-way (ADR 0037), where the reference's right
click stops the unit at the next tile and saves its time units.

Uses from "Left to build on": none for S1.
