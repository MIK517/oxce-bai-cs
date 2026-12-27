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
| S3 the map's events | Done, audited (2026-12-22) |
| S3b the turn after a mind control | Done, audited (2026-12-22) |
| S4 the items' events, event delivery (UI8) | Done, audited (2026-12-22) |
| S4b the units' events | Done, audited (2026-12-22) |
| S5 shot and throw payloads | Done, audited (2026-12-22) |
| S6 the other payloads | Done, audited (2026-12-22): 0 High, 1 Medium, 6 Low, all closed |
| S7 the battlescape's resources | Done, audited (2026-12-23) |
| S8 the presentation views and the client model | Done, audited (2026-12-23): 4 High, 1 Medium, 2 Low, all closed |
| S9 the battle on the application's stack | Done, audited (2026-12-23): 0 High, 7 Medium, 5 Low, all closed |
| S10 `Camera` and the map widget's frame | Done, audited (2026-12-23): 0 High, 2 Medium, 5 Low, all closed |
| S11 the terrain drawn | Done, audited (2026-12-23): 1 High, 1 Medium, 3 Low, all closed |
| S12 the presentation scripts' runner | Done, audited (2026-12-23): 1 High, 6 Medium, 5 Low, all closed; with the black shapes' event |
| S13 `UnitSprite`, first part, `ItemSprite`, and standing units on the map | Done, audited (2026-12-23): 1 High, 4 Medium, 6 Low, all closed |
| S14 `UnitSprite`, the other routines, moving units, the marks and the breath | Done, audited (2026-12-24): 1 High, 1 Medium, 4 Low, all closed |
| S15 the cursor and the previews | Done, audited (2026-12-24): 0 High, 9 Medium, 2 Low, all closed |
| S16 `BattlescapeState`'s panel | Done, audited (2026-12-24): 0 High, 5 Medium, 2 Low, all closed |
| S17 `BattlescapeState` takes the game over | Done, audited (2026-12-24): 5 High, 2 Medium, 4 Low, all closed; the battle is played on it; the rest of its keys is S17b |
| S17b The rest of `BattlescapeState`'s play | Done, audited twice (2026-12-24): 3 High, 6 Medium, 4 Low, and of the fixes 1 High, 1 Medium, 5 Low, all closed |
| S18 the unit buttons, night vision and the remaining keys | Done, audited (2026-12-24): 2 High, 3 Medium, 5 Low, all closed |
| S18b the walk step by step, for a cancelled walk | Done, audited (2026-12-25): 1 High, 1 Medium, both closed |
| S19 the sequencer and the units' steps | Done, audited (2026-12-25): 1 High, 5 Medium, 3 Low, all closed; the review of the fixes: 1 High, 4 Medium, 1 Low, closed with S20 |
| S20 projectiles | Done, audited (2026-12-25): 1 High, 7 Medium, 4 Low, all closed |
| S21 explosions, attacks and deaths | Done, audited (2026-12-25): 3 High, 4 Medium, 6 Low, all closed but one Low (L1, in S21) |
| S21b the sounds that no event has yet | Done, audited (2026-12-25), with S22 |
| S22 the other side's turn | Done, audited (2026-12-25): 2 High, 3 Medium, 5 Low, all closed but one Low (L3: an unseen step or turn takes no time, ADR 0055) |
| S23 the end of the old client, options, cost, acceptance | Done, audited (2026-12-25): 0 High, 2 Medium, 5 Low, all closed |
| S24 branch audit | Done (2026-12-25): twelve parts, 14 High, 7 Medium, 21 Low, and 8 Low of the reviews of the fixes, all closed |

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
| S3b | 200, with S4 | S18b | 600 | | |

**Order.** S1 comes first because every later slice's tests use the builders. S2 comes before S3 so that the map events
are raised in one place. S3 to S6 are headless and give S8 what its model applies; S4b is a slice of its own because the
units' values change at many sites. S9 comes before the drawing so that the map is drawn at the battlescape's scale from
the start. S11 needs S7, S8 and S10; S13 and S14 need S12, as almost every unit of the large mods is drawn through a
script. S17 needs S15 and S16. S19 to S21 need S5, S6 and S17.

**Found in the code while planning**, for the slices named:

- Nothing is raised at `BattleDoors`' `SetPart` and `SetDoorFrame`, `BattleFire`'s smoke, fire and `DestroyPart`, or
  `BattleExplosions`' part changes (S3). `BattleMap` and `BattleSight` are already classes of their own; the lighting,
  the field of view, the doors and the fire are still parts of `BattleState` (S2).
- `RuntimeSurfaces.BattlescapeSurfaces` refuses `TAC01.SCR`, `DETBORD.PCK`, `DETBORD2.PCK`, `ICONS.PCK`, `MEDIBORD.PCK`,
  `SCANBORD.PCK` and `UNIBORD.PCK`; the surface sets other than the globe's are refused too. The codecs exist (S7).
- `BattleMapData` has a part's sprites, offsets, terrain level and footstep sound already.
- The presentation scripts of the private corpus (40k, the Final Mod Pack, Rosigma) read, beside plain getters, an
  item's owner and ammunition, a tile's unit, `geoscape.isResearched` and the Alt key. `vaporParticleAmmo` is written 71
  times in Rosigma, and 91 items have it through the entries they build on; no program of the corpus is a `vaporParticleWeapon` (S12).
- The script bindings run over the live `BattleState` only (`BattleScriptHost`), so the runner over views is new (S12).
- `BattleState.FactionsKnowing` stamps a fire for the side on turn whether it knows the tile or not, and `LevelView`
  does not (S3).
- A scanner does not record the turn it showed a unit (S15). The 1.0 data check of `CHRYS.PCK` is not ported (S7).
- The battle's layer screens have a context of their own, fixed at 320x200 (S9).
- Twelve test files, 7,333 lines, name `BattlescapeClient`; S17 leaves them on the old client and S23 moves what they
  test.

**Not settled here**, for the slices to decide from measurement: how many events a turn of a large battle gets from
S3 to S4b, and whether they need joining; whether the map must be drawn in parts to stay in the frame budget on Rosigma
(S11 measured it: it need not).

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
Left out: a search's results, the sight's visibility counts and lists (since S8 a client sees the lists as `Visible`, so the guard would miss a rule that changed only those and refused; there is none), the state of a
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
- `BattleField.Lighting.cs`: the light passes, `PersonalLighting`.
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

**What is kept from the terrain (pull request 89, 2026-12-24).** The brutal AI keeps two answers that depend on the terrain
alone: the directions blocked from a tile (`BattlePathfinder`, for each movement type) and the tiles of a peek's view
(`BattleField.PeekViews`, for each place, direction, distance and unit size). They are dropped when
`BattleMap.TerrainRevision` moves; units, fire and explored turns are asked each time. So:

- What changes a tile part, a door's frame or the light cache goes through `SetPart`, `SetDoorFrame`, `SetLightCache` or `Reset`, which
  move the revision. A new array that decides what blocks a step or a tile line needs a setter that does so too.
- A new thing that a kept answer depends on, such as another property of the unit, belongs in its key.
- The revision is beside the change counter, not instead of it: `SetPart` and `SetDoorFrame` count for the clients through
  `Set(ref ...)` as well.

`BattleSightTests` and `BattlePathfindingTests` (`AKeptPeek...`, `ALargeUnitPeeks...`, `AKeptPathfinder...`) compare kept answers with those of a
fresh battle or pathfinder. What it saves is in the [performance baselines](performance-baselines.md#the-brutal-ais-turns-with-kept-directions-and-views-2026-12-24).

## S3 — The map's events (2026-12-22)

Four events (`BattleEventContracts.cs`): `TilePartChanged` (the part as the view has it, or none), `TileDoorChanged` (opened or
closed, swinging or UFO), `TileSmokeChanged` (smoke and fire together) and `BattleSightChanged` (a side's changed tiles as
whole tile views, the units it now sees, the ids of those it no longer sees).

**Joined until the next event.** `BattleField.Watch.cs`: while a command runs, each write of a tile first notes what the
tile was. Before the battle's next event is raised, and at the command's end, `Settle` compares the noted tiles alone and
raises what differs: parts and smoke per tile, then each side's sight. So a tile that a rule writes several times (the smoke of a
new turn, a sight cleared and found again) is told once with its last value, a value written back is not told, and the
order among the other events is kept: what a step showed comes before the next step. A door is told at once, before its parts.
What a unit does (a turn, a kneel, a walk's door, a step, a mind control) comes before what it changed, whether a command, a walk, an attack
or the AI made it ([ADR 0055](decisions/0055-battle-map.md), "The order of an action and what it shows"); `BattleEvents.Insert` places the
events that are known only once the action is over.

**A change of side.** `BattleState.ChangeFaction` is the one way a unit changes sides during a battle: its tiles are noted for the side it
leaves and for the one it joins. A layering test keeps it so (a load and the debriefing, which nobody watches, write the side themselves).

**Who is watched.** The sides with a unit that a player controls, or that a player's unit comes from (mind control). Only a
client's command is watched (`BattleRuntime.Guard`): the generation, a load with its panics and its requested end of the turn, a trial copy
and the commands the campaign gives itself are not, and a refused command tells nothing.

**Audience.** A part and a door: who knows that part. Smoke, fire and `TileIgnited`: who knows the floor; the exception for the side
on turn is gone. "Knows" is one function for events and views (`BattleField.Knows`). A side's sight goes to that side alone.
A tile of which a side had nothing to show is in no view, so the side lacks its shade: it is told whole when something appears on
it. A script's `makeDiscovered` tells the tile too. A unit counts as seen by `IsVisibleToPlayer` for X-COM.

**Views.** `BattleTileView` has `Visible` and `LastExplored` now, which the events change. `Visible` is `isTileVisible` since S8: a
unit of the side sees the tile now (`BattleField.SeesTile`).

**Tests.** `BattleSideModel` is set from a side's view, applies the filtered events and must equal the next view: in
`BattleMapEventTests` after every command, in the acceptance turns after every end turn, and for both sides when a
second slot plays the aliens. It holds parts, smoke, fire, shade, sight and the units seen, since S4 the items, since S4b the units on tiles and their values.
The comparison of a live battle's events with a reloaded one's leaves `BattleSightChanged` out, as a load works out light and
sight anew.

**Cost.** An end turn of the five vanilla saves (Release, run with nothing else): 21.2 s watched and 19.8 s not for the four turns of
the largest (`vanilla-tftd/battlescape 2.sav`, 10,000 tiles, 45 units), 5.4 s and 5.4 s, 5.3 s and 5.1 s for the four turns of the two UFO saves,
no difference to see in the single turns. The number of events of an end turn, with the map's among them:

| Save | Events | Parts | Smoke and fire | Doors | Sight | Tiles told in them |
|---|---|---|---|---|---|---|
| `vanilla-ufo/battlescape 2.sav` | 610 to 951 | 0 to 108 | 451 to 707 | 0 to 3 | 19 to 27 | 486 to 3,546 |
| `vanilla-tftd/battlescape 2.sav` | 643 to 934 | 6 to 29 | 319 to 363 | 3 to 7 | 26 to 82 | 751 to 1,504 |
| `rosigma/battlescape 1.sav` (28,800 tiles) | 994 to 1,354 | 1 to 165 | 474 to 560 | 2 to 6 | 74 to 111 | 1,487 to 2,382 |

Most are the smoke of a new turn, one event per tile; they need no further joining.

**Left for S8, and closed by it.** A UFO door's frame, which only its event told, is in the tile's view (`BattleTilePartView`).

**Audit (2026-12-22).** No High, two Medium, six Low findings, all closed: tests with a real mind control of a second player's alien and the turn that
gives it back, which found that the side a unit returns to was not told what it sees through it (`ChangeFaction` now notes both sides); one order of
an action and what it shows; the revived aliens that join X-COM at the close noted too; a loaded battle's own commands not watched; the owners of a bare
tile's shade and of a door's frame; two tests renamed and one assertion on the unfiltered events.

## S3b — The turn after a mind control (2026-12-22)

`BattleState.IsHumanSide` counts the units that are on the side now, not those that began on it. While X-COM holds an alien, the aliens' turn is the AI's again and the run goes on to X-COM's next turn, as
`BattlescapeGame::think` (`BattlescapeGame.cpp:230-268`) has it: who holds a unit does not matter there. The alien comes back when that turn starts.

A second player whose only alien is held has nobody on its side: the AI plays that turn (with the aliens no slot took), and the player has the alien back for the next one. The reference has no such player.
ADR 0042 says now when a held unit comes back: at its holder's next turn (`SavedBattleGame.cpp:1617-1620`, `BattleUnit::prepareNewTurn`), a hostile one turned neutral at X-COM's (`:1591-1610`). The code did that already.

`WritingSlot`, the slot that writes the saved selection and the reserves, counts the units on the side now too: a unit held by another player no longer takes them from the player of the side it came from.

## S4 — The items' events and their delivery (2026-12-22)

**Two events** (`BattleEventContracts.cs`). `TileItemsChanged`: a tile's items now, in the tile's order, whatever placed or took one (a drop, a throw, a pick-up, a corpse, a spawned or destroyed item, the body of a
unit that wakes up); for who knows the floor. `BattleItemsChanged`: for each watched side, the items it is shown whose values changed (ammunition, fuse, medikit charges, what is loaded, who carries it) or that it is
shown from now on, and those no longer shown. One event with the tile's whole list, not one for each item, because the order counts (the top item is drawn, a corpse swaps places with the first).

**What a side is shown** (`BattleState.ShownItems`, the new query `QueryItems`): the items on floors it knows, with their fuse and ammunition (more than the reference's screens show there, which is whether it is primed and enabled; since S8 only those two are told, `ShownItem.OnFloor`); those its own units carry, the built-in
weapons too; the ammunition loaded in either. Another side's hands stay hidden, as in the other events.

**Joined like the map's** (`BattleStateItemEvents.cs`). Every write of an item moves `BattleChangeCounter.ItemWrites`. Before the battle's next event and at the command's end the items are compared with what was told
last, only when that counter moved or a side was just told a tile with items. The order is: parts and smoke, the tiles' items, then for each side its sight and its items' values. An item that falls is told where it ends, a
value put back is not told. The first item on a known tile with nothing else on it tells the tile whole. Only a client's command is watched, as for the map.

**After the act.** A shot, a throw, a melee attack, a medikit's use (the AI's too), a priming and a skill's choice come before the values they changed, as ADR 0055 has it for the map: the rule takes the place of its event
before it writes (`Events.Count`, then `Insert`). So a side still holds the grenade that `UnitFired` names, and `BattleItemsChanged` hides it next. A medikit's event also comes before the units that wake or die by it.

**Delivery (UI8).**
- `BattleSessionFeed` leaves out its own player's commands and keeps the battle commands of the host or an extension; the host's other steps (the clock) are not the battle's to replay.
- An event's stamp lives as long as the event (`ConditionalWeakTable`), not until the next command. A batch filtered later, or after a command answered within another, gives what the viewer saw then. It must be
  the original event, while its battle is held.
- `ISessionClient`'s contract names the thread: the one that commits the command, which for a background command is the one that completes the run, never the worker.

**Tests.** `BattleItemEventTests`, with `BattleSideFollower` (taken out of `BattleMapEventTests`): `BattleSideModel` holds the tiles' items and the shown items with their values, after every command there and after every
acceptance turn.

**A gap of S1 closed.** The items of a loaded battle had no change counter (`RestoreItems` adds them without `AddItem`), so their writes moved neither `BattleState.Changes` nor `ItemWrites`: the runtime's guard against a refusal
after a change missed them, and their changes were not told. Three of the private saves' acceptance turns found it; `BattleItemEventTests.ALoadedBattlesItemsAreToldAsACreatedOnesAre` keeps it.

**Cost.** Little: the same end turns with the items' watch and without it (Release, nothing else running, one run each, a play other than S3's) take 7.7 s and 7.7 s for four turns of `vanilla-ufo/battlescape 2.sav`
(87 items), 18.2 s and 18.1 s for three of `vanilla-tftd/battlescape 2.sav` (165) and 285 s and 276 s for four of `rosigma/battlescape 1.sav` (242), whose single turns differ by up to 5 s from run to run. An end turn has 0 to 23
`TileItemsChanged` and 0 to 26 `BattleItemsChanged` with up to 64 items in them, among 33 to 1,681 events.

