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
| S2 the inventory's open and close (BA5), the keys that move or load items | Done (2026-12-26) |
| S3 `battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`; the hit log's event | Done (2026-12-26) |
| S4 the inventory's flows: clear, automatic equipment, templates, rename | Done (2026-12-26) |
| S5 the global and personal layouts with their save keys | Done (2026-12-26) |
| S6 the `Inventory` widget drawn, the ground's arrangement | Done (2026-12-26) |
| S7 the `Inventory` widget played | Done (2026-12-26) |
| S7b `InventoryState`, first part | Done (2026-12-26) |
| S8 `InventoryState`, second part | Done (2026-12-27) |
| S9 the layout windows, the inventory's extended links | Done (2026-12-27) |
| S10 `UnitInfoState` | Done (2026-12-27) |
| S11 `AlienInventoryState` | Done (2026-12-27) |
| S12 `MedikitState`, `ScannerState` | Done (2026-12-27) |
| S13 `MiniMapState` | Done (2026-12-27) |
| S14 the hit log, the turn diary, the experience lists, the melee preview | Done (2026-12-27) |
| S15 the battlescape's extended links, the briefings, `AliensCrashState` | Done (2026-12-27) |
| S16 `DebriefingState` | Done (2026-12-27) |
| S17 the promotions, commendations and missing items after it | Done (2026-12-27) |
| S18 `autoCombat`'s rules | Done (2026-12-27) |
| S19 `autoCombat` played, `SoldiersAIState` | Done (2026-12-27) |
| S20 the end of the 640x400 battle screens, options, acceptance | Done (2026-12-27) |
| S21 branch audit | Done (2026-12-28): the findings on every slice, on the branch as a whole and on the fixes of the first part closed, but for one left open (X-L3) |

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
| S7 | 1,100 | S14 | 1,150 | S21 | by its findings |
| S7b | 1,250 | | | | |

**Order.** S1 comes first so that the flows of S4 and S5 are written into the component. S2 comes before every slice that
changes what a change of the inventory does. S3 to S5 are headless; S3's event is there long before S14 so that S14 is a
client's slice only. S6 to S9 are one screen in five parts, and the 640x400 inventory stays in use until S7b. S10 comes
after S7b, whose rank button opens it and names `UnitStatsCode` until then. S11 to S15 need nothing of each other and may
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
  `DebriefingState` shows (S16); the names, ranks, kills and medals of the commended came with S17.
- `UnitHit` is raised for every hit, before what the hit did, with the health lost and not the stun, so it cannot tell the hit
  log's size yet. Its `AttackerId` is -1 for no attacker and for an unseen one alike, and `UnitFired` reaches every viewer, also
  with nothing shown; ADR 0056 says what the log makes of each. The reaction fire's begin has no event (S3, S14).
- The AI already played single units of a side that a player plays (`AiUnitsOnly`, `RunAiUnitsOfHumanSide`), but in a run that
  skips the player's units, which `autoCombat` must not (ADR 0056); S18 has its own (`RunAutoCombat`).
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

## S2 — The inventory's open and close, the keys that move or load items (2026-12-26)

Reference: `btnInventoryClick`, `btnReloadClick`, `readyItem`, `takeItem`, `putItem`, `primeItem` and the filters
`readyLightGrenade` to `readyMedikit` (`BattlescapeState.cpp`), `~InventoryState`, `BattleUnit::reloadAmmo`, `BattleUnit::fitItemToInventory`.

**`OpenInventory` and `CloseInventory`** (`BattleRuntimeInventory.cs`). The runtime keeps, for each player slot, the unit whose inventory is
open; a loaded battle has none open. The open ends the slot's aims. The close may name any unit of the slot, as the one it was open
for may be out by then. Before the first turn the open changes nothing: `StartFirstTurn` is the close there.

- `BattleInventory.Close` takes the unit whose tile gets gravity, and no longer asks for the battle's selected one. `BattleRuntime.Applied` settles
  only a change of a unit whose inventory is not open.
- It stays open over the commands of its screen for the unit it is open for (ADR 0056), and over `KeepMapVision` and `SetNameDisplay`,
  which change only what is shown. The same commands for another unit of the slot close it, as that unit stands on another tile.
- The previous and next unit of the screen (`SelectNextUnit` with `InventoryOnly`) are units of the sending slot only, before the first turn too.
  Another slot's would be left open by a save and by the player's leaving, which close by the unit's owner. A walk that runs always has a
  result (the unit itself when it is alone), so no unit left to go to, which `InventoryState::init` closes for, does not occur. When
  another player's action took out the unit that it is open for, the walk is refused (`battle.selection-unit-unknown`) where the
  reference goes on to the next live unit; the inventory stays open until a close or another command of the slot.
- S3 added the same limit to the battlescape's own walks ([S3](#s3--three-options-rules-the-hit-logs-events-2026-12-26)).
- Any other command of the slot closes it first, as a step of its own: what the close did stands and is told, also when the
  command is then refused. When the close ended the mission or the turn, the command does not run. `EndTurn` is the exception: it
  is no command of one slot, and a refused one leaves every inventory open.
- The end of a turn closes every slot's. A save (`HostSaveGuard.Save`) closes every player's through
  `CampaignSession.CloseInventories`, and a player that leaves or whose client fails has its own closed, after the event or
  the command that is running then. The other players hear what fell; `BattleUnitController.InventoryOpen` tells the session.
- A batch can now have events and a refusal together: the session sends the refusal to the sender alone.

**The keys** (`BattleHandKeys.cs`): `ReloadWeapon`, `ReadyItem` with a `BattleReadyItem`, `ClearLeftHand`. The search, the order of the
sections and the going on after a failed step are the reference's: a left hand that cannot be emptied has its own item primed. The
moves are the AI's pick-up's (`BattleState.Equip`), the reload the AI's (`ReloadAmmo`). None of them settles light, sight or gravity.

- The reload's sound is in `InventoryAmmoLoaded.Sound` (the ammunition's `reloadSound`, the weapon's, the mod's `itemReload`).
- A message with nothing changed is a refusal with its text key. After a partial change the events are followed by `HandKeyStopped` with
  the key of the message, for the unit's own side. `ItemPrimed.ByReadyKey` keeps the client from showing the priming's message.
- The keys are the statistics' button's, the ready keys after the reload, so that a shared key readies.

Tests: `BattleInventoryOpenTests`, `BattleHandKeyTests`, four in `BattlescapePlayTests.Input.cs`.

## S3 — Three options' rules, the hit log's events (2026-12-26)

Reference: `BattleItem::fuseThrowEvent`, `UnitDieBState::convertUnitToCorpse`, `RuleItem::getFuseTimerType` and its readers,
`TileEngine::hitUnit`, `TileEngine::tryReaction`.

**The options.** A mod may fix them and the player may set them, also in a running battle; `battle.fixed-option-unsupported` is gone; the
only option that a battle still refused after it, `autoCombat`, is played since S18.

- `battleInstantGrenade`: any primed grenade whose fuse is at 0 explodes where it lands, not only one with an instant fuse. The
  trigger's own settings and the `specialChance` count as before; a proximity grenade is none.
- `weaponSelfDestruction`: a dead unit that was hostile from the start keeps its things, so nobody finds them on the ground; a
  stunned one, and any other unit, drops them. The things stay with the dead unit, as in the reference.
- `instantPrime`: a fuse that the player sets is one for this turn (`BattleOptions.FuseTypeOf`). Priming takes 0 whatever turns the
  command names, before the battle too; the menu primes without its window (`BattleActionMenuView.FuseSettable`); a grenade that
  fails its `specialChance` at the end of the turn is switched off, not put back to 1. The readers of the other fuse types and the
  default fuse read the rule's own value, which the option does not change. One reader is left, the Ufopaedia's Stats for Nerds
  (`StatsForNerdsState.cpp:2396`), which shows the type after the option: it is branch 10's, and the plan names it there.

**The events** ([ADR 0056](decisions/0056-battle-screens-and-inventory.md), "The hit log is the client's").

- `UnitHit.Size` (`BattleHitSize`): from the health and the stun together, null without an attacker. The attacker's side, which got
  nothing of a hit on a unit it does not see, now gets the size with its attacker.
- `ReactionFireBegan`, before the shot, where the reference logs it: also for a reaction that its target's death cancels later.

**Selection.** The battlescape's next and previous unit, both skips and the right click on a spotted enemy stay with the units of the
sending unit's slot, and the selectable units of both queries are the viewer's slot's ([ADR
0039](decisions/0039-battle-save-intentional-differences.md)): another slot's unit cannot be commanded. The saved selection and undo unit
are told only to the slot that commands their unit, and `BattleViewModel.FollowSelection` leaves the client's own for another slot's unit,
so the client of a second slot never lands on a unit that is not its own. Nothing changes for one player with one slot.

Tests: in the classes of each rule (`BattleThrowingTests`, `BattleTurnEndTests`, `BattleInventoryAmmoTests`, `BattleCasualtyTests`,
`BattleDamageTests`, `BattleReactionFireTests`, `BattlescapePlayTests`), the audiences in `BattleEventFilterTests`, the slots in
`BattleViewTests` and `BattleInventoryOpenTests`, the second slot's client in `BattleSessionQueryTests`.

## S4 — The inventory's flows (2026-12-26)

Reference: `InventoryState::onClearInventory`, `onAutoequip`, `_createInventoryTemplate`, `_applyInventoryTemplate`, `edtSoldierChange`,
`TileEngine::itemDropInventory`, `BattlescapeGenerator::autoEquip`, `EquipmentLayoutItem`. Headless: the 640x400 screen got the keys of the
clearing and the automatic equipment only (C, A), as it goes in S7b.

**Commands** (`BattleInventoryLayouts.cs`): `ClearInventory`, `AutoEquipInventory`, `ApplyInventoryLayout`, each planned and then applied, refused in a running
battle with `battle.inventory-before-battle-only`; `RenameSoldier` (`BattleRuntimeInventory.cs`), in a running battle too. All four leave the open
inventory open. The layout to copy is the query `QueryInventoryLayout` (null in a running battle), with the same function as the layouts saved at
the first turn.

