# Phase 7 status

Phase 7 (the playable battlescape, [plan](phase-7-plan.md), [ADR 0038](decisions/0038-battle-aggregate.md)) closes with
branch 8, battle scripts and the corpus ([status](battle-scripts-corpus-status.md), slice S20). This page records the
closure evidence against the exit gate, the refusal inventory with its owners, the intentional differences, and what
Phase 8 inherits. It claims no completion percentage. The branch audit of branch 8 updated it (the branch record's "Branch
audit").

## Outcome

A battle starts from the strategic deployment request Phase 6 persists (or from a loaded battle save), is generated from
the deployment's terrain, map scripts, routes, units and inventories, and is played through the same headless commands
and queries a client uses: the briefing and the pre-battle inventory, movement, sight, combat, reactions, morale, psi,
item uses and skills, the end of the turn with the environment and reinforcements, the classic and the brutal AI on a
worker off the frame loop, objectives, abort and `battleAutoEnd`, multi-stage missions, the final mission's ending, and
the debriefing with its campaign effects. Every tactical script family runs at its reference call site. A battle saves
and reloads at the player's turn, and the reference loads the battle saves the port writes. The battles are presented by
the indexed SDL battlescape client. The branches' records:

| Branch | Scope | Record |
|---|---|---|
| 1 | Battle generation | [battle generation status](battle-generation-status.md) |
| 2 | Battle saves | [battle save status](battle-save-status.md) |
| 3 | Session layer and battlescape UI | [battle session and UI status](battle-session-ui-status.md) |
| 4 | Movement, doors, falling, sight | [battle movement status](battle-movement-status.md) |
| 5 | Combat | [battle combat status](battle-combat-status.md) |
| 6 | Turns and AI | [battle turns and AI status](battle-turns-ai-status.md) |
| 7 | Outcome and debriefing | [battle outcome status](battle-outcome-status.md) |
| 8 | Scripts, the named restrictions, the corpus, the reference oracle, the closure | [battle scripts and corpus status](battle-scripts-corpus-status.md) |

## Exit gate

### Representative deployments completed under the corpus

The port generates thirteen deployments from the corpus campaigns under a fixed seed and writes each at its first player
turn (`PrivateBattleDeploymentSaveTests.Deployments`): the UFO farm landing; TFTD's island and port terror sites and
its sunk UFO landing (underwater); Rosigma's terror site and its `customUfo` landing (custom); the base defenses of UFO,
TFTD and Rosigma; the UFO and TFTD alien base assaults; Cydonia and T'leth (final), and, for its generation only, the
crashed UFO (every seed ends in the aliens' crash before a first turn). Each is completed on both sides of the oracle
(below): aborted and won through the debriefing and the campaign after its OK button, a final's win played on through
every later stage to the campaign's ending (Cydonia two stages, T'leth three). The landings, terror sites and base
defenses are also played to their outcome or for at most ten turns with a save and reload after each by the private acceptance classes
(`PrivateBattleGenerationTests` and its one-class-per-battle split; `EveryDeploymentWithAFirstTurnSaveIsReloadedByAnAcceptanceClass`
ties each deployment to its class). The alien bases and finals are generated, reloaded (`GenerateAll`) and compared with
the reference; their ten-turn acceptance play is a Phase 8 deliverable (maintainer, 2026-12-12; implementation plan,
Phase 8). The first acceptance scenario closes on Rosigma `early/Early.sav` (branch 8 S11).

### Scenario snapshots agree

Answered by the reference battle oracle (branch 8 S19a-S19k): a headless harness over the pinned reference
(`fixtures/reference-probes/battle/battle_oracle_probe.cpp`, built and run by `tools/capture-battle-oracle-reference.ps1`)
loads each save and records what the port's test helpers build from its host queries (`QueryLegalActions`,
`QueryReachable`, `QueryPath`, the aim and skill menus, `QueryAim`, the selection), after the same commands:

- **Saves:** the eight active-battle saves of the corpus (UFO, TFTD, Rosigma) and the thirteen port-written deployment
  saves: 21 first-turn oracles.
