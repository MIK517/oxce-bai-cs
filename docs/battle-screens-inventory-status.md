# Battle screens and inventory status

Phase 8 branch 4 (`claude/battle-screens-inventory`), from `main` after PR #102 (`dbe947d0`). Plan: [Phase 8 branch
4](phase-8-plan.md#branch-4--battle-screens-and-inventory). Decisions: [ADR
0056](decisions/0056-battle-screens-and-inventory.md) (this branch's own), [ADR 0049](decisions/0049-presentation-layer.md),
[ADR 0050](decisions/0050-battle-presentation.md), [ADR 0055](decisions/0055-battle-map.md), [ADR
0054](decisions/0054-menus-saves-and-options.md) for the options; [ADR 0037](decisions/0037-host-authoritative-session.md)
for the session rules.

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-26): the slices, ADR 0056, this record |
| S1 the inventory component, the battle forwards from the registry (BA1) | Done (2026-12-26) |
| S2 the inventory's open and close (BA5), the keys that move or load items | Not started |
| S3 `battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`; the hit log's event | Not started |
| S4 the inventory's flows: clear, automatic equipment, templates, rename | Not started |
| S5 the global and personal layouts with their save keys | Not started |
| S6 the `Inventory` widget drawn, the ground's arrangement | Not started |
| S7 the widget played, `InventoryState`, first part | Not started |
| S8 `InventoryState`, second part | Not started |
| S9 the layout windows, the inventory's extended links | Not started |
| S10 `UnitInfoState` | Not started |
| S11 `AlienInventoryState` | Not started |
| S12 `MedikitState`, `ScannerState` | Not started |
| S13 `MiniMapState` | Not started |
| S14 the hit log, the turn diary, the experience lists, the melee preview | Not started |
| S15 the battlescape's extended links, the briefings, `AliensCrashState` | Not started |
| S16 `DebriefingState` | Not started |
| S17 the promotions, commendations and missing items after it | Not started |
| S18 `autoCombat`'s rules | Not started |
| S19 `autoCombat` played, `SoldiersAIState` | Not started |
| S20 the end of the 640x400 battle screens, options, acceptance | Not started |
| S21 branch audit | Not started |

## S0 — Planning (2026-12-26)

The scope of each slice is in the [plan](phase-8-plan.md#branch-4--battle-screens-and-inventory), the decisions in [ADR
0056](decisions/0056-battle-screens-and-inventory.md).

**Sizes.** Estimates in changed lines of source and tests together, from the reference's line counts (`InventoryState.cpp`
2,377, `Inventory.cpp` 1,871, `UnitInfoState.cpp` 779, `AlienInventoryState.cpp` and `AlienInventory.cpp` 767, the medikit's and
the scanner's four files 692, `MiniMapState.cpp` and `MiniMapView.cpp` 626, `DebriefingState.cpp` 2,906, of which about 900 are
the screen, the four windows after it 706) and the size of branch 3's slices:

| Slice | Estimate | Slice | Estimate | Slice | Estimate |
|---|---|---|---|---|---|
| S1 | 1,300, mostly moves | S8 | 1,250 | S15 | 1,100 |
| S2 | 1,150 | S9 | 1,150 | S16 | 1,300 |
| S3 | 1,000 | S10 | 1,150 | S17 | 1,150 |
| S4 | 1,250 | S11 | 900 | S18 | 1,150 |
| S5 | 1,150 | S12 | 1,100 | S19 | 1,000 |
| S6 | 1,300 | S13 | 1,000 | S20 | 700 written, more deleted |
| S7 | 1,300 | S14 | 1,150 | S21 | by its findings |

**Order.** S1 comes first so that the flows of S4 and S5 are written into the component. S2 comes before every slice that
changes what a change of the inventory does. S3 to S5 are headless; S3's event is there long before S14 so that S14 is a
client's slice only. S6 to S9 are one screen in four parts, and the 640x400 inventory stays in use until S7. S10 comes
after S7, whose rank button opens it and names `UnitStatsCode` until then. S11 to S15 need nothing of each other and may
change places. S17 needs S16. S18 and S19 come late because the AI for X-COM's side touches no screen before them. S20 needs all.

**Found in the code while planning**, for the slices named:

- Every change of the inventory in a running battle closes it (`BattleRuntime.Applied`: `BattleInventory.Close`, `ResolveFalls`), as
  no command opens or closes it (S2).