- The checks of a layout, before anything changes, are in [ADR 0056](decisions/0056-battle-screens-and-inventory.md), "One operation for every layout".
- `InventoryLayoutApplied.ItemsMissing` is the message `STR_NOT_ENOUGH_ITEMS_FOR_TEMPLATE`. An item whose place is taken is not told, as in the reference; one of a client's layout that the rules do not let be at its place is (S4-M1).
- Dropped ammunition that is itself a fixed item is gone, as `TileEngine::itemDrop` drops none.
- The rename changes the soldier; the unit's name, with the stat string or the callsign, is made from it whenever it is shown.

**One function.** `AutomaticEquipment.Equip` is `autoEquip` for the soldiers of a new battle and for the button's unit, which takes what is there whatever its layout and
`disableAutoEquip` say. `UnitEquipment` has no `Overlaps`, `FitsInSlot` and section check of its own any more: it asks `BattleInventory`. `SoldierLayoutItem` is in
the contracts now, since a command and a query carry it.

**The review of S3's fixes** (S3F-M1, S3F-L1). Before the first turn a second slot's client has no selection and cannot make one: its inventory shows the slot's first
unit with an inventory, and Tab walks from the unit shown (`BattleViewModel.NextInventoryUnit`). The summary and [ADR
0039](decisions/0039-battle-save-intentional-differences.md) say which unit `FollowSelection` leaves.

Tests: `BattleInventoryLayoutTests`; the audiences in `BattleEventFilterTests`.

**The audit** (S4-H1, M1, M2, L1): the automatic equipment does not place a clip that its try has loaded, so none is loaded and carried at once; an entry whose place (in a
client's layout) or ammunition slot the rules no longer allow is left out and told, not refused; a section with no move cost to a hand counts as 0 there. All are in ADR 0056.

## S5 — The global and personal layouts (2026-12-26)

Reference: `InventoryState::saveGlobalLayout`, `loadGlobalLayout`, `btnCreatePersonalTemplateClick`, `btnApplyPersonalTemplateClick`, `InventorySaveState::saveTemplate`,
`SavedGame::loadTemplates` and `save`, `Mod::newSave`. Headless; the 640x400 screen lost the three keys that were refused (S, O, E) and got none.

**Commands** (`BattleRuntimeInventory.cs`): `SaveGlobalInventoryLayout`, which runs in a running battle too, `LoadGlobalInventoryLayout`, `SavePersonalInventoryLayout`,
`LoadPersonalInventoryLayout`. All leave the open inventory open. A load goes through S4's `ApplyLayout` and tells `InventoryLayoutApplied`; it does not ask whether an item may be at its
place, as a new battle does not.

- A null name keeps the layout's own (the number keys with Ctrl), an empty one clears it. The global layout of a unit that is no soldier has no armor.
- Without a personal layout the load is refused with the reference's message as its text key, and the inventory stays as it is; an empty global layout clears it.
- `UseInventoryFeature` has the unload and the priming only; another value is refused (`battle.inventory-feature-unknown`).

**State** (`CampaignEquipmentLayouts.cs`): fifty `GlobalEquipmentLayout`s, in the snapshot without the unused ones at the end. `GlobalEquipmentLayout.Read` reads a save's body and the starting
base's `globalTemplates` alike; the linker's warning is left for the craft loadouts in it. An entry without its rules, or one that cannot be read (no mapping, no item or section, a value of the wrong type), is left
out and the rest is kept, as the reference catches each entry's error; a soldier's two layouts are read the same way. A loaded save reports it, a new campaign does not. More than fifty layouts or 10,000 entries in all are not restored.

**Queries:** `QueryGlobalInventoryLayouts` (all fifty: name, armor, whether empty) and `QueryPersonalInventoryLayout`.

The review of S4's fixes (S4F2-L1): ADR 0056 names what else follows from not carrying a loaded clip.

Tests: `BattleInventoryLayoutTests.Stored.cs`; the audiences in `BattleEventFilterTests`, the warning in `RuntimeRuleLinkerTests`.

## S6 — The inventory's widget drawn (2026-12-26)

Reference: `Inventory` without its clicks and rules (`drawGrid`, `drawGridLabels`, `drawItems`, `drawSelectedItem`, `arrangeGround`, `isInSearchString`, `getSlotInPosition`, `mouseOver`, `animate`,
`blit`), `BattleItem::getTotalWeight` and `getMoveToCost`, `BattleUnit::getCarriedWeight`.

**The host's view** (`BattleInventoryView`, made by `BattleInventory.ViewOf`): of each item its name (`STR_ALIEN_ARTIFACT` until researched), the categories that the search finds, weight, charges, whether the
fuse runs, the cost to each section, on the ground the first item of its pile and the state of the unconscious unit that it is; of the unit its strength and its armor's weight. `BattleState.InventoryView`
adds the script values of the items (S7b: of those carried too).

**The client:**

- `Inventory` (`Oxce.Engine/Battlescape`) is made of five pictures over each other, composed only when one changed. The marks' images and the sections' places come from the client's own content.
- `InventoryGround` is the ground's layout: **decided**, a class and file of its own, since it is tested without a picture and S7 asks it for places.
- `BigItemSprite` draws an item of `BIGOBS.PCK` and the primed mark for the panel's hands and the inventory alike.
- The animation's step is the battle's own (`BattlePresentationModel.NextAnimationFrame`), which the map now also uses, so that several maps over one model
  would each take it on (`PrivateBattleMapTests` counts for itself); before the battle the inventory has its own count.

**Differences** (ADR 0056): items larger than the ground, a ground at the screen's edge, and the costs before the battle. As in the reference, a pile's number is one too high after the ground was arranged with an item
of the pile held, until it is arranged again. The plan's "the unit's look" is not in the view: the widget does not draw it, and S7b's paperdoll has it already: a soldier's from `BattleUnitInfo.Soldier` (as the panel's
avatar, `AvatarImages`), the armor of any other unit from the client's model (`BattleUnitView.Look`).

Tests: `InventoryTests`, `InventoryGroundTests` (unit), `BattleInventoryViewTests`. The pictures were compared with the reference's in S7b.

## S7 — The inventory's widget played (2026-12-26)

Reference: `Inventory::mouseClick`, `quickDrop`, `unload`, `canBeStacked`, `overlapItems`. **Decided:** the slice was cut in two, since the whole is clearly above a part's size: S7 is the widget, S7b the state.

- `Inventory.Play.cs`: each click is one command (`MoveInventoryItem`, `AutoPlaceInventoryItem`, `UseInventoryFeature`), then the host's view is asked for and shown. No rule is decided there but whether a cell of the ground is free,
  which has no place in the rules (`InventoryGround.CanLie`).
- The unload button's search for a built-in item in a hand (`oxceInventoryUnloadFixedWeapons`) goes by the view's `HasAnyAmmo`, the host's `haveAnyAmmo`: also true for what takes no ammunition, so that a primed grenade is unprimed.
- **Decided** (ADR 0056): a dropped item stays on the pointer until the host has answered; then it is let go, gets its place (`InventoryGround.Place`) and the view is shown, in this order.
- The ground is arranged on the same page for: a Ctrl click that ends on the ground, also of an item that lies there and that no section takes (`oxceSmartCtrlEquip`); a load whose old clip falls or whose weapon lies on the ground; an
  unload that drops the clip, the built-in weapon's too; the right click that primes at once or unprimes; `QuickDrop`. Not for a fuse set in `PrimeGrenadeState` nor a Shift click that unprimes.
- The host's view tells more: `Stackable`, `FuseSettable`, and in `StackItemId` also the pile that a carried item could be put on. Three refusals have their message (`TextKey`): the section, the room, the time units.
- Silent are the refusals of which the reference says nothing either (`Inventory.SilentCodes`, and a place without room for a drop by hand). Any other without a message, as of an item that another player took, shows its
  code, and the host's view is asked for again, so that what is gone is neither shown nor held.
- The right click closes a battle's inventory also when there is no view any more.
- The middle click shows `BattleViewModel.UfopaediaCode`, as the battlescape's do, until the Ufopaedia's branch.

Tests: `InventoryPlayTests` (unit, a host that the test speaks for), `InventoryPlayedTests` (a session and the rules), `BattleInventoryViewTests`.

## S7b — `InventoryState`, first part (2026-12-26)

Reference: `InventoryState`'s constructor and destructor, `init`, `updateStats` without the stat lines, `btnOkClick`, `btnPrevClick`, `btnNextClick`, `btnUnloadClick`, the ground's three handlers, `btnRankClick`, `handle`'s thumb
buttons, `invClick`. `InventoryState.cs` replaces `BattleInventoryScreen`, before the first turn and over the battlescape; its briefing and first turn are unchanged. All of the reference's buttons are there; what S8, S9
and later branches bring answers with a code named at the top of the class, and with nothing while an item is held; only the links button then names the Ufopaedia, whose article of the held item it opens in the reference (branch 10).

- **Before the first turn** the battlescape does not exist yet: the state itself applies the environment's palettes (`BattleSprites.ChangePalettes`) and takes the battlescape's base resolution at a resize
  (`Display.ResizeBattlescape`). It has a presentation model of its own; over the battlescape it uses the map's, whose animation goes on.
- **The base resolution** of `maximizeInfoScreens` is set before the state is made, by whoever makes it, since the state is laid out in it. The state gives it back.
- **Another player's action:** the state compares the battle's revision at each step and asks for the view again. In a battle it closes when its unit has no view any more.
- **Another player's first turn** (ADR 0037; decided in the audit's fixes) takes the inventory before the battle along: `FollowsFirstTurn` hears the session's feed, which nothing else reads before the battlescape is there, and replaces the
  screen by the battlescape, with the briefing's turn screen while it is still turn 1, and without a `StartFirstTurn` or a turn-1 save of this client. A battle that ended with it is finished, or its debriefing shown, as on the battlescape.
