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
| S1 the inventory component, the battle forwards from the registry (BA1) | Not started |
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

- Every change of the inventory in a running battle closes it (`BattleRuntime.Applied`: `CloseInventory`, `ResolveFalls`), as
  no command opens or closes it (S2). `CampaignBattles` registers 35 commands, of which 29 and the
  queries are forwards written by hand; the other six (`StartBattle`, `BeginBriefing`, `ConfirmBriefing`, `StartFirstTurn`,
  `FinishBattle`, `EndTurn`) have handlers of the campaign and keep them (S1).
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
- **S1's model:** "S2" (`BattleField`: how the map left `BattleState`).

From this branch: nothing yet.

The client's refusal codes of this branch are constants at the top of `BattlescapeState.Play.cs`; each slice removes its own.

## Next

**S1**, the ground work ([scope](phase-8-plan.md#branch-4--battle-screens-and-inventory)), no behaviour change:

- The inventory's rules leave `BattleState` for a class of the runtime: `BattleInventory.cs`, `BattleInventoryAmmo.cs` and
  `CloseInventory` (`BattleFirstTurn.cs`). State what it reads and what it changes, as `BattleField` does. The lookup of
  what a unit carries (`Inventories`, `OrderedInventoryOf`) is used all over the rules and the AI; leave it with the units
  if moving it only spreads changes. What the AI, the first turn and the debriefing call goes through the class.
- `CampaignBattles`' forwards made from the runtime's registry: the reason given without a battle is stated once, with the
  command's registration, and a new battle command needs no second line. The six commands with handlers of the campaign (see
  "Found in the code") keep them. A test compares the two registries, and one the codes given without a battle with
  today's.

Uses "S1's model" of "Left to build on". Touches no refusal; the refusal inventory's owners by file may move.

Then **S2**, the open and close commands and the keys that move or load items (ADR 0056, "The inventory is open on the host
while its screen is", with the list of commands that keep it open). The ready keys are silent and never drop. Refusal codes to remove
there: `battle.reload-key-unsupported`. Tests that look for a fall or a light right after a move keep passing, as a change
without an open inventory settles by itself.

Open decisions: none for S1 and S2.