- **Records:** the battle record (units, items, sight), the legal actions (the panel's buttons, the reachable tiles with
  their costs, the previewed paths, both menus, the classic and realistic cursors at up to five targets per aimed
  action), the field of view, the rule-driven transitions (kneel, turn, walk, up or down, door, priming, the aimed-shot
  and kneel reserves, the end of the turn), the reference's own save after the load, after each step and after the
  debriefing (`SavedGame::save` against the port's writer, as YAML trees), the outcomes (abort and forced win of all
  21, `battleAutoEnd`'s autowin and autoloss of the eight corpus saves: 58 debriefing oracles) and the generation from
  the pre-battle campaign save (14 oracles, the crashed UFO's included, and each final's later stages).
- **Pinning:** 93 oracles under `fixtures/private/` (`manifests/battle-*.json`, `expected/battle-oracle/`), each with
  the reference commit `4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15` and the size and SHA-256 of the save, the scenario,
  the harness, the capture script and the staged installation's manifest; the tests read them through
  `ReadVerifiedExpected(..., privateOracle: true)`, which checks those hashes. At the closure every one of the 599
  pinned inputs matches its file, and the oracles were captured again at the pinned commit (see "Validation").
- **Agreement:** the 279 oracle rows pass on the recaptured set (the driver's verify of the S20 tree, see "Validation")
  with `BattleOracleTests.KnownDisagreements` empty, which
  `TheKnownDisagreementListIsEmptyAtThePhase7Closure` keeps empty. The comparisons found and fixed port defects along
  the way (among them the off-centre sight, the realistic cursor at an unseen 2x2 unit, the armor's self-destruct
  fallback, the alien base's id counter and the research forecast's work accounting; see S19a2 to S19f2).

**The mask rules.** Only what does not depend on a draw is compared (testing strategy, "Differential tests"); what a
draw or each side's own order decides is masked by a named rule, with its cause in the code that applies it:

- the load's panics (`BattleOracleTests.LoadPanics`, `BattleOracleSaveTests.PanicMasks`): a unit that panics at the
  load flees and drops its weapon by a draw, so its tile, facing, energy, sight and the dropped item are left out; the
  save masks reach the panicked units and the items they hold or held only (folded to `[panicked]`, branch audit
  C-M2), the tiles' data and the random seed;
- the transitions (`DifferingTransitions`): a unit the hostile turn or a reaction touched is compared by ID and rule
  only from the touch on, a hit's outcome and a stat gain are left out, and what a touch changes outside the touched
  units only where it reaches (branch audit C-M1): the other units' sight of the touched units, the items a touched
  unit held, after a fall the items one side lacks, the discovered tiles once a unit stood on another tile in the two
  sides, the selection of a touched unit or in a step where a unit fell; the end of the turn is compared by its invariants (the turn and side order, the recovery of the units no
  event touched, no unit gained or lost but by a recorded event);
- the outcomes (`BattleDebriefOracleTests`): the missing items as a set with the craft by number, a clip within one
  under `statisticalBulletConservation` (the clip roll, `DebriefingState.cpp:2097`), the soldiers' growth by the names
  that grew;
- the saves (`BattleOracleSaveTests.Masks`, `OutcomeMasks`, `StepMasks`, the port-only `oxcePort` keys and the keys
  omitted at another default): after a step, the touched units and the items they held by ID, the tiles once a unit
  fell or stood on another tile and after the end of the turn, the corpses and casualties' records once a unit fell,
  the base's soldiers at an end of the turn where a unit fell, the untouched units' spotting bookkeeping after a hostile
  turn (branch audit C-M2); the options snapshot, the craft link's position, the random seed after draws, the soldiers'
  growth and the drawn recruits, the stores (compared by the outcome record) and the two known save differences
  ([saves matrix](compatibility/saves.md): the craft's speed vector, the mission site's city);
- the generation (`BattleGenerationOracleTests.Differences`): the map's blocks, the places, the civilian kinds, the
  item sets' types, the hostile kinds of a race with random members and the aliens' stats and counts are each side's
  own stream; the map, the mission, every player unit with its stats and carried items, and X-COM's ground items
  with their counts are compared.

### Not covered

What the masks leave out is not compared: a draw's outcome anywhere (a hit, a panic's flight, a stat gain, the hostile
turn's moves and shots), the generator's draws (the two sides draw from their own streams; comparing them is not
planned), and so the cases only a draw reaches. The transitions are single steps from a loaded save; the forced win
kills the hostile units directly, so no oracle plays a battle to its outcome by the units' own actions (S11's first
open item is answered by the forced win only), and no Rosigma sample fires a blast, so an explosion's cost on the
largest map is unmeasured (S11's second). The acceptance's corpus has no grenade throw, burn, stun recovery or wave
(branch 6, "Known gaps"; synthetic tests stand in). The door step crosses no door on any save (the walk step opens the
corpus's one). The masks reach what their causes touch (branch audit C-M1, C-M2, narrowed after the closure and checked by a whole
oracle run, see "Validation"); what they still leave out field-wide is the random seed after a draw, the tiles' data once
a unit fell or stood elsewhere and after the end of the turn, the hostile turn's own bookkeeping (nodes, tags, the
tile count) and, after it, which hostile unit spotted each unit from where. The capture keeps its `battleAutoEnd: false` override for the steps and the other outcomes (S19j).
Earlier branches' named gaps stay open as recorded: branch 6's untested `CampaignSdlCommand` feed attach and second
player's replay ([battle turns status](battle-turns-ai-status.md#next), item 7) and branch 7's open Low findings
C-L5, X-L5, X-L6, X-L7 and RA-L3 ([battle outcome status](battle-outcome-status.md#next)).

## Costs

- The battle's commands and queries: [performance baselines](performance-baselines.md) from "Battle movement queries
  and field of view" (branch 4) to "The private acceptance battles, one class each" (branch 8), the generated
  deployments at their first player turn included. An AI turn costs 0.7 to 11 s in Release on the vanilla maps and
  30 to 86 s on Rosigma's 60x60x8 maps (the brutal AI's whole-map scoring; the scripts' share is about 20 ms); it runs
  on a worker with a frozen view (ADR 0043).
- The oracle: a capture of all 93 oracles takes about 11 minutes at the closure with the reference's objects reused (about
  20 under load or with a rebuild); the oracle's 279 test rows take 1 h 30 min in Debug, one deployment's rows about 3 minutes (`OXCE_ORACLE`, branch 8 S19k).

## Validation at the closure

- The pinned inputs of the 93 manifests match their files (599 hashes), and all 93 oracles were captured again at the
  pinned commit (2026-12-12, 16:27 to 16:37) (about 11 minutes, the reference's objects reused): the manifests and scenarios are unchanged. The
  earlier files were not kept (only their hashes, which all differ), so a difference from them is not shown; two
  consecutive new captures of `vanilla-ufo-battlescape-sav` differ only in the addresses the reference's save writer
  prints (`BattleUnit::save` writes `turnsSinceSpotted` and `turnsLeftSpottedForSnipers` once as an array's address,
  then as the value; the save comparison reads the value). The recaptured set's agreement is the 40 rows selected at
  S20 and the driver's verify below.
- `dotnet format --verify-no-changes`, `python tools/generate-code-map.py --check` and
  `python tools/generate-refusal-inventory.py --check` are clean, and the Windows SDL3 smoke
  (`tools/run-sdl-smoke.ps1`) passes.
- The driver's verify of the S20 tree (`65c261e5` with the S20 changes, committed as `9a5eb2db`; 2026-12-12, 37 min in
  Release, after the recapture) passed: the build, `dotnet format`, the code map and the inventory checks,
  `Oxce.UnitTests` 1046 of 1046, the slow private compatibility classes 30 of 30 and the other compatibility tests 6362
  of 6362 with the private corpus, none skipped; the four oracle classes ran 306 of them, the 279 oracle rows among
  them, all passed. The branch audit's own changes are verified by the driver's verify of its commit.
- The oracle masks narrowed by the branch audit (C-M1, C-M2): the whole `Category=BattleOracle` set in Release
  (`-e DOTNET_gcServer=1`, 13 min) passed 277 of 279; the two failures were the end of the turn's spotting bookkeeping of
  untouched units (`tftd-tleth.sav`, `ufo-farm-landing.sav`), a draw of the hostile turn, now masked by field after a
  hostile turn that touched a unit, and the save after each step then passed on all 21 saves. No disagreement was found:
  `KnownDisagreements` stays empty.

## Refusal inventory

`tools/generate-refusal-inventory.py` lists every reason sentence in `src/Oxce.Gameplay`, `src/Oxce.Savegames` and
`src/Oxce.Extensions` in the [refusal inventory](refusal-inventory.md), 1116 in all after the branch audit,
each in one class, by patterns with hand-reviewed overrides. The Phase 6 classes "Tactical and battle boundaries
(Phase 7)" (81) and "Named restrictions" (28, owned by branch 8 S13-S16) are gone: no sentence names a Phase 7 branch
as its owner.

| Class | Count | Disposition |
|---|---|---|
| Phase 8 boundaries | 9 | Phase 8: the options a mod fixes that the battle does not model (`battle.fixed-option-unsupported` and `battle.auto-combat-unsupported`, both gone since Phase 8 branch 4 S3 and S18), the craft deployment preview, the inventory screen's five flows and the alien mission wave whose newborn UFO the reference plays born crashed, with a negative shield capacity or a negative speed (ADR 0045, S15f; played since Phase 8 branch 6 S15). |
| Modal holds and the ended campaign | 13 | Reference behaviour: windows, a battle in progress and a confirmed landing stop the campaign; a faulted battle refuses until a save is loaded (ADR 0038). |
| Internal consistency checks | 84 | Not reachable refusals: invariants the code guarantees (a preflighted provider, a shadow that agrees, a battle state list that ends, a command that refuses before it changes anything, the strategic scripts' three "unsupported binding" guards now that every binding the parsers can call runs, ADR 0045, S13, the world mark functions' guard, and the script catalog's lookups by the port's own parser and input names). |
| Port work and range bounds | 262 | Deterministic limits on work, identities and values the reference leaves unbounded (map sizes among them, and a mission script's first wave delay the saved timer cannot hold, ADR 0045, S15f). |
| Player command refusals | 95 | Reference behaviour: the reference's states disable or refuse the same actions (the battle's stages, the inventory's moments, the saves only on X-COM's turn and from the first turn, ADR 0039 and ADR 0042). |
| Marks | 20 | (Gone since Phase 8 branch 6, with the forecasts: ADR 0058.) Not refusals: a tick the forecasts cannot prove runs on a shadow copy and is adopted (ADR 0035, "Promotion"), with interceptions open too since the branch audit (X-H2: the shadow copies them, no promotion guard is left); each has a test that completes and reloads (branch 8 S13-S17). Fifteen are the world's marks (`CampaignWorld.WorldMarkReasons`, the only reasons its mark functions take); five of those also refuse, with the same sentence, what the shadow's execution cannot run, as ADR 0045 decides (S15a, S15b, S15f). |
| Invalid content or save input | 633 | The reference throws, crashes or misbehaves: the corrupted battle save checks, the battle's missing content, and the ten named restrictions branch 8 decided as reference defects (ADR 0045: S13's null move destination, missing move cost, missing inventory role and random damage with a state, seven sentences; S15f's ambiguous mission source, unavailable mission script transition and regional leader follower). |

Of the 28 named restrictions S12 left to S13-S16, ten are marks since S20, five more are marks since the branch audit
(the world's marks that also refuse), three are internal consistency checks (the bindings) and ten are decided invalid
input; the five lower-case S17a signals are mark sentences now. The generator refuses a sentence in the mark class
that is not in its `MARKS` list and a `MARKS` entry no sentence has, and it reads `CampaignWorld.WorldMarkReasons` into
the mark class, so a new reason a world mark function takes needs a decision before the inventory is current; each
decided refusal's override cites its ADR 0045 section, which the generator checks the record holds. Refusal codes outside these sentences: the battlescape client's
Phase 8 screens (`battle.unit-stats-unsupported`, `battle.options-unsupported`, `battle.minimap-unsupported`, the
briefing again, the alien inventory, the wounded indicators, the Ufopaedia, the debriefing's Sell and Transfer, the
global containment window, an event's follow-ups and the reinforcement briefing) and the permanent
`battle.cancel-walk-unsupported` (ported since: Phase 8 branch 3 S18b and S19, the refusal removed in S23, as is that of
the wounded indicators in S18). The permanent `battle.save-off-turn-unsupported` and
`battle.save-after-start-waves-unsupported` have reason sentences (`BattleReasons`) and are player command refusals in
the inventory.

## Intentional differences

Recorded per decision: [ADR 0038](decisions/0038-battle-aggregate.md) (the battle aggregate, the failure model and the
shadow promotion), [ADR 0039](decisions/0039-battle-save-intentional-differences.md) (saves),
[ADR 0040](decisions/0040-battle-movement-intentional-differences.md) (movement),
[ADR 0041](decisions/0041-battle-combat-intentional-differences.md) (combat),
[ADR 0042](decisions/0042-battle-turns-intentional-differences.md) (turns and AI),
[ADR 0043](decisions/0043-host-commands-off-the-frame-loop.md) (host commands off the frame loop),
[ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) (outcome and debriefing),
[ADR 0045](decisions/0045-battle-script-intentional-differences.md) (scripts and the decided restrictions), the user
options in [ADR 0046](decisions/0046-user-options.md) and the realistic accuracy's undefined behaviour in
[ADR 0047](decisions/0047-realistic-accuracy-undefined-behaviour.md). The known save differences are in the
[saves matrix](compatibility/saves.md).

## What Phase 8 inherits

Gathered from the branches' "Next" sections and the plan's branch 8 "Out of scope":

- **Options and settings:** the options screen over the user options (ADR 0046) and the rules of the options the battle
  models at one value (`battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`; played since Phase 8 branch 4 S3),
  the player's AI turn (`autoCombat`; its rules since Phase 8 branch 4 S18), the user folder's `mods` folder and log file.
- **Screens:** the craft equipment and inventory screens (the inventory's layouts, clear, auto-equip, templates and
  rename), the craft deployment preview, the minimap, unit stats, the pause, save and load menus, the briefing again,
  the alien inventory, the wounded indicators, the Ufopaedia, the extended-battlescape link screens (`oxceLinks`), the
  debriefing's Sell and Transfer windows and its automatic sale (`oxceAutoSell`, branch 7), the global containment window, an event's cutscene and Ufopaedia follow-ups,
  the reinforcement briefing, the commendation and soldier diary screens, and the reference's window art over the text
  panels.
- **Presentation:** the presentation scripts' effects (the sprite and sound parsers), real map drawing with animation
  replaying the battle's events, the realistic accuracy's roll display, cutscene playback.
- **Acceptance:** the ten-turn acceptance play of the UFO and TFTD alien bases and of the finals
  (`PrivateBattleDeploymentSaveTests.StageStrategic`).
- **Inventory and scripts:** the pre-battle inventory's armor change (`InventoryState::btnArmorClick`,
  `SoldierArmorState(SA_BATTLESCAPE)`) and the creation scripts' `initUnit` at that call site
  ([battle session and UI status](battle-session-ui-status.md); ADR 0045, S9).
- **Strategic:** the alien mission wave whose newborn UFO the reference plays born crashed, with a negative shield
  capacity or a negative speed, refused with its Phase 8 sentence (ADR 0045, S15f; branch audit X-M2). Played since
  Phase 8 branch 6 S15.
- **For the clients:** `QueryAim` has no spray argument, so a client passes a spray action's state itself; the
  realistic cursor's display cases are the client's: no text at the shooter's own tile (the query answers 0) and the
  exposure with Ctrl held, which the query does not report (`Map.cpp:1691-1705`; branch audit C-L2; since Phase 8
  branch 3 S15 `QueryCursor` answers all of it, the spray included); the battle
  queries take a viewer the client chooses (the remote client derives it from the player).
- **Later tuning (Phase 9):** the AI turn's cost on the large maps (`visibleTilesFrom` is kept per position and
  direction [since 2026-12-24](performance-baselines.md#the-brutal-ais-turns-with-kept-directions-and-views-2026-12-24)).
- **Managed extension state:** unchanged from Phase 6 (`EXT1011`, ADR 0021).