- **The previous and next unit** centre the battlescape's camera on the unit unless Shift is held (`BattlescapeState.FollowScreenAbove`), also when `Init` goes on to the first unit with an inventory.
- `oxceLinksDisableTextEdit`: the name's press does nothing (`UiOptions.LinksDisableTextEdit`).
- **The host's view** tells also whether the unit was summoned (`Summoned`), and `ItemScripts` (before: `GroundScripts`) covers the carried items, whose values in the client's model are those of when the inventory opened.
- A grenade that was unprimed in the inventory is not told again on the battlescape (`Heard.Used`).

**Compared with the reference's own `InventoryState`**, pixel by pixel with the palettes, for each of X-COM's units of the seven saves of `PrivateBattleMapTests`, in the battle and as before it (130 pictures). It found one fault: the ground's cells at
the screen's right and bottom edge had no border (`SDL_FillRect` cuts the rectangle that `drawGrid` then makes the inner one of), fixed in `Inventory.DrawGrid`. What still differed were the stat lines (S8) and the fuse's mark
until the first step of the animation, for which the reference's widget begins at 0 instead of the battle's step. The comparison was a probe outside the repository, not a test.

The smoke run passes, but its fixed input stays on the geoscape and opens no inventory; `GeoscapeBattleHostTests` opens it through the application's client.

Tests: `InventoryStateTests`, `BattleScreensTests`, `GeoscapeBattleHostTests`, `BattleInventoryLayoutTests` (a second slot's client), `BattleInventoryViewTests`.

## S8 — `InventoryState`, second part (2026-12-27)

Reference: `btnCreateTemplateClick`, `btnApplyTemplateClick`, `onClearInventory`, `onAutoequip`, `updateTemplateButtons`, `edtSoldierPress`, `edtSoldierChange`, the quick search's two handlers, `updateStats`' stat lines, `invMouseOver`,
`invMouseOut`, `think`, `calculateCurrentDamageTooltip`, the tooltips, `btnArmorClick` with an item held, `Mod::getInventoryOverlapsPaperdoll`. `InventoryState` is whole now but for what S9 and later branches bring.

- **The four flows** are one function (`Change`), before the battle and with nothing held. The copied template is the client's; an empty one clears the inventory.
- **The name** is changed by each key (`RenameSoldier`, only when the text changed) and begins without the stat string; the view shows it with the stat string again at the next `Init`. A unit that is no soldier can be typed over and keeps its name, as in the reference.
- **The quick search** finds when the text is entered (Enter, or Escape, which clears it) and when its key takes it away, as `TextEdit::onEnter` does: not at each key, as this record said before.
- **The item under the pointer** (`InventoryState.Pointer.cs`): the host tells whether it is researched, its ammunition's names, the ammunition that is shown in turn, a clip's rounds and an unconscious unit's name (`BattleInventoryItemView`).
  The damage with Alt is a query of its own, `QueryInventoryDamage`, asked when the item or Alt changes: it runs the weapon's bonus rules and goes by the open articles.
- **The unit** (`BattleInventoryView`): the armor's name, the values of the stat lines with whether psi is shown, the place in the craft. `BattleUnitInfo.SoldierName` is the name to edit.
- **The mouse is not moved.** `InventoryState::refreshMouse` warps it by a pixel and back so that the item under it is found again; `RefreshPointer` asks for it directly.
- As in the reference, the split ground button's key turns back (it is at no place, which counts as the left half), and the first motion from a button onto an item clears the item's name until the next motion: the inventory hears of it before the button.
- New rule fields in the content cache (`CompilerRevision` 86): an item's `nameAsAmmo`, a soldier's `showTypeInInventory`.

**Another player confirmed the briefing** (FX-M1; ADR 0037): this player's OK opens the battle where it is, as S7b does with the first turn (`BattleUiContext.FollowsConfirmation`): the inventory, or the battlescape with the turn's screen in turn 1; the
debriefing or what else followed a battle that is over; the crash window or the finish of one whose end is recorded. Only a battle that is still in its briefing brings the briefing back with the code. The crash window's OK follows another player's finish too.

**Compared with the reference's own `InventoryState`** as in S7b, now with the stat lines, the unit's place and the pointer on up to four carried items, on the first with Alt, on the OK button and on the paperdoll: 868 pictures of X-COM's units in the
seven saves, in the battle and as before it. 749 are equal; the other 119 differ in the fuse's mark alone (9 pixels a mark), for the reason that S7b names.

Tests: `InventoryStateTests` (its structural test too), `InventoryStateTests.Pointer.cs`, `BattleInventoryViewTests`, `BattleScreensTests`.

**The audit** (S8-M1 to M4, L1 to L3) found no behaviour that differs, but ported branches without a test, which have one now. The search for an item by its ID makes no enumerators any more, and `InventoryState.Think` does not
ask whether it is the top screen, as only that one thinks; with that the rest of the S7b review's FX-L1 is closed too.

## S9 — The layout windows and the inventory's extended links (2026-12-27)

Reference: `InventoryLoadState`, `InventorySaveState`, `InventoryPersonalState`, `ExtendedInventoryLinksState`; `InventoryState`'s `btnGlobalEquipmentLayoutClick`, `handle`'s digits, `setGlobalLayoutIndex` with the end of `init`, `btnInventoryLoadClick`,
`btnInventorySaveClick`, the three handlers of the personal layout, `btnLinksClick`. The screens are `InventoryLayoutStates.cs` and `ExtendedInventoryLinksState.cs`, what they do in the inventory is `InventoryState.Layouts.cs`.

- **A load** by the window or a number key is done by the inventory's next `Init`, as in the reference; the window's is silent, the key's is heard, also when the host refused it.
- **The number keys** count how often the same key was pressed; any other key and a click in the inventory begin anew. With Ctrl a layout keeps its name and loses its armor, as in the reference.
- **The save window** keeps the reference's ways: an empty layout's name begins as its row's text ("Empty slot 1"), but only a left press chooses a row, a deliberate difference
  by the user's decision (made in S15, ADR 0056). In the reference a right, middle or wheel press chooses it too, and the buttons then save there under an empty name.
- **The personal layout** is ordered by the items' `listOrder` and then by their ids, where the reference leaves items of one order in no defined one. A unit that is no soldier does nothing with its three keys.
- **`oxceMaxEquipmentLayoutTemplates`** has its fallback in one function (`ModUserOptions.EquipmentLayoutTemplates`), for the options of a campaign and for the client's.
- **The links** show the armor and the avatar in a base only (branch 8) and what changes the equipment before the battle only; the notes answer with `InventoryState.NotesCode` (branch 10), the Ufopaedia with its code. The category's own background is not set, as the battlescape's theme replaces it.

**Compared with the reference's own four windows**, pixel by pixel with the palettes, of a soldier in each of the seven saves of `PrivateBattleMapTests`: the load and the save window, with a row under the pointer and with a row's edit open, the personal layout,
and the links before the battle, with large buttons and in the battle. All 56 pictures are equal. The comparison was a probe outside the repository, not a test.

The smoke run stays on the geoscape and opens none of these windows.

Tests: `InventoryStateTests.Layouts.cs`.

## S10 — A unit's page of statistics (2026-12-27)

Reference: `UnitInfoState`; `BattlescapeState::btnStatsClick`, `InventoryState::btnRankClick`, the mind probe of `BattlescapeGame::primaryAction`. The screen is `UnitInfoState.cs`; `BattleMindProbeScreen` is gone, and so is `UnitStatsCode`.

- **What it shows** is one record, `BattleUnitStatsView`: the answer of the new query `QueryUnitStats` for an own live unit, and the content of `MindProbed` (it replaces `BattleMindProbeView`). The host says whether psi and mana are
  shown, as that goes by the soldier's own skill, the option and the research.
- **The previous and next unit** go by the battlescape's selection or, over the inventory, by the units with an inventory; the camera follows, and the unit stays selected when the page closes. Units that "next and
  stop" marked are shown too, unlike by the panel's buttons (`SelectNextUnit` with `IncludeStopped`). While the host runs another player's command the page stays as it is. A mind probe has no other unit.
- **Another player's action** (the reference has none): the page of an own unit shows the change, and closes when the unit is out. A mind probe's page stays as it was.
- **`maximizeInfoScreens`** is set before the page is made and given back when it closes, but over the inventory, whose resolution stays.
- **The bars** (`Bar`): one that is longer than its surface keeps its right border, as `SDL_FillRect` cuts the rectangle that the next one is made from. The comparison below found it.
- **Left out:** the mind probe by Ctrl and the middle click in the debug mode, and the unit's ID after its name (`_debugPlay`), with the debug mode's other actions (ADR 0056).

**Compared with the reference's own screen**, pixel by pixel with the palettes, for every unit on its feet in the seven saves of `PrivateBattleMapTests`, X-COM's and the others', with the two buttons and as under a mind probe: all 468
pictures are equal. In them are mana, psi, wounds, stun and a maximum health above 147. The comparison was a probe outside the repository, not a test.

The smoke run stays on the geoscape and does not open the page.

Tests: `UnitInfoStateTests`; `WidgetsTests` for the bar; the ways in also in `BattlescapePlayTests`.

## S11 — What a unit holds (2026-12-27)

Reference: `AlienInventoryState`, `AlienInventory`; `BattlescapeState::mapClick`. The screen is `AlienInventoryState.cs` with its widget `AlienInventory.cs`; `AlienInventoryCode` is gone. S12 did not fit into the part.

- **The way in** is the middle click on a unit that the side sees, of any side, also an own one.
- **What it shows** is the answer of the new query `QueryAlienInventory`: the name as the mod lets it be known (`showFullNameInAlienInventory`, the mod's and the unit's own), the armor or the soldier's look, what is in the hands, the wounds and the
  fire, and the script values of those items. It is null for a unit that is out or that the side does not see now.
- **The hands** lie by `alienInventoryOffsetX` and, for a big unit, `alienInventoryOffsetBigUnit`; the three globals are `AlienInventorySettings`. The items are animated by the widget's own counter.
- **Another player's action** (the reference has none) is shown, and closes the screen when the host tells no more of the unit, as in S10.
- **Shared with the inventory's widget:** `InventoryGrid` (a place's section and cell, the border of a cell) and `InventoryScene` (the script values of the items shown).
  Not a pure move: the border is now cut at the left and top edges too, as the reference's `SDL_FillRect` does, so a section of the inventory that a mod puts over one of them keeps its border there.
