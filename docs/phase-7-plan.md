# Phase 7 — Playable battlescape implementation plan

Plan date: 2026-10-18. Baseline: `main` at `2b0c81fb` (audit cleanup, PR #77). Reference:
`../oxce-bai` (`4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15`).
The [2026-11-14 audit](project-audit-2026-11-14.md) added work to branches 5 and 6: [audit follow-up](#audit-follow-up-2026-11-14).
Status: branch 1 (`claude/battle-generation`) is complete and merged (PR #78); its slices, audits and evidence are
recorded in [battle generation status](battle-generation-status.md). Branch 2 (`claude/battle-save`) is complete and merged (PR #79):
[battle save status](battle-save-status.md). Branch 3 (`claude/battle-session-ui`) is complete and merged (PR #80):
[battle session and UI status](battle-session-ui-status.md). Branch 4 (`claude/battle-movement`) is complete and merged (PR #81):
[battle movement status](battle-movement-status.md). Branch 5 (`claude/battle-combat`) is complete and merged (PR #82):
[battle combat status](battle-combat-status.md). Branch 6 (`claude/battle-turns-ai`) is complete and merged (PR #83):
[battle turns and AI status](battle-turns-ai-status.md). Branch 7 (`claude/battle-outcome`) is complete and merged (PR #84):
[battle outcome status](battle-outcome-status.md). Branch 8 (`claude/battle-scripts-corpus`) is complete and merged (PR #85):
[battle scripts and corpus status](battle-scripts-corpus-status.md). Phase 7 is closed: [Phase 7 status](phase-7-status.md).

## Goal and scope

Deliver tactical battles that start from the strategic deployment request, can be played to an outcome through the
same headless command API and an indexed UI, and return their results to the campaign through debriefing. Battles
survive save and reload, and representative deployments of the compatibility corpus can be completed
([roadmap exit gate](implementation-plan.md#phase-7--playable-battlescape-vertical-slice)).

Phase 7 owns:

- battle generation from `CampaignDeploymentRequest` (Phase 6 D4,
  [ADR 0034](decisions/0034-strategic-interception-and-deployment-boundary.md)): terrain, map scripts, map blocks,
  routes, units, inventories, objectives;
- the tactical rules: movement, visibility, light, fire and smoke, line of fire, projectiles, explosions, damage,
  morale, reactions, melee, psi, special abilities, environmental conditions, turns, AI;
- mission outcome, abort, recovery and debriefing, and their campaign effects (mission statistics, diary battle
  entries, battle research and cutscenes, commendations, final-mission victory);
- active-battle saves (the `battleGame` node, typed state since branch 2) and every tactical script hook and binding;
- the named restrictions Phase 6 handed over ([below](#inherited-refusals));
- the session layer and screen stack that the battlescape UI needs
  ([ADR 0037](decisions/0037-host-authoritative-session.md), audit step 4).

Phase 8 keeps the presentation breadth (Ufopaedia, diary and commendation screens, cutscene playback, window art).
Multiplayer proper (protocol, remote clients, speed arbitration) stays after Phase 7's first playable battle (audit
step 5), but the battle is built for several controllers from the start (D2).

## Design decisions

Recorded in [ADR 0038](decisions/0038-battle-aggregate.md); summarized here with the audit item each answers.

- **D1 — The battle is its own aggregate (M4.1, E1).** `Oxce.Gameplay/Battles` holds `BattleState` with its own
  capability registry, entered when the generator consumes the deployment request and left through debriefing. The
  campaign holds at most one battle, as `SavedGame::_battleGame` does, and refuses strategic commands while one
  exists.
- **D2 — Controllers, factions and viewers (M4.3–M4.6).** Every unit has a faction (player, hostile, neutral, as
  `UnitFaction`) and a controller (AI or a player slot). Visibility (discovered tiles, spotted units) is kept per
  faction. Every battle query takes a `BattleViewer`; commands address units by stable unit ID, and ownership is
  checked at the session boundary, not in rules.
- **D3 — Actions resolve completely; clients replay events (M4.2).** One command resolves a whole action, including
  interruptions such as reaction fire during a walk, and returns its ordered events. Animation states replay those
  events; they decide nothing.
- **D4 — No prove-before-run in battles (D1.3).** Battle commands validate totally before the first mutation and
  return a classified refusal otherwise. Resolution is total by construction: content is validated when it is
  linked, and battle state when it is generated or restored. An exception during resolution is a defect; it faults
  the battle and the host offers the last save. No battle forecast. Branch 4 does take a per-command trial copy for walks, up and down moves and the first turn, to find late refusals (ADR 0040). Strategic ticks that reach a
  named restriction move to *shadow promotion* (ADR 0038), measured and implemented by the restriction branch.
- **D5 — Live-state convention (D2).** Battle live state uses mutable classes and struct arrays holding runtime rule
  handles. Snapshots exist only at the persistence boundary. Tiles are stored as structure-of-arrays indexed by
  `x + y * width + z * width * length`, the reference's tile index.
- **D6 — Battle saves are their own module (E3).** `OxceBattleSave` reads and writes `battleGame`; port-only data
  (controllers, hostile-side visibility) goes in an `oxcePortBattle` overlay node that the reference ignores. Until
  branch 2, saving during a battle is refused with a named restriction, and a loaded save with a battle keeps it
  opaque as today.
- **D7 — Randomness.** The battle draws from the campaign's `IStatefulRandomSource`. Generation order follows the
  reference call order so tests can pin structure (which blocks, which nodes) under fixed seeds; exact streams are a
  non-goal.

## Audit follow-up (2026-11-14)

The [2026-11-14 audit](project-audit-2026-11-14.md) compared the battle and session code with ADR 0037, ADR 0038 and
D1–D7 above. No decision changes; the work below makes the code match them. Each finding has one owner.

| Finding | Change | Owner |
|---|---|---|
| A1 no battle registry, A2 context threaded by hand | A battle runtime object owns the state, rules, random source, campaign link, options and revision, set once when a battle is generated or restored, with its own command registry; `CampaignBattles` keeps start, restore and one forward (later debriefing). S5b did the registry, the stream, the link and the hooks; the `rules` parameters (about a thousand call sites), the `Revision++` sites (38) and `BattleOptions` are a mechanical change of their own, S5c, before S6 | Branch 5 S5b, S5c |
| A3 trial copy | S5b gives the copy the campaign link. S9 retires the last refusal that needs a copy, and S11 deletes `TrialRefusal`. A copy that must stay is listed in the branch 5 status record with its reason and its Release cost, and branch 6 does not add callers. Done in S11: the commands' copy is deleted (no state refuses after a change; branch 6 must not add one); `TrialRefusal` stays for the briefing's one caller (`TrialSpawnRefusal`, refusing `battle.no-live-aliens` or a spawned unit's `FirstTurnRefusal` code), listed in the status record with its Release cost; `TrialFirstTurnRefusal`, the dry run of the falls (`FallsRefusal`) and `battle.fall-proximity-explosion-unsupported` are deleted | Branch 5 S5b, S9, S11 |
| A4 fault path | An exception in a battle command faults the battle (ADR 0038); an unknown command is a refusal, not an exception; `GeoscapeClient` stops deciding what a host failure means (the clock's, not a battle command's: moved to branch 6 B3 with the host pumping the clock) | Branch 5 S5b; branch 6 S3 (`GeoscapeClient`) |
| C1 combat events | An ordered event sink in the battle runtime; S3–S5's outcomes raise events through it, and S6–S9 raise theirs as they are ported | Branch 5 S5b, then each slice |
| C2 script hooks | A hooks interface with no-op defaults, called where the reference runs a tactical script. S5b adds the call sites in S1–S5's code, and every later slice of branches 5–7 adds its own while it ports the function. Branch 6 carries one hook family end to end (bindings, a mod's script, the refusal for it retired). Branch 8 then binds the remaining hooks without moving rule code. The `CreateUnit` and `CreateItem` scripts (`SavedBattleGame::initUnit`, `initItem`) are called in the generator's equipment code (branch 8) and, for S4/S5's own conversions, explosion spawns and corpse items, in branch 8 too | Branch 5 S5b onward; branch 6 S7–S8 (the visibility family); branch 8 (the rest) |
| B1 queries, B2 events, B3 clock, B4 ownership | The session hands each player a query facade that fixes the viewer; the battle filters events per viewer and the session no longer sends one player's command to the others; clock requests are commands, and the host pumps the clock and the dogfight timer; unit ownership comes from the battle's controllers for every faction | Branch 6 S1 (B1, B4), S2 (B2), S3 (B3), before any AI action raises an event |
| A5 rule references | Units and items hold their rule objects, resolved at creation and restore; one projection per family for items, armors and units | Branch 6 S5, S6, before the AI's rule reads |
| B5 layering | Commands, events, views and reasons in a contracts namespace; a namespace-level architecture test; `Oxce.Engine` reads through the session, not `CampaignState` | Branch 6 S4 (S1 removes `CampaignState` from `Oxce.Engine`) |

Branch 6's plan schedules these rows as its slices S1–S8, before its first rule slice
([branch 6](#branch-6--battle-turns-and-ai)).

## Delivery shape

Sequential feature branches, each from the previous merged `main`. Every branch keeps commands, script providers,
saves and UI actions integrated for what it adds; headless acceptance comes before UI in each branch.

| Order | Branch | Acceptance boundary |
|---|---|---|
| 1 | `claude/battle-generation` | The deployment request generates a validated battle headlessly: terrain, map script, map blocks, routes, units, inventories, objectives, viewer-scoped queries |
| 2 | `claude/battle-save` | `battleGame` loads into `BattleState` and is written back; the reference loads written saves (checked by a conformance reader, [below](#branch-decisions)); the opaque preservation retires and the "saving during a battle" restriction narrows to saving before the first turn |
| 3 | `claude/battle-session-ui` | Session layer (player identity, event broadcast, host clock and pause policy, per-actor quotes), screen stack, briefing and the first turn (`startFirstTurn`), battlescape view: camera, levels, selection, inventory, legal-action display |
| 4 | `claude/battle-movement` | Pathfinding, walking, flying, kneeling, turning, doors, falling, per-faction visibility, light, fire and smoke spread, terrain destruction from movement |
| 5 | `claude/battle-combat` | Line of fire and voxel tests, accuracy, projectiles, explosions, armor and damage, wounds, death and unconsciousness, melee, reaction fire |
| 6 | `claude/battle-turns-ai` | The session boundary for queries, events and the clock, rule references and the contracts namespace ([audit follow-up](#audit-follow-up-2026-11-14)), then: turn and phase processing, morale and panic, psi, item uses (medikit, scanner, mind probe), skills, special abilities, environmental conditions, reinforcements, AI controller, and one script family end to end (visibility) |
| 7 | `claude/battle-outcome` | Objectives, abort and end of mission, recovery, debriefing and its campaign effects, multi-stage missions, final-mission victory; the [first acceptance scenario](phase-6-status.md#first-phase-7-acceptance-scenario)'s chain on a vanilla campaign (Rosigma's own closure moved to branch 8: [branch 7](#branch-7--battle-outcome)) |
| 8 | `claude/battle-scripts-corpus` | Remaining tactical script hooks and bindings (bound at the call sites branches 5–7 left), representative deployments (UFO, terror, base defense, alien base, final, underwater, custom), named restriction retirement, what branch 6 hands over (its "Out of scope" in [its section](#branch-6--battle-turns-and-ai)), the first acceptance scenario on Rosigma once its scripts are bound, Phase 7 closure ([branch 8](#branch-8--battle-scripts-and-the-corpus)) |

Branch 8's strategic restriction work (shadow promotion) does not depend on the battle and may be scheduled earlier
if the maintainer prefers.

## Branch 1 — Battle generation

Reference: `BattlescapeGenerator` (`run`, `generateMap`, `loadMAP`, `loadRMP`, `attachNodeLinks`, `deployXCOM`,
`deployAliens`, `deployCivilians`, `setupObjectives`, `generateBaseMap`), `MapScript`, `RuleTerrain`, `MapDataSet`,
`MapData`, `MapBlock`, `Node`, `Tile`, `BattleUnit` (construction), `BattleItem` (construction), `SavedBattleGame`
(the state it holds), `ConfirmLandingState::btnYesClick`, `BaseDefenseState`, `ConfirmCydoniaState`.

| Slice | Scope |
|---|---|
| S0 | This plan, ADR 0038, the inherited refusal ledger |
| S1 | Battle aggregate: `BattleState`, factions, controllers, viewers, registry, campaign hand-over from the deployment request, queries; strategic commands refused while a battle exists |
| S2 | Runtime battle terrain: map data sets (MCD with patches), map blocks (MAP, RMP), loaded through the resource system with malformed-input limits |
| S3 | Map generation: terrain, depth and shade selection; map script commands (`addBlock`, `addLine`, `fillArea`, `checkBlock`, `removeBlock`, `resize`, `addCraft`, `addUFO`, `digTunnel`, vertical levels); tiles from MAP; nodes from RMP and their links |
| S4 | X-COM deployment: units from soldiers and vehicles, craft inventory items, placement on craft tiles or base, starting conditions |
| S5 | Alien and civilian deployment: deployment data, alien item levels, node ranks, civilians, UFO power sources, objectives |
| S6 | Base defense map (`generateBaseMap`) and the remaining entry points (final mission, mission sites, alien bases) |
| S7 | Headless acceptance on the corpus, branch audit |

Acceptance: the Rosigma `early/Early.sav` terror landing (first acceptance scenario) and staged vanilla UFO, TFTD
and base-defense requests generate battles. Each generated battle passes the battle validator (every unit on a
walkable tile inside the map, every node link inside the map, items owned exactly once), and fixed-seed structure
(terrain, map script, blocks, unit counts per faction, node count) is pinned. Malformed terrain resources fail at
load with an actionable error. Saving with a battle open is refused with a named restriction that branch 2 retires.

## Branch 2 — Battle saves

Reference: `SavedBattleGame::load`, `save`, `loadMapResources` and `resetUnitTiles`, `Tile::loadBinary`, `saveBinary`,
`load` and `serializationKey`, `Node::load` and `save`, `BattleUnit::load` and `save` (with the soldier and
generated-unit constructors the loader calls), `AIModule::load` and `save`, `BattleUnitStatistics`, `BattleItem::load`
and `save`, `ItemContainer` (`baseItems`), `ScriptValues` (`tags`), `SavedGame::load` and `save` (`battleGame`, the
header's `mission`, `target`, `craftOrBase` and `turn`), `LoadGameState` (a battle save opens the battlescape), the
`inBattlescape` flags of `Craft`, `Ufo`, `MissionSite`, `Base` and `AlienBase`, `Soldier`'s `transformedArmor` and
`replacedArmor`, and `BriefingState` with `SavedBattleGame::startFirstTurn` (what precedes the first save).

### Branch decisions

- **Typed state, opaque leftovers.** Every key the reference's readers read becomes typed battle state, also where a
  later branch is the first to use it (ADR 0038, live state). Keys no reader reads survive loaded rewrites on their
  owner (the battle root, a unit by ID, an item by ID, a node by index), as the strategic overlay keeps them
  ([ADR 0018](decisions/0018-campaign-state-and-oxce-save-overlay.md)); an entity the battle creates carries none.
- **State the reference does not save.** Each piece of port state outside the reference's keys is classified, and the
  reload comparisons cover the saved and derived state only:

  | Port state | Reference | Branch 2 |
  |---|---|---|
  | `DeploymentId` | not saved; `BriefingState`, `BattlescapeState`, `AbortMissionState` and `DebriefingState` derive the deployment from `missionType`, `alienCustomDeploy` or `alienCustomMission`, and the UFO in battle | derived on load the same way |
  | `NextItemId` | rebuilt as the highest item ID plus one (`load`) | derived on load; the generator's gaps (IDs of discarded items) are not kept |
  | `TerrainId` | not saved; only the generator reads the terrain, the battle keeps `flattenedMapTerrainNames` | dropped |
  | `BattleNode.Segment` | `segment` is commented out in `Node::load` and `save`; only the generator reads it | dropped, 0 after a reload (a loaded `segment` key survives on its node like any key no reader reads) |
  | `BattleUnit.StartNodeId` | `AIModule::setStartNode` sets the AI module's `_fromNode`, which `AIModule::save` writes as `fromNode` | saved as the AI's `fromNode` (S3) |
  | `StorageSpace`, `CraftInventoryTile` | not saved; read by the generator and `startFirstTurn` only | dropped; no save is written before the first turn (below) |
  | `ReturnedToBase`, `TakenFromBase` | applied to the base by the generator | dropped once `StartBattle` applies them |
  | controllers, hostile and neutral spotting | not kept | `oxcePortBattle` (ADR 0038, D6) |
  | `BattleOverview.Revision` | no equivalent; the port's change counter for viewers | not saved; a restore counts its own `AddUnit` and `AddItem` calls (the special weapons included), so the value differs from the generated battle's; reload comparisons of overviews set it to 0 |
  | the seedless stream (`BattleState.Seedless`) | `RNG::seedless` is process state, never saved | not saved; a restored battle starts it from a fixed seed, so seedless draws after a reload (ambience delays, a new unit's rank and look) differ from a run without one, as in the reference between two runs; reload comparisons cover no seedless draw |
  | an item's `SlotX` and `SlotY` outside a grid slot | `BattleItem::save` writes `inventoryX` and `inventoryY` only in an `INV_SLOT` slot ("for hands and ground it can be `0` for both"); a load leaves the constructor's 0 | the same; a generated hand item keeps its layout position until a reload, and reload comparisons set it to 0 (S6) |

  A later branch that needs dropped state derives it or adds it to `oxcePortBattle` with an ADR line.
- **No save before the first turn.** The reference can save only after the briefing (`strTarget`, `strCraftOrBase`)
  and `startFirstTurn` (item locations, the X-COM units' first `prepareNewTurn`, `turn` 1). `LoadGameState` goes
  straight to the battlescape, so a turn-0 save would stay before its first turn in the reference. S5 replaces
  `battle.save-unsupported` with the named restriction "saving before the battle's first turn", which branch 3 retires
  with the briefing and `startFirstTurn` (or hands to branch 6 for `prepareNewTurn`, recorded in its status). Turn-0
  battles are still captured and written by the save module in tests, never through the campaign's save.
- **The reference's current form is written; older forms are read.** The port writes binary tiles with the
  reference's serialization key, `items` and `itemsSpecial`, and `ammoItemSlots` with `ammoItem`. It reads what the
  reference reads: text `tiles`, a missing `tileBoolFieldsSize`, a base defense without `moduleMap`
  (`calculateModuleMap`), `ammoItem` without `ammoItemSlots`, a missing `originalFaction`. Each such path has a test
  with a synthetic node (S2–S4), since the corpus has none of them.
- **Reference quirks (an ADR records each in its slice).**
  - Duplicate keys: `BattleUnit::save` writes `turnsSinceSpotted`, `turnsLeftSpottedForSnipers` and
    `turnsSinceStunned` twice; the first `turnsSinceSpotted` and `turnsLeftSpottedForSnipers` are the arrays' pointers
    (`0x5803c54`). Reading follows the reference: the first duplicate wins (`useIndex`, and the port's
    `YamlMappingNode.TryGet`), a hex scalar is read as an integer and cut to its low byte (`tryReadAs<int>` into
    `Uint8`). Writing is an intentional difference: each key once, the hostile value in the integer form, which the
    reference reads correctly.
  - `armor` has `SIDE_MAX` (9) sides; the constructor sets 5 and nothing reads the 4 diagonal ones (diagonal damage
    uses the `Armor` rule). They are read and kept as saved; a generated unit writes them as 0.
  - Old text tiles: `discovered[0]` goes to `_objectsCache[-1]` (undefined), and `[1]` and `[2]` both to the floor.
    The port ignores `[0]` and gives the floor `[2]`, the last write; no refusal.
  - `BattleItem` reads and writes `fuseEnabed` (sic).
- **Generated battles write what the reference's constructors leave.** Fields branch 1 did not model (current armor
  per side, recolor, aggression, move costs, the alien AI module, the terrain's ambience, reserved time units and the
  toggles) are set at generation as the reference sets them, so a generated battle's save is the reference's except
  for the quirks above. The ambience delay draws from `RNG::seedless`, not the game's stream; the battle's draw order
  is unchanged.
- **Failures and skips on load.**
  - Where the reference skips, the port skips with a diagnostic, and the skipped entity's dependents end as in the
    reference: a unit whose rule is gone is left out and its items keep no owner (`findUnitById` is null); an item
    whose rule is gone is left out, and an `ammoItemSlots` ID that names no item is ignored.
  - Where the reference asserts, throws or indexes out of range, the load fails with a save error naming the key: a
    tile index outside the map (`assert`), a tile set ID past `mapdatasets` or an object past its data set
    (`loadMapResources`), a soldier ID with no soldier, a legacy `ammoItem` ID that names no item (`itemIndex.at`).
  - A `mapdatasets` name without its MCD file fails the load: `Mod::getMapDataSet` creates the set for any name, and
    `MapDataSet::loadData` then dereferences the null stream `FileMap::getIStream` gives for the missing file, whether
    or not a tile uses the set (S2; a name no terrain declares loads from its file). An unknown
    `startingConditionType` or `enviroEffectsType` becomes none, as in the reference.
  - A restored battle runs `BattleState.Validate`, extended in S3 and S4 to the reference's mid-battle state: units
    that are out (dead, unconscious) stand on no tile (`resetUnitTiles`), corpses are items naming their `unit`, and
    the items of a skipped unit are held by nothing. A violation is a corrupted save, not a defect.
- **Port-only data and what the load recomputes.** Controllers and the spotting the reference does not keep go in
  `oxcePortBattle`. A reference save gets the defaults: the player faction's units to the local player slot, every
  other unit to the AI, and the player's spotting from the units' `visible`. The load drops the AI module of player
  units and of dead or ignored units, as the reference does. `resetUnitTiles` (every player unit visible) is ported
  in S3; the lighting and field of view `loadMapResources` recomputes are branch 4's.
- **The strategic side of a battle.** `StartBattle` sets what `BattlescapeGenerator::run` and `deployXCOM` set on the
  campaign: the `inBattlescape` flags, the soldiers' battle armor with `transformedArmor` or `replacedArmor`. The
  header's `mission`, `target`, `craftOrBase` and `turn` are written while a battle exists.
- **"The reference loads written saves" is checked by a proxy.** No reference engine binary is part of the workspace.
  Acceptance is a conformance reader in the tests that applies `SavedBattleGame::load`'s reading rules, citing the C++
  for each: required keys (`selectedUnit`), value types (the tile key sizes as `char`), the tile buffer's size against
  `totalTiles` and the serialization key, the duplicate-key and hex rules above, and, for saves the campaign writes, turn 1 or later. It runs on every
  written battle, with the corpus round trips. A C++ engine reload stays a manual check, as for strategic saves
  ([saves matrix](compatibility/saves.md)).

### Slices

| Slice | Scope | Tests beyond the corpus |
|---|---|---|
| S0 | This plan and the [battle save status](battle-save-status.md) record | — |
| S1 | Save module and battle root: `BattleSnapshot` (the capture and restore boundary of `BattleState`), `OxceBattleSave` in `Oxce.Savegames` reading and writing every root key of `SavedBattleGame::load` and `save`, `baseItems`, the root's `BattleGame` tags, the root fields generation does not set yet, the derived `DeploymentId`, unknown root keys; module-level round trips. The campaign keeps preserving `battleGame` opaquely until S5 | VIP and objective blocks present and absent, `startingConditionType` and `enviroEffectsType` known, unknown and absent, an unknown root key |
| S2 | Map: `mapdatasets`, binary and text tiles, `loadMapResources` through `BattleTerrainLoader` (MCD patches), tile state (fire, smoke, discovered parts, open UFO doors, `lastExploredBy*`), nodes (`allocated`, `dummy`, links), `moduleMap` and its `calculateModuleMap` fallback, the flattened terrain and block names and reinforcement blocks | a generated base defense with and without `moduleMap`; text tiles with `discovered` and open doors; no `tileBoolFieldsSize`; other field sizes in the key; each malformed tile, set and object case; an unknown data set |
| S3 | Units: the soldier and generated-unit paths, every `BattleUnit` key, the duplicate-key and armor quirks, the AI module (and when the load drops it), `tempUnitStatistics`, recolor, move costs, spawn units, `BattleUnit` tags, `selectedUnit` and `undoUnit`, the status sanity check, `resetUnitTiles`, the constructors' values for generated units, controllers and spotting in `oxcePortBattle`; `Validate` for out units | a unit whose rule is gone; a missing soldier; no `originalFaction`; a mind-controlled alien with an AI node; the pointer-valued duplicates |
| S4 | Items: `items`, `itemsSpecial`, `recoverConditional`, `recoverGuaranteed`; every `BattleItem` key (owners, previous owners, corpses' units, slots and `inventoryX`/`inventoryY`, an unknown slot as the ground, ground positions, ammo slots, fuses, medikits, `inventoryMoveCost`, `droppedOnAlienTurn`, `XCOMProperty`, tags), the item ID counter and order; `BattleState.Validate` on restored battles | `ammoItem` without `ammoItemSlots`; an unknown ammo slot ID; a legacy `ammoItem` to no item; an item whose rule is gone; the items of a skipped unit; an OXC `fuseTimer` |
| S5 | Campaign integration: `battleGame` restores into `CampaignBattles`; the "Active tactical battle is preserved" restriction retires and `battle.save-unsupported` narrows to "saving before the battle's first turn"; `StartBattle` sets the strategic side; the header; loaded rewrites keep unknown battle fields; saving during a battle through the host and UI save paths; the saves matrix rows for battles ([saves](compatibility/saves.md)) | a turn-0 battle refused, a restored battle saved; `inBattlescape` and soldier armor round trips |
| S6 | Acceptance on the corpus (below), the conformance reader, the saves matrix, branch audit | — |

Acceptance: the private active-battle saves (vanilla UFO, TFTD and Rosigma `battlescape/`) load into `BattleState`,
validate, and rewrite with semantic equality to their source (with each reference quirk the port does not repeat
recorded and normalized), and a second rewrite is byte-stable. Branch 1's acceptance battles, written by the save
module, reload with the same saved and derived state and the same viewer overviews. Every written battle passes the
conformance reader. Malformed battle saves fail with an actionable error. Saving a battle after its first turn works;
the inherited "Active tactical battle is preserved" boundary retires, and branch 1's `battle.save-unsupported`
narrows to the first-turn restriction branch 3 owns.

## Branch 3 — Battle session and UI

Reference: `BriefingState` (constructor, `btnOkClick`), `AliensCrashState`, `NextTurnState`,
`NextTurnState` (turn 0 and 1 work), `BattlescapeGame::spawnFromPrimedItems`, `SavedBattleGame::startFirstTurn`, `randomizeItemLocations`, `resetUnitTiles`, `newTurnUpdateScripts`,
`BattleUnit::prepareNewTurn`, `BattlescapeState` (construction, selection, next and previous soldier, level and center
buttons, `updateSoldierInfo`), `Camera`, `Map` (draw order, cursor, levels), `InventoryState` and `Inventory` (the
pre-battle layout and the in-battle moves), `RuleInventory` slot rules, `LoadGameState` (a battle save opens the
battlescape), `Game` (the state stack), `GeoscapeState` (the pause policy the host takes over).

### Branch decisions

- **Session before battle UI (audit step 4, [ADR 0037](decisions/0037-host-authoritative-session.md)).** The session
  layer is built first and the geoscape and logistics clients move onto it, so the battlescape is the first new client
  and not a second pattern. It holds: a player identity on every command and query (single-player has one local
  player; a battle controller slot maps to a player), authorization at the session boundary (a unit command from a
  player who does not control the unit is refused with a classified reason; rules never check ownership, D2),
  broadcast of committed events to every attached client, the host clock and pause policy, and per-actor quotes.
  Transport, protocol and remote clients stay after Phase 7's first playable battle (audit step 5).
- **Host clock and pause policy leave the UI.** `GeoscapeTimeController` and the covered and popup pause decisions
  (ADR 0034 D3) become session state that clients inform (a client reports "covered", a client requests a speed). The
  one-client behavior is the reference's and is pinned by the existing geoscape tests. While a battle exists the
  session clock does not advance (the `battle` preflight, branch 1 S1).
- **Per-actor quotes.** The logistics quote slot becomes a quote keyed by actor and ID; a time advance or another
  actor's command no longer invalidates it (ADR 0037 rule 6).
- **Screen stack.** `Oxce.Engine` gets a screen stack (audit E4): push, pop, replace, input routed to the top, an
  opaque or translucent flag, shared widgets, and a "covers the geoscape" query the session reads. The geoscape and logistics modals
  that are screens migrate onto it; no screen is rewritten for looks. Phase 8 screens use it.
- **Briefing and the first turn belong here.** The briefing reads the deployment's briefing data and sets the
  mission target and craft or base (`strTarget`, `strCraftOrBase`: the destination's name and `STR_CRAFT_` or
  `STR_BASE_UC_` lines, and a random operation name from `RNG::seedless` when the mod has them), which are empty until
  then and which branch 2 saves. Its confirm step (`btnOkClick`) runs `spawnFromPrimedItems` (units and items from
  primed spawn grenades with fuse 0, grenades removed; branch 1 can generate such items) before the alien tally; S3
  ports it. Cutscene and music are Phase 8's; the craft deployment preview (`isPreview`: skips the inventory, calls
  `startFirstTurn`, and skips the new-turn scripts) is `battle.preview-unsupported`, refused at battle start.
  `NextTurnState` is part of the start: at turn 0 it picks a hidden-movement background (`RNG::seedless`, presentation),
  runs `checkBugHuntMode` (the saved `bughuntMode` can change) and `determineReinforcements` (allowed for the player
  side at turn 0; it draws from the game RNG before `randomizeItemLocations`, so S3 orders the draws as the reference
  does), and on close tallies units, finishes the battle when no soldiers live (branch 7), centers the camera and
  autosaves on turn 1. A start in which a reinforcement wave could deploy (it passes its difficulty range and its trigger at turn 0) is refused as
  `battle.reinforcements-unsupported`, owned by branch 6 (turn processing), which ports the deployment of waves; S3 decided this instead of porting
  `determineReinforcements`, which needs the unit placement of branch 6.
  `startFirstTurn` is ported whole: `randomizeItemLocations`
  on the selected unit's tile (storage space, reference RNG order), `resetUnitTiles`, reselecting the unit that
  stands on the inventory tile after the reset (the reference comment says closest to the ramp), `prepareNewTurn(false)` for every live X-COM unit, turn 1, `newTurnUpdateScripts`. `NewTurnUnit` and
  `NewTurnItem` callbacks refuse by name until branch 8's bindings (a battle whose rules bind them cannot start);
  `reviveUnconsciousUnits` and `convertInfected` are branch 6's and are guarded by a validated precondition (none can
  apply to a generated battle at turn 1). Refusal names: `battle.new-turn-script-unsupported` (branch 8),
  `battle.turn-one-revive-unsupported` (branch 6; reassigned to branch 5 S4), `battle.no-live-aliens` (the `AliensCrashState` exit, branch 7),
  `battle.preview-unsupported` and `battle.reinforcements-unsupported` (above), `battle.casualties-unsupported` (branch 6, reassigned to branch 5 S4: a unit `checkForCasualties` would take out; refused at the briefing and for the commands of a running battle, a loaded one included), `battle.turn-recovery-script-unsupported` (branch 8: a scripted time unit or energy recovery), `battle.spawn-gravity-unsupported` (branch 4, retired by S7: its falls are ported). Completing this retires `battle.save-before-first-turn`, the restriction branch 2 handed over.
- **The pre-battle inventory is the reference's `InventoryState(false, ...)`.** Items move between slots under the
  `RuleInventory` slot rules at no TU cost before the first turn and at the reference's cost during battle; moves are
  commands on stable unit and item IDs with total validation. Closing the pre-battle inventory also runs `saveEquipmentLayout`, which
  overwrites each soldier's `equipmentLayout` in the campaign (default `oxceAlternateCraftEquipmentManagement`, no
  base); S4 ports it as a campaign effect of starting the first turn. Ammo loading, throwing and priming
  (`battle.inventory-ammo-unsupported`, `battle.inventory-throw-unsupported`, `battle.inventory-prime-unsupported`)
  and the inventory layout save and load screens (`InventorySaveState`, `InventoryLoadState`:
  `battle.inventory-layout-screens-unsupported`, and S4 adds clear, autoequip, template and rename: `battle.inventory-clear-unsupported`, `-autoequip-unsupported`, `-template-unsupported`, `-rename-unsupported`) are deferred where the first playable battle does not need them. The open ADR 0039 note (an owned recovery-list item that keeps its owner without joining
  the inventory) is resolved here: it joins the inventory or is refused.
- **Battlescape view.** The map is drawn from `QueryBattle(viewer)` only: tiles the viewer's faction discovered, units
  it spotted, never hidden state. Camera, level up and down, selection (next, previous, the selected unit) and the
  legal-action display read queries; every gameplay change is a command (ADR 0037 rules 1, 3, 4, 6). Selection is not purely view state in the
  reference: `BattlescapeState` changes `SavedBattleGame::_selectedUnit` (saved), and "next and stop" sets `undoUnit`
  and the unit's `dontReselect` (both saved; `prepareNewTurn` clears `dontReselect`). The port keeps one selected unit
  per player as client state and makes the saved fields commands: `SelectUnit` (writes `selectedUnit` for the
  controlling local player's slot) and `SkipUnit` (writes `undoUnit` and `dontReselect`). With several players only the
  battle's side-owning slot writes the saved `selectedUnit`; ADR 0039 records this intentional difference in S5.
  The legal-action display lists what is legal for the selected unit now; actions of later branches appear as they
  are ported, none is faked.
- **Queries carry no player yet (named gap, branch audit).** Three battle queries (`IBattleQuery`, `IBattleViewQuery`, `IBattleInventoryQuery`) take a `BattleViewer` that the client chooses (`IBattleBriefingQuery` takes none), and `CampaignUiSession.ForCampaign` reads them from the campaign, not through the session handle; commands do carry the player. With one local player this changes nothing. Binding the viewer to the attached player and its controller slot (a query refused for a viewer the player does not own) belongs to the remote client work after the first playable battle (audit step 5, transport and protocol), where a second player exists to test it with.
- **Indexed UI, headless first.** Battle screens run on the indexed loop client and are covered by scripted loop tests
  (no pixels), as the geoscape clients are. A missing sprite is a diagnosed placeholder, not a crash.
- **`LoadGameState` for battles.** Loading a save with a battle opens the battlescape directly, as the reference does
  (no briefing); controllers and spotting are branch 2's restore.
- **Out of scope.** Pathfinding and walking (branch 4), line of fire and shooting (5), end of turn, AI and morale (6),
  abort and debriefing (7). Their buttons are present and refuse by the owning branch's name. The minimap and the
  extended-battlescape link screens are listed in the status with an owner (branch 8 or Phase 8).

### Slices

| Slice | Scope | Tests beyond the corpus |
|---|---|---|
| S0 | This plan and the [battle session and UI status](battle-session-ui-status.md) record | none |
| S1 | Session layer: player identity, command authorization, event broadcast, per-actor quotes; the geoscape and logistics clients go through it | an unauthorized command refused with no change, using a test-only unit command (the first real unit commands are S4's); two clients both receive an event; a quote survives another actor's command and a time advance |
| S2 | Host clock and pause policy out of `GeoscapeTimeController` and `GeoscapeClient`; screen navigator in `Oxce.Engine` (`ScreenNavigator`) with the geoscape base screens on it. The geoscape popup list, naming, selecting and placing modes, the logistics client and shared widgets move to S6, with the session reading `ScreenNavigator.Covers` | one-client behavior equal to today; pause on popup and on cover; no advance during a battle; stack push, pop, replace, input routing |
| S3 | Briefing and the first turn: briefing queries, `startFirstTurn` with its parts, the `NewTurn*` script refusals, `battle.save-before-first-turn` retired, `LoadGameState` into the battle | a generated battle starts and saves after its first turn; seeded item randomization; out units skipped; a bound `NewTurnUnit` callback refused; briefing sets `strTarget` and `strCraftOrBase`; primed spawn grenades spawn; a preview and reinforcements refused; the fifth loaded special item reported (branch 2's open note, via a restore diagnostics sink); a loaded battle opens without a briefing |
| S4 | Pre-battle and in-battle inventory: slot rules, move commands, TU costs, ground and craft items, queries for the inventory screen, the recovery-list item decision | each slot type; a refused move changes nothing; TU cost; two-hand item; grid fit; an owned recovery-list item; closing the inventory writes `equipmentLayout`; each inventory refusal named |
| S5 | Battlescape queries and view model: camera, levels, selection, visible tiles and units per viewer, legal-action display | a viewer never sees an unspotted unit or an undiscovered tile; selection skips out units; `SelectUnit` and `SkipUnit` write the saved fields; level bounds; only legal actions listed |
| S6 | Battlescape screens on the stack and the indexed loop: briefing, pre-battle and in-battle inventory, map plan view with units, selection, level and camera, later branches' buttons refusing by owner's name; `ScreenNavigator` tells the screen a pop reveals | scripted loop tests over a generated battle; a missing sprite is a diagnostic |
| S6b | Host loop work S6 left: opening the battle screens from the SDL host (`BattleUiContext.Open`, with the briefing lines from the deployment request), starting the battle from the request, and the turn-1 autosave of `NextTurnState::close` | the host loop opens a generated battle's screens and writes the turn-1 autosave; a refused start offers the request again |
| S6c | Migrate the geoscape popups, naming, selecting and placing modes onto `ScreenNavigator` (S2's undelivered scope), with the shared widgets they need and the client cover derived from `ScreenNavigator.Covers`. **Plan change (branch audit):** the logistics client was already one screen on the stack; its internal views (readiness, management, personnel, research, production, orders) and its load-confirmation prompt stay one screen with a view enum, because no reference rule depends on their being stack entries; splitting them belongs to Phase 8 presentation, with translucent compositing on separate surfaces | the geoscape client behaves as before on the stack; a popup pauses the clock through `Covers`; existing geoscape and logistics tests unchanged |
| S7 | Acceptance on branch 1's battles and the private active-battle saves; branch audit | none beyond acceptance |

Acceptance: each generated acceptance battle of branch 1 passes the briefing, the pre-battle inventory and
`startFirstTurn` (the three Rosigma battles, whose mod binds `newTurnUnit`/`newTurnItem` scripts, are instead refused at the briefing by `battle.new-turn-script-unsupported`, branch 8's, and still save and reload into the briefing), is shown in the battlescape through the indexed loop for a chosen player, can be saved (the
first-turn restriction retired) and reloaded into the battlescape, and the private active-battle saves open directly.
A client of another faction sees only its own spotted state. The geoscape behaves as before through the session and the
host clock, with the existing geoscape tests unchanged.

## Branch 4 — Battle movement

Reference: `Pathfinding` (`calculate`, `getTUCost`, `isBlocked`, `isBlockedDirection`, `canFallDown`, `isOnStairs`,
`validateUpDown`, `bresenhamPath`, `aStarPath`, `findReachable`, `findReachablePathFindingNodes`, `previewPath`,
`getMovementType`), `PathfindingNode`, `PathfindingOpenSet`, `UnitWalkBState`, `UnitTurnBState`, `UnitFallBState`,
`BattlescapeGame` (`kneel`, `checkReservedTU`, `checkForProximityGrenades`, `primaryAction` and `secondaryAction` for
moves and turns), `BattleActionCost` (`updateTU`, `haveTU`), `BattleUnit` (`startWalking`, `keepWalking`, `lookAt`,
`turn`, `abortTurn`, `kneel`, `getTurnCost`, the kneel costs, `getReactionScore`, `updateTileFloorState`,
`haveNoFloorBelow`, `setTile`, `setPosition`, the visible-unit and visible-tile lists, `setTileLastSpotted`,
`updateEnemyKnowledge`, `knockOut`), `TileEngine` (lighting: `calculateLighting`, `calculateSunShading`,
`calculateTerrainBackground`, `calculateTerrainItems`, `calculateUnitLighting`, `addLight`, `togglePersonalLighting`;
blockage: `blockage`, `horizontalBlockage`, `verticalBlockage`; sight: `calculateFOV` (both forms),
`calculateTilesInFOV`, `calculateUnitsInFOV`, `setupEventVisibilitySector`, `recalculateFOV`, `calculateLineTile`,
`visible`, `getSightOriginVoxel`, `getOriginVoxel`, `getVisibleDistanceMaxHelper`, `getTrajectoryDataHelper`,
`canTargetUnit`, `calculateLineVoxel` and `voxelCheck` for sight; `getSpottingUnits` for its spotting; doors: `unitOpensDoor`, `checkAdjacentDoors`, `closeUfoDoors`; `applyGravity`, `hit` (its tile
path), `hitTile`, `getDirectionTo`), `Tile` (`openDoor`, `closeUfoDoor`, `hasNoFloor`, `hasLadder`, `getTUCost`, the
light layers, `ignite`, `addSmoke`, `setFire`, `setSmoke`, `damage`, `destroy`, `prepareNewTurn`, `setDiscovered`,
`setVisible`), `SavedBattleGame` (`prepareNewTurn`'s fire and smoke part, `addFallingUnit`, `loadMapResources`'
lighting and field of view), `InventoryState` (the gravity, lighting and field of view on closing), `Mod` (the battle
constants: `maxViewDistance`, `maxDarknessToSeeUnits`, `lighting` `maxStatic`, `maxDynamic` and `enhanced`,
`tooMuchSmokeThreshold`, `extendedMovementCostRounding`, `extendedRunningCost`), `Armor` (move costs, `turnCost`, `turnBeforeFirstStep`, the
kneel and personal-light fields, `allowsMoving`, `allowsKneeling`).

### Branch decisions

- **Moves are commands; each resolves whole (D3).** Walking (with running, strafing and flying up and down), turning,
  kneeling and opening a door are commands on stable unit IDs, authorized by the session as branch 3's are. One
  command runs the reference's state machine to the end: every step, the turns before and between steps, doors opened
  on the way, the light and field-of-view updates after each step, units spotted, stops, falls and the units that
  fall with it. It returns ordered events (a step, a turn, a door, a fall, the units spotted, the stop and its reason)
  that clients replay; animation decides nothing. Events carry IDs and positions only, and clients refresh what they
  draw from viewer-scoped queries, so an event never shows a viewer more than its query does.
- **Animation time collapses.** The reference's walk phases, the UFO door's opening frames (`Tile::animate`, frame 7
  is open) and the state intervals are presentation. A UFO door a command opens is fully open when the command ends,
  and a walk that waits for a door to open (`unitOpensDoor` returning 3) continues at once. Where this changes a rule
  outcome, the difference goes into ADR 0040 (battle movement intentional differences), which the first slice that
  needs it creates.
- **The pathfinding is the reference's, on the port's tile arrays.** `getTUCost` with every movement type and action
  move (`BAM_NORMAL`, `BAM_RUN`, `BAM_STRAFE`, `BAM_SNEAK`), the armor move costs and the
  `extendedMovementCostRounding` modes; A* and the Bresenham shortcut with the reference's tie order, so the chosen
  path is the reference's for a given map and unit. `calculate` skips the Bresenham shortcut for a brutal unit
  (`BattleUnit::isBrutal`: hostile units by `brutalAI`, default on; neutral units by `brutalCivilians`, default off;
  player units when AI-controlled; the unit rule's `isBrutal` and `isNotBrutal` override), so S2 projects the unit
  rule's two flags and takes the options' defaults. `BAM_MISSILE` (guided missiles) is branch 5's (reassigned to branch 6 by branch 5's plan: only the AI uses it) and is not
  reachable from a branch 4 command. The `sneak` flag (the `sneakyAI` option and brutal AI) is a parameter that
  branch 6's AI sets; the player's moves pass it off. Paths and reachable tiles are queries (the legal-action display
  and the path preview read them).
- **What a player's walk can ask for.** With the `strafe` option off (its default), Ctrl and Alt do nothing in
  `primaryAction`, so a player's walk is always `BAM_NORMAL`; running, strafing and sneaking are parameters of the
  same rules that branch 6's AI uses (it runs). The `Walk` command carries the target, the move type (the player's
  client sends `BAM_NORMAL`) and `ignoreSpottedEnemies`, which Shift sets with default options
  (`ignoreSpottedEnemies = (run && extendedRunningCost) || shift`): such a walk does not stop on newly spotted units.
  S8 tests the other move types at rule level. A turret unit turns its body; the turret alone turns only when
  targeting or strafing (branch 5, and the `strafe` option).
- **Action costs and reserved time units arrive here.** `checkReservedTU`, `Tile::openDoor` and the reaction check
  read `BattleActionCost` for the reserved action and the main-hand weapon, so S1 ports the time and energy cost of an
  action from the item rules (`updateTU`, `haveTU`) and `checkReservedTU` for the player's side (the hostile side's
  percentage reserve is read by branch 6's AI). The reserve buttons (`battle.reserve-time-units-unsupported`,
  `battle.reserve-kneel-unsupported`) stay branch 5's; a loaded save's `TUReserved` and `kneelReserved` are honoured.
- **Visibility is per faction (D2).** The player's spotting is the reference's `visible` flag with its set and reset
  points: `calculateUnitsInFOV` and `getSpottingUnits` set it for a unit a player unit sees, and a non-player mover's
  finished step clears it before the step's field-of-view update sets it again. The hostile and neutral factions'
  spotting flags (`SpottedByHostile`, `SpottedByNeutral`, saved by branch 2 in `oxcePortBattle`) follow the same
  rule for their own units: set where a unit of that faction adds the unit to its visible-unit list, and cleared for
  every faction other than the mover's own at the end of each step, before the update. The reference lists only
  hostile and non-hostile pairs (`calculateUnitsInFOV`), so the neutral faction never spots player units and the
  player's units never list neutrals (the player's `visible` flag still covers neutrals). The saved flags are
  authoritative: a load keeps them and the recomputation only adds, as `loadMapResources`' `recalculateFOV` only sets
  the player's `visible`. Tile discovery for the player is the reference's `discovered` flags; the
  hostile and neutral factions' discovery is set by the same `calculateTilesInFOV` for their units and saved in
  `oxcePortBattle` (an ADR 0039 line in S4), since no reference rule reads it but a viewer of that faction does. The
  per-unit lists (visible units, units spotted this turn, visible tiles, line-of-fire tiles) are runtime state,
  recomputed on load as `loadMapResources` does.
- **Sight takes the voxel tests it needs from branch 5's list.** `visible` decides through `canTargetUnit` on the
  voxel map (LOFTEMPS data, `voxelCheck`, the line from `getSightOriginVoxel`), with smoke and fire density along the
  line and the darkness and camouflage limits, and `calculateLineVoxel` under them. `getSpottingUnits` also spots
  through `canTargetUnit`, from the snap-shot origin (`getOriginVoxel` for `BA_SNAPSHOT`) and with `checkViewSector`
  or the "got hit" memory (the AI's `wasHitBy`, a player unit's runtime hit state, `meleeAttackedBy` under
  `extendedMeleeReactions` 2). S4 ports this sight subset with `getOriginVoxel`'s snap-shot form; branch 5 extends
  the same code to firing (accuracy, exposure, the off-centre origins of `battleRealisticAccuracy`). Tile sight (`calculateTilesInFOV`) is the
  tile-space Bresenham line `calculateLineTile` with the blockage cache.
- **Lighting is runtime state.** The four light layers and the blockage cache are not saved; they are computed at
  generation (`BattlescapeGenerator` after the map), on load (`loadMapResources`) and after every change the
  reference recomputes them for. `togglePersonalLight` is saved battle state already; the option
  `oxceTogglePersonalLightType` is at its default (per battle; branch 6's second audit carries a mod's fixed value,
  see its user options). A loaded battle's lighting and field of view equal
  those of the never-saved battle, which the reload comparisons check.
- **User options are at their defaults.** `strafe` off, `battleRealisticAccuracy` off, `oxceEnableOffCentreShooting`
  off, `sneakyAI` off, `strictBlockedChecking` off, `oxceTogglePersonalLightType` 1, `forcedAbsoluteCosts` off (read by
  `BattleActionCost::updateTU`, S1), `updateTurnsSinceSeenByClue` on (`updateEnemyKnowledge`, S6), `brutalAI` on and
  `brutalCivilians` off (`isBrutal`, S2). A rule that reads another option
  names it in its slice and takes the default; options become settings with Phase 8's options screen.
- **Interruptions owned by later branches are refused before the first change (D4).** A walk, a kneel and a fall run
  the reference's checks for reaction fire (`checkReactionFire`, branch 5), proximity grenades and death traps
  (`checkForProximityGrenades`, branch 5) and the burn-floor abilities (`SPECAB_BURNFLOOR`, whose floor-burning hit S9 ports; only a hit that reaches a unit or an explosion is refused); a
  player's turn does not (only the AI's turn-then-kneel does, branch 6). A command whose planned steps could reach
  one of them is refused with a named reason before any change, using state conditions only; a walk, an up or down move and the first turn run on a trial copy of the battle first (ADR 0040), and a refusal the copy meets is the command's refusal:
  - reaction fire: an opposing unit that passes the state filters of `getSpottingUnits` and `determineReactionType`
    (not out, not over its out threshold, not the side, not a civilian unless the mover is a non-ignored hostile, a
    reaction score above zero, not respawning, and a reaction weapon that `canUseWeapon` allows for `BA_HIT` or
    `BA_SNAPSHOT` with ammo for that action and the time units for its cost, range and melee reach not checked)
    within `maxViewDistance` of a planned position. A unit that fails these filters can never react, so the command
    runs without one; `getSpottingUnits`' spotting side effects (`setVisible` for a player spotter,
    `addToVisibleUnits`) still happen at every step, kneel and landing for every spotter, weapon or not, and are
    ported with the commands (S5 first);
  - proximity: a planned position from whose tiles, widened by one on each side, any item's `fuseProximityEvent`
    could change something: a primed proximity grenade or grenade that would explode, a `proximityTrigger` item whose
    fuse it would enable (the fuse type `BFT_NONE` included), a `proximityExplode` item it would remove, an item whose
    glow it would change (a flare); or a death-trap floor (`STR_DEATH_TRAP_<n>`).

  The refusals over-approximate (a walk the reference would complete may be refused), never under-approximate,
  so every completed command is the reference's. Names: `battle.reaction-fire-unsupported` and
  `battle.proximity-unsupported` (branch 5), `battle.hit-unit-unsupported` and `battle.terrain-explosion-unsupported` (branch 5; S9 retired `battle.burn-floor-unsupported`). Because these
  read units the player may not see, the refusal tells the player that an unseen unit is near; this named leak ends
  with branch 5. AI reactivation (`checkForReactivation`, the AI's `wantToEndTurn`) is AI-module state that only branch
  6's AI turn reads; it is not modelled until then and needs no refusal.
- **Falls and casualties.** A unit that falls onto another that finds no escape knocks it out (`knockOut`, or
  `convertUnit` for a unit with a `spawnUnit`), and `checkForCasualties` pushes `UnitDieBState` next, so the unit
  becomes unconscious within the same action, before a walk that fell resumes its path. Both are branch 6's. A
  command (a walk, and the first turn's spawn falls) whose planned fall lands on a unit is therefore refused before
  its first change with `battle.fall-knockout-unsupported` (branch 6; reassigned to branch 5 S4) unless `UnitFallBState`'s escape rule, applied to
  the state before the command with the mover's planned positions counted as occupied, finds that unit an escape
  tile; a fall whose escape exists runs, the unit below moving out of the way. S9 applies the same rule to the falls
  a burnt floor starts.
- **Fire, smoke and terrain destruction.** The tile part of `hit` (`hitTile`, `Tile::damage`, `destroy`, the
  objective count, the base defense module map, gravity, light and sight updates) is ported for the burn-floor
  abilities and is the code branch 5's explosions call. Its unit part (a corpse in the floor's inventory, `hitUnit`)
  and a destroyed part that starts a terrain explosion (`setExplosive`) are refused by branch 5's names. The fire and
  smoke spread of `SavedBattleGame::prepareNewTurn` (spread, burn-out, destruction, gravity, `Tile::prepareNewTurn`'s
  averaging) is a rule routine that branch 6's end of turn calls; its environmental damage (`applyEnvi`,
  `calculateEnviDamage`) is branch 6's. `closeUfoDoors` is likewise a routine for branch 6's end of turn.
- **When the battle computes light and sight.** As the reference: lighting after map generation; lighting and every
  unit's field of view on load; at the first turn, on closing the pre-battle inventory (`InventoryState`'s destructor:
  gravity on the selected unit's tile, item lighting, `recalculateFOV`) and in `updateSoldierInfo`; after each command
  that the reference follows with an update. Branch 2 and 3 tests that compare a battle with its reload or its
  generated form compare the recomputed state too.
- **Retired and inherited refusals.** S7 retires `battle.spawn-gravity-unsupported` (the spawned unit falls,
  `applyGravity`). Branch 3's notes disagree on `SpawnNeedsGravity` and `FallsAt` (once "the checks it replaces",
  once "the checks to keep"): the refusal goes, and S7 reuses `FallsAt`'s predicate where the fall needs it and
  removes what nothing calls. The battlescape buttons `battle.kneel-unsupported`,
  `battle.walking-unsupported`, `battle.unit-up-unsupported`, `battle.unit-down-unsupported` and the inputs
  `battle.visible-unit-center-unsupported`, `battle.secondary-action-unsupported` and
  `battle.middle-button-unsupported` become commands or views in S10 (or are reassigned there with a reason).
- **Scripts.** The armor's `visibilityUnit` script changes whether a unit is seen. Battle script bindings are branch
  8's, so a battle whose rules bind it was refused at the briefing and for a loaded battle's commands with
  `battle.visibility-script-unsupported`, as branch 3 refuses the new-turn scripts; branch 6 S8 retired that refusal (the script runs; a script that
  calls a binding the host lacks is refused with `battle.visibility-script-binding-unsupported`). `selectMoveSoundUnit`
  only picks a sound the client plays; the client's sound is presentation (Phase 8), and S8 confirms that the hook
  changes no battle state.

### Slices

| Slice | Scope | Tests beyond the corpus |
|---|---|---|
| S0 | This plan and the [battle movement status](battle-movement-status.md) record | none |
| S1 | Movement groundwork: the battle constants (`extendedRunningCost` included) and armor movement fields in the runtime rules; `BattleActionCost` (`updateTU`, `haveTU`) and `checkReservedTU` for the player's side; unit movement state and primitives (`lookAt`, `turn`, `abortTurn`, `startWalking` and `keepWalking`'s tile changes collapsed to whole steps, `setTile`, `updateTileFloorState`, `haveNoFloorBelow`, the turn and kneel costs, `getReactionScore`) | each reserve mode and its fallbacks (auto to snap to aimed to none, kneel reserve); flat and percent action costs; a big unit's tiles after a step; lookAt over each direction and the shortest turn; `forcedAbsoluteCosts` at its default |
| S2 | Pathfinding: `getTUCost` (walls, floors, stairs and ladders, up and down, falling, big units, fire penalty, TFTD smoke cost, strafe), the floor and unit parts of `isBlocked` and `isBlockedDirection`, `canFallDown`, `isOnStairs`, `validateUpDown`, `bresenhamPath`, `aStarPath`, `calculate`'s destination adjustments, `findReachable` and `findReachablePathFindingNodes`; path, path cost and reachable-tile queries | synthetic maps: a wall, a door, a diagonal past a corner, stairs up and down, a ladder, a hole to fall through, a big unit, a flying unit going up, an unreachable tile, the TU limit, energy; the movement cost rounding modes; a brutal unit taking A*; the A* and Bresenham choices pinned |
| S3 | Lighting: the light layers, sun shading, fire, item and unit light, `addLight` classic and enhanced, the blockage cache and `blockage`, `horizontalBlockage`, `verticalBlockage` (`DT_NONE`, `DT_SMOKE`, `DT_IN`), personal light and its toggle; lighting after generation and on load; the tile shade query | day and night shade, a roof's shade at dusk, a light source object, a flare on the ground and in a hand, a unit on fire, enhanced lighting blocked by a wall, smoke reducing light, the toggle |
| S4 | Field of view and per-faction visibility: `calculateLineTile`, `calculateTilesInFOV` with the event sector, discovery (the walls east and south), the voxel sight subset (`voxelCheck`, `calculateLineVoxel`, `canTargetUnit` for sight, `getSightOriginVoxel`, `getOriginVoxel`'s snap-shot form, smoke and fire density, darkness, psi vision and camouflage limits), `visible`, `calculateUnitsInFOV` (the spotting fields: `tileLastSpotted`, turns since seen and spotted, the sniper fields, `visible`), `calculateFOV` by position and radius, `recalculateFOV`; when the battle runs them (load, the first turn, the inventory's close); per-faction spotting and discovery, the hostile and neutral discovery in `oxcePortBattle`; viewer queries for discovered tiles and the selected unit's visible units; the `visibilityUnit` refusal | a unit behind a wall unseen, through a window seen, in smoke and in darkness at each limit; psi vision through a wall; a hostile viewer's discovery saved and reloaded; a loaded battle's field of view equal to the never-saved one; each faction's view of the same unit |
| S5 | Turning and kneeling: `TurnUnit` (`UnitTurnBState`: the cost per eighth, a turret unit's body, a stop when it spots a unit, the reserve check; no reaction check) and `Kneel` (`BattlescapeGame::kneel`, the armor's `allowsKneeling`, floating units, the reaction-fire refusal and `getSpottingUnits`' spotting), light and sight after each; events | each turn direction and its cost; a stop on spotting; a turn next to an armed opposing unit completes; kneel and stand up costs; a refused kneel (flying, armor, TU); a kneel refused for an armed reactor in range, completed with a weaponless one in range (which spots the kneeler) and with none in range |
| S6 | Doors: `unitOpensDoor` (the right-click form through turning, the walking form for S8), `Tile::openDoor` (a swinging door to its alternative object, a UFO door opened at once), `checkAdjacentDoors`, the TU and energy cost and the reserve, `updateEnemyKnowledge`, light and sight through the doorway; `closeUfoDoors` as a routine for branch 6 (a big unit in the doorway keeps it open) | a swinging door, a UFO door row, a big unit refused a swinging door, a door blocked by a unit, not enough TUs (result 4) and the reserve (5); `closeUfoDoors` with a big unit in the door |
| S7 | Gravity and falling: `applyGravity` (units and items, flying units), the fall routine of `UnitFallBState` (units falling together, units below moving out of the way, the escape rule and the `battle.fall-knockout-unsupported` refusal when a planned fall finds no escape), the reaction and proximity refusals and `getSpottingUnits`' spotting after landing; the spawn falls and `battle.spawn-gravity-unsupported` retires; the inventory's close applies gravity | a unit falling two levels; a flying unit over a hole; items falling to the floor below; a unit landing on another that escapes, and a start refused when it could not; a primed spawn item's unit falls at the first turn |
| S8 | Walking and flying: `Walk` (`UnitWalkBState` whole: the turns before and between steps and `turnBeforeFirstStep`, TU and energy per step, the reserve, doors on the way, units in the way, the ladder "jump", falls during a walk, stops on spotting and `ignoreSpottedEnemies`, `allowsMoving`, `getSpottingUnits`' spotting per step), the move types at rule level, unit up and down (`validateUpDown`), the interruption refusals; light and sight after each step; the selection kept; events | a straight walk, a diagonal, stairs, a ladder, through a door, a stop on spotting with its TU, a Shift walk past a spotted unit, a stop at a unit in the way, a fall onto a unit with and without an escape, a walk into a hole, flying up and down, running costs, a strafe step, not enough TU and energy, each refusal (each proximity case) |
| S9 | Fire, smoke and terrain destruction: `Tile::ignite`, `addSmoke`, `setFire`, `setSmoke`, `damage`, `destroy` (death objects, objective count, the base defense module map), `hitTile`, the tile path of `hit` with its light, sight and gravity; the burn-floor abilities on walks and falls (`battle.burn-floor-unsupported` retires); the fire and smoke spread routine of `prepareNewTurn` for branch 6 | a burn-floor unit burning a hole and falling through; fire spreading past and stopped by a wall; fire burning out and destroying a flammable object; smoke spreading, rising from fire and averaging; an objective destroyed; a terrain explosion and a corpse hit refused by branch 5's names |
| S10 | Battlescape client: the viewer-scoped path, path cost and reachable-tile queries over `BattlePathfinder` (S2 ports the search; plan change from S2's row), walk by tile click with the path preview and its TU and energy markers, Shift for `ignoreSpottedEnemies`, kneel, unit up and down, turn by right-click, the visible-unit buttons, discovered tiles and shade on the plan view, events replayed; the later-button refusals of this branch replaced | scripted loop tests: walk, turn, kneel, open a door, fly up; a refused walk shows its reason; only the viewer's discovered tiles are drawn |
| S11 | Acceptance on branch 1's battles and the private active-battle saves (below); pathfinding and field-of-view timings in the performance baselines | none beyond acceptance |
| — | Branch audit (`git diff main...HEAD`) | — |

Acceptance: in each acceptance battle of branch 1 that starts (the three Rosigma battles stay refused at the briefing
by branch 8's `battle.new-turn-script-unsupported`), after the first turn a soldier leaves the craft along a computed
path, turns, kneels and stands, and opens a door where the map has one; the soldier's field of view discovers tiles
and spots units as the reference's rules say, the battle saves and reloads with equal lighting, field of view and
spotting, and the battle still validates. Each private active-battle save loads with its lighting and field of view
computed, and a player unit that is free to move walks (or the walk is refused by a named reason of a later branch).
A viewer of another faction sees only that faction's discoveries and spotted units. Pathfinding and field-of-view
costs on the largest acceptance map are recorded in the performance baselines.

## Branch 5 — Battle combat

Reference: `BattlescapeGame` (`primaryAction`'s targeting part, `handleNonTargetAction`, `checkForCasualties`,
`convertUnit`, `convertInfected`, `dropItem`, `spawnNewUnit` and `spawnNewItem` after an explosion, `setTUReserved`,
`setKneelReserved`, `checkForProximityGrenades`, `autoEndBattle`, `kneel`'s reaction check), `ActionMenuState` (the
actions a weapon offers and their checks), `PrimeGrenadeState`, `UnitTurnBState` (the targeting form),
`ProjectileFlyBState`, `Projectile` (`calculateTrajectory`, `calculateThrow`, `applyAccuracy`), `ExplosionBState`,
`MeleeAttackBState`, `UnitDieBState`, `UnitWalkBState` and `UnitFallBState` (their reaction checks), `TileEngine` (line
of fire: the firing forms of `canTargetUnit` and `canTargetTile` with `rememberObstacles`,
`adjustTargetVoxelFromTileType`, `getOriginVoxel` for every action, `calculateLineVoxel` with its trajectory,
`calculateParabolaVoxel`, `validateThrow`; damage: `hit` (its unit part), `hitUnit`, `explode`, `detonate`,
`checkForTerrainExplosions`, `awardExperience`; melee: `meleeAttack`, `meleeAttackCalculate`, `validMeleeRange`,
`validTerrainMeleeRange`; reaction fire: `checkReactionFire`, `getReactor`, `determineReactionType`, `tryReaction`;
`itemDrop`, `itemDropInventory`, `getArcDirection`), `AIModule` (the reaction form of `brutalScoreFiringMode`,
`explosiveEfficacy`, `brutalExplosiveEfficacy`, `validateArcingShot`, `getSideFacingToPosition`,
`shouldAvoidMeleeRange`), `BattleUnit` (`damage`, `getFiringAccuracy`, `getAccuracyModifier`, `knockOut`, `instaKill`,
`moraleChange`, `reduceByBravery`, `setFatalWound`, `getOverKillDamage`, `isWoundable`, the experience adders with
`rememberXP` and `nerfXP`, `getWeaponForReactions`, `getUtilityWeapon`, `getSpecialWeapon`, `aim`, `killedBy`,
`getHitState`), `BattleItem` (`getAmmoForAction`, `spendAmmoForAction`, `haveNextShotsForAction`, `fuseThrowEvent`,
`fuseProximityEvent`, `setFuseTimer`, `convertToCorpse`, `getArcingShot`, `getActionConf`), `SavedBattleGame`
(`canUseWeapon`, `reviveUnconsciousUnits`, `removeUnconsciousBodyItem`, `placeUnitNearPosition`, `convertUnit`, the
morale modifiers, `createItemForTile`), `SavedGame::killSoldier`, `Inventory` (`unload`, loading a weapon, priming),
`RuleItem` (battle type, power and its bonuses, the damage and melee types with `damageAlter` and `meleeAlter`,
accuracy and ranges, the action configs, clip and ammo slots, explosion radius, the shotgun and arcing fields,
waypoints, the `RuleStatBonus` fields), `RuleDamageType`, `RuleStatBonus`, `Armor` (side armor, damage modifiers,
corpses, the melee dodge and threat fields, `selfDestructItem`, pain and zombie immunity), `Unit` (`spawnUnit`,
`capturable`), `Mod` (the combat constants), `Options` (the defaults below).

### Branch decisions

- **Attacks are commands; each resolves whole (D3).** `Attack` (unit, weapon item, action type: aimed, snap, auto,
  throw, launch or hit; target position; the launch and spray waypoints; Ctrl's force fire), priming and unpriming,
  the inventory's ammo loading and unloading, and the reserve buttons are commands on stable IDs, authorized by the
  session as branch 3's are. One command runs the reference's state chain to its end. The reference's `statePushFront`,
  `statePushNext` and `statePushBack` become one ordered queue in the rules, so explosions, deaths and reactions happen
  in the reference's order. The chain covers the targeting turn, each shot of the action, each projectile's impact,
  the explosions and the terrain explosions they set off, the hits, the casualty checks and deaths, conversions and
  revivals, and the reaction fire the action draws with the reactions' own shots, until the queue is empty. The
  command returns ordered events (a turn, a shot with its trajectory voxels, an impact, an explosion with its center and radius, a
  unit hit, a unit dead or unconscious, an item created or removed, a terrain part destroyed, a reaction) that clients
  replay. Events carry IDs and positions, and a client draws a unit only as its query shows it (branch 4's rule).
  Built in branch 5: the turn, the shot with its trajectory, the hit, the blast, the death, the knock-out, the
  conversion, the ignition, a fall, a reaction. Not built, and handed on (branch audit M6, M5): the events for an
  item created or removed (`SpawnNewItem`, corpse items, a spent clip), a terrain part destroyed, and a unit spawned
  by `SpawnNewUnit`; clients refresh those from their queries after the revision moves (ADR 0037), which meets the
  rule. Branch 6's per-viewer event filter (B2) owns the filtered form of every event, these included, and the
  branch 5 client draws the unfiltered events of a single-player battle until then; Phase 8's replay can draw the
  missing three.
  Animation time collapses (the projectile's flight, `ExplosionBState`'s frames, the dying unit's fall); where that
  changes a rule outcome, ADR 0041 (battle combat intentional differences) records it, created by the first slice that
  needs it. A dying unit ends facing direction 3 (`UnitDieBState`: its constructor sets it for non-direct damage or an
  unconscious unit, `think` turns it there under direct damage); that is a saved outcome and is ported.
- **Interim refusals between slices.** A slice that ports part of the chain refuses by name, before any change, what
  a later slice of this branch ports, so every completed command stays the reference's (D4, as branch 4 did):
  - from S3 until S4: a hit that would take a unit out (health to 0, or stun reaching health) or set it to respawn
    (infection, for `convertInfected`) keeps `battle.casualties-unsupported`;
  - from S3 until S5: a hit that would push the self-destruct explosion keeps `battle.terrain-explosion-unsupported`
    (or a new interim name the slice chooses and S5 retires);
  - from S6 until S9: the reaction check after a melee attack, and from S7 and S8 until S9 the one after an action's
    last projectile, keep `battle.reaction-fire-unsupported` (`HasPossibleReactor`), as walks and kneels do.

  Each slice's status section names the interim refusals it leaves, and the slice that retires them checks none is
  left. (S11 deleted the per-command trial copy: every refusal is made before the first change, and a command that
  would refuse after one faults the battle, ADR 0038. ADR 0040's copy now serves the briefing only.)
- **A refusal before the turn, a stop after it.** The checks `ActionMenuState::handleAction` makes before an action
  starts are refusals before any change. They differ by action:
  - aimed, snap and auto shots: the weapon offers the action, its research (`getRequirements`) and `canUseWeapon`;
    no time unit or ammo check;
  - a throw: none of these (the action menu lists it);
  - a launch: research, `canUseWeapon`, `haveTU` and ammo for `BA_LAUNCH`, then the waypoint count in `primaryAction`;
  - a melee hit: research, `canUseWeapon`, `haveTU`, and a target in `validMeleeRange` in the facing direction or
    `validTerrainMeleeRange` (`STR_THERE_IS_NO_ONE_THERE`); there is no targeting turn (below);
  - priming: research and `canUseWeapon`, then the fuse (`PrimeGrenadeState` for a settable one).

  For shots, throws and launches, `primaryAction` then pushes the targeting turn (`UnitTurnBState`, which pays each
  eighth and does not check the reserve) with no further check. Only then does `ProjectileFlyBState::init` check time
  units (`haveTU`), ammo (`getAmmoForAction`: `STR_NO_AMMUNITION_LOADED`), range and throw range, and
  `createNewProjectile` the line of fire. A check that fails after the turn ends the command with its reason as an
  event (`STR_NOT_ENOUGH_TIME_UNITS`, `STR_NO_AMMUNITION_LOADED`, `STR_OUT_OF_RANGE`, `STR_NO_LINE_OF_FIRE`,
  `STR_UNABLE_TO_THROW_HERE`), as a walk's later stop does (ADR 0040). Only when the shooter already faces the target,
  so the turn changes nothing, is such a failure a refusal. The line-of-sight rule of a targeted unit (`isLOSRequired`)
  belongs to the psi amp and the mind probe, which are branch 6's.
- **Accuracy, damage and randomness (D7).** Accuracy (`getFiringAccuracy`, `getAccuracyModifier`, the kneel bonus, the
  one-handed penalty, `applyAccuracy`'s classic form), damage rolls (`RuleDamageType::getRandomDamage` for every random
  type), the side and body part hit, catching fire and the infection chance draw from the battle's stream in the
  reference's call order; exact streams stay a non-goal. Tests force hits and misses with a scripted random source and
  pin structure (which voxel, unit and tiles are hit) under fixed draws.
- **Stat bonuses.** `RuleStatBonus` (`damageBonus`, `meleeBonus`, `accuracyMultiplier`, `meleeMultiplier`,
  `throwMultiplier`, `closeQuartersMultiplier`, with the defaults `setFiring`, `setMelee`, `setThrowing`, `setStrength`,
  `setFlatHundred` and `setCloseQuarters`) is a polynomial of unit statistics that the reference compiles into a script.
  The port evaluates the coefficient form natively: the defaults and a YAML mapping, with the `statDataMap` stat
  functions, the four coefficients and the generated script's scaling by 1000 and rounding. A bonus written as script
  code is a tactical script binding (branch 8): a battle whose items or armors bind one is refused at the briefing and
  for its commands with `battle.stat-bonus-script-unsupported` (branch 8). Branch 4's
  `battle.flare-power-bonus-unsupported` narrows to that case and merges into the new name (S1).
- **Combat script hooks are branch 8's.** `hitUnit`, `damageUnit` and `damageSpecialUnit` (with their ammo forms),
  `tryMeleeAttack` (item and unit), `reactionWeaponAction`, `reactionUnitAction`, `reactionUnitReaction` and
  `awardExperience` run on every hit, reaction and experience award. A battle whose rules bind one is refused at the
  briefing and for its commands with `battle.combat-script-unsupported` (branch 8), checked where
  `battle.visibility-script-binding-unsupported` is (`CampaignBattles`' gate). The corpses and converted units this branch
  creates follow the generator's handling of `createItem` and `createUnit` (`UnitEquipment`, branch 8). The
  `vaporParticle*`, `recolor*` and `select*Sprite` hooks are presentation (Phase 8).
- **Death and unconsciousness belong here (plan change).** A hit takes units out, and the reference handles that within
  the same action through `checkForCasualties` and `UnitDieBState`. So this branch ports the whole casualty path:
  - the kill statistics and the murderer;
  - the morale changes a death or a stun brings (the numbers only; panic and berserk are branch 6's turn processing);
  - `killSoldier`: the soldier goes to the memorial with its `SoldierDeath` during the battle;
  - corpses from the armor's `corpseBattle`, `itemDropInventory` (`weaponSelfDestruction` off), the unconscious body
    item and its removal, and `instaKill` of a unit that falls unconscious and cannot be captured;
  - the spotting resets, `convertUnit` (`spawnUnit`), `convertInfected`, `reviveUnconsciousUnits` and `knockOut`;
  - the saved side effects of `UnitDieBState`: its constructor marks every node that is not a dummy within a squared
    distance of 4 of a dying hostile unit `TYPE_DANGEROUS` (a saved node type), and `clearUnitSelection` clears the
    saved `selectedUnit` and `undoUnit` when they name the unit.

  This retires three refusals that branches 3 and 4 gave to branch 6:
  - `battle.casualties-unsupported`, with the `HasUncheckedCasualty` and floorless-walker gates: the battlescape
    constructor's `checkForCasualties` runs where the reference opens the battlescape;
  - `battle.fall-knockout-unsupported`: a fall with no escape knocks the unit below out;
  - `battle.turn-one-revive-unsupported`: `startFirstTurn`'s `reviveUnconsciousUnits(false)` and `convertInfected`,
    with the time unit and energy recovery (`updateUnitStats(true, false)`) that branch 3 ports for `prepareNewTurn`.

  Bleeding, stun recovery and burning at the start of a turn stay branch 6's. `autoEndBattle` does nothing with
  `battleAutoEnd` off (its default), so a death ends no battle; ending the battle stays branch 7's.
- **Melee joins this branch (plan change).** `determineReactionType` tries a player's preferred weapon, then the melee
  utility weapon, then the main weapon, each with `BA_HIT` before `BA_SNAPSHOT`; `brutalScoreFiringMode`
  scores melee reactions, and close-quarters combat (`enableCloseQuartersCombat`, off by default but set by mods) rolls
  `meleeAttack` before a shot. Melee therefore moves from branch 6 to this branch: `MeleeAttackBState`, `meleeAttack`,
  `meleeAttackCalculate`, `validMeleeRange`, `validTerrainMeleeRange`, the melee dodge, and a firearm's butt
  (`meleeType`). These stay branch 6's: psi (`PsiAttackBState` and the psi amp's actions), the item uses (medikit,
  scanner, mind probe), skills, and the special abilities other than burning floors (branch 4) and exploding on death (`SPECAB_EXPLODEONDEATH`,
`SPECAB_BURN_AND_EXPLODE`, this branch's self-destruct). The delivery table above
  is updated.
- **Explosions and the destruction branch 4 left.** `explode` (the radius spread over the blockage branch 4 ported,
  `RadiusReduction` and `RadiusEffectiveness`, `battleExplosionHeight` 0), `detonate`, `checkForTerrainExplosions` and
  the chain of terrain explosions, items on tiles (`ToItem`), the unit part of `hit` and `hitUnit`, self-destruct
  (`selfDestructItem`), and the units and items `ExplosionBState::explode` spawns (branch 3's spawn code). This retires
  `battle.hit-unit-unsupported` and `battle.terrain-explosion-unsupported` (branch 4), and branch 1's two generation
  refusals: a crashed UFO's power sources (`explodePowerSources`, a hidden explosion with its casualty check) and map
  grenades primed at -2 (`explodeOtherJunk`). `battle.module-map-unsupported` also retires. A module destroyed in a
  block that a saved module map lacks indexes past a `std::vector` (TileEngine.cpp:3715 and 4061), which is
  undefined. ADR 0039 says branches 5–7 must refuse such a block; for the destruction this plan changes that, as
  AGENTS.md allows for undefined behaviour: the port skips that count, S5 records it in ADR 0041 and amends ADR 0039's
  line to point there. The AI (branch 6) and the debriefing (branch 7) keep ADR 0039's rule.
- **Throwing, priming, launching and proximity.** This branch ports:
  - `BA_THROW`: `validThrowRange`, `getMaxThrowDistance`, `validateThrow`, `calculateThrow`, and the landing item
    through `itemDrop` (gravity, light) and `fuseThrowEvent`;
  - `BA_PRIME` and `BA_UNPRIME` (`PrimeGrenadeState`, fuse timers);
  - `BA_LAUNCH` with waypoints (`getCurrentWaypoints`; the missile flies from waypoint to waypoint);
  - all of `checkForProximityGrenades`: the explosion, enabling fuses, removing `proximityExplode` items, the flare's
    glow, death traps.

  This retires `battle.proximity-unsupported` and narrows branch 4's death-trap test (any `STR_DEATH_TRAP_<n>`) to
  the reference's. `BAM_MISSILE` is the AI's search for a blaster launcher's waypoints (`AIModule` only), so it moves
  to branch 6 (a plan change from branch 4's note); the player places the waypoints. Grenades exploding at the end of
  a turn (`fuseTimerEvent`) are branch 6's. The inventory's loading, unloading and quick swap (`Inventory::unload`
  with `quickUnload`, a load with its cost, the Shift swap of Inventory.cpp:1029–1067, each with its battle and
  pre-battle rules) retire `battle.inventory-ammo-unsupported`. Priming and unpriming from the inventory (a right
  click) exist only in an inventory without time units, the pre-battle one (`Inventory.cpp:1135`, `!_tu`; a base's
  inventory only with `includePrimeStateInSavedLayout`, off by default); in battle the action menu primes. They
  retire `battle.inventory-prime-unsupported`. `battle.inventory-throw-unsupported` names no reference feature (the inventory
  screen does not throw) and is removed.
- **Reaction fire is real; the leak ends.** `checkReactionFire` runs where the reference calls it: after each walk
  step, after a kneel (`BattlescapeGame::kneel` and the AI's turn-then-kneel), after a landing, after a melee attack,
  and when a shooting or throwing action's last projectile is done. It runs:
  - the reactor list of `getSpottingUnits`, whose spotting branch 4 ported: `determineReactionType` per spotter and,
    with a reaction fire threshold above 0, the accuracy filter (`calculateLimits`' dropoff, `getHitChance`, out of
    range);
  - `getReactor`;
  - `determineReactionType`: the preferred weapon, `reactionsDisabled*`, the melee priority, and `canUseWeapon` whole
    (research, AI use delay, depth, two-handed, mana);
  - `tryReaction`: the hostile reactor's `explosiveEfficacy`, the reaction form of `brutalScoreFiringMode` (with the AI
    module `tryReaction` creates for a unit that has none), and the reaction chance and its draw.

  The reaction's shot or melee hit resolves within the same command, and a walk that drew a reaction stops
  (`UnitWalkBState`). Hits set `BattleUnit.HitState`; `resetUnitHitStates` is the AI think's (`BattlescapeGame::think`)
  and clears it in branch 6.
  `HasPossibleReactor` and `battle.reaction-fire-unsupported` retire, which ends the refusal that told the player an
  unseen unit was near. The acceptance driver's `WithOpponentsSpent` goes. The trial copies (ADR 0040) exist to catch
  refusals met after a change. When the last of those refusals retired, S11 deleted the commands' copy; `TrialRefusal`
  stays for the briefing's primed spawns (`TrialSpawnRefusal`). A copy that must stay is listed in the status record
  with the refusal that needs it and its Release cost on the largest acceptance map
  ([audit follow-up](#audit-follow-up-2026-11-14), A3).
- **The battle runtime (S5b; audit A1, A2, A4, C1).** One object holds what a battle command needs: the state, the
  rules, the random source, the campaign link, the options, the revision and an ordered event sink. It is set when a
  battle is generated or restored, so no entry point assigns the random source and no rule method takes the rules as
  a parameter it could get wrong. It has the battle's command registry; `CampaignBattles` forwards a battle command to
  it once and keeps the campaign's side (start, restore, the hand-over). An exception in a battle command faults the
  battle: later commands are refused and the host offers the last save (ADR 0038). An unknown command is a refusal.
  The slice changes no rule outcome, refusal text or save output.
- **Events come from the sink.** A rule raises its events where the outcome happens, in the reference's order; a
  command returns what the sink collected. `ExplosionLog` becomes events of the sink. S6–S9 raise the events of the
  attack chain as they port it, so S10 replays them without a second pass over the rules.
- **Script hook call sites (audit C2).** The runtime carries a hooks interface with a method per tactical script the
  reference runs (`hitUnit`, `damageUnit`, `tryMeleeAttack`, the reaction hooks, `awardExperience`, the visibility and
  stat bonus scripts, and the rest as they are met). The default does nothing and returns the unscripted values. Each
  slice calls the hook where the reference calls the script, with the values the script may change. The script
  refusals stay until a hook is bound (branch 6 for the first family, branch 8 for the rest), so behaviour is
  unchanged.
- **User options at their defaults** (added to branch 4's list):
  - `battleUFOExtenderAccuracy` off;
  - `battleRealisticAccuracy` and `oxceEnableOffCentreShooting` off: the non-realistic `applyAccuracy` and
    `canTargetUnit`, no `checkVoxelExposure`;
  - `shootingSpreadMode` 1, not vanilla's 0: `applyAccuracy`'s uniform spread (`xyShift` scaled by 0.839) and its
    redraws, which S2 ports as the default form;
  - `useChanceToHit` on: the accuracy the cursor shows (`Map`) and the reaction threshold filter of
    `getSpottingUnits` go through `Projectile::getHitChance` with the mod's hit chance tables;
  - `diagTerrainMelee` off (`validTerrainMeleeRange`);
  - `forceFire` on: the command's force-fire flag, which the client sets with Ctrl;
  - `battleConfirmFireMode` off (the desktop default), `battleExplosionHeight` 0, `battleInstantGrenade` off,
    `weaponSelfDestruction` off, `battleAutoEnd` off, `battleNotifyDeath` off (a notice only).

  The combat constants are rule data: `damageRange`, `explosiveDamageRange` and `fireDamageRange`,
  `kneelBonusGlobal`, `oneHandedPenaltyGlobal`, `noLOSAccuracyPenaltyGlobal`, the close-quarters fields, the hit
  chance tables, `ai.reactionFireThreshold` and `reactionFireThresholdCiv` (`getReactionFireThreshold`, read by
  `getSpottingUnits`), `tuRecoveryWakeUpNewTurn` (`reviveUnconsciousUnits`), `extendedExperienceAwardSystem`,
  `extendedSpotOnHitForSniping`, `stunningImprovesMorale`, and the morale loss modifiers.
- **Hidden information.** The attack queries take the viewer. These are the action menu's actions with their costs, and
  the accuracy for a target (`ActionMenuState`, the cursor). They answer only for a unit of the viewer's side on its
  turn, aiming at a tile the viewer has discovered. A refusal or stop reason never names a unit the viewer has not
  spotted. A shot's event carries the voxels of its trajectory over the tiles the viewer's side sees when it is fired
  (a tile one of its units sees then, not one it explored before), all of them on the viewer's own turn (`Map::draw`
  draws the projectile while X-COM is on turn or its tile is visible); a shot by a shooter
  the viewer has not spotted loses the shooter, and the client does not draw it.
- **Saved state.** What this branch changes is typed battle state since branch 2: health, stun, wounds per body part,
  armor per side, morale, fire, the murderer and fatal-shot fields, statistics, experience, the AI's `wasHitBy`, ammo
  quantities, fuses, and corpses with their units. A battle reloaded after combat equals the live one in its saved and
  derived state; the reload comparisons check this. The hit log (`appendToHitLog`) is runtime text that the next turn's
  screen shows; it is not saved and is left to branch 6's end of turn and Phase 8.
- **Out of scope.** Turn processing and its effects: fuses at the end of a turn, bleeding, stun and morale recovery,
  burning units, panic, smoke and fire damage (branch 6). Also branch 6's: psi, item uses, skills, and the AI's own
  turns. The end of the battle and the debriefing are branch 7's, script bindings branch 8's. Sounds, sprites and
  the projectile and explosion animations are Phase 8 presentation.

### Slices

| Slice | Scope | Tests beyond the corpus |
|---|---|---|
| S0 | This plan and the [battle combat status](battle-combat-status.md) record | none |
| S1 | Combat groundwork: the item rules' combat fields (battle type, power, the damage and melee types with `damageAlter` and `meleeAlter` as a full `RuleDamageType`, accuracy per action, ranges and dropoff, the action configs with shots and ammo slots, clip size and compatible ammo, explosion radius, shotgun, arcing, `ignoreAmmoPower`, power range reduction, waypoints, `LOSRequired`, two-handed, `specialUseEmptyHand`, fire extinguisher, zombie unit, and the research and depth fields `canUseWeapon` reads); `RuleStatBonus`'s coefficient form; the armor's damage modifiers, corpses, dodge and threat, self-destruct, pain and zombie immunity; the unit rule's capturable and spawn fields; the combat constants; `RuleDamageType::getRandomDamage` for every random type and the `get*FinalDamage` conversions; `battle.combat-script-unsupported` and `battle.stat-bonus-script-unsupported` | each projected item, armor and unit rule field at its default and read from a mod (the action configs' fallbacks, `damageAlter` over the item's type); each combat constant at its default and read; each random type's range; each conversion; a stat bonus mapping, a default, and the rounding at a half; a scripted bonus and a bound combat hook refused at the briefing and for a loaded battle's commands |
| S2 | Line of fire and accuracy: `getOriginVoxel` for each action, the firing forms of `canTargetUnit` and `canTargetTile` with `rememberObstacles`, `adjustTargetVoxelFromTileType`, `calculateLineVoxel` storing the trajectory, `calculateParabolaVoxel`, `validateThrow`, `validThrowRange`, `getMaxThrowDistance`, `getFiringAccuracy`, `getAccuracyModifier`, `Projectile::calculateTrajectory`, `calculateThrow` and the classic `applyAccuracy`, `isOutOfRange`, the whole `canUseWeapon`; the viewer-scoped aim queries (actions, costs, accuracy for a target) | a target behind a wall without a line of fire; a unit half in cover hit on an exposed voxel; a kneeling and a wounded shooter's accuracy; the one-handed penalty; range limits and the dropoff; the uniform spread of `shootingSpreadMode` 1; `getHitChance` with the hit chance tables; a throw over a low wall and one blocked by a ceiling; an arcing shot; the target voxel's order (unit, object, wall, floor); each `canUseWeapon` refusal (research, AI use delay, depth, `STR_MUST_USE_BOTH_HANDS`, mana, psi skill); the aim queries refused for another side's unit, off its side's turn and at an undiscovered tile |
| S3 | Damage to units: `hitUnit`, the unit part of `hit`, `BattleUnit::damage` (resistance, side and body part, armor and `ArmorIgnore`, every conversion, overkill, pain immunity, wounds, morale loss, fire and the extinguisher, infection, `wasHitBy` and the spotting of the attacker, sniper spotting), the armor's own damage, body items on the hit tile, experience (`awardExperience` and the adders, the extended system off), statistics; `battle.hit-unit-unsupported` retires | each side and body part; armor reducing and ignored; stun damage on pain-immune armor; a wound and its morale; a unit catching fire and the extinguisher; the infection chance and the larger-armor case; experience awarded for a hit (and none for a friend); the statistics counters; `wasHitBy` and the attacker's spotting turns; sniper spotting under `extendedSpotOnHitForSniping`; a burning floor hitting a unit (branch 4's refused case now runs); the interim refusals of a hit that takes a unit out or self-destructs |
| S4 | Casualties: `checkForCasualties`, `UnitDieBState` collapsed (corpses, inventory to the ground, body items, `instaKill`, spotting resets, light and sight), `killSoldier`, `knockOut`, `convertUnit`, `convertInfected`, `reviveUnconsciousUnits` with `placeUnitNearPosition`, `removeUnconsciousBodyItem`, the dangerous nodes around a dying hostile unit, `clearUnitSelection`; the battlescape constructor's check; `battle.casualties-unsupported`, `battle.fall-knockout-unsupported` and `battle.turn-one-revive-unsupported` retire | a death with its kill statistics and morale (enemy, friendly fire, civilian); a stun with `stunningImprovesMorale`; a soldier to the memorial; a 2x2 corpse; a carried unconscious unit dying; a zombie conversion; a revival next to a big unit; a fall knocking out a unit with no escape; a loaded battle with a unit at 0 health; a dying alien's nodes marked dangerous and saved; the selected and undo units cleared; the facing direction 3 of a dying unit |
| S5 | Explosions: `ExplosionBState` (power, radius, damage type, `hit` or `explode`), `explode`, `detonate`, `checkForTerrainExplosions` and its chain, items on tiles, self-destruct, the explosion's spawns, `itemDrop`; the two generation refusals, `battle.terrain-explosion-unsupported` and `battle.module-map-unsupported` retire (ADR 0041) | a radius stopped by a wall and passing a door; the damage falloff; a chain of terrain explosions; a crashed UFO battle generated with its power sources exploded and their casualties; a map grenade primed at -2 exploding at generation (`explodeOtherJunk`); an item destroyed by `ToItem`; a unit self-destructing on death and its explosion; an explosion's spawned unit and item; a base module lost, and one in a block the saved map lacks |
| S5b | Battle runtime ([audit follow-up](#audit-follow-up-2026-11-14)): the runtime object and the battle's command registry, with `CampaignBattles` reduced to the campaign's side; the fault path and the refusal of an unknown command; the event sink, with S3–S5's outcomes (hits, casualties, blasts, fire) raised through it; the hooks interface and its call sites in S1–S5's code; the trial copy given the campaign link | a battle command draws from the campaign's stream without a per-command assignment; a handler that throws faults the battle and the next command is refused; an unknown command refused; a trial copy reads the campaign's difficulty; a hit, a death and a blast raise their events in the reference's order; each hook call site reached with the default hooks; existing battle tests and oracles unchanged |
| S5c | The runtime's mechanical remainder (audit A1/A2): the `rules` parameter of the battle methods and the 38 `Revision++` sites move behind the runtime (the state holds the rules; the runtime bumps the revision once per command), and `BattleOptions` is read from the runtime | no rule outcome, refusal text or save output changes; the existing battle tests and oracles unchanged; a battle option is read from the runtime |
| S6 | Melee and the attack command: `Attack` with `BA_HIT` (`MeleeAttackBState`: the player strikes in its facing direction with no targeting turn, and only a reaction turns, for free, in `init`; the cost, the to-hit roll, the dodge and its back penalty, a firearm's butt, terrain melee, a burn-floor attacker), `meleeAttack`, `meleeAttackCalculate`, `validMeleeRange` (big units, other levels), `validTerrainMeleeRange`; the command's events, refusals and stops; the reaction check after it stays `battle.reaction-fire-unsupported` until S9 | a hit and a miss; a dodge from behind; a big unit's reach; a rifle butt; a wall struck by terrain melee; refused when not adjacent or without time units |
| S7 | Shooting: aimed, snap and auto (all of `ProjectileFlyBState`: the targeting turn with a turret turning alone, the checks and stops, each shot, ammo spent, shotgun pellets, explosive ammo exploding two voxels back, `projectileHitUnit`, statistics, the auto-shot loop, spray waypoints, force fire), close-quarters combat, `updateEnemyKnowledge` | a hit and a miss on a unit; a shot destroying an object; the out-of-range, no-line-of-fire, no-ammo and time-unit stops after a turn, and the same checks as refusals when the shooter already faces the target; an auto shot of three; spray waypoints (the shots spread between them, a waypoint past the range moved to it); force fire at a tile with a unit on it; a shotgun; explosive ammo; a turret; close-quarters on and off |
| S8 | Throwing, priming, launching and proximity: `BA_THROW`, `BA_PRIME` and `BA_UNPRIME`, `BA_LAUNCH` with waypoints, the landing item (`itemDrop`, gravity, light), `fuseThrowEvent`, all of `checkForProximityGrenades`; the inventory's load, unload, quick swap, and the pre-battle prime and unprime; `battle.proximity-unsupported`, `battle.inventory-ammo-unsupported` and `battle.inventory-prime-unsupported` retire and `battle.inventory-throw-unsupported` goes | a throw landing and one out of range; a hot grenade; a primed fuse; a proximity grenade set off by a walk; a death trap; a thrown flare lighting the floor; a launch with three waypoints; loading, unloading and the Shift quick swap with their costs, in battle and before it; priming and unpriming in the pre-battle inventory |
| S9 | Reaction fire: `checkReactionFire`, the reactor list of `getSpottingUnits` with the reaction fire threshold, `getReactor`, `determineReactionType`, `tryReaction`, the AI's reaction scoring; reactions after walk steps, kneels, landings and attacks; the walk's stop; `HitState` (set by hits; its reset is branch 6's, with the AI think); `HasPossibleReactor` and `battle.reaction-fire-unsupported` retire; the trial copies reviewed | a walk drawing a snap shot and stopping; a reactor out of range; a reactor below the reaction fire threshold (`getHitChance`); the score order and its reduction per reaction; a melee reaction; a preferred and a disabled hand; a hostile reactor holding an explosive shot that would hit its own side; a kneel drawing a reaction; an attack whose reaction kills the attacker |
| S10 | Battlescape client: the action menu from the hand and special-weapon buttons with costs and accuracy; targeting with the cursor's accuracy, Ctrl for force fire, the launch waypoints and launch button; priming and throwing; the reserve buttons as commands (the saved `TUReserved` and `kneelReserved`, written by the side-owning slot as `SelectUnit` is); the replay of shots, impacts, explosions and deaths; the carried unit's visible-unit button; health and wounds in the panel. This branch's later-button refusals are replaced (`battle.shooting-unsupported`, the hand buttons, `battle.launch-unsupported`, the special-weapon button, the reserve buttons, `battle.visible-unit-carried-unsupported`). The action menu still lists the branch 6 actions of the items it shows (`ActionMenuState`): the medikit, scanner and mind probe refuse with a new `battle.item-use-unsupported` and the psi amp's actions with `battle.psi-unsupported`, both owned by branch 6; the psi and skills buttons are relabelled to branch 6 | scripted loop tests: an aimed shot, a throw, a melee hit, a refused shot showing its reason, a reaction during a walk replayed, a reserve set and saved, a medikit and a psi amp action refused with branch 6's names |
| S11 | Acceptance on branch 1's battles and the private active-battle saves (below); attack and explosion timings in the performance baselines | none beyond acceptance |
| — | Branch audit (`git diff main...HEAD`), done: its findings are closed (the ground weapon's load, the danger zone of an inventory drop, the dead refusal plumbing, the scripts of what a command creates, the psi ammunition refusal) and the open points are handed on in [the hand-off below](#handed-on-from-branch-5) | the audit's tests |

Acceptance: this covers each acceptance battle of branch 1 that starts (the three Rosigma battles stay refused at the
briefing by branch 8's `battle.new-turn-script-unsupported`). After the first turn, and without branch 4's
opponents-spent setup, a soldier walks out and draws reaction fire wherever the rules say (or no reaction). A soldier
fires an aimed shot at a spotted unit, or at a discovered tile when none is spotted. It throws a grenade where the
battle has one, and strikes in melee where a unit can reach another. Damage, deaths, corpses and destroyed terrain
follow the rules. The battle validates, then saves and reloads with equal saved and derived state, and equal sight
state except that a reload after a fight may discover more tiles (the load's field of view looks from every unit at
once; a live blast updates its radius), and each viewer still sees only its own side's spotted units. A crashed-UFO deployment generates with its power sources
exploded; S11 stages one from the corpus if none of branch 1's battles is one. Each private active-battle save loads,
and a player unit with a weapon attacks, or the attack is refused for a named reason of a later branch. Attack and
explosion costs on the acceptance maps are recorded in the performance baselines; the largest map (Rosigma, whose
soldiers' commands the visibility script, until branch 6 S8, and then `battle.new-turn-script-unsupported` refuse) is
recorded by branch 8.

## Handed on from branch 5

The branch audit (2026-11-15) assigns what branch 5 leaves to the places below. Branch 6's planning expanded its list
into [its section](#branch-6--battle-turns-and-ai): the turn's end is S9, the AI's combat S16–S25 (`StrikeMelee`'s
target S19, the no-sight score form S22, the throw's danger zone S19 and S23, panic shots S11, `checkForReactivation`
S16), psi and the item uses S13–S15, the events S2. The details are in the
[battle combat status](battle-combat-status.md#handed-on-to-branches-6-and-8).

**Branch 6 (`claude/battle-turns-ai`).**
- *The turn's end.* The danger flags (`BattleMap.Dangerous`, set by `ItemDrop`, the inventory's drop of a live grenade and
  a dying hostile's neighbours' nodes) are cleared for every tile at the end of each side's turn
  (`SavedBattleGame::endTurn`) and in `spreadFireAndSmoke`; they are not saved. Until then they are correct within a
  player's turn only. The same end of turn runs `RunTerrainExplosions` and the fuse timers (`fuseTimerEvent`; a timed grenade's blast is
  `GetBeforeShoot(BA_TRIGGER_TIMED_GRENADE, unit, item)`: the attacker is the unit carrying it, else, by `UpdateAttacker`,
  its previous owner, as in `ProximityAttack`), and the AI think's `resetUnitHitStates` clears `HitState`.
- *The AI's combat.* The AI's throw danger zone, the no-sight score form, `StrikeMelee`'s target, berserk and panic shots
  (`PanicHandled`), `checkForReactivation`.
- *Psi and the item uses.* The psi attack (`ExplosionBState`'s `psiAttack` for a psi amplifier that is a shot's damage item:
  until then a battle whose firearm takes a psi amplifier as ammunition is refused with `battle.psi-unsupported` at the
  briefing and for every command), `psiDefence`, the menu's psi, medikit, scanner and mind probe lines
  (`battle.psi-unsupported`, `battle.item-use-unsupported`), the skills button and `skillMenuCheck`
  (`battle.skills-unsupported`).
- *Events.* The per-viewer event filter (B2) filters every event, the replay's unit ids, falls, hits and deaths included
  (branch audit M5). The three events listed under "Built in branch 5" above (item created or removed, terrain part
  destroyed, unit spawned) stay Phase 8's: clients refresh from their queries after the revision moves (ADR 0037),
  which meets the rule, so the AI turns' replay in S26 does not need them.
- *The failure model.* A state branch 6 adds never refuses after a change (ADR 0038); a refusal that cannot be met first
  needs the copy back, with its cost.

**Branch 8 (`claude/battle-scripts-corpus`).** The combat and stat-bonus script bindings (`battle.combat-script-unsupported`,
`battle.stat-bonus-script-unsupported`; `battle.visibility-script-unsupported` moved to branch 6 S8, audit C2, and retired there, leaving `battle.visibility-script-binding-unsupported` for the `RuleMod` resource offsets and the soldier's own tags), which the battle checks for everything a
command can create (`ReachableRules`) and not only for what is in play; `CreateUnit` and `CreateItem`; `origTarg`,
`skillRules` and `moveUpDown`'s move type for the reaction scripts; the attack and explosion timings on the largest
acceptance map (Rosigma), which `battle.new-turn-script-unsupported` keeps refused at the briefing until the new-turn
family is bound.

**Phase 8 (client).** The reactor's free turn, the three missing events, `battleConfirmFireMode`, the middle click's
Ufopaedia, and the inventory screen's choice of a ground item as the target of a drop (`MoveInventoryItem.OntoItemId`
carries it; the screen has no ground positions yet).

Decided by the plan and the ADRs already: branch 5's refusals before a change and the fault after one (ADR 0038), the
animation-time differences (ADR 0041), the per-viewer filtering of events (ADR 0037 and the plan's "Hidden information").

## Branch 6 — Battle turns and AI

Reference (`../oxce-bai/src`): `Battlescape/BattlescapeGame.cpp` (`think`, `init`, `handleAI`, `endTurn`, `requestEndTurn`,
`handlePanickingPlayer`, `handlePanickingUnit`, `psiButtonAction`, `psiAttackMessage`, `primaryAction`'s psi and mind
probe branches, `findItem`, `surveyItems`, `worthTaking`, `takeItemFromGround`, `takeItem`, `checkReservedTU` for the
hostile side), `Savegame/SavedBattleGame.cpp` (`endTurn`, `prepareNewTurn`'s unit part, `selectNextPlayerUnit` for AI
units, `getEnvironmentalConditionsEnabled`, `resetUnitHitStates`, `getPatrolNode`, `newTurnUpdateScripts`,
`ScriptRegister`), `Battlescape/NextTurnState.cpp` (the constructor's rule part, `applyEnvironmentalConditionToFaction`,
`checkBugHuntMode`, `determineReinforcements`, `deployReinforcements`, `addReinforcement`,
`placeReinforcementNearFriend`, `close`), `Battlescape/UnitPanicBState.cpp`, `Battlescape/PsiAttackBState.cpp`,
`Battlescape/ExplosionBState.cpp` (the psi form), `Savegame/BattleUnit.cpp` (`prepareNewTurn`, `updateUnitStats`,
`prepareTimeUnits`, `prepareEnergy`, `prepareHealth`, `prepareMana`, `prepareStun`, `prepareMorale`,
`calculateEnviDamage`, `updateTurnsSince`, `incTurnsSinceStunned`, `convertToFaction`, `getPsiAccuracy`, `heal`,
`painKillers`, `stimulant`, `getMotionPoints`, `clearTimeUnits`, `isAIControlled`, `isAvoidMines`, `isFearable`,
`ScriptRegister` and the script parsers), `Savegame/BattleItem.cpp` (`fuseEndTurnUpdate`, `fuseTimeEvent`, the medikit
quantities, `ScriptRegister`), `Savegame/Tile.cpp` (`ScriptRegister`), `Battlescape/TileEngine.cpp` (`psiAttackCalculate`,
`psiAttack`, `medikitUse`, `medikitRemoveIfEmpty`, `skillUse`), `Battlescape/AIModule.cpp` (all of it: the classic
`think` with its parts, `brutalThink` with its parts, `medikit_think`), `Battlescape/MedikitState.cpp`, `MedikitView.cpp`,
`ScannerState.cpp`, `ScannerView.cpp`, `SkillMenuState.cpp`, `ActionMenuState.cpp` (the medikit, scanner, mind probe and
psi amp lines), `Battlescape/BattlescapeState.cpp` (`btnEndTurnClick`, `btnPsiClick`, `btnSkillsClick`,
`btnZeroTUsClick`, `btnNextStopLClick`, which the deselect key calls with `oxceSwapDontReselectActions` off), `Mod/RuleEnviroEffects.cpp` (environmental conditions), `Mod/RuleSkill.cpp`,
`Mod/RuleItem.cpp` (the medikit, psi and scanner fields), `Mod/Armor.cpp` (the recovery stat bonuses, `psiDefence`,
`fearImmune`), `Mod/Unit.cpp` (`canPanic`, `canBeMindControlled`, `berserkChance`, `isLeeroyJenkins`, `aggression`,
`intelligence`, `pickUpWeaponsMoreActively`), `Mod/RuleSoldierBonus.cpp` (recovery), `Mod/Mod.cpp` (the `ai` constants,
`extendedBerserkWithAimed`), `Engine/Options.cpp` (the defaults below), `Mod/ModScript.h` (`visibilityUnit`).

### Branch decisions

- **The session boundary comes first (audit B1–B5; S1–S4).** Hostile units act in this branch, so before any of them
  raises an event the session is finished as ADR 0037 describes:
  - B1, B4 (S1): the session hands each player the battle queries with the viewer fixed from the player's controller
    slots; clients stop choosing a `BattleViewer`. `CampaignUiSession` is built from the session handle, so
    `Oxce.Engine` holds no `CampaignState`. Unit ownership comes from the battle's controller table for every faction,
    so a human slot can own hostile units. This closes branch 3's named gap "queries carry no player yet".
  - B2 (S2): the sink stamps each event, when it is raised, with the factions that see each unit it names. The session
    filters a committed batch for each attached client's viewer, so an event about a unit the viewer has not spotted is
    dropped, and a shot by an unseen shooter loses the shooter's ID (branch 5's "Hidden information"). A shot keeps the
    voxels of its trajectory whose tiles a unit of the viewer's side sees at the stamp, all of them on the viewer's own
    turn (the second branch audit's R2 and its review's G2). Other players get the events, not the sender's command. A seen unit of another side shows no health, time units, energy or
    stop reason. A blast reaches every viewer (`Map::draw` shows a big explosion wherever it is), and a fire reaches the
    side on turn and the factions that know its tile (X-COM: a tile whose floor it discovered, where `Map::draw` draws
    smoke and fire). The battle client's replay
    of what the session delivers moves to S26 (the AI turns' replay, with the first client that has events to replay). Every event of branches 4 and 5 is covered, including the falls, hits and deaths
    (branch 5 audit M5).
  - B3 (S3): clock requests (speed, cover, interrupt, advance) are commands with a sender. The host loop pumps the clock
    once per frame, and the dogfight timer and the "time can run" decision move to the host. `GeoscapeClient` stops
    interpreting a host failure (A4's remainder).
  - B5 (S4): battle and session commands, events, views and reasons move to a contracts namespace, so `Sessions` and
    `Battles` no longer reference each other's implementation. A namespace-level architecture test keeps it that way
    and checks that `Oxce.Engine` uses contracts and the session only. Read-only content (`RuntimeRuleCatalog`) stays
    readable by clients: it is shared immutable data, not host state. B5 is the `Sessions`/`Battles` cycle (the audit's
    text), so the geoscape screens' use of `Oxce.Gameplay.Campaigns` and `Campaigns.World` (campaign commands, events
    and views, in 17 and 10 files) is not moved. The test lists those two namespaces as an exemption for `Oxce.Engine`, with
    the reason; Phase 8's client work, which finishes the geoscape screens' contracts, removes it.
- **Rule references (A5; S5, S6).** Items, armors and units get one runtime projection each, the catalog's handle
  family, linked through their own registrations. Units and items then hold their rule objects, resolved at creation
  and restore. Both slices are mechanical, like S5c: no rule outcome, refusal or save output changes. They come before
  the AI, which reads rules on every think.
- **One script family end to end (C2; S7, S8): visibility.** The family is `visibilityUnit`, for four reasons:
  - its parser is read-only (const units and tiles), so it needs no writable bindings;
  - its call sites exist (branch 4's `TileEngine::visible` and `isTileInLOS`, `IBattleHooks.VisibilityUnit`);
  - its refusal existed (`battle.visibility-script-unsupported`, retired by S8);
  - the Rosigma acceptance battles need it, along with the new-turn family.

  S7 binds the battle object model the const parsers reach. S8 binds the hook, runs a mod's script and retires the
  refusal. The family is done when every binding its parser can reach is bound (checked against the reference script
  API catalog) and its refusal is gone. The new-turn family (`newTurnUnit` and `newTurnItem`, which write units and
  items) stays with branch 8, as do the other families. Plan change: branch 8's list loses the visibility family.
- **A turn is one command (D3).** `EndTurn` (`requestEndTurn`) resolves the end of the current side's turn and every
  following side whose live units the AI controls, up to the start of the next side with a human controller (with one
  player: the player's next turn). Within that span it runs:
  - the end-of-turn processing;
  - the side changes;
  - each new turn's unit processing, environmental conditions and reinforcements;
  - the panics;
  - every AI unit's actions with the reactions they draw.

  It returns ordered events filtered per viewer (S2). The AI and panicking units act through the state-level entries
  that commands use (the walk routine, the attack chain, `StrikeMelee`), not through session commands, because the AI
  is the host's controller. `NextTurnState` is the client's screen for a side change. Its rule parts (environmental
  conditions, bug hunt, reinforcements) are rules of the side change and run in the command. Animation time collapses.
  ADR 0042 (battle turns and AI intentional differences), created by the first slice that needs it, records where that
  changes an outcome.
- **The failure model inside a turn.** All of an AI turn runs after the command's first change, so nothing in it may
  refuse (ADR 0038, and branch 5's [hand-off](#handed-on-from-branch-5)). An AI choice that is not ported yet is
  refused before the command, by state conditions. A completed command never skips or fakes a choice. A rule that
  would fault on valid state is a validation gap.
- **Interim refusals between slices.**
  - S9 and S10 port routines that tests drive through a state-level entry. S11 registers `EndTurn`.
  - From S11 until S25, `EndTurn` kept the interim `battle.ai-turn-unsupported` before any change (from S20 only for
    a unit that could be brutal), and from the branch audit until S25 `battle.human-side-ai-units-unsupported` for the
    AI-controlled units of a human-played hostile or neutral side. S25 retired both: the brutal AI is ported whole, a
    running game thinks with the classic or the brutal AI by the unit's rules and the options (`isBrutal`, `isNotBrutal`,
    `BrutalAi` for the aliens, `BrutalCivilians` for the civilians), and the AI-controlled units of a human-played side
    think after its panics (ADR 0042).
  - From S11 until S12, `EndTurn` also refuses with `battle.reinforcements-unsupported`, before any change, when a
    wave could deploy in the span (the hostile turn's start, or the player's turn 0); a wave brings units for any
    controller, a human slot's included.
  - A battle whose hostile side a second player slot controls ends the player's turn without the AI refusal (S1's
    ownership), because that slot's units are not the host's to command.
  - The player's psi, item uses and skills keep `battle.psi-unsupported`, `battle.item-use-unsupported` and
    `battle.skills-unsupported` in the rules until S13–S15, and in the client until S27.
- **The end of the battle is branch 7's.** `finishBattle` is called from two places, at different points of the turn:
  - `endTurn`'s check (S9), after the side change and the lighting: a destroyed `MUST_DESTROY` objective, and the turn
    limit's `chronoTrigger`. It returns before `NextTurnState`, so no environment or reinforcement follows;
  - `NextTurnState::close` (S11's `EndTurn`), after the new side's environmental conditions and reinforcements have
    run, on a fresh tally: no live aliens (unless the objective is `MUST_DESTROY` or it is an escort mission with a
    VIP escape), or no live soldiers. A reinforcement wave that brings live aliens therefore continues the battle, and
    an environmental condition that kills the last soldier ends it here.

  Branch 6 ports both and records a pending outcome on the battle, with an event: the aborted flag and the count
  `finishBattle` receives. The tally is `tallyUnits` as the reference has it, with its exclusions: a psi-captured
  hostile unit under `allowPsionicCapture` and a surrendering capturable one (`isSurrendering`: the mod's
  `surrenderMode`, `autoSurrender`, `canSurrender` and panic or berserk status; `prepareNewTurn` clears the flag).
  These are rules of the end check and of `_cheating`, so S9 ports `tallyUnits` with `isSurrendering`; branch 7 keeps
  surrender's effect on the debriefing. Every later battle command, and saving, is then refused with
  `battle.outcome-unsupported` (branch 7), which branch 7 retires with the debriefing. The reference calls
  `finishBattle` at once and never saves in that state, so the refusal loses nothing. ADR 0042 records the pending
  state. (`areAllEnemiesNeutralized`, a `battleAutoEnd` path, is off with its option.)
- **The order of a turn is the reference's.**
  1. `endTurn`: UFO doors close; hot grenades and expiring items fire (not when the ending side is neutral); terrain
     explosions run; fuses update (not for the neutral side).
  2. `SavedBattleGame::endTurn`: turrets reset; the side changes; at the neutral-to-player change fire and smoke
     spread (`prepareNewTurn`: `Tile::prepareNewTurn`, `applyEnvi`, then every unit's `calculateEnviDamage`), before the
     turn counts on, with `_cheating` and the turns-since counters; each unit's new turn runs; the danger flags clear;
     the new-turn scripts run.
  3. The terrain explosions run again, then the casualty check, the lighting and the field of view, then `endTurn`'s end
     check (`MUST_DESTROY` and the turn limit only).
  4. At a player or hostile side's start, `NextTurnState` applies the environmental conditions, runs the bug hunt check
     (player) and deploys reinforcements (hostile; the player at turn 0), then `close` runs the live-unit end check.
  5. Panics: the player's at the start of its turn, before any command, and when a loaded battle opens at turn 2 or
     later (`BattlescapeGame::init` resets `_playerPanicHandled` only for the player's side above turn 1); an AI unit's
     before its think. A human-controlled hostile or neutral side has no reference. Its panicking units run like the
     player's: at the start of that slot's turn, before its first command and when a loaded battle opens (ADR 0042).
     The reads of `isAIControlled` (the panic path, `handleAI`'s unit choice, `think`'s side and the medikit think)
     follow the unit's controller, which is the host only for the AI sides; the reference's faction test is the
     default case.
  6. Then the AI.
- **Recovery bonuses.** The armor's recovery fields and `RuleSoldierBonus`'s recovery are `RuleStatBonus` values. S10
  ports their coefficient form, as branch 5 did for the other stat bonuses. `battle.turn-recovery-script-unsupported`
  (branch 8) narrows to the scripted form.
- **Morale and panic.** `prepareMorale` rolls panic at `100 - 2 * morale`, with berserk at one in three or the unit's
  `berserkChance`. A panicking unit flees (half the time: it drops both hands' weapons and walks to one of 20 tries
  within 5 tiles) or freezes. A berserk unit turns and shoots (`UnitPanicBState`, `extendedBerserkWithAimed`). The state
  aborts the unit's turn at its construction (`abortTurn`), fires at most 10 berserk shots, and ends by standing the
  unit, clearing its time units and adding 15 morale. These are branch 5's "berserk and panic shots" (`PanicHandled`). A player seldom commands a
  panicking unit, because the panic runs first (a save that holds one the load did not handle, at X-COM's turn 1 or for a unit whose
  original faction is not the side on turn, can). `battle.walk-unit-busy-unsupported` therefore retires (S11), and a walk
  of a unit that is not standing (a panicking one included) becomes input validation (`battle.walk-unit-not-standing`).
- **Psi, item uses and skills are commands; their results are hidden information.**
  - Psi attacks are `Attack` kinds (`BA_PANIC`, `BA_MINDCONTROL`, the psi amp's `BA_USE`). Mind control moves the unit
    to the attacker's faction and controller until `prepareNewTurn` returns it, and the session's ownership follows (S1).
  - Each medikit action (heal a body part, stimulant, painkiller) is one command; `MedikitState` is the client's screen.
  - The scanner and the mind probe spend time units in a command. What they reveal (the motion points of
    `getMotionPoints`, the target's statistics) is a query for the user's viewer only.
  - A skill is a command through `skillUse`. Almost all skill behaviour is the `skillUseUnit` script, which refuses as a
    combat script (branch 8) when bound.
  - Their scripts (`tryPsiAttackItem`, `tryPsiAttackUnit`, `healUnit`, `skillUseUnit`) and the armor's `psiDefence`
    get hook call sites (audit C2). Their bindings are branch 8's.
- **Special abilities.** The three `SpecialAbility` values are done: burning floors in branch 4, exploding on death and
  burn-and-explode in branch 5. What the delivery row calls special abilities is the per-unit abilities that turn
  processing, psi and the AI read: `fearImmune`, `canPanic`, `berserkChance`, `canBeMindControlled`,
  `isLeeroyJenkins`, the armor's recovery. Each is ported by the slice that reads it.
- **Both AIs.** `isBrutal` picks `brutalThink` or the classic `think`:
  - hostile units are brutal by `brutalAI` (default on);
  - neutral units are not, by `brutalCivilians` (default off);
  - the unit rule's `isBrutal` and `isNotBrutal` override.

  So civilians and non-brutal units need the classic AI, and both are ported whole (classic S17–S20, brutal S21–S25).
  Choices draw from the battle's stream in the reference's call order; tests pin them with scripted draws. The AI
  reads what the reference's AI reads (its own unit's lists, the turns-since-spotted memory, `_cheating`). That is host
  state, and it reaches clients only through filtered events and queries. Saved AI state is branch 2's
  (`AIModule::load` and `save`); the per-think state (`_reachable`, the target counts) is recomputed. `BAM_MISSILE`, the
  AI's waypoint search, arrives with the waypoint actions (S19, S23).
- **Reinforcements (S12).** Waves deploy at the start of the hostile turn, and at turn 0 for the player's side, as
  `NextTurnState` does. Their units come from the generator's unit code. `ReachableRules` adds the deployment's wave
  units, so the script gate sees them. Branch 3's `battle.reinforcements-unsupported` retires at the briefing and in
  the turn.
- **User options at their defaults** (added to branches 4 and 5's lists):
  - `brutalAI` 1, `brutalCivilians` 0, `sneakyAI` off, `aiCheatMode` 0, `aiPerformanceOptimization` off, `avoidMines`
    on (`isAvoidMines`);
  - `autoCombat` off: no player unit is AI-controlled (a mod that fixes it on is refused with
    `battle.auto-combat-unsupported`, Phase 8's);
  - `strafe` off: a brutal unit never runs, since `handleAI` runs only with it (a mod that fixes it on gets the run:
    `wantToRun` is ported, and the turret-direction sight; the player's Ctrl and Alt walks are Phase 8's input);
  - `battleUFOExtenderAccuracy` off, `battleExplosionHeight` 0 and `alienBleeding` off, which the AI and the rules read
    and the two corpus mods fix: carried the same way (branch audit);
  - `battleRealisticAccuracy`, `oxceEnableOffCentreShooting`, `battleAutoEnd`, `battleInstantGrenade`,
    `weaponSelfDestruction` and `instantPrime` off (`battleAutoEnd` is read since S19j): the rules are modelled only off, and a mod that fixes one on is
    refused with `battle.fixed-option-unsupported` (Phase 8's);
  - these are defaults, not constants: a mod's `fixedUserOptions` are loaded over them (`Mod::loadAll`), so the battle
    reads the fixed value of each option it models (branch audit; ADR 0042, "The options a mod fixes");
  - so do branch 5's `shootingSpreadMode`, `useChanceToHit`, `diagTerrainMelee`, `forceFire`, `battleAltGrenades` and
    `battleTerrainSquishyness`, branch 4's `updateTurnsSinceSeenByClue` and `oxceTogglePersonalLightType` (a HIDDEN
    option, which `Mod::loadAll` fixes too: 2 keeps the personal light toggle in the campaign's `togglePersonalLight`,
    saved as `SavedGame::save` writes it, and any value but 1 and 2 keeps it nowhere) and this branch's
    `autosaveFrequency`: the rules read them as constants until the second branch audit carried them with the
    reference's other values;
  - `traceAI` off (logging only), `skipNextTurnScreen` and `noAlienPanicMessages` off (client), `autosaveFrequency`
    5 (S11), `battleAutoEnd` off, `oxceSwapDontReselectActions` off (the deselect key is "next and stop" by list order).

  The `ai` constants are rule data: `useDelayBlaster`, `useDelayFirearm`, `useDelayGrenade`, `aiUseDelayProxy`,
  `useDelayMelee`, `useDelayPsionic`, `useDelayMedikit`, `fireChoiceIntelCoeff`, `fireChoiceAggroCoeff`,
  `extendedFireModeChoice`, `respectMaxRange`, `destroyBaseFacilities`, `pickUpWeaponsMoreActively`,
  `pickUpWeaponsMoreActivelyCiv`, `reactionFireThreshold`, `reactionFireThresholdCiv` (branch 5) and the
  `targetWeight*` fields; the legacy top-level keys `turnAIUseGrenade` and `turnAIUseBlaster` (read before the `ai`
  node, which overrides them) set `useDelayGrenade` and `useDelayBlaster`. Three more are top-level mod keys:
  `tooMuchSmokeThreshold` (read with them) and `extendedBerserkWithAimed`; `fireDamageRange` is branch 5's.
  (`maxLookVariant` is read by the reference only for the soldier avatar, `SoldierAvatarState`, and so is Phase 8's.)
- **Saved state.** What this branch changes is typed battle state since branch 2: the side and turn, units' turn state
  (time units, energy, health, stun, morale, mana, fire, wounds, panicking and berserk status, the turns-since
  counters, `dontReselect`), the AI module, fuses and the items a turn removes. A battle saved at a player turn and
  reloaded continues like a never-saved one, and the reload comparisons check this. Danger flags and hit states stay
  unsaved (branch 5).
- **Out of scope.** These belong to other branches:
  - branch 7: `finishBattle`, abort, the debriefing, and surrender's effect on the debriefing's recovery (the end
    check's `tallyUnits` with `isSurrendering` is S9's);
  - branch 8: script bindings other than the visibility family;
  - Phase 8: the hit log and `TurnDiaryState`, sounds, the next-turn screen's art, `UnitInfoState`'s look (the mind
    probe shows its query in a plain panel); `autoCombat` (the player's AI-controlled units: the option, the per-soldier
    flag, its toggles and the turn `RunEndTurn` would run for them after the panics, ending when none is left to
    select) and debug play; the battlescape client's later buttons and codes (`LaterButtons`: abort is branch 7's, the
    stats, options and minimap are Phase 8's), the wave briefing's button (done in Phase 8 branch 1 S16d, which retired
    `battle.reinforcement-briefing-unsupported`) and the inventory screen's layout, clear, auto equip, template and rename flows;
  - Phase 8: the battle options the rules model only off (`battleRealisticAccuracy`, `oxceEnableOffCentreShooting`,
    `battleAutoEnd` (read since S19j), `battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`: `battle.fixed-option-unsupported`)
    and the player's Ctrl and Alt walks (run, strafe, sneak, the turret's strafe) under a mod that fixes `strafe` on;
  - not battle options, though a mod can fix them (the battlescape, AI and auto keys of `Options.cpp` that no battle
    rule reads; second branch audit's inventory): the client's and the UI's (`battleDragScrollInvert`,
    `battleHairBleach`, `battleSmoothCamera`, `battleConfirmFireMode`, `battleThrownSpeed` (a thrown projectile's
    animation speed), `showMoreStatsInInventoryView`, `skipNextTurnScreen`, `noAlienPanicMessages`,
    `oxcePlayBriefingMusicDuringEquipment`, `oxceNightVisionColor`, `oxceAutoNightVisionThreshold`,
    `oxceShowAccuracyOnCrosshair`, `oxceFOW`, `oxceFOWColor`, `oxceSmartCtrlEquip`, `battleRealisticDisplayRolls`,
    `battleRealisticDisplayOthersRolls`, `autosave` (whether the client takes a requested save), `traceAI`) and every
    `key*` binding; the client's HIDDEN battlescape keys (`oxceDisableAlienInventory`, `oxceDisableHitLog`,
    `oxceDisableInventoryTuCost` (the grid labels only, `Inventory.cpp:596`, `:1734`), `oxceShowBurningAsWounded`,
    `oxceDisableInfoOnThrowCursor`, `oxceSwapDontReselectActions` (which key is the deselect one),
    `oxceEnableUnitResponseSounds`, `oxceHiddenMovementBackgroundChangeFrequency`, `oxceToggleNightVisionType` and
    `oxceToggleBrightnessType` (where `Map` keeps the display toggles, with the battle's and the campaign's
    `toggleNightVision` and `toggleBrightness`), `oxceInventoryShowUnitSlot`, `oxceInventorySplitScrollButton`,
    `oxceInventoryDropItemOverPaperdoll`, `oxceInventoryUnloadFixedWeapons` (the unload button with no item selected
    unloads a fixed weapon in hand, `Inventory.cpp:1264`), `oxceMaxEquipmentLayoutTemplates` (the inventory template
    flows) and `oxceBattleTouchButtonsEnabled`); the campaign's (`disableAutoEquip`, `preprimeGrenades`, `includePrimeStateInSavedLayout` and
    `oxceWoundedDefendBaseIf`, campaign options the generation reads; `oxceAutomaticPromotions`, branch 7's debriefing;
    `oxceAutoSell`, the debriefing's sell screen, Phase 8's by [branch 7's plan](#branch-7--battle-outcome);
    `oxceCrashedOrLanded`, the new battle menu's); and the ones read only under a refused
    option (`battleRealisticImprovedAimed`, `battleRealisticImprovedLof`, `battleRealisticShotDispersion` and
    `battleRealisticCoverEfficiency` under `battleRealisticAccuracy`; `autoCombatEachCombat`, `autoCombatEachTurn`,
    `autoCombatControlPerUnit`, `autoCombatDefaultSoldier`, `autoCombatDefaultHWP`, `autoCombatDefaultRemain` and
    `autoCombatDefaultMindControl` under `autoCombat`: the defaults set a unit's and a new soldier's saved
    `allowAutoCombat`, `BattleUnit.cpp:517-532`, `Soldier.cpp:60`, which only the player's AI-controlled units read, so
    the port's on stays until Phase 8 brings `autoCombat`);
  - branch 8: the AI turn's timing on the largest map once `battle.combat-script-unsupported` lifts;
  - permanent port decisions, never lifted: `battle.cancel-walk-unsupported`, `battle.save-off-turn-unsupported` (ADR
    0042) and `battle.save-after-start-waves-unsupported` (ADR 0039). *(Phase 8 branch 3 S18b and S19 ported the
    cancelled walk after all, and S23 removed its refusal.)*

### Slices

| Slice | Scope | Tests beyond the corpus |
|---|---|---|
| S0 | This plan and the [battle turns and AI status](battle-turns-ai-status.md) record | none |
| S1 | Session queries and unit ownership (B1, B4; port structure, no reference function): `SessionHandle` hands its player the battle queries (overview, view, inventory, aim, movement, briefing) with the viewer fixed from its controller slots; `GeoscapeClient.Battle.cs` and the battle screens stop passing `BattleViewer`; `CampaignUiSession` built from the handle, so `Oxce.Engine` holds no `CampaignState`; `BattleUnitControllers` reads the battle's controller table by unit ID for every faction | a query answers for the attached player's faction only; a player with no slot gets the session's refusal; a hostile unit owned by a second slot is commanded by it and refused to the first; the geoscape and battle loop tests unchanged |
| S2 | Per-viewer events (B2): the sink stamps each event with the factions that see the units it names when it is raised; the session's per-viewer batches (unseen units' events dropped, an unseen shooter's ID removed from its shot), other players get events without the sender's command; a seen unit's health, spend and stop reasons and an unseen fire is withheld from the other side (a blast reaches every viewer and a shot shows only its seen voxels: see B2's decision and the status record's follow-up); the battle client's replay of the session's batches (an `ISessionClient` in `src/`) is S26's, with the AI turns' replay | two clients of different factions get different batches for one hidden shot; an unseen walker's steps reach neither the other faction's client nor its query; an audience test per event type of branches 4 and 5 |
| S3 | Host clock (B3, A4's `GeoscapeClient` part): clock requests as commands with a sender under the session's lock; the host loop (`Oxce.App`) pumps `SessionClock.Tick` once per frame; the dogfight timer (`_dogfightElapsed`) and the "time can run" decision move to the host; `GeoscapeClient` shows the host's fault instead of deciding what it means | two attached clients tick the clock once; another player's cover pauses the clock; the dogfight advances with no client; a request from a detached player refused; the existing geoscape tests unchanged |
| S4 | Contracts and layering (B5): battle and session commands, events, views and reasons (with `IUnitCommand` and `IUnitControllers`) move to a contracts namespace; a namespace-level architecture test (contracts depend on no implementation namespace, `Sessions` on no `Battles` implementation, `Oxce.Engine` on contracts and the session only, with the listed exemption for the geoscape screens' `Oxce.Gameplay.Campaigns` and `Campaigns.World`, which Phase 8 removes); the code map regenerated | the architecture test fails on a planted reference (mutation-checked) and on an Engine use of a battle implementation namespace; no other test changes but for `using` lines |
| S5 | One projection per rule family (A5, first part): items, armors and units projected once, as the catalog's handle families; `RuntimeBattleEquipment`'s string-keyed dictionaries removed and it stops taking `Phase3ContentCatalog`; the three families linked through their own registrations in `RuntimeRuleLinker` (ADR 0038); the compiled content cache follows | each family's fields equal the old projection on the corpus content; the cache restores the same content (`ContentStateDump`); a missing reference fails at link with the same error |
| S6 | Rule references on units and items (A5, second part): `BattleUnit` holds its unit rule and armor, `BattleItem` its item rule, resolved at generation, spawns, conversions and restore; the string lookups into `rules.Battle.Equipment` read the handle; IDs stay for saves and queries | no rule outcome, refusal or save output changes; an armor transformation updates the handle; a restored unit's rules equal the generated unit's |
| S7 | Battle script object model (C2, first part): the script host bindings that the const battle parsers reach, from `BattleUnit::ScriptRegister`, `BattleItem::ScriptRegister`, `Tile::ScriptRegister` and, as far as `visibilityUnit` reaches it, `SavedBattleGame::ScriptRegister` (no input of that parser is a `BattleGame`, so its const getters, with `GeoscapeGame`'s, `Time`'s and the countries', answer for a null local only; the values come with the parsers that hand those objects over, branch 8) (const getters: statistics, current values, wounds, armor per side, faction, position, hand items, rule references, tags), with the rule getters they lead to (`RuleArmor`, `RuleItem`, `Unit`, `RuleSoldier`) that the strategic bindings lack; coverage checked against the reference script API catalog (`ReferenceScriptApiCatalog`) | each bound getter against its value on a generated battle; a test lists the catalog's bindings reachable from `visibilityUnit` and finds none unbound |
| S8 | The visibility family end to end (C2, second part): `ModScript::VisibilityUnit` bound through `IBattleHooks.VisibilityUnit` at `TileEngine::visible` and `isTileInLOS` with the parser's inputs (observer and target units, target tile, the distances, smoke and fire densities, `visibility_mode`, the `BattleUnitVisibility` tag), the armor's script and the global event scripts in the reference's order; `battle.visibility-script-unsupported` retires, but only once the 20 declarations S7 left unbound (the tag getters and `RuleMod`'s sound and sprite offsets) are bound or refused at compile time, so that a script never fails after a command's first change; sight timings with a script in the performance baselines; the docs that name the refusal are updated (`phase-7-plan.md` branch 5 acceptance and the hand-off, `performance-baselines.md`, `refusal-inventory.md`), the Rosigma battles staying refused by `battle.new-turn-script-unsupported` | a synthetic mod's script hiding a unit past a distance and one in smoke; a corpus mod that binds it (private, skipping); no change with no script; a scripted battle saved and reloaded with equal spotting |
| S9 | The end of a side's turn: `BattlescapeGame::endTurn` (`closeUfoDoors`, the hot grenades on the ground and in inventories with `fuseTimeEvent`, `getExplodeInventory` and `GetBeforeShoot(BA_TRIGGER_TIMED_GRENADE, owner, item)` with `UpdateAttacker`, expiring items removed and a special weapon's fuse disabled, `checkForTerrainExplosions` before and after, `fuseEndTurnUpdate`, `checkForCasualties`, lighting and field of view), `SavedBattleGame::endTurn` (the turret reset, the side order and turn counter, the last selected unit, `_cheating`, `updateTurnsSince`, `turnsSinceSeen`, `AIModule::reset`, hiding non-player units, the danger flags cleared), `SavedBattleGame::prepareNewTurn` at the neutral-to-player change (`Tile::prepareNewTurn` with `applyEnvi`, `setEnviFire` and `setEnviSmoke` and the smoke averaging, which are the `environment` callback of branch 4's `SpreadFireAndSmoke`, then every unit's `calculateEnviDamage`; its danger flags), `BattlescapeGame::tallyUnits` with `isSurrendering` and `_cheating`'s use of it, and `endTurn`'s end check (`MUST_DESTROY`, the turn limit and `chronoTrigger`) recording the pending outcome; the live-unit check is S11's; driven through a state-level entry | a grenade at fuse 1 exploding with its carrier as the attacker and one on the ground with its previous owner; `explodeInventory` 1 and 2; an expiring item and a special weapon (none for the neutral side's end); a terrain explosion chain at the turn's end; the side order over a whole turn; the danger flags cleared; a unit in fire and in smoke hurt at the change; the tally with a surrendering and a psi-captured unit; a pending outcome for a destroyed objective and each chrono trigger |
| S10 | The start of a unit's turn: `BattleUnit::prepareNewTurn` (the per-turn flags, `incTurnsSinceStunned`, a mind-controlled unit's return, `fullProcess`), `updateUnitStats` with `prepareTimeUnits`, `prepareEnergy`, `prepareHealth` (fatal wounds, burning with `fireDamageRange`), `prepareMana`, `prepareStun`, `prepareMorale` with its recovery (through `moraleChange` and `isFearable`) and its panic roll (`berserkChance`, `wantsToSurrender`, bravery experience; moved here from S11 because nothing it needs is S11's, and no command ends a turn before S11), the armor's and `RuleSoldierBonus`'s recovery in coefficient form (`battle.turn-recovery-script-unsupported` narrows to scripts), `SavedBattleGame::endTurn`'s unit part (the hostile unit turned neutral, `updateUnitStats(false, true)` for the other side, `newTurnUpdateScripts`), `NextTurnState`'s environmental conditions (`applyEnvironmentalConditionToFaction`, `RuleEnviroEffects`, `getEnvironmentalConditionsEnabled`; a condition with a chance that names no item is refused at the turn end, `battle.environmental-condition-item-unknown`) | bleeding from two wounds; a panic and a berserk by chance, a fear-immune unit's morale; burning; stun recovery of a small and a big unconscious unit; armor regeneration, a soldier bonus's recovery and a negative one; a mind-controlled unit returning; the environment hitting the hostile side in its turn range and sparing the player at turn 1; a death from bleeding and its casualty check |
| S11 | Morale, panic and the `EndTurn` command (`canPanic` is S13's and S16's: S10 landed the panic roll that sets the Panicking or Berserk status this slice handles); `handlePanickingPlayer`, `handlePanickingUnit` (the flee draws, dropping the hands' weapons, the flee walk), `UnitPanicBState` (`abortTurn`, berserk turns and at most 10 shots, `extendedBerserkWithAimed`, stand, time units cleared, morale +15); a loaded battle's panics on opening at turn 2 or later; a human-controlled hostile side's panics at its slot's turn start (ADR 0042); `EndTurn` (`requestEndTurn`) in the runtime's registry running S9, S10 and the panics over every side up to the next human side, then `NextTurnState::close`'s live-unit end check (after S10's environment, and S12's reinforcements once they exist) recording the pending outcome, and the autosave request (every `autosaveFrequency` turns at the player side's start: an event in the command's result asks the host to save, as the campaign's report does, ADR 0036; turn 1's request is the client's, S26, ADR 0042); the interim `battle.ai-turn-unsupported` (every condition of the branch decisions) and `battle.reinforcements-unsupported`; `battle.walk-unit-busy-unsupported` retires | panic with a freeze, a flight (weapons dropped, with and without a path) and berserk shots; a fear-immune unit; a panic handled before the player's first command; `EndTurn` refused for a live AI unit, an unconscious one of an AI side, a unit that a death could convert, and a wave; completed with a second slot on the hostile side (its panics at its turn start); a last alien killed completing with the pending outcome and a last soldier killed by the environment ending it only after it; later commands and saving refused by branch 7's name; the autosave requested at turn 5; saved and reloaded equal at the next player turn |
| S12 | Reinforcements: `determineReinforcements` (waves, difficulty range, turn and objective triggers, the odds draw), `deployReinforcements`, `addReinforcement` (rank, items, the generator's unit code), `placeReinforcementNearFriend`, the wave's nodes and blocks, at the hostile turn's start and the player's turn 0; `ReachableRules` adds the wave units; the live-unit end check follows them; `battle.reinforcements-unsupported` retires at the briefing and in `EndTurn`, and the interim AI refusal covers a wave that brings AI units | a wave bringing live aliens after the last one died continuing the battle; a wave by turn, by odds, outside its difficulty, at turn 0; units placed on nodes, in blocks, near a friend; a wave with no room; a reloaded battle deploying the same wave as a never-saved one |
| S13 | Psi: `psiButtonAction`, the psi amp's menu lines, `primaryAction`'s psi branch (target, `isLOSRequired`, faction, `canPanic`, `canBeMindControlled`), `PsiAttackBState`, `ExplosionBState`'s psi form, `psiAttackCalculate`, `psiAttack` (panic, mind control by `convertToFaction` with the controller, morale, statistics, mana and psi experience), `getPsiAccuracy`, the `psiDefence`, `tryPsiAttackItem` and `tryPsiAttackUnit` hooks, `psiAttackMessage`; a psi amplifier as a firearm's ammunition (the gate's psi case and `ExplosionState.Init`'s exception go); `battle.psi-unsupported` retires in the rules | panic and mind control succeeding and failing; a controlled alien commanded by the player's slot until it returns; line of sight required and not; a unit that cannot panic or be controlled; psi skill 0 and natural psi; range; a firearm firing psi ammunition; experience |
| S14 | Item uses: the medikit (`ActionMenuState::handleAction`'s target choice by the `allowTarget*` fields, the auto types, `MedikitState`'s three actions as one command with the body part, `medikitUse` with the `healUnit` hook, `heal`, `painKillers`, `stimulant`, `medikitRemoveIfEmpty`, a revival it causes), the scanner (time units; `getMotionPoints` as a viewer-scoped query), the mind probe (`primaryAction`'s branch: target, line of sight, time units; the target's statistics as a viewer-scoped query); `battle.item-use-unsupported` retires in the rules | a wound healed; a stimulant waking a unit; painkillers and morale; a spent medikit removed; a 2x2 unit on the ground refused; each target rule; the scanner's and probe's answers reaching only the user's viewer; the probe's line of sight |
| S15 | Skills: `skillMenuCheck`, `SkillMenuState` (the soldier's `RuleSkill`s, the cost with `skillRules` in `BattleActionCost`, the psi and research requirements, the item used or the empty hand), `skillUse` with the `skillUseUnit` hook (a bound script refused as a combat script), the action a skill continues into (S13, S14, branch 5's attacks); `battle.skills-unsupported` retires in the rules | a skill listed and one hidden by research; its cost spent; a skill continuing into a psi attack; a scripted skill refused by branch 8's name |
| S16 | The AI turn driver: `BattleUnit::think` (`reloadAmmo`, then `medikit_think` once per turn for every AI unit, brutal included; `medikit_think` itself is S20's, so the call is a no-op until then), `BattlescapeGame::think`'s AI side and `handleAI` (next AI unit, the action counter, the rethink, `dontReselect`, `wantToEndTurn`, the panic before the think, the walk, the turn, the attacks through the chain with `StrikeMelee` and the shooting and throwing entries, `BA_WAIT`, the unit's field of view), the pick-up (`findItem`, `surveyItems`, `worthTaking`, `takeItemFromGround`, `takeItem`), `resetUnitHitStates`, `checkForReactivation`, the `ai` constants, `getReserveMode` with the hostile `checkReservedTU` (`battle.hostile-reserve-unsupported` retires), the turn-then-kneel; tests drive it with fixed decisions until S17 | a unit walking to a weapon and taking it; an attack by a unit off the player's side with its reactions; the hostile reserve; a spotted unit waking its side's brutal units; hit states cleared before a think; the constants at default and read |
| S17 | Classic AI, the decision: `AIModule::think`, `evaluateAIMode`, `countKnownTargets`, `getSpottingUnits`, `selectNearestTarget`, `selectClosestKnownEnemy`, `selectRandomTarget`, `selectPointNearTarget`, `validTarget`, `visibleToAnyFriend`; `isBrutal` routing civilians and `isNotBrutal` units here | the mode for each weight case under scripted draws; targets among known, visible and spotting units; a civilian and a non-brutal alien take this AI |
| S18 | Classic AI, the moves: `setupPatrol` (`getPatrolNode`, ranks, `freePatrolTarget`, `destroyBaseFacilities`), `setupAmbush`, `setupAttack`, `setupEscape`, `findFirePoint`, `getNodeOfBestEfficacy` | a patrol to a higher rank; an ambush out of sight; a fire point; an escape from spotters; a base module targeted |
| S19 | Classic AI, the attacks: `selectMeleeOrRanged`, `meleeAction`, `meleeAttack` (`StrikeMelee`'s target), `projectileAction`, `extendedFireModeChoice`, `scoreFiringMode`, `wayPointAction` with `BAM_MISSILE` (`Pathfinding`'s missile form), `sniperAction`, `selectSpottedUnitForSniper`, `grenadeAction` (the throw's danger zone), the use delays, `respectMaxRange` | each attack under scripted draws; a blaster bomb's waypoints; a sniper shot; a grenade with its danger zone; a use delay holding a weapon back |
| S20 | Classic AI, psi, healing and charging: `psiAction`, `medikit_think` (also called by `BattleUnit::think` for the brutal AI), `dont_think` (the Leeroy path of `think`, with `setupPatrol` from S18), `meleeActionLeeroy`, `selectNearestTargetLeeroy`, `selectPointNearTargetLeeroy`; the interim AI refusal narrows to brutal units | a classic psi attack; an alien healing itself; a Leeroy charge; `EndTurn` completing with civilians on the map |
| S21 | Brutal AI, reach and cover: `brutalThink`'s reach and turn-cost maps, `getReachableBy`, `tuCostToReachPosition` (ported in S16 part 2 for the pick-up; the other callers are this slice's), `getTurnCostTowards`, `getPositionsOnPathTo`, `getEnergyRecovery`, `getMaxTU`, `isAnyMovementPossible`, `getClosestSpawnTileId`, `isEnemy`, `isAlly`, `hasTileSight` (ported in S16 part 2 with its cache), `clearSight`, `quickLineOfFire`, `getSmokeFearMap`, `isPositionVisibleToEnemy`, `getCoverValue`, `highestCoverInRange`, `isAvoidMines` | each helper on synthetic maps: reach under time units and energy, cover behind a wall, a tile an enemy sees, smoke fear, mines avoided |
| S22 | Brutal AI, turn order and attacks in place: `brutalThink`'s waiting for team mates (the doorway rule), the turret case, the target-selection loop before phase 1 (`AIModule.cpp:3339-3486`: the known, visible and spotting targets and their counts), `brutalValidTarget`, `brutalSelectSpottedUnitForSniper`, `brutalExtendedFireModeChoice` with `brutalScoreFiringMode`'s no-sight form, `damagePotential`, `projectileMayHarmFriends`, `inRangeOfAnyFriend` | a unit waiting for a friend in a doorway; a turret case; targets chosen from known, visible and spotting units; a shot chosen by score; no shot that would hit a friend; a no-sight shot |
| S23 | Brutal AI weapons and phase 1: `maxExtenderRangeWith`, `brutalThink`'s phase 1 (attacking from the current tile; it calls the four functions below and S22's sniper selection), `brutalBlaster` with `BAM_MISSILE` and `requiredWayPointCount`, `brutalGrenadeAction`, `grenadeThrowAction`, `tryToPickUpGrenade`, `grenadeRiddingUrgency`, `brutalPsiAction`, `blindFire` | a turret attacking from its tile; a launch's waypoints around a wall; a grenade at a group away from friends; a grenade thrown off the unit's own tile; a psi attack chosen; blind fire at a remembered position |
| S24 | Brutal AI movement (`AIModule.cpp:3713-4592`, about 880 lines, and its helpers): the movement scoring of `brutalThink` (the advance, the peek, the retreat, the end of the unit's turn), `furthestToGoTowards`, `closestToGoTowards`, `isPathToPositionSave`, `closestPositionEnemyCouldReach`, `wantToRun`, `getPeakPosition`, `IsEnemyExposedEnough`, `scoreVisibleTiles` | an advance to cover in reach; a peek and a retreat; a tile an enemy could reach scored down; a unit that wants to run (never, with `strafe` off); the unit's turn ending |
| S25 | Brutal AI as the decider (as built: S16, S22 and S24 ported the items below earlier; `isArmed` and `getUnitPower` have no caller in the reference and are not ported; S25 itself is `Think`'s dispatch, the two retired refusals and the AI units of a human-played side): `getNewTileIDToLookForEnemy` (the search for a lost enemy), `improveItemization`, `getItemPickUpScore` (ported in S16 part 2), `getCorpseTiles`, `isArmed`, `getUnitPower`; `battle.ai-turn-unsupported` and `battle.human-side-ai-units-unsupported` retire (the AI-controlled units of a human-played side think after its panics) | a search for a lost enemy; an item taken by score; a corpse's tiles; `EndTurn` over a full turn of a generated battle with every alien thinking (each records its search) and the aliens spending time units |
| S26 | Battlescape client, the turn: the end turn button and key as `EndTurn`; the next-turn screen from the side-change events (turn, side, the environmental messages, the reinforcement alert); the battle client's replay (an `ISessionClient` in `src/`) of the AI turns from the session's batches, moved here from S2; panic and berserk notices; the zero time units button (`btnZeroTUsClick`, `clearTimeUnits` as a command) and the deselect key (`btnNextStopLClick`, "next and stop" by list order: the key's binding while `oxceSwapDontReselectActions` is off; `btnNextStopMClick` is the by-distance form, which `Shift`+`k` already sends); the pending outcome shown with branch 7's refusal; `battle.end-turn-unsupported`, `battle.zero-time-units-unsupported` and `battle.deselect-unsupported` retire (the autosave at turns past the first is the end turn command's, S11; turn 1's request is this client's) | scripted loop tests: a turn ended, a seen alien's walk replayed and an unseen one's not; the next-turn screen's lines; a panic notice; zero time units |
| S27 | Battlescape client, item uses, psi and skills: the psi button and the psi amp's lines with targeting, the medikit screen (`MedikitState`, `MedikitView`), the scanner screen (`ScannerState`, `ScannerView` from the query), the mind probe's panel, the skills button and `SkillMenuState` (with the skill's aim cursor in `QueryAim` and the targeting click of the priming, unpriming, turn, walk, kneel, rethink and close quarters skills, which retired `battle.skill-action-unsupported` in S27b); `battle.psi-unsupported`, `battle.item-use-unsupported` and `battle.skills-unsupported` leave the client | scripted loop tests: a mind control, a heal, a scan, a probe, a skill; a refused action showing its reason |
| S28 | Acceptance on branch 1's battles and the private active-battle saves (below); AI turn timings in the performance baselines | none beyond acceptance |
| — | Branch audit (`git diff main...HEAD`) | — |
| S29 | The AI turn off the frame loop (the first branch audit's B3; [ADR 0043](decisions/0043-host-commands-off-the-frame-loop.md)): `EndTurn` submitted through the session runs on a worker thread while the session is busy; `Pump` and `PumpWithoutHostLoop` skip the clock and dogfight and complete a finished run on the frame thread (broadcast, the sender's filtered result); every command, host command and battle query in flight is refused with `session.command-running` (the flag read with no lock, since the worker holds the campaign's transaction gate) and nothing on the frame thread reads the campaign; the viewers are snapshotted at the submit; the app's save and load refuse the run and its exit waits for it (`WaitForRun`); the geoscape client skips its battle poll, cover report and refresh while busy; the battle client keeps its last view with the hidden-movement message (`STR_HIDDEN_MOVEMENT`, `STR_THINKING`) and the run's progress for its viewer; a scheduler seam runs the command inline (the default: every existing test unchanged), manually (tests) or on a thread (the app). Reference: `Map::draw`'s hidden-movement branch and `Map::setPalette` (`Map.cpp`), `BattlescapeMessage`, and `BattlescapeGame::think` and `handleAI` (`BattlescapeGame.cpp`), which think one AI step per frame and so never freeze; no rule is ported. The files are listed in the decisions below. About 800 added source lines | under the manual scheduler: the session busy between submit and the run, every command (a player's, another player's, a host's, a clock request, an extension's host-routed one) and every battle query refused with no read of the battle (a counting host query), `Pump` running no clock step and completing the run once, the result and the broadcast equal to the inline run's; the progress (side, units done of the total) published during the run and filtered per viewer; a run completed by `Pump` and then taken once by `TryTake` (the result, or the escaped exception rethrown once, false before and after), and one whose sender detached recorded in `Faults`; the geoscape client keeping its battle context and sending no clock request while busy; with the worker held inside the command on a real thread (a blocking test target): an extension's host-routed command from it refused at once, and `Pump`, `TimeCanRun`, `Busy` and the battle queries on the frame thread returning without waiting (a timeout fails the test); a battle fault (`battle.faulted`) delivered as the run's result; on the thread scheduler: a generated battle's `EndTurn` equal to the inline run's (events, random state, save bytes) and an `AsyncLocal` switch seen on the worker; scripted loop tests: the battle client drawing its frozen view and the message, swallowing input, refreshing nothing until the run ends, then replaying as before with the autosave request of `own: true`; the app's save and load refused into the geoscape's status, the close waiting for the run before its exit save, and no exit save after an escaped exception |

Acceptance: this covers each acceptance battle of branch 1 that starts. The three Rosigma battles stay refused at the
briefing by branch 8's `battle.new-turn-script-unsupported`. The player ends turns until the battle's outcome is
pending, or for ten turns. On each turn:
- the AI's units patrol, attack, throw and use psi where the rules and their items say;
- units bleed, recover, panic and burn as the rules say;
- reinforcements arrive where the deployment has them;
- the battle validates, saves and reloads at the player's turn, and continues like a never-saved battle.

As built (S28): the acceptance counts what the turns did and asserts that the AI's units acted over several turns; the
bullets for bleeding, recovery, panic, burning and reinforcements are asserted by the synthetic tests named in the
[S28 section](battle-turns-ai-status.md#s28--acceptance-and-the-ai-timings), since no corpus battle throws a grenade, burns
a unit, wakes a stunned one or meets a wave. The reload is checked at every one of the player's turns in a Release run, and
at the first and the fourth in a Debug run (a reload plays its turn a second time, and a Debug AI turn takes seconds to
minutes); each reloaded battle is compared with the live one for the turn that follows, event by event (as data), unit by
unit, item by item and tile by tile for fire and smoke.

Each viewer receives only its own faction's events and sees only its own spotted units. A battle with the hostile side
under a second player slot hands the turn to that slot. Each private active-battle save loads and ends a turn, or the
command is refused for a named reason of a later branch. AI turn costs on the acceptance maps are recorded in the
performance baselines.

S29's decisions (the mechanism and its reasons are [ADR 0043](decisions/0043-host-commands-off-the-frame-loop.md)):
- **What runs off the frame.** Only a command marked `IBackgroundCommand` (a contracts marker; `EndTurn` alone) and only
  through `SessionHandle.Submit`, which returns a `SessionRun`; `Execute` stays synchronous for every command, so the
  acceptance, the tests and a client with no worker keep today's path. The session's scheduler (`ISessionCommandScheduler`:
  inline by default, manual in tests, a dedicated background thread in `Oxce.App`) starts the run; the thread captures the
  execution context, so `AsyncLocal` test switches flow, and its stack is no smaller than the frame thread's. ADR 0038's
  model is unchanged: the run is still one command with one result, and `BattleTurnPlan` and `StartTurn` replay it as now.
  *(Phase 8 branch 3 S23 removed both; `BattlescapeState` shows the run's events.)*
- **Two locks, one rule.** The worker holds the campaign's `_transactionGate` (`CampaignState.Execute`) and the extension
  session's lock for the whole run, and every campaign read (`QueryOverview`, `CaptureForSave`, the capability queries,
  the battle host queries with `QueryControllers`) takes `_transactionGate`. So while the session is busy **nothing on
  the frame thread reads the campaign**, and the busy flag is a volatile field read without any lock
  (`CampaignSession.Busy`, `SessionHandle.Busy`, `IBattlePlayerQueries.Busy`). `Execute` and `ExecuteAsHost` test it before
  taking `_gate` and again under it, so a command from the worker (an extension's host-routed command from a dispatch
  callback, which today nests inside the command) is refused at once with `session.command-running` and never waits on
  `_gate`; every `_gate` member that reads the campaign (`TimeCanRun`, `WorldReady`, `Pump`'s dogfight and clock checks,
  `BattleQueriesOf`, `GetQuery`) tests the flag first and reads nothing while busy, so the frame thread never holds `_gate`
  while it waits on `_transactionGate`. `SessionHandle.QueryOverview`, `QueryStores` and `GetQuery` throw
  `InvalidOperationException` while busy (a client checks `Busy` first). `UseCampaign`, `UseQueries` and `Controllers`
  throw too (host misuse); attach and detach stay allowed (no campaign read).
- **The viewers are snapshotted.** `Submit` records, under `_gate` and before the worker starts, every attached player's
  viewer (`BattleUnitControllers.ViewerOf`). While busy, `BattlePlayerQueries.Viewer` answers the snapshot (null for a
  player who attached later), `Refusal` answers `session.command-running`, and every query answers null without calling
  the host; the per-viewer filter at completion reads the controllers again, after the worker is done.
- **Clients tell busy from "no battle".** `GeoscapeClient.Tick` skips `PollBattle`, `ReportCover` and its `Refresh` while
  the handle is busy (the battle context, its autosave and feed hooks stay; no clock request is sent, so none is
  refused per frame) and still ticks its screens; `BattleViewModel.Refresh` returns false and keeps its overview,
  selection and aim while busy, so the battle screen, the inventory and the item screens keep their last view.
- **The result reaches the sender once.** A `SessionRun` is pending, then finished (the worker stored the raw result or the
  escaped exception), then completed, then taken. Completion runs on the frame thread under `_gate`, by `Pump` (the host
  loop, before `client.Tick`) or by `TryTake` (no host loop): the per-viewer filter, the broadcast to the clients attached
  then (`OnEvents` stays on the frame thread) and the sender's filtered result kept on the run; completion is the memory
  fence between the threads. `TryTake` returns the kept result, or rethrows the kept exception, exactly once, and false
  before and after. The model owns it: `BattleViewModel.BeginEndTurn` (today's refresh, `CancelAim` and the send, by
  `Submit`) and `TryFinishEndTurn` (`TryTake`, then the rest of today's `EndTurn`: `LastEvents`, the gate reset, the
  refreshes, `_selected`); `BattlescapeClient.Ended` calls both, so the inline scheduler finishes in the same input as
  today, and its `Tick` calls `TryFinishEndTurn` while the run is open and then `StartTurn(LastEvents, own: true)` (the
  autosave request) as now. The feed ignores the sender's own batch, so nothing replays twice.
- **Faults.** The battle's own failures already end as a `battle.faulted` refusal inside `BattleRuntime.Guard`, which is the
  run's result. An exception that escapes the command target is captured on the worker (`ExceptionDispatchInfo`) and
  rethrown by `TryTake` to the sender on the frame thread, as the synchronous `Execute` throws it today; `Pump` never
  throws it; the session is idle again after completion, and an exception whose sender has detached is recorded in
  `Faults`.
- **Save, load and exit.** The app's `Save` and `Load` go through `HostSaveGuard` (`Oxce.Gameplay.Sessions`, so the tests
  reach it; `CampaignSdlCommand` only calls it), which tests `CampaignSession.Busy` first and throws
  `InvalidOperationException` with `session.command-running`, which the geoscape's `Guard` shows as its status (F5, F9,
  `SaveRequested`); the turn autosaves come from the completed result and are not affected. Closing the window ends the
  frame loop at once; the app's `HostSaveGuard.Close` then calls `CampaignSession.WaitForRun()` (blocks until the worker is done, completes the run
  and returns the escaped exception, if any, instead of throwing) before its exit save and before
  `extensionSession.Dispose()` (whose lock the worker held). With no exception the exit save is the battle at X-COM's
  turn, as without S29; with one, the exit prints it and writes no save, since the state is what the escaped exception
  left.
- **Input and drawing.** The battle client swallows input while its run is open and draws its last frame with the
  reference's hidden-movement message (`Map::draw` shows `STR_HIDDEN_MOVEMENT` and `STR_THINKING` over the
  `hiddenMovementBackground` whenever the selected unit is not visible during another side's turn), redrawing only when
  the progress changes.
- **Progress.** `BattleState` publishes an immutable `BattleAiProgress` (the side on turn, the side's units the AI thinks for
  and how many of them are done, `DontReselect` set; a reactivation can lower it) with a volatile write at each
  `HandleAi` selection. The campaign hands the session, at `UseCampaign` (not busy), an `IBattleAiProgressQuery` whose one
  read takes no lock (the documented exception to "capability queries take the transaction gate"); it is the only battle
  value read while the run is open. `IBattlePlayerQueries.QueryRunProgress()` filters it with the snapshotted viewer (ADR
  0037 rule 4): the side on turn always, and the counts only for a side the viewer's faction plays (a hostile side a
  second player holds, or that side's AI units), since the number of aliens left is hidden information the reference
  never shows; for the aliens' turn in single-player the message shows the side and no count. (The reference's own bar, a
  percentage of the time units used, came with Phase 8 branch 3 S22: ADR 0043.)
- **Queries with no session.** `BattlePlayerQueries.ForViewer` (`CampaignLogisticsClient`'s fallback with no handle) is never
  busy (`Busy` false, no snapshot): such queries only ever sit beside the inline scheduler, which is the default.
- **Files.** `Oxce.Gameplay`: `CampaignSession` and `SessionHandle`, `SessionRun`, `ISessionCommandScheduler` and its inline
  and thread forms, `BattlePlayerQueries`, `SessionContracts` (`IBackgroundCommand`, `SessionReasons.CommandRunning`; a
  transient session refusal; the regenerated refusal inventory lists it with the other session codes, and the matrices
  do not), `IBattlePlayerQueries` (`Busy`, `QueryRunProgress`), the progress contract and query, `BattleState` and
  `BattleAiTurn` (publishing it), `EndTurn` (the marker), `HostSaveGuard` (the app's save, load and exit). `Oxce.Engine`: `BattleViewModel`, `BattlescapeClient`,
  `GeoscapeClient` and `GeoscapeClient.Battle`. `Oxce.App`: `CampaignSdlCommand` (the thread scheduler; `Save`, `Load` and the
  exit call `HostSaveGuard`). Tests: a manual scheduler helper in `tests/Shared`.
- **Docs.** `performance-targets.md`'s AI rows say the window stays responsive (S29) and the wait itself is unchanged; the
  code map is regenerated for the new types.

## Branch 7 — Battle outcome

Planned 2026-12-03 from `main` at `ad77f1e3` (branch 6 merged, PR #83). Status record:
[battle outcome status](battle-outcome-status.md). What branch 6 hands on is item 2 of
[its "Next"](battle-turns-ai-status.md#next) and its "Out of scope" ([above](#branch-6--battle-turns-and-ai)).

Reference (`../oxce-bai/src`): `Battlescape/BattlescapeState.cpp` (`finishBattle`, `btnAbortClick`),
`Battlescape/AbortMissionState.cpp`, `Battlescape/BriefingState.cpp` (`btnOkClick`'s no-live-aliens branch),
`Battlescape/AliensCrashState.cpp`, `Battlescape/NextTurnState.cpp` (`close` after the first turn),
`Battlescape/BattlescapeGame.cpp` (`tallyUnits`' entrance, field and VIP counts, `tallySummonedVIPs`,
`removeSummonedPlayerUnits`), `Savegame/SavedBattleGame.cpp` (`setAborted`, `addSavedVIP`, `addLostVIP`, `correctVIPStats`,
the conditional and guaranteed recovered items), `Battlescape/BattlescapeGenerator.cpp` (`nextStage`, with the `setDepth` and
`setMusic` next-stage forms), `Battlescape/DebriefingState.cpp` (every rule part: `prepareDebriefing`, `init` from the
totals on, `btnOkClick`'s rule part, `addStat`, `recoverItems`, `recoverAlien`, `recoverCivilian`, `reequipCraft`,
`addItemsToBaseStores`), `Battlescape/PromotionsState.cpp`, `Battlescape/CannotReequipState.cpp`,
`Basescape/ManageAlienContainmentState.cpp` (`dealWithSelectedAliens`), `Menu/CutsceneState.cpp` (`init`: an ending replaces the
stack), `Savegame/BattleUnit.cpp` (`postMissionProcedures`, `improveStat`, `updateGeoscapeStats`, `hasGainedAnyExperience`,
`isInExitArea`, `instaKill`, `instaFalling`), `Savegame/SavedGame.cpp` (`handlePromotions`, `inspectSoldiers`, `killSoldier`,
`removeAllSoldiersFromXcomCraft`, `stopHuntingXcomCraft`, `stopHuntingXcomCrafts`, `deleteRetaliationMission`, `findAlienMission`;
`handleResearchUnlockedByMissions`, `canSpawnInstantEvent` and the custom counters are Phase 6's), `Savegame/SoldierDiary.cpp`
(`updateDiary`, `awardBestOfRank`, `awardBestOverall`, `awardPostMortemKill`, `getScoreTotal`; `manageCommendations` is Phase 6's),
`Savegame/Soldier.cpp` (`calcStatString`, `getWoundRecovery`, `promoteRank`, `isWounded`, `setCraftAndMoveEquipment`),
`Savegame/MissionStatistics.h`, `Savegame/BattleUnitStatistics.h`, `Savegame/Craft.cpp` (`returnToBase`, `setMissionComplete`),
`Savegame/Base.cpp` (`damageFacility`, `destroyDisconnectedFacilities`, `cleanupDefenses`, `getAvailableContainment`,
`getUsedContainment`, `storesOverfull`), `Savegame/AlienMission.cpp` (`ufoShotDown`, `ufoLifting`, `start`),
`Mod/AlienDeployment.cpp`, `Mod/RuleItem.cpp`, `Mod/Unit.cpp`, `Mod/Armor.cpp`, `Mod/RuleCraft.cpp`, `Mod/Mod.cpp` (the
debriefing's constants below), `Mod/RuleVideo.cpp`, `Mod/ModScript.h` (`returnFromMissionUnit`), `Engine/Options.cpp` (the
defaults below).

### Branch decisions

- **The end is recorded, then finished by one command.** Branch 6 records the outcome (`PendingOutcome`, `BattleOutcomePending`)
  where the reference calls `finishBattle`. The reference finishes once the turn's animations are over, and the port's client
  replays the turn after the command, so the outcome stays recorded between commands and `FinishBattle` consumes it: the
  client sends it when its replay of the ending command is done; headless tests, the acceptance and the app's exit
  (`HostSaveGuard.Close`) send it at once. It decides nothing, so any attached player with a battle slot may send it and the
  first wins; with no outcome it is refused (`battle.no-outcome`). While the outcome is pending every other battle command and
  saving is refused with `battle.outcome-pending`: a permanent port decision, since the reference never acts or saves in that
  state (ADR 0044). It replaces branch 6's `battle.outcome-unsupported` when S7 registers `FinishBattle`. When the app's
  exit finds `FinishBattle` refused (`battle.generation-failed`; before S8b the interim `battle.next-stage-unsupported`), the outcome
  stays pending and its save is refused, so `HostSaveGuard.Close` writes no save, reports the refusal and leaves the last save
  on disk, as it already does for any refused save. An exit with a containment decision pending (below) does the same, and so does one whose debriefing opens an event window (saves are refused while it is open).
- **Every end records an outcome; the aliens' crash skips `finishBattle`.** Four places record one:
  - `endTurn`'s check (a destroyed `MUST_DESTROY` objective, the turn limit) and `NextTurnState::close` (branch 6);
  - `AbortMission` (S2: `AbortMissionState::btnOkClick`, `setAborted`, `finishBattle(true, inExit)`);
  - the first turn's `NextTurnState::close` with no live soldiers (`battle.no-live-soldiers` retires);
  - the briefing whose aliens all died in the crash. `BriefingState::btnOkClick` deletes the battlescape and pushes
    `AliensCrashState` (`BriefingState.cpp:294-301`), whose OK pushes `DebriefingState` directly (`AliensCrashState.cpp:80-84`),
    so `finishBattle` never runs: no item drop, no `tallySummonedVIPs` or `removeSummonedPlayerUnits`, no next stage, no
    cutscene and no ending. The port records this outcome as a crash (not aborted, no exit count) in the briefing, and
    `FinishBattle` runs only the debriefing for it (steps 2-4 below); `battle.no-live-aliens` retires.
- **Abort is a command.** `AbortMission(UnitId)` names an X-COM unit the sender owns (a live one until Phase 8 branch 3 S24), as `EndTurn` does. It is refused on
  another side's turn, before the first turn and with an outcome pending (input validation). The numbers `AbortMissionState`
  shows are a viewer-scoped query, `QueryAbort` (`AbortMissionState.cpp:70-152`):
  - the units in the entrance, in the exit and outside, each with its VIPs (`tallyUnits`);
  - the entrance line's label: "in craft" unless the last used map script (the deployment's when none was recorded) exists
    and has no `addCraft` command, then "in entrance";
  - whether the exit line shows: the deployment has a `nextStage` or escape type `EXIT` or `EITHER`, and the map has an
    `END_POINT` floor; it shows anyway when units are in the exit (the reference's FIXME override);
  - a base defense shows none of the three lines.

  The craft deployment preview's abort stays branch 3's `battle.preview-unsupported`.
- **`FinishBattle` runs `finishBattle` and the debriefing whole, in the reference's order.**
  1. `finishBattle` (not for the aliens' crash): neutral and summoned units drop the X-COM items and the units they carry,
     `tallySummonedVIPs`, `removeSummonedPlayerUnits`, then the next stage (S8a, S8b) or the cutscene and the debriefing.
  2. `prepareDebriefing` (S3, S4, S5a, S5b).
  3. `init`'s rule part from the totals on (S6): the activity score, the rating, the mission statistics, the awards, the
     diaries, the commendations, the promotions, and the battle deleted (`setBattleGame(0)`).
  4. `btnOkClick`'s rule part (S7).

  The draws come from the campaign's stream in `prepareDebriefing`'s order (`DebriefingState.cpp`):
  1. a landed UFO's retaliation (`:1361-1432`): the trigger odds, the region odds (drawn even with no craft, before
     `|| !craft`), the race's `retaliationMissionWeights` choice and the new mission's `start`;
  2. the units loop (`:1564-1782`): each survivor's `postMissionProcedures`, which draws the wound recovery
     (`BattleUnit.cpp:4431`) before the stat growth; the weighted recovery transformations of `addItemsToBaseStores`
     (`:2407`); and a civilian recovered as a soldier (`recoverCivilian`'s `genSoldier` and `genName`, `:2691-2700`);
  3. the recovery sweep's transformations, then the statistical bullet and medikit conservation (`:2097-2120`);
  4. the success or failure event's choice (`chooseSuccessEvent`, `chooseFailureEvent`, `:2248`, `:2264`).

  Each slice's tests pin the stream's position after its draws. The command validates totally before its first change and
  nothing in it refuses after one (ADR 0038).
- **Names the reference looks up with an error fail at link; the others are optional.** The cutscenes
  (`getVideo(cutscene, true)`, `BattlescapeState.cpp:3674` and `CutsceneState.cpp:55`) and the next stage
  (`getDeployment(missionType, true)`, `BattlescapeGenerator.cpp:538`) throw on an unknown name, so S1 fails them at link
  with the reference's error. The reference throws only when a battle ends that way, so ADR 0044 records the earlier check;
  if the corpus has such a name, S1 records it and refuses that end instead. The unlocked research, the bounty item and
  the success and failure events are looked up without an error (`DebriefingState.cpp:2219-2264`, `Mod.h:730`, `:1048`,
  `:1134`): an unknown name is null, and the debriefing skips it (`handleResearchUnlockedByMissions` returns on null,
  `if (bountyItem)`), as `addItemsToBaseStores` by name logs and skips (`:2443-2451`). S1 links them as optional references
  (deferred at validation, none when unknown), as Phase 6 links `unlockedResearchOnDespawn`. One throw gets a deterministic
  answer in ADR 0044 instead: a hostile unit with no live alien item that is not recoverable as a civilian throws in
  `recoverAlien` (`:2770-2790`); the port recovers nothing for it.
- **A landed UFO's `ufoShotDown` changes nothing.** The debriefing calls `mission->ufoShotDown(*ufo)` on a landed UFO before
  the retaliation odds (`DebriefingState.cpp:1367`). `AlienMission::ufoShotDown` asserts on `LANDED` and only delays the next
  wave for a crashed or destroyed UFO (`AlienMission.cpp:1028-1046`). A debug build stops there; the port follows a release
  build, with no draw and no change to the mission's spawn countdown. Phase 6's `UfoShotDown`
  (`CampaignWorldInterceptionOutcomes.cs:311-321`, the crashed path, which draws and delays) is not called. S3 records it in
  ADR 0044.
- **A facility whose block the saved module map lacks is not demolished.** `prepareDebriefing` reads
  `getModuleMap()[fac->getX()][fac->getY()].second == 0` for each facility of a base defense without a check
  (`DebriefingState.cpp:1209-1223`), which indexes past the grid of a restored save that lacks the block (undefined
  behaviour). ADR 0039 asked branch 7 to refuse it. The port answers it instead, so `FinishBattle` has no refusal for it: a
  missing block counts as not demolished. This matches the load's fallback, whose uncounted blocks (-1, -1) lose no facility
  (ADR 0039), and a module destroyed in a missing block, which is never counted (ADR 0041). S3 records it in ADR 0044 and
  points ADR 0039's line there. ADR 0044 also records that branch 6's AI already reads a missing block as no module left
  (`BattleAiMoves.cs:466-468`) instead of refusing it.
- **The debriefing is built as a state-level entry, then registered.** S3, S4, S5a, S5b and S6 port it in parts that tests
  drive through one entry (`BattleDebriefing`), as branch 6 drove S9 and S10. S7 registers `FinishBattle` over it. Until
  then the outcome keeps branch 6's refusal, so no command runs half a debriefing. The parts follow `prepareDebriefing`'s
  order, because each reads values the earlier ones set:
  - S3 (up to the units loop, `:1002-1563`) owns `aborted`, `success` up to the escape type's test, `playersSurvived`
    with the all-unconscious `instaKill`, the units in the entry and exit areas, and an aborted base defense's
    `_destroyBase`;
  - S4 ports the recovery routines, which S5a's loop and S5b's sweep call;
  - S5a (the units loop, `:1564-1782`) lowers `playersSurvived` for the missing;
  - S5b (`:1783-2283`) sets `success` false for a lost craft or too few VIPs and `_destroyBase` for a lost base, then
    runs what reads them (the sweep, the base defense's retaliation mission, the lost base's removal, the ignored UFO).
- **An ending skips the debriefing.** When `finishBattle`'s cutscene (abort, lose or win, by the outcome) is a video with
  `winGame` or `loseGame`, the reference sets the ending, and `CutsceneState::init` then replaces the whole stack with
  `StatisticsState`, so `DebriefingState` never initialises and no debriefing runs. The port records the ending through Phase 6's
  `EndByVideo` (D4, `CampaignEnded` with the video), requests the ironman save as an event, and drops the battle: the reference's
  ironman save still holds it, but an ended campaign takes no command (ADR 0044). Any other cutscene is presentation: the report
  names it and Phase 8 plays it. The final mission's victory is its last stage's `wingame` (S8b). The aliens' crash plays no
  cutscene (above).
- **The report is an event; the screens are the client's.** `FinishBattle` returns `MissionDebriefed` with an immutable
  report:
  - the title and the stat rows (name, quantity, score) in the reference's order, the recovery rows, the total and rating;
  - each soldier's stat changes, the promotions and the items a craft could not get back (`CannotReequipState`);
  - the containment state per prison type (aliens lost for want of any containment, or a base overfull) and the overfull
    stores;
  - whether the base was lost, whether an event window opened, and the commended soldiers (for Phase 8's screens);
  - the autosave request (`autosave` on, or an ironman game). `btnOkClick` pushes `SaveGameState` first
    (`DebriefingState.cpp:886-893`), under every window it opens, so the save runs after all of them have closed, the
    containment and storage screens included. The client takes the save only then (S10b), and a pending containment decision
    (below) refuses it until answered.

  The battle is over, so nothing in it is hidden: every attached player receives the report and keeps it until its screen
  closes (client state, ADR 0037). Saving is allowed again once `FinishBattle` has completed and no containment decision is
  pending.
- **`btnOkClick`'s rules run in `FinishBattle`.** The reference applies them when the screen closes
  (`DebriefingState.cpp:877-975`): the success or failure event opens if `canSpawnInstantEvent` allows it; and unless the base
  was lost (`!_destroyBase`), the wounded soldiers leave their craft with their equipment and the containment states are
  refreshed. Between the two, only the debriefing's sell and transfer screens act, and they touch the recovered items only
  (Phase 8, below), so the result is the same.
- **The windows after the debriefing, in the reference's display order.** `btnOkClick` pushes, in order: the save, the event,
  the late commendations, the commendations, then, unless the base was lost, the promotions, the missing items
  (`CannotReequipState`), per prison type in ascending order the containment screen followed by its error message (or only
  the no-containment message), and with `storageLimitsEnforced` and overfull stores the sell screen followed by its error. The
  player sees the stack from the top, so the client shows them in reverse:
  1. the storage error, then the stores (with `storageLimitsEnforced` only);
  2. for each prison type from the highest, its containment error then its screen, or the no-containment message;
  3. the missing items;
  4. the promotions;
  5. the commendations, then the late commendations (Phase 8's screens; the report names the soldiers);
  6. the event;
  7. the autosave.

  Items 1 to 4 need `!_destroyBase`.
- **An overfull containment is a pending decision; the stores keep Phase 6's handling.** In the reference the containment
  screen opened from the debriefing hides OK and Cancel while the prison type is overcrowded
  (`ManageAlienContainmentState.cpp:288-304`, `:617-622`), so it cannot close until the aliens fit, and its autosave waits
  below it. With the default `storageLimitsEnforced` off, nothing checks containment again later (the geoscape's hourly
  check runs only with it on, and only once after a load, `GeoscapeState.cpp:2359-2397`), so a client that skipped the
  screen would leave live aliens in a base with no containment for them. The port therefore holds it as campaign state
  (ADR 0037's rule for decisions):
  - after `btnOkClick`'s refresh, each prison type still in state 2 (live aliens at a base with no containment of their
    type while another base has some, or over capacity with `storageLimitsEnforced`) becomes a pending containment decision
    with an ID;
  - while one is pending, time advances and saves are refused with `containment.pending`;
  - it is answered by S10a's commands: `ManageContainment` (`dealWithSelectedAliens`: kill or sell; refused while the result
    would still not fit, as the hidden OK), `CleanupPrisons` (`Base::cleanupPrisons`: the prison type's interrogations
    cancelled and its incoming prisoners delivered; refused when the screen would not show the button) and Phase 6's
    transfer commands (the screen's Transfer button); after each, a decision whose prison type now fits closes;
  - it is never saved, since saving is refused while it is pending (ADR 0044);
  - `GlobalAlienContainmentState` is Phase 8's.

  The stores hold nothing: the debriefing's stores window exists only with `storageLimitsEnforced`, and then the geoscape's
  hourly check raises it again (`GeoscapeState.cpp:2359-2366`), which Phase 6 does not port: only the OK of an event's window
  leads to full stores there. The hourly check is owned by [Phase 8 branch 7](phase-8-plan.md#hand-off-from-phase-7-and-the-audit).
- **What the campaign gains** (the [first acceptance scenario](phase-6-status.md#first-phase-7-acceptance-scenario)'s list):
  - a mission statistics entry (S6 types it fully and writes it; until now the save carried the imported entries unchanged);
  - the soldiers' diaries, commendations, promotions, stat growth, wounds, and the dead and missing in the memorial;
  - the research the mission unlocks, the bounty, the custom counters, and the success or failure event;
  - X-COM's activity in the region and the country, which is the month's score;
  - the craft's return, the recovered items and aliens in the base, the UFO, mission site or alien base removed or left, and
    the retaliation.

  Phase 6 code is reused where it exists: `KillSoldierInBattle`, `SoldierCommendations.Manage`, the facility damage of
  `DamageBaseFacilities`, `CraftServicing.ReuseItem`, `RunEventPayload`, the custom counters, the dogfight's retaliation odds
  and mission choice (not its `UfoShotDown`: a landed UFO's does nothing, above), `deleteRetaliationMission`,
  `clearLinksForAlienBase`, `ufoLifting` and the craft's return to base.
- **Multi-stage missions (S8a, S8b).** `finishBattle` moves to the next stage when the deployment names one and units are in
  the exit (a won battle counts its live soldiers). `nextStage` (`BattlescapeGenerator.cpp:237-769`) keeps the battle
  aggregate and runs in two parts:
  - the battle's changes, which draw nothing (`:237-528`): units out, or left outside the exit after an abort, to timeout;
    the banned armors; the items sorted into carried, guaranteed and conditional recovery, or removed; the special weapons
    removed;
  - the new stage (`:530-769`): the custom deployment's and mission's next stages, the turn limit and chrono trigger, the
    terrain pick (the first draw, `:543`), `setDepth`, the enviro effects and the armor transformations (which also change the
    campaign's soldiers), the map script, `generateMap` and the objectives, then the X-COM units placed, the carried items
    on the craft tile, the race, the civilians and aliens deployed, `setAborted(false)`, `setMusic` and the light.

  The reference throws after the battle has changed: for a missing map script (`:606`, `:610`), no or not all X-COM units
  placed (`:676`, `:682`) and no alien placed (`:752`). The port runs `finishBattle`'s units part and the whole of
  `nextStage` on a copy of the battle (its snapshot, branch 2) with the stream's position kept, and applies the soldiers'
  armor changes only once it has completed. Any of those cases refuses `FinishBattle` with `battle.generation-failed`,
  nothing changed and the stream put back, as `StartBattle` does, so the draws keep the reference's order. The next stage's
  battle saves and loads like any battle (branch 2's fields hold the recovery lists, the units in timeout and the VIP
  counts).
- **One script hook.** `returnFromMissionUnit` (the armor's, in `postMissionProcedures`) gets its call site with a no-op default
  (audit C2). A battle whose rules bind it is refused at the briefing and at every end of turn and abort with
  `battle.return-from-mission-script-unsupported` (branch 8's), so the debriefing never meets an unbound script after a change.
- **Options at their defaults**, with a mod's `fixedUserOptions` loaded over them as in branch 6:
  - already in `CampaignOptions`: `aggressiveRetaliation` on, `psiStrengthEval` off, `retainCorpses` off, `canSellLiveAliens`
    off, `storageLimitsEnforced` off, `autosave` on;
  - added by S6: `fieldPromotions` off, `oxceAutomaticPromotions` on;
  - `allowPsionicCapture` is the battle's (branch 6), and `oxceAutoSell` belongs to the debriefing's sell screen (Phase 8).
- **Saved state.** The pending outcome and a pending containment decision are never saved (saving is refused while either
  is pending). After `FinishBattle` the campaign holds no battle, and what changed is in existing save fields, plus the
  mission statistics' full entries. Each slice's tests save and reload around the debriefing, and the reload must advance
  like a never-saved control (`AssertContinuesLike`).
- **The first acceptance scenario moves to branch 8 (plan change).** Rosigma's battles stay refused at the briefing by branch
  8's `battle.new-turn-script-unsupported`, and its active-battle saves by `battle.combat-script-unsupported` (branch 6 S28).
  Branch 7 cannot play `early/Early.sav` to an outcome, so S11 plays the same chain on a vanilla campaign and Rosigma up to its
  refusal. Branch 8 closes the scenario once its bindings lift those refusals (delivery table).
- **Out of scope.**
  - Phase 8: the debriefing's sell and transfer buttons (`SellState` and `TransferBaseState` for the recovered items, with
    `oxceAutoSell`'s preselection; refused in the client with `battle.debriefing-sell-unsupported` and
    `battle.debriefing-transfer-unsupported`), `CommendationState`, `CommendationLateState`, cutscene playback, `StatisticsState`,
    `GlobalAlienContainmentState`, and the debriefing's art and music.
  - The quick battle (`monthsPassed == -1`, the new battle menu) and the craft deployment preview (`isPreview`, branch 3's
    refusal).
  - `battleAutoEnd` (`ConfirmEndMissionState`, `areAllEnemiesNeutralized`): decided to stay `battle.fixed-option-unsupported` (Phase 8); overturned by branch 8 S19j, which ported it (ADR 0042, "`battleAutoEnd`").
  - Branch 8: the `returnFromMissionUnit` binding.
  - Phase 8: `oxceAlternateCraftEquipmentManagement`'s reserved craft equipment (`battle.debriefing-unsupported` for a soldier of the mission's base with a craft and a layout who is wounded or has lost health or mana, since `setCraftAndMoveEquipment` would move his equipment), and the cutscene and the Ufopaedia articles an event's OK opens after the debriefing (`event.follow-ups-unsupported`).

### Slices

Each slice is sized for one worker: about 800 added source lines, working and testable on its own.

| Slice | Scope | Tests beyond the corpus |
|---|---|---|
| S0 | This plan and the [battle outcome status](battle-outcome-status.md) record | none |
| S1 | Debriefing rule data: the runtime projection, linked and in the compiled cache, of what the debriefing reads and the strategic projections lack. `AlienDeployment`: `objectiveComplete` and `objectiveFailed` (`getObjectiveCompleteInfo`, `getObjectiveFailedInfo`), `abortPenalty`, `unlockedResearch` (`getUnlockedResearchOnSuccess`) and `unlockedResearchOnFailure` (both already deferred at validation), `missionBountyItem` and its count, `successEvents` and `failureEvents` (`chooseSuccessEvent`, `chooseFailureEvent`), the success, failure and all counters and their decrease forms, `winCutscene`, `loseCutscene`, `abortCutscene`, `keepCraftAfterFailedMission`, `allowObjectiveRecovery`, `ignoreLivingCivilians`, `nextStage`. `RuleItem`: `recoveryPoints`, `recoveryDividers`, `recoveryTransformations`, `recover`, `recoverCorpse`, `specialType`, `liveAlien`, `prisonType`, `isAmmoRechargeable`, the consumable medikit quantities. `Unit`: the live alien item, `civilianRecoveryType`, `value`. `Armor`: `corpseGeoscape`, `instantWoundRecovery`. `RuleCraft`: `keepCraftAfterFailedMission`, `score`. `Mod`: `alienFuel` (name and quantity), `missionRatings`, `giveScoreAlsoForResearchedArtifacts`, `statisticalBulletConservation`, `replenishManaAfterMission`, `replenishHealthAfterMission`, the mana training modes, `statStrings`, `psiRequirements`, `retaliationTriggerOdds`, `retaliationBaseRegionOdds`. The cutscenes and `nextStage` fail at link with the reference's error; the unlocked research, the bounty item and the events are optional references (the decision above). Creates ADR 0044 with the link check. Reference: the loaders and getters of `AlienDeployment.cpp`, `RuleItem.cpp`, `Unit.cpp`, `Armor.cpp`, `RuleCraft.cpp`, `Mod.cpp`; `Mod.h` (`getVideo`, `getDeployment`, `getItem`, `getResearch`, `getEvent` and their `error` defaults) | each projected field equals the typed rule on the corpus content; the cache restores the same content (`ContentStateDump`); an unknown win, lose or abort cutscene and an unknown next stage fail at link with the reference's error; an unknown bounty item, unlocked research or event links to none; the default and modded mission ratings |
| S2 | Abort and the other ends: `AbortMissionState` (`AbortMissionState.cpp:70-152`: the exit line with its override, the craft or entrance label, the counts), `tallyUnits`' `inEntrance`, `inField`, `vipInEntrance`, `vipInExit` and `vipInField`, `AbortMission(UnitId)` and `QueryAbort` (the decision above), `setAborted` and the pending outcome `(true, true, inExit)`; `BriefingState::btnOkClick`'s `AliensCrashState` branch (the outcome recorded in the briefing as a crash, which skips `finishBattle`; `battle.no-live-aliens` retires with the trial spawn's alien check); the first turn's `NextTurnState::close` (`battle.no-live-soldiers` retires); `finishBattle`'s units part as a state-level step (`BattlescapeState.cpp:3537-3581`: neutral and summoned units drop X-COM items and carried units by `itemDrop`, `tallySummonedVIPs`, `removeSummonedPlayerUnits` with the resummoned fake civilians); `battle.abort-unsupported` retires in the rules (the client's button is S9); later commands and saves still get `battle.outcome-unsupported`. Reference: `AbortMissionState.cpp`, `BattlescapeGame.cpp` (`tallyUnits`, `tallySummonedVIPs`, `removeSummonedPlayerUnits`), `BriefingState.cpp`, `AliensCrashState.cpp`, `NextTurnState.cpp` (`close`), `SavedBattleGame.cpp` (`setAborted`, `addSavedVIP`, `addLostVIP`) | an abort with units in the craft, the exit and outside, and its counts for each escape type; the entrance line labelled by the last map script's `addCraft`; the exit line hidden without an `END_POINT` floor and shown anyway with a unit in the exit; refused on the aliens' turn, for another player's unit, before the first turn and twice; a base defense's counts hidden; a briefing whose aliens all died ending pending as a crash; a borrowed weapon dropped by a civilian; a summoned VIP saved and lost by escape type; a summoned unit removed and resummoned as a fake civilian |
| S3 | The debriefing up to the units loop (`DebriefingState::prepareDebriefing`, `DebriefingState.cpp:1002-1563`) as the state-level entry `BattleDebriefing`. The stat rows (`DebriefingStat` in the reference's order, the recovery stats by special type, `addStat`, the abort penalty), the deployment (the mission type's, the custom mission's, the UFO's), `aborted` and `success`. The craft in the battlescape: region and country by position, marker name and id, the target kind, `returnToBase`, `setMissionComplete`, the followers; the other crafts bound for the UFO or site go home. The base defense: `cleanupDefenses`, the attacking UFO, an aborted defense (`_destroyBase`), `stopHuntingXcomCrafts`, the module map's demolished facilities through `damageFacility` and `destroyDisconnectedFacilities`, a block the saved map lacks counting as not demolished (ADR 0044; ADR 0039's line points there). The mission site removed (its UFO kept as `ignoredUfo`). The out-threshold units resolved (`instaFalling`, the inventory dropped, the corpse items); the survivor counts (unconscious, exit, entry, missing) and a squad all unconscious taken by the aliens (`instaKill`). The UFO: a landed UFO takes off in five seconds after an abort or with no survivor; otherwise a landed UFO gets `aggressiveRetaliation`'s retaliation (its `ufoShotDown` a no-op, ADR 0044; the odds, the beginner delay, the region choice, `findAlienMission`, the mission weights and the new mission's `start`) and its damage, and the UFO is removed (a crashed one only removed). The escape type's `success`; the lone survivor and iron man flags. The alien base: destroyed with `clearLinksForAlienBase` unless aborted or lost without its objective, kept for a next stage. The zombie transformations (`convertUnit`, `createTempUnit`). The strategic restriction "Crashed UFO battlescape transitions require tactical simulation" retires. Reference: `DebriefingState.cpp`, `Base.cpp` (`damageFacility`, `destroyDisconnectedFacilities`, `cleanupDefenses`), `AlienMission.cpp` (`ufoShotDown`, `start`), `SavedGame.cpp` (`stopHuntingXcomCrafts`, `findAlienMission`), `BattleUnit.cpp` (`instaKill`, `instaFalling`, `isInExitArea`), `SavedBattleGame.cpp` (`convertUnit`, `createTempUnit`) | each target won and lost (a landed and a crashed UFO, a mission site, an alien base, a base defense won, aborted and lost); a landed UFO taking off after an abort; a retaliation spawned by scripted draws and held back for a beginner, with the stream's position and the mission's spawn countdown unchanged by the landed UFO's `ufoShotDown`; demolished facilities and a disconnected part destroyed; a restored base defense whose module map lacks a facility's block keeping the facility; the region, country and marker of each; a squad all unconscious; the escape type's success for each escape type; a zombie converted; a crashed UFO no longer refusing the world's tick after its debriefing |
| S4 | Recovery routines, which S5a's loop and S5b's sweep call, tested on a battle through `BattleDebriefing`: `recoverItems` (`DebriefingState.cpp:2462-2653`: the alien fuel stat; corpses by their unit's status; stunned aliens to `recoverAlien`; artifacts by research and `giveScoreAlsoForResearchedArtifacts`; `setCorpseRecovered`; the medikit quantities, clips and rounds counted, built-in and loaded ammo; `reuseItem`; the fixed weapons' ammo of soldiers and HWPs). `recoverAlien` (`:2757-2854`): recovery transformations, `isRecoverableAsCivilian`, the containment states (none in any base, overfull), the live alien's score, surrendered or recovered, and the throw's case recovering nothing (ADR 0044). `recoverCivilian` (`:2660-2750`): as a soldier from its template or as staff, by `civilianRecoveryType`. `addItemsToBaseStores` (`:2384-2453`) with the weighted transformations. `reequipCraft` (`:2291-2375`) with its missing items. Reference: `DebriefingState.cpp`, `Base.cpp` (`getAvailableContainment`, `getUsedContainment`), `Mod.cpp` (`genSoldier`), `Soldier.cpp` (`genName`) | a weighted recovery transformation under scripted draws; a dead alien's corpse, a stunned alien recovered, one with no containment anywhere (its corpse), one overfull and one surrendered; a hostile unit with no live alien item recovered as a civilian, and one recovering nothing; a civilian recovered as a soldier and as staff; an artifact scored by research; a medikit's and a clip's rounds counted; a craft reequipped and its missing items |
| S5a | The units loop (`DebriefingState.cpp:1564-1782`): aliens killed by X-COM; a soldier killed (`updateGeoscapeStats`, the replaced armor to the stores, `killSoldier`); a tank lost (`increaseVehiclesLost`); a survivor (`postMissionProcedures` with `improveStat`: the wound recovery draw first, the stat growth, the rookie promotion, `instantWoundRecovery`, mana and health missing, training paused; the `returnFromMissionUnit` call site with its no-op default and `battle.return-from-mission-script-unsupported` at the briefing, every end of turn and every abort; the inventory recovered; no `calcStatString` (the stat string is not saved and is worked out when shown: ADR 0044); a tank back in the stores with its fixed ammo); the missing (`updateGeoscapeStats`, `killSoldier` as missing); captured hostile units (mind controlled, or surrendered with `FORCE_WIN_SURRENDER`) with their inventories dropped, to `recoverAlien`; civilians saved (`recoverCivilian`) and killed (`ignoreLivingCivilians`, resummoned fakes, cosmetic units). Reference: `DebriefingState.cpp`, `BattleUnit.cpp` (`postMissionProcedures`, `improveStat`, `updateGeoscapeStats`, `hasGainedAnyExperience`), `Soldier.cpp` (`calcStatString`, `getWoundRecovery`, `promoteRank`), `SavedGame.cpp` (`killSoldier`), `ModScript.h` (`returnFromMissionUnit`) | a soldier killed, in the memorial with its armor; one missing after an abort; stat growth by experience under scripted draws and the caps, the wound draw first; a wounded soldier's recovery days and `instantWoundRecovery`; a tank's return with its ammo; a mind-controlled and a surrendered alien captured; civilians saved and killed, and with `ignoreLivingCivilians`; a scripted `returnFromMissionUnit` refused at the briefing, an end of turn and an abort |
| S5b | After the units loop to the end of `prepareDebriefing` (`DebriefingState.cpp:1783-2283`): the lost craft (`keepCraftAfterFailedMission` of the craft and the deployment, `stopHuntingXcomCraft`, `removeAllSoldiersFromXcomCraft`, `increaseCraftLostMission`); a lost base's crafts; the VIPs (`correctVIPStats`, the civilian VIPs, the ratio, their rows); the objective rows and the title, with `_destroyBase` for a lost base; the recovery sweep (the tiles' special types with `allowObjectiveRecovery`, the conditional and guaranteed recovered items, the start-point tiles on an abort or a failure); the dividers (alien alloys' 10 and 150, `recoveryDividers` by deployment, target and `STR_OTHER`); rounds to clips and the medikit quantities with `statisticalBulletConservation`; the craft reequipped; the base defense's retaliation mission (`deleteRetaliationMission`, the multi-UFO flag), its crafts reequipped, or the lost base removed; the armor backups restored; on success or failure the unlocked research, the bounty (skipped when none), the counters and the event chosen; the ignored UFO's `ufoLifting` or destruction. Reference: `DebriefingState.cpp`, `SavedBattleGame.cpp` (`correctVIPStats`, `addSavedVIP`, `addLostVIP`, the recovered item lists), `SavedGame.cpp` (`stopHuntingXcomCraft`, `removeAllSoldiersFromXcomCraft`, `deleteRetaliationMission`, `findAlienMission`), `AlienMission.cpp` (`ufoLifting`) | a lost craft, and one kept by the craft's and by the deployment's rule; too few VIPs saved failing the mission; each title; alloys divided for a UFO and an alien base and by `recoveryDividers`; the abort's start-point items only; a clip's rounds summed into clips with and without the statistical draw; a medikit's three quantities; a base defense won keeping a multi-UFO retaliation, and lost removing the base; research unlocked and a bounty on success, an unknown bounty skipped; the event chosen by scripted draws; the ignored UFO lifting and destroyed |
| S6 | Statistics, diaries and promotions: `DebriefingState::init`'s rule part. The totals, the valiant crux, `addActivityXcom` for the region and the country, and the rating (`missionRatings` or the defaults). The new `MissionStatistics` entry (id, time, type, region, country, marker, UFO, alien race, success, score, rating, daylight by `getGlobalShade`, injury list, loot value). The best-of-rank and best-overall awards (`getScoreTotal` over the dead soldiers), post-mortem kills, the Nike and Mercy crosses, the martyr medal, stun counts, days wounded and the stat delta. `SoldierDiary::updateDiary`, then Phase 6's `manageCommendations` with the commended and dead-commended lists. `handlePromotions` and `inspectSoldiers` (`oxceAutomaticPromotions` and `fieldPromotions` join `CampaignOptions`, with `hasGainedAnyExperience`). The save adapter writes the new statistics entries and the diaries' new kills and missions (`MissionStatistics::save`, `SoldierDiary::save`) in the form the reference loads. Reference: `DebriefingState.cpp` (`init`), `SoldierDiary.cpp`, `SavedGame.cpp` (`handlePromotions`, `inspectSoldiers`), `MissionStatistics.h`, `BattleUnitStatistics.h` | a mission's statistics entry and its save round trip; a diary updated with kills, missions and counters; best of rank and overall among the dead; a martyr, a Nike and a Mercy cross; promotions by count and rank with field promotions off and on; the region's and country's activity; the rating at each threshold and with mod ratings; the written save read by the reference conformance reader |
| S7 | `FinishBattle`: the command, registered as decided above, running S2–S6 in the reference's order, and the debriefing alone for the aliens' crash. `finishBattle`'s cutscene choice: a `winGame` or `loseGame` video ends the campaign (`EndByVideo`, `CampaignEnded`, the ironman save request) with no debriefing; otherwise the battle is deleted and the campaign's battlescape flags cleared. `btnOkClick`'s rules (`DebriefingState.cpp:877-975`): `canSpawnInstantEvent` and the event window through `RunEventPayload`; unless the base was lost, the wounded leave their craft (`setCraftAndMoveEquipment`) and the containment states are refreshed into the report; the autosave request. `MissionDebriefed` and its report in the contracts. `battle.outcome-unsupported` retires and the hold becomes `battle.outcome-pending` for commands and saves (ADR 0044). A battle with a next stage and units in its exit is refused before any change with the interim `battle.next-stage-unsupported` until S8b. The app's exit sends `FinishBattle` before its save, and writes none and reports the refusal when it is refused. The geoscape runs again after the debriefing. Reference: `BattlescapeState.cpp` (`finishBattle`), `DebriefingState.cpp` (`btnOkClick`), `CutsceneState.cpp` (`init`), `RuleVideo.cpp`, `SavedGame.cpp` (`canSpawnInstantEvent`), `Soldier.cpp` (`setCraftAndMoveEquipment`, `isWounded`) | a won crash site debriefed end to end with the report's rows; an abort; an aliens' crash with no battlescape, and one on a deployment with a `nextStage` and one with a `winGame` `winCutscene`, both going straight to the debriefing with no next stage and no ending; a lost base defense destroying the base with no wounded moved; the final mission's `losegame` ending with no debriefing; the event window after a success; a wounded soldier off the craft; `FinishBattle` refused twice and with no outcome; saves refused while the outcome is pending and allowed after; the app's exit with a next stage pending finishing it into the next stage's briefing and saving that (S8b; the interim refusal `battle.next-stage-unsupported` retired); the next time advance; a save before the battle and one after `FinishBattle` reloading and advancing like never-saved controls |
| S8a | Multi-stage missions, the battle's part, as a state-level entry on a copy of the battle (the decision above): `finishBattle`'s next-stage branch and `BattlescapeGenerator::nextStage` up to the objectives (`BattlescapeGenerator.cpp:237-622`). The units sent to timeout (out, or outside the exit after an abort) and the banned armors (`forbiddenArmorsInNextStage`; one unit made unconscious when all would go); the items sorted into carried, guaranteed and conditional recovery, or removed, by the aliens alive or the auto-win; the special weapons removed; the custom deployment's and mission's next stages; the turn limit, chrono trigger and cheat turn; the terrain pick, `setDepth`'s next-stage form, the enviro effects and the armor transformations (the soldiers' armor kept aside until the stage completes); the map script and `generateMap`; the objectives. `FinishBattle` keeps S7's interim refusal. Reference: `BattlescapeGenerator.cpp` (`nextStage`, `setDepth`, `generateMap`, `setupObjectives`), `BattlescapeState.cpp` (`finishBattle`), `BattleUnit.cpp` (`goToTimeOut`, `updateArmorFromSoldier`, `removeSpecialWeapons`) | Cydonia's first stage after a win and after an abort: the units moving on and those in timeout, a banned armor, items carried, guaranteed, conditional and removed; an armor transformation; the second map generated from the next deployment with the draws in the reference's order; the copy discarded leaving the battle, the soldiers and the stream unchanged |
| S8b | Multi-stage missions, the new stage: the rest of `nextStage` (`BattlescapeGenerator.cpp:623-769`). The X-COM units placed (a spawn node or near a friend) with their new turn and the selected unit; the carried items on the craft tile; the race (the deployment's, the mission site's, the alien base's); the civilians and aliens deployed in the deployment's order; `setAborted(false)`, `setMusic`'s next-stage form, the shade and the light; the copy adopted and the soldiers' armor applied; the stage's briefing (`BriefingState(0, 0)`); a throw's case refused with `battle.generation-failed`. `battle.next-stage-unsupported` retires; the final mission's last stage won ends the campaign (`wingame`); the last debriefing recovers the earlier stages' items. Reference: `BattlescapeGenerator.cpp` (`nextStage`, `deployAliens`, `deployCivilians`, `placeUnitNearFriend`, `setMusic`), `BriefingState.cpp` | Cydonia's two stages end to end: the soldiers in the exit moving on and the others left; items carried, guaranteed and conditional, recovered by the last debriefing; the second stage saved in its briefing and in a turn and reloaded alike; an abort in the first stage; the win ending the campaign; no X-COM unit placed and no alien placed each refusing with nothing changed and the stream put back |
| S9 | Battlescape client, the end: the abort button and key (`btnAbortClick`, `AbortMissionState`'s window from `QueryAbort`); the client's end of the battle (the replay of the ending command, then `FinishBattle`); `AliensCrashState`'s window; the debriefing screen (`DebriefingState`: title, the stat and recovery lists, the total and rating, the three soldier-stat pages of `btnStatsClick`, OK); the next stage's briefing; the return to the geoscape (the autosave waits for S10b's windows). `LaterButtons`' abort and `OutcomeCode` retire; the debriefing's sell and transfer buttons are refused by Phase 8's names. Reference: `BattlescapeState.cpp` (`btnAbortClick`), `AbortMissionState.cpp`, `AliensCrashState.cpp`, `DebriefingState.cpp` (the constructor, `init`'s lists, `btnStatsClick`) | scripted loop tests: an abort confirmed and one cancelled; a won battle ending in the debriefing screen and then the geoscape; the crash window; the stat pages; the next stage's briefing |
| S10a | After the debriefing, the rules: the pending containment decision (the decision above), created from `btnOkClick`'s refreshed state 2, with its ID and a query (each prison type's containment at the base: available, used, overcrowded, whether Transfer and Cleanup show); time advances and saves refused with `containment.pending`; `ManageContainment` (`ManageAlienContainmentState::dealWithSelectedAliens`: kill or sell by `canSellLiveAliens` and `retainCorpses`, the funds, the corpses; refused beyond the stock and while the prison type would still not fit); `CleanupPrisons` (`Base::cleanupPrisons`; refused when the screen would hide the button); Phase 6's transfer commands closing a decision once it fits; the app's exit with a decision pending writing no save. ADR 0044 records the hold. Reference: `ManageAlienContainmentState.cpp` (`init`'s buttons, `updateStrings`, `dealWithSelectedAliens`, `btnTransferClick`, `btnCleanupClick`), `Base.cpp` (`cleanupPrisons`, `getAvailableContainment`, `getUsedContainment`), `DebriefingState.cpp` (`btnOkClick`'s refresh) | a live alien recovered to a base without containment while another base has some, leaving a decision pending; time and saves refused until it fits; a kill (with and without `retainCorpses`) and a sale (`canSellLiveAliens`) closing it, refused beyond the stock and while still overcrowded; a transfer to the other base closing it; a cleanup returning an interrogated alien and an incoming one; over capacity with `storageLimitsEnforced`; the exit with a decision pending writing no save; a save after it closes reloading and advancing like a never-saved control |
| S10b | After the debriefing, the client: the windows in the reference's display order (the decision above), each only when its condition holds: the stores (Phase 6's storage-overfull navigation, with `storageLimitsEnforced`); each pending containment decision's error and screen (kill, sell, Transfer to Phase 6's transfer screen, Cleanup; OK and Cancel hidden while overcrowded; Global containment refused with Phase 8's `containment.global-unsupported`) or the no-containment message; `CannotReequipState` (the missing items); `PromotionsState` (the promoted soldiers); the event; then the autosave request taken. Reference: `DebriefingState.cpp` (`btnOkClick`), `PromotionsState.cpp`, `CannotReequipState.cpp`, `ManageAlienContainmentState.cpp` | scripted loop tests: the windows' order after a debriefing with promotions, missing items, two prison types and an event; none of the first four after a lost base; the containment screen staying until the aliens fit; the autosave holding a containment kill made in its window; the promotions and the missing items listed |
| S11 | Acceptance: branch 1's acceptance battles and the private active-battle saves are played (`BattleAcceptanceTurns.Play`) to the outcome, or aborted after ten turns, and finished, any containment decision answered. The first acceptance scenario's chain runs on a vanilla campaign: a landing through the deployment request, the battle, `FinishBattle`, the statistics, diaries, research and score, to the next monthly report, saved and reloaded before the battle, in it and after the debriefing. Rosigma's `early/Early.sav` runs to its branch 8 refusal. The written post-debriefing saves are checked for their shape and their reload (S11 found no conformance reader for a campaign save: only `battleGame` has one; status record, S11). The plan's TFTD and base-defense debriefings run in the long classes only. `FinishBattle`'s cost goes in the performance baselines. Moved here from S8b's tests (decided with S8b): Cydonia's two stages end to end (the soldiers in the exit moving on and the others left), items carried, guaranteed and conditional, recovered by the last debriefing (the earlier stages' items), the second stage saved in a turn and reloaded alike, an abort in the first stage through `FinishBattle`, the last stage won ending the campaign, and the stage's generation cost (it is made twice, a trial then for real) | none beyond acceptance |
| — | Branch audit (`git diff main...HEAD`) | — |

Acceptance: every acceptance battle of branch 1 that starts, and every private active-battle save that ends a turn, is
played to its outcome or aborted after ten turns, then finished. After the debriefing:
- the campaign validates;
- the craft is on its way home;
- the soldiers are in the memorial or back with their growth, wounds and diaries;
- the recovered items and aliens are in the stores;
- the mission statistics hold the battle;
- the score has reached the region's and the country's activity;
- the target is gone or left as the rules say.

The campaign is then saved, reloaded and advanced to its next monthly report, and the reload advances like a never-saved
control. A multi-stage final mission plays both stages and ends the campaign won. Written saves after a debriefing are checked for
their shape and their reload (no reference conformance reader exists for a campaign save). The first acceptance scenario's own closure (Rosigma) is branch 8's.

## Branch 8 — Battle scripts and the corpus

Planned 2026-12-05 from `main` at `42f81399` (branch 7 merged, PR #84). Status record:
[battle scripts and corpus status](battle-scripts-corpus-status.md). Its S0 section lists every item the delivery row, this plan,
the earlier branches' records and the Phase 6 refusal inventory hand to this branch, each with the slice that closes it.

The branch has six parts (re-cut on 2026-12-06 by the maintainer's decisions below):
- the tactical script families left after branch 6 S8 (audit C2), bound at the call sites branches 5–7 left, with the write side
  of the battle object model (S1–S10);
- the first acceptance scenario on Rosigma and the timings on the largest map that branches 4–6 left (S11);
- the Phase 6 named restrictions by shadow promotion (ADR 0038), with the strategic script bindings they name (S12–S18), then
  the user options with the first load's recommended options and `canTransferCraftsWhileAirborne` (S18a1, S18a2, S18b);
- a captured reference battle oracle: a build of the C++ reference with a capture harness that records a battle's state, legal
  actions and rule-driven transitions, and the port's comparison against it (S19a–S19d);
- the representative deployments of the [exit gate](implementation-plan.md#phase-7--playable-battlescape-vertical-slice),
  completed on the corpus and compared with the oracle (S19e, S19f);
- Phase 7 closure (S20).

The strategic part does not depend on the battle and may be moved before S1 if the maintainer prefers. S19a–S20 come
after it, so the acceptance, the oracle and the closure run on the final code. The oracle and the deployments take six slices
where the plan had one (S19a–S19f), and S18a1, S18a2 and S18b take three where it had part of S18. That makes 29 slices with
S0, plus the branch audit; branch 6 had 30. The maintainer kept S19a–S20 in this branch (2026-12-06), so branch 8 closes
Phase 7 and no branch 9 is planned. A slice of S19a–S19f that finds more disagreements than it can fix names a follow-up slice
(the oracle's decision below), which joins this table as S12's re-cut of S13–S18 would.

Reference (`../oxce-bai/src`):
- Scripts: `Engine/Script.h` and `Script.cpp` (`ScriptWorker::execute` with events, `set`, `reset`, `get`, `executeBase`'s
  error path), `Engine/ScriptBind.h`, `Mod/ModScript.h` (every battle parser, `scriptFunc1`, `scriptFunc2`, `scriptCallback`).
- The object model's `ScriptRegister` (the editable bindings and the const getters a battle parser hands over):
  `Savegame/BattleUnit.cpp`, `BattleItem.cpp` (with the default scripts of `tryPsiAttackItem` and `tryMeleeAttackItem`),
  `SavedBattleGame.cpp:3708`, `Tile.cpp:1332`, `Soldier.cpp:2348` (with `_scriptValues`, saved as `tags`, `:277`, `:351`),
  `SavedGame.cpp:3695`, `Country.cpp`, `Mod/Mod.cpp:6704` (`RuleMod`, the sound and sprite offsets), `Mod/RuleSkill.cpp`,
  `Engine/RNG.cpp` (`RandomState`), `Mod/RuleDamageType.cpp` (`getRandomDamage`).
- The call sites:
  - `Savegame/BattleUnit.cpp`: `damage` (`:1837-2104`: `hitUnit`, `damageUnit`, `damageSpecialUnit` and their ammunition forms),
    `postMissionProcedures` (`:4411`, `:4499-4506`: `returnFromMissionUnit`), the recovery in `updateUnitStats` and
    `hasNegativeHealthRegen` (`:2188-2192`, `:3103-3133`);
  - `Battlescape/TileEngine.cpp`: the reactions (`:3308-3326`), `awardExperience` (`:3557`), the psi tries (`:5162-5169`), the
    melee tries (`:5329-5336`), `healUnit` (`:5421-5435`), `skillUseUnit` (`:5531-5534`);
  - `Battlescape/AIModule.cpp:2996` (`aiCalculateTargetWeight`);
  - `Mod/RuleStatBonus.cpp:566`, `:580` (every stat bonus parser), `Mod/RuleSoldierBonus.cpp` (`applySoldierBonuses`, the
    soldier recovery);
  - `Savegame/SavedBattleGame.cpp`: `newTurnUpdateScripts` (`:1256`, called at `:1250` and `:1638`), `initUnit` (`:1949`, with
    `createUnit` and `applySoldierBonuses`), `initItem` (`createItem`), `createItemForUnit`, `createItemForTile`;
  - the callers of `initUnit` and `initItem`: `BattlescapeGenerator.cpp` (`:1535-1808`, `:2720`), `BattlescapeGame.cpp`
    (`spawnNewUnit` `:2380`, `spawnNewItem` `:2443`), `NextTurnState.cpp:921`, `SavedBattleGame.cpp` (`convertUnit`).
- The debriefing's reserved equipment: `Savegame/Soldier.cpp` (`setCraftAndMoveEquipment`, `:569`),
  `Battlescape/DebriefingState.cpp:927`.
- Strategic: `Geoscape/GeoscapeState.cpp` (the time handlers whose forecasts are deleted), `Savegame/Base.cpp:567-570`
  and `Craft.cpp:1215-1218` (the detection scripts), `Mod/RuleItem.cpp:970`, `:999` (the price scripts),
  `Savegame/Country.cpp:233-235` (`newMonthCountry`), `Basescape/TransferItemsState.cpp` (`:171`, `:974`, `:1059`) and
  `Geoscape/ConfirmDestinationState.cpp:69` (airborne transfers), `Engine/Options.cpp:247`; each family slice names the reference
  functions its forecasts stood for.
- User options: `Mod/Mod.cpp:2443-2458` (`recommendedUserOptions` at the first load, under `oxceRecommendedOptionsWereSet`),
  `:2461-2479` (`fixedUserOptions`, its six removed keys `:2464-2469` and its own `Options::save` `:2478`), `:3410-3411` (both
  read with `loadUnorderedNamesToNames`), `Engine/Options.cpp` (`OptionInfo` with its category `:150-500`, the `__MOBILE__`
  and platform branches of some defaults `:153-267`, `:372` the flag, `resetDefault` `:687`, `save`),
  `Engine/OptionInfo.cpp` (`load`), `Menu/OptionsDefaultsState.cpp:93` (the defaults screen clears the flag),
  `Savegame/SavedGame.cpp:895-899` (every option written to a save as a debugging snapshot, which `load` never reads).
- The reference battle oracle: the reference's build lists (`src/CMakeLists.txt`, `src/OpenXcom.2010.vcxproj`) and `deps/`;
  `Engine/Game.cpp` (`Game::Game`, `run` `:143`, `pushState`, `popState`, `loadMods` `:503`), `Engine/Game.h:46-51` (the
  private `_states`, with no accessor), `Engine/Options.cpp` (`init`),
  `Savegame/SavedGame.cpp` (`load` `:382`, `save` `:753`), `Battlescape/BattlescapeState.cpp` (constructor `:101`, `init`
  `:779`, `think` `:873`, `finishBattle` `:3537`), `Battlescape/BattlescapeGame.cpp` (`think`, `handleState`, `statePushBack`,
  `getCurrentAction`, `primaryAction`, `moveUpDown`, `requestEndTurn`, `isBusy`), `Battlescape/Pathfinding.cpp` (`calculate`
  `:91`, `validateUpDown` `:1169`, `previewPath` `:1219`, `findReachable` `:1503`, `findReachablePathFindingNodes` `:1524`),
  `Battlescape/ActionMenuState.cpp` (constructor `:59`, `addItem` `:220`), `Battlescape/SkillMenuState.cpp` (`:46`, `addItem`
  `:118`), `Battlescape/NextTurnState.cpp` (`:310-316`: it closes itself only with `skipNextTurnScreen` and no message;
  `close`, public; the win at the turn's end `:549-552`), `Battlescape/DebriefingState.cpp` (`init` `:394`, `btnOkClick`
  `:877`, the states it pushes `:895-921`, `prepareDebriefing` `:1002`, `success` `:1041-1042`),
  `Battlescape/BattlescapeGenerator.cpp` (`run` `:774`), `Engine/RNG.cpp` (`setSeed` `:123`), `Savegame/BattleUnit.cpp`
  (`instaKill` `:5077`, `killedBy`).
- Deployments: the generator's callers, whose setup the harness reproduces before `BattlescapeGenerator::run`:
  `Geoscape/ConfirmLandingState.cpp:243-305` (`btnYesClick`: the mission type, craft, UFO with its custom and underwater
  deployments, mission site, alien base, alien race, world texture and shade), `Geoscape/GeoscapeState.cpp:3696-3708` (the base
  defense: base, the UFO's custom deployment, race, shade, texture, the UFO's damage) and
  `Geoscape/ConfirmCydoniaState.cpp:88-102` (the final destination's deployment and race, the craft); the generator's entry
  points ported in branch 1.

### Branch decisions

- **The maintainer's answers (2026-12-06)** to the five questions S0 asked
  ([status record](battle-scripts-corpus-status.md#maintainer-decisions-2026-12-06)) are part of the decisions below:
  - a captured reference oracle closes Phase 7 (the reference battle oracle, S19a–S19d);
  - "custom" deployments are mod-defined (representative deployments);
  - an aborted or force-won deployment that reaches its debriefing counts as completed (representative deployments);
  - the reserved craft equipment moves to S10 and ADR 0044 is amended (the debriefing's reserved craft equipment);
  - the recommended user options are applied at the first load (S18a1, S18a2, with S18b's airborne transfers).

  The maintainer then accepted the defaults of the four questions the re-plan left open (2026-12-06; same record):
  - the oracles and their manifests live under `fixtures/private/`, and their tests skip without the corpus (the reference
    battle oracle);
  - Final Mod Pack Extended's first-load battle options (`oxceEnableOffCentreShooting`, `battleAutoEnd`) stay refused with
    `battle.fixed-option-unsupported` until Phase 8 (recommended user options); since S19j `battleAutoEnd` is read, not refused;
  - a loaded save keeps its recorded campaign options, and only the battle options follow the user options (recommended user
    options);
  - the oracle slices S19a–S20 stay in this branch (above).
- **One runner for every tactical parser (S1).** `BattleVisibilityScripts`' invocation becomes a battle script runner for any
  battle parser. It finds the owner's script (an armor's, an item's, a skill's, a soldier bonus's) and runs it the reference's
  way. The global events run before and after the script (`ScriptWorker::execute`, `Script.h:781-807`). The ammunition's
  script runs before the armor's where the reference does so. The parser's inputs are filled by the catalog's register names.
  `IBattleHooks` keeps one method per script, and the runner implements them, so no rule code moves (audit C2). A family's
  hooks that have no call site yet (the new-turn, creation, recovery and return scripts) get one in their slice. Programs are
  built once per owner and reused, as the visibility family's are, so a run allocates nothing.
- **A script error is the reference's (S1).** `ScriptWorkerBase::executeBase` (`Script.cpp:497-515`) logs an invalid
  operation, such as a zero divisor (`Script.cpp:263-264`), and returns. What the bindings already did stays. The next
  program of an event chain still runs, because `reset` restores only the read-only registers, and `get` copies the writable
  output registers as they stand. The port's VM commits outputs and writable arguments only on success, so S1 adds the
  reference's mode for battle runs. A script then never refuses or faults a command after its first change (ADR 0038, D4). The
  VM's execution-step bound stays a defect that faults the battle, as branch 6 S8 decided for visibility. The reference has no
  such bound. ADR 0045 (battle script intentional differences, created by S1) records both.
- **The battle game's values (S1).** The const getters of `BattleGame`, `GeoscapeGame`, `Time`, `Country` and `RuleCountry`
  (37 declarations, answered for a null receiver since branch 6 S7) answer from the battle and its campaign link. The writable
  parsers hand a script the battle (`SavedBattleGame*`), so a local of these types is no longer always null.
- **The write side lands before the first writable family (S2, S3).** A script may call every binding of its parser's group.
  `hitUnit` takes `BattleUnit*`, `BattleItem*` and `SavedBattleGame*`, so all 154 editable bindings of the battle groups in
  the catalog are bound before S6. They are 80 of `BattleUnit`, 14 of `BattleItem`, 21 of `BattleGame`, 28 of `GeoscapeSoldier`,
  4 that take a `RandomState` (`RuleDamageType.getRandomDamage` among them), 3 of `GeoscapeGame`, `Tile.makeDiscovered`, and
  `Country.setTag`, `RuleMod.setTag` and `RuleSkill.setTag`. Each setter keeps the reference's clamps and side effects, and a write marks the battle changed (`MarkChanged`).
  Where a write leaves a state the reference leaves undefined, ADR 0045 records the port's choice. Coverage is checked against
  the catalog, as branch 6 S7 did. S11 asserts that no binding of a battle parser group is unbound.
- **What scripts write is typed, saved state.** The fields a binding writes are battle state branch 2 already saves
  (health, statistics, spotting counters, fuses, tags). Two kinds are added:
  - the soldier's own tags (`Soldier::_scriptValues`, saved as `tags`) become typed campaign state (S3), so the soldier's
    `getTag` stops being refused;
  - battle tags of the `RuleList` value type, which `OxceBattleSave.UnsupportedTagType` refuses, are read and written (S2).

  A scripted battle saved at a player turn and reloaded continues like a never-saved one; every family's slice tests this.
- **Randomness (D7).** The reference has two sources:
  - `BattleGame.randomChance` and `randomRange` (`SavedBattleGame.cpp:3489-3510`), the `RandomState` of `GeoscapeGame`
    (`SavedGame.cpp:3486-3491`) and `RuleDamageType.getRandomDamage` draw from the global stream;
  - the `RandomState` handed to the psi and melee tries (`TileEngine.cpp:5159`,
    `:5325`) is a sub-sequence: one global draw seeds a local state (`RNG.h:57-60`), so a script's draws there do not move
    the game's stream.

  The port draws all of them from the battle's stream in call order, with no extra draw, as ADR 0041 decided for the hit's
  own rolls; exact streams are out of scope. ADR 0045 records it for the script-visible `RandomState` (S4 for the tries, with
  branch 6 S13's psi roll, which has no ADR entry yet; S6 for the hit). The melee and psi tries' default item scripts draw the
  roll (`BattleItem.cpp`). A mod's item script replaces the default, so S4 moves the port's native roll into the default
  script's place (branch 6 S13's open note).
- **The gate shrinks family by family.** Each slice binds its family and removes it from the refusals:
  - S4, S6 and S7 retire the parsers of `CombatScriptRefusal`'s two lists, and S7 deletes `battle.combat-script-unsupported`;
  - S5 retires `battle.stat-bonus-script-unsupported` (branch 4's flare power bonus included) and
    `battle.turn-recovery-script-unsupported`;
  - S8 retires `battle.new-turn-script-unsupported`;
  - S9 retires `battle.creation-script-unsupported`, which S1 adds (below);
  - S10 retires `battle.return-from-mission-script-unsupported`;
  - S3 retires `battle.visibility-script-binding-unsupported` once its last missing bindings exist (the `RuleMod` offsets and
    the soldier's tags).

  `ReachableRules` goes with the last check that needs it. Until a family is bound, its gate refuses before the first change, as
  now. S11 checks that no script refusal is left in the code.
- **The creation scripts run where the reference calls `initUnit` and `initItem` (S9), and are refused until then (S1).**
  Today `createUnit`, `createItem` and `applySoldierBonuses` run nowhere, and nothing refuses a battle that binds them. This
  hidden gap is the plan's C2 note. The new-turn refusal shields the corpus only at the briefing, the first turn and
  `EndTurn`, not at a running battle's command, and S7 and S8 retire the refusals that stop the corpus battles before S9.
  So S1 adds `battle.creation-script-unsupported`. It is asked over `ReachableRules` (the armors' `createUnit`, the items'
  `createItem`, the soldier bonuses' `applySoldierBonuses` and the global events of the three) at the briefing, the first
  turn, `EndTurn`, the running battle's command gate (`ScriptRefusal`), the next stage and the debriefing (which makes
  corpses and converts units). It is asked after the existing script gates, so a battle refused today keeps its reason. S9
  retires it.
- **Presentation scripts stay Phase 8's.** These are `recolorUnitSprite`, `selectUnitSprite`, `selectMoveSoundUnit`,
  `recolorItemSprite`, `selectItemSprite`, `vaporParticleAmmo`, `vaporParticleWeapon` and the `statsForNerds*` parsers. Their
  parsers are const and change no battle state (branch 4 S8 checked `selectMoveSoundUnit`), so they need no refusal. Their
  bindings are bound anyway, since they share the groups.
- **The debriefing's reserved craft equipment (plan change, accepted by the maintainer on 2026-12-06; S10).** The move from
  Phase 8 to this branch stands, so the scenario runs with the option on and ADR 0044 is amended. The corpus campaigns, Rosigma's `Early.sav` included, play
  with `oxceAlternateCraftEquipmentManagement` on. Branch 7 refuses their debriefing with `battle.debriefing-unsupported` when
  a wounded soldier with a layout would leave his craft. The first acceptance scenario needs that debriefing, so S10 ports the
  rule part, `Soldier::setCraftAndMoveEquipment` as the debriefing calls it (`DebriefingState.cpp:927`), with
  `autoMoveEquipment` (`Soldier.cpp:491-545`), which moves the layout's non-fixed items and their ammunition from the craft to
  the stores. The craft's reserved list (`Craft::calculateTotalSoldierEquipment`, `Craft.cpp:665`) is derived from the
  layouts and not saved, so no saved state is added. The reason leaves the refusal. S10 amends ADR 0044's entry ("A wounded
  soldier leaving his craft ... is refused", which named Phase 8 as owner) to point at the port, and S11 runs the corpus
  campaigns with the option on again (`PrivateBattleOutcomeAcceptanceTests.WithoutAlternateEquipment` goes, and the long
  runs' artifacts lose the Phase 8 equipment reason). The craft equipment and inventory screens stay Phase 8's.
- **Shadow promotion (S12–S18; ADR 0038).** A named restriction stops being a refusal and becomes an unproven mark in the
  preflight:
  - the preflight goes on building the pass that execution reads;
  - a tick with a mark runs on an ADR 0035 shadow;
  - if the shadow's handlers complete, the campaign adopts the shadow's capability state, random state and notifications.
    The real campaign never ran the tick, so nothing is undone ("no rollback" holds);
  - an execution that meets a case it cannot run throws a typed unsupported exception. The tick is then refused with that
    reason, and the campaign is untouched.

  S12 measures adoption on the largest staged saves before any forecast goes, as ADR 0038 requires. S12 records the mechanism in
  ADR 0035 ("Promotion"). Each family slice deletes its forecasts and their variant tests in the same commit (audit D1, option 2).
  It ports any execution that is missing, and tests a synthetic tick that reaches each restriction, completes and reloads like a
  never-saved control. S12 also triages the inventory's 136 strings. The generator misfiled some of them: save input, invariants,
  extension input and the Phase 8 equipment reason. They move to their classes through `generate-refusal-inventory.py`
  overrides, and S12 fixes the family list of S13–S18. A family that outgrows one worker is split there, and the plan records the
  split.
- **The strategic script bindings are this branch's (S13).** The detection, price and country scripts are refused today, and
  they are refused in two ways. A forecast cannot prove their loops, divisors and values ("requires a bounded loop forecast",
  "a nonzero divisor"), and a binding the strategic host lacks refuses them ("requires unsupported binding"). Under promotion
  they run for real on the shadow with the reference's error rule (above), so their safety forecasts go. Their missing bindings
  are ported. The price scripts also run in player commands (the purchase and sale screens' current price,
  `CampaignPriceScripts.cs`), where there is no shadow: they run there before the command's first change, with the same error
  rule. The VM's step bound, which the reference does not have, refuses the command there and throws the typed unsupported
  exception in a promoted tick, so the tick is refused with the campaign untouched; ADR 0045 records it.
- **Recommended user options are applied at the first load (maintainer, 2026-12-06; S18a1, S18a2).** The reference applies the
  loaded mods' `recommendedUserOptions` once (`Mod.cpp:2443-2458`). It does so when the merged map is not empty and the user's
  `oxceRecommendedOptionsWereSet` is false. It drops `maximizeInfoScreens` and `oxceModValidationLevel`, loads every option that
  has a category and is not a key binding (`OptionInfo::load` on the map; a key the catalog lacks is ignored), sets the flag and
  saves the user's options. The fixed options follow at every load (`:2461-2479`, the same category filter). That pass drops six
  keys (`:2464-2469`): the recommended pass's two, plus `oxceLinks`, `oxceUpdateCheck`, `oxceAutoNightVisionThreshold` and
  `oxceAlternateCraftEquipmentManagement`. So a mod can recommend these four but not fix them. The pass then saves the user's
  options again (`:2478`), so a mod's fixed values stay in the user's `options.cfg` after the mod is removed. Only the defaults
  screen clears the flag again (`OptionsDefaultsState.cpp:93`, `resetDefault`). The port has no user options yet: a battle reads
  the defaults with the fixed options over them (`BattleOptions.WithFixedUserOptions`), and a new campaign reads the request's
  options with the fixed ones over them (`CampaignFactory`). `CampaignOptions.WithFixedUserOptions` (`CampaignContracts.cs:71-80`) applies a fixed
  `oxceAlternateCraftEquipmentManagement`, which the reference ignores. S10, which ports that option's rule, makes the port's
  fixed pass drop the six keys (`BattleOptions` reads none of them). S18a1 and S18a2 add the user options:
  - **S18a1, the catalog and the store.** The user options are host state, not campaign state. They are the reference catalog's
    options (key, type, default, category; every one of the 382 that `Options::create` registers, 300 of them with a category: the first count, 268 of 416, was a text count of the `OptionInfo(` lines, platform branches and comments included; ADR 0046), each kept as its text so Phase 8
    reads the presentation ones, and the flag. The defaults are desktop Windows' (the `#else` of `__MOBILE__` and the `_WIN32`
    branches, `Options.cpp:153-267`), the ones the excerpt probe compiles. A store the host gives them to (the app's file in the user folder, in memory
    in tests) persists them. Phase 8's options screen edits them. The catalog is captured as a public oracle by an excerpt probe
    (`capture-user-options-reference.ps1`), the way the strategic probes capture theirs. S18a1 creates ADR 0046 (user options) with
    their place and persistence;
  - **S18a2, the first load and the readers.** The content reads `recommendedUserOptions` as it reads `fixedUserOptions` (merged
    across mods by `loadUnorderedNamesToNames`), and the compiled content cache carries it, with a format bump. After the content
    loads, the host applies the recommended options under the flag as the reference does, and saves the store. It then lays the
    fixed options over the result, without their six removed keys, and saves the store again, as `:2478` does. The category filter
    is checked against every key the port reads, for the fixed options too. The probe adds the first-load block to its oracle;
  - a new campaign's options and every battle's options are read from the user options, which hold the fixed ones after the
    load (S18a2). A loaded save keeps the campaign options it records, with the fixed ones over them (`CampaignState.cs:439`;
    the port's existing choice, [interception record](strategic-interception-status.md#options); maintainer, 2026-12-06). A
    battle's options follow the user options: the port's save does not hold them, and the reference does not read them back
    from its snapshot (`SavedGame.cpp:895-899`);
  - a battle option the rules model at one value only (`BattleOptions.UnportedFixed`) is checked on the applied options
    too. Final Mod Pack Extended's first load turns on `oxceEnableOffCentreShooting` and `battleAutoEnd` (`vars_FMPE.rul:28-56`).
    Its battles therefore stay refused with `battle.fixed-option-unsupported` (Phase 8's) until those rules are ported
    (maintainer, 2026-12-06). No acceptance run plays an FMPE battle, so no run changes. Rosigma's and 40k's recommended options
    are presentation options and `oxceAutomaticPromotions` (already on by default), so no rule changes for them either.

  S19a's harness also records the reference's options after a first load and after a later one.
- **Airborne craft transfers (S18b).** `canTransferCraftsWhileAirborne` is a user option (`Options.cpp:247`, off by default).
  Final Mod Pack Extended recommends it on (`recommendedUserOptions` in `vars_FMPE.rul`), so after S18a2 its first load turns it
  on; no corpus mod fixes it. S18b ports the rule:
  - the transfer screen lists an airborne craft only with the fuel to reach the destination (`TransferItemsState.cpp:171`), and
    charges no transfer cost for it (`:974`, `:1059`);
  - the transfer itself moves the craft to the destination base; it heads there only when its fuel is at most the limit or it was
    already returning, otherwise it keeps its destination (`completeTransfer` `:554-640`);
  - the destination screen's transfer of a single craft with its pilots on board (`ConfirmDestinationState.cpp:69`,
    `btnTransferClick` `:425-493`).

  The option becomes a campaign option and a user option: a reference save records it, a new campaign takes it from the user
  options, and a mod's fixed value wins over both. With the option off, the transfer stays refused as the reference refuses it,
  as a player refusal and no longer a named restriction.
- **A captured reference battle oracle closes Phase 7 (maintainer, 2026-12-06; S19a–S19d).** The exit gate's "scenario snapshots
  agree on legal actions and rule-driven transitions" is checked against the C++ reference, not only against the port's
  pinned snapshots. The repository's reference probes compile excerpts of reference methods over stubs (`tools/capture-*-reference.ps1`,
  `fixtures/reference-probes/`). A battle needs the whole engine: the mod load, the save load, the map, pathfinding, the
  battle states and the debriefing. So the oracle is a build of the pinned reference with a capture harness:
  - **The build** (S19a). `tools/capture-battle-oracle-reference.ps1` checks the pinned commit, as the other capture scripts
    do. It compiles every source of the reference's build list except `main.cpp` out of tree, with the reference's own
    `deps/` (SDL 1.2, SDL_mixer, SDL_image, SDL_gfx) and `libs/` (rapidyaml, miniz), into
    `artifacts/reference-battle-oracle/`, and links the harness `fixtures/reference-probes/battle/battle_oracle_probe.cpp`.
    The object files are reused while the commit and flags match, and the reference tree is not written. MSVC is the
    compiler the probes already use. If the reference does not build with it, the slice copies the tree into `artifacts/`
    and uses the reference's Docker MinGW build (`scripts/build-windows-x64.ps1`) with the harness added there.
  - **The harness** runs headless with SDL's dummy video and audio drivers. It runs on the staged private installation
    (`tools/stage-private-install.ps1`) with a temporary user and config folder (`Options::init`'s `-data`, `-user`, `-cfg`), and
    a scenario file names the mods, the save, the seed, the options and the steps. Both sides must play a save with the same
    options. The reference never reads a save's `options` node, which it writes as a debugging snapshot
    (`SavedGame.cpp:895-899`), so it plays a save with the user's `options.cfg` and the mods' fixed options. The port plays a
    loaded save with the campaign options the save records and the battle options from the user options, each with the fixed
    ones over them. So the options are a named, recorded step:
    - the capture script fills the scenario's options from the save's `options` snapshot (every corpus save has one). For a
      port-written save (S19e, S19f) it takes the user options the port played with;
    - the harness writes them into the temporary `options.cfg` before `Options::init` reads it, with `oxceRecommendedOptionsWereSet`
      true unless the scenario is a first load;
    - it adds its own overrides, all presentation options the port does not read: the fastest animation speeds
      (`battleXcomSpeed`, `battleAlienSpeed`) and `skipNextTurnScreen`. The oracle lists them;
    - `loadMods` lays the fixed options over them, as the port's load does;
    - the port's side gives its user option store the scenario's options before it loads the save.

    It builds `Game`, loads the mods (`Game::loadMods`) and the save (`SavedGame::load`, whose `rng` seeds the reference's
    stream), and builds and initialises `BattlescapeState`. It drives the state stack with its own loop over `Game::run`'s
    initialisation and think steps, without event polling. `Game::_states` is private and has no accessor (`Game.h:46-51`).
    The harness reads it through a pointer to member taken in an explicit template instantiation, where access is not checked
    ([temp.spec]), so neither the tree nor the class layout changes. It does not use `#define private public`, because MSVC
    decorates member access into function names. The loop never waits for a click or a timer:
    - a `NextTurnState` on top is closed through its public `close` whatever its message (`NextTurnState.cpp:310-316` closes it
      by itself only with `skipNextTurnScreen` and no message);
    - the states that `DebriefingState::btnOkClick` pushes (`:895-921`: `GeoscapeEventState`, `CommendationLateState`,
      `CommendationState`, `PromotionsState`, `CannotReequipState`) are recorded by type and popped;
    - any other state the loop meets on top that the scenario does not name stops the capture with its type.

    Where a state keeps what the oracle reads in its UI (the action and skill menus), the capture script inserts the reference's
    method body over a recording stub, as the strategic probes do. The same is done for the generator's callers (S19e).
  - **The records**, in canonical JSON. The battle (S19a): turn, side, units with their rule, faction, position, direction,
    time units, energy, health, stun, morale, armor and the units each faction sees; items with their rule, owner and slot;
    the discovered tiles. The legal actions (S19b): for each player unit in selection order, the reachable tiles with their
    time unit cost, the paths to the scenario's targets, kneel and up and down, the action menu of each hand, the skill menu,
    and the aim's accuracy and cost at the scenario's targets. The transitions (S19c): the battle record again after each
    deterministic command of the scenario (walk with its move type, turn, kneel, up and down, a door, priming, reserve, the end
    of the player's turn through the hostile turn), and a reference save after each. The debriefing (S19d): from the same
    state, an abort and a forced win through `BattlescapeState::finishBattle` and `DebriefingState`. It records the report's
    rows, the mission statistics, the recovered items in the base, the soldiers' missions, kills and deaths, the score and
    the funds, and the reference save after `btnOkClick`. The forced win is one step defined for both sides. Each hostile unit
    still in play is killed by the player: health 0, dead, killed by the player's faction. The harness does it with
    `BattleUnit::instaKill` and `killedBy(FACTION_PLAYER)`. The port does it with the kill of
    `BattleMultiStageAcceptanceTests.WinTheStage`, moved into a shared helper `BattleAcceptanceFinish.ForceWin` with health 0
    added. The player then ends the turn, so each side records the win at the turn's end (`NextTurnState.cpp:549-552`; the
    port's `EndTurn`). `finishBattle(false, …)` with live aliens is not used, since it recovers and counts them unlike killed
    ones. A battle where killing the hostiles is not enough (`MUST_DESTROY`, or VIPs that must escape, `:549`) has no forced win
    in S19d. S19f's final stages also destroy the objectives in the same step.
  - **What is compared.** Only what does not depend on a random outcome (testing strategy, "Differential tests"). A record
    field a draw decides is masked by a named rule: a unit the hostile turn touched, a stat gain, a reaction's hit, the hostile
    turn's moves. The hostile turn is compared by its invariants: the turn and side order, the recovery of the units no event
    touched, and no unit gained or lost but by a recorded event.
  - **The port's side.** A test helper builds the same records from the port's host queries (`QueryLegalActions`,
    `QueryReachable`, `QueryPath`, `QueryAimMenu`, `QuerySkillMenu`, `QueryAim`, the selection), runs the same commands and
    `FinishBattle`, and compares with `TestFixtures.AssertJsonEqual` after the same masks. It runs on the same save: a
    reference save of the corpus (the eight active-battle saves of UFO, TFTD and Rosigma), or a save the port wrote that the
    reference loads (S19e, S19f).
  - **The oracles are pinned.** Each oracle records the reference commit and the hashes of its inputs (the save, the scenario,
    the harness, the capture script, the mods). The oracles come from non-redistributable mods and owned data. So they and their
    manifests live under `fixtures/private/` (`fixtures/private/manifests/<name>.json`), and the tests skip without them, as
    every corpus test does (maintainer, 2026-12-06). AGENTS.md makes `ReadVerifiedExpected` and `VerifiedExpectedPath` "the only
    way to read an oracle", and `LoadVerifiedManifest` reads only `fixtures/manifests/` (`tests/Shared/TestFixtures.cs:84-93`).
    So S19a adds no second reader. It extends these three helpers with a private manifest root that skips when absent, the
    pinned inputs checked the same way, and updates AGENTS.md's test conventions to name it.
  - **A disagreement** is a port defect, fixed in the slice that finds it up to a set size. Where the reference's behaviour is a
    crash or undefined behaviour, ADR 0045 records a deterministic choice. A port-written save the reference cannot load is a
    save-writer defect: this is the first C++ reload of a port battle save ([branch 2's proxy](#branch-decisions)). A slice
    of S19a–S19f spends at most about 300 added lines on fixes, beyond its own scope (the port's defect and its regression
    test, or the save writer). It stops fixing at that size or when a disagreement needs a rule ported, whichever comes first. Each disagreement left is then entered in the test's
    known-disagreement list, which names the record, the field, the cause and the follow-up slice. That list is not a mask:
    - an entry that no longer disagrees fails the test, so the list cannot go stale;
    - the status record names the follow-up slice (S19a2, S19b2 and so on, each about 800 lines), and this plan's slice table
      adds it, as S12's re-cut of S13–S18 would;
    - S20 requires the list to be empty.
- **Representative deployments (S19e, S19f).** These are the exit gate's kinds, each from the corpus or staged from a corpus campaign
  as branch 1 staged its base defenses:
  - UFO: the vanilla farm landing and the staged crashed UFO;
  - terror: TFTD's island and port sites and Rosigma's terror site (S11);
  - base defense: UFO `Middle.sav`, TFTD `IronMode.sav` and Rosigma `Early.sav`;
  - alien base: an assault on an alien base of a vanilla and of a TFTD campaign;
  - final: Cydonia generated from `STR_MARS_CYDONIA_LANDING` on the corpus' own maps (branch 7 renamed the farm map), and
    TFTD's T'leth;
  - underwater: TFTD's sunk UFO landing and its base defense;
  - custom: Rosigma's mod-defined deployments (its terror site and a `customUfo` deployment). "Custom" means mod-defined
    (maintainer, 2026-12-06: "for now"); a craft's custom deployment and the new battle menu are not part of the gate.

  "Completed" means the deployment ends in a debriefing (maintainer, 2026-12-06: kept as the plan read it). The acceptance
  driver plays it to its outcome or, after ten turns, aborts it, then finishes it (`BattleAcceptanceTurns.Play`,
  `BattleAcceptanceFinish.Finish`). The final missions are won (a forced win in a stage the driver does not win, as branch 7
  S11 did) and end the campaign. Each deployment's battle is generated by the port under a fixed seed and saved at its first
  player turn. The reference harness loads that save, and the oracle's records (S19a–S19d) are captured from it and pinned. In
  the other direction, the harness generates the same deployment from the pre-battle campaign save and saves it.
  `BattlescapeGenerator::run` runs after `RNG::setSeed`, on the state its caller sets up. The harness reproduces that caller's
  body, inserted by the capture script without the state's window:
  - a landing (UFO, crashed or landed, with its custom and underwater deployments; a mission site; an alien base):
    `ConfirmLandingState::btnYesClick` (`ConfirmLandingState.cpp:243-305`);
  - a base defense: `GeoscapeState.cpp:3696-3708`;
  - the final mission: `ConfirmCydoniaState.cpp:88-102`.

  The port loads that save and compares the battle and legal-action records, with the positions and the other drawn fields
  masked, so the generator's rules (the deployment's units, ranks, items and the craft's pile) are compared too. S19e covers
  UFO, terror, base defense and custom. S19f covers alien base, final and underwater, the deployments that are staged. The
  disagreement rule above bounds the fixes, the save writer's included.
- **Phase 7 closure (S20).** As Phase 6 closed ([Phase 6 status](phase-6-status.md)), a new `docs/phase-7-status.md` records:
  - the outcome and the compatibility evidence against each exit gate bullet. "Scenario snapshots agree" is answered by the
    reference oracle's agreement on every corpus battle save and every representative deployment, with the oracles' reference
    commit and input hashes and each mask rule, with every known-disagreement list empty;
  - the costs, the oracle's capture time included;
  - the validation at the closure: the root `dotnet test` with the private corpus, `dotnet format --verify-no-changes`,
    `generate-code-map.py --check`, `generate-refusal-inventory.py --check` and the SDL smoke;
  - the refusal inventory per class with owners. No string names a Phase 7 branch as its owner;
  - the intentional differences (ADR 0038–0045), the user options (ADR 0046) and the realistic accuracy's undefined behaviour (ADR 0047);
  - what Phase 8 inherits, gathered from every branch record's "Next";
  - what is not covered: what the masks leave out, not the missing oracle.

  `implementation-plan.md`, this plan's status line, the compatibility matrices, `testing-strategy.md` and `fixtures/README.md`
  (the battle oracle and its private storage) are updated. So are AGENTS.md's documentation ownership and its test conventions:
  S19a's change to the oracle helpers is checked against the closure. The branch audit follows S20, and its closures update the
  Phase 7 status record before the branch is reported ready.
- **Out of scope.** These belong to Phase 8: the presentation scripts' effects (above), the craft equipment and inventory
  screens, the minimap and the extended-battlescape link screens (`ExtendedBattlescapeLinksState`,
  `ExtendedInventoryLinksState` under the user option `oxceLinks`, which a mod cannot fix, `Mod.cpp:2464`; branch 3 left
  them to "Phase 8 or branch 8"), `battle.fixed-option-unsupported` (the applied recommended options included, S18a2;
  maintainer, 2026-12-06), `battle.auto-combat-unsupported` and the other Phase 8 owners of branches 6 and 7, and the options
  screen that edits the user options S18a1 adds. The permanent refusals of branches 6 and 7 stay.

### Slices

Each slice is sized for one worker: about 800 added source lines, working and testable on its own.

| Slice | Scope | Tests beyond the corpus |
|---|---|---|
| S0 | This plan and the [battle scripts and corpus status](battle-scripts-corpus-status.md) record | none |
| S1 | Battle script runner. It generalizes `BattleVisibilityScripts`' invocation to every battle parser: the owner's script (armor, item with the ammunition before the weapon, skill, soldier bonus), the global events before and after, the parser's inputs by the catalog's register names, the output registers' `set`, `reset` and `get`, and the reference's error mode in the VM for battle runs (what ran stays, the chain goes on, the writable outputs as they stand). The visibility family moves onto it; its only behaviour change is the error mode (a failed run, a zero divisor among them, no longer faults the battle: the outputs stand and the chain goes on). The interim `battle.creation-script-unsupported` at the briefing, the first turn, `EndTurn`, the command gate, the next stage and the debriefing (the branch decision above). The const getters of `BattleGame`, `GeoscapeGame`, `Time`, `Country` and `RuleCountry` answer from the battle and its campaign link (`RegisterNullOnly` goes). Creates ADR 0045. Reference: `Script.h` (`ScriptWorker::execute`, `set`, `reset`, `get`), `Script.cpp` (`executeBase`, `div`, `mod`), `ModScript.h`, `SavedBattleGame.cpp` (`ScriptRegister`), `SavedGame.cpp` (`ScriptRegister`), `Country.cpp` (`ScriptRegister`), the creation scripts' callers (S9's list) for the interim refusal | each battle parser's inputs mapped to the catalog's names; events before and after in offset order; a zero divisor that keeps an earlier binding's write, runs the next event and returns its registers; a step bound faulting the battle; a visibility script dividing by zero keeping its outputs instead of faulting; a synthetic mod binding `createUnit`, `createItem` or `applySoldierBonuses` (and no new-turn script) refused at each check and a loaded active-battle save refused at its first command, with no change; the existing refusals' reasons unchanged; each `BattleGame` and campaign getter against its value; the other visibility tests and timings unchanged |
| S2 | Write side, units, items and tiles: `BattleUnit::ScriptRegister`'s editable bindings (the current values' setters and adders with the reference's clamps, `Stats.set*` and `Stats.add*`, `MoveCost.setBase*`, armor and fatal wounds, fire, spawning counters by faction (left unbound: the reference cannot call them, `UnitFaction` has no script type), spawn unit setters, `setMovementType`, `makeVisible`, `disableIndicators`, the editable getters and inventory loops, `setTag`), `BattleItem::ScriptRegister`'s (ammunition, fuse, medikit quantities, `InventoryMoveCost`, owners, `setTag`), `Tile::makeDiscovered` (the player's discovery, D2), each write marking the battle changed; battle tags of the `RuleList` type read and written (`OxceBattleSave.UnsupportedTagType` retires). Reference: `BattleUnit.cpp`, `BattleItem.cpp`, `Tile.cpp` (`ScriptRegister`), `Script.h` (`ScriptValues`), `Mod.cpp` (`ModScriptGlobal::loadRuleList`). If it passes one worker (95 setters), the `RuleList` tags and the item and tile bindings move to S2b, and the plan records the split | each setter against the reference's clamp at, under and over its limits; a script's write saved and reloaded; a `RuleList` tag round trip; the coverage test for the three receivers finding none unbound |
| S3 | Write side, the battle game and the soldier: `SavedBattleGame::ScriptRegister`'s editable bindings (`randomChance` and `randomRange` from the battle's stream, `flashMessage` and `flashLongMessage` as events with the audience ADR 0045 records, `getTile`, the unit and item loops by faction, `setAlienItemLevel`, `setReinforcementsItemLevel`, `tryConcealUnit`, `setTag`), `GeoscapeGame` (`getRandomState`, the country loop, `setTag`), `Country.setTag`, `RandomState` (`randomChance`, `randomRange`, `randomRangeSymmetric`), `RuleDamageType.getRandomDamage`, `GeoscapeSoldier` (statistics, health and mana missing, wound recovery, `setTag`) with the soldier's own tags as typed and saved campaign state, `RuleMod` and `RuleSkill` `setTag`, and `RuleMod`'s sound and sprite offsets from the load order. `battle.visibility-script-binding-unsupported` retires. Reference: `SavedBattleGame.cpp`, `SavedGame.cpp`, `Country.cpp`, `Soldier.cpp`, `Mod.cpp` (`ScriptRegister`, the offsets), `RNG.cpp`, `RuleDamageType.cpp` | the random draws' stream position; a message event and its audience; a soldier tag saved, reloaded and read by a visibility script; a sprite offset per mod; the coverage test for these receivers |
| S4 | The const combat hooks bound: `reactionUnitAction`, `reactionUnitReaction` and `reactionWeaponAction` (with `origTarg`, `skillRules` and `moveUpDown`'s move type, which reach them as null or normal today), `aiCalculateTargetWeight`, `awardExperience`, `tryMeleeAttackItem` and `tryMeleeAttackUnit`, `tryPsiAttackItem` and `tryPsiAttackUnit` (the native roll moved into the default item script's place; the `RandomState` they get is the battle's stream, recorded in ADR 0045, D7); their parsers leave `CombatScriptRefusal`'s lists. Reference: `TileEngine.cpp` (`:3308-3326`, `:3557`, `:5162-5169`, `:5329-5336`), `AIModule.cpp:2996`, `BattleItem.cpp` and `BattleUnit.cpp` (the parsers and default scripts) | a synthetic mod's script changing each hook's outcome under scripted draws; a reaction's original target and move type read by a script; a psi item script replacing the default roll; no change with no script |
| S5 | Stat bonus and recovery scripts: the eight bonus parsers (`damageBonus`, `meleeBonus`, `accuracyMultiplier`, `meleeMultiplier`, `throwMultiplier`, `closeQuartersMultiplier`, `psiDefence`, `meleeDodge`) where the native coefficient form is read, with their global events, the flare's power bonus included; the six armor and six soldier bonus recovery parsers in `updateUnitStats`, `recoverTimeUnits` (mind control) and `hasNegativeHealthRegen`; the coefficient scaling compared (branch 5 S1's note: one multiplication by 1,000,000 where the reference multiplies twice by 1000); `battle.stat-bonus-script-unsupported` and `battle.turn-recovery-script-unsupported` retire. Reference: `RuleStatBonus.cpp` (`:566`, `:580`), `RuleSoldierBonus.cpp`, `Armor.cpp`, `BattleUnit.cpp` (`:2188-2192`, `:3103-3133`) | a scripted damage bonus and accuracy multiplier; a global event over a coefficient bonus; a scripted recovery of each kind; a negative scripted health regeneration and the murderer rule; the scaling at its rounding edge |
| S6 | The hit family: `hitUnit`, `damageUnit` and `damageSpecialUnit` with their ammunition forms in `BattleUnit::damage`, with the writable inputs (unit, damage item, weapon, attacker, battle, skill rules) and every output (the damage, part and side; the nine damage values; the special effects); ADR 0041's side reset (5, not `SIDE_MAX` 9) checked against a script that answers 5 to 8; the hit parsers bind no `RandomState` (ADR 0045); their parsers leave the gate. Reference: `BattleUnit.cpp:1837-2104` | each hook changing a hit; the ammunition script before the armor's; a script that writes a unit during the hit (health, stun, fire); a transformation and a self-destruction from the special script; a scripted battle saved and reloaded at the next player turn |
| S7 | `healUnit` and `skillUseUnit` bound (writable); `battle.combat-script-unsupported` retires with `CombatScriptRefusal` and the plumbing only it used. Reference: `TileEngine.cpp` (`medikitUse` `:5421-5435`, `skillUse` `:5531-5534`), `BattleUnit.cpp` (the parsers) | a scripted heal changing each recovery; a skill script stopping and continuing its action and spending its cost now or later; a Rosigma skill compiled and run (private, skipping) |
| S8 | The new-turn family: `newTurnUnit` and `newTurnItem` in `newTurnUpdateScripts` (units, then items, with the turn and side) at `startFirstTurn` and every side's end of turn, with what follows them in the reference (the casualty check of the end of turn); `battle.new-turn-script-unsupported` retires at the briefing, the first turn and `EndTurn`. Reference: `SavedBattleGame.cpp` (`newTurnUpdateScripts` `:1256`, `startFirstTurn` `:1250`, `endTurn` `:1638`), `BattlescapeGame.cpp` (`endTurn`) | a unit script at the first turn and at each side's turn; an item script on the ground and in an inventory; a script that takes a unit out and its casualty; a scripted battle reloaded at a player turn continuing alike |
| S9 | The creation scripts: `initUnit`'s `createUnit` and `applySoldierBonuses` and `initItem`'s `createItem` at every reference caller, each of which has its own path in the port: the generator's X-COM, vehicle, alien and civilian deployment, the craft's inventory tile, the map blocks' and random items, the alien fuel and the next stage's corpses; `createItemForUnit` and `createItemForTile`; the special built-in weapons (`setSpecialWeapon` through `createItemForUnitSpecialBuiltin`, at `initUnit` and at a next stage's armor change); `spawnNewUnit`, `spawnNewItem`, the death trap's item; `convertUnit` (in battle and in the debriefing); the corpses at a death and in the debriefing; the pre-battle inventory's armor change; the reinforcements; with the battle's turn, in the generator's draw order. `battle.creation-script-unsupported` retires. Reference: `SavedBattleGame.cpp` (`initUnit` `:1949`, `initItem` `:2014`, `createItemForUnit` `:2027`, `createItemForUnitSpecialBuiltin` `:2051`, `createItemForTile` `:2068-2088`, `convertUnit` `:2143`), `BattleUnit.cpp:5844` (`setSpecialWeapon`), `BattlescapeGenerator.cpp` (`:285`, `:578`, `:1250-1301`, `:1496`, `:1535-1835`, `:2280-2359`, `:2579`, `:2720`), `BattlescapeGame.cpp` (`:2380`, `:2443`, `:3269`), `UnitDieBState.cpp:355`, `DebriefingState.cpp` (`:1269`, `:1551`), `InventoryState.cpp:496`, `NextTurnState.cpp:921`, `RuleSoldierBonus.cpp` | a created unit's and item's script at generation, at a spawn, at a conversion, in a wave and at a next stage; a corpse's `createItem` at a death and in the debriefing; a special built-in weapon's and the death trap's item's script; a soldier bonus script; the generation's draws in order with a script that draws |
| S10 | `returnFromMissionUnit` in `postMissionProcedures` (the soldier, `StatAdjustment`'s difference and old values, the outputs) and the debriefing's reserved craft equipment (`setCraftAndMoveEquipment` and `autoMoveEquipment` for the wounded with `oxceAlternateCraftEquipmentManagement`; plan change, accepted by the maintainer on 2026-12-06; the reserved list derived, no saved state added); `battle.return-from-mission-script-unsupported` retires at the briefing, the end of turn, the abort and the debriefing, `battle.debriefing-unsupported` loses the equipment reason, and ADR 0044's entry for it is amended to point at the port; the port's fixed pass (`CampaignOptions.WithFixedUserOptions`) drops the six keys the reference's fixed pass drops (`Mod.cpp:2464-2469`), so a mod cannot fix `oxceAlternateCraftEquipmentManagement` (no corpus mod fixes any of the six). Reference: `BattleUnit.cpp` (`postMissionProcedures` `:4411-4506`), `ModScript.h` (`ReturnFromMissionUnitParser`), `Soldier.cpp` (`autoMoveEquipment` `:491-545`, `setCraftAndMoveEquipment` `:569-590`), `Craft.cpp` (`getSoldierItems` `:638`, `calculateTotalSoldierEquipment` `:665`), `DebriefingState.cpp:927`, `Mod.cpp:2461-2479` | a script changing a returning soldier's growth and recovery; the aliens' crash with a bound script; a wounded soldier's reserved equipment moved; the debriefed save reloaded like a never-saved control; a mod fixing `oxceAlternateCraftEquipmentManagement` (and each of the other five keys) leaving a new campaign's and a loaded save's value unchanged |
| S11 | Rosigma: the first acceptance scenario closed (`early/Early.sav` to its terror landing at tick 6290, the battle played to an outcome, `FinishBattle`, the statistics, diaries, research and score, on to the next monthly report, saved and reloaded on both sides of the battle); the three Rosigma battles and the Rosigma active-battle saves played and finished (they are no longer "not finishable"); branch 7's corpus runs with `oxceAlternateCraftEquipmentManagement` on again (`WithoutAlternateEquipment` removed, the artifacts' Phase 8 equipment reason gone); a named restriction that stops a run between the battle and the report is recorded here, and the run is completed by that restriction's family slice (S13–S18); the coverage test finding no battle binding unbound and no script refusal in the code; on the largest map, the timings the earlier branches left (the field of view at a load with the visibility script, attacks and explosions, the AI turn) and each script family's cost in the performance baselines. Reference: none new | none beyond acceptance |
| S12 | Shadow promotion, the mechanism: the preflight's unproven mark, the promoted tick on a shadow, adoption of capability, random and notification state, the typed unsupported exception, ADR 0035's "Promotion" section; adoption measured on the largest staged saves; the 136 strings triaged (misfiled ones reclassified with generator overrides) and the family list of S13–S18 fixed. No forecast is deleted yet. Reference: `GeoscapeState.cpp` (the time handlers) | a test-only restriction promoted, adopted, saved and reloaded like a never-saved control; a promoted tick whose shadow meets an unsupported case refused with nothing changed and the stream put back; the adoption cost recorded |
| S13 | Promotion, the strategic scripts: the detection (`detectUfoFromBase`, `detectUfoFromCraft`), price (`sellCostItem`, `buyCostItem`) and country (`newMonthCountry`) scripts run under promotion with the reference's error rule; the price scripts in the purchase and sale commands with the same rule before the command's first change; the step bound refusing a command and throwing the typed unsupported exception in a promoted tick (ADR 0045); their missing strategic bindings ported; their safety forecasts deleted with their variant tests. Reference: `Base.cpp:567-570`, `Craft.cpp:1215-1218`, `RuleItem.cpp:970`, `:999`, `Country.cpp:233-235`, the `ScriptRegister` of their inputs | a script with an unbounded loop and a zero divisor running as the reference; a price script in a purchase and a sale command; a tick and a command meeting the step bound, refused with nothing changed; each formerly unsupported binding; a reload like a never-saved control |
| S14 | Promotion, production and stocks (decided in S14, ADR 0035 "Promotion": the forecasts stay for what they bound exactly and their unproven cases become one mark, so "deleted" below means those cases): the production stock, craft and staffing forecasts and the retargeting inputs (ammunition, fuel and material forecasts, and S13's scripted-sale accounting forecast, which the UFO retargeting forecast refuses) deleted, the random-production sale caller of `getSellCostAdjusted` (`ProductionCompleteState.cpp:215-240`) ported with the production, execution checked exact. Reference: S12's list (`GeoscapeState::time1Hour`, `time1Day`, `Base`'s production and `Craft`'s refuel and rearm) | each former restriction reached by a synthetic tick and completed |
| S15 | Promotion, UFOs, missions and waves: world simulation of wave spawns, UFO destinations and states, mission links and scripts, newborn escorts and leaders, craft removal and hunting forecasts. Reference: S12's list (`AlienMission`, `Ufo`, `GeoscapeState::time5Seconds`, `time30Minutes`) | as S14 |
| S16 | Promotion, mission sites, objective and operation bases, markers: site spawning, expiry and research forecasts, marker namespaces and counters, latitude domains, ambiguous identities. Reference: S12's list (`AlienMission::spawnMissionSite`, `spawnAlienBase`, `MissionSite`) | as S14 |
| S17 | Promotion, alien bases and retaliation: alien base generation, hunting, monthly upgrades, self-destruction and cleanup, retaliation spawning, country activity forecasts. Reference: S12's list (`AlienBase`, `GeoscapeState::time1Day`, `time1Month`) | as S14 |
| S18 | Promotion, the remainder: logistics, servicing, recruitment, transformations, arc research, events, monthly context and script selection (airborne transfers moved to S18b). Reference: S12's list | each remaining restriction reached and completed |
| S18a1 | The user options, the catalog and the store (the decision above; maintainer, 2026-12-06): the user options as host state (every option the reference registers, 382 of them, 300 with a category, as text with its key, type and desktop Windows default, and `oxceRecommendedOptionsWereSet`) with a store the host gives them to (the app's file in the user folder, in memory in tests); ADR 0046 (user options) created; a public oracle of the reference's option catalog captured by an excerpt probe (`capture-user-options-reference.ps1`, compiled for desktop Windows: the `#else` of `__MOBILE__` and the `_WIN32` branches). No reader changes yet. About 650 lines (the catalog table about 300). Reference: `Options.cpp` (the catalog `:150-500`, the platform branches `:153-267`, `:372`, `save`), `OptionInfo.cpp` (`load` `:124`, `save`) | the catalog against the oracle (every key, type, default and category); the store's round trip through the file and in memory; an unknown key in the file ignored and a malformed value read as `OptionInfo::load` reads it |
| S18a2 | The recommended user options at the first load (the decision above; maintainer, 2026-12-06): `recommendedUserOptions` read and merged as `fixedUserOptions` are, carried by the compiled content cache (format bump); the first load's application under the flag (`maximizeInfoScreens` and `oxceModValidationLevel` dropped, key bindings and uncategorized options skipped, the store saved), then the fixed options over it with the same category filter and the fixed pass's six removed keys dropped (S10's list), the store saved again so a fixed value persists after its mod is removed, as `Mod.cpp:2478` does; a new campaign's and every battle's options read from the user options (`CampaignFactory` and the four battle sites: `BattleGenerator.cs:48`, `BattleStatePersistence.cs:344`, `CampaignBattles.cs:63`, `BattleFirstTurn.FixedOptionRefusal`; a loaded save keeps its recorded campaign options with the fixed ones over them); `BattleOptions.UnportedFixed` checked on the applied options (FMPE's battles refused with `battle.fixed-option-unsupported` until Phase 8); ADR 0046's first-load section; the probe's oracle extended with the first-load block. About 550 lines. Reference: `Mod.cpp` (`:2443-2479`, `:3410-3411`, `loadUnorderedNamesToNames` `:2031`), `Options.cpp` (`resetDefault` `:687`, `save`), `OptionInfo.cpp` (`load` `:124`), `OptionsDefaultsState.cpp:93` | a first load applying a mod's recommended options once, a second load and a later mod not applying them, the defaults clearing the flag; the recommended pass's two dropped keys, a key binding, an uncategorized option and an unknown key ignored; a mod recommending `oxceAlternateCraftEquipmentManagement` applying it where fixing it does not; two mods' maps merged in load order; a fixed option winning over a recommended one and still in the store after its mod is removed; a new campaign and a battle reading the applied values; a loaded save keeping its options; FMPE's first load (private, skipping) turning on its options and its battle refused with the reason; the cache round trip |
| S18a3 | The user folder chosen at launch (maintainer, 2026-12-08, replacing S18a2's fixed `%LOCALAPPDATA%/oxce-bai-cs`): `options.cfg` and the saves live in the first usable of the application folder's `user` subfolder (portable; the maintainer's later decision, S18a4), the per-user data folder's `oxce-bai-cs` subfolder and `~/.oxce-bai-cs`, an existing folder winning (S18a3 first tested `options.cfg` for the application folder) and an unwritable candidate skipped, `--user-folder=` forcing one; `UserFolderResolver` over an `IUserFolderFileSystem`, the app's options and saves using it; ADR 0046's user folder section. About 300 lines. Reference: `Options.cpp` (`setFolders` `:1222`, `loadArgs` `:748`), `CrossPlatform.cpp` (`findUserFolders` `:359`) | the priority order, an existing file winning, an unwritable candidate skipped, the launch argument override, the home subfolder never the bare home, with a fake file system; the physical file system on a temporary folder |
| S18a4 | The portable user folder is the `user` subfolder of the application folder (maintainer, 2026-12-08, settling S18a3's open question): `UserFolderResolver`'s first candidate is `<application folder>/user` (the reference's `user/` next to the binary, `CrossPlatform.cpp:372`), tested by its existence like the other candidates; the "`options.cfg` present" rule for the application folder goes; ADR 0046 and the app's usage text follow. About 30 lines. Reference: `CrossPlatform.cpp` (`findUserFolders` `:359`), `Options.cpp` (`setFolders` `:1222`) | the candidate list with the `user` subfolder, an existing `user` folder winning over later candidates, an application folder holding `options.cfg` but no `user` folder no longer counting as existing, a new installation creating `user` |
| S18b | Airborne craft transfers (the decision above): `canTransferCraftsWhileAirborne` a campaign and user option (saved, read from a reference save's options, taken by a new campaign from the user options, a mod's fixed value over both); the transfer screen's airborne craft with the fuel check and no transfer cost, the transfer moving the craft to the destination base (heading there only at the fuel limit or when already returning), the destination screen's transfer of a single craft with its pilots (its refusals: no free hangar, quarters for the crew, store space with `storageLimitsEnforced`, fuel to reach the base; its effects: the crew's psi training and training stopped, `setReturnToTrainingWhenHealed` for a soldier in training, the craft `STR_OUT` and its low-fuel flag); with the option off a player refusal as the reference's, so the named restriction goes and the inventory's restriction class is left with no Phase 7 owner. About 450 lines. Reference: `TransferItemsState.cpp` (`:171`, `:554-640` `completeTransfer`, `:974`, `:1059`), `ConfirmDestinationState.cpp` (`:69`, `btnTransferClick` `:425-493`), `Craft.cpp` (`getFuelLimit`, `returnToBase`, `setBase`) | an airborne craft transferred with the option on (its interception window following it), refused with it off and refused without the fuel to reach the base; the free cost; a wing refused; a craft with no pilot on board refused at the destination screen; each of the destination screen's four refusals (hangar, quarters, stores with and without `storageLimitsEnforced`, fuel); the crew moved with psi training and training stopped and a soldier in training marked to return when healed; the craft out and flagged low on fuel at the limit; the option from FMPE's first load (S18a2) and from a reference save; a transferred craft saved and reloaded like a never-saved control |
| S19a | The reference battle oracle, the build and the battle record (the decision above; maintainer, 2026-12-06): `tools/capture-battle-oracle-reference.ps1` (the pinned commit, the reference's sources but `main.cpp` compiled out of tree into `artifacts/reference-battle-oracle/` with its `deps/` and `libs/`, the objects reused, the run with SDL's dummy drivers on the staged private installation and a temporary user folder); the harness `fixtures/reference-probes/battle/battle_oracle_probe.cpp` (`Options::init`, `Game`, `loadMods`, `SavedGame::load`, `BattlescapeState` built and initialised, the scenario file with its options written into the temporary `options.cfg` (the save's `options` snapshot, `oxceRecommendedOptionsWereSet`, the named presentation overrides) and the same options given to the port's user option store, its own loop over the state stack read through an explicit-instantiation member pointer to `Game::_states`, `NextTurnState` closed through `close` and the debriefing's pushed states popped and recorded, an unknown state on top stopping the capture, the battle record, the options after the load for S18a2); the private oracle manifest (commit, input hashes) under `fixtures/private/manifests/`, read by `LoadVerifiedManifest`, `VerifiedExpectedPath` and `ReadVerifiedExpected` extended with a private root that skips when absent (no second reader), and AGENTS.md's test conventions updated to say so; the known-disagreement list and its test; the port's battle record from its host queries and the comparison with the masks; the record captured and compared for the eight corpus battle saves. About 800 lines (harness 350, script 200, port 250); the risks it names first: the MSVC build (the Docker MinGW fallback) and a state that needs a display; fixes beyond about 300 lines go to a follow-up slice (the disagreement rule). Reference: `Game.cpp` (`Game::Game`, `run`, `pushState`, `popState`, `loadMods`), `Game.h:46-51`, `NextTurnState.cpp:310-316`, `SavedGame.cpp:895-899` (the options snapshot), `Options.cpp` (`init`), `SavedGame.cpp` (`load`, `save`), `BattlescapeState.cpp` (constructor, `init`, `think`), `SavedBattleGame.cpp` (`load`, the unit and item lists), `TileEngine.cpp` (`calculateFOV`, `calculateLighting`) | the reader refusing an oracle whose input hash changed, and skipping when the private manifest is absent; the scenario's options equal to the save's snapshot, and a save whose snapshot differs from the defaults in a campaign and a battle option (Rosigma's `oxceAlternateCraftEquipmentManagement`) played with it on both sides; a known disagreement that no longer disagrees failing the test; the record of a corpus battle save equal to the port's after the masks (private, skipping); a mask rule failing when it hides a field no draw decides |
| S19a2 | The oracle's known disagreement from S19a: `units.sees` of `vanilla-tftd/battlescape 2.sav` (the hostile unit 1000014 sees the civilian 1000027 in the reference and the port's list is empty), diagnosed with the harness and fixed in the port's sight (`TileEngine::visible`), the known-disagreement list emptied of it. Added by S19a (the disagreement rule). Under 800 lines | the record of that save equal to the oracle without the entry; the sight rule's own unit test |
| S19b | (Delivered 2026-12-09 without the aim at targets, which is S19b2: the panel's buttons, the reachable tiles with costs, the previewed paths with their marker colours, both menus; units by ID; the port's record from the internal cores `LegalActions`, `ReachableOf`, `PathPreview`, `AimMenu` and `SkillMenu`, with paths to targets from the unit's own reach plus the first hostile's tile.) The oracle, legal actions: the harness's record for each player unit in selection order (`selectNextPlayerUnit`): the reachable tiles with their cost (`findReachablePathFindingNodes`), the paths to targets (`calculate`, `previewPath`'s time units and energy), kneel and up and down (`validateUpDown`), the action menu of each hand (`ActionMenuState`), the skill menu (`SkillMenuState`), the aim's accuracy and cost at the scenario's targets; compared for the corpus battle saves. About 800 lines. Reference: `Pathfinding.cpp` (`:91`, `:1169`, `:1219`, `:1503`, `:1524`), `ActionMenuState.cpp` (`:59`, `:220`), `SkillMenuState.cpp` (`:46`, `:118`), `SavedBattleGame.cpp` (`selectNextPlayerUnit`), `BattleUnit.cpp` (`getFiringAccuracy`), `BattleItem.cpp` and `RuleItem.cpp` (the action costs) | the legal actions of every player unit of the corpus battle saves equal to the reference's (private, skipping); a disagreement fixed in the port with its own regression test, or entered in the known-disagreement list with its follow-up slice |
| S19b2 | (Delivered 2026-12-09 as the classic cursor only, cut by the 800-line bound.) The oracle, the aim at targets with the classic accuracy: the harness's number the cursor of `Map::drawTerrain` shows (`:1409-1504`) for each shot and throw of each hand at the first hostile unit's tile, the first visible one's, two tiles of the unit's reach and the farthest corner, and the port's `AimAt` behind `QueryAim`, compared on the three Rosigma saves (classic accuracy; `TileEngine.cpp:2987-3025` is `getSpottingUnits`, S19c's) | the aim of every player unit's hand weapon at those targets equal to the reference's on the saves that play the classic accuracy; the five vanilla saves record the realistic cursor and no aim |
| S19b3 | (Delivered 2026-12-09.) The oracle, the realistic cursor: the harness's mirror of the cursor's realistic branch (`Map.cpp:1506-1700`: `checkVoxelExposure`, the origin choice, `Mod::AccuracyModConfig`, the sniper bonus; about 470 lines by estimate) and the port's cursor, for the five vanilla saves | the realistic cursor of every player unit's hand weapon at the targets equal to the reference's; each part of the port's cursor has its own unit test |
| S19b4 | (Delivered 2026-12-09 as the shot's half only, cut by the 800-line bound.) The readers of `battleRealisticAccuracy` and `oxceEnableOffCentreShooting` that a shot reaches: `Projectile.cpp:48-293,801-1040` (`applyAccuracyRealistic`, `shotNeedsProtection`, `calculateMissingTrajectoryRA`), `ProjectileFlyBState.cpp:331-376` (the target voxel and the left and right origins), `checkVoxelExposure`'s covered voxels; the spray exception of `Map.cpp:1534` is the shot's own (`SprayTargeting`) | the shot under both options follows the reference's rules; each branch has its own unit test (the refusal stays, S19b5 retires it) |
| S19b5 | (Delivered 2026-12-09, with the aim cursor's spray exception added to its scope; see the status record's "S19b5".) The rest of the readers of the two options and the refusal's retirement: the AI's reads (`AIModule.cpp:3582,3861,3969,4519,5334,5359,7178`, and the callers of `BattleSight.OriginVoxel(actor, ...)` that must pass `arcing`), `TileEngine.cpp:1684,1914,2987-3025` (`getSpottingUnits`) unless S19c takes it, retiring `battle.fixed-option-unsupported` for the two options; about 400 lines by estimate | a battle played under both options no longer refused; each reader has its own unit test; the oracle comparison runs under the five vanilla saves' own options |
| S19c | (Delivered in part 2026-12-09, see the status record's "S19c": the steps kneel, turn, walk, up or down and the end of the turn, the field of view record and the load-panic mask, no known disagreement; the door, priming, reserve and the reference save after each step are left.) The oracle, rule-driven transitions (every command's reaction fire reaches `getSpottingUnits`, whose reads of the accuracy options S19b5 ported; a reaction-fire casualty reaches `autoEndBattle`, called only from `UnitDieBState` and a psionic capture: ported here or by the first slice to reach it, S19d at the latest): the scenario's deterministic commands in the harness (a walk with its move type through `getCurrentAction` and `UnitWalkBState`, a turn, kneel, `moveUpDown`, a door, priming, reserve, `requestEndTurn` through the hostile turn and `NextTurnState`), the state loop run until `isBusy` is false (`NextTurnState` closed through `close` whatever its message, `skipNextTurnScreen` in the harness's options), the battle record and a reference save after each; the port's same commands through the host; the hostile turn compared by its invariants (turn and side order, the recovery of the units no event touched, no unit gained or lost but by a recorded event). About 800 lines. Reference: `BattlescapeGame.cpp` (`think`, `handleState`, `statePushBack`, `primaryAction`, `moveUpDown`, `requestEndTurn`, `endTurn`), `UnitWalkBState.cpp`, `UnitTurnBState.cpp`, `NextTurnState.cpp`, `SavedBattleGame.cpp` (`endTurn`) | each command's record equal to the reference's on the corpus battle saves (private, skipping); a reloaded reference save after the commands equal to the port's after the masks |
| S19d | (Delivered in part 2026-12-10, see the status record's "S19d": the abort and the forced win of the eight saves through the debriefing and the campaign after the OK button, no known disagreement; the reference save after the debriefing is left to S19g.) The oracle, the debriefing: from the same state, an abort and the forced win the decision above defines (each hostile unit in play killed by the player, `instaKill` and `killedBy` in the harness, the port's `BattleAcceptanceFinish.ForceWin` moved out of `BattleMultiStageAcceptanceTests.WinTheStage` with health 0, then the player's end of turn; none for a battle where killing the hostiles is not enough), through `finishBattle`, `DebriefingState::init` and `btnOkClick` (the states it pushes popped and recorded); the record of the report's rows, the mission statistics, the recovered items in the base, the soldiers' missions, kills and deaths, the dead soldiers, the score and the funds, with the stat gains masked; the reference save after the debriefing; the port's `FinishBattle` and its save compared. About 700 lines. Reference: `BattlescapeState.cpp:3537` (`finishBattle`), `DebriefingState.cpp` (`:394`, `:877`, the pushed states `:895-921`, `prepareDebriefing` `:1002`, `success` `:1041-1042`), `NextTurnState.cpp:549-552`, `BattleUnit.cpp` (`instaKill` `:5077`, `killedBy`), `BattleUnit.cpp` (`postMissionProcedures`), `SavedGame.cpp` (`save`) | the abort and the win of every corpus battle save equal to the reference's after the masks (private, skipping); the shared forced win recording the win at the end of turn in the multi-stage test it came from |
| S19g | (Delivered in part 2026-12-10, see the status record's "S19g": the priming, aimed shot reserve and kneel reserve steps and the items' fuse, no known disagreement; the rest is S19h.) The oracle's leftovers: S19c's door, priming and reserve steps, the reference save after each step and after the debriefing, and `battleAutoEnd` (a scenario step that kills or knocks out a unit of the player's side, which retires the refusal and the capture's override). Reference: `BattlescapeGame.cpp` (`autoEndBattle`), `UnitDieBState.cpp:227-230`, `TileEngine.cpp:5290-5294`, `SavedGame.cpp` (`save`) | the new steps' records equal to the reference's after the masks (private, skipping) |
| S19h | (Delivered in part 2026-12-10, see the status record's "S19h": the door step and the closed door count, no known disagreement, one opened door in the corpus (opened by the walk step, the door step crosses none); the rest is S19i.) The oracle's leftovers, the rest: the door step, the reference save after each step and after the debriefing, and `battleAutoEnd` (S19g's list without the steps it delivered). | the new steps' records equal to the reference's after the masks (private, skipping) |
| S19i | (Delivered in part 2026-12-11, see the status record's "S19i": the reference's own save after the loaded state, each step and the debriefing's OK button compared with the port's as YAML trees on all eight saves, with every mask named with its cause; the rest is S19j.) The oracle's leftovers, the rest: the reference save after each step and after the debriefing, and `battleAutoEnd`. |
| S19j | The oracle's leftovers, the last: `battleAutoEnd` (a casualty of the player's side played on both sides: the deferred end of the turn and `_allEnemiesNeutralized`), and the retirement of its refusal and of the capture's `battleAutoEnd: false` override. | the case's record equal to the reference's after the masks (private, skipping) | the new steps' records equal to the reference's after the masks (private, skipping) |
| S19f2 | S19f's leftovers (delivered 2026-12-12, see the status record's "S19f2"): the Cyberdisc realistic aim disagreement (`BattleOracleTests.KnownDisagreements`, now empty), the finals' later stages (`nextStage`) generated and compared, the last stage's forced win destroying the objectives and the campaign's ending, the alien base's id counter and the no-save branch's test. Reference: `BattlescapeGenerator.cpp:237-769`, `NextTurnState.cpp:549`, `BattlescapeState.cpp:3601-3677`, `Map.cpp:1546-1594`, `TileEngine.cpp:2134-2330`. The acceptance play of the alien bases and finals (a staged class each) is moved to Phase 8 by the maintainer's decision (2026-12-12; `docs/implementation-plan.md`'s Phase 8 deliverables), because the oracle already reloads these deployments; the oracle stops growing at its current set. | the oracle (the acceptance play is Phase 8's) |
| S19k | (Delivered 2026-12-12, see the status record's "S19k": `OXCE_ORACLE` selects the rows, the trait `Category=BattleOracle`, the first 20 differing paths.) Make the oracle cheap to run (maintainer's decision, 2026-12-12): one deployment's comparison at a time, short failure output (the first N differing paths, not whole trees), and the oracle tests in their own category or trait, so that `verify.py` still runs them and a worker's routine run can leave them out. | the oracle tests unchanged in what they compare |
| S19e | Representative deployments, UFO, terror, base defense and custom (the decision above): each generated by the port under a fixed seed, completed on the corpus, saved and reloaded before, during and after the battle; its first-turn save loaded by the harness and the S19a–S19d records captured and pinned; the harness's generation entry (the caller's setup inserted without its window: `ConfirmLandingState::btnYesClick` for the landings, `GeoscapeState`'s base defense, then `BattlescapeGenerator::run` after `RNG::setSeed` from the pre-battle campaign save) and the port's load of its battle compared with the drawn fields masked; a port-written save the reference cannot load fixed in the save writer, under the disagreement rule's bound; the costs in the performance baselines. About 800 lines. Reference: `ConfirmLandingState.cpp:243-305` (`btnYesClick`: the mission type, craft, UFO with its custom and underwater deployments, mission site, race, texture and shade), `GeoscapeState.cpp:3696-3708` (the base defense), `BattlescapeGenerator.cpp` (`run` `:774`), `RNG.cpp` (`setSeed`), `SavedGame.cpp` (`load`) | none beyond acceptance and the oracle |
| S19f | (Delivered in part 2026-12-12, see the status record's "S19f": the underwater landing, the alien bases and the finals' first stage generated, compared and saved; the rest was S19f2's) Representative deployments, alien base, final and underwater: the staged alien base assaults (vanilla and TFTD), Cydonia from `STR_MARS_CYDONIA_LANDING` on its own maps and T'leth (the final stage's forced win, which also destroys the objectives), TFTD's sunk UFO landing (S19e compares TFTD's base defense); each completed, saved, reloaded and compared with the oracle as in S19e. About 700 lines. Reference: `ConfirmLandingState.cpp:292-300` (the alien base's setup), `ConfirmCydoniaState.cpp:88-102` (the final destination's deployment, race and craft), `BattlescapeGenerator.cpp` (`nextStage` `:237`) | none beyond acceptance and the oracle |
| S19e2 | The generation entry of S19e's deployments (cut from S19e, 2026-12-11, which compared the port-written first-turn saves of eight deployments with the oracle): the harness generating each deployment from the pre-battle campaign save (`ConfirmLandingState::btnYesClick`, `GeoscapeState.cpp:3696-3708`, after `RNG::setSeed`), the port's generator compared with it with the drawn fields masked, and the crashed UFO (no seed tried leaves a live alien); the S19e leftovers it owns: the debriefing of Rosigma's `Middle.sav` campaign (the `customUfo` deployment), which the port refuses with `battle.debriefing-unsupported` because the mission research forecast (`CampaignResearchScorePreflight`, `ForecastLimits.Work`) counts more than its flat 1,000,000 steps (`DebriefingState::prepareDebriefing` has no such bound): the forecast's work accounting is changed so that campaign debriefs, `Debriefs` becomes true and the deployment's abort and win oracles are captured (the refusal's test `TheDebriefingOfRosigmasMiddleCampaignIsRefusedByTheMissionResearchForecastLimit` then goes); the costs of the deployments in the performance baselines; the deployments saved and reloaded before, during and after the battle (S19e saves only the first turn). About 800 lines. Reference: as S19e; `DebriefingState.cpp` (`prepareDebriefing`, `handleResearchUnlockedByMissions`) | none beyond acceptance and the oracle |
| S20 | (Delivered 2026-12-12: [Phase 7 status](phase-7-status.md).) Phase 7 closure (the decision above): `docs/phase-7-status.md` with the oracle's agreement as the evidence for "scenario snapshots agree", the regenerated refusal inventory with every class's owners, the matrices, `implementation-plan.md`, `testing-strategy.md`, `fixtures/README.md`, AGENTS.md's documentation ownership and test conventions and this plan's status, every known-disagreement list empty, the full validation with the oracle recaptured at the pinned commit | none |
| — | Branch audit (`git diff main...HEAD`) | — |

Acceptance: every battle of branches 1–7's acceptance runs. The Rosigma ones are included: its generated battles and its
active-battle saves are played to their outcome or aborted after ten turns, then debriefed. The first acceptance scenario
closes on Rosigma `early/Early.sav`. A battle whose mods bind any tactical script runs it, so no battle is refused for a
script. No named restriction of the Phase 6 inventory is left with a Phase 7 owner. Each representative deployment of the
exit gate is completed on the corpus. The port's battle, legal-action, transition and debriefing records agree with the captured
reference oracle on every corpus battle save and every representative deployment, after the named masks and with no known
disagreement left (maintainer, 2026-12-06). The Phase 7 status record publishes the closure.

## Inherited refusals

The Phase 6 [refusal inventory](refusal-inventory.md) assigns two classes to Phase 7.

- **Tactical and battle boundaries (3).** "A confirmed landing waits for its battle" retires in branch 1 (S1); "Active
  tactical battle is preserved" in branch 2; "Crashed UFO battlescape transitions require tactical simulation" in
  branch 7 (S3), when a recovered crash site has a battle outcome.
- **Named restrictions (136 when this plan was written; 137 after branch 7 added two misfiled strings, one retired by S10; 98 after S12's triage
  moved 38 misfiled strings to their classes and gave the rest to S13-S18b, see the generator's `FAMILIES`, which the Phase 7 closure (S20) removed when it placed every sentence in a class by what it is: [Phase 7 status](phase-7-status.md#refusal-inventory)).** Most are strategic same-tick interactions that a forecast cannot prove (R3–R6 and
  the capability boundaries). They do not touch the battle. Branch 8 retires them by shadow promotion (ADR 0038):
  a tick whose preflight would stop on a named restriction runs on a shadow copy and the shadow's result is adopted
  if it completes, so the forecast and its variant tests can be deleted. Each retirement deletes its forecast in the
  same commit (audit D1, option 2). The remainder are unsupported script bindings, which the bindings work in
  branch 8 retires, and `canTransferCraftsWhileAirborne`, which branch 8 implements (S18b).

A restriction a branch cannot retire names its new owner in that branch's status record.

## Validation

- Unit tests per slice; compatibility tests for every reference-visible rule, with the C++ files cited.
- Fixed seeds and `FixedClock`; battle snapshots compare structure, legal actions and rule-driven transitions, never
  individual random outcomes or pixels.
- Private-corpus tests skip without `fixtures/private/`.
- After each slice: an independent audit of the slice, fixes before the next slice, status record updated.