## S4b — The units' events (2026-12-22)

**Three events** (`BattleEventContracts.cs`), and one that was missing in two places.
- `UnitSpawned`: a unit's place and direction, for who sees it. Raised by the zombie conversion (before `UnitConverted`, which sums it up), an item's spawned unit and every reinforcement.
- `UnitRevived`: an unconscious unit back on its feet, with its place (perhaps a neighbouring tile) and direction, whatever woke it. Its body item goes by `TileItemsChanged`.
- `BattleUnitsChanged`: for each watched side, the units it was shown of which something changed, as whole `BattleUnitView`s: faction, controller, being out, fire, hands and, for its own units, `Values` (time units,
  energy, health, stun, morale, mana, wounds, armor). A unit's place is not among them: the steps, falls, revivals and the sight tell it.
- `UnitTurned` for the free turn of a reacting unit and of a berserk or panicking one before its shot, with a cost of 0.

**What a side gets of another side's unit.** Its fire and the items in its hands by ID and type, as the reference draws both; no numbers, ammunition or fuse (ADR 0055).

**Joined like the items'** (`BattleStateUnitEvents.cs`). The setters of the shown values note their unit (`SetShown`, `BattleChangeCounter.NoteUnit`), the hands are compared when an item was written, and before the
battle's next event the noted units are compared with what each side was told last. The order is: parts and smoke, the tiles' items, then for each side its sight, its items' values and its units' values.
A value written back is not told.