- `BattleState` looks up what a unit carries once and keeps it until an item changes (`Inventories(unit)`, PR #98), and the
  stat bonuses for one think of the AI. A component that moves items must go through the same change notes (S1, S4).
- `XcomCargo.AutoEquip` is private and works on the craft's items for all soldiers; `UnitEquipment.AddItem` has the port of
  `BattleUnit::addItem` (S4).
- A soldier has `EquipmentLayout`, `PersonalEquipmentLayout` and `PersonalEquipmentArmor`, saved and loaded
  (`SoldierPersonalState`, `SoldierLayoutItem`); no command writes the personal ones. The global layouts are nowhere but in the
  saves matrix, and the starting base's `globalTemplates` are deferred with a warning (`RuntimeRuleLinker.DeferStartingBaseKey`) (S5).
- `BattleInventoryView` has no costs, weight, look, names, medikit quantities or sprites (S6).
- `BriefingState` has `infoOnly` and the custom briefing since branch 1 (S15). `MissionDebriefReport` has all that
  `DebriefingState` shows; of the dead it has the commended soldiers' IDs only (S16, S17).
- `UnitHit` is raised for every hit, before what the hit did, with the health lost and not the stun, so it cannot tell the hit
  log's size yet. Its `AttackerId` is -1 for no attacker and for an unseen one alike, and `UnitFired` reaches every viewer, also
  with nothing shown; ADR 0056 says what the log makes of each. The reaction fire's begin has no event (S3, S14).
- The AI already plays single units of a side that a player plays (`AiUnitsOnly`, `RunAiUnitsOfHumanSide`), but in a run that
  skips the player's units, which `autoCombat` must not (ADR 0056). `AiCheatModeOf` is already 0 for X-COM's side.
  `BattleSight.IsAiControlled` has the whole of `isAIControlled`. `BattlePathingOptions.AutoCombat` is never set, the per-unit
  flag is read and saved, its three defaults for non-soldiers are fixed at true, and "Leeroy Jenkins" is read from the
  soldier, not the unit (S18). The AI's counters are the battle's (`_aiActionCounter`, `_playedAggroSound`,
  `NextUnitToSelect`).
- No key is bound yet for `keyReady*` and `keyClearLeftHand` (S2), `keyAIList` and `keyToggleAutoPlay` (S19).
- `docs/code-map.md` is not committed any more (PR #101): generate it to search it, and do not add it. New rule fields that
  the compiled content cache holds need its format raised (PR #97).
- The screen inventory's owner table has `SoldiersAIState` under branch 8: S19 moves it to 4, with a note that branch 8 adds callers.

**Changed in the plan.** The inventory's armor change with `initUnit`, listed for this branch, is branch 8's: in the reference
it needs a base, and no battle gives the inventory one (ADR 0056).

**Not settled here**, for the slices to decide from what they find: whether `Inventory` needs a second file for its ground
(S6); how the client draws the pointer's item over other states (S6, S7); whether a whole auto-combat turn on Rosigma's
maps needs the AI's pace of the enemy's turn or X-COM's (S19: the reference's unit speeds are by side, so X-COM's).

## S1 — The inventory component and the battle forwards (2026-12-26)

No rule changed. Reference: what `BattleInventory` names in its summaries, moved as it was.

**`BattleInventory`** (`BattleState.Inventory`; `BattleInventory.cs`, `BattleInventoryAmmo.cs`) has the moves, the automatic place, the
ammunition, the unloading, the priming before the battle, the layout's save, the inventory's view and `Close`
(`InventoryState`'s destructor; formerly `BattleState.CloseInventory`). The battle makes and owns it, as it does `BattleField`, so a trial
copy has its own.

- It reads `IBattleInventoryInput`: the phase, the side, the selected unit, the units, the items, what a unit carries and what
  lies on a tile. It changes the units' time units and the items' places, ammunition and fuses itself.
- It answers through `IBattleInventoryOutput` (the arrival order, an item put on a tile, a live grenade's danger zone, gravity,
  the change mark) and through the map (`BattleField`: who stands on the tile, the light and the sight at the close). The
  falls that `Close` queues are still its caller's to resolve.
- `BattleStateInventory.cs` holds the battle's side: both interfaces, and what stayed because all rules use it
  (`OrderedInventoryOf`, `ItemsOnTile`, `AddToTile`, `NextArrival`, `TileOf`). `Inventories`, the lookup kept until an item
  moves, stayed too. The AI, the scripts, the first turn and the debriefing ask the component for `Section`, `HandItem`,
  `MoveToCost`, `SetAmmoForSlot`, `NeedsAmmoForSlot` and `Close`.
- Not joined: `UnitEquipment` has its own `Overlaps`, `FitsInSlot` and `ItemAt` for the generator (S4 brings the two together
  where the automatic equipment needs it).

**The forwards.** `BattleRuntime.Commands` states each of the runtime's 29 commands once: the type, the reason without a battle, the
handler. `CampaignBattles.Register` forwards every entry. The six commands with handlers of the campaign keep them.

**Changed in the plan.** The queries stay methods of `CampaignBattles`: each has its own parameters and answer, so a
registry would not save the method. Those that run rules go through one forward (`ReadBattle`: null, or the query's own code, without
a battle; a failure faults the battle). `CheckInventoryMove` did not and does now: it answers `battle.faulted` for a failure and
in a faulted battle, as the move itself would. The queries that only report state (`QueryBattle`, `QueryAbort`,
`QueryControllers`, `FilterEvents`, `QueryBriefing`, `QueryBattleRevision`, `OutcomePending`) read without it.

Tests: `BattleInventoryComponentTests` (the component over a written-down input and output), four in `BattleRuntimeTests`
(a failing `CheckInventoryMove`; every battle command is in the runtime's table or the campaign's six; the code of all 35 without
a battle; a command stated twice).

The review of S0's fixes is closed in ADR 0056 and the plan: a copied layout's fuse is refused below -1 only, whatever its
type (S4); `autoCombat` changed in the options sends the switch's command, which names the value (S18, S19); the armor list
of `BriefingLightState` opens the Ufopaedia (10); the weapon's line comes again when X-COM shoots on (S14); a hit on a
unit that its attacker's side does not see tells the size and no more (S3).

## Left to build on

From branch 3 (its [own list](battle-map-status.md#left-to-build-on) has the details), by the name of the entry there:

- **Every screen:** "Host and stack", "S9" (`BattleScreens.Push`, `Replace`, `OpenInfoScreen` and `CloseInfoScreen` for
  `maximizeInfoScreens`), "Widgets and input", "Tests" and "Tests (S23)" (`ScreenHarness`, `BattleScreenMods`, `BattleTestSupport`).
- **The battlescape's keys and windows (S2, S10 to S15, S19):** "S16", "S17", "S17b" (`BattlescapeState.Act`, `Warn`, `HandPanel`,
  `ShowTouchButtons`), "The battle's client"; `BattlescapePlayTests.Playing` to play them.
- **Item and unit pictures (S6, S7, S11, S13):** "S7" (`GameContent.BattleSprites`), "S12" (the item scripts), "S13"
  (`RuntimeHeldItemLook`), `RuntimeArmorPresentation.SpriteInventory`; "S8" and "S10" (`BattlePresentationModel`, `Camera`) for the minimap.
- **Events and sounds (S2, S3, S14):** "Events and queries", "S4" (`ShownItems`), "S6" (`BattleSoundHeard`), `BattleEventFilterTests`.
- **The AI played (S18, S19):** "S18b, S19" (`BattleAnimator`, a walk asked for step by step), "S22" (what the hidden turn does).

From this branch:

- **S1:** a new rule of the inventory goes into `BattleInventory` (what it newly needs of the battle into its two interfaces); a new
  battle command is one line of `BattleRuntime.Commands`, with its reason without a battle. A command that can take
  no unit out and move no objective is also named in `BattleRuntime.CannotEndTheMission`, else `battleAutoEnd` may refuse it. A component without a battle in a test:
  `BattleInventoryComponentTests.World`.

The client's refusal codes of this branch are constants at the top of `BattlescapeState.Play.cs`; each slice removes its own.

## Next

**S2**, the inventory's open and close, and the keys that move or load items ([scope](phase-8-plan.md#branch-4--battle-screens-and-inventory);
[ADR 0056](decisions/0056-battle-screens-and-inventory.md), "The inventory is open on the host while its screen is"):

- Two commands for a unit of the sending slot. The open ends the slot's actions in a running battle (`btnInventoryClick`'s
  `cancelAllActions`), the close settles once: gravity on the tile of the unit selected then, the items' light, the sight, the
  falls. The state is the slot's and is not saved. The ADR lists the commands that keep it open; any other
  command of the slot that acts in the battle, the end of its turn, a save and its leaving close it first. `BattleInventory.Close`
  asks for the battle's selected unit today and has to take the one the inventory is open for.
- A change without an open inventory settles by itself (`BattleRuntime.Applied`), so the tests that look for a fall or a light right
  after a move keep passing. The 640x400 `BattleInventoryScreen` sends both commands until S7.
- The battle's keys, with their bindings: the reload (`btnReloadClick`, `BattleUnit::reloadAmmo`, the sound `ItemReloadSound`),
  `keyReady*` (`readyItem`, `takeItem`, `putItem`, `primeItem`) and `keyClearLeftHand`. The ready keys and the clearing make no sound and
  never drop. Refusal code to remove: `battle.reload-key-unsupported`.

Uses "S1", "The battlescape's keys and windows" and "Events and sounds" of "Left to build on".

Then **S3**: `battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`, and the hit log's event with its audiences.

Open decisions: none for S2 and S3.