- **Left out:** the numbers of the weapons in the hands with their key, and the mind probe by Ctrl, both of the debug mode (branch 11); the Ufopaedia by the middle click on an item or the armor names its code in a window (branch 10).

**Compared with the reference's own screen**, pixel by pixel with the palettes, for every unit on its feet in the seven saves of `PrivateBattleMapTests`, X-COM's and the others', as it is and with two wounds and fire: all 468 pictures are
equal. No big unit is among them. The comparison was a probe outside the repository, not a test.

The smoke run stays on the geoscape and does not open the screen.

Tests: `AlienInventoryStateTests`; the click in `BattlescapePlayTests`; the globals in `CampaignStartRuleCatalogTests`.

## S12 — The medikit and the scanner (2026-12-27)

Reference: `MedikitState`, `MedikitView`, `ScannerState`, `ScannerView`; `TileEngine::medikitRemoveIfEmpty`. The screens are the files of these names; `BattleItemScreens.cs` is gone, and `BattleScreens` no longer opens a base
resolution for a 640x400 screen.

- **The medikit** has the names of its actions and its image by the item (`RuntimeMedikitLook`: `painKillerActionName`, `stimulantActionName`, `healActionName`, `medikitBackground`). After a heal the first wounded part is chosen; the
  other two leave the choice. A use that cannot be paid closes it, and the battlescape says why; one that
  costs nothing is no action, which closes it without a message; one after which it cannot go on closes it too. With none left a press does nothing.
- **An empty medikit** stays open and does nothing. The host removes a consumable one at its last use, the reference when the screen closes: the screen shows zeros until then, so the player sees no difference.
- **A quantity below zero** never runs out in this screen, as in the reference: the host refused it before.
- **`BattleMedikitView`** has the item's type, the wounds and what is left, and no longer the target's health, stun, morale and energy, which the reference does not show.
- **Another player's action** (the reference has none) is followed by the new query `QueryMedikit`, which answers for the screen that the unit has open; it closes when there is no answer, as in S10. The host keeps
  the screen while a tile of the target is at or beside one of the user's, whichever of them is big. While the host runs another
  command a press does nothing.
- **The scanner** shows `ItemScanned` as it was when the scanner was used, in two pictures by turns; the user's place comes from the client's model.

Compared with the reference's own screens on the seven private battle saves, at 320x200 and 640x400: 1,626 pictures with their palettes, 690 of the medikit (every medikit of the rules, three settings of wounds and
quantities) and 936 of the scanner (every unit as its user, both pictures of the blobs), all equal. The presses were not compared.

Tests: `MedikitStateTests` (also the host's answers), `ScannerStateTests`; the opening from the battlescape in `BattlescapePlayTests`.

The smoke run stays on the geoscape and does not open the screens.

## S13 — The minimap (2026-12-27)

Reference: `MiniMapState`, `MiniMapView`, `BattleUnit::getMiniMapSpriteIndex`, `Options::isPasswordCorrect`. The files have these names; the panel's button and `keyBattleMap` open it.

- **It draws from the client's model:** the terrain by its light (at most seven shades), what the side has not discovered black, the units in three pictures by turns, the items' mark, red when one of them is primed. The red is
  the mod's colour for a path that cannot be paid (the battlescape's `pathfinding`), which TFTD changes; the comparison found this. Items with `hiddenOnMinimap` are left out.
- **The bug hunt's units** that X-COM does not see come from the new query `QueryBugHunt`: place, side and size, without an ID.
- **It moves the camera of the battlescape's own map**, which stays there: by a click, by a drag as on the map (`MapDragScroll`'s options and tolerances, the map's edge, the kept cursor, a release that nobody heard of); the
  buttons and the wheel change the level.
- **Alt** shows the space outside the map (`emptySpace` of the interface `minimap`); with the reference's debug password in the option `password` it is the other way round.
- **Another player's action** (the reference has none) redraws it; it closes when the battle is over or its map has another size. While the host runs another command it stays as it is.
- A frame that `SCANG.DAT` does not have draws nothing. The reference does the same for the terrain, but uses a null pointer for a unit, an item or the empty space.
- **It opens with the battlescape's model** and takes the host's battle at its first step, as another player's action may have come in between.
- **Left out:** the units that nobody sees in the debug mode (`getDebugMode`, `MiniMapView.cpp:120`), with the debug mode's other actions (branch 11).

Compared with the reference's own screen on the seven private battle saves, at 320x200 and 640x400: 840 pictures with their palettes (random places, levels and animation steps, with and without a bug hunt and Alt, a third of
the items on the ground primed), all equal. The clicks and drags were not compared.