**After the act.** The audit of S4 asked for this. These take their event's place before the first write, the cost included: a step, a walk's turn, a kneel, a shot's failed close quarters check, a melee
or psi attack, a medikit, a scanner, a mind probe, a skill, a hit (also by fire and smoke at a turn's end and by environmental conditions; bleeding raises no `UnitHit`, only `BattleUnitsChanged` tells it), a fire, a death, a stun, a spawn and a revival. Two orders changed by it: `UnitHit` comes before the
`UnitIgnited` of the same hit, and a psi attack's event before what scripts write while it is decided. A new turn's recovery is told before `BattleSideChanged`, which sums up.

**Bare tiles.** A tile of which a side has no part, smoke or fire is in no view until a unit that the side sees stands there. It is told whole then (`TakeBareStands`), which closes the gap S3 left.

**Closed on the way.**
- `setArmor`, `addArmor`, `setArmorMax`, `setFatalwounds` and `addFatalwounds` of a script wrote the arrays directly. The change counter and the runtime's guard saw them (`WriteUnit` marks every write), but nothing noted the unit for
  `BattleUnitsChanged`; they use the noting setters now.
- A tile's unit in the views (`BattleTileView.UnitId`) uses the same test as the events (`IsShownTo`), so X-COM sees a unit in an `alwaysVisible` armor there too. That was left for S8.

**Tests.** `BattleUnitEventTests`, and `BattleSideModel` with the tiles' units and the units' places and values, which must equal the next view after every command of the event tests and every acceptance turn.
Undoing these lines one at a time (26 of them: the orders, the free turns, the bare tiles, the views' test of a seen unit) fails a test each time.

**Cost.** Little. Timed inside the code (Release, one run each), the units' watch takes 14 ms in the whole test of `vanilla-ufo/battlescape 2.sav`, whose four end turns take 4.9 s, and 24 ms in that of
`vanilla-tftd/battlescape 2.sav` (27.4 s for four). All the joining of S3, S4 and S4b together takes 0.12 s and 0.19 s. Release builds of S4 (`920cb429`) and S4b (`5d8b370b`) run side by side on the second save took 27.30 against 27.44 s and 27.18 against 27.27 s
(0.3 to 0.5% more) with identical play. Single runs of one build differ by up to 5 s with the machine's clock, so only builds run at the same time compare.

**Left for S8.** `Whereabouts`, the place of a unit that is out, is in no event when its body is carried or moved. Closed by S8 (`TakeMovedBodies`).

## S5 — The shot and throw payloads (2026-12-22)

**The rules.** `RuntimeItemPresentation` (on `RuntimeBattleItem.Presentation`) has the item keys that only drawing and sound read: bullet sprite and speed, explosion speed, the vapour of the surface and of the depths, the six
animations with their frames and the nine lists of sounds. Indexes are moved into the mod's range as `Mod::loadOffsetNode` does (a bullet counts 35 frames; a transparency table's range is a hundredth of a sprite's).

**`UnitFired`** got init properties, so its constructor is unchanged.
- `Look` (`BattleProjectileLook`): the values `Projectile`'s constructor picks from the ammunition and the weapon, or the thrown item's type. The two speeds are apart, since the fire speed options are the client's (`SpeedAt`). `Instant` is a
  shotgun's shot, `CameraFollows` the action's `followProjectiles`.
- `Covers`: for each voxel the height of its shadow and whether the shadow and the projectile are uncovered (`BattleSight.Projectile.cs`).
- `FireSound`, picked by the host from the state of the game's stream without drawing from it (`BattleState.DrawSound`), so that a reload, which has that state, plays the same sounds: the ammunition's, or the weapon's when that is none, a single `fireSound: -1` included. A throw's is the mod's `ITEM_THROW` (S6).
- `Roll`: the realistic accuracy's roll while `battleRealisticDisplayRolls` or `battleRealisticDisplayOthersRolls` shows it.

**`UnitPelletLanded`** is new: a shotgun's other pellet that hit something, before its hit.

**Obstacles.** `UnitAttackStopped.Obstacles` and `BattleAimView.Obstacles` name the parts and units that stopped the first shot or throw of X-COM's unit, each once, without what the side does not know. For a throw they hold what stops the straight
lines to the target too, which `ProjectileFlyBState::init` also tries first: with `oxceEnableOffCentreShooting` the origin that finds the line is the one the arcs start from. A panicking unit's arcing shot without an arc raises
`UnitAttackStopped` with its obstacles and no reason.

**Who gets what.** The voxels' covers are masked with the trajectory; without any voxel the look goes too, and the sound stays. A roll reaches X-COM's viewers and the shooter's side. A pellet is shown to a side that sees its tile, on its own turn too, without an unseen shooter.

**Not as the reference.** Once one explosion of the moment is seen the reference draws them all; the port shows a pellet only where it is seen. The sound's pick leaves the game's stream alone.

**Tests.** `BattleProjectileEventTests`, and additions to `BattleRealisticShotTests`, `BattleEventFilterTests` and `InstallationContentLoaderTests`. Undoing 38 lines one at a time (the picks of the look, the shadow and cover rules, the masks, the obstacles, the roll, the offset) fails a test each time.

**Cost.** None that shows. Release builds of S4b and S5 run side by side twice on three end turns of `vanilla-tftd/battlescape 2.sav` (39 shots and throws) took 28.35 against 29.02 s and 29.68 against 28.66 s, with the same events in number and kind.

## S6 — The other payloads (2026-12-22)

**The rules.** `RuntimeBattlePresentation` (`RuntimeBattleRules.Presentation`) has the battle's sounds and sprites of `constants` with `Mod::resetGlobalStatics`'s defaults, `RuntimeArmorPresentation` an armor's sheet, forced torso, move
and death sounds, and the units and soldiers their own, all in their mod's range. The faces, recolours, drawing routine, death frames and bubbles were projected already (`RuntimeBattleArmor`, `RuntimeArmorScriptFields`). The compiled cache's revision is 79.

**The events** (`BattleEffectContracts.cs`; `BattleEffects.cs` chooses). All of it is init properties, but for two new events.
- `BattleSound` is an index and `Across`, the tile's X less its Y, which is all that `Map::getSoundAngle` reads; null is a sound played in the middle.
- `BattleImpactLook`: the set, first sprite, frames, interval and power of an impact, with a blast's number of sprites, spread and delays. It is on `BattleExploded` (with `Sound` and `Chained`), `UnitMeleeAttacked` (with `Sound` and
  `HitSound`, the second one of a hit that hurt), `UnitPsiAttacked` (with `Sound` and `Voxel`; a use of an amp has none, its effect has its own event) and `AttackLanded`.
- `AttackLanded` is new: a shot or throw that hit without a blast, or a psi attack on nobody, before what the hit changes. A pellet has no sound in the reference either.
- `UnitCollapsed` (since S21; before, `UnitDied` and `UnitKnockedOut`) has the death's sound, the collapse's frames and whether the unit falls at once (a stun has no sound).
- `UnitStepped.Sounds` (`BattleStepSounds`) has what `playMovementSound` reads; its `DefaultAt` gives each phase's sound, which the armor's `selectMoveSoundUnit` may change (S12).
- `UnitWalkOpenedDoor.Sound` and `UnitTurned.Sound` for doors; `UnitFired.LandingSound` for a throw, with `FireSound` now a `BattleSound` too.
- `UnitFell` comes when the unit lands, before what the landing sets off; it used to follow the whole fall. The fall that follows an inventory change raises it too, after the change. It has no steps: a unit falls straight down, one that made room moves a tile aside first.

**Who gets what.** The reference plays a sound whether or not X-COM sees its place, so `BattleSoundHeard` (new) is what is left of a death, hit, melee or psi attack or an opened door for a side that sees none of it: the sound and its column, no unit or tile. An
impact's voxel and animation are shown where the viewer sees its tile, unseen units unnamed. The UFO doors that close at the turn's end raise a `BattleSoundHeard` for all.

**Free turns.** The four that raised nothing do now: at a walk's end, between a spray's shots, the AI's look through a window and its turn before a strike.

**Not as the reference.** Sounds are picked without a draw of the game's stream, as in S5. Units that one blast kills would then all cry the same, so the unit's ID goes into the pick.

**Tests.** `BattleEffectEventTests`, and additions to `BattleEventFilterTests`, `BattleAiMovesTests`, `BattleAiAttacksTests` and `InstallationContentLoaderTests`. `BattleTestSupport.Outcome` strips the looks and sounds for a test that means the outcome only. Undoing
39 lines one at a time (the choices of `ExplosionBState::init`, the death's and step's rules, the masks, the fall's start) fails a test each time.

**Left out.** Sounds outside this slice's plan row, still in no event:
- This branch's came with S21b.
- Branch 4's, which has the inventory and the reload key: an inventory drop's, a reload's, and priming's in the inventory (a thrown item's landing has its sound). `RuntimeBattlePresentation` has the first two.
- Branch 5's ([plan](phase-8-plan.md)): panic's and berserk's, and a unit's answers when it is selected, moved, given a weapon or annoyed.

The constant `extendedSmokeOffset` came with S11, which draws the smoke.

## S7 — The battlescape's resources (2026-12-23)

**The sets.** `RuntimeSurfaceSetLoader` (`RuntimeSurfaceSets.cs`) loads every set that `Mod` opens by name, each file of `UNITS`, the empty sets that mods fill and the mods' own, then applies `extraSprites` as `ExtraSprites::loadSurfaceSet` does. So the sets
that branch 1 left to branches 7 and 8 are there too. Images are read lazily; [ADR 0055](decisions/0055-battle-map.md) ("Resources") has why and what differs. `RuntimePresentationContent` gives the sets (`GetSurfaceSet`, `FindSurfaceSet`), a terrain's
sprites (`LoadTerrainSet`), the vapour's tables (`FindTransparencies`) and, through `GetSurface`, the panels and inventory images of `UFOGRAPH`, with the `UNIBORD.PCK` fix-up for both mana settings.

**A fault in the resolver, corrected.** Only the sets that the reference counts (`BIGOBS.PCK`, `FLOOROB.PCK`, `HANDOB.PCK`, `SMOKE.PCK`, `HIT.PCK`, `X1.PCK` and a few more) move a mod's index into its range. In any other, a unit's sheet or `CURSOR.PCK`, every index is
shared (`SurfaceSet::_sharedFrames` starts at the highest integer). `ResourceDescriptorResolver` moved those too. A folder's images now come in the reference's natural order as well.
The same two rules hold for `extraSounds` now: only `BATTLE.CAT`, `GEO.CAT` and `BATTLE2.CAT` have a limit (`SoundSet::_sharedSounds`), not `INTRO.CAT`, `SAMPLE3.CAT`, another set of `soundDefs` or a mod's own. Every file of a sound folder takes its index, also one that is no sound, as in the reference
(`Sound::load` logs it and does not throw).

**The rule.** `transparencyLUTs` is read from a mod's `resourceConfig` file only. TFTD's tables are made from its images' palettes, before custom ones; UFO's from the loaded palettes, the depths' only when all three are there. The cache's revision is 81.

**The stop for version 1.0 data** is a failed load with the reference's message (`OXCE-MOD-0040`), before the cache is read.

**Damaged PCK files.** Seven of Rosigma's terrains have images that end early. The reference plays them, so the codec now does in compatibility mode, which the game uses for installed mods; strict mode refuses them (ADR 0026).

**What the start needs.** `RuntimePresentationContent.RequireGameResources` finds every file that `Mod` opens by name for its sets, `INTERWIN.DAT` and `TAC00.SCR`, with the offsets of each file of `UNITS`, and reads all that `modResources` asks for, which `lazyLoadResources` does not put
off: the geoscape's backgrounds, `UNIBORD.PCK`, and every frame of `HANDOB.PCK`, `FLOOROB.PCK` and `BIGOBS.PCK`, on all cores (with `WaiterRunsTaskScheduler`, so that the load never waits for a turn on a busy thread pool). The game's load and the developer commands call it, so a missing file or a mod's broken image there is the load's failure with the reference's message. A rule-only
build does not call it (ADR 0049).

**PCX images** are read as SDL_image 1.2.13 reads them (`IndexedPcxCodec`, checked against the reference's own `SDL_image.dll`): a skipped one in a folder moved the images after it. TGA and TIFF images are unreadable in the reference too: the library does not recognise a TGA file by its
content, and gives a TIFF image as 32-bit, which `Surface::loadImage` refuses. An image that a folder leaves out is a warning in the game's log, as there.

**The service.** `BattleSprites` (`Oxce.Engine.Battlescape`, made by `GameContent`) gives frames as surfaces over the set's own pixels. Nothing draws with it before S11.

**Cost** (Release, private installations). The load gains the read of `CHRYS.TAB`'s first bytes, about 0.1 ms, and what the start needs (`RequireGameResources`, the first use of the image code included). The rest is at first use:

| | UFO | TFTD | Rosigma |
|---|---|---|---|
| At the start: `RequireGameResources` | 46 ms, 1.2 MiB kept | 4 ms (the code already compiled), 1.6 MiB | 135 ms, 12.5 MiB |
| Opening the nine other common sets | 3.5 ms | 1.4 ms | 4.6 to 7.2 ms |
| One vapour table | none | 1.5 to 2.7 ms | 13 ms |
| All terrains' data sets | 19 in 22 ms | 52 in 15 ms | 312 in 91 ms |
| All sets with every frame read | 39, 4.0 MiB | 40, 5.4 MiB | 1,477, 507 MiB |

**Tests.** `RuntimeSurfaceSetTests`, `RuntimeTransparencyTableTests`, additions to `InstallationContentLoaderTests` and `IndexedImageCodecTests`, and `PrivateBattleResourcesTests`, which reads every frame, armor sheet, terrain and panel of UFO, TFTD and Rosigma. `WaiterRunsTaskSchedulerTests` holds the start's images to that scheduler.
Changing 21 lines one at a time failed a test for each but one, which only spares the work on cells that a later pack replaced.

**Left out.** A set with more frames than the descriptor limit (1,000,000) from one image is refused at the load (`OXCE-MOD-0028`).

## S8 — The presentation views and the client model (2026-12-23)

**The views.** [ADR 0055](decisions/0055-battle-map.md) ("Views") has the fields and the reasons. A tile has its terrain level, animation offset and an open UFO door; `Visible` is now `isTileVisible`. A unit has its look (`BattleUnitLook`) and pose, its rank and
view in the dark for its own side only. An item on a floor shows only that it is primed and enabled, and its loaded ammunition is not listed; a body there has one mark (`BattleBodyMark`). The overview has the personal light, which `PersonalLightToggled` changes.

**The test of a seen unit** is `BattleState.IsShownTo` for the views, the events, the list of visible units and the choice of a spotter; it was written out in several places before.

**The client model** is `BattlePresentationModel` (`Oxce.Engine.Battlescape`): `From` the queries, `Apply` an event, `Take` the next view with what was not equal. No screen uses it before S10. The tests' `BattleSideModel` now wraps it, so every test that follows a
side's events tests the client's model.

**Faults corrected.**

- Nothing in play discovers a tile's object: the reference draws and tests it by the floor's flag. The port asked for the object's own, so a player's views never had an object, and neither had the obstacles of S5. `BattleField.Knows` now maps it to the floor.
- The free turn of reaction fire and of an attack was told after the values it changed. `UnitTurned` now stands first, at the event's own place.

**BMP images** of 1 and 4 bits, run-length encoded ones and those with an OS/2 header are read (S7's leftover), with expected values from the reference's `SDL_image.dll`. What a run writes outside the image is left out, as there; an encoding without its end mark is refused.
The library ignores the plane count and the number of colours, and so does the port.

**PNG images** that the reference loads no longer stop the start (S7's audit): greyscale ones, those with an index beyond the palette, and those with bytes after the image. One that ends inside its pixels is refused as invalid, with its file's name, and a folder leaves it out with a warning.

**After the audit** (4 High, 1 Medium, 2 Low, all closed). Another side is no longer told that a unit that is out burns, but by its body's mark; an environment's shock image alone gives no mark.

**Cost** (Release, private installations, X-COM's view):

| | TFTD, 50x50x4, 45 units, 167 items | Rosigma, 60x60x8, 47 units, 228 items |
|---|---|---|
| The overview | 0.03 ms, 12 KiB | 0.02 ms, 22 KiB |
| One level | 1.2 ms, 274 KiB | 0.4 ms, 421 KiB |
| The items | 0.07 ms, 50 KiB | 0.03 ms, 29 KiB |
| The model from the views | 3.2 ms, 0.7 MiB | 2.2 ms, 1.5 MiB |
| `Take` | 0.04 ms | 0.10 ms |
| The events of an ended turn applied (up to 1,073) | 5.0 ms the first time, then up to 0.2 ms | 0.2 to 1.0 ms |

The screen draws from the model and asks for the views when it opens and once at the start of each of the player's turns, where `Take` compares the two and the log tells what was not equal (S24). An ended turn takes no measurably longer than in S4 (TFTD 11.4, 5.0 and 1.3 s, then 10.3, 6.3 and 1.6 s; Rosigma 65, 37 and 51 s, then 82, 47 and 66 s: the runs differ by more than the slice adds). After each the model equalled the next view.

The private battles found one case that the arenas lacked: a tile whose last part is destroyed as smoke comes is bare between the two events, so the model keeps a bare tile and only does not show it.

**Tests.** `BattlePresentationTests`, the extended event tests of S3 to S6, and the acceptance turns, which compare the model with the next view and a reloaded battle's views with the live one's. Undoing 34 lines one at a time (8 of them in the BMP codec) fails a test for each, and so does undoing 20 of those that the audit's fixes brought.

## S9 — The battle on the application's stack (2026-12-23)

**The stack.** The battle's screens are on `ScreenApp`'s compositor above the geoscape's `LegacyLoopState`: the layer's windows as they are, each 640x400 screen in a `LegacyLoopState` (`BattleScreens`). `LayerScreenClient` and `LegacyClientState` are gone, and with them the
battle's own `ScreenContext`: the windows read the application's language, keys and options. [ADR 0055](decisions/0055-battle-map.md) has where the base resolution changes and the three differences that stay.

**A load** goes straight into the battle: `GameSession.Show` gives the geoscape the application's context (`GeoscapeClient.ShowOn`), which pushes the battlescape at once. **The end** goes back to the geoscape with its base resolution and releases the terrains (`BattleEnded`; `GameSession.Dispose`
for a battle left for the menu or another save). **A resize** changes the base as `BattlescapeState::resize` does, for the scales that divide the screen, and as `GeoscapeState::resize` does once there is no battle.
**`maximizeInfoScreens`** gives the inventory, the medikit, the scanner and the mind probe's page 320x200 (`BattleScreens.OpenInfoScreen`).

**Faults corrected.**

- A campaign loaded into its battle was refused the world at the load ("a battle is in progress") and never asked again, so after the battle the geoscape's time stood still until a base screen had been opened. It now enters the world when the battle is over.
- The turn-1 save and the ending's ironman save opened in the wrong order with the screen beside them: the first is now below the turn's screen, the second above the ending. The later turns' autosave is below X-COM's screen, not the aliens', and the one after the debriefing opens when the last window is gone, over the geoscape.
- A player without a unit in a loaded battle never entered the world after it.
- A 640x400 screen has its client's palette before its first init, which a save window opened in the same event takes; and no client ticks before it is initialised.

**Taken along.** S10 A6 of branch 2: a test starts the program with both unattended runs and no user folder. An indexed PNG image that lodepng leaves to SDL_image, with several transparent colours or a half-transparent one, is refused as there (no supplied image is one).

**The smoke run** (`--sdl-menu-smoke`) loads a battle save, checks the stack and the base resolution (it sets `battlescapeScale` and `geoscapeScale` to different ones), aborts the battle, closes the windows and checks that the geoscape is the player's again.

**Tests.** `GeoscapeBattleHostTests`, `LegacyLoopStateTests`, `GameApplicationTests` (the options over a battle) and the battle's screen tests, which now go through a `ScreenApp`. `LayerScreenClientTests` went with its class; `ScreenCompositorTests`, `ScreenAppTests`, `LegacyLoopStateTests` and `ScreenInputTests` have the same rules for the application's stack.

## S10 — `Camera` and the map widget's frame (2026-12-23)

**`Camera`** is `Camera.cpp` whole, over the map widget's size, the options in force (`UiOptions`: `battleScrollSpeed`, `battleEdgeScroll`, `battleDragScrollInvert` are new there) and the bound keys. It keeps what the reference does without meaning to: a new level or centre
does not invalidate the map, and a triggered edge scroll's release reaches the map's handlers twice, for button 0.

**`Map`** is the widget: its size, the panel's, the sprites' (`BLANKS.PCK`), the camera with its two timers, the selector under the pointer, the cursor's type and size, `init`'s arrow and projectile set, `getSoundAngle` over `BattleSound.Across`, and `BattlescapeState::resize`'s part of the map (`Resize`, which moves the camera by half the base resolution's change, as there, also while an information screen has the base).
It draws the background in the battle's colour, which `BattlePresentationModel` now has (`MapBackgroundColor`).

**`MapDragScroll`** is the dragging that the reference has in `BattlescapeState` (`mapPress`, `mapOver`, `mapClick`, `mapIn`, `stopScrolling`, the end of `handle`), for S17 to hook to its map. **`DeltaX` and `DeltaY`** of an `InterfaceAction` stay in the window's pixels ([ADR 0051](decisions/0051-input-actions-and-display.md), "Mouse",
which also has what SDL3 changes for the drag). `ScreenContext.Ticks` is `SDL_GetTicks`, which the debug speed does not slow.

**Left out, by owner.** The terrain, the obstacles' timer and the animation: S11. The units' `getTerrainLevel` and `calculateWalkingOffset`, and the indicators of a stunned, wounded, burning or shocked body: S14. The path previews' options, the waypoints and the accuracy text: S15. The smooth camera and the followed projectile: S19 and S20.
The vapour's particles: S20. The explosions, the flash of a blast (`setBlastFlash`) and `setUnitDying`: S21. Night vision, its fading and the saved toggles: S18. The hidden movement message in the map: S22. No screen of the game
shows the widget yet, so none of this can be reached there.

**Cost** (Release, a map of 60x60x8): the background 6 to 7 us at 320x200, 15 to 16 us at 640x400 and 20 to 34 us at 1920x1080; a pass of `Think` under 0.03 us; a scroll step under 0.2 us. None of them allocates.

**Tests.** `BattleMapTests`. The camera is compared with the reference's own `Camera.cpp`: `tools/capture-camera-reference.ps1` compiles it with stubs for the map, the action, the options and the timers and drives seven maps and screens, one with sprites of another size, through 20,000 random calls each (manifest `battle-camera`); the test makes the same calls and compares a hash of every result.
The widget and the drag go through a `ScreenApp`. Undoing 32 lines one at a time (in the widget, the drag, and the options and clock they read), and 22 more after the audit (the black bands, each axis' scale, the drag's tolerances, the camera's conditions for a pointer outside the frame), fails a test for each.

## S11 — The terrain drawn (2026-12-23)

**`Map.Terrain.cs`** is `Map::drawTerrain` without what later slices own: per tile the floor, the back of the cursor, the west wall, the north wall, the object (before or behind the unit's place by its big wall), the top item, the smoke or fire and the front of the cursor, with `getWallShade`, `reShade`, the fog of war (`oxceFOW`, `oxceFOWColor`), the night vision's shades and the pulse of the obstacles.
**`MapTerrain`** has what only the drawing knows of a tile: each part's object, the step of its animation (`Tile::animate`, with the doors' steps) and the marks of what stopped a shot. `Map.Animate` is `Map::animate`; the obstacles' timer of 2.5 seconds runs in `Map.Think`.
It keeps the reference's oddities: the light "behind" a north wall is that of the tile to the west and behind a west wall that of the tile to the north, and the fog's colour is still set when the next tile's shade is taken.

**What the views got for it** ([ADR 0055](decisions/0055-battle-map.md), "Drawing"): `BattleTilePartView.ShadeBehind` for a door, `BattleTileItemView.Top` (`Tile::getTopItem`), `BattleTileView.FloorKnown`, `BattleOverview.AnimationFrame`, and `QueryDarkTerrain`, the parts that a side has not discovered and the sprite of the top item on such a floor, which the reference draws black.
A black shape counts until the side knows what is in its place: `BattleTileView.KnownWalls`, and `BattleSightChanged.BareTiles` for a tile with nothing to show, which is in no view. The fog of war reads the sight of such a tile from there too (`BattlePresentationModel.SightAt`).

**The rules.** `ContentSnapshot`'s `BattleLook` (`RuntimeBattleLook`) is what the drawing reads of them: the terrain objects with their patches, an item's `floorSprite`, the smoke's frame with `extendedSmokeOffset`. The compiled cache's revision is 82.

**A rule corrected.** The light of a terrain object is one less than its record says, and 15 for a record's 1 (`MapData::getLightSource`); the port took the record's number. The comparison with the reference found it, in 16 tiles of three Rosigma battles. It changes the light, and with it the sight, of every night battle with lamps.

**Left out, by owner.** The scripts of an item's sprite: S12 and S13. The units, the marks over a body and the breath: S14. The accuracy text and the other pictures of the cursor, the path previews, the waypoints and the arrows: S15. `setupCursor` and whether the pointer is over the panel (`MouseOverIcons`), and the call of `Animate` every 100 ms: S17. The night vision's toggle and fading, and the debug views: S18.
A unit's walk over a tile's edge: S19. Projectiles and vapour: S20. Explosions and their flash: S21. The hidden movement: S22. The ambient sounds: branch 5.

**Cost** of an animation step with a full redraw (Release, median in ms, the lowest level alone and all of them; no allocation):

| Battle | 320x200 | 640x400 | 1920x1080 | 3840x2160 |
|---|---|---|---|---|
| UFO, 40x40x4 | 0.13 to 0.19 | 0.28 to 0.70 | 0.70 to 1.00 | 0.77 to 1.10 |
| TFTD, 50x50x4 | 0.11 to 0.17 | 0.51 to 0.57 | 1.15 to 1.72 | 1.29 to 1.85 |
| Rosigma, 60x60x8 | 0.16 to 0.37 | 0.35 to 0.76 | 1.22 to 2.08 | 1.52 to 2.47 |

The slowest hundredth stays about 3 ms or less, so the map need not be drawn in parts. `IndexedSurface.BlitShaded` shades 16 pixels at a time.

**Tests.** `BattleMapTerrainTests` has the order, shades, frames and options on a small room. `PrivateBattleMapTests` compares the port's pixels and every tile's shade with the reference's own `Map.cpp` in seven saves of the three installations, 48 random views each
(`tools/capture-battle-map-reference.ps1`, private manifests `battle-map-*`; the probe leaves out units, texts, the bodies of unconscious units and the items whose sprite a script may change, which are all of Rosigma's. No save has an item on an undiscovered floor, so after the 48 views the probe and the test make X-COM forget the floors under the other items and draw one more view around each). The UFO autobattle save is not among them: a panicking unit flees at random there while it is loaded.

## S12 — The presentation scripts' runner (2026-12-23)

**`BattlePresentationScripts`** is made with the content (`GameContent.BattleScripts`); `Over(model)` gives the scripts of a battle's model (`IBattleSceneScripts`): `UnitSprite`, `ItemSprite`, `UnitColors`, `ItemColors`, `MoveSound` and `Vapor`, each with the reference's default.
[ADR 0055](decisions/0055-battle-map.md), "Presentation scripts", has the design and what differs. In short: the scan at linking (`BattleScriptFields`) lists what the programs ask that no view has; the host tells those fields as numbers (`QueryScriptValues`, `BattleScriptValuesChanged`,
`BattleStateScriptValues`); `BattleSceneScriptBindings` answers the rest from the model (`IBattleScriptScene`, which `BattlePresentationModel` implements) or with the battle's own handlers for rules and arithmetic.

**All programs of the private mods are bound**: Rosigma's (113 armors' and 6 events' `selectUnitSprite`, 19 and 12 `recolorUnitSprite`, 28 items' and 5 events' `selectItemSprite`, 18 and 6 `recolorItemSprite`, 91 items' `vaporParticleAmmo` and one event of `selectMoveSoundUnit`) and the event of the Final Mod Pack Extended among the UFO add-ons. Rosigma needs 9 fields of the battle, 34 of a unit and 13 of an item.

**Corrected on the way.** The script VM passed only the first number of a `Position` that is a program's input or output, so a vapour program would have lost the other two. Each `getTag` allocated a closure (24 bytes), also in the battle's own scripts.

**The black shapes** of undiscovered terrain and of the top item on an undiscovered floor change at once, as in the reference (`BattleDarkTerrainChanged`).

**Cost** (Release, Rosigma, "battlescape 1", 21 units and 92 items shown): one sprite selection 3.5 µs with the mod's 6 events; one colour 6.8 µs with its 12 events, so 1.7 ms for a table of all 255; the scripts' values of a side 0.24 ms, read again only when the battle was written: 0.7 % of an AI turn's time in "battlescape 2".
No allocation once the tables are there. A table for programs that read `old_pixel` has a page of 256 colours (512 bytes) for each destination colour that it met since it was made anew, and takes the pages from those that other tables gave back (`BattleColorPages`). Rosigma's events for a unit's colours read `anim_frame` and two of them `old_pixel`, so a unit's table is made again at every animation step (see "Next").

**A failure** is one program's: the reference runs each on its own (`Script.h:781-807`), so an event that fails is named by its name and offset and left out for every owner, an owner's program has its default instead, and the others of the chain stay (`BattleScript.RunEach`).

**Threads.** Frames are drawn while the host's worker runs a turn (ADR 0043). The runner reads the model, the content and the rules' tags, which no write changes (`ScriptTagTable.RuleTags`). A write to a skill's tag is kept apart; no script can make one, as the reference gives its scripts every `RuleSkill` const.

**Left out, by owner.** Whoever draws calls the runner: the sprites and colours of units and items S13 and S14 (with `getFloorSprite`'s and `getBigSprite`'s way back to the unscripted sprite when a frame is missing), the steps' sounds S19, the vapour S20. `SetMotion` and `Model.Screen` are set by S14, S17 to S19.

**Tests.** `BattlePresentationScriptTests` compares every getter that a sprite script can call with the same program over the live battle (`BattleLiveScripts`), and has the defaults, failures, colour tables, events, a reload and vapour. `PrivatePresentationScriptTests` does the same with every program of Rosigma in three saves, for both sides, without a difference: those for units and items, the event of the steps' sounds in every phase (with a unit that has the tag it asks for), and the vapour's over the weapons shown, with a random stream of the same seed on both sides. `GameApplicationTests` has the application's wiring.

## S13 — `UnitSprite`, first part, `ItemSprite`, and standing units (2026-12-23)

**`UnitSprite`** (`UnitSprite.cs`, `UnitSprite.Routines.cs`) draws a unit in parts as the reference does: `selectUnit`, `selectItem`, `blitBody`, `blitItem`, `sortRifles`, the fire, the bubbles and the arrow of the facing, and the routines 0, 1, 2, 3, 10, 13, 14, 15 and 22, with their orders, offsets and frames. Those above 3 share the code of routine 0 or 3.
Another routine is refused with a `NotSupportedException` that names it, the armor and S14, and a number that is no routine with a message of its own (ADR 0055). **`ItemSprite`** is whole: the item on a floor with its script's frame, or the rule's where the set lacks that one, and its black shadow (for S20's thrown items).
**`Map.Units.cs`** is `Map::drawUnit` of a unit that stands, moved here from S14 so that the units are compared where they stand: the unit from the tile below, the masks, the large unit's height, the pulse and the shade between two tiles. A unit that moves is refused by name (S14).

**The colours' cost** ([ADR 0055](decisions/0055-battle-map.md), "Presentation scripts"). `ScriptInfluence` follows, run by run, whether a colour depended on the frame or on the pixel under it. At a new frame only the colours that did are asked for again.

**What the views got**: `BattleTileView.ShadeAbove`, the shade of the tile above where the side knows that tile's floor. A unit on a slope has some of it, and an empty tile is in no view. It is told when that light changes or the side learns of the tile.
`TerrainLevel` is told also where the side does not know the floor, so that a unit seen there stands as high as in the reference.

**`RuleList` values corrected** ([ADR 0045](decisions/0045-battle-script-intentional-differences.md)). They were a mod's index in the load order and are now its offset, as in the reference. Rosigma's gibbed corpses add `RuleList.current` to a frame, and showed the plain corpse. The compiled cache has format 6 and revision 83. The `content-ownership` fixture, written by hand from the reference's sources and not captured, pinned the index too; its add-on now has 1000.

**The comparison with the reference** (`PrivateBattleMapTests`, no difference). The 48 views of each save now have the standing units and all floor items in them, Rosigma's with their scripts, also with Alt and Ctrl held. Further, each unit is drawn in 16 random poses (walking, aiming, collapsing, kneeling, burning, with masks and shades), each item alone with its shadow, and in the plain games every armor of these routines in 40 poses. The probe prints what it compares:

| Save | Units (of other routines, left out) | Items on floors | Items in hands | Armors |
|---|---|---|---|---|
| Rosigma autobattle | 37 (10) | 0 | 69 | |
| Rosigma battlescape 1 | 37 (10) | 0 | 69 | |
| Rosigma battlescape 2 | 25 (10) | 8 | 53 | |
| TFTD battlescape 1 | 30 (15) | 1 | 30 | 12 |
| TFTD battlescape 2 | 29 (3) | 4 | 29 | 12 |
| UFO battlescape | 15 (0) | 1 | 15 | 14 |
| UFO battlescape 2 | 13 (0) | 3 | 14 | 14 |

A pose that the reference refuses for a missing frame is refused by the port too, and compares no pixel: 100 and 89 of the 560 armor poses of the two UFO saves, 169 and 168 of the 480 of the TFTD ones. `BattleUnitSpriteTests` therefore has every entry of the weapons' offsets and the walks' bobbing by hand. The probe leaves out the units of S14's routines, the bodies that would have a mark, the breath, and the motion scanner's arrows (S15).

**Cost** (Release, median of 100, nothing else running): a full redraw with units, in ms, on the same frame and after a step of the animation.

| Battle (units drawn) | 640x360 | 3840x2160, all levels |
|---|---|---|
| UFO battlescape 2 (7) | 0.36, 0.36 | 2.0, 2.1 |
| TFTD battlescape 1 (10) | 0.34, 0.35 | 3.5, 3.5 |
| Rosigma battlescape 1 (16) | 0.90, 0.91 | 3.7, 3.7 |
| Rosigma battlescape 2 (16) | 0.61, 1.75 | 4.2, 6.0 |

The slowest Rosigma step took 11 ms, and its first frame, with every table empty, 29 to 75 ms. One new colour is 1.6 to 2.4 µs in the plain games and 3.2 to 3.4 µs in Rosigma, one sprite selection about 0.1 to 1.2 µs and 3.7 µs. A frame allocates nothing once its tables are there: over 900 redraws and then 900 steps of every save at both sizes, all is allocated in the first redraw but 1.4 KB in the fifth of one save and 624 bytes in the first six steps of another, and nothing in the 890 after them. A colour that is first met may take a new page.

**Tests.** `BattleUnitSpriteTests` has the parts of each routine by hand from the reference's code, the poses, the messages for missing frames and the units on the map; `BattlePresentationScriptTests` compares kept colours with programs run anew, for random programs; `ScriptInfluenceTests` and `BattleMapEventTests` have the rest.

`Map::reShade` and `drawUnit` follow the debug vision (`Map.Model.Screen.DebugVision`).

**Left out, by owner.** S14: the other routines, moving units, the marks over bodies, the breath's animation and `floorAbove`. S15: the scanner's arrows with Alt. S18: what sets the debug vision (`Ctrl` + `End`, the saved brightness). Branch 11: the units that no one sees in the debug mode (`getDebugMode` in `Map::drawUnit`), which no view has. S17: whether the arrow has TFTD's colours (`tftd` of `Map`'s constructor). S21: `Burn` and `FallingPhase` of a dying unit's motion.

## S14 — `UnitSprite`, the other routines, moving units, the marks and the breath (2026-12-24)

**The routines** 4 to 9, 11, 12 and 16 to 21 are in `UnitSprite.Routines.cs`, so `UnitSprite` is whole. Only a number that is no routine is still refused (ADR 0055).

**A unit between two tiles** (`Map.Units.cs`): `Map.MovingUnitId` is `TileEngine::getMovingUnit`, and its motion (`BattleUnitMotion`: phase, `DiagonalPhase`, `VerticalDirection`, `Destination`, `LastPosition`) is the model's. The tiles within two of it draw their part of it, those behind before their own walls and those in front after their own unit,
each with the reference's mask for the direction and the half of the step; a unit that has just gone up is found from the tile below. `calculateWalkingOffset` and the shade between the two tiles are ported. A unit in motion that is not `MovingUnitId` (a fall, `UnitFallBState`) is drawn by its own tiles alone, as in the reference.

**The marks** over a body come from the item's view, the shock image by the battle's enviro effects (`BattleOverview.EnviroEffectsId`, `RuntimeBattleLook.ShockMarkImage`) from the client's own content. A body on an undiscovered floor has its mark as a black shape (`BattleDarkItem.Mark`), as in the reference.

**The breath** (`UnitBreath`) is the client's own state with its own random draws (`Map.Seedless`), a step in each `Map.Animate`, with `FloorAbove`. `Map.HoldBreath` is `startWalking`'s part of it. Its chance is in the unit's view (`BreathChance`).

**What the views got.** `BattleTileView.ShadeAbove` (S13) is gone: `BattleTileSight.Shade` has the shade of every tile whose floor the side knows, also of the air, so that a unit that flies or climbs has the shade of both tiles. It is told with the tile, or in `BareTiles`. `RuntimeTerrainObject.TerrainLevel` gives the height of undiscovered ground from its black shapes. [ADR 0055](decisions/0055-battle-map.md), "Drawing", has the reasons.

**The comparison with the reference** (`PrivateBattleMapTests`, no difference). Nothing is left out of the map any more but the selected unit's arrow, the scanner's arrows and the texts (S15). To the 48 views of each save come 96 with a unit that X-COM sees between two tiles, taken there by the reference's own `startWalking` and `keepWalking`; a fifth of them are not the tile engine's moving unit.
No side sees a large unit in any save, so in the plain games some of these units wear a large armor. The probe prints what it compares:

| Save | Units, 16 poses each (routines) | Armors, 40 poses each (routines) | Moving poses on the map (routines) | Straight up or down, to another level | In a large armor | Marked bodies | Breaths |
|---|---|---|---|---|---|---|---|
| Rosigma autobattle | 47 (0, 4, 8, 19) | | 96 (0, 8, 19) | 26, 25 | | 0 | 0 |
| Rosigma battlescape 1 | 47 (0, 4, 8, 19) | | 96 (0, 8, 19) | 26, 25 | | 0 | 0 |
| Rosigma battlescape 2 | 35 (0, 4, 8, 19) | | 96 (0, 4, 8, 19) | 20, 23 | | 3 | 0 |
| TFTD battlescape 1 | 45 (13, 14, 18) | 24 (11 to 21) | 96 (11, 12, 13, 21) | 17, 32 | 4 | 0 | 2,927 |
| TFTD battlescape 2 | 32 (13, 14, 18) | 24 (11 to 21) | 96 (11, 12, 13, 20, 21) | 15, 24 | 16 | 0 | 2,836 |
| UFO battlescape | 15 (0) | 28 (0 to 10) | 96 (0, 3, 5) | 24, 29 | 4 | 0 | 0 |
| UFO battlescape 2 | 13 (0) | 28 (0 to 10) | 96 (0, 2, 3, 5) | 16, 8 | 26 | 0 | 0 |

So every routine but 22 is compared; 22 (no armor of the three installations has it) is S13's unit test. A pose that the reference refuses for a missing frame is refused by the port too, and compares no pixel: 86 and 88 of the armor poses of the two UFO saves, 176 and 160 of the TFTD ones; the unit tests have every offset of the weapons and the walk. Not compared: marks on undiscovered floors, and the marks other than those of the three bodies (`BattleUnitSpriteTests` has each).

**Cost** (Release, median, one unit walking or none; the same frame, then after a step of the animation), in ms:

| Battle | 640x360 | with a walk | 3840x2160, all levels | with a walk |
|---|---|---|---|---|
| UFO battlescape 2 | 0.49, 0.57 | 0.84, 0.91 | 1.5, 1.5 | 1.6, 1.6 |
| TFTD battlescape 1 | 0.77, 0.99 | 0.49, 1.07 | 2.5, 2.7 | 2.6, 2.8 |
| Rosigma battlescape 1 | 0.86, 0.92 | 0.91, 1.77 | 4.1, 4.2 | 4.4, 5.7 |
| Rosigma battlescape 2 | 0.70, 1.62 | 0.71, 2.21 | 4.2, 5.9 | 4.4, 8.3 |

The views are not S13's, so the small sizes compare only roughly with its table; Rosigma's are as they were. The slowest step took 10.9 ms. The two Rosigma rows are from before the audit. Then a phase of a walk or a breath asked again for the colours of all units whose programs look at another object. Motions now have a number of their own (`MotionRevision`), which counts only for programs that ask for one,
and measured anew one after the other, a step with a walk takes 0.97 ms and no longer 1.52 (battlescape 1) and 0.80 and no longer 0.99 (battlescape 2) at 640x360, and 4.6 and no longer 5.4, 6.4 and no longer 8.5 at 3840x2160; without a walk it takes 0.92, 1.3, 4.2 and 6.1. A frame allocates nothing after its first draws (100 redraws and 200 steps after 300).
Telling the light of the air costs an AI turn nothing that shows: UFO battlescape 2 took 1.6 s with and without it (3,687 bare tiles told, 2,296 without), Rosigma battlescape 2 39 s and 38.5 s (17,293 either way).

**Tests.** `BattleUnitSpriteTests` (`.Motion.cs`) has the parts of each routine for all directions and phases, a step's rectangles, shades and heights, the marks, the breath and the allocation; `BattlePresentationTests` and `BattleMapEventTests` what the host tells.

**After the audit.** The model holds a tile that lost its last part as it was, with its old height, and no event but that part's tells of it. So a tile counts with the height of its view only while the side knows a part of it, and else with that of its black shapes. A unit is found by where the model has it standing (`UnitAt`) and no longer by the tile's view,
so that one that flies on into the air does not vanish before the side's sight tells that tile; the cursor asks the same. `Take` takes the enviro effects of the next view.

**Left out, by owner.** S15: the arrows and texts. S17: who calls `Animate`. S19: what sets `MovingUnitId`, the motions and `HoldBreath`. S21: a dying unit's motion. Branch 11: the units that no one sees in the debug mode.

## S15 — The cursor and the previews (2026-12-24)

**The cursor** (`Map.Cursor.cs`): the text and the pictures of the psi, waypoint and throw cursors, and "0%" where a psi attack or a launch does not reach. The screen gives the map `Aim`, `Queries`, `Waypoints` and `Path` (S17). `QueryCursor` (`BattleCursorQueries.cs`) answers in numbers: the classic or realistic chance with its colour,
the exposure for Ctrl, and for Alt the damage and the psi strength, if the Ufopaedia's articles of weapon and ammunition are open (`RuntimeBattleRules.ArticleResearch`; the cache's compiler revision is 84). `QueryAim` shares the code, and its realistic number now also follows Ctrl's forced fire, as the reference's does.
The mod's interface may change three of the colours (`pathfinding`: TFTD does), but not those of the realistic text.

**The previews.** `Map.Path` takes a `BattlePathView`. `BattlePathStepView.Falls` is `refreshPath`'s test for a unit that falls, whose arrow in the tile above turns down. `UiOptions.BattlePathPreview` has `battleNewPreviewPath`, with `traceAI`'s override. The waypoints are numbered for a launch and a spray.

**The arrows** over the selected unit, also between two tiles, and with Alt the marks of `QueryContacts`. A scan records its turn (`BattleUnit.ScannedTurn`).

**The comparison with the reference** (`PrivateBattleMapTests`, no difference). The probe now selects half of the moving units, and draws 160 more views of each save with a player who plans: any weapon of the battle in the hands of one of X-COM's units, random options of the accuracy, Alt, Ctrl, waypoints, contacts and every setting of the preview. In the plain games some units wear a large armor.

| Save | Cursors: aim, psi, waypoint, throw | With realistic accuracy | With Alt | With Ctrl | Paths | With waypoints |
|---|---|---|---|---|---|---|
| Rosigma autobattle | 55, 23, 12, 38 | 82 | 80 | 51 | 15 | 54 |
| Rosigma battlescape 1 | 55, 23, 12, 38 | 82 | 80 | 51 | 15 | 54 |
| Rosigma battlescape 2 | 50, 21, 11, 50 | 80 | 86 | 55 | 30 | 53 |
| TFTD battlescape 1 | 63, 12, 14, 36 | 74 | 86 | 53 | 15 | 47 |
| TFTD battlescape 2 | 65, 14, 8, 38 | 86 | 78 | 60 | 40 | 54 |
| UFO battlescape | 64, 8, 13, 41 | 93 | 80 | 36 | 13 | 54 |
| UFO battlescape 2 | 72, 12, 7, 35 | 86 | 83 | 56 | 20 | 48 |

The branches were broken on purpose one by one; "Tests" names those that no save reaches. A launcher with waypoints is in no save, so launches are of other weapons, and only Rosigma has a psi amp (one a save).

**Cost** (Release, median; the same frame, then after a step of the animation), in ms. "Planning" has the cursor with Alt's text, a path with arrows and both numbers, six waypoints and the arrows:

| Battle | 640x360 | planning | 3840x2160, all levels | planning |
|---|---|---|---|---|
| UFO battlescape 2, 20 steps | 0.40, 0.42 | 0.46, 0.48 | 1.1, 1.1 | 1.3, 1.3 |
| TFTD battlescape 1, 16 steps | 0.64, 0.67 | 0.75, 0.79 | 1.9, 1.9 | 2.1, 2.2 |
| Rosigma battlescape 1, 23 steps | 0.67, 0.73 | 0.75, 0.81 | 3.2, 3.3 | 3.9, 3.9 |
| Rosigma battlescape 2, 22 steps | 0.87, 2.09 | 0.96, 2.24 | 3.4, 5.2 | 4.1, 5.9 |

The views are not S14's (0.49 to 1.62 at 640x360 and 1.5 to 5.9 at 3840x2160 without a walk), so only the columns here compare. A frame allocates nothing and asks nothing. One question takes up to 0.02 ms with the classic accuracy; with the realistic one 0.4 to 1.6 ms at a unit and up to 0.23 ms at a tile. The marks take 0.001 ms.

**Tests.** `BattleMapCursorTests` has when the host is asked, Alt's texts, the cursors out of range, the marks, a path that leaves the map and the allocation; `BattleCursorQueryTests` the questions without an answer, that none changes the battle, the hidden unit, the articles, the damage, a skill's action and who falls.
No save's views reach these branches, so tests of their own have them: a fall's arrow, the floor that the tile below makes, the arrow over a unit that floats, the damage lost over the distance, a psi or launch out of range, the sniper's white and the brown of a lost realistic shot, an exposure up to 35%, the classic text with forced fire and the realistic text's red.

**Left out, by owner.** S17: what sets the cursor's type, `Aim`, `Path`, `Waypoints`, `Queries` and `Model.Screen.SelectedUnitId`. Branch 8: the arrows over the craft's tiles in a deployment's preview (`Map.cpp:2059`). Branch 11: the units that the debug mode shows. ADR 0055 has the differences from the reference.

## S16 — `BattlescapeState`'s panel (2026-12-24)

**The screen** (`BattlescapeState.cs`, `BattlescapeState.Panel.cs`) has the reference's surfaces in its order and places, with the map below. Only tests open it. `Refresh` is `updateSoldierInfo`, `toggleKneelButton`, the special, skills and psi buttons and the reserve; `Animate` is `animate` with `blinkHealthBar` and `drawHandsItems`. `HandPanel.Draw` is `drawItem`: the picture by the item's scripts, the rounds
by slot, a medikit's charges, the 2 of a two-handed item, the marks of the reactions and the pulse of a primed grenade. The avatar is a soldier's image, or its layers, over `AvatarBackground`. The tooltips follow `battleTooltips`; a medikit's names whom it would treat. `WarningMessage`, `resize` and the palettes of the enviro effects are whole.

**What the host tells for it.** `BattleUnitInfo` has the name (`SoldierNames`: the stat string or the callsign, as `Soldier::getName`), the string's ID of a unit that is no soldier, and the soldier's look (`BattleSoldierLook`: type, rank, armor and face, for which the client finds the images). `QueryMedikitAim` tells whose side the medikit's target is on, whether it lies on the ground and whether it is the user, and no more.
`BattleOverview.ManaBar` is `_manaBarVisible` (`mana.battleUI`). The rules' projection has the frames of the hands, special buttons and ranks with the mod's offset, an armor's images and layers, and the palettes of the enviro effects (the cache's compiler revision is 85).

**The comparison with the reference** (`PrivateBattleMapTests.ThePanelIsDrawnAsTheReferenceDrawsIt`, no difference). The probe runs the reference's own `BattlescapeState` in the seven saves before the map's views, whose numbers it leaves as they were: `updateSoldierInfo` of nobody and of each of X-COM's units three times, kneeling or not and with random reactions, names and steps of the animation; `drawItem` of each item that they carry, primed or not; twelve steps of the warning's fading;
the 256 colours; and the place and size of every surface, at the start and after a `resize` to a divided 1366x1001. The buttons of the units in sight are left out (S18).

| Save | Panels | Items | Mana's bar |
|---|---|---|---|
| Rosigma autobattle, battlescape 1, battlescape 2 | 37 each | 60 each | yes |
| TFTD battlescape 1, 2 | 31, 31 | 52, 51 | no |
| UFO battlescape, battlescape 2 | 25, 22 | 33, 28 | no |

**Tests.** `BattlescapeStateTests` has when the panel changes and asks, a host that is busy, and what no save shows: the buttons' order, the reserve, the tooltips and the medikit's colours, an avatar's nearest image and its layers, the slots whose rounds are shown, the marks of a mod's own, the chain of palettes, the blinking, the warning's time. `BattlePanelQueryTests` has the names, the look, the medikit's target, the questions without an answer and the mana;
`SoldierNamesTests` the stat strings. About sixty lines were broken on purpose, one by one. Each but one, which changes nothing that is seen (the warning's timer that is not stopped), fails a unit or query test, or, for five (the kneel button and the transparent pixel of TFTD, the last unit button's number, the icons' place and the end of the warning's fading), the comparison with the reference.

**Left out, by owner.** S17: every click and key, `allowButtons` while something plays, `setupCursor`, the centring at the start, the touch buttons' toggling, the levels' number after a change of the view, the debug mode's play of other sides, who calls `ResetPalettes` at the battle's end, the right click on the numbers that turns the names and callsigns over (`setNameDisplay`), `init`'s selection of the next unit when none is selected and its autosave, `showLaunchButton`, and `_map->animate(!isBusy())`: until then `Animate` always draws the map anew. S18: what the buttons of the units in sight show, the night vision, and the palettes' reset by Ctrl and Home. S20: `animate` leaves the hands as they are while a projectile flies. S22: `BattlescapeMessage` with the AI's progress bar, which this slice's scope named: it is drawn by the map in the other side's turn. Branch 5: the music. ADR 0055 has the differences from the reference.

**Size.** About 2,300 changed lines with the probe, over the estimate of 1,300: the tests need a mod of their own, and the host's names and look were not in the plan.

## S17 — `BattlescapeState` takes the game over, first half (2026-12-24)

**The screen in the game.** `BattleUiContext.CreateBattlescape` makes the `BattlescapeState` where the inventory, the briefing's way and a loaded battle opened `BattlescapeClient`, when the application gives the battle's content (`BattleUiContext.Content`, from `CampaignComposition`). Without it (the developer commands, the old client's tests) the old client opens. The palettes of the environment are reset when a battle ends, goes to its next stage or is left (`BattleEnding.Next`, `GameSession.Dispose`).

**Its play** (`BattlescapeState.Play.cs`, `BattlescapeState.Turns.cs`). `BattleViewModel` still sends the commands; the screen has the reference's clicks and keys:

- *The map*: `mapClick`, `primaryAction` and `secondaryAction` with `MapDragScroll`; the thumb buttons; the obstacles of a refused shot; `setupCursor` with the aim and the waypoints.
- *The panel*: every button and its key, `allowButtons`, `oxceSwapDontReselectActions`, the hands with their middle and right buttons, the special weapon, psi, skills and launch buttons, Shift for a selection without centring. A key is read from the options at each press, and goes through the surfaces from the last one added, as `State::handle` does: the skills have the key that they share with the special weapon, and keep it.
- *The menus* (`BattleMenuStates.cs`): `ActionMenuState` for a weapon and for skills (the reference's `SkillMenuState`), and `PrimeGrenadeState`. Each line of a weapon's menu has its own refusal (`BattleAimMenuItem.Reason`), as its ammunition decides too. The medikit, scanner, mind probe, inventory and abort windows are the present ones.
- *The turn*: the events come to the model one beat a step of the application, with the turns' screens, infoboxes, the bug hunt, the end mission question, the autosave before X-COM's screen, and the selection and centring when a turn opens. `BattleSessionFeed.TakeAll` gives this player's batches too.

**What the rules say.** The reference shows a warning when an action stops. `UnitWalkEnded.Result`, `UnitTurned.Result` and the refusals' text keys name it for the unit's own side: time units, energy, and what the reserve is kept for. A priming says the item's `primeActionMessage` or `unprimeActionMessage`.

**Tests.** `BattlescapePlayTests` plays battles through the application, a session and the rules; `BattleMenuStatesTests` has the windows' places, colours and keys; `BattleEventFilterTests` that the other side is not told a result; `PrivateBattleGenerationTests.AGeneratedBattleIsPlayedOnTheBattlescape` goes from a landing to the debriefing with the installation's content. The menu's smoke run (`--sdl-menu-smoke`) loads the battle save, opens a menu, saves and loads quickly (not in an ironman campaign), kneels, ends the turn and aborts in the next. Broken on purpose in a copy, about a hundred places in all; each breaks a test but for five that change nothing a test could see: the guards on a hit's obstacles, on a menu that is no longer on top and on a sixth skill (the host lists five), the selection when the battle opens in another side's turn, and the reserve's warning at a door in a walk (`Tile::openDoor` has asked for the same time units before, so no test reaches it).

**Audit (2026-12-24).** Five High, two Medium, four Low findings, all closed: the layers' key, which did what their button does with `oxceLinks` and nothing in another side's turn; the key that the special weapon and the skills share; the obstacles marked for a shot that its cost or ammunition had stopped; ammunition for water or land alone, which refused at the map instead of at the menu's line; the menu that stayed behind when a resized window moved the panel; a skill without its weapon, now tested; the plan's row of S17b; the owners of the later branches' keys, which name themselves now; the statistics' key, which left an aim; the fuse's value after its window is closed; and an old note.

**Cost.** The whole screen (map and panel, everything drawn again), the median of 200 frames in Release, for the same frame and after an animation step: in Rosigma's saves 1.0 to 1.5 ms at 640x360 and 6.4 to 8.7 ms at 3840x2160, at most 2.9 and 13.6 ms; in `vanilla-ufo` 0.9 to 1.0 and 6.1 to 6.3 ms. Each frame allocates 8 bytes. What an event costs, when the panel asks the host again, is not in it.

**Left out, by owner.** S17b: the next section. S18: the buttons of the units in sight, and the keys of the plan's row. S18b and S19: the steps of a walk, and its cancelling. S19 to S21: the animations, which are one beat each here. S22: the hidden movement's screen and the AI's progress. Branch 4: `UnitInfoState`, `MiniMapState`, `AlienInventoryState`, `ExtendedBattlescapeLinksState`, the briefing again, the hit log and turn diary, the experience list, the melee damage preview and the reload key, which name themselves on the panel, the keys that ready an item or clear the left hand, and the fuse window in the inventory. Branch 5: the choice of the music's track, which names itself too. Branch 10: the Ufopaedia. Branch 11: the debug mode's play of the other sides.

## S17b — The rest of `BattlescapeState`'s play (2026-12-24)

**The ways of moving** (`BattlescapeState.Walk.cs`). With the option `strafe` Ctrl, Alt or both with a click run, strafe or sneak. The client says which keys are held and the host decides, as `primaryAction` does: `BattleMoveType.RunOrStrafe` (Ctrl) is a run over more than one step and else a strafe, and what the armor does not allow is a normal walk (it was refused before). `TurnUnit.Turret` is Ctrl with the right button: a turret turns alone, for one time unit an eighth. `TurnUnit.Aiming` is a turn during an aim, which only the touched right button reaches: the turret alone too, without the reserve, the door or a stop at a new sighting. It ends the aim of a throw or a launch as `popState` does, unless it could not be paid or a skill's choice had left a result. A move up or down goes on with the way of moving of the last click and its `ignoreSpottedEnemies` (`_currentActions`).

**The path's preview.** With `battleNewPreviewPath` the first click shows `QueryPath` on the map and the same click with the same keys walks it. Of a path into the unknown the host tells the steps before the first unknown tile and the direction in which it goes on (`BattlePathView.GoesOn`). It follows a kneel, a reserve and whatever else happens (`refreshPath`), and goes with what ends an action (`removePreview`): the right or middle button, which then do nothing more to an aim, a selection, a hand, the inventory, the statistics, a skill, a move up or down (also one that cannot be paid) and the turn's end. `traceAI` shows no path by itself (`UiOptions.PreviewsWalks`).

**The others.** `battleConfirmFireMode`: a first click marks the tile, a second on it fires, the right button takes the mark away before the aim, and a spray does not fire by itself at its last waypoint; a mind probe and the psi actions ask for no second click. The right click on the numbers sends `SetNameDisplay` (`NameDisplayChanged`, `BattleOverview.NamesShown`): the reference saves it with the battle (`nameDisplay`), so it is the whole battle's, and any player of X-COM's side sets it with a unit of theirs in X-COM's turn. Ctrl and F name the wounded parts. The touch buttons stand for the keys and mouse buttons where the reference asks for them (`considerTouchButtons`), also for the keys of the next unit, the hands and the special weapon, go at the turn's end and come back with the next.

**Tests.** `BattlescapePlayTests.Walk.cs` through the application, a session and the rules; `BattleWalkTests`, `BattleTurnKneelTests` and `BattleClientCombatTests` for the rules. Fifty-odd deliberate faults, one for each branch, fail a test but one that changes nothing: `RemovePreview` at the click on another unit, which `FollowPreview` would do too.

**Left out.** The window in which a player turns the touch buttons on or off is `ExtendedBattlescapeLinksState` (branch 4), which calls `ShowTouchButtons`; until then the option in `options.cfg` alone shows them.

## S18 — The unit buttons, night vision and the remaining keys (2026-12-24)

**The buttons** (`BattlescapeState.Sight.cs`). At most ten, in the order of `updateSoldierInfo`: the enemies that the selected unit sees itself (a blinking red), those that others see (`squadsightUnits`), the wounded (`woundedUnits`; with `oxceShowBurningAsWounded` also those on fire), and those about to pass out (`passingOutUnits`): the unconscious that lose health, then the standing with a stun level of three quarters of their health. `BattleUnitInfo` has the lists.
A click or its key (`keyBattleCenterEnemy1` to `10`) goes to the unit or to who carries it, also while the host thinks. The right button, touched or real, selects the unit that sees the target and has the most of its time units left, ends an aim and centres whether Shift is held or not; when nobody sees the target nothing changes. The buttons keep their clicks and keys from what is below them.

**The vision** (`Map.Vision.cs`). `keyNightVisionToggle` turns the night vision on and off, and `keyNightVisionHold` turns the choice round while it is held; it fades by a shade every 23 ms (`fadeShade`) in the colour of `oxceNightVisionColor`. Ctrl and End goes through the brightness' three modes. Each of the two ends the other. A battle darker than `oxceAutoNightVisionThreshold` opens with the night vision, unless its environment has `ignoreAutoNightVisionUserSetting`. Each step invalidates the map, so it shows at once.
What is kept is as `persistToggles` has it: `toggleNightVision` by `oxceToggleNightVisionType` (1) and `toggleBrightness` by `oxceToggleBrightnessType` (0), each with the battle (1), the campaign (2, new in `CampaignSnapshot`) or nowhere. The client sends `KeepMapVision` at once, also while another side's turn is shown; a choice made while the host still thinks through that turn goes when it has done, before the turn's autosave is asked for. After new options the vision, the levels shown and the environment's palettes start as on a new screen (`RestartView`).

**The keys.** `keyBattlePersonalLighting` (`SetPersonalLight`), Alt and C (`MarkUnit`: the marker is saved, and as in the reference nothing draws it), Ctrl, Shift and Del (`ClearAllTimeUnits`), Ctrl and C (one level alone), Ctrl and S (the quick mode of the side on turn), Ctrl and Home (the game's own palettes). Ctrl with C, S, Home and End work in another side's turn and do not end what is played. Each command names a unit of the sender's slot and is taken in X-COM's turn only; the host refuses a brightness or a tile that does not exist.

**Tests.** `BattlescapePlayTests.Sight.cs` through the application, a session and the rules; `BattlescapeStateTests` for the buttons' colours and the fade; `BattleLightingTests` for where the vision is kept. Seventy-odd deliberate faults each fail a test: 52 of the first round, which did not reach every branch, and 20 for what the audit found. The buttons are also compared with the reference's own `BattlescapeState`: `battle_map_probe.cpp` now calls `blinkVisibleUnitButtons` after each `updateSoldierInfo` and records the count of the buttons, the first one's colour and the hash of them all; the 108 states of Rosigma's three saves (7 or 9 buttons) have no difference, and the other saves show none.

**Cost.** None that shows. The audit ran `vanilla-ufo/battlescape 2.sav` at 3840x2160 with S18 and without it, eight times each in turn, 3,000 frames a case (Release): the medians are 4.8 to 5.6 ms with it and 4.9 to 5.7 without, and one pair of runs of Rosigma shows no difference either. 8 bytes a frame, as before. A run's median moves by over 10 %, so the figures of 200 frames, S17's too, do not tell such a difference.

**Left out, by owner.** S19: what the quick mode speeds up; until then a walk shows a step at each step of the application. Branch 5: Ctrl and X, which mutes the units' response sounds. Branch 11: the debug mode's keys.

## S18b — The walk step by step (2026-12-25)

**The rules.** `WalkUnit.StepLimit` ends a walk once it has taken so many steps, each with all that it starts. The walk then stops with `BattleWalkStop.StepLimit`, and `UnitWalkEnded.Rest` has the way of moving and the directions that are left, for the player of the unit alone (`BattleWalkRest.PlayerSlot`; the other players of the side get null).
The next command has them as `Move`, `Route` and `KeepsFacing` (a strafe to the next tile that goes a longer way round), with the same `Target` and `IgnoreSpottedEnemies`: the unit follows the route without a new plan (`BattlePathfinder.Resume`), its turns are free, and what stops it is told as the end of the walk, never as a refusal. An empty `Route` is the cancelled walk's end. [ADR 0055](decisions/0055-battle-map.md) ("A walk is cancelled between its steps") has the steps that stay in one command, and why.
Without a limit nothing of a walk has changed, and nothing sends one yet: the client is S19's.

**Tests.** `BattleWalkStepsTests` walks 32 arenas twice, whole and a step a command, and compares the battle's save, what no save holds (what each unit saw, the tiles' visibility counts and light), the random numbers and every event; the reactions that wait, the fall and the jump each have an arena. Others cancel a walk after two steps and compare it with the walk to that tile, follow a route against a new wall, walk a route of 240 cheap steps, cancel a strafe that goes the long way round, and tell the rest to three viewers. Twenty-one deliberate faults, one for each branch, each fail a test.

**Left out.** `MoveUnitUpDown` has no limit: its move is one step.

## S19 — The sequencer and the units' steps (2026-12-25)

**The sequencer.** `BattleAnimator` plays one event of the batch at a time over the client's model, one call of `BattlescapeState::handleState` at each tick of its timer, whose interval is the side's speed (`UiOptions.PlayerSpeed`, `AlienSpeed`), or none for a unit off the screen. `BattlescapeState.Turns.cs` gives it the events, applies each when it ends and shows what follows in the same call.
A step takes a call to start from rest and eight more (sixteen on a diagonal), and the next one starts in the call that ended it. The unit changes its tile in the middle, a large unit where `keepWalking` has it; a step off the screen's edge takes two calls. The step sounds, the breath, the walker's level and the camera on an enemy off the screen come with their calls. A turn takes a call an eighth, in a walk one more to look, and a fall eight a level.
A swinging door opens in the call that starts the step; a UFO's holds any step that goes through it until its frames have run, whoever opened it (`Map.IsDoorOpening`, with the rules' own `BattleDoorChecks`). A kneel is shown at once. Turns that the reference makes in one call are marked (`UnitTurned.AtOnce`).

**The player's walk** goes out a step a command (`StepLimit` 1) and the next step is sent when the last one has been shown. The right button ends it after the step, but not while the unit turns before its first one; any other press shows and sends all the rest at once. A command that opens a UFO's door ends before the step through it, and the next goes out when the door is open, so the click keeps the unit outside. While the host is busy with another player's end of the turn the next step waits, and the walk ends when the side changes. The panel keeps the numbers of what was shown. [ADR 0055](decisions/0055-battle-map.md) has the differences.

**Tests.** `BattlescapePlayTests.Steps.cs` has the calls of each animation, the poses, sounds, doors, speeds, the commands of a walk and its cancelling; after each the model is compared with what the host tells. The host's side of `AtOnce` is in the tests of each kind of turn. The deliberate faults of the audit's findings each fail a test there: the doors, the edge of the screen, the drawing at each call, and what the client remembers of a walk between its steps, at its end and over a turn.

**Left out, by owner.** The sounds are told (`BattleUiContext.PlaySound`) and played by branch 5. Branch 11: in the debug mode, a unit that no one sees at full pace.

## S20 — Projectiles (2026-12-25)

**The flight.** `UnitFired` is an animation of the sequencer (`BattleAnimator.Flight`), a call every 16 milliseconds whatever the units' speeds. The call that begins it makes the `Projectile`, plays the shot's sound, raises the weapon, lets go of a map that is dragged and stops the pulsing obstacles; each further one moves it by
`BattleProjectileLook.SpeedAt` of `battleFireSpeed` and `battleThrownSpeed`, and the one that finds it at the end plays the sound of a throw's landing. A shotgun's first pellet is at its end at once. The next shot of a burst, or leg of a launch, leaves a call later. A press skips to the end and centres on it if the screen does not show it.
The host tells two things more: the types of the weapon and its ammunition, for the vapour's scripts, and whether a shot is the action's last (`IsLast`), after which the unit lowers its weapon.

**The drawing** (`Map.Projectile.cs`) is that of `Map::drawTerrain`: the 35 particles of a bullet, each after its shadow and in the order that the look says, or the thrown item in its tile's shade; what covers them is told by the host voxel by voxel. The camera takes the projectile's level and jumps by a screen when it leaves, or glides with it (`battleSmoothCamera`); not with Alt held or
`followProjectiles: false`. The vapour (`VaporClouds.cs`) is a cloud of particles that the mod's scripts start at each voxel, moved by the client's own draws at each step of the map's animation and drawn over the tile's back before the unit and over its front after the smoke. Neither a frame with both nor a move of the projectile allocates, but for the lists' growth and what a mod's script does.

**Tests.** `BattleMapTerrainTests.Projectile.cs` compares whole frames with the sprites and tints they are made of; `BattlescapePlayTests.Shots.cs` counts the calls of each flight and compares the end of real shots and throws with the host; `BattleProjectileEventTests` and `BattleLaunchTests` have the host's side.

**Left out, by owner.** S21: the explosion at the end, before the weapon is lowered; the camera's way back after a shot; the hits of a shotgun's other pellets. S22: the time that an unseen shot takes. Branch 5 plays the sounds. Branch 11: the line that tells a roll of the realistic accuracy.

## S21 — Explosions, attacks and deaths (2026-12-25)

**The impact** (`BattleAnimator.Impact`). `AttackLanded`, `BattleExploded`, a blow and a psi attack show the sprites of `ExplosionBState` (`Explosion`, `Map.Explosions.cs`), a frame a call: a hit's of `SMOKE.PCK`, a blow's or mind's of `HIT.PCK`, a blast's many of `X1.PCK`, scattered by the client's own draws and begun one after the other. The interval is the rules' own. What the impact did, a shotgun's other pellets and the infobox of a psi attack are there from its first call (`BattlescapeState.ShowEffects`), as the reference has worked it all out in `init`; further blasts, deaths and falls come after it. One on a tile that the side does not see is heard alone; a blow that nobody sees keeps its second sound for the time of the default animation.

**Around it.** The camera goes to a blast that it follows (`followProjectiles`, Alt) or that another blast set off, to a hit's level, and to a unit of X-COM's that is struck by hand or mind on the aliens' turn. It comes back when all that the attack did is shown, before each further shot of a burst (also when a victim's infobox was open since the last), after the player's own attacks and after reactions, not after the AI's own or a panicking unit's (`BattleAction::cameraPosition`). The weapon goes down with the last shot's impact, or at the flight's end when the shot left the map; a blow has it up while it is shown. The next blow or shot begins a call later. `Map::setBlastFlash` turns the flash of a big blast off whatever is asked, so there is none.

**Deaths and stuns** (`BattleAnimator.Collapse`). A unit turns by eighths to the third direction every 33 ms, cries, collapses a frame every 100 ms, and its body lies there for two calls more. The damage that was too much burns the unit from the hit on (`UnitHit.Burn`), also while it turns, and more with each frame (`UnitCollapsed.Burn`).
What a blast took is out at once and no longer drawn (`UnitSprite::draw` returns for a unit that is out). The blasts that it set off come next, and only then has each victim, the last found first, its three calls with its cry, its body from the first on, and its infobox. `UnitDied` and `UnitKnockedOut` stand where the casualties are found, `UnitCollapsed` where a unit's state runs. A panic has nothing to see but its infobox and its shots.

**The infobox of a psi attack** (`PsiAttackNoticed`, `psiAttackMessage`), which no phase had ported: X-COM's viewers alone get it.

**Tests.** `BattlescapePlayTests.Attacks.cs` counts the calls and follows the camera, weapon and sounds, and compares the end of real shots with the host; `BattleMapTerrainTests.Explosions.cs` compares whole frames; `BattlePsiTests`, `BattleEffectEventTests` and `BattleEventFilterTests` have the host's side. Deliberate faults in the client's sequencer and in the host's new events, among them those that the audit found without a test, each fail a test.

**Known difference** (audit L1). An impact without an animation takes a call of 50 ms, also where the item's `explosionSpeed` says another interval: the event has no place for it without a look.

**Left out, by owner.** Branch 5 plays the sounds.

## S21b — The sounds that no event had (2026-12-25)

**Who hears them.** The reference plays them for whoever sits at the screen, so what an alien does is heard by X-COM, and what only X-COM's player does is X-COM's.
- A medikit's `hitSound` (`MedikitUsed.Sound`) has no place. The AI's own use plays it too (`TileEngine::medikitUse`), so a side that does not see the user gets the sound alone (`BattleSoundHeard`), as for any other act that S6 masks.
- A mind probe's `hitSound` (`MindProbed.Sound`) comes from the target's tile, and `primeSound` and `unprimeSound` (`ItemPrimed.Sound`, `ItemUnprimed.Sound`, from the menu or a skill; not from the inventory) have no place. Only a player's own action plays them, so they stay with their events, which only the user's side gets.
- `aggroSound` (`UnitCried`) is heard before the walk or blow of a unit that charges, once from the unit's first action until its turn comes round again (`_playedAggroSound`). A side that sees the unit hears it from its place, any other the sound alone.

**No place for what is not seen in the AI's turn.** The reference has its camera on the AI's unit then, so its sounds come from about the middle; the port's camera stays, and the column would tell where the unit is. So in a turn that the AI plays the filter takes the place from every sound of something that the side does not see (`BattleEventStamp.AiPlays`, `Viewing.FromUnseen`), S6's doors, hits, blows, deaths and shots too. On X-COM's turn they keep it, and so do a hit and a landing out of sight when the side sees who fired. What an unseen unit hits far away the reference hears from its side, the port from the middle (ADR 0055).

A medikit is heard when it is used, in its window (`MedikitState`), and not again when the battlescape shows what it did.
## S22 — The other side's turn (2026-12-25)

**What the host tells.** `AiUnitSelected` has the unit that the AI is at, -1 for one that the side does not see, the progress of `BattlescapeGame::think`, and whether the camera goes there. It comes when a side's turn begins that no player plays, at each selection (before an idle unit's last turn, as `handleAI` selects first), when the last unit is done, and when the progress changed.
A unit that comes into sight later is told by `BattleSightChanged.AiUnitId`. Of what a side does not see it is told the time: `UnitFired.Gaps` and `Unseen` for the voxels of a flight, `BattleSoundHeard.Time` for an impact, a blow or a death, which now comes without a sound too.

**The message** (`Map.Hidden.cs`, `BattlescapeMessage`). `Map.IsHidden` has `Map::draw`'s conditions; the unit that dies is `Map.UnitDying`, for one of the player's side that turns and collapses. The message is also there while the host thinks (`Map.Thinking`, from `IBattlePlayerQueries.QueryRunProgress`, whose `Percent` is new). `oxceDisableThinkingProgressBar` takes the bar away at once.

**The turn.** Each selection or progress that shows takes a frame of the application, as each `think` does. The camera goes to the AI's next unit when it is seen, after the way back from a reaction, and to one that comes into sight off the screen, once what plays is over (`BattleAnimator.ShowAiUnit`). A flight, impact and death out of sight run as the seen ones do, call for call (`BattleAnimator.Unseen`, `Projectile.IsSeen`); a shotgun's pellets that hit in sight show with a first one that does not, to their end; a blow or a mind's attack of which only a unit is seen takes its time as well (`UnitMeleeAttacked.Time`, `UnitPsiAttacked.Time`). Any press goes on to the next window (an infobox at its step, the next turn's screen), as decided in ADR 0055, "Another side's turn", which has the differences.

**Tests.** `BattleAiUnitEventTests` has the host's side with the sounds, `BattleEventFilterTests` what each side is told, `BattlescapePlayTests.Hidden.cs` the turn on the screen, also while the host thinks, and `BattleMapTerrainTests.Hidden.cs` the message's pixels and a bullet through the dark. Eighty-odd deliberate faults on both sides each fail a test, but one: the eighths of a unit that is out already, which faces the third direction anyway.
`--sdl-menu-smoke` now fails when the turn of the other sides never showed the message. It stops after 200 seconds without progress of its battle (what it shows, and how far the host is), the menus having 200 in all, and after 30 minutes in any case (`SmokeLimit`), as a turn of Rosigma's takes minutes.

**Left out, by owner.** Branch 5 plays the sounds, with panic's. Branch 11: the debug mode, in which nothing is hidden.

## S23 — The end of the old client (2026-12-25)

**Gone.** `BattlescapeClient`, `BattleReplay`, `BattleCamera` and `BattleTurnPlan` with their drawing, the panel's flat colours, the `PORT_REPLAY_*` lines and `battle.cancel-walk-unsupported`. What the screen used of them has its own place: `BattleInfobox.Of` (the texts of the infoboxes), `BattleTurnNotice` (its own file), the refusal codes of later branches in `BattlescapeState`.
`BattleViewModel` holds the player's commands, selection and aim, and no camera any more: `ViewLevel` is what the map's camera shows, set before each command. A battle's client always has the battle's `Content`; the tests make theirs with `BattleScreenMods`. `BattleSessionFeed.Take` is the batches of all players, `IsOwn` tells which are this client's.

**The tests.** The records of earlier slices and phases name classes that were renamed or are gone:

| Then | Now |
|---|---|
| `BattleClientCombatTests`, `BattleClientItemUseTests`, `BattleClientMovementTests` | `BattleModelCombatTests`, `BattleModelItemUseTests`, `BattleModelMovementTests`: the commands through `BattleViewModel` and the rules; the windows and clicks in `BattlescapePlayTests` (`Items.cs` is new) |
| `BattleClientTurnTests`, `BattleEndClientTests` | `BattleTurnScreenTests`, `BattleEndScreenTests`, on `BattlescapeState` |
| The replay's lines and frames, the flat drawing, its sprites' diagnostics | Gone with them; the animations are tested in `BattlescapePlayTests`, the drawing in the `BattleMap*Tests` and `PrivateBattleMapTests` |

The private battles (`PrivateBattleGenerationTests`, `PrivateBattleSaveTests`) open the screen with the installation's own content.

**The options.** Each battlescape option of the catalogue is read, or has an owner:

| Options | Owner |
|---|---|
| Scrolling, speeds, previews, tooltips, night vision, brightness, fog of war, the accuracy on the cursor, `battleHairBleach`, `battleSmoothCamera`, the thumb and touch buttons, the hidden movement's, the keys but those below | Applied (S7 to S22), and read again when they change (`UiOptions.Revision`); `battleHairBleach` when the game loads, as in the reference |
| The rules' (`BattleOptions`), but `autoCombat` | Applied since Phase 7; `battleInstantGrenade`, `weaponSelfDestruction` and `instantPrime` since branch 4 S3 |
| `autoCombat` and the `autoCombat*` (since branch 4 S18 and S19), `keyAIList`, `keyToggleAutoPlay` (S19); the inventory's options and keys (`oxceInventory*`, `keyInv*`, `keyInventory*`, `oxceSmartCtrlEquip`, `oxceDisableInventoryTuCost`, `oxcePersonalLayoutIncludingArmor`, `showMoreStatsInInventoryView`, the quick search's); `keyReady*`, `keyClearLeftHand`; `oxceDisableAlienInventory`, `oxceDisableHitLog`, `oxceFatFingerLinks`, `oxceLinksDisableTextEdit`, `oxceReplaceNotesLink`, `oxceMaxEquipmentLayoutTemplates` | Branch 4, applied, but for the next two rows ([its S20](battle-screens-inventory-status.md#s20--the-old-screens-the-options-the-acceptance-2026-12-27) has the tests) |
| `keyInventoryArmor` with no item held, `keyInventoryAvatar` (they need a base), `keyInventoryDiaryLight` (named by its code) | Branch 8; with an item held `keyInventoryArmor` drops it by `oxceInventoryDropItemOverPaperdoll` since branch 4 |
| `autoCombatDefaultRemain` | None: no unit has no side, so the reference's branch for it is never taken |
| `oxcePlayBriefingMusicDuringEquipment`, `oxceEnableUnitResponseSounds` | Branch 5 |
| `soldierDiaries` | Branch 8 |
| `oxceAutoSell` | Branch 9 |
| `oxceDisableStatsForNerds` | Branch 10 |
| `keyBattleVoxelView` (named by its code), `oxceFirstPersonViewFisheyeProjection`, the display of the accuracy's rolls, `traceAI`'s markers | Branch 11 |
| `touchEnabled` | None: not ported (ADR 0051) |

**The acceptance.** `PrivateBattleScreenPlayTests` plays a UFO, a TFTD and a Rosigma battle for two turns through a session, with the screen open: a walk, shots, grenades thrown at walls that go off at the turn's end, deaths, the aliens' turns, and the save, which opens again. Only the end of the turn is a key press; the walk and the priming go through `BattleViewModel`, and the shots and throws are commands sent to the session (the clicks for them are tested in `BattlescapePlayTests`). After each command and turn all is shown and drawn, and the model is the host's next view. The walls that went: 3, 10 and 1; the dead: 1, 7 and 16. The TFTD save's soldiers have only their craft's hull in reach, which nothing breaks, so the test puts a few of the map's own weakest walls around them first.
The rest of the list: the presentation scripts run without an unbound name in `PrivatePresentationScriptTests`; what each side is told in `BattleEventFilterTests` and `BattleAcceptanceTurns`; the cancelled walk and the turn after a mind control in `BattlescapePlayTests` and `BattleEndTurnTests`; the screen inventory has `BattlescapeState` as ported and the ten animation states as steps of the sequencer (ADR 0050).

**The cost** (Release, 3,000 frames a case, the map redrawn whole in each, on the level of the selected unit and with all levels shown; half of the cases also move the map's animation on). The budget is a sixtieth of a second, 16.7 ms. Milliseconds, the worst of the four cases:

| Battle | 640x360: median, 99th percentile, slowest | 3840x2160: median, 99th percentile, slowest |
|---|---|---|
| `vanilla-ufo/battlescape 2.sav`, 40x40x4 | 0.7, 1.2, 1.5 | 5.1, 8.2, 9.4 |
| Rosigma's `battlescape 1.sav`, 60x60x8 | 1.6, 2.3, 3.0 | 7.9, 12.9, 14.1 |
| Rosigma's `battlescape 2.sav`, 60x60x8 | 2.1, 3.3, 4.5 | 10.2, 16.7, 18.4 |

At the battlescape's scale of 640x360 a frame takes a quarter of the budget at most. At the largest base, a 3840x2160 screen drawn unscaled, the median stays within it too, and only about one frame in a hundred of the last battle with all eight levels shown and animated goes over. The drawing is therefore not changed. 8 bytes a frame are allocated, as before.

## S24 — The branch audit (2026-12-25)

**Audit B** (the events of S3b to S5): 2 High, 1 Medium, 2 Low, all closed.

- `EndTurn` and `AbortMission` take any unit of the sender's on the side on turn, also one that is out: with the last unit of a side dead, or the first of the list dead and none selected, nobody could end the turn or abort. Whose the unit is stays the session's check, and whose turn it is the rules'.
- A script's `flashMessage` and `flashLongMessage` are shown on the panel (`BattlescapeState.ShowInfobox`), also with an impact.
- A unit held by mind control counts for its own player's view (`BattleUnitController.Home`): a player whose last unit is taken is told of the aliens' turn as far as its side saw it.
- Documents: `UnitSpawned` has no reader in the client (ADR 0055), and three things "left for S8" that S8 did.

**Review of B's fixes:** 2 Low. The text of `battle.selection-unit-unknown` no longer asks for a live unit; `WatchSight` watches the side that a held unit without a `HomeController` goes back to, as `PrepareNewTurn` does.

**Audit A** (S1 to S3): 1 Medium, 4 Low, all closed.

- A failure before the command itself runs, when the sight's watch is set up, faults the battle too (`BattleRuntime.Guard`).
- `UnitOpensDoor` returns the attempt and no refusal, which it never had; `TileShade` is a helper of the tests.
- `Tile::getLastExplored`'s 0 for a turn to come (`BattleMap.LastExplored` with the turn), which only an edited save has.
- Documents: `Visible`, the UFO door's frame and the change counter's exceptions.

**Audit C** (S6, S7): 1 Medium, 2 Low, all closed.

- A sprite or sound index that names a mod which is not loaded stops the load (`ResolvedResourceCatalog.IndexOffset`); it was the first mod's before. ADR 0039 has what stays unchecked.
- An armor of `deathFrames: 0` collapses in one frame (ADR 0055); it stopped the battle before.
- The inventory's and the reload's sounds have a row in the plan (branch 4).

**Audit D** (S8, S9, the application): 2 High, 2 Medium, all closed.

- A battle save whose pictures or terrain sets are missing shows "load unsuccessful" over the main menu, and the game goes on (`GameApplication.LoadCampaign`, `GameSession.LoadBattleTerrains`).
- The extended links switched over a running battle are drawn or taken off at once (`BattlescapeState.ShowLinks`); without them the icon in their place is drawn again.
- `Take` runs when the player's turn opens and logs what no event told (`BattlescapeState.CompareModel`, `OXCE-UI-0002`). Every test that plays on the screen and the three private battles fail on a line in that log.
- Comments of `Map` and `OptionsBattlescapeState` that were of an earlier slice.

**Audit E** (S10, S11): 1 High, closed. What flies over a tile with nothing to show was drawn black; it has the shade that the side was told (`Map.DrawTile`), in the fog of war too.

**Audit F** (S12, S13): 3 High, 2 Low, all closed; no private mod shows one of them.

- `Tile.getShade` and `BattleUnit.getTileShade` read the shade of a tile that has no view.
- `getSelectedUnit` in another side's turn is the unit that the AI plays (`IBattleScriptScene.SelectedUnitId`), or null.
- A unit is `BattleMotion.Turning` while it turns, alone or in a walk. The finding's part on the collapse was wrong: the reference's dying unit stands after each eighth (ADR 0055).
- `getAnimFrame` follows the map's animation; the panel and the map share one script scene.

**Audit G** (S14, S15): 1 Medium, 2 Low, all closed. The plan's row for branch 4 has only the inventory's drop target left. `AimAt` counts a unit that the viewer's side is shown; it answers on X-COM's turn only, so no player could see the difference yet. The cursor's own obstacles are a recorded difference (ADR 0055).

**Audit H** (S16, S17b): 1 High, 2 Low, all closed. The right button on "next and stop" with nobody to go back to ended the whole aim. It now does what a right click on the map below does, which takes back one waypoint, mark, aim or preview. (The finding expected the aim to stay; `BattlescapeState::mapClick` gets the click too.) The comment of `OptionsBattlescapeState` was closed with audit D.

**Audit I** (S17, S18): 2 High, 1 Low, all closed.

- Ctrl, Alt and Shift alone, which a keyboard sends as presses, no longer end what is shown, so the quick mode and the view's keys work in the aliens' turn; a notch of the wheel changes the level there, and does nothing in the player's own action.
- A soldier that flees in panic warns of no missing energy or time units.
- A walk whose unit the reserve keeps from standing up says that time units lack.

**Audit J** (S18b to S20): 1 High, 2 Low, all closed. A vapour script's distances count the way that the side did not see before the first voxel and after the last. That no vapour is left out of sight is recorded (ADR 0055), and the refusal of a wrong rest of a walk names the enemies seen.

**Audit K** (S21, S22): 2 High, 1 Low, all closed. The unit that a dead one becomes is there two calls before the collapse ends (`BattlescapeState.BecomesAnother`), but one that a weapon spawns still waits for the impact. The map is hidden as soon as the AI's unit is out. Every X-COM unit that dies in the aliens' turn is shown (ADR 0055).

**Audit L** (the branch across its slices): 1 Medium, 3 Low, all closed: the saves matrix has the campaign's night vision and brightness as owned, ADR 0051 and the platforms matrix no longer call the touch buttons' option unread, and ADR 0055 lists the events that the battlescape does not read. The old client's key `g`, which marked the tiles in reach, went with S23; the reference has none. `QueryReachable` stays for the tests and the oracle.

**Review of the fixes of A, C and D:** 3 Low, all closed. The refusal of an unknown mod names the index as the rules have it, an index with an empty `mod` is refused when it is read, and the log says that the save, not its battle, could not be shown.

**Review of the fixes of E to L:** 0 High, 0 Medium, 3 Low, all closed. `getSelectedUnit` is null as soon as the AI's unit is out, by the same condition as the map's hiding (`BattlePresentationModel.AiUnit`); a test's comment names `_playerPanicHandled`; and the documents' index has the records of branches 2 and 3.

## The first battle by hand (2026-12-25)

The maintainer played the vanilla UFO battle in a window: the scrolling, the projectiles and the deaths are good. Two faults, both closed:

- The lines of the action menu were empty until the pointer had been over them: `ActionMenuItem::setAction` asks for the drawing, which the port's constructor did not (`ActionMenuItem.SetTexts`).
- An auto shot took its time units and turned the soldier, and no shot was seen. The host spends them only once a projectile leaves, as the reference does. The likely cause is that any press while the soldier turned ended all that the action had still to show; the player's own actions now take presses as the reference does (`BattlescapeState.PlaysOwn`, ADR 0055), and what another side or player does can still be skipped.

After it the maintainer asked for a choice of what a press does while others play: nothing, the quick mode or the skip, with the quick mode as the default (`portOthersPlayPress`, the port's first option of its own; `BattlescapeState.PressWhileOthersPlay`, `BattleAnimator.Hurries`, `BattlescapePlayTests.Press.cs`). A soldier that panics as the turn opens counts as others there (`Heard.Ordered`).

A hedge that ends abruptly where two of its pieces were destroyed is the terrain's own: object 18 of `CULTIVAT` becomes 33.

## Left to build on

From branch 1 (its [status record](presentation-foundation-status.md#next) has the details) and branch 2 ([its
own](menus-saves-options-status.md#left-to-build-on)):

- **S1:** `BattleScenario` for a battle test's setup; `BattleState.Changes` to ask whether anything was written between two
  points;
  `CampaignState.ScriptTags` for the content's tags.
- **S2:** `BattleField` for every change of a tile and of what a side sees; `BattleFieldTests`' `World` for a field without a battle.
- **S3:** `BattleEvents`' `settle` callback, which places joined events before the next one;
  `BattleField.Knows` for an item's audience (S4); `BattleSideModel`, to which each slice adds what its events carry and
  from which S8's client model can start; `BattleTestSupport.Actions` for a test that means only what was done.
- **S4:** `ShownItems`, the one place that says which items a side is shown, and `QueryItems`; `BattleSideFollower` (tests: a command or rule followed for both sides); a stamp lives as long as its event, so an event can be filtered later from its original.
- **S4b:** `BattleUnitView` with `Values`, `Fire` and the hands, `SetShown` for any further value of a unit that a side is shown (S8), `RaiseFreeTurn` for a turn that costs nothing.
- **S5:** `RuntimeItemPresentation` for every item animation and sound; `BattleEventAudience.Viewing.KnownPath` masks any list with an entry for each voxel.
- **S6:** `BattleSoundHeard` for a sound without a place on the map, `RuntimeArmorPresentation` for the units' sheets (S7, S13); `BattleState.SoundAt` and `DrawSound` for a further sound.
- **S8:** `BattlePresentationModel` for all that is drawn (`Map.Model`). `ScreenContext.Diagnostics` (S24) for what a screen has to tell the log; `BattlescapePlayTests.Playing.Reported` is empty at the end of a test, unless it calls `Hear`.
- **Host and stack (S9, S17):** `ScreenApp`, `ScreenCompositor`, `LegacyLoopState`, `Display.UpdateBattlescapeScale`,
  `GameApplication` (`ShowCampaign`, `OpenMenu`), `GameSession`, `CampaignComposition` (`AttachLocal`, `UseOptions`).
- **S9:** `BattleUiContext.Screens` (`BattleScreens`): `Push` and `Replace` for a state or a 640x400 screen, `Top`, `UseBattlescapeBase`; `BattleUiContext.Layer`, the application's context.
  `maximizeInfoScreens` is still to come in the screens that the port lacks (`MiniMapState`, `AlienInventoryState`: branch 4; `UnitInfoState` has it), which call
  `OpenInfoScreen` and `CloseInfoScreen` as the present ones do. `BattleScreensInput` (tests) drives the stack; `ScreenHarness.BattleLayer` makes its application.
- **The battle's client (S9, S16 to S23):** `BattleUiContext` (`HideUnseenPanics`, `Menu`, `Feed`, `Content`), `BattleViewModel` (commands, selection, aim, the end turn's run; `ViewLevel` before a command that needs a level),
  `BattleInfobox`, `BattleTurnNotice`, `BattleOverview.Depth` and `MapBackgroundColor`.
- **Events and queries (S3 to S8):** `BattleEventAudience`, `BattleEvents`, `BattleEventFilterTests`,
  `IBattleViewQuery`, `BattleAimQueries`.
- **Widgets and input (S16 to S18):** `BattlescapeButton` (`InitSurfaces`), `Bar`, `NumberText`,
  `ToggleTextButton`, `ProgressBar`, `UiOptions`' wheel and drag-scroll options, `KeyBindings`, `ScreenContext`
  (`HeldButtons`, `Modifiers`, `WarpMouse`, `CursorPosition`, `InitCursor`), `ScreenState.SetPaletteByDepth`.
- **S10:** `Map` (`Model`, `Camera`, `SelectorPosition`, `SetCursorType`, `Resize`, `Arrow`, `Projectiles`, `SoundAngle`); `MapDragScroll`, which S17's screen calls: `Press` only when the pointer is not over the panel, `Click` before the right click `Handled` after the surfaces and `In` for `mapIn` (the map's `OnMouseIn`), and gives it `setupCursor`;
  `MapDragScroll.Clear` is `clearMouseScrollingState`, which a new turn's screen calls (`NextTurnState.cpp:217`, S17), as do a shot (S20) and a melee attack (S21);
  `Map.Resize` (S16) takes `Display.BaseWidth` and `BaseHeight` as they were before `BattlescapeState::resize` changes them;
  `Camera.StopKeyScrolling` for the end turn button. `BattleMapTests.MapState` shows the hooks.
- **S7:** `GameContent.BattleSprites` for all that the battle draws with: `Set(name).Frame(index)` with the index that the rules' projection gives, `Terrain`, `Surface`, `Transparencies`; `ReleaseTerrains` when a battle ends (`GeoscapeClientSetup.BattleEnded`, S9);
  `RuntimeSurfaceSetTests.TwoMods` for a test with an add-on.
- **S11:** `Map.Terrain.cs`' `DrawTile` for what is drawn between the parts; `Animate`, `NightVisionColor` and `NightVisionFade`, which `Map.Vision.cs` sets;
  `BattleSprites.TerrainObject`, `FloorItem`, `SmokeFrame`; `RuntimeBattleLook` for any further rule that a sprite needs; `BattleDarkTerrain`, whose item's sprite is the rule's, without a script. `PrivateBattleMapTests` with `battle_map_probe.cpp` compares units and items too. A change of the probe, its script or the oracle's probe needs a new capture.
- **S12:** `GameContent.BattleScripts` and its `Over(Map.Model)`; `Map.Model.Screen` for the keys, night vision and selected unit, `SetMotion` for a unit's animation; `BattlePixelColors[source, destination]`, where 0 as the source is never asked; `BattleScriptFields` for a binding that a mod may need;
  `BattleLiveScripts` (tests) for what a program says over the live battle.
- **S13:** `RuntimeArmorLook` and `RuntimeHeldItemLook`; `SurfaceRegion` for a mask;
  `PlainBattleScripts` (tests) for a drawing without a mod, and `BattleUnitSpriteTests.Parts`, which tells the parts, their order and places.
- **S14:** `Model.SetMotion(id, Model.MotionOf(id) with { ... })`, so that the breath stays. `Map.Seedless` for a test's draws. `PrivateBattleMapTests.Walk` compares the phases of a step.
- **S15:** `Map.Queries` (`IBattlePlayerQueries` is one), `Aim`, `Waypoints`, `Path` (from `QueryPath`; null after the walk or another click) and `SetCursorType`, which also lets the host's answers go, so it belongs after every action as `setupCursor` does. New options let the cursor's answer go by themselves (`UiOptions.Revision`), as long as the host has them before the screens' `Apply`, as the options screens do; a client whose host's options change elsewhere has to do it itself. `Model.Screen.SelectedUnitId` for the arrow.
  `BattleCursorView.Chance` is null at the unit's own tile. The probe's `plans` for any further thing the player's own turn shows.
- **S16:** `BattlescapeState`, whose constructor takes the model and `IBattlePlayerQueries`; `Refresh` follows the selection, the model's events and the options by itself, so no command needs a call: `Act` makes it ask again also after one that raised no event, as a refused reserve does. `Warn` and `WarnRaw` for a refusal, `HandPanel` for the hands' buttons, `ResetPalettes` at the battle's end, `LaunchButton` for `showLaunchButton`, `AllowsButtons` to extend by what plays.
  `ScreenContext.ChangedPalettes` for any screen that takes a palette by another way than `SetStandardPalette`. `BattlePanelFixture.Load` for a mod with the panel's images. The probe's `panels` for anything more of the panel (it has the whole screen but the map); a change of it needs a new capture.
- **S17:** `BattlescapeState.Show` for what an event does. `IsBusy` and `SetupCursor` follow by themselves after `Act`, which every command goes through. `BattlescapePlayTests.Playing` for a test that plays, `BattlePanelFixture` for its mod.
- **S17b:** `BattlescapeState.Held` and `TouchedButton` for a key or button that a touch button may stand for, `RemovePreview` for whatever calls `cancelAllActions`, `CancelPreview` for `cancelCurrentAction`; `ShowTouchButtons(Toggle)` for the extended links (branch 4).
- **S18:** `UiOptions.PlayerSpeed` and `AlienSpeed` for the interval of every state that `battleXcomSpeed` and `battleAlienSpeed` time (S21): they hold the quick mode, so nothing reads the two options themselves. `ScreenContext.IsHeld` for a key option that is held down.
  `Map.Vision` for the player's night vision and brightness; `BattlescapeState.PressViewKey` for a key that works in another side's turn too. `BattleViewModel.SendReserve` for a command that asks for no selected unit. Branch 5: Ctrl and X turns `oxceEnableUnitResponseSounds` over where the mod has such sounds.
- **S18b, S19:** `BattleAnimator`: a further state is an `Animation`, begun in `Begin` for its event, with `Think` for a call, `Finish` for a press and `ThinksOn` where the next event begins in its last call. `Begin` returning false shows an event at once; `BattlescapeState.Played` applies it after its animation, unless the animation did. `BattleUiContext.PlaySound` through `BattlescapeState.Play` for a sound, `Model.Pose` for a direction that the host has not told, put back at the end.
  `BattlescapePlayTests.Steps.cs`: `Paced` makes every tick one call, `Poses` lists what is drawn, `AssertShowsTheBattle` compares the end with the host.
- **S20, S21:** `Map.Projectile` while something flies, `Map.Explosions` while something is hit. `BattleAnimator.BeginAttack` and `EndAttack` are around an attack with all it does (`EndsAttack` says which events end it): the weapon, the camera's way back and whether it follows; `Rest` when nothing is left to play. `IsEffect` lists what shows with the impact before it: an event that a rule raises there belongs in it.
  `BattlescapePlayTests.Shots.cs` for made-up shots (`Shoots`), `BattleMapTerrainTests.Projectile.cs` for what is drawn at a voxel (`AssertFlies`), with `Projectiles` and a vapour table in its mod.
- **S22:** `Map.IsHidden` for whatever else may show or hide the map (branch 11's debug mode); `BattleSoundHeard.Time` for anything more that takes time unseen, `Heard` in `BattleEventAudience` for a sound of it, which has no place in the AI's turn. `BattlescapePlayTests.Hidden.cs`: `Hidden` is a battle in the AI's turn, `At` its next unit.
- **Options (S16 to S23):** `UserOptions`, `UserOptionCatalog`, `BattleOptions.For`; a client reads the options it
  was given by `CampaignComposition.UseOptions`, which follow the options screen.
- **Tests (S23):** `BattleScreenMods.Of(campaign)` for the pictures of a test's battle and `Context` for its client; `BattleModelSupport` for a `BattleViewModel` alone; `BattleTestSupport.Run`, `Press` and `WarningOf` for the screen. `PrivateBattleScreenPlayTests` for a private battle on the screen.
- **Tests:** `ScreenHarness`, the `screen-harness` fixture's `battlescape` category, the ported table of
  `tools/generate-screen-inventory.py`; `GameCommand.Run`'s smoke states.

Decided by the maintainer (2026-12-23), for every later branch: a side is shown only the explosions on tiles it sees, while that stays cheap; players of a session trust each other, so nothing is built against a modified client; and nothing that crosses the host/client boundary may become code (ADR 0037, rule 11).

## Next

The branch is complete (S0 to S24). What later branches own has its row in the [plan](phase-8-plan.md), and the battlescape's options have theirs in S23's table.

Only a person at a real window can check: the wheel, the drag scroll with the hidden pointer and the edge scroll with a mouse; the pace and look of a whole aliens' turn; the display's change of scale when a battle opens and ends. GitHub's CI runs the branch on its systems with the pull request.

Low findings of branch 2, cheap for whoever touches the code: its [Next](menus-saves-options-status.md#next) lists them.