Tests: `MiniMapStateTests` (also the host's answer to `QueryBugHunt`); the opening from the battlescape in `BattlescapePlayTests`. No test gives the option `password` its word, which the reference has only as a hash: the comparison is tested with another.

The smoke run stays on the geoscape and does not open the minimap.

## S14 — The hit log, the experience lists, the melee preview (2026-12-27)

Reference: `HitLog`, `TurnDiaryState`, `NoExperienceState`, `ExperienceOverviewState`, `BattlescapeState::handle` and `getMeleeDamagePreview`. The three windows are in `BattleListStates.cs`, the keys in `BattlescapeState.Lists.cs`.

- **`HitLog` is the client's** (`BattleUiContext.HitLog`), written as each event is shown, by ADR 0056's rules. It is empty after a load. X-COM's turn screen begins it, with what the environment did to X-COM when there is such a line.
- **The weapon's line** is written when an attack is chosen (`BattleViewModel.WeaponChosen`): not for a priming, a medikit, a scanner, the psi button, a strike at the terrain or what the checks refuse.
  A strike at a unit that the ammunition stops has it all the same, by the refusal's code (`Attack.StrikeWithoutAmmunitionCode`); a hit chosen during an aim tells by `SkillUsed.AtTerrain` that no unit is in front.
- **Ctrl+H** shows the log, with Alt the turn diary; `oxceDisableHitLog` turns both off. Only in X-COM's turn; the extended links open the diary in any side's (S15).
- **Ctrl+E** names who has gained nothing yet, with Alt in a list; with Shift it shows what each soldier has gained, by the new query `QueryExperience` (X-COM's side only). A click there selects the soldier, when it can be, and shows it, by a new answer of the query: another player may have moved it.
- **Ctrl+M** shows the damage of a strike with the selected unit's weapons, by the new query `QueryMeleePreview`. A weapon without an article of its own is not known (`?-?`), as in the reference.

Differences from the reference:

- The log says nothing of a fight that X-COM neither fights nor sees (ADR 0056).
- A click on a soldier whose body is carried leaves the camera, where the reference centres on the place -1, -1, -1 (ADR 0056).

Compared with the reference's own windows on the seven private battle saves, at 320x200 and 640x400, with made-up logs and experience: 252 pictures with their palettes, all equal; and 2,385 previews of a strike by its
`getMeleeDamagePreview`, all equal. The infoboxes, the clicks and the log of a played battle were not compared.

Tests: `BattleListStateTests` (the windows and the two queries), `BattlescapePlayTests` (`BattlescapePlayTests.Lists.cs`: the log, its place in the battle, the keys).

The smoke run stays on the geoscape and shows none of this.

## S15 — The extended links, the briefings, the crash (2026-12-27)

Reference: `ExtendedBattlescapeLinksState`, `BattlescapeState::btnShowLayersClick` and `handle`'s Ctrl+B, `BriefingState` with `infoOnly`, `AliensCrashState`, `BriefingLightState`.

- **The links** (`ExtendedBattlescapeLinksState.cs`, with the inventory's over `ExtendedLinksWindow`) open by the panel's layers button with `oxceLinks`, in any side's turn. Each button closes the window and does what the key does; the night
  vision, the lights and the music only in the player's turn. The notes answer with branch 10's code, the music with branch 5's, the debug mode with `DebugModeCode` (branch 11), whose other text for the last button comes with it.
- **The briefing again** is the new query `QueryBriefingAgain(ofCraft)`. As in the reference, Ctrl+B names the craft in the battle and the links do not, so a mission without a deployment of its own has its UFO's briefing by the key only.
- **`AliensCrashState`** replaces `BattleCrashScreen`. A refusal of the debriefing, which the reference has not, is shown by an `InfoboxState` over it, and OK tries again.
- **`BriefingLightState`** is in the harness only; branch 7 opens it. What it shows is the new query `ICampaignMissionInfoQuery`: the host leaves out the armors whose article the player does not have.
- **From S9:** in the layouts' save window (`InventorySaveState`) only a left press chooses a row (ADR 0056). `ListSaveState` did so already.
- **S14F-L1 closed:** a click in the experience overview on a soldier that moved and then died centres on where it lies, by `BattleExperienceView.Lost`.
- **Older fault closed (S15-H1):** in the campaign's debug mode every article with `disabledBy` was closed in a battle, for the cursor's numbers, Ctrl+M, the inventory's search and its damage tooltip (`InventoryDamage`). The host's `BattleResearchGate.IsResearched` now tells
  only what is really researched; who asks as `isResearched` does by default also asks for `DebugMode`.

Compared with the reference's own screens on the seven private battle saves, at 320x200 and 640x400: 3,702 pictures with their palettes, all equal. The links with their three options, the crash, the briefing read again of the save's
mission and of the mods' deployments, and `BriefingLightState` of the same deployments, also with its armors, once more in the debug mode, where Rosigma names some (at 640x400 every fifth deployment). The clicks were not compared.

Tests: `BattlescapePlayTests` (`BattlescapePlayTests.Links.cs`), `BattleFirstTurnTests` (the query of the briefing), `BattleEndScreenTests` (the crash), `BriefingLightStateTests`, `StrategicMissionInfoTests`, `InventoryStateTests.OnlyALeftPressChoosesARowToSaveIn`,
`ListSaveStateTests.AMiddleClickChoosesNoRow`, `BattleCursorQueryTests.TheDebugModeOpensAnArticleButDoesNotCloseIt`.

## S16 — The debriefing (2026-12-27)

Reference: `DebriefingState` (the constructor, `init`'s lists, `applyVisibility`, the tooltips, the buttons), `State::setWindowBackground`.

- **`DebriefingState`** replaces `BattleDebriefingScreen`: the three pages that one button turns, the recovery and the total placed below the rows above them, the soldiers' growth with the headings' tooltips, the items with their ammunition
  indented in the totals' colour. The old screen's keys for the pages, Sell and Transfer are gone, as the reference has none.
- **Sell and Transfer** answer in a window with branch 9's codes. Transfer needs a second base, which the report now tells (`HasOtherBase`), as it tells which items are ammunition (`IsAmmunition`).
- **The deployment's cutscene** is named once in a window over the screen, where the reference plays it (branch 11). The music is branch 5's.
- **The background** can change with a research (`upgBackgroundImage`), by the new query `QueryResearched`.
- **`BattleEndingScreen` stays:** it never stood before the debriefing, but in its place when the battle ends the campaign. Branch 11's videos replace it.
- **Still different:** in a game before its first month (a quick battle) the reference's OK goes to the main menu, the port's to the geoscape, as before (branch 11).
- **While the session runs a command** (another player's end of a turn, in a next stage or a battle that followed at once) the host answers no query. What another player's finish leads to waits for it: `BattlescapeState.Hear` and
  `BattleUiContext.HearOthers` leave the feed as it is. Before, a next stage heard then was lost, and a debriefing whose background a research may change threw. The OK of `DebriefingState` and of `BattleAfterScreen`'s windows is refused with
  `session.command-running` and pressed again. S17 closed what that left open.
- **S15F-M1 closed:** a test for the mana that the debug mode unlocks (`ManaUnlocked`). **S15F-L1 closed:** S15's record names the damage tooltip.

Compared with the reference's own screen on the seven private battle saves, at 320x200 and 640x400: 448 pictures with their palettes, all equal. Each battle won and aborted, with up to 18 more rows, 30 more soldiers and the stores' gains
added, with one base and two, each page and a tooltip. The screen was given the reference's own rows. Of the port's report the debriefing oracle (branch 7 of phase 7) compares the rows with their scores and order, the rating, the items with their quantities but without their order, and which
soldiers have grown; the rest of what the screen shows has the port's own tests only. The clicks were not compared.

Tests: `DebriefingStateTests`, `GeoscapeBattleHostTests.TheDebriefingsBackgroundFollowsTheCampaignsResearch`, `GeoscapeBattleHostTests.AnotherPlayersFinishHeardWhileTheSessionIsAtWorkOpensTheDebriefingAfterIt`, `BattleFinishTests` (the report's two new fields, its recovery's heading, `SellShown`, the items' order and what is
left out of them), `BattleEndScreenTests`, `BattleAfterScreenTests`,
`BattlePanelQueryTests.TheManaHasABarWhenTheModHasItAndItIsKnown`.

## S17 — The windows after the debriefing (2026-12-27)

Reference: `DebriefingState::btnOkClick`, `CannotReequipState`, `PromotionsState`, `CommendationState`, `CommendationLateState`, `SoldierCommendations::getDecorationLevelName`, `State::setWindowBackground`.

- **The chain** (`BattleUiContext.ShowAfterDebriefing`): each window opens when the one before it has left the stack, in the order in which the reference's pushes are shown. A lost base has the medals, the event and the save only.
  `BattleAfterScreen` keeps the stores with the containment, and the event, as two separate openings.
- **`CannotReequipState`** and **`PromotionsState`** replace two of `BattleAfterScreen`'s windows. Manufacture and Purchase answer with branch 9's codes. A list of items that are all found again still opens an empty window, as in the reference.
- **`CommendationState`** and **`CommendationLateState`** are new. The soldiers with one medal share its row; each medal with a noun has its own, also when two soldiers have the same. An empty row stays below the last, unless that is the mod's last
  medal. A click on a medal answers with branch 10's code when its name opens an article as in `Ufopaedia::openArticle` (`CampaignState.OpensArticle`: the name's, the one with `_UC` or one that needs it, of those listed). The dead's music is branch 5's.
- **The report** names the soldiers (`CommendedSoldier`: name, rank, kills, `CommendationAward`s with the level's name, the article and whether the medal is the mod's last). The monthly event has the same, and its popup now names the soldiers
  and counts the levels as the window does.
- **The starting medal** (`STR_MEDAL_ORIGINAL8_NAME`) is never shown: `Mod::newSave` makes it old when it gives it. For a commendation without criteria the reference reads past the end of a map; the port leaves no level out.
- **S16F-H1 closed:** `GeoscapeClient` remembers that the battle it shows is over (`_battleOver`) and looks for the next one once its windows are gone. **S16F-H2 closed:** `CampaignLogisticsClient` refuses a key while the session runs a
  command. The geoscape itself had the same fault (its keys for the bases, the funding and a new base, the site, the name, a popup's choice, an interception's buttons): `GeoscapeClient.RefusedWhileBusy`.
  **S16F-L1 closed:** `BattleAfterScreen` refuses only its buttons, and the refusal goes with its reason.
- **The options while the session runs a command** (S17-H2, an older fault): `GameSession.SetOptions` refuses them at once, where the frame waited for the rest of the turn, and the page keeps its draft. Options that the campaign took before
  (the display's question was open) reach the geoscape during a command without a question to the host, and its labels follow at the first step after it (`GeoscapeClient.UseOptions`), where it threw.
- **Battles that other players begin and end while this one reads a debriefing:** what they led to opens once its last window is gone, before a battle that runs by then (`BattleUiContext.ShowEndingsHeard`). Nobody saw it before. The host does
  not say whether this player had a unit in them, so a player without one sees the report too.

Compared with the reference's own screens on the seven private battle saves, at 320x200 and 640x400: 392 pictures with their palettes, all equal (132 different ones). Seven sizes of each window: up to 36 items, five promotions, and 18 soldiers with
Rosigma's commendations, with and without nouns; the plain games have no commendations, and Rosigma's soldiers there no promotion. The pictures were taken before any input: a scrolled list and a marked row were not compared.

Tests: `AfterDebriefingStateTests`, `BattleAfterScreenTests` (the chain, the lost base, the busy session), `BattleDebriefingStatisticsTests` (names, ranks, kills, levels, the articles a name opens, no starting medal), `StrategicMonthlyCycleTests`,
`GeoscapeBattleHostTests.ABattleThatFollowsWhileTheDebriefingIsOpenOpensAfterItsLastWindow`, `TheEndingsHeardWhileTheDebriefingIsOpenAreShownAfterItsLastWindow`, `AKeyInTheBaseScreensOverTheLastWindowsIsRefusedWhileTheSessionIsAtWork`,
`WhatAsksTheHostInTheGeoscapeIsRefusedWhileTheSessionIsAtWork` and `NewOptionsNameTheGeoscapeAgainOnceTheSessionIsDone`, `GameApplicationTests.TheOptionsOverASessionAtWorkAreTakenWholeOnceItIsDone`,
`GeoscapeClientTests.ANameWaitsWhileTheSessionIsAtWork`.

## S18 — `autoCombat`'s rules (2026-12-27)

Reference: `BattlescapeGame::think`, `handleAI`, `popState`, `endTurn` and the constructor, `BattleUnit::isAIControlled`, `BattleUnit`'s constructors (`_allowAutoCombat`), `UnitWalkBState::think`. The rules are in `BattleAutoCombat.cs`, the contracts in
`BattleAutoCombatContracts.cs`. No client sends the commands before S19, so with the option on nothing plays by itself in the app yet.

- **The switch:** `BattlePathingOptions.AutoCombat` is what every slot starts at, `AutoCombatSwitches` what the players set since. `SetAutoCombat(unit, on)` names any unit of the sender, dead or alive. `autoCombatEachCombat` off turns all off when the
  battlescape opens and when a battle is loaded, `autoCombatEachTurn` off at X-COM's new turn; each slot then hears `AutoCombatChanged`, alone, also if its switch was off (S19). A load raises nothing that a client hears. `UseOptions` and the next stage keep the switches.
- **The step:** `PlayAutoCombat(unit, selected)`, a background command like `EndTurn`: a panic or one think and its action, or the next selection (`UnitSelected` with `Centers`, or `AutoCombatFinished` when none is left). It is refused with the switch off
  (`battle.auto-combat-off`), for a unit the player plays himself (`battle.auto-combat-unit-played`), and up front when the end of the turn would be. The counter and the aggro sound's flag are the slot's.
- **The turn's end** comes without a confirmation, inside the step; not while another player of the side has a unit that can be selected (ADR 0056).
- **The flags:** `SetUnitAutoCombat` sets `AllowAutoCombat` and `LeeroyJenkins` of the unit, not the soldier's; the second is not saved, as in the reference, and goes to the next stage. The defaults of vehicles and of the other sides' units follow
  `autoCombatDefaultHWP` and `autoCombatDefaultMindControl`. `autoCombatDefaultRemain` is for a unit of no side, which there is none of, so the port does not read it.
- **`QueryAutoCombat`** gives the slot's switch and its units with their flags, for `SoldiersAIState`.
- **`popState`'s warnings** of the player's units come as `AiActionStopped`, and those of a walk that began as `UnitWalkEnded.Result`. It and `UnitAutoCombatChanged` reach the unit's whole side, as
  `UnitAttackStopped` does; a client warns of its own units (S19). `AutoCombatFinished` reaches its player alone.
- **Found by the comparison:** the AI walked a unit whose armor may not move (`allowsMoving`), here Rosigma's turrets down a lift, on any side; `RunWalk` refuses it now. A panicking one does not flee either.
- **`battle.auto-combat-unsupported` is gone**, with the whole gate over the options: a battle refuses none, and `CampaignState.SetOptions` returns nothing. `GameSession.SetOptions` still refuses while the session runs a command.
- **Left out:** `_debugPlay`, which goes on instead of ending the turn in the debug mode (branch 11).

**What compares it with the reference.** The reference itself played X-COM's turn with `autoCombat` on, headless, on the seven private battle saves that no panic starts (two of them hold the same battle), think by think to the end of
the turn. After each think the selection equals the port's, and so do the place, facing, time units, energy, health, stun, morale, status, kneeling and `reselectAllowed` of every unit in play and the acting unit's `wantToEndTurn`: 662 thinks (515 different). Both sides' random numbers were held at
their lowest value, so that each draw gives the same however many there are; the outcomes of real draws were not compared. The acting unit used the brutal AI throughout, as X-COM's units always do (`BattleUnit::isBrutal`) unless their unit rule says
not. The probe and the test are not in the repository (`.agent-tmp/ac`), so nothing repeats this comparison.

Two things were left out of it, and both are harmless:

- **`wantToEndTurn` of the other units, which does differ:** an alien that spends its last time units on a reaction shot has it set in the reference and not in the port. A reaction's action has `tuBefore` 0 (`BattlescapeGame.h:92`), so `popState` takes 0 units left for an action that did
  nothing. Only `handleAI` reads the flag, for the selected unit on its own turn; `prepareNewTurn` and a mind control clear it before that, and no save has it.
- **The place, facing, `reselectAllowed` and `wantToEndTurn` of a dead or unconscious unit:** the port gives a unit off the map no place, where the reference keeps the last one. Such a unit does not act, and where its body lies is its item's place, which was not compared.

**What rests on the port's own tests:** the switches, flags, options and defaults, several players, the events and who hears them, the refusals, the panic in a step, Leeroy Jenkins, and what follows the turn's end. The oracles in the repository compare the shared AI on the
hostile side only.

**S17's findings closed here:** S17F-M1 (the starting medal, by a test through `CampaignFactory.Create`), M2 (a hidden medal that only a lost soldier has), M3 (what other players' battles led to, heard over a screen of the battle: the client takes the feed up to an ending
and shows one after the other; what began before an ending, a next stage too, is over with it, over the briefing, the inventory and the crash window as well), M4 (`BattleScreenBase` goes with the last of branches 7, 9 and 11), L1 (a refused Cancel of the options), L2 (the campaign's end heard over the debriefing).

Tests: `BattleAutoCombatTests`; `BattleNextStageAdoptionTests` (the next stage), `UserOptionFirstLoadTests` (a load), `CampaignSetOptionsTests`, `BattlePanicTests` (a flight without moving), `BattleEndTurnTests` (a loaded panic that waits), `BattleEndScreenTests` (an ending after a stage).

## S19 — `autoCombat` played, `SoldiersAIState` (2026-12-27)

Reference: `BattlescapeGame::think`, `handleAI`, `setupCursor`, `BattlescapeState::handle` and `btnAIClick`, `SoldiersAIState.cpp`. The client's side is `BattlescapeState.Auto.cs` and `AutoCombatSwitch.cs`.

- **The loop:** once a step is shown whole, with the battlescape on top, no command running and nothing left to show, the client sends the next `PlayAutoCombat`. Before that it asks `QueryAutoCombat` whether the AI plays the selected unit. Where it cannot go on (a unit
  of the player's own, a refusal, nobody left), it asks again only after an event, another selection or new options, so an idle frame costs what it does with the switch off.
- **The option:** `UiOptions.AutoCombat`. It takes `AutoCombatChanged` when the battlescape shows it, so that a new turn turns it off only after the aliens' turn was seen, and at once from a batch that nobody shows (`BattleSessionFeed.TellAutoCombat`).
  Every battle that opens is compared with `QueryAutoCombat`, unless the player has a choice that was not sent, as after a press in the step that ended the last stage. A change by the key or in the options is sent once (`AutoCombatSwitch.Send`).
  `GameSession.FollowAutoCombat` gives the campaign what was written, so that the next battle starts from it, and `GameApplication.CampaignOptions` keeps it from a mod's fixed value.
- **The keys:** Ctrl + `keyToggleAutoPlay`, with the infobox, and `keyAIList` with any modifier, in any side's turn, but not while an action of the player's own hides the pointer. Both default to letters that have other uses: Ctrl+C changes the map's single layer
  and opens the list, as in the reference. While a command runs the list waits for its end.
- **Meanwhile:** the pointer stays, and the map's cursor goes only for an attack or a panic. The wheel, the map's drag and the buttons and keys that ask no `allowButtons` in the reference work, but for what ADR 0056 names (`PressWhileAiPlays`); a window that asks the host waits for
  the step that runs and holds the next one (`Ask`). The panel and the map take no order. The camera follows the selection. A client warns only of its own units.
- **`SoldiersAIState`:** the left button turns whom the AI plays, the right one who charges, each by a command, and the row shows the host's answer. `BattleAutoCombatUnit` has the name, with the stat string cut to 19 characters, and the rank.
- **S18's review closed here:** L1 (the feed and the comparison above), L2 (ADR 0056 says who hears `AiActionStopped` and who warns), L3 (`ANewTurnStartsTheCounterOfEverySlotOver` has a unit of a second slot).

**What compares it with the reference.** `SoldiersAIState` in 98 pictures (48 different) of the seven private battle saves, at 320x200 and 640x400, with up to 15 units and mixed flags: all equal. The probe and the test are not in the repository.
The loop itself has no oracle. On the seven saves it played X-COM's turn without a press: to the player's next turn in the two UFO battles, one TFTD and one Rosigma battle, to the loss of the other TFTD battle in the aliens' turn, and for the 130 to 146 steps
that a minute gave in the other two Rosigma battles. It never stood idle, and the model equalled the host's view in the three Rosigma battles where a run was cut. A Rosigma step takes about 0.4 seconds with what it shows, in a debug build, and the aliens' turn after it took over two minutes there.

Tests: `BattlescapePlayTests` (`BattlescapePlayTests.Auto.cs`), `SoldiersAIStateTests`, `BattleAutoCombatTests`, `GameSessionTests.AnAutoCombatWrittenInABattleIsTheNextOnesOnceTheHostIsFree`, `GameApplicationTests` (an `autoCombat` that a mod fixes), `PrivateBattleScreenPlayTests.TheAiPlaysATurnAndTheModelIsTheHostsView`.

## S20 — The old screens, the options, the acceptance (2026-12-27)

- **The review of S19's fixes** (nine findings) is closed first. A press that skips what the AI does is no click on the map when it is released (`BattlescapeState._spentPresses`). A save takes what the rules did to the switch, although the turn is still to be shown (`BattleUiContext.Saved`,
  called by `GameSession.Write`), and so does another player's next stage in a batch of its own. The links' Briefing and Notes wait for the host as their keys do (`ShowFromHost`). An aim stays with its unit while the AI plays it (`BattleViewModel.Begin`, `EndAimAfter`).
  Ctrl, Shift and Del takes the time units between two steps of the AI (`ClearAllTimeUnits`), also when a window is asked for in the same step. `--campaign-sdl` writes the options after its last save, which may change them. ADR 0056 names what is not as in the reference while the AI plays.
- **The old screens:** no 640x400 screen of the battle is left but `BattleAfterScreen` and `BattleEndingScreen`, and `BattleScreenBase`, `BattleUiContext` and its colours have only what these two use. `BattleScreens` keeps
  `Push` and `Replace` for a 640x400 client (the bases over the debriefing's windows and the two screens); its info screens are `maximizeInfoScreens`', which the ported ones use.
- **The options:** each one of [branch 3's table](battle-map-status.md#s23--the-end-of-the-old-client-2026-12-25) for this branch is read and has a test that names it, or is in a row with its owner there. `autoCombatDefaultSoldier` had none (`BattleAutoCombatTests.TheSoldiersOfANewCampaignFollowTheirOption`; S21 gave it to every other new soldier).
  `includePrimeStateInSavedLayout` and `autoCombatDefaultSoldier` are the campaign's (`CampaignOptions`). `keyBattleVoxelView` did nothing and said nothing; it now names branch 11, also while the AI or others play. `keyInventoryArmor` drops the held item with
  `oxceInventoryDropItemOverPaperdoll`, as the armor's button does.

**The acceptance**, by its points in the plan:

| Point | Test |
|---|---|
| A soldier of a UFO, a TFTD and a Rosigma battle equipped by hand, by a copied template, a global and a personal layout and the automatic equipment; the layouts the same after a save and a load | `PrivateBattleAcceptanceScreensTests` (three classes), by keys and clicks from the briefing on |
| The inventory costs what its labels say | The same; `InventoryPlayedTests.InTheBattleAMoveIsPaidAndOneThatCannotBeLeavesTheItemHeld` |
| The items' light and the falls come at its close | `BattleInventoryOpenTests` (`TheItemsLightAndTheSightFollowAtTheClose`, `AFlareThatIsDroppedShinesFromTheClose`, `TheChangesOfAnOpenInventorySettleTogetherWhenItCloses`) |
| Every key and button of the battlescape | `BattlescapePlayTests.EveryKeyOfTheBattlescapeOpensItsWindowOrDoesItsWorkOrNamesItsBranch`, which goes through the option catalogue, and `EveryButtonOfTheBattlescapeOpensItsWindowOrDoesItsWork`; those with Ctrl in `WhileTheAiPlaysWhatAsksNoAllowButtonsWorks` |
| A private battle won and debriefed to the geoscape | `PrivateBattleAcceptanceScreensTests`; the test kills the aliens that are left |
| Two turns by `autoCombat`, stopped and taken over between two actions | The same battles in `PrivateBattleAcceptanceScreensTests`. `PrivateBattleScreenPlayTests.TheAiPlaysATurnAndTheModelIsTheHostsView` plays one on branch 3's saves |
| No view or event tells what a side does not know | `PrivateBattleAcceptanceScreensTests` (units, their pages and inventories), `BattleEventFilterTests`, `BattleAcceptanceTurns` |
| A layout that is too long or names what may not be there is refused before any change | `BattleInventoryLayoutTests` (`battle.inventory-layout-*`), `BattleInventoryLayoutTests.Stored` |
| The screen inventory; no refusal of what the hand-off gives branch 4 | [`screen-inventory.md`](screen-inventory.md) (25 of 25). The client's codes that are left name branches 5 and 8 to 11 |

The Rosigma save's craft holds one launcher, so the test lays four more of what its soldiers have beside it.

Weaker than the plan's words:

- The aliens that are left at the end are killed by the test, not by the units.
- The items' light and the falls are tested on a made arena alone (`BattleInventoryOpenTests`), on no private terrain.
- A copied template that lacks items on the ground passes with a part of them and the warning (`PrivateBattleAcceptanceScreensTests.Equip`), so a full copy is not proved on private data; `InventoryStateTests.ACopiedTemplateIsPutOnAnotherUnitAndAnEmptyOneClears`
  has one of a single clip on an arena.

Tests: those above, `BattlescapePlayTests.Auto.cs`, `GameApplicationTests.ASaveOfABattleTakesWhatTheRulesDidToAutoCombatBeforeItIsShown`, `GameApplicationTests.TheCampaignCommandWritesTheOptionsAfterTheSaveThatChangesThem`,
`InventoryStateTests.TheArmorsKeyDropsTheHeldItemWithTheOption`.

## S21 — The branch audit, first part (2026-12-28)

The findings on S1 to S17 and on the fixes that S20 made. Each code change has a test that fails without it.

- **What a summoned unit of X-COM's brings** (A-H1, older than the branch) is its own: it is equipped as an alien is, not held to one of a kind or its strength, and leaves the battle with it (`UnitEquipment.AddItem`; `BattleAbortTests.ASpawnedPlayerUnitBringsItsOwnThingsAndTakesThemAway`,
  and for a fixed weapon and its clip `BattleFirstTurnTests.ATankSpawnedByAGrenadeIsArmedWithItsWeaponAndClip`). The private deployment saves `rosigma-terror` and `rosigma-custom-ufo`, which the port writes, had the old flag on the weapons of the two Impulsor turrets
  that the briefing spawns for X-COM (`SavedBattleGame::createTempUnit` marks them as summoned before `BattlescapeGame::spawnNewUnit` arms them): both were written again, with nothing else changed, and their six oracles captured again.
- **`battleAutoEnd`** no longer refuses the unload and the priming (A-L1; `BattleAutoEndTests.ABattleWhoseEndOfTheTurnWouldBeRefusedStillUnloadsAndPrimes`), and a hand has one cell whatever a client names (B-L1; `BattleInventoryLayoutTests.AHandHasOneCellWhateverAClientNames`).
- **Another player's command** (C-M1, D-M1, E-L4): the inventory, its OK, its save window and the battlescape's windows keep what they have or wait (ADR 0056; `InventoryStateTests.WhileTheHostRunsAnotherCommand...`, `ASaveWhileTheHostRunsAnotherCommandLeavesTheWindowWithItsName`,
  `BattlescapePlayTests.AWindowsKeyWaitsForAnotherPlayersCommand`, `TheKeysAreSilentWhileTheHostThinks`).
- **Several players before the battle** (C-M2, F-M1): one with vehicles alone waits for the one who equips (`BattleInventoryLayoutTests.BeforeTheFirstTurnAPlayerWithVehiclesAloneWaitsForTheOneWhoEquips`), and the OK of a battle that is over leaves the next one's briefing alone
  (`BattleEndScreenTests.TheOkOfABattleThatIsOverLeavesTheNextOneAlone`).
- **The allocation at each pass of an open screen** (E-L1; S13's review measured it and took the query proxy for the cause): the question for the battle's revision worked out the whole viewer. It asks now only whether the player has a unit (`IBattleControllerQuery.AnyController`), without a list or a closure
  (`MiniMapStateTests.ToAskAtEachPassWhetherTheBattleHasChangedAllocatesNothing`, `BattleSessionQueryTests.TheRevisionIsToldToAPlayerWithAUnitOfItsOwnOrOneThatAnotherSideHolds`).
- **The hit log** begins a line for each weapon of other players' attacks (E-L2; `BattlescapePlayTests.AnotherPlayersAttacksHaveALineOfTheirWeapon`, `TheLogGoesByWhoseUnitAttacksAndNotByWhoseCommandItWas`).
- **The place of a held soldier** that X-COM does not see is not told (E-L3, a deliberate difference, ADR 0056; `BattleListStateTests.TheHostTellsThePlaceOfAHeldSoldierOnlyWhileXcomSeesIt`).
- **`--campaign-sdl`** writes the options also when the save throws (`GameApplicationTests.TheCampaignCommandWritesTheOptionsAlsoWhenTheSaveThrows`).
- **Documents:** the plan's checks of a layout, the inventory with a base (branch 8), the debug mode's ID and the quick battle's windows (branch 11), ADR 0056 on the aim after a throw and the promoted of a lost base, and older records that named replaced screens.

The inventory's unload button plays the drop's sound by the depth, as each drop does, where the reference takes the surface's also under water (`getSoundByDepth(0, Mod::ITEM_DROP)`, `InventoryState.cpp:1234`): a difference that is kept and that branch 5 will make heard.

## S21 — The branch audit, second part (2026-12-28)

The findings on S18 to S20 (G), on the branch as a whole (X) and on the first part's fixes (1F). Each code change has a test that was seen to fail with the change taken out.

- **The AI and several players** (G-M1): a turn whose screen closes while another player's step runs opens once the step has ended (`BattlescapeState.OpenTurn`; `BattlescapePlayTests.ATurnWhoseScreenClosesDuringAnotherPlayersStepOpensAfterIt`).
- **A save or a load that meets a step of X-COM's AI** waits for its end (G-M2, `IGameApplication.SaveWaits`, ADR 0054; `GameApplicationTests.AQuickSaveOrLoadDuringAStepOfTheAiHappensAfterIt`, `SaveGameStateTests.TheSaveWaitsForAStepOfTheAi`, `LoadGameStateTests.TheLoadWaitsForAStepOfTheAi`).
- **`autoCombatDefaultSoldier`** is what every new soldier starts with (G-M3): `SoldierGeneration.Generate` asks for it, so a manufactured, an event's, a recovered and a cloned one have it, and one of a save without the key
  (`StrategicWorldHuntingTests.ManufacturedSoldiersMatchNativeCallerAndPendingNameRetries`, `StrategicReadinessRegressionTests.ACloneStartsWithTheOptionOfTheAi`, `CampaignLogisticsTests.ASoldierOfASaveWithoutTheAisKeyHasTheOptions`).
- **The unattended run of the whole flow** (X-M1) stopped at the debriefing since S16. It closes the windows after a battle again and names the state it stops at (`GameApplicationTests.AnUnattendedRunClosesWhatFollowsABattleAndNamesWhatStoppedIt`).
  `--sdl-menu-smoke` passes with an xcom1 and an xcom2 battle save, through the debriefing to the geoscape.
- **While the host runs another player's command** no name's edit begins and what was typed is sent after it (1F-M1; `InventoryStateTests.WhileTheHostRunsAnotherCommandNoNameBeginsAndWhatIsTypedIsSentAfterIt`, `ANameTypedWhileTheHostRanAnotherCommandIsSentBeforeAnOkOrANewEdit`),
  and a window that was asked for does not open when the command ended the turn (1F-M2; `BattlescapePlayTests.AWindowsKeyDoesNothingWhenAnotherPlayersCommandEndedTheTurn`),
  nor after the own AI's step that ended it, while that is still shown (`AWindowsKeyDoesNothingAfterTheStepOfTheAiThatEndedTheTurn`). A press on the inventory's links button is no name's and says nothing of the command. ADR 0056 has the first two.
- **The hit log** goes by whose unit attacks (1F-L1; `BattlescapePlayTests.TheLogGoesByWhoseUnitAttacksAndNotByWhoseCommandItWas`), and the battle's feed allocates nothing when nothing was heard (X-L2; `MiniMapStateTests.ToHearNothingAtEachPassAllocatesNothing`).
- **Three refusals** name their branches (X-L1). **Tests** that held less than their names said hold it now (1F-L2, 1F-L3), and summaries and older records are corrected (G-L1, X-L4, 1F-L4).

**Left open:** X-L3, the closing and following that `MiniMapState`, `MedikitState`, `ScannerState`, `UnitInfoState` and `AlienInventoryState` repeat (in "Left to build on").

## Left to build on

From branch 3 (its [own list](battle-map-status.md#left-to-build-on) has the details), by the name of the entry there:

- **Every screen:** "Host and stack", "S9" (`BattleScreens.Push`, `Replace`, `OpenInfoScreen` and `CloseInfoScreen` for
  `maximizeInfoScreens`), "Widgets and input", "Tests" and "Tests (S23)" (`ScreenHarness`, `BattleScreenMods`, `BattleTestSupport`).
- **The battlescape's keys and windows (S10 to S15, S19):** "S16", "S17", "S17b" (`BattlescapeState.Act`, `Warn`, `HandPanel`,
  `ShowTouchButtons`), "The battle's client"; `BattlescapePlayTests.Playing` to play them.
- **Item and unit pictures (S6, S7, S11, S13):** "S7" (`GameContent.BattleSprites`), "S12" (the item scripts), "S13"
  (`RuntimeHeldItemLook`), `RuntimeArmorPresentation.SpriteInventory`; "S8" and "S10" (`BattlePresentationModel`, `Camera`) for the minimap.
- **Events and sounds (S3, S14):** "Events and queries", "S4" (`ShownItems`), "S6" (`BattleSoundHeard`), `BattleEventFilterTests`.
- **The AI played (S18, S19):** "S18b, S19" (`BattleAnimator`, a walk asked for step by step), "S22" (what the hidden turn does).

From this branch:

- **S1:** a new rule of the inventory goes into `BattleInventory` (what it newly needs of the battle into its two interfaces); a new
  battle command is one line of `BattleRuntime.Commands`, with its reason without a battle. A command that can take
  no unit out and move no objective is also named in `BattleRuntime.CannotEndTheMission`, else `battleAutoEnd` may refuse it
  (`CloseInventory` is named there too, though a fall can end the mission: a close is never to be refused). A component without a battle in a test:
  `BattleInventoryComponentTests.World`.
- **S2:** a command of the inventory's screen that keeps it open is named in `BattleRuntime.KeepsInventoryOpen` (S4, S5), and applies its
  change through `Applied`, which leaves the settling to the close. A client
  that shows an answer may find events before the refusal. A test sees the close by a unit that falls:
  `BattleInventoryOpenTests.InTheAir`.
- **S3:** `BattleOptions.FuseTypeOf` is the only way to ask whether a fuse is set by the player (S4's copied template, S7's prime
  menu). The hit log goes by `UnitHit.Size` and `ReactionFireBegan`; S14 shows both.

- **S5:** with a base (branch 8) a layout's armor is changed before the layout is applied (`loadGlobalLayoutArmor`, `btnApplyPersonalTemplateClick`).
- **S6:** `ArrangeGround(step)` turns the page; `Show(view)` takes the host's view (only when it changed: it draws all) and keeps the ground's layout until an unknown item lies there. Whoever has the host take the held
  item calls `Hold(null)` before `Show(view)`, or its pile's number is one too high. The mod for tests is
  `BattlePanelFixture`, which has four sections.

- **S7:** `Inventory.Play` (`InventoryPlay`) makes the widget playable; `Unload()` is the unload button's, `QuickDrop()` the paperdoll's (S8), and both say whether the host did it. The widget shows its own answers, warnings
  and sounds; the screen's handler (`OnMouseClick(handler, 0)`) runs after the click.
- **S7b:** `InventoryState.Hook` has every button and key; `Refuse` says nothing while an item is held. `_parent` is the battlescape below, null before the battle. `Init` runs again when a window over the state closes, so a window changes the host
  and the state shows it. `UpdateStats` follows each change. `InventoryStateTests.Playing` plays the screen over a duel, in the battle or before it, with more units and a chosen answer of the host.

- **S8:** a flow that changes all that a unit carries goes through `InventoryState.Change` (the command, the refusal's text, the missing items' warning, the ground), and through `ChangeAndSound` when only a change is heard. `BeginName` hides the links' button until the
  next `Init`. `RefreshPointer` follows a change under a resting pointer. The digit keys stay the text's while `NameEdit` or `QuickSearch` has the focus. A test's own rules over the pictures' mod: `Playing(changes:)`; `Playing.Move` moves the pointer.
  `BattleUiContext.HearOthers` is what a screen hears before a battlescape is there.

- **S9:** a window over the inventory takes what it shows and what it does as parameters, not the inventory; the inventory opens it and does the work (`InventoryState.Layouts.cs`). `ExtendedInventoryLinksState` has the base's two
  buttons with `inBase` (branch 8 gives `InventoryLinks` their actions). `InventoryState.NotesCode` is branch 10's. `Playing.Opened<T>()` waits in a test for the window that opens over the inventory to have grown.

- **S10:** a screen over the battlescape that selects another unit sends the command itself and calls `BattlescapeState.FollowScreenAbove`: while it is covered the battlescape shows no event, so its own buttons
  would refuse the second press. `IBattleViewQuery.QueryUnitStats` answers for an own unit; `BattleState.StatsOf` makes the same page of any unit (the mind probe's).

- **S11:** a screen without a line for warnings shows a refusal's code by an `InfoboxState`. A picture that only some mods have comes into a test by the `changes` of `BattleScreenMods.Context`, as another name for a file of the fixture
  (`AlienInventoryStateTests.Picture`).

- **S12:** `BattlePanelFixture` has the pictures of both screens; the frames of `MEDIBITS.DAT` have nine rows each, so that a click finds a part.

- **S13:** a screen over the battlescape that shows the whole battle makes its own model by `BattlePresentationModel.From` when the revision has moved (`MiniMapState.Follow`): the battlescape's own waits until it is on top again.
  `BattlePanelFixture` has 60 frames of `SCANG.DAT`; the objects of a test's terrain get their minimap frame by byte 20 of their record (`MiniMapStateTests.Scanned`).
  `BattleScreenMods` keeps a mod by its terrain's bytes, no longer by their number, which gave a test another's terrain of the same size.

- **S14:** `BattlescapeState.ShowHitLog(diary)` and `ShowExperience(list, overview)` are what the extended links open too (S15). Whatever shows an event outside `BattlescapeState.Show` and `ShowEffects` must also call `HitLog.Hear`.
  A new way to choose an attack calls `BattleViewModel.WeaponChosen`.

- **S15:** branch 7 opens `BriefingLightState` with `ICampaignMissionInfoQuery.QueryMissionInfo` (null for an unknown deployment) and gives it what opens an article (branch 10). `RuntimeArmorRule.Article` is an armor's article.
  Branch 11 replaces `DebugModeCode` in `BattlescapeState.Links`. `AliensCrashState` shows how a screen on the layer runs `BattleEnding.Finish` and shows its refusal; `BattleScreenBase` no longer does it.

- **S16:** `BattleUiContext.CreateDebriefing(report)` makes the screen with what follows its OK. A screen whose background a research may change passes `BattleUiContext.IsResearched` to `SetWindowBackground`
  (`ICampaignResearchProductionQuery.QueryResearched`). `DebriefingState.Refuse` shows a text in the window that the reference uses over the debriefing, with its `errorMessage` colours. Branch 9 keeps how many of each
  item are left to sell or transfer, from which its next window starts (`decreaseRecoveredItemCount`), and hides the two buttons when nothing is left (`hideSellTransferButtons`); the page's list never changes.
  A screen that asks a campaign query (`BattleUiContext.After`, `IsResearched`) must not do so while `Queries.Busy`, or the query throws; `BattleTestSupport.Occupy` has a test's session at work.

- **S17:** a window whose OK leads on derives from `DebriefingWindowState` (`ClosesBy`, `Refuse` for an interface without colours for an error). Branch 7 opens `CommendationState` with the soldiers of the event `SoldiersCommended` and puts its event
  window in the place of `BattleAfterScreen.Event`; branch 9 replaces `StoresAndContainment`, both in `BattleUiContext.ShowAfterDebriefing`; branch 8 opens `CannotReequipState` from the craft's equipment. Whatever a client of the geoscape newly
  asks the host on an input goes behind `RefusedWhileBusy`. Branch 10 opens a medal's article where `CommendationAward.HasArticle` is true, and adds to `CampaignState.OpensArticle` that a hidden medal's article stays listed once it was opened.

- **S18:** `PlayAutoCombat` needs the client's selection each time; after `AutoCombatFinished` the client asks again only when `SelectionView.SelectableUnitIds` is not empty (a step of its own or another player's may wake units).
  `BattleAutoCombatTests.On` has an arena with a decider that a test writes.

- **S19:** `SoldiersAIState` takes its rows and what a click does to one: branch 8 opens it from the list of soldiers and from a craft, over the soldiers' own flags. Whatever else is to hold the AI on the battlescape goes into `BattlescapeState.PlayAuto`. A new key of the battlescape that the reference takes
  while a unit acts is named in `KeysMeanwhile` or `WorksMeanwhile`, and opens a window that asks the host through `Ask`. What
  runs a background command of the AI goes through `BattleViewModel.Begin` and `TryFinishRun`. A test with Ctrl or Alt and C gives `keyAIList` no key (`BattlescapePlayTests.NoAiList`), or the list opens over it.

- **S20:** a press on the map that did something else when it went down sets its bit in `BattlescapeState._spentPresses`. A window of the battlescape that asks the host opens by `ShowFromHost`. A new key option of the battlescape needs its line in
  `BattlescapePlayTests.Keys.cs`. The last of branches 7, 9 and 11 deletes `BattleScreenBase`, with `BattleUiContext.Font`, `Localize`, `CreatePalette` and `Color`, and `BattleScreens.State`.

- **S21:** what is asked at each pass of an open screen allocates nothing (`QueryBattleRevision` by `IBattleControllerQuery.AnyController`; `CampaignState.Read` with a state argument), held by `MiniMapStateTests.ToAskAtEachPassWhetherTheBattleHasChangedAllocatesNothing`.
  A command of a screen that is refused with `session.command-running` leaves the screen as it is. A test of that: `BattleTestSupport.Occupy(port, scheduler)`, `InventoryStateTests.Playing.Occupy`.
  A branch that touches a battle screen or what follows a battle repeats `--sdl-menu-smoke` with an xcom1 and an xcom2 battle save (a fresh user folder with the one save in the master's folder): `--campaign-sdl-smoke` stays on the geoscape. A new window after a battle that does not derive from `DebriefingWindowState` is named in `GameCommand.SmokeClosesAfterBattle` (`GameApplication.cs`).
  What makes a soldier passes `CampaignOptions.AutoCombatDefaultSoldier`. A save or a load asks `IGameApplication.SaveWaits` first. X-L3 is open: a base class with `Close` and one `Follow(revision)` for the five screens over the battlescape, about 130 lines changed; the next one that changes them all can bring it.

The client's refusal codes of this branch are constants at the top of `BattlescapeState.Play.cs`; each slice removes its own.

## Next

This branch is done. **Branch 5, `claude/game-audio`**, is next ([plan](phase-8-plan.md#branch-5--game-audio)): the audio service, every music format of the corpus, MIDI and AdLib, the battle's and the geoscape's sounds. It has no slices yet: its first step is to plan them.

What it finds here:

- **Cues are recorded, none is heard.** The battle's sounds are events and calls of `BattlescapeState` since branch 3 ([its list](battle-map-status.md#left-to-build-on)); the inventory's are its widget's (`Inventory.Play`, S7).
- **A kept difference** that becomes audible: the unload button plays the drop's sound by the depth, where the reference takes the surface's also under water ([S21's first part](#s21--the-branch-audit-first-part-2026-12-28)).
- **Its own refusal:** `BattlescapeState.MusicTrackCode`, for `keySelectMusicTrack` and the music button of the extended links (`SelectMusicTrackState`).
- **A key that is missing without a refusal:** Ctrl and X turns `oxceEnableUnitResponseSounds` over where the mod has `enableUnitResponseSounds` (`BattlescapeState.cpp:2885-2891`). Here it does nothing and shows no code: the option is only stored, and the mod's switch is not read yet.
- **The volumes** of the options are stored and told to the app, which plays nothing ([plan](phase-8-plan.md), branch 2's row S11).
- **To repeat** when it touches a battle screen: the runs named under S21 in "Left to build on".

Handed to later branches: the table in the [plan](phase-8-plan.md) has each row with its owner.
