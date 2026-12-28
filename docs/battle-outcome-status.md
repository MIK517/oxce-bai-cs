# Battle outcome status

Phase 7 branch 7 (`claude/battle-outcome`), from `main` after PR #83 (branch 6 merged, `ad77f1e3`). Plan:
[Phase 7 branch 7](phase-7-plan.md#branch-7--battle-outcome); decisions:
[ADR 0037](decisions/0037-host-authoritative-session.md), [ADR 0038](decisions/0038-battle-aggregate.md),
[ADR 0042](decisions/0042-battle-turns-intentional-differences.md) (its pending outcome paragraph, which this branch
replaces), [ADR 0043](decisions/0043-host-commands-off-the-frame-loop.md), [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) (battle outcome intentional
differences; created by S1) and the plan's branch decisions. What branch 6 leaves to build on is in
[its "Next"](battle-turns-ai-status.md#next).

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-03); audited, findings closed |
| S1 debriefing rule data | Built and audited (2026-12-03) ([S1](#s1--debriefing-rule-data-2026-12-03)) |
| S2 abort and the other ends | Built and audited (2026-12-03) ([S2](#s2--abort-and-the-other-ends-2026-12-03)) |
| S3 the debriefing up to the units loop | Built and audited (2026-12-04) ([S3](#s3--the-debriefing-up-to-the-units-loop-2026-12-04)) |
| S4 the recovery routines | Built and audited (2026-12-04), findings closed ([S4](#s4--the-recovery-routines-2026-12-04)) |
| S5a the units loop | Built (2026-12-04), audited, findings closed ([S5a](#s5a--the-units-loop-2026-12-04)) |
| S5b the debriefing after the units loop | Built (2026-12-04), audited, findings closed ([S5b](#s5b--the-debriefing-after-the-units-loop-2026-12-04)) |
| S6 statistics, diaries and promotions | Built (2026-12-04), audited, findings closed ([S6](#s6--statistics-diaries-and-promotions-2026-12-04)) |
| S7 `FinishBattle` | Built (2026-12-04), audit findings closed ([S7](#s7--finishbattle-2026-12-04)) |
| S8a multi-stage missions, the battle's part | Built (2026-12-04), audit findings closed ([S8a](#s8a--multi-stage-missions-the-battles-part-2026-12-04)) |
| S8b multi-stage missions, the new stage | Built (2026-12-04), audit findings closed ([S8b](#s8b--multi-stage-missions-the-new-stage-2026-12-04)) |
| S9 battlescape client, the end | Built (2026-12-04), audit closed (2026-12-05) ([S9](#s9--battlescape-client-the-end-2026-12-04)) |
| S10a after the debriefing, the rules (containment) | Built (2026-12-05), audit findings closed ([S10a](#s10a--the-containment-decision-2026-12-05)) |
| S10b after the debriefing, the client's windows | Built (2026-12-05), audit closed ([S10b](#s10b--the-clients-windows-after-the-debriefing-2026-12-05)) |
| S11 acceptance | Built (2026-12-05), audit findings closed ([S11](#s11--acceptance-2026-12-05)) |
| Branch audit | Done (2026-12-05): findings A and B ([closures](#branch-audit-closures-findings-a-and-b)), C and X ([closures](#branch-audit-closures-findings-c-and-x)) closed |
| Re-audit | Done (2026-12-05): findings A and B ([closures](#re-audit-closures-a-and-b)), C and X ([closures](#re-audit-closures-c-and-x)) closed; the driver verifies |

## S0 — Planning (2026-12-03)

Reference studied:
- `BattlescapeState::finishBattle` and `btnAbortClick`, `AbortMissionState`, `BriefingState::btnOkClick`, `AliensCrashState`,
  `NextTurnState::close`, `ConfirmEndMissionState` and `BattlescapeGame::requestEndTurn`'s confirmation (both `battleAutoEnd`
  only), `BattlescapeGame::tallyUnits`, `tallySummonedVIPs` and `removeSummonedPlayerUnits`.
- `DebriefingState`: `prepareDebriefing` whole, `init`, `btnOkClick`, `btnSellClick`, `btnTransferClick`, `addStat`,
  `recoverItems`, `recoverAlien`, `addItemsToBaseStores`, and the extents of `recoverCivilian` and `reequipCraft`.
- `CutsceneState::init`, `BattleUnit::postMissionProcedures` and `improveStat`, `SavedGame::handlePromotions` and
  `inspectSoldiers`, the extent and function list of `SoldierDiary`, `BattlescapeGenerator::nextStage`,
  `ManageAlienContainmentState` (`init`'s buttons, `updateStrings`, `dealWithSelectedAliens`, Transfer and Cleanup),
  `Base::cleanupPrisons`, `AlienMission::ufoShotDown` and `ufoLifting`, `GeoscapeState::time1Hour`'s storage and containment
  checks, `SellState`'s overfull buttons, the `Mod` lookups' `error` defaults, the option defaults (`Options.cpp`) and the
  script families of `ModScript.h`.
- In the port: `BattleTurns.cs` and `BattleTurnCommand.cs` (the pending outcome), `CampaignBattles` (the commands, the save gate,
  the briefing's and first turn's refusals), `BattleFirstTurn.cs` (`Tally`), `BattlescapeClient` (`LaterButtons`, `OutcomeCode`),
  `HostSaveGuard`, `BattleAiMoves` (the module map read), the campaign's diary, commendation, ending, event-window,
  mission-research, custom-counter and facility-damage code, the world's hand-over (`CampaignWorldLandings`), the interception
  outcomes' retaliation and `UfoShotDown`, the projection of alien deployments (`RuntimeAlienDeploymentRule`,
  `RuntimeDeploymentBattle`) and the optional references of the content validator and linker.

The [plan](phase-7-plan.md#branch-7--battle-outcome) splits the branch into S1–S11 and a branch audit:
- the rule data (S1);
- the ends of a battle: abort, the aliens' crash, the first turn (S2);
- the debriefing as a state-level entry in `prepareDebriefing`'s order (S3 up to the units loop, S4 the recovery routines,
  S5a the units loop, S5b the rest) and `init`'s statistics and diaries (S6);
- the `FinishBattle` command (S7) and multi-stage missions (S8a, S8b);
- the client (S9, S10b), the containment decision (S10a) and the acceptance (S11).

The reference facts behind the plan are recorded once, with the decisions they support, in the
[plan's branch decisions](phase-7-plan.md#branch-decisions-5): the aliens' crash skipping `finishBattle`, the lookups that
throw and those that do not, a landed UFO's `ufoShotDown`, the module map's missing block, the draws' order, an ending
skipping the debriefing, the windows' order and the containment hold, `nextStage`'s two parts and its throws, the one script
family reached, and the acceptance scenario's move to branch 8. Two facts are not in the plan:
- **`finishBattle` and the debriefing run without the player.** The only player input between `finishBattle` and the
  debriefing's OK is the optional sell and transfer of recovered items, which touch only those items. This is why one
  command can run all of it.
- **What the campaign side still lacks.** Phase 6 built what the plan reuses (its "What the campaign gains"). Still missing:
  `handlePromotions`, `postMissionProcedures`, `SoldierDiary::updateDiary`, the writing of new mission statistics, the
  debriefing's deployment, item, unit and mod fields in the runtime projections (the typed rules read their keys),
  `tallyUnits`' entrance, field and VIP counts, `Base::cleanupPrisons` and `nextStage`.

Not checked against the reference yet, left to the owning slice: `recoverCivilian`'s soldier template and staff forms (S4),
`reequipCraft` with `CannotReequipState` (S4), `SoldierDiary::updateDiary`'s counters (S6), `nextStage`'s unit and item
details (S8a, S8b), which deployment, item and mod fields the strategic projections already carry (S1), and whether the
corpus names an unknown cutscene or next stage (S1).

### Audit (2026-12-03)

An independent audit of the S0 text found 4 High, 7 Medium and 6 Low findings, each checked against the reference. All
are closed in the plan's branch decisions and slices, and in this record:

| Finding | Closed by |
|---|---|
| H1 the aliens' crash sent through `finishBattle` | The crash is recorded as its own outcome and `FinishBattle` runs only the debriefing for it (`BriefingState.cpp:294-301`, `AliensCrashState.cpp:80-84`); S7 tests a crash on a deployment with a `nextStage` and on one with a `winGame` cutscene |
| H2 a landed UFO's `ufoShotDown` | It changes nothing (`AlienMission.cpp:1028-1046` asserts on `LANDED`; the release build is followed); Phase 6's `UfoShotDown` is not called; S3 tests the stream and the spawn countdown; ADR 0044 |
| H3 unknown bounty, research and event names failing at link | They are optional references, none when unknown and skipped (`Mod.h` `error = false`); S1's test changed |
| H4 ADR 0039's module map refusal | A missing block counts as not demolished (ADR 0044, consistent with ADR 0039's fallback and ADR 0041); ADR 0039's line is pointed there in S3; S3 tests a restored base defense lacking a block. The audit also showed that branch 6's AI reads a missing block as no module left without a recorded decision; ADR 0044 records it |
| M1 S3 and S4 reading S5's values | The debriefing slices follow `prepareDebriefing`'s order (S3, S4, S5a, S5b), and the plan says which slice owns `aborted`, `success`, `playersSurvived` and `_destroyBase` |
| M2 the draws' order | Listed in `prepareDebriefing`'s order with line ranges, the wound recovery, region odds, mission weights, soldier generation and failure event included |
| M3 the autosave before the containment command | The client takes the save after every window has closed (S10b), and a pending containment decision refuses it; S10b tests a kill held by the autosave |
| M4 the windows' order and `_destroyBase` | The display order is listed (the reverse of the pushes), with the `!_destroyBase` condition in S7's rules and S10b |
| M5 the containment screen skippable | A pending containment decision with an ID holds time and saves (`containment.pending`) until it fits, answered by `ManageContainment`, `CleanupPrisons` and Phase 6's transfers (S10a); the stores keep Phase 6's handling, which the geoscape's hourly check raises again |
| M6 S5 too large | S5 split into S5a (the units loop) and S5b (after it); S8 split into S8a (the battle's part and the map) and S8b (placement, deployment, adoption); S10 split into S10a (rules) and S10b (client) |
| M7 the exit with `FinishBattle` refused | `HostSaveGuard.Close` writes no save, reports the refusal and keeps the last save (its existing refused-save path); S7 and S10a test it |
| L1 the retaliation and damage for any UFO | S3 says a landed UFO |
| L2 `QueryAbort`'s exit line | The craft or entrance label and the exit line are separate, with the override for units in the exit; S2 tests both |
| L3 the cutscene and next-stage throws | Listed (`BattlescapeState.cpp:3674`, `CutsceneState.cpp:55`, `BattlescapeGenerator.cpp:538`) and tested at link in S1 |
| L4 which part of `nextStage` can fail after a change | The plan names the two parts and the throws; the port runs both on a copy of the battle and refuses with `battle.generation-failed` |
| L5 this record repeating the plan | The reference facts and the refusals' reasons are left to the plan; this record links to them |
| L6 S0 marked done with its audit open | This section and the Progress row |

### Refusals this branch inherits, and the slice that retires each

| Refusal | From | Retired by |
|---|---|---|
| `battle.outcome-unsupported` (commands and saves after the outcome is pending) | branch 6 S9, S11 | Retired by S7: replaced by the permanent hold `battle.outcome-pending` until `FinishBattle` (ADR 0044) |
| `battle.abort-unsupported` (the client's abort button) | branch 3 | Rules: S2 added `AbortMission` and `QueryAbort`. Client: retired by S9 (the button opens the abort window) |
| `battle.no-live-aliens` (the briefing with no live alien after the spawns) | branch 3 | Retired by S2: the aliens' crash records the outcome |
| `battle.no-live-soldiers` (the first turn with no live soldier) | branch 3 | Retired by S2: the first turn's close records the outcome |
| The client's `OutcomeCode` (`BattlescapeClient`, the pending outcome shown with branch 7's refusal) | branch 6 S26 | Retired by S9: the client finishes the battle |
| "Crashed UFO battlescape transitions require tactical simulation." (the world's tick) | Phase 6 ([plan](phase-7-plan.md#inherited-refusals)) | Retired by S3: the reference's tick ignores `inBattlescape` for a crashed UFO (`GeoscapeState.cpp:1129-1136`, `:1930-1939`), so the tick no longer refuses one; the debriefing (reachable from S7) removes it. A landed UFO in the battlescape still refuses the tick |
| Surrender's effect on the debriefing (captured surrendering units) | branch 6 (its "Out of scope") | S4 (`recoverAlien`), S5a (the units loop) |
| `oxceAutomaticPromotions` (with `fieldPromotions`) | branch 6 (its "Out of scope") | Retired by S6: both are campaign options (`oxceAutomaticPromotions` on, `fieldPromotions` off) and the debriefing promotes |
| `oxceAutoSell` | branch 6 (its "Out of scope", as branch 7's) | Phase 8, with the debriefing's sell screen (plan change) |

Kept by their owners: "A battle is in progress; the campaign continues after its debriefing." (a hold while a battle
exists, unchanged); every refusal branch 6's [Next](battle-turns-ai-status.md#next) leaves to branch 8, Phase 8 or as
permanent.

Refusals this branch adds (the reasons are in ADR 0044 and below; the [plan's decisions](phase-7-plan.md#branch-decisions-5) give the branch's rule for refusals, and name no code of this list but the holds):
- permanent holds: `battle.outcome-pending` (S7) and `containment.pending` (S10a), both in ADR 0044;
- input validation: `battle.no-outcome` (S7), `AbortMission`'s refusals (S2), `ManageContainment`'s and
  `CleanupPrisons`' (S10a);
- the client's own names (S9): `battle.abort-unavailable` (input validation: the abort window opens on X-COM's turn with no outcome recorded; the reference's click does nothing otherwise) and `battle.finish-unexpected` (a
  finish whose answer holds no report, next stage or ending, which the rules' contract excludes; permanent);
- a failed next stage: the existing `battle.generation-failed` (S8b);
- `event.follow-ups-unsupported` (S10b, the client's window after an event's OK: the cutscene and the Ufopaedia articles, Phase 8; the storage warning is ported, branch audit);
- `containment.price-unavailable` (S10a, `ContainmentReasons.PriceUnavailable`: a sale whose price script exceeds Phase 6's work bound; with live aliens sellable and corpses kept off OK only sells, so the decision then waits for a transfer or a cleanup and `containment.pending` holds time and saves: ADR 0044, S10a; permanent with Phase 6's bound);
- `battle.next-stage-unsupported` was the interim hold of S7 and S8a; S8b retires it (a stage the reference cannot generate is `battle.generation-failed`);
- `battle.debriefing-unsupported` (S3, `BattleDebriefing.Refusal`, checked once before any change; S7 refuses `FinishBattle` with it and adds three reasons: an event the deployment may choose that cannot run on a copy of the campaign (the event's own bound or permanent reason), a failure event after the lost defense of the first base (permanent: the reference crashes) and `oxceAlternateCraftEquipmentManagement` with a soldier of the mission's base that has a craft and a layout and is wounded or lost health or mana in the battle (the move of a wounded soldier's reserved equipment; Phase 8's craft equipment screens); S4 adds a unit recovered as a soldier the port cannot
  generate and a `spawnedSoldier` template it cannot apply). Its
  reasons are permanent where the reference crashes (an iron man game with no base or craft in the battle, a hunter with no original
  waypoint (a defended base's whatever the outcome, a craft lost on the ground's), a UFO whose mission has no live count to lower: ADR 0044) and the port's own limits where Phase 6's
  same reasons are (a craft's speed out of range, a retaliation or interrupt roll the forecast refuses: permanent with them). The reasons of S5b and S6, with their owners:
  - research the port cannot grant for the state the grant will meet (every item a free research needs counts as possibly present or missing in the first base's stores): the port's own limit,
    owned by Phase 6's mission research forecast;
  - a custom counter at its limit: the port's counter range, owned by Phase 6's custom counters (permanent with them);
  - event weights whose total passes the roll's range: the port's integer roll, permanent;
  - a waiting mission-site UFO that cannot take off again (no destination, or a speed that cannot be worked out): the port's own limit, owned by Phase 6's world (the same lift as the daily tick);
  - a zero `soldiersPerSergeant`, `soldiersPerCaptain` or `soldiersPerColonel` while `oxceAutomaticPromotions` is on (S6): permanent, the reference divides by zero;
  - an event, a counter or a failure event the reference crashes on (S7, listed above): permanent.
- branch 8's: `battle.return-from-mission-script-unsupported` (S5a);
- Phase 8's: `battle.debriefing-sell-unsupported` and `battle.debriefing-transfer-unsupported` (S9),
  `containment.global-unsupported` (S10b).

## S1 — Debriefing rule data (2026-12-03)

Reference: `Mod/AlienDeployment.cpp` (`load`, `getObjectiveCompleteInfo`, `getObjectiveFailedInfo`), `Mod/RuleItem.cpp`,
`Mod/Unit.cpp`, `Mod/RuleCraft.cpp`, `Mod/Mod.cpp` (`loadFile`, the psi requirements' refresh), `Mod/Mod.h` (`getRule` and the
`error` flags). Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) (the link checks).

What the runtime projections now carry (all linked, in `RuntimeRuleCatalog`, and equal after the compiled cache restores them):
- **`RuntimeAlienDeploymentRule.Debriefing`** (`RuntimeDeploymentDebriefing`, `RuntimeDebriefingRules.cs`): the objective lines
  (`RuntimeObjectiveLine`: text, score and the mission's own text; `Present` is `getObjective…Info`'s return), `abortPenalty`, the
  unlocked research on success and failure, the bounty item and its count, the success and failure events (`RuntimeScriptWeight`
  in name order, zero weights left out), `counterSuccess` and `decreaseCounterSuccess` (the failure, despawn and all counters were
  already on the rule), the three cutscenes, `keepCraftAfterFailedMission`, `allowObjectiveRecovery`, `ignoreLivingCivilians` and
  `nextStage`. The typed `AlienDeploymentRule` gained `ObjectiveComplete` and `ObjectiveFailed` (`[text, score]`, no longer
  deferred); `successEvents`, `failureEvents` and `despawnEvents` now merge across mods and `refNode` as `WeightedOptions::load`
  does (they were replaced).
- **`RuntimeItemRule.Recovery`** (`RuntimeItemRecovery`): `recoveryPoints`, `specialType`, `recoveryDividers` and
  `recoveryTransformations` (item reference and weights, by name). `recover`, `recoverCorpse`, `liveAlien` (`IsAlien`), `prisonType`
  and `isAmmoRechargeable` (`Battle.AmmoRechargeable`) were already there; so were the medikit's `heal`, `stimulant` and
  `painKiller` (`Battle`).
- **`RuntimeUnitRule`**: `Value` and the written `CivilianRecoveryType` (`LiveAlien` and `CivilianRecoveryItem` were there).
  **`RuntimeCraftRule`**: `KeepCraftAfterFailedMission` (`Score` was there). **`RuntimeArmorRule`**: nothing new
  (`CorpseGeoscape` and `Battle.InstantWoundRecovery` were there).
- **`RuntimeCampaignSettings.Debriefing`** (`CampaignDebriefingSettings`, in the typed settings too): `missionRatings`,
  `giveScoreAlsoForResearchedArtifacts`, the mana and health `replenishAfterMission` (on), the mana training modes and
  `statStrings` (appended in load order, with `StatString::load`'s condition order and bounds), and
  **`PsiRequirements`** (the first psi laboratory facility's requirements, or the psi unlock research alone). The alien fuel
  (`AlienFuelName`, `AlienFuelQuantity`), `Combat.StatisticalBulletConservation` and the retaliation odds
  (`Interception.RetaliationTriggerOdds`, `RetaliationBaseRegionOdds`) were already projected.

Link rules: an unknown cutscene or next stage fails the link with the reference's message; an unknown unlocked research, bounty item
or event is none (`IsResolved` false). The private corpus (vanilla UFO, vanilla TFTD, Rosigma) has no unknown cutscene or next stage,
so no end is refused at link on it.

Tests (`DebriefingRuleDataTests`, new public fixture `fixtures/public/mods/debriefing-rules`): each field of the deployment, the item,
the unit, the craft and the globals; the defaults of a deployment and of a mod without the globals; unknown names none; unknown and STR_NULL (`"\0"`) cutscene
(win, lose, abort) and next stage failing at link; later definitions and `refNode` merging the event weights and keeping an
objective's omitted score; a null `missionRatings` clearing, unsorted ratings sorted; a later file appending stat strings and replacing the ratings; the psi unlock
research; the restored cache equal to the fresh build; and on the private corpus (`PrivateProjectedDebriefingFieldsEqualTheTypedRulesOnTheCorpus`, skipped without the staged installation) every projected
deployment field (events, cutscenes, next stage), item recovery field, unit value and civilian type, craft flag and the debriefing globals equal to the typed rule.
The psi requirements are replayed per ruleset file as `loadFile` refreshes them (`CampaignStartRuleCatalog.PsiRequirements`, over the composer's per-file `FacilityHistory`): kept when a later file leaves no psi laboratory. Not tested: the default mission ratings' text and thresholds, which are
`DebriefingState::init`'s (S6). No refusal retired and none added.

## S2 — Abort and the other ends (2026-12-03)

Reference: `AbortMissionState.cpp` (constructor, `btnOkClick`), `BattlescapeGame.cpp` (`tallyUnits`, `tallySummonedVIPs`,
`removeSummonedPlayerUnits`), `BattlescapeState.cpp` (`finishBattle` up to the next stage, `allowButtons`), `BriefingState.cpp`
(`btnOkClick`), `AliensCrashState.cpp`, `NextTurnState.cpp` (`close`), `SavedBattleGame.cpp` (`setAborted`, `addSavedVIP`,
`addLostVIP`, `addWaitingOutsideVIP`), `TileEngine.cpp` (`itemDrop`), `BattleUnit.cpp` (`isInExitArea`, `removeSpecialWeapons`).
Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) (the crash, and the old save's map script).

What the battle gained:
- **`BattleTally`** counts `InEntrance`, `InField`, `VipInEntrance`, `VipInExit` and `VipInField` with `tallyUnits`' branches (the
  entrance by the floor's START_POINT, the exit by END_POINT with a banned unit in the field, a unit on no tile in the field,
  the summoned player-controlled VIPs by place and nothing else; a summoned unit that is no VIP is skipped).
- **`RecordOutcome`** (`BattleEnds.cs`, `BattleTurns.cs`) is the one place that records the pending outcome, its event and
  `BattleState.Aborted` (`setAborted`: the save's flag, set for FORCE_ABORT, FORCE_LOSE and the abort; runtime state like the
  outcome, never saved). `BattleOutcomePending` gained `Crash`.
- **`AbortMission(UnitId)`** (`IUnitCommand`, not a background command): refused with `battle.selection-unavailable` before the
  first turn and off X-COM's turn, `battle.selection-unit-unknown` for a unit that is not a live X-COM unit of the side, and
  `battle.outcome-unsupported` once any outcome is pending (now `battle.outcome-pending`, S7). It records `(true, true, tally.InExit)`; nothing else changes.
- **`QueryAbort(viewer)`** (`IBattleQuery`, `IBattlePlayerQueries`) returns `BattleAbortView`: the entrance, exit and outside
  counts with their VIPs, `InCraft` (the last used map script has an `addCraft`, or the mission has no deployment or script),
  `ExitShown` (a next stage or exit escape and an END_POINT floor on the map, or a unit in the exit) and `LinesShown` (false
  for `STR_BASE_DEFENSE`). Null for a viewer that is not X-COM's, off its turn, before the first turn and with an outcome pending.
- **The crash:** `ConfirmBriefing` no longer refuses with no live alien. It spawns, tallies and records the crash outcome
  (`BriefingConfirmed`, then `BattleOutcomePending { Crash }`); the trial spawn no longer returns `battle.no-live-aliens`
  and skips the first turn's script check when no alien is left. The battle stays in `Briefing` with the outcome pending.
- **The first turn's close:** `StartFirstTurn` no longer refuses with no live soldier. After the first turn it runs
  `NextTurnState::close`'s end check (`CloseFirstTurn`: no live soldier, or no live alien unless the mission needs more),
  so `BattleFirstTurnStarted` is followed by `BattleOutcomePending`. The first turn's other events stay hidden.
- **`FinishBattleUnits`** (state-level, called by S7's `FinishBattle` for every outcome but the crash, before the debriefing): civilians and summoned units that are up drop the
  borrowed X-COM items and carried units through `ItemDrop`; `TallySummonedVips` (saved, lost or waiting outside by escape
  type, the unit rule's `value` as the score); `RemoveSummonedPlayerUnits` (the special weapons, inventories and body items
  removed with the unit, a recoverable unit resummoned as a bare neutral fake civilian on no tile numbered after the last unit left).
- **The client** (retired by S9: the client finishes the battle) showed `OutcomeCode` on the briefing and inventory screens when the confirmation or the first turn ended in
  an outcome and stayed on that screen; the abort key stayed `battle.abort-unsupported` until S9.

Tests (`BattleAbortTests`, 19 including the audit closures): the tally's places with banned, summoned, VIP and dead units; the exit line for each escape type, a
next stage, an unknown mission, a map with no exit and a unit standing in it; the entrance label for `CRAFTED` and a script
without `addCraft`; the base defense; the window only for X-COM on its turn; the abort's outcome with the exit count and the
holds after it; the abort's refusals; the first turn's close with no live alien; the dropped equipment; the VIPs by every escape
type and place; summoned units removed and resummoned; the crash outcome. `BattleFirstTurnTests` (no alien after the spawns,
a sole alien out, a sole surrendering alien, the soldiers all dead before the first turn), `BattleScreensTests`,
`BattleInventoryTests`, `BattleTurnEndTests` (`Aborted` per chrono trigger) and the private staged-crash test follow the new
outcome. Retired: `battle.no-live-aliens` and `battle.no-live-soldiers`. Added: none.

Audit closures (2026-12-03): H1 `QueryAbort` tallies with `Tally(record: false)` (the surrender decisions worked out, not stored;
test: revision, save and stream unchanged). M1 the briefing decides the crash on a copy first (`CrashComes`), so the wave and first-turn
script refusals are not asked for it (test with a bound `newTurnUnit` script; ADR 0044 reworded). M2 tests for the out and tileless
civilian, the carried body, the unconscious body item, the special weapon and the VIP with no unit rule. M3 the old save's script and
an unknown script, by restoring a changed save. M4 the session test for another player's unit. L1-L5: stale comments, the test summary,
the S5a wording, `StartPointTile` and `EndPointTile` together in `BattleFirstTurn.cs`, the AI-state comment.

Left for the owning slice: the next stage's branch of `finishBattle` and the cutscene (S7, S8a, S8b), the
`returnFromMissionUnit` refusal at the briefing, the end of turn and the abort (S5a), the client's abort window and crash screen (S9).

## S3 — The debriefing up to the units loop (2026-12-04)

Reference: `DebriefingState.cpp` (`prepareDebriefing`, `:1002-1563`), `Base.cpp` (`damageFacility`, `destroyDisconnectedFacilities`,
`cleanupDefenses`), `AlienMission.cpp` (`ufoShotDown`, `start`), `SavedGame.cpp` (`stopHuntingXcomCrafts`, `findAlienMission`),
`BattleUnit.cpp` (`instaKill`, `instaFalling`, `isInExitArea`), `SavedBattleGame.cpp` (`convertUnit`, `createTempUnit`).
Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) ("The debriefing up to the units loop (S3)"); ADR 0039's
and 0041's lines about the module map point there.

What the branch gained:
- **`BattleDebriefing`** (`Battles/BattleDebriefing.cs`, state-level, internal): `Refusal(campaign, battle)` and `PrepareToUnits(campaign, battle)`.
  The caller asks `Refusal` first (a refused debriefing changes nothing); `PrepareToUnits` then runs `prepareDebriefing` to the units loop
  and returns the instance S4 to S6 continue on. The instance holds `Stats` (the rows in the reference's order: the five base rows, the
  deployment's objective lines, the abort penalty scored at once, the VIP rows, the seven people rows, one recovery row per special tile
  type named by the last item of that type, then the alien fuel), `RecoveryStats`, `Deployment` (the mission type's, the custom
  mission's overriding it, else the first UFO in the battlescape's, of any status), `Aborted`, `Success`, `DestroyBase`, `Site` (the base and craft whose people fought,
  the target kind, marker name and id, region and country), `IgnoredUfo`, `RecoveryHeading`, the survivor counts and `Mission` (the
  fields `prepareDebriefing` sets on the new statistics entry, which S6 writes).
- **The world's part** (`ICampaignDebriefingWorld`, `CampaignWorldDebriefing.cs`, registered like the other world operations):
  the pass over bases and crafts (the craft in the battle goes home with `MissionComplete` set and its followers with it; crafts bound
  for the battle's UFO or site go home; a base in the battle is left, its hunters stopped, the facilities the module map shows demolished
  damaged by `CampaignState.DamageDemolishedFacilities`, then the parts cut off from the lift destroyed), the mission site removed with
  its UFO kept as `IgnoredUfo`, the UFO of the battle, the alien base. A landed UFO takes off in five seconds after an abort or with no
  survivor; otherwise the aliens' retaliation (`aggressiveRetaliation`: the odds, the beginner delay, the region choice, the mission
  weights and the new mission's `start`, run through Phase 6's `InterceptionWorld`) and the UFO's damage (its wave's interrupt roll)
  come first, then the UFO is removed and its mission's live count drops. A crashed UFO is only removed.
- **The battle's part** (`BattleDebriefingUnits.cs`): the units past their out threshold fall at once with their inventory and a body item
  per tile part on the ground, the survivor counts (unconscious, exit, entry, missing, dead soldiers) with a squad all unconscious
  or missing taken by the aliens (`instaKill`), the lone survivor and iron man flags, and the zombie transformations (the new unit takes
  the faction the old one had by then; the old unit counts as no kill).
- The escape type decides `Success` by where X-COM's units stand; an alien base is destroyed (and the deployment's complete objective
  scored once) unless the battle was aborted or lost with the objectives standing, or a next stage follows.
- **Retired:** the world's tick no longer refuses a crashed UFO in the battlescape (`CampaignWorldUfos`).
- **Added refusal:** `battle.debriefing-unsupported` (`BattleDebriefing.Refusal`), for what the port cannot run without changing
  something first and then failing: an iron man game with no base or craft in the battle, a craft that the debriefing sends home
  (the battle's, or bound for the battle's UFO, mission site, alien base or craft) whose speed the port cannot work out (the world's
  existing `SpeedRangeReason`), a hunter with no original waypoint (a defended base's whatever the outcome, a craft lost on the ground's), a deleted UFO whose mission has no live
  count left to lower (the port's tick takes that as corrupt too), and a retaliation or interrupt roll the world cannot apply
  (found by running it on an overlay with the stream put back; looked at only when the battle was not aborted and a unit survives,
  as the reference reaches it).

Tests (`BattleDebriefingTests`, 41 cases; the audit's additions are listed under "Audit" below): the rows with the objective lines, abort penalty, VIP rows and recovery items; the
deployment's resolution (mission type, custom mission, unknown names, the UFO's); the craft's pass (followers, other crafts bound for the UFO,
region, country, marker and id); a crashed UFO (no draw, no retaliation); a landed UFO after an abort or with no survivor (takes off,
no draw); a lost landed UFO's retaliation against the craft's base, the spawn countdown untouched, and no retaliation without
`aggressiveRetaliation` or inside a beginner's delay; the interrupt roll against the stream over ten seeds; a mission site (kept UFO,
`IgnoredUfo`, race); an alien base won, aborted, with a next stage and with no survivor; the survivors by place (aborted and not);
a squad all unconscious (and the missing keeping the unconscious from dying); the lone survivor, a friendly shooter and the iron man;
the escape type's success by place for each type; a unit past its threshold falling with its body item; a zombie converted and one
that spawns nothing; the refusals (iron man, hunter); a base defense losing demolished and cut-off facilities and one aborted with
a module map that lacks a block. `StrategicWorldCrashedUfoTests` replaced the crashed-UFO refusal with a test that the tick runs.
The shared arenas gained parameters (`adjust` on `Open`, `Flat` and `Duel`; `Areas`, `Xcom` and the deployments of `BattleAbortTests`
and `BaseDefenseDeploymentTests`' rules are internal).

Left for the owning slice: the recovery routines and the items' and units' recovery (S4), the units loop (S5a), the parts after it (S5b),
the statistics (S6), the calls `FinishBattle` makes (S7). Nothing the plan's S3 row lists is deferred.

### Audit (2026-12-04)

The auditor's findings (High 2, Medium 9, Low 6) and how each was closed:
- **H1** recovery rows followed the typed section's load order; now `listOrder` then id (`Mod::sortLists`). Test: the recovery items
  with `listOrder` reversing the load order (names and loot value).
- **H2** the mission entry's fields start as `MissionStatistics`' defaults (`STR_REGION_UNKNOWN`, `STR_UNKNOWN`, `NO_UFO`,
  `STR_UNKNOWN`), and the region and country are assigned only when the place is inside one. Test: a craft outside every region at an
  alien base with no UFO.
- **M1** the forecast runs only when the battle was not aborted and a unit survives (`BattleState.AnySurvivorAfterDebriefing`, the
  survivor tally without the changes). Tests: abort and defeat skip the refusal; so does a campaign before its first month and a
  crashed UFO. ADR 0044 records the narrowing.
- **M2** the speed check covers only the crafts the debriefing sends home (the battle's, or bound for the battle's UFO, mission site or
  alien base, or for a craft of the battle or of a defended base). Test with `SPEED_EXCESS` weapons: refused for the battle craft and
  one bound for the UFO, not for one bound for a craft outside the battle or docked.
- **M3, M4** tests: a forecast reason (a wave the mission lacks) refuses and puts the stream back; the retaliation's region follows the
  second draw after the odds draw over twelve seeds with two regions; no draw without `aggressiveRetaliation`, one inside the delay.
- **M5** tests: an ignored unit stunned past its health, a unit past its threshold with health left, a unit on no tile, a big unit with
  too few corpses, a zombie of a previous stage.
- **M6** a deleted UFO whose mission has no live count refuses (as the tick does) instead of clamping. Test.
- **M7, M8** the refusal is in "Refusals this branch adds" with its classification; the hand-over facts are back in S2 and "Next".
- **M9** tests: a lost base defense, the mission site's and the alien base's region, country and marker, and the world's tick after a
  crashed UFO's debriefing.
- **L1, L2, L4, L5, L6** documented (the deployment fallback, the tick note, ADR 0044's wording, S2's row, `DebriefingSite.Target`'s
  comment). **L3** `WorldGeometry.AreSame` replaces the copy; the region and country lookups share `WithPlace`.

## S4 — The recovery routines (2026-12-04)

Reference: `DebriefingState.cpp` (`recoverItems` `:2462-2653`, `recoverCivilian` `:2660-2750`, `recoverAlien` `:2757-2854`, `addItemsToBaseStores` `:2384-2453`,
`reequipCraft` `:2291-2375`), `RuleItem.cpp` (`getVehicleClipAmmo`, `getVehicleClipSize`, `getVehicleClipsLoaded`), `Unit.h` (the civilian recovery), `Craft.cpp` (`reuseItem`),
`Base.cpp` (`getAvailableContainment`, `getUsedContainment`), `SavedGame.cpp` (`isResearched`). Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md)
("The recovery routines (S4)").

What the branch gained:
- **`BattleDebriefing` (partial, `BattleDebriefingRecovery.cs`)** has the routines as methods on the instance S3 returns; the base and craft are passed in (`Site` tells which):
  - `AddItemsToBaseStores(item, base, quantity, considerTransformations)`: the transformations by item name, a weighted one rolling each item (`NextInclusive(1, total)`, outcome i
    adds i items), an unweighted one adding weight times quantity;
  - `RecoverItems(items, base, craft)`: the alien fuel stat; corpses by their unit's status (a dead one's corpse item, an unconscious or ignored-and-stunned hostile one to
    `RecoverAlien`); artifacts scored by research and `giveScoreAlsoForResearchedArtifacts`; a dead soldier's body marking the soldier's corpse recovered; loaded ammunition left to its weapon;
    medikits (consumable ones by their three quantities), clips and built-in ammunition by rounds, other items whole; `reuseItem` for an item with no battle type; the ammunition of
    the fixed weapons of soldiers and vehicles (the vehicle's own fixed slot left out);
  - `RecoverAlien(unit, base, craft)`, `RecoverCivilian(unit, base, craft)` and `ReequipCraft(base, craftIndex)` (its `vehicleItemsCanBeDestroyed` argument has no meaning in
    the port, which keeps no vehicle objects);
  - the state S5a and S5b read: `Rounds`, `RoundsPainKiller`, `RoundsStimulant`, `RoundsHeal` (by item handle, for S5b's clip and medikit conversion, which walks them in the mod's list order),
    `ContainmentStates` (prison type to 1 not available in any base, or 2 overfull; S7's report and S10a's decision read it) and `MissingItems` (item, quantity, the craft's type and ID).
- **`CampaignState` (`CampaignDebriefingRecovery.cs`)** holds the campaign changes the routines make: `AddToStores`, the containment queries, `MarkCorpseRecovered`, `RecoverStaff` and
  `RecoverSoldier` (the nationality by the craft's place or the base's, `genSoldier`, the template, the name, and a transfer of 24 hours, through the manufacture's `SpawnSoldier` and `QueueTransfer`)
  and `ReuseItem`.
- **Rule data:** `RuntimeUnitRule.SpawnedPersonName` and `SpawnedTemplate` (the civilian recovered as a soldier). `BattleState.ForceWinSurrender` is internal.
- **Added to `battle.debriefing-unsupported`:** a unit in the battle whose civilian recovery type names a soldier rule the port cannot generate, or whose `spawnedSoldier` template holds an unsupported field or a bonus at the counter limit (permanent reasons with Phase 6's recruiting).
- **Containment:** `UsedContainment` (shared with Phase 6's logistics) now counts, as `Base::getUsedContainment` does, the research projects that hold their needed live alien, so the recovery's overfull check and the transfer limits see an interrogation in progress.
- **Audit closure (S4):** the dead soldier's corpse flag is also set in the memorial, the alien fuel is matched by the item's `name`, a negative clip size drops the vehicle, and weights totalling less than one add nothing (ADR 0044). The soldier recovery's nationality is tested to follow the craft's place, not the base's (a base moved into a second country with no name pool, the draws replayed).
- Not in the routines (S5a, S5b call them): which items and units are passed, the sweep over the tiles, the conversion of the rounds, the base defense's vehicles.

Tests (`BattleDebriefingRecoveryTests`, 28 methods, with the audit's and the branch audit's): a weighted transformation under the stream (six draws, an unweighted one with none, the option off); a dead alien's corpse, a corpse that is not
recoverable, a dead soldier's body marking the soldier; an artifact by research, an X-COM item, researched with and without the score option, the alien fuel; clips, rechargeable clips,
a clip with no size, a loaded clip left to its weapon and built-in ammunition; consumable and plain medikits and a primed consumable; a soldier's fixed weapon and a vehicle's fixed ammunition; the
refuel item sending a ready craft to refuelling; a stunned alien live with its score by research, the containment state with the limits off and on, and a previous stage's ignored alien; a
surrendered alien, an alien out, the battle won by surrender; no containment anywhere and another base's prison; a transforming live alien, one with no live item (nothing), one recovered as a
scientist; a civilian as engineer, item, live alien kept and killed, and none; a civilian as a soldier with the unit's name and template; a craft's items and tanks from short stores with its missing list, a
missing tank; and the refusal for a soldier rule that cannot be generated.

Left for the owning slice: calling the routines from the units loop and the sweep (S5a, S5b), converting the rounds (S5b), `Base::cleanupPrisons` and the containment decision (S10a), the report's
use of `ContainmentStates` and `MissingItems` (S7, S10b).

## S5a — The units loop (2026-12-04)

Reference: `DebriefingState.cpp` (`prepareDebriefing`'s units loop, `:1564-1782`), `BattleUnit.cpp` (`postMissionProcedures`, `improveStat`, `updateGeoscapeStats`,
`hasGainedAnyExperience`, the soldier's `_value`), `Soldier.cpp` (`promoteRank`, `isWounded`, `setWoundRecovery`), `SavedGame.cpp` (`getSoldier`, `killSoldier`),
`RNG.cpp` (the real-valued `generate`), `ModScript.h` (`returnFromMissionUnit`). Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) ("The units loop (S5a)").

What the branch gained:
- **`BattleDebriefing.ProcessUnits()`** (`BattleDebriefingLoop.cs`), called on the instance `PrepareToUnits` returns, runs the loop over `battle.Units` in list order with the base and craft
  from `Site`:
  - a dead unit: an alien killed by X-COM (the unit rule's value), a dead soldier (`STR_XCOM_OPERATIVES_KILLED` at minus his value, his mission and kill counts, the starting condition's armor
    backup to the stores, the replaced and transformed armor cleared, `killSoldier(true)`), a tank (`STR_TANKS_DESTROYED`), a civilian (by who killed it; a cosmetic one costs nothing);
  - a survivor of X-COM who stands in the entrance or is ignored (both, for a base defense, only when it was won), or whose battle is not aborted, or who stands in the exit of an aborted one:
    `postMissionProcedures` for a soldier, his inventory recovered (`RecoverItems`), a tank back in the stores with the clips of its fixed weapons (`unloadWeapon`); any other survivor is
    missing (`STR_XCOM_OPERATIVES_MISSING_IN_ACTION`, `PlayersSurvived` lowered, the soldier counted and buried as missing);
  - a hostile unit that X-COM controls, or that surrendered (or a `FORCE_WIN_SURRENDER` battle that is not aborted and has a survivor), drops what it carries and goes to `RecoverAlien`;
  - a neutral unit (unless the deployment ignores living civilians): killed when an aborted battle failed or nobody survived, else saved (`STR_CIVILIANS_SAVED`, `RecoverCivilian`); resummoned fake
    and cosmetic civilians score nothing.
- **`postMissionProcedures`**: the wound recovery is drawn first (a real between half and one and a half of the health lost, truncated), then the experience becomes statistics in the
  reference's order (bravery by a draw against the experience, then reactions, firing, melee, throwing, psi skill, psi strength, mana if the mod trains it first) up to the soldier rule's caps; any
  experience (throwing only with the extended award system) promotes a rookie when the rule allows and grows time units, health, mana (if secondary), strength and stamina by a draw; an armor with
  `instantWoundRecovery` zeroes the recovery after its draw; the recovery, the missing mana and health (the mod's replenish switches) are set and a wounded soldier leaves training. The instance keeps
  `SoldierStats` (name and growth of each statistic), `KilledInAction`, `MissingInAction` and `Promoted` (above squaddie) for S6, `PlayersInExitArea2` for S5b's lost craft. A destroyed tank raises the world's saved `vehiclesLost` (`ICampaignDebriefingWorld.IncreaseVehiclesLost`, written and read like `craftLostDogfight`). The loop runs once (a second call throws).
- **The campaign** (`CampaignDebriefingUnits.cs`): `ChangeSoldier` (a soldier at a base or in the memorial, as `getSoldier` finds him) and `KillSoldierInDebriefing` (`killSoldier(true)`: a soldier
  at a base is buried in the default armor; one in the memorial already is put back in it, with no replaced or transformed armor). `RuntimeSoldierRule.Value` (the rule's `value`, 20) is projected.
- **The returnFromMissionUnit refusal** (`BattleState.ReturnFromMissionScriptRefusal`, `battle.return-from-mission-script-unsupported`): at the briefing, every end of turn, the abort and
  `BattleDebriefing.Refusal`.
- Not ported (ADR 0044): the soldier's stat string (presentation). The returnFromMissionUnit refusal is deliberately wider than the call site (every soldier unit, dead and missing too).

Tests (`BattleDebriefingUnitsTests`, 23 methods, 31 cases): the survivor's statistics under the replayed stream (the draws' order after the wound draw, the caps, the promotion, the growth report); instant wound
recovery with one draw and a statistic at its cap; a wounded soldier leaving training and the replenish switch; promotion of a rookie only; a dead soldier at the base and one dead in the battle
(memorial, armor, backup armor to the stores, counts); a missing soldier and one in the exit after an abort; a tank back with its clips and one destroyed; an alien controlled, surrendered and
forced to surrender, and the abort's cases; civilians saved (with a scientist recovered), killed by a failed abort, ignored by a deployment, killed by X-COM or the aliens and cosmetic; and the
refusal at the briefing, end of turn, abort and debriefing for an armor script and for a global event.

Left for the owning slice: the lost craft, the failed VIP count, the lost base, the sweep over the tiles, the conversion of the rounds and the rest of `prepareDebriefing` (S5b), the soldiers'
diaries and promotions (S6), the calls `FinishBattle` makes (S7).

- **Audit closure (S5a, M6):** `ALostBaseDefenseCapturesNoAlienAsItsBaseIsDestroyed` runs the same X-COM controlled alien standing in the entrance of an aborted battle, which a plain mission brings back and a base defense (`_destroyBase`, base in the battle, no craft) does not; removing `&& !DestroyBase` from the units loop's first capture branch fails it. The `_destroyBase` on the surrender branch is implied by `!Aborted` (the destruction needs an abort). The non-recoverable corpse, no-survivor and carried-off-the-map cases are covered by the other alien tests.

## S5b — The debriefing after the units loop (2026-12-04)

Reference: `DebriefingState.cpp` (`prepareDebriefing`'s `:1783-2283`), `SavedGame.cpp` (`stopHuntingXcomCraft`, `removeAllSoldiersFromXcomCraft`, `deleteRetaliationMission`, `findAlienMission`,
`increaseCustomCounter`), `SavedBattleGame.cpp` (`correctVIPStats`), `AlienMission.cpp` (`ufoLifting`), `AlienDeployment.h` (`chooseSuccessEvent`). Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md)
("The debriefing after the units loop (S5b)").

What the branch gained:
- **`BattleDebriefing.ProcessAfterUnits()`** (`BattleDebriefingFinish.cs`), run once after `ProcessUnits()`, in the reference's order:
  - the **lost craft** (nobody came back from an abort, or nobody survived; not for a craft or deployment with `keepCraftAfterFailedMission`): `STR_XCOM_CRAFT_LOST` at minus the craft's score, the craft erased
    (`ICampaignDebriefingWorld.LoseCraft`: its hunters stopped, its soldiers unassigned in every base, its followers sent home, the world's saved `craftLostMission` raised); survivors zero and the mission lost either way;
    a lost or aborted **base defense** loses every craft of the base in the stats too;
  - the **VIPs** (`SavedBattleGame::correctVIPStats` as `BattleState.CorrectVipStats`, the neutral VIPs counted with no score, the percentage test, the two rows) setting `SavedEnoughVips`;
  - the **sweep** and the title (`Title`, the string the window shows): a won or surviving mission recovers the conditional items, the special tiles (but the objective's type unless the deployment allows it) and every floor item,
    an aborted one only the craft's floor, a lost one (when somebody survives and the base stands) the craft's floor; a lost base defense sets `DestroyBase`;
  - the **recovered goods**: the alien alloys' divider (10 at a UFO, 150 elsewhere), the items' `recoveryDividers` (deployment, target, `STR_OTHER`; a divider below -1 multiplies), the recovery rows into the stores, the
    guaranteed items; then the **clips** and **medikits** from the rounds (`Rounds`, `RoundsPainKiller`...) in the mod's list order, with the statistical bullet conservation draws;
  - the craft **reequipped**, and for a defended base `ICampaignDebriefingWorld.FinishRetaliation` (the mission stays in progress when it may bring more UFOs and the base stands, else it and its UFOs are deleted), the
    base's crafts that are home reequipped, or a lost base removed (`RemoveLostBase`, `BaseLost`; not before the first month); the soldiers' armor backups restored (`CampaignState.RestoreBackupArmors`);
  - the **outcome of the deployment** (`Mission.Success`): a won mission with a base grants its research (`ICampaignMissionResearch.Grant`), the bounty item (scored as its tile type's row) and its counters and chooses
    its event (`EventToSpawn`, spawned by S7); a lost one its failure research, counters and event; the **UFO that waited on a mission site** is destroyed by a win or lifted again (`FinishIgnoredUfo`).
- **`battle.debriefing-unsupported` grew** (`BattleDebriefing.Refusal`), all of it before any change: research the port cannot grant for the state the grant will meet (every item a free research needs counts as
  possibly present or missing in the first base's stores; a lost defended first base is forecast on a copy of the campaign without it, as the grant goes to the next base), a custom counter at its limit and event weights past
  the range, for either outcome's rules; a hunter of a defended base (whatever the outcome) or of a craft that may be lost on the ground (an aborted mission or no survivor) with no original waypoint; a waiting mission-site UFO whose lift cannot be worked out,
  whatever the outcome (this last guard has no test: a restorable save cannot make it fail, as a null destination does not restore).
- **Saves:** `WorldSnapshot.CraftLostMission` is saved and read as `craftLostMission`. `BattleState.AddSavedVip`/`AddLostVip` are internal.

Tests (`BattleDebriefingFinishTests`, 60, `StrategicInterceptionTests`' save round trip, and `BattleDebriefingTests`' hunter refusal, which refuses the held and the aborted base defense since the branch audit): the craft lost by an abort with its hunter's waypoint
restored and the counter, kept by the craft's rule and by the deployment, unassigning its soldiers, and the hunter refusal (aborted: refused with the state unchanged; won: runs); the VIP percentage (won, too few saved), a
retreat keeping its saved VIPs and nobody back losing all, the neutral VIPs (alive in a win saved, dead or in a failed mission lost, a fake civilian skipped, no rows when enough were saved) and a VIP mission with no VIP;
the titles (a won site, an aborted site, too few VIPs, the mission's own texts, an alien base destroyed or intact) with the objective lines and the escape types' victory counts; the sweep of a won and an aborted mission
(special tile, floor items, the craft's floor), the objective's tile type (kept out unless allowed), the guaranteed and conditional items; the dividers (alloys at a UFO and at an alien base, STR_UFO, STR_OTHER, negative,
deployment first); the clips and medikits with and without the conservation (the draw order replayed, the totals bounded); the reequipped craft, the armor backups (a replaced armor over a transformed one) and a won
defense reequipping the crafts at home; the won and lost deployment's research, bounty, counters and event; the refusals (a counter at its limit, research that overflows the score for either outcome, research that only
overflows once the bounty is in the stores, event weights past the range) each leaving the state equal; the mission site's UFO destroyed, lifted, or crashed and destroyed; a lost base
defense (crafts lost with their scores, base removed, mission and UFOs gone), an aborted one, `RemoveLostBase` before and after the first month, and a won one with and without a multi-UFO retaliation, the mission found by region
when the base names none.

Left for the owning slice: the statistics, diaries and promotions (S6), `FinishBattle` and the exit (S7). Not tested: the waiting-UFO lift guard (above), a soldier of another base assigned to the lost craft (the save
refuses it, so the loop over every base has one base to look at), the conditional items, which a test fills by reflection on `BattleState`'s private list (S8a's next stage fills it now; the branch audit's test fills it that way too).

## S6 — Statistics, diaries and promotions (2026-12-04)

Reference: `DebriefingState.cpp` (`init`, `:517-815`), `SoldierDiary.cpp` (`updateDiary`, `awardBestOfRank`, `awardBestOverall`, `awardPostMortemKill`, `getScoreTotal`, the `getUFOTotal`, `getTypeTotal` and `getCountryTotal` maps), `SavedGame.cpp`
(`handlePromotions`, `inspectSoldiers`, `getSoldierScore`, `getAllActiveSoldiers`), `RankCount.cpp`, `Soldier.cpp` (`getWoundRecovery`, `promoteRank`, `addStunCount`), `BattleUnit.cpp` (`hasGainedAnyExperience`), `MissionStatistics.h`,
`BattleUnitStatistics.h`, `Mod.cpp` (`soldiersPer...`). Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) ("The statistics, diaries and promotions (S6)").

What the branch gained:
- **`BattleDebriefing.ProcessStatistics()`** (`BattleDebriefingStatistics.cs`), run once after `ProcessAfterUnits()`:
  - the totals over `Stats` (the civilians saved and dead, the aliens killed and stunned), the valiant crux, `AddActivityXcom` for the region and the country of the site, the rating (the defaults' five texts, or the mod's `missionRatings`
    with the highest score the total reaches, "" for none), `Total`, `Rating`, `PositiveScore`;
  - the new **mission statistics entry** (`MissionEntry`, added to the campaign: ID is the entry count, time, type, region, country, marker, UFO, race, success, score, rating, `daylight` from the battle's global shade, the injury list,
    valiant crux, loot value); the **best-of awards** among the dead (post-mortem kills, the best of each rank and overall, as the reference's loop gives them); each soldier's **stun count**, **Nike and Mercy crosses**, **days wounded**,
    **martyr medal** (up to ten) and **stat delta**, then `SoldierDiaryUpdates.Update` (`updateDiary`: the kills with their turns made unique, the mission ID, every counter, the `allUFOs`, `allMissionTypes` and `globeTrotter` flags) and
    `ManageCommendations` (Phase 6's `SoldierCommendations.Manage`): `SoldiersCommended` (the living soldiers with their awards) and `DeadSoldiersCommended` (the killed and missing, whether or not they earned a medal);
  - the **promotions** with `oxceAutomaticPromotions` (`CampaignState.HandlePromotions`, `inspectSoldiers`, `getSoldierScore`: one colonel becomes the commander, then sergeants, captains and colonels by the mod's soldiers per rank; with
    `fieldPromotions` only soldiers who gained experience): `Promotions`, and `Promoted` also holds the soldiers promoted above squaddie here.
- **Rules and options:** `soldiersPerSergeant`, `soldiersPerCaptain`, `soldiersPerColonel` and `soldiersPerCommander` (`CampaignDebriefingSettings`, defaults 5, 11, 23, 30); `CampaignOptions.FieldPromotions` (off) and
  `AutomaticPromotions` (`oxceAutomaticPromotions`, on), both in `Fields` so a mod's `fixedUserOptions` can set them. `MissionStatisticSnapshot` now holds `MarkerId`, `Time`, `Rating`, `AlienRace` and `InjuryList`.
- **Saves:** the new mission statistics entries are written after the ones the save has (`MissionStatistics::save`'s form), the diary's kill list and mission IDs grow from the state (`SoldierDiary::save`'s form), and the entries are
  read with all their fields. The reference conformance reader is not available; a round trip through the port's reader pins the form.
- **`battle.debriefing-unsupported` grew** by one reason in `BattleDebriefing.Refusal`: a mod's soldiers per sergeant, captain or colonel of zero with the automatic promotions on (the reference divides by it).
- **Left to S7:** `setBattleGame(0)` (the battle deleted) and the music; the instance does not delete the battle.

Tests (`BattleDebriefingStatisticsTests`, 64, and `StrategicInterceptionTests`' save round trip): the rating at every default threshold and with the mod's ratings; the entry's place, score and rating with the activity of the region and the
country; the valiant crux; a diary's counters, kill and turn made unique; the Nike and Mercy crosses and the stun count (and none for an aborted mission); the martyr medal up to ten; the injury list and wound counters; the stat
delta; the dead and missing counters and the commendation lists; a survivor's commendation announced; the best-of awards for a sergeant and none for a rookie; post-mortem kills; promotions (a squaddie to sergeant, the
commander, field promotions with and without experience, the option off); the refusal for a zero per rank; the statistics running once; `updateDiary`'s UFO, type and country flags; `getScoreTotal`; and the save round trip of the entries
and the diary; and, from the audit, the promotion choice among two soldiers (every weight of `getSoldierScore`, missions, kills, the psi branch and the first of equal scores), a soldier whose rule forbids promotion (not counted, but
still chosen, and left at his rank while the promotion is counted), the rank-strings cap, each of the three zero divisors named in the refusal, the best-of quirk with an earlier dead soldier and two dead units of two ranks, field
promotions by throwing (with and without the extended award system) and mana, the entry's type, marker and loot, the Nike cross's stun conjunct, the Mercy cross's no-kill conjunct and the martyr's own-death guard.

Not tested: `fieldPromotions` for a soldier on a transfer, the all-ranks colonel branch's counts beyond the single soldier cases, `promoteRank`'s own rank cap (the same condition as the inspection's, so it cannot be told apart), and the
written form against the reference reader. The unit keeps its kills with their battle turns after the diary takes them (the reference clears them); nothing may read `unit.Statistics.Kills` after `ProcessStatistics`.

## S7 — FinishBattle (2026-12-04)

Reference: `BattlescapeState.cpp` (`finishBattle`: the cutscene choice and the ending, `:3537-3660`), `DebriefingState.cpp` (`btnOkClick`, `:877-975`), `CutsceneState.cpp` (`init`), `SavedGame.cpp` (`canSpawnInstantEvent`),
`Soldier.cpp` (`setCraftAndMoveEquipment`, `autoMoveEquipment`, `isWounded`). Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) ("FinishBattle (S7)").

What the branch gained:
- **`FinishBattle`** (`IBattleCommand`, registered in `CampaignBattles` like `EndTurn`, through the runtime's fault path): refused with `battle.no-outcome` when no outcome is recorded (or no battle), otherwise `BattleFinish.Refusal` asks, before any
  change, for the next stage (`battle.next-stage-unsupported`: a next stage with a count other than zero, not for the aliens' crash; retired by S8b, where a stage the reference cannot generate is `battle.generation-failed`) and, unless an ending cutscene replaces the debriefing, `BattleDebriefing.Refusal`.
  `BattleFinish.Run` then runs, in the reference's order: `FinishBattleUnits` (not for the crash), `PrepareToUnits`, `ProcessUnits`, `ProcessAfterUnits`, `ProcessStatistics` and `btnOkClick`'s rules. The battle is deleted after a
  run (`setBattleGame(0)`; the campaign's battlescape flags were cleared by the debriefing's pass, except on the ending path, where no pass runs and the ended campaign keeps them), so the geoscape runs again and saves are allowed.
- **The cutscene** is `finishBattle`'s: the deployment of the mission type (else the UFO in the battlescape, with the custom mission's name for a fake underwater UFO), then its abort cutscene for an abort, its lose cutscene for a count of zero,
  else its win cutscene. A video with `winGame` or `loseGame` ends the campaign (`CampaignState.EndByBattleVideo`: the battle's own `else if`, so a video with both flags wins, unlike D4's rule at the other sites) and returns `CampaignEnded` with the video and, for an ironman game, `CampaignSaveRequested(Ironman)`; no debriefing runs. Any other
  cutscene is named in the report.
- **`MissionDebriefed(MissionDebriefReport)`** (contracts, `UnitLess` in the event audience): the title, success, aborted, rating, total, the rows with a quantity, the recovery heading, the mission statistics entry as the contract record `ReportMission` (what the window shows of the `MissionStatisticSnapshot` the campaign keeps whole, so the contracts name no campaign type), the lost craft, base lost and
  destroyed base flags with the base, the commended and dead commended soldiers, the promotions, the soldiers' growth, the containment states (refreshed), the missing items, the recovered-items page (`RecoveredItems`, fixed before the OK rules: the stores beyond what the battle found, vehicles and their ammunition skipped) and `StoresOverfull` (the stores' window), the cutscene, the event chosen and whether it opened, and the save the
  client takes after its windows (`Autosave` or `Ironman`, none before the first month). The window's own event (`CampaignEventOpened`) follows it. `CampaignSaveKind` and `CommendationAward` moved from `Oxce.Gameplay.Campaigns` to `Oxce.Gameplay.Contracts` (the layering test forbids the contracts naming campaign types beyond its allow-list, which is unchanged).
- **`btnOkClick`'s rules** (`BattleFinish`, only from the first month on): the event the debriefing chose runs when research has not interrupted it (`CampaignState.SpawnInstantEvent`, over a new `ICampaignEventScheduling.SpawnInstant`, which
  `CampaignWorld.SpawnInstantEvent` now returns); then, unless the base was lost, the wounded soldiers of the base leave their craft (`RemoveWoundedFromCrafts`) and each prison type still in state 2 is refreshed (`available > 0` and room, or none
  used, becomes 0). The pending containment decision is S10a's.
- **`battle.outcome-unsupported` is now `battle.outcome-pending`** (`BattleFlowReasons.OutcomePending`, a permanent hold; a mechanical rename in the sources and tests, by `sed`). The client's `OutcomeCode` shows the new code until S9.
- **`battle.debriefing-unsupported` grew** by two reasons in `BattleDebriefing.Refusal`: an event the deployment may choose that does not run on a copy of the campaign (`CampaignState.InstantEventReason`, `CreateShadow(withoutBattle: true)`), and
  `oxceAlternateCraftEquipmentManagement` on while a soldier has a craft (narrowed by the branch audit to a soldier with a layout who may be wounded: below).
- **The app's exit** (`HostSaveGuard.Close`, a new `finishBattle` argument, and `CampaignSdlCommand`) finishes the battle before its save through `HostSaveGuard.FinishPendingBattle`, which asks the new `IBattleOutcomeQuery` and sends `FinishBattle` only for a battle with a recorded outcome (an ended campaign or a campaign with a pending request is saved as before); a refusal writes no save and reports the refusal.

Tests (`BattleFinishTests`, 30, and `HostSaveGuardTests`): no outcome refused with nothing changed; the holds on commands, save and time while pending and their release; the next stage refused with state and stream unchanged and an abort with nobody
in the exit going on; the debriefing refused for the equipment option (only with a layout, the mission's base and after the first month); an event that cannot run refusing the debriefing and one that can run leaving the funds and the stream (not tried before
the first month or with weight 0); a failure event after the lost defense of the first base refused; a summoned unit not counted as a survivor by the refusal; a won battle debriefed end to end (rows, entry, battle deleted, saves and
time again, a second finish refused, the summoned unit gone); an abort with its penalty and the craft home; the aliens' crash on a deployment with a next stage and a `winGame` win cutscene (debriefed, no ending); a win cutscene and an abort cutscene
ending the campaign (with the ironman request) and a video with both flags winning; a cutscene that ends nothing named in the report and the lose cutscene for nobody alive; the event window after the report and its hold on the save; an interrupted
event chosen but not opened; the wounded soldier off his craft and an unhurt one staying, and only the debriefing's base losing its wounded (also after a lost defense); the autosave request for each option; before the first month none of `btnOkClick`'s
rules; the containment refresh (`RefreshContainment`: room, limits enforced and not, none used, a state other than 2); the recovered-items page and the overfull flag; a save after the debriefing reloading and advancing like the unsaved campaign; and the exit
(`HostSaveGuard.FinishPendingBattle` with no outcome, an ended campaign, a pending outcome and a refusal; `HostSaveGuard.Close` order and refusal).

Not tested: the containment refresh as the reference needs it (a sale from the debriefing between the recovery and the OK click; the port runs it at once, so only `RefreshContainment` itself is tested), a `regionList` or `randomMultiSoldiers` event drawing in the
trial (the stream is put back; only the failing event's draw is checked), `CampaignSdlCommand`'s closure beyond its one call (the helper it calls is tested), a save before the battle's end reloaded and finished, and the next stage. The recovered-items page reproduces the reference's order quirk (a vehicle's ammunition listed before the vehicle still shows), untested.

## S8a — Multi-stage missions, the battle's part (2026-12-04)

Reference: `BattlescapeGenerator.cpp` (`nextStage`, `:237-622`; `setDepth`, `setupObjectives`), `BattlescapeState.cpp` (`finishBattle`, `:3537-3616`), `BattleUnit.cpp` (`goToTimeOut`, `removeSpecialWeapons`, `isInExitArea`),
`SavedBattleGame.cpp` (`resetTurnCounter`, `applyEnviroEffects`, `removeItem`). Status: built, audit findings closed.

What the branch gained:
- **`BattleNextStage.Run`** (`BattleNextStage.cs`), the whole of what `finishBattle` and `nextStage` do before the new units are placed, on a battle the caller owns (a copy; nothing adopts it until S8b): `FinishBattleUnits`, the mission type becomes
  the next stage, `NextStageUnits`, `NextStageItems`, the custom deployment's and mission's next stages (`NextOf`: "" when there is none or the mod lacks it), the stage deployment (`getDeployment(missionType, true)`, or the custom mission's), the turn limit,
  chrono trigger and cheat turn, the terrain pick (the first draw; a deployment with no terrain refuses), `setDepth`'s next-stage form (the terrain's range always draws), the enviro effects (the three condition draws, reset to none without effects), the map script
  (`BattleGenerator.ResolveScript`, the terrain's pick then the deployment's), the map (`BattleMapGenerator.Generate` with no craft, no UFO and no starting condition, the deployment's custom UFO) swapped in with `BattleState.ReplaceMap`, the ambience, the map
  block items (`BattleGenerator.CreateMapItems`) and the objectives (`SetupObjectives`). It returns `BattleNextStageResult`: the deployment, the terrain, the deployment's shade (the global shade is set by S8b after the units are placed, `:767`), the items that
  go to the next stage's craft tile (`takeToNextStage`, in the reference's order) and the generated map.
- **`BattleState.NextStageUnits`** (`BattleNextStageUnits.cs`): living X-COM units drop the units they carry; a unit past its out threshold falls (`InstaFalling`), drops its inventory and leaves one body item per tile it covers; every alien, civilian and, after an
  abort, X-COM unit outside the exit area (standing or lying) goes to timeout (`GoToTimeOut`: the status, and an X-COM unit's stun of at least its health) with its AI and visible lists cleared; a live hostile unit under its own control is counted (`aliensAlive`) and one
  mind-controlled or surrendering drops its inventory; every unit leaves the map. The banned armors: all banned X-COM units but the first go to timeout, the first too unless every X-COM unit left is banned, when it is stunned instead (three times its health).
  **`NextStageItems`**: the sort of `nextStage` (recoverable or soldier-body items nobody holds and not primed: all of it when no alien is left or the chrono trigger wins, else by tile; special weapons follow an active owner; items of a unit in timeout or of a player-faction
  owner stay; loaded ammo goes with its weapon, before it; the rest is removed), the special weapons of units out of the game dropped, `resetTurnCounter` (turn 0, X-COM's side, before the game, no cheating).
- **`BattleNextStage.Trial`**: `BattleFinish.Refusal` now calls it for a next stage with a count other than zero. It restores a copy of the battle, runs `Run` on it with the stream put back afterwards and returns `battle.generation-failed` for what the reference throws on
  (a missing script, no terrain, a failed map), and the plain `battle.next-stage-unsupported` for a stage that generates (S8b adopts it and retires it). Without the terrain files S8b's refusal is `battle.no-terrain-files`.
- **Changes to the battle state:** `Map` is replaced through `ReplaceMap` only; `TerrainId`, `MapScriptId`, `AlienCustomDeploy`, `AlienCustomMission`, `GlobalShade` (S8b) and `CheatTurn` are settable, and `Aborted` too (the copy carries the live battle's).
  `BattleGenerator.ResolveScript`, `CreateMapItems`, `SetupObjectives`, `PickOne` and `PickDepth` are internal for the stage.
- **Left to S8b:** `setAborted(false)`, the shade, the X-COM units placed (a spawn node or near a friend), the carried items on the craft tile (`TakeToNextStage`), the race, the civilians and aliens, the music, the light, the copy adopted, the soldiers' armor and the briefing.
  The stage's `Phase` and the new-stage lighting are S8b's too.
- **The armor transformation** (`BattleNextStageArmor.cs`, `:556-592`): `BattleState.TransformNextStageArmors` runs in `ApplyEnviroEffects` after the three condition draws, over every unit that began on X-COM's side and wears an armor the stage's environment names (it
  draws nothing from the game stream; the recolor uses the battle's own `Seedless`, as the reference's `RNG::seedless`). A soldier: `ChangeSoldierArmor(id, target, transformed: true)` (the campaign is changed only when S8b adopts the stage) and the unit takes the constructor's numbers for the
  new armor through `BattleUnit.UpdateArmorFrom` (`ArmorId`, `ArmorSize` and `OriginalArmorId` have an internal setter now; armor, size, movement, move costs, vision, statistics, sides, recolor and banned flag, time units and energy full, health and mana only capped, morale, stun and the rest kept),
  then `UnitEquipment.ReplaceSpecialWeapons` (`removeSpecialWeapons`, `setSpecialWeapon`: the old items leave with their ammunition, new ones get new IDs). Any other X-COM unit (a tank): the same without the soldier and the weapons. A target armor the mod lacks cannot reach here
  (the rule load refuses it); the code still refuses it as a generation failure.
- **Carried unit and the exit test (settled):** the reference's `isInExit` reads `getTile(u->getPosition())`, and picking a unit up sets its position to `invalid` (`TileEngine.cpp:5782`, set again to the tile when it is dropped, `:5773`), so a carried unit is in no exit area; the port's
  `RestingPosition` (null while carried) is the same. A soldier carrying one is dropped at his feet first (the reference's first loop), so it lies where he stands. Tested.

Tests (`BattleNextStageTests`, 19, on the `Areas` arena with `BattleNextStage.Run` on a restored copy): a won stage (the living and their things stay, recoverable items go on, a body goes home, a primed grenade is lost, units off the map, turn reset, a new map and
the stream used); an alien left (timeout, its AI gone, and its things staying; the entrance item home, the exit item on, other tiles conditional, none on no tile); a loaded weapon and its ammo together; an abort (the soldier outside the exit and an outside soldier in timeout and
knocked out, the one in the exit and everyone without an abort going on); banned armors (one among free, all banned, none in the condition's list); a unit past its threshold falling with its things sorted and a body made; a carried body dropped; the chrono trigger's auto win; the
custom deployment and mission moving to their next stages and to none; the stage's turn limit, size, terrain, script and objectives; the same stream making the same stage; the trial refusing a stage with no terrain with the stream, the map, the units and the items unchanged, and
refusing a stage that generates with the stream unchanged; the armor transformation (a soldier's new armor with health and mana capped, full time units and energy, new sides and statistics, morale and stun kept, the old special weapon gone and the soldier's change recorded; the same armor
still making the special weapons again with new IDs; a tank's armor without the soldier record or new items; the live battle, the stream and the units unchanged by the trial); a carried unconscious unit outside the exit against a lying one inside and one a soldier puts down in the exit; a surrendering
and a mind-controlled alien dropping its weapon and not counting as fighting; a special weapon going on with an active owner and removed with a fallen one.

The audit's findings are closed (`BattleNextStageStageTests`, 11 more tests): a transformed unit's special ability is the new armor's alone (`BattleUnit.SpecialAbilityAfterArmorChange`, not saved, so a load brings the unit rule's back as the reference's constructor does); the stage's draws
(terrain, the terrain's depth range even at 0, the three conditions) replayed against the reference's order on 24 streams; the deployment's environment over the terrain's and the terrain's when none is named, and the reset to none; the deployment's depth range over the terrain's;
the refusals for a missing deployment, an unsupported size, a missing terrain, a missing script and a map that fails to generate, and for a missing soldier or target armor; the unresearched item going home in a won stage; an END_POINT body going on or staying conditional; a soldier with no recorded
original armor remembering the one he wore; the trial answering any exception of the port's own (`InvalidOperationException`, `ArgumentException`, `KeyNotFoundException`, `InvalidDataException`, `IndexOutOfRangeException`, from the restore too) with a refusal and its text instead of leaving the finish command (S8b: `battle.generation-failed`, ADR 0044).
`ReplaceMap` clears `CraftInventoryTile` (S8b recomputes it). A mod whose armor lists too few corpses leaves no body for a fallen unit, as the casualties and the debriefing do (ADR 0041).

Not tested: the map items created for the stage (the fixture's blocks have none), the stage's map-script pick order against the deployment's (the fixture's scripts are single, so they draw nothing), a falling unit's loaded ammunition, a next stage the mod lacks (the rule load refuses it, so `NextOf`'s guard is unreachable),
a transformation for a unit with no unit rule (the restore refuses it first) and Cydonia's first stage (the tests use the synthetic `Areas` arena). The armor test fixture gives the soldier's armor the melee RAM, because the psi amp of the base rules needs psi skill.

## S8b — Multi-stage missions, the new stage (2026-12-04)

Reference: `BattlescapeGenerator.cpp` (`nextStage`, `:624-769`; `deployAliens`, `deployCivilians`, `placeUnitNearFriend`, `setMusic`), `BattlescapeState.cpp` (`finishBattle`, `:3607-3616`), `BriefingState.cpp` (the constructor with no craft or base).
Status: built, audit findings closed (`.agent-tmp/audit/battle-outcome-S8b.md`), the driver verifies.

What the branch gained:
- **The stage's units part** continues `BattleNextStage.Run` after `SetupObjectives` (`PlaceUnits`): `BattleState.PlaceNextStageUnits` (`BattleNextStagePlacement.cs`) places every X-COM unit that is not out, in unit order: its turns since stunned and spotted reset,
  the first one with a soldier selected, a spawn node of the X-COM rank (the draw) else a place near a friend, then `CraftInventoryTile` (the first unit's position) as every placed unit's inventory tile and `PrepareNewTurn(fullProcess: false)` (the time units and energy regained, a kneeling
  unit stands); every unit forgets what the factions knew (turns since seen 255, tiles last spotted -1). It throws the reference's two errors (no unit placed, not all placed), and the selection moves on (`SelectPlayerUnit`) when the selected unit is out or not X-COM's.
  `PlaceTakenItems` puts the carried-on items back into the battle (`takeToNextStage`): an item on the ground lies on the craft tile, and a body's unit lies there too (`SavedPosition`).
- **Race, civilians, aliens** (`AlienDeployment.Deploy` and `CivilianDeployment.Deploy`, the first stage's code): the race is the deployment's, else the mission site's in the battlescape, else the alien base's (`ICampaignDeploymentHandOver.TargetRaceInBattlescape`: the first site
  in the battlescape whatever its race, then the first base); the alien custom deployment when it has data, else the stage's deployment; no UFO is on the map (aliens never spawn outside it unless `forcePercentageOutsideUfo`), no UFO damage; civilians before the aliens for a positive
  `civilianSpawnNodeRank`, else after; `ClearReinforcementsMemory` (`deployAliens` resets the memory at each stage). The aliens' facing test reads the first unit's position, or its `SavedPosition` when it is off the map: `(-1, -1, -1)` for a unit sent to timeout and the craft tile for an unconscious unit whose body came along (`PlaceTakenItems` gives its unit the craft tile).
- **The end of the stage:** `Aborted` false, the music (the deployment's draw, else the terrain's, else none), the global shade (the deployment's shade as it is, even `-1`: the lighting reads it arithmetically), the personal light as at the first stage, `CalculateLighting(Ambient)` and `Validate()`;
  `BattleState.DeploymentId` follows the stage (it is settable now).
- **The adoption** (`BattleNextStage.Trial` / `Adopt`, `BattleFinish.StartNextStage`): `Trial` makes the whole stage on a copy with the stream put back and gives the refusal (`battle.generation-failed` with the reference's text for what it throws on, and for any exception of the port's own;
  `battle.no-terrain-files` without the files); `Adopt` makes it again on a fresh copy with the draws kept (the same stream makes the same stage), and the copy replaces the battle through `SetBattle` (`FinishBattleCommand`): phase briefing, turn 0, the briefing lines and craft or base of the old battle
  (`BriefingState(0, 0)` renames nothing), `BriefingOpened`, the events cleared. The soldiers' armor changes of the copy (`SoldierArmors`) are applied to the campaign (`ChangeSoldier`): the new armor, and `transformedArmor` only if none is remembered yet. `FinishBattle` returns `BattleStarted(stage, deployment)`;
  no debriefing runs and the campaign keeps its craft, base and UFO in the battlescape. `battle.next-stage-unsupported` is gone (the constant too).
- **Left to later branches or untested:** `setVisible(false)` (the port derives visibility); the reference's `highestSoldierID` is unused there and not ported. The plan's "the final mission's last stage won ends the campaign (`wingame`)" is the S7 cutscene path, which a stage with no next stage already takes.

Tests (`BattleNextStageAdoptionTests`, 10, `BattleNextStageDeploymentTests`, 11, and the S8a classes with stage deployments that have aliens): the soldiers placed with the new turn, the craft tile, the selection and the new aliens; an abort leaving only the soldiers in the exit placed; the carried items and a body on the craft tile; the wave memory reset;
no alien placed and no soldier left refusing with the stream unchanged; a stage with no race refusing; the music, the shade; `FinishBattle` entering the stage (the same stream as a trial run, the briefing, the save round trip of the stage, then the briefing confirmed and the first turn started) and refusing a stage that cannot generate with nothing changed;
the soldiers' armor on the campaign remembering the original once (the chained case against the checked mutation, and the fresh case). The audit's closing tests: the aliens facing the craft tile when the first unit is an unconscious soldier whose body came along (odds forced to 100; the checked mutation reads the invalid position) and the invalid position when it went to
timeout (this one does not tell `(-1, -1, -1)` from `(0, 0, 0)` apart, as the two points differ by 1.4 tiles); `not all xcom units placed` (a unit too wide for the map); the race from the first mission site in the battlescape even with no race, then the alien base; the alien custom deployment's next stage with data, without, and with none;
the civilians before the aliens (the unit IDs) and after them (the stream); the selection moving to a unit with no soldier when the selected one is out; the terrain's music and the light of a shaded stage and of the invalid shade `-1` (the light is `15 - shade`, so 16); the trial and the finish without terrain files (`battle.no-terrain-files`) and with files the port cannot read
(`battle.generation-failed`, nothing changed); the app's exit finishing a won multi-stage battle into the next stage's briefing, which the save then holds. Not tested: a stage after a base defense, and a Cydonia-sized stage with the rest of the plan's S8b acceptance list, which moved to S11 (`docs/phase-7-plan.md`, S11 row).
- **The reload of a stage's briefing** is the first stage's reload (`CampaignBattles.cs`, a battle before turn 1): `BriefingOpened` is derived from the briefing lines the save keeps (the stage keeps the old battle's lines, which a first stage with a briefing has, so the reload is "opened"; a first stage briefed
  with empty lines reloads as not opened and its stage likewise), and the craft or base the briefing names comes from the campaign's flags in the battlescape, which the next stage leaves set.
- **The app's exit** now enters a won multi-stage battle's next stage and saves it in its briefing (`HostSaveGuard.FinishPendingBattle` sends `FinishBattle`, which succeeds): a save the reference never writes, as it saves no battle that is over; it is the port's one way to keep the won stage when the player quits (ADR 0044).

## S9 — Battlescape client, the end (2026-12-04)

Reference: `BattlescapeState.cpp` (`btnAbortClick`, `finishBattle`), `AbortMissionState.cpp`, `AliensCrashState.cpp`, `DebriefingState.cpp` (the constructor, `init`'s lists, `applyVisibility`, `btnStatsClick`, `btnOkClick`).
Status: built, audited; the findings are closed (below).

What the branch gained (all in `Oxce.Engine/Battlescape`; the rules are unchanged):
- **`BattleEnding.Finish`** (`BattleEnding.cs`) is the client's one `FinishBattle`: it sends the command and answers the screen that follows: `BattleDebriefingScreen` (since Phase 8 branch 4 S16 `DebriefingState`) for a `MissionDebriefed`, the next stage's `BattleBriefingScreen` for a `BattleStarted` (the view model forgets the
  old battle first: `BattleViewModel.Forget`), `BattleEndingScreen` for a `CampaignEnded` (the cutscene that ends the game: the ending and the video's name; the video is presentation), or the rules' refusal with nothing changed.
- **The abort button and key** (`BattlescapeClient.AbortKey`, `a`, and a third turn button): `QueryAbort` and the selected unit open `BattleAbortScreen` (the window at (160, 128): the lines of the rules' counts, labelled for the craft or the entrance, the exit line when it shows, none for a base defense; counts with the
  plural forms `id_one` and `id_other`, `BattleUiContext.Count`). OK (Enter or the button) sends `AbortMission`, hands the recorded outcome to the battlescape and closes; Cancel (Esc, the abort key or the button) closes. A rules refusal stays on the window as its code. When the rules give no window
  (not X-COM's turn) the click is refused with `battle.abort-unavailable`, a name of the client's. The abort entry left `LaterButtons`. The command names the selected unit, or else any live unit this client controls for the side on turn (`BattleUnitView.IsOut`; the reference's button needs none), and
  `AbortRefusal` no longer asks for an X-COM original faction, so a client with every unit marked done or a mind-controlled alien selected opens the window and aborts as the reference does. Counts use `BattleUiContext.Count`: `id_zero` for 0, the form of `PluralSuffix` (`OneSingular`'s until the language
  loading sets the language's own rules, ADR 0044), then `id_other`, else the id.
- **The end of the battle** (`BattlescapeClient.FinishIfOver`): once an outcome is recorded (the end turn run's `BattleOutcomePending`, or the abort's) and no replay, next-turn screen or window is up, the client finishes the battle and the result replaces it on the stack. A refusal (the debriefing the campaign cannot run,
  `battle.generation-failed`) stays as the message with the battle still pending, and every input tries again. The pre-battle inventory's close that ends the battle (no live soldier or alien) finishes the same way, and its next close tries the finish again when the first was refused (the outcome is recorded, so `StartFirstTurn` is not sent again: the re-audit's RC-M2). `BattlescapeClient.OutcomeCode` is retired.
- **`BattleCrashScreen`** (`AliensCrashState`, which replaced it in Phase 8 branch 4 S15): the briefing whose aliens all died shows it instead of holding; OK (Enter, Esc, button) runs `FinishBattle` (the debriefing alone) and the debriefing screen replaces it.
- **`BattleDebriefingScreen`** (`DebriefingState`, which replaced it in Phase 8 branch 4 S16): the three pages of `btnStatsClick` (key `s` or the button; its label names the next page): the stat rows, the recovery rows under their heading (the bounty heading when the report names none), the total and the rating; the soldiers' growth ("+n", the mana in the
  psionic strength column when the mod's mana option is off, the mana's when it is on, heading included: `MissionDebriefReport.ManaEnabled`); the recovered items. OK (Enter, Esc, button) closes the screen, which returns to the geoscape (the host polls the deleted battle). Sell (`v`) and Transfer (`t`) of the loot page are refused with `battle.debriefing-sell-unsupported (Phase 8, SellState)` and
  `battle.debriefing-transfer-unsupported (Phase 8, TransferBaseState)`.
- **Two clients and the ending** (audit H3, H4): the ironman save a battle-ending finish requests (`CampaignSaveRequested`) goes to the host through `BattleUiContext.SaveRequested` (the geoscape's `SaveRequested`); a client that lost the race to send `FinishBattle` shows the debriefing,
  next-stage briefing or ending it hears in its feed (`BattleEnding.Next`), as `MissionDebriefed` and `BattleStarted` reach every viewer. The report gained `SellShown` (`_showSellButton`, from `BattleDebriefing.SellShown`) and `ManaEnabled`; `BattleUnitView` gained `IsOut`.
- **Left out, for the owning slice:** the windows `btnOkClick` pushes after the screen (the event, the commendations, the promotions, the missing items, the containment and the stores) and the autosave the report asks for (`report.Save`): S10b. The soldier page's tooltip of a heading, the ammo indentation and
  colour of the loot rows (the report does not name the item's kind), the base-count test of Transfer, the lists' caps (the reference's 80 and 120 pixel lists; many rows overrun the total), a key for the stats, sell and transfer buttons (the reference takes clicks only)
  and the abort key while an action menu is open (the reference's button works over the menu) are presentation approximations. The cutscene a deployment names before the debriefing (`Report.Cutscene`) is Phase 8's playback: the score page names it. The game-ending battle's geoscape
  resumes on an ended campaign: the statistics screen after the ending video is Phase 8's.

Tests (`BattleEndClientTests`, 17, and the rewritten `BattleClientTurnTests` and `BattleScreensTests` ends): the abort window's counts with the exit line, OK finishing into the debriefing and OK closing it to the geoscape; the button, Cancel (key, button, the abort key) leaving the battle untouched; the OK button and a base defense with no lines;
the refusal by name off X-COM's turn; a won battle ending in the debriefing with its three pages, the Phase 8 buttons and the geoscape; a debriefing the rules refuse staying on the battlescape and trying again; the soldier page's cells by the mana option and its headings; the score page's recovery heading, the sell buttons by the report and the loot and cutscene lines; a rules refusal staying on the abort window; the abort with every unit done and with a mind-controlled alien; the crash window, its refusal
and the unexpected answer; the ending screen and the ironman save request; a client that lost the finish race; the counted strings; a won stage ending in the next stage's briefing, the inventory and the battlescape with the old battle forgotten (`BattleFinishTests` and `BattleDebriefingFinishTests` pin the report's new fields).
Checked mutation: without the `FinishIfOver` call in `Revealed` the abort tests fail; the audit's fixes are each pinned by a test that fails without them (the closing report lists them).

## S10a — The containment decision (2026-12-05)

Reference: `ManageAlienContainmentState.cpp` (`resetListAndTotals`, `dealWithSelectedAliens`, `updateStrings`, `btnCleanupClick`), `Base.cpp` (`cleanupPrisons`, `getUsedContainment`), `DebriefingState.cpp` (`btnOkClick`'s refresh and pushes).
Status: built, audit findings closed.

What the branch gained (`Oxce.Gameplay`; `Campaigns/CampaignContainment.cs`, `Contracts/ContainmentContracts.cs`):
- **The decision.** `FinishBattle`'s report, after `RefreshContainment`, raises one decision (ID, base, prison type) for each prison type still in state 2 that the base cannot hold (`CampaignState.RaiseContainmentDecisions`, ascending prison types, none twice, none for a lost base). "Cannot hold" is the screen's overcrowded
  test: `available == 0 || storageLimitsEnforced` and used above available (so state 2 with room in a prison and the limits off never becomes one). The decisions are campaign state held outside the snapshot; `IContainmentQuery.QueryContainmentDecisions` shows each as the screen does (space, overcrowded, Transfer and cleanup shown,
  the kill and sell actions the options allow, the list with the sell price and the interrogations; research that holds an alien not in the stores is a row with none stored).
- **The holds.** A time preflight (order 113, after the event windows) and a save gate refuse with `containment.pending` while one is pending; the host's exit then writes no save through the existing save refusal. The decision is not in the shadow copies' way (a transient copy).
- **`ManageContainment`** (`dealWithSelectedAliens`): the selected live aliens leave the stores and are killed (the armor's recoverable geoscape corpse added, as the reference looks the unit up by the item's name) or sold (funds and income by `getSellCostAdjusted`, as Phase 6's sale prices them). Which the screen's OK does follows the options: it sells exactly when
  `canSellLiveAliens` and not `retainCorpses`; the Sell button needs both. So kill is refused in the first case (`containment.kill-unavailable`) and sell without the option (`containment.sell-unavailable`). Refused: an unknown decision (`containment.no-decision`), an item that is not a stored live alien of the type, a repeat or a quantity of zero or less
  (`containment.selection-invalid`), a quantity beyond the stock (`containment.beyond-stock`), and a selection after which the prison type still would not hold the rest (`containment.still-overcrowded`, the hidden OK). The origin of the screen is the battlescape's, so the storage-overfull sell screen after it is not pushed.
- **`CleanupPrisons`** (`cleanupPrisons`): the type's interrogations end (the scientists back, one alien each to the stores) and its incoming prisoners are delivered; refused unless the screen shows the button (overcrowded, and the prisoners in transfer and interrogation alone exceed the space: `containment.cleanup-unavailable`).
- **Closing.** After every command the decisions whose prison type now fits (or whose base is gone) close, so Phase 6's transfer commands close one; the two commands report whether theirs closed (`ContainmentManaged`, `PrisonsCleaned`), and a closing by any other command is announced by `ContainmentDecisionClosed` after its events. The two commands are exempt from the event window's gate, because the reference opens the event window last, under the containment screens.

Tests (`BattleContainmentTests`, 19): the decisions raised for state 2 types that overflow, in order, with the view; one raised by `FinishBattle` for a surrendered alien over a full prison; the limits-off base with no prison while another has one (the decision raised through `FinishBattle` and killed to zero) and the limits-off prison with room (none); time, saves and the exit's save refused until answered;
the save after the close reloading and advancing like the control; the kill with its corpses (none for a non-recoverable corpse or an alien item with no unit) and the refused partial kill; the refused selections; the options choosing kill, sell (funds and income) or both; the funds-range refusal and the unavailable sell-price script (no price shown, sale refused); the cleanup of an interrogation and incoming prisoners and its hidden button; a stores change and a Phase 6 transfer closing
the decision, announced by `ContainmentDecisionClosed`; the two commands answering under an open event window while another command is refused. Checked mutation: without the raise in the report, the hook after commands, the still-overcrowded refusal, the `available == 0` branch, the event gate's exemption, the corpse conditions, the income, the funds-range or price-unavailable refusal or the closed event, the tests above fail. `CampaignCapabilityRegistryTests` lists the new preflight.

## S10b — The client's windows after the debriefing (2026-12-05)

Reference: `DebriefingState.cpp` (`btnOkClick`), `PromotionsState.cpp`, `CannotReequipState.cpp`, `ManageAlienContainmentState.cpp` (`updateStrings`, the buttons). Decision: [ADR 0044](decisions/0044-battle-outcome-intentional-differences.md) ("The windows after the debriefing (S10b)").
Status: built, audit findings closed.

Built:
- **Rules.** `MissionDebriefReport.PromotedSoldiers` (`ReportPromotion`: id, name, rank string, base name; `CampaignBattles.PromotionRows`, each base's soldiers then the soldiers in transfer to it; empty after a lost base); `ReportMissingItem.CraftName` (the craft's custom name, `Craft::getName`). `IContainmentQuery` and `ICampaignEventWindowQuery` registered as adapters so a session handle publishes them. The event window's gate admits only the debriefing's two screens: a Sell quote at an overfull base with the limits on, a Transfer quote out of a pending decision's base, and the order of such a quote (ADR 0044).
- **Client.** `CampaignUiSession.Containment` and `EventWindows`; `BattleUiContext.After` (`BattleAfterHooks`: the two queries, `BaseName`, `OpenBase` = the geoscape's `OpenBases(baseId)`, the rules), set by `GeoscapeClient.OpenBattle`. `BattleAfterScreen` (new) replaces the debriefing when its OK closes it (`BattleDebriefingScreen.Close`; no hooks means the old close) and shows the storage error and the stores (OK opens the base screens and the sequence waits for them), per prison type from the highest the containment error and screen (rows with arrows, kill or remove, sell, transfer to the base screens, cleanup, `g` refused with `containment.global-unsupported` while OK shows; OK and Sell follow the selection while Cancel, Transfer and Cleanup follow the decision, which is always overcrowded, so Cancel never shows; the window closes when the rules close the decision, polled) or the no-containment message, the missing items, the promotions, the event (OK sends `AcknowledgeCampaignEvent`; an ending replaces the sequence; an event another client answered is skipped by the poll or the refused OK; the follow-ups of its OK are the first base's storage warning with its stores (OK opens the base screens) and one window with `event.follow-ups-unsupported` for the cutscene and the articles), then `SaveRequested(report.Save)`.

Tests (`BattleAfterScreenTests`, 23): the order after a debriefing with the stores, two prison types, the missing items, the promotions and the event (the highest type first, the kill button hidden while overcrowded, the save asked for last and not refused); a lost base showing only the event; a report that opens nothing closing at once with its save and a host with no hooks closing without one; the state of 1 message and a state of 2 with no decision opening nothing; the window closing by itself when another command closes its decision, and `g` refused by name; the Transfer button opening the base and the Cleanup button running only where the screen shows it, with the rows following the stores; the options choosing the buttons (the three-button sell, and the only button selling when corpses are not retained) and the sale paying; Cancel hidden and Escape answering nothing while Transfer stays; the arrows between three rows with their wrap, Left, and the mouse (button, strip, row); an event another client answered skipped (by the poll and by a refused OK) and an event window already gone; the follow-up window; the missing items' craft name and its default; the error windows' base name argument; a soldier in transfer among the promotions; a rules refusal staying on the window; an event whose cutscene ends the game replacing the sequence by the ending; the session's two queries; `PromotedSoldiers` from a real finish (rank string, base name); the gate (a sale at an overfull base only with the limits on, a transfer only from the base of a pending decision, an order by its quote, a purchase refused); `GeoscapeBattleHostTests` pins the host's wiring of the hooks (queries, base name, base screens); `BattleFinishTests` and `BattleDebriefingRecoveryTests` pin the missing items' craft name. Checked mutation (each one at a time, the file touched on restore): without the `Close` route, the save request, each gate condition or the order's quote lookup, the promotion rows and the transfer walk, the descending order, the poll's refresh, the refused OK's skip, the event step's skip, the session's containment route, the Cancel and Transfer condition, the global key's condition, the cleanup button's condition, the state-1 notice, the `DestroyBase` guard, the event step, the `g` message, the ending, the follow-up window, the craft name (screen, recovery, report), the base-name arguments, the host wiring, the sell button of the two-button case, the pointer's button and strip and the Up, Down and Left keys, the tests above fail. Not mutation-checkable: `BattleFinish`'s `DestroyBase ? []` for the promotions (a lost base has no soldiers to list either way); the lost-base finish test asserts the list is empty.

## S11 — Acceptance (2026-12-05)

Reference: none new (the acceptance of S1-S10b). Plan: S11's row and "Acceptance" in [the branch](phase-7-plan.md#branch-7--battle-outcome).
Status: built, audit findings closed.

What was built (tests, plus one rules fix):
- **`BattleAcceptanceFinish.Finish`** (tests): aborts a played battle that has no outcome (the abort refused by a later branch's name is recorded as not finishable) and sends `FinishBattle`. After a debriefing it checks the campaign validates (a restore of its state), no battle remains, the mission statistics hold the battle with the report's type, success, score and rating, every soldier who fought is in the memorial or a base
  (or in transfer) with the mission in his diary, the region's and country's X-COM activity grew by the report's total, each recovered item and alien has grown the mission base's stores by exactly the reported quantity since before the finish (read before any containment decision is answered; the re-audit's RC-M1), the craft that fought is on its way home (mission complete) or was lost as the report says, nothing is left flagged in the battlescape, the mission site is gone and a landed UFO stays after an abort and goes after a win, the survivors have the growth the report lists added to their statistics and the wounds the health their unit lost gives (none when unhurt), the deployment's research opened by the outcome is open, no craft heads for a target that is gone, every containment decision is answered (cleanup where shown, then kill or sale; time and saves refused until then), and the save written after the debriefing has no battle, holds the new statistics entry in the reference's keys and reads back advancing like the never-saved campaign (the loot value is required only when the entry has one, as the reference omits a zero). A refusal must be one of the three named codes (`battle.debriefing-unsupported`, `battle.generation-failed`, `battle.return-from-mission-script-unsupported`), with the campaign and stream unchanged. Results and costs go to `artifacts/private-battle-acceptance-finish.json` and `-finish-timings.json`.
  It runs at the end of `PrivateBattleGenerationTests.AssertPlaysOrIsRefusedAtTheBriefing` (after the ten turns, and for a battle that ends in the aliens' crash) and `PrivateBattleSaveTests.AssertFreeUnitWalks` (after the four).
- **`PrivateBattleOutcomeAcceptanceTests`** (private, short runs): the vanilla chain (the farm landing through the deployment request saved and reloaded while pending, the battle with its turns and reloads, the abort and `FinishBattle`, the save after it, the saved and the never-saved campaign run on to the month's report and are equal there, the report's rating equal to the closed month's research score and regions' activity, and its acknowledgement); a won farm landing (half the aliens stunned, half dead: success, 65 items and aliens recovered into the stores); Cydonia's two stages on the corpus' rules (the farm battle given `STR_MARS_CYDONIA_LANDING`: the win, the trial and `FinishBattle` into `STR_MARS_THE_FINAL_ASSAULT` on the Mars terrain, the stage saved in its briefing and first turn and reloading as the same battle, its win ending the campaign with `Ending == 1`); and each private active-battle save aborted and finished, the vanilla ones debriefing and Rosigma's refusing the abort by branch 8's combat script. Cydonia's first stage is the farm map renamed: no corpus save has the Cydonia mission to start a landing from, so the landing's own generation is not run there (the final assault is, from the corpus' files), and the exit's soldiers moving on with the others left is pinned by S8b's adoption tests. S8b's tests also pin `not all xcom units placed` (`BattleNextStageDeploymentTests.cs:105`) and the race from a site or a base (`:122`), which the earlier "## Next" listed for this slice.
  These use the campaign with `oxceAlternateCraftEquipmentManagement` off: the corpus' saves have it on, and the debriefing then refuses with the Phase 8 reason where a wounded soldier's reserved equipment would move, which is what the long classes record for them.
- **`BattleMultiStageAcceptanceTests`** (public rules): a two-stage mission (abort from the exit, `FinishBattle` into the second stage, the stage saved in a turn and reloaded playing the next turn alike, the last stage's win recovering the earlier stage's entrance (guaranteed), field (conditional) and exit (carried) items, measured against a control with no items; an abort of the last stage with nobody in its exit recovering nothing, as `ConvertRecoveredStats` does; the last stage's `winGame` cutscene ending the campaign with `Ending == 1` and no debriefing).
- **Rules fix found by the acceptance:** `CampaignState.KillSoldier` did not clear the soldier's equipment layout as `Soldier::die` does, so the live memorial differed from the save the writer produced (which clears it). Pinned by `BattleDebriefingUnitsTests` (the dead soldier's layout).

Decisions and findings:
- **The next stage is still made twice** (a trial, then for real): the whole `FinishBattle` into Cydonia's final assault (50x50x4) costs several times the trial alone (the figures are in the performance baselines' "Battle end" section), once per stage change, so no handoff of the trial's copy and stream to `Adopt` was made.
- **No reference conformance reader exists for a campaign save** (only `BattleSaveConformance` for `battleGame`), as S6 said: the post-debriefing save is checked for its shape (two documents, no `battleGame`, the statistics entry's keys) and its reload.
- **Not done:** the plan's TFTD and base-defense debriefings run in the long classes only (their ten turns take over 25 minutes in Debug); no corpus debriefing raises a containment decision (the farm base holds no prison; `AnswerContainment` ran on an empty set there), so the decision's flow on a debriefing is accepted on the public rules only (`BattleContainmentTests`), and the Phase 8 corpus run owns the rest; the Rosigma battles stay refused at the briefing and in their saves by branch 8's scripts, and the acceptance records them as not finishable. The ending video is Phase 8's.

## Branch audit closures (findings A and B)

The branch audit's findings files are `.agent-tmp/audit/battle-outcome-branch-{A,B,C,X}.md`; A and B are closed here, C and X in the next section.

- **A-H1** (a hunter with no original waypoint at a defended base): `CampaignWorldDebriefing`'s refusal now asks for every defended base whatever the outcome (`stopHuntingXcomCrafts` runs before the outcome matters),
  and for the battle's craft only when it may be lost on the ground. `AHunterWithNoOriginalWaypointRefusesAForcedDebriefingOfABaseDefense` asserts the refusal for the held and the aborted defense; ADR 0044 (S5b) and
  the refusals above say so (A-M3). Checked: with the old condition (the outcome first) the held defense is not refused and the test fails.
- **A-M1** (a body item with no unit): ADR 0044 (S4) records the reference's null dereference; `ABodyItemWithNoUnitRecoversNothingWhereTheReferenceDereferencesNull` pins the port's answer (checked: scoring it as an artifact fails).
- **A-M2** (the followers of a deleted UFO and of a destroyed alien base): `AnEscortFollowingTheDeletedUfoReturnsToItsWaypointOnlyWhenTheUfoIsDeleted` and
  `ADestroyedAlienBaseSendsTheCraftsBoundForItHomeAndCutsItsMissionsLinkOnlyWhenItIsDestroyed` (a craft outside the battle bound for the base, an Earth mission linked to it), each with the aborted run as the control. Checked
  by taking out the escort's restore, the craft followers' return and the mission links' clearing, one at a time.
- **A-L1** the raw NUL in `BattleDebriefing.cs` is the escape; **A-L2** the stale comments are gone; **A-L3** the test counts are corrected; **A-L4** ADR 0044 (S2) records that `QueryAbort` stores no surrender decision; **A-L5** the S2 text names `battle.outcome-pending`.
- **B-H1** (the best soldier award): the diary stores the best overall score, `bestSoldier` is an integer counter in the save (only `globeTrotter` is a flag), and the two assertions of `BattleDebriefingStatisticsTests`
  are the score. `TheDiaryKeepsTheBestSoldierScoreAsAnIntegerAndTheGlobeTrotterAsAFlag` writes and reads 100. Checked: the old value 1 fails the statistics tests, and a flag `bestSoldier` fails the save test.
  Phase 6's commendation probe still declares the field as `bool` (ADR 0044, S6): it was not recaptured, and its scenarios use the value 1.
- **B-M1** the progress rows of S5a and S5b read "audited, findings closed". **B-M2** the refusal list above names each reason of S5b and S6 with its owner, and ADR 0044 (S5b) classified the defended first base's over-refusal as permanent for this branch (superseded: the re-audit's RB-M1 ported it away, below).
- **B-M3** (three branches of S5b without a test): `AWonBaseDefenseDoesNotReequipACraftThatIsOut`, `ALostCraftSendsTheCraftsThatFollowItHomeAndStopsTheUfosHuntingIt` (through `LoseCraft`: the battle's own craft's followers are
  already home after the pass over the bases) and `ALostBaseTakesItsCraftsInterceptionsWithIt`, each checked against its line. The line that clears `_pendingInterceptions` at a lost base cannot be pinned: a debriefing
  runs between ticks, when no pending window exists.
- **B-L1** the S5a count is corrected; **B-L2** the S5b and S7 statements point to S8a and S8b; **B-L3** the dead `promotedAbove` is removed; **B-L4** the loop looks the soldier rule up by the soldier's own type.

## Branch audit closures (findings C and X)

Mutation checks were run one at a time (the line taken out or made false, the test failing, the line restored).

- **C-H1** (the stage runs on a copy sorted by ID): `BattleState.TakeLiveItemOrder` gives the restored copy the live item lists' order and every item's arrival order before the stage runs (`BattleNextStage.Make`).
  `TheStageKeepsTheOrderOfTheLiveItemListsAndOfASoldiersInventoryWhereALoadWouldSortThemById` (a clip with the higher ID before a rifle in the live list, the soldier's inventory vector rifle then clip) fails with the call out, with the list sort out
  (list order) and with the arrival copy out (inventory order). A three-stage chain was not added: the one mechanism serves every stage, and the test pins both orders through a real `FinishBattle`.
- **C-M1** (resets without a test): `TheStageForgetsWhatTheUnitsSawAndBurnedAndWhatTheFactionsSpottedAndTheCheat` asserts the visible units and tiles and the line of fire tiles, the fire, the cheat flag, `TurnsSinceSpotted`, `TurnsLeftSpottedForSnipers` and
  `TileLastSpottedForBlindShotBy`; each of the seven lines was taken out and the test failed.
- **C-M2 and X-M2** (`event.follow-ups-unsupported` refused the storage warning): after an event's OK `BattleAfterScreen` shows the first base's storage warning with its stores (`BattleAfterHooks.FirstBaseId`; the step carries its base, OK opens its screens) and keeps
  the named window for the cutscene and the Ufopaedia articles only (Phase 8, listed in the refusals above and the plan's out of scope). The three tests that walked the old window now walk the stores window; with the insert out they fail.
- **C-M3** (`containment.price-unavailable`): `ContainmentReasons.PriceUnavailable` names it, with the hold it leaves written in its comment, ADR 0044 (S10a) and the refusals above. The test now asserts the kill is refused with `containment.kill-unavailable`, the decision stays pending and the save is refused.
- **C-M4 and X-M1** the progress rows read "audit findings closed" (S8b; S5a and S5b were closed by B-M1). **C-M5 and X-L3** the plan's S11 row and "Acceptance" paragraph say what the acceptance checks (the shape and the reload, no conformance reader for a campaign save, the long classes for the TFTD and base-defense debriefings) and
  the S7 row and the exit decision name the S8b exit. **C-M6 and X-L2** ADR 0044 closes "What is not decided here" with an S11 section.
- **X-M3** (the equipment refusal wider than its condition): `ReservedEquipmentReason` now needs a soldier with a craft and a layout who is wounded already or whose unit lost health or mana in the battle (`BattleDebriefing.cs`); the three documents say it the same way, and the plan's out of
  scope and ADR 0044 give it to Phase 8. `TheEquipmentRefusalNeedsALayoutTheMissionsBaseAndTheFirstMonth` asserts the unhurt soldier is not refused, the hurt one and the one wounded before the battle are; the three tests that refused with an unhurt soldier hurt him first. Checked: the health clause made `true` and the wound clause
  taken out each fail it.
- **X-M4** (the aliens' crash skipped the `returnFromMissionUnit` gate): `ConfirmBriefing` asks `ReturnFromMissionScriptRefusal` when the crash comes, before any change. A crash case was added to `AReturnFromMissionScriptIsRefusedAtTheBriefingTheEndOfTurnTheAbortAndTheDebriefing`; with the line out it fails.
- **X-M5 and C-L4** (refusal classes): six `OVERRIDES` in `tools/generate-refusal-inventory.py` (`battle.no-outcome` and `containment.no-decision` are action refusals, `battle.outcome-pending` is a hold, the equipment, the research forecast and the lost-base event are named restrictions); the inventory is regenerated.
- **X-L1** the ESC in `BattleAfterScreen.cs` is `'\u001b'` (the NUL went with A-L1). **X-L4** the stale statements of S2, S3 and S8a's text are marked as retired or superseded. **X-L8 (and S5b-L4)** the guaranteed and conditional test fills the conditional list through `NextStageItems`, no reflection.
- **C-L1** the count is 17. **C-L2** `AssertItemListsAreTheLiveOnesSortedById` compares the reloaded lists with the live lists sorted by ID, in order, in the two-stage acceptance and in the private acceptance's reload (checked: without the load's sort the two-stage test fails).
  **C-L3** the two stale comments are rewritten.
- **C-L5 (open, unreachable):** `transformedArmor` remembers the soldier's geoscape armor where the reference remembers the battle unit's. The stage's copy is restored with each soldier unit wearing the campaign soldier's armor, so the two cannot differ at the stage change; a change would need a test that can fail, and none can be written.
- **Left open, Low, as audit X judges them:** X-L5 (the client's own overcrowded test; the command refuses the same case), X-L6 (the alien facing test cannot tell `(-1, -1, -1)` from `(0, 0, 0)`; known) and X-L7 (the event window's gate exceptions; ADR 0044 records the choice).
  Of the earlier Low escapes X stays Low for S1-L6, S5b-L6, S5b-L7, S7-L6, S9-L4, S9-L5, S9-L6, S10b-L2, S10b-L3, S10b-L4, S10b-L5 and S10b-L7 (none is worse than Low); S5b-L4 is closed above.

## Re-audit closures (A and B)

The re-audit's findings files are `.agent-tmp/audit/battle-outcome-reaudit-{A,B,C,X}.md`; A and B are closed here, C and X by another worker. Mutation checks were run one at a time (the line changed, the test failing, the line restored and touched).

- **RA-H1** (`missionCompleteText` and `missionFailedText` dropped without an objective line): `BattleDebriefing.BuildRows` assigns the text, score and mission text of both lines whether or not the line has a text
  (only the row needs the text), as `getObjectiveCompleteInfo` and `getObjectiveFailedInfo` do. `TheMissionsOwnTextsTitleTheDebriefingWithNoObjectiveLines` (won, aborted, and won with too few VIPs, with no objective lines).
  Checked by gating each assignment on `Present` again: the won title fails with the complete line gated, the two failed titles with the failed line gated.
- **RA-H2** (the zombie transformation's spawn units not checked): `SoldierRecoveryReason` also looks at the spawn unit type of every hostile-original unit that is not dead or unconscious (one that is up now may be out when the
  transformation runs, so it counts; the over-refusal is that narrow case). `AUnitTheZombieTransformationWouldCreateIsCheckedLikeTheUnitsOfTheBattle` (standing and ignored refused; dead, no refusal). Checked: without the added types
  the two refused cases fail.
- **RA-M1** (the mission site's followers): `ACraftOutsideTheBattleBoundForTheMissionSiteIsSentHomeWhenTheSiteIsRemoved`. The craft clause of the pass over the bases and `ReturnSiteCraftFollowers` overlap (either alone sends the craft
  home), so the test fails only with both out (checked that way; each alone passes). The UFO half is **not testable**: a UFO whose destination is a mission site does not survive the world's restore (it becomes a waypoint), so
  the loop in `RemoveMissionSite` that restores the UFOs' original waypoints is unreachable from a saved or generated state; it stays as the reference's line.
- **RA-M2** (the speed refusal's clauses): `ACraftBoundForTheBattlesCraftSiteOrAlienBaseIsSentHomeSoItsSpeedMustBeKnown` refuses a craft with the excess weapons bound for the battle's craft, the mission site and the alien base in the
  battlescape; each of the three clauses of `GoesHomeWithTheBattle` made false fails its row.
- **RA-L1** (the resummoned fake civilian): `Status` is `IgnoreMe` with the flag, as `markAsResummonedFakeCivilian` sets it; the abort test asserts it (checked: without the line it fails). No reader changed (the debriefing reads the flag).
- **RA-L2** (month -1 in `ResolveUfo`): `ALandedUfoBeforeTheFirstMonthRecordsNoRaceAndTriggersNoRetaliation` (race `STR_UNKNOWN`, no draw); checked with the month test removed.
- **RA-L3** (open, Low): `RecoverItems` takes a null `VehicleArmor` as "no vehicle unit"; it differs from the reference only for a mod whose fixed weapon names an unresolved armor (a soft error there). An exact answer needs a flag on the item rule from the linker.
- **RA-L4** the summary of `ICampaignDebriefingWorld.Refusal` lists the waiting UFO's lift and the conditions of the hunter check.
- **RB-M1** (the research refusal for a defended first base): ported, not given an owner. The reference runs the grant on `_bases.front()` after the lost base is removed, and the base is lost exactly when the mission is aborted or no unit survives, which
  `Refusal` already knows (`LostBaseEventReason` uses the same test). `ResearchReason` now forecasts the held defense on the first base as for any battle, and the lost one on a copy of the campaign without the first base (the next base, or none:
  nothing happens). ADR 0044 (S5b) and the refusal list say so; the plan has no row that could own it, and none is needed. `ADeploymentsResearchIsGrantedToTheFirstBaseThatStandsOrToTheNextOneWhenTheDefendedFirstBaseIsLost` (held with one and
  two bases, lost with one and two bases: no refusal, the grant lands) and `AResearchThePortCannotGrantRefusesOnlyWhenABaseWillReceiveIt` (a scored research that overflows: refused for a held defense and a lost one with a base behind it, not for
  the lost last base). Checked: the old refusal on a held defense fails the second test; taking out the copy's `RemoveBase` fails its lost last base row.
- **RB-M2 and RB-L1** the rank bonus is a theory over the ranks 0 to 5 (`ASoldiersValueAddsHisMissionsAndRankBonusBeforeTheMissionIsCounted`: 0, 0, 1, 3, 6, 10), and the comment names the colonel. Checked by swapping the captain's and the colonel's arms.
- **RB-L2** `ABountyOfNoItemsOrFewerIsOneItemWithOneRow` (counts 0 and -1; the item and its special-type row once). Checked without the clamp.
- **Overlap with C and X:** none found. RB-M1 touches the research refusal that X's closures do not list; RA-L1 changes a unit's status in `BattleEnds`, which the next stage (C) sends to timeout whatever its status.

## Re-audit closures (C and X)

The findings files are `.agent-tmp/audit/battle-outcome-reaudit-{C,X}.md`; A and B are closed above. Mutation checks were run one at a time (the line changed, the test failing, the line restored and touched).

- **RC-H1** (a next-stage armor change's special ability lost at the following stage change): `BattleState.TakeLiveUnitState` carries `SpecialAbilityAfterArmorChange` from each live unit to the stage's copy (`BattleNextStage.Make`, next to `TakeLiveItemOrder`); the property is settable inside the assembly.
  `ATransformedVehiclesLostSpecialAbilityStaysLostThroughTheNextStageChange` adopts two stages in a row (the first changes the armor to one with no ability, the second changes nothing) and asserts `SpecialAbilityOf` is 0 after both; with the call out it reads 2. The other live-only unit state
  was read against the stage: the visible lists, the spotted counters and the fire are cleared by the stage (pinned by C-M1), and the AI's reserve, hiding, charging and wants-to-end flags, the experience counters and the explosion flag are judged transient (set and cleared inside a turn's run, and the stage starts a new turn; a unit that exploded is dead), so no other field is carried (a judgement from reading, not a test).
- **RC-M1** (the recovered-items check could not fail): the acceptance asserts that each listed item grew the mission base's stores by exactly its quantity between the capture before `FinishBattle` and the one after it (read before any containment decision is answered, so a sale cannot disturb it).
  Checked: with `grown + 1` the won farm landing fails ("STR_ELERIUM_115 x50 was recovered and the base 0's stores grew by 50"). `PrivateBattleOutcomeAcceptanceTests` ran in Release (4 of 4, none skipped).
- **RC-M2** (a refused finish at the pre-battle inventory's close never retried): `BattleInventoryScreen` remembers that the close recorded an outcome and sends `FinishBattle` again at the next close instead of `StartFirstTurn`.
  `AFinishTheRulesRefuseAtThePreBattleInventorysCloseIsTriedAgainByTheNextCloseWithItsOwnCode` (two refused closes show `battle.debriefing-unsupported` each with one `StartFirstTurn` sent, the third finishes into the debriefing); with the first test turned off the second close shows `battle.outcome-pending`.
- **RC-L1 and RX-L1** (the windows after an event's OK in another order): the follow-ups are inserted as the reference displays them (articles' notice, the first base's storage warning with its stores, the cutscene's notice), the stale comment is rewritten, and
  `AnEventsArticlesCutsceneAndStorageWarningComeInTheReferencesDisplayOrderAfterItsOk` walks the three (an event with a research article and a cutscene at an overfull first base); with the article insert moved after the stores it fails. The first base is still chosen in two places (`EventOk`'s `world.Bases[0]` and the host's hook): the same rule, left as it is.
- **RC-L2** (the containment screen closes by itself once the type fits): recorded in ADR 0044 (S10a) as an intentional difference, with the base screens as the way to sell more.
- **RC-L3** (an ending cutscene with no video rule): closed without a change: `RuntimeRuleLinker` reports `Video X not found` for a deployment's `winCutscene`, `loseCutscene` and `abortCutscene` that names no video (and for the NUL name), so the deployment never loads; `DebriefingRuleDataTests` pins it, and `EndingVideo`'s `TryGetValue` is then total.
- **RX-M1** (the host's `FirstBaseId` hook unpinned): `TheHostGivesTheBattlesWindowsAfterTheDebriefing...` runs on a campaign with two bases and asserts the hook returns the first base's ID and not the last's; with the hook returning the last base it fails.
- **RX-M2** (the equipment refusal's mana clause): `TheEquipmentRefusalNeedsALayoutTheMissionsBaseAndTheFirstMonth` has a soldier whose unit lost one point of mana (refused; unhurt: not); with the clause made `false` it fails.
- **RX-M3** (the exit after a debriefing that opens an event window): the comment of `HostSaveGuard.Close`, the plan's exit decision and ADR 0044 say the exit writes no save then, as for a containment decision. `TheExitWhoseDebriefingOpensAnEventWindowWritesNoSaveAndSaysSo` runs the exit through `HostSaveGuard.Close` with `FinishPendingBattle` (no save written, the line is `A strategic event window is open.`, the battle gone).
- **RX-L2** the stale hunter-refusal sentence of S5b's tests says the held and the aborted defense. **RX-L3** the lost-base failure event is filed as invalid input in the refusal inventory (the reference's own undefined behaviour; its multi-base half is the over-refusal ADR 0044 accepts) and the orphaned research-forecast override is removed from the generator; the inventory is regenerated.
- **RX-L4** (saves of `main` with `bestSoldier: true`): `main` could write one: its `IsFlag` read the reference's `bestSoldier: 57` as a boolean (`TryReadBoolean` takes integers) and wrote it back as `true` after any load and save. `ReadDiary` now reads a scalar `true` or `false` as 1 or 0 (`IsLegacyFlag`), the writer writes the integer.
  `TheDiaryKeepsTheBestSoldierScoreAsAnIntegerAndTheGlobeTrotterAsAFlag` loads the same save with `bestSoldier: true` and reads 1; with the fallback out the load throws. The reference's own file never has a `true` there.
- **RX-L5** (the containment window rebuilt every view each frame): `IContainmentQuery.IsPending(decisionId)` is the cheap question each frame (no view built); the view is rebuilt every 30 frames and after the window's own commands.
  `TheWindowFollowsWhatAnotherClientChangedWithinHalfASecondWithoutRebuildingTheViewEveryFrame` (the next frame keeps the view, the 31st shows the change; a refresh every frame and a refresh never each fail it) and the `IsPending` line of the hold test.
- **RX-L6** (the performance baseline row recorded under the old equipment condition): `PrivateBattleGenerationTests` ran again in Release (6 of 6, none skipped, 6.5 minutes): the TFTD port terror battle, which the row recorded as refused with the equipment reason, now debriefs (aborted, 1.5 ms), as do all the other corpus battles but the three Rosigma ones (`battle.combat-script-unsupported`); the row is updated. `PrivateBattleOutcomeAcceptanceTests.WithoutAlternateEquipment` stays: whether its chains still need it was not run.
- **RX-L7** (the allocation test took the smallest of five runs): the class is in `AllocationMeasurement`'s collection, which runs alone, and the test measures one run, with the reason the conventions give in its comment.
- **RX-L8** (on the aliens' crash only the script gate was asked): `ConfirmBriefing` asks `BattleDebriefing.Refusal` before the crash is recorded (the script gate is its first clause; the equipment move, the hunters, the research and the events follow). A crash case with a wounded soldier on his craft with a layout and the option on was added to
  `AReturnFromMissionScriptIsRefusedAtTheBriefing...`; with the old gate it fails (the crash is recorded and the finish refuses afterwards). ADR 0044 (S2) says so.
- **RX-L9** (`CleanupPrisons` threw on a scientist overflow): the staff count is checked in `long` before anything changes and refused with `containment.staff-range`; `ACleanupThatWouldFreeMoreScientistsThanTheStaffCountHoldsRefusesAndChangesNothing` (refused with the campaign equal, then run with room; with the check made false it fails).
- **RX-L10** (the reload equality ignored list order): the reload test after a debriefing compares the mission statistics, the memorial, the bases' soldiers and each soldier's mission IDs and kill list in order with `Assert.Equal`, and asserts a diary has mission IDs. No mutation can reorder the writer's lists from a test, so the check was not run against a change.

## Deduplication

A read-only review (`.agent-tmp/audit/battle-outcome-dedup.md`) listed the code the branch wrote twice; each item below was applied or skipped with behaviour unchanged (no rules change, no save-format change, the same random draws in the same order). Lines are the net lines saved, roughly.

| Item | Outcome |
| --- | --- |
| D1 deployment counter lists | Applied: `BattleDebriefing.SuccessCounters` and `FailureCounters` are used by the forecast (`OutcomeRulesReason`) and `ApplyDeploymentOutcome`. 0 net (the two hand-kept copies are one). |
| D2 debriefing test runner, `Stat`, `Personal`, `Stored` | Applied: `BattleOutcomeTestSupport.RunDebriefing` (with `DebriefStage` and a hook that reads the stream just before the last part), `Stat`, `Personal` and `Stored`; the six runners are one-liners or use it. Each test's checks are unchanged. About 45 lines. |
| D3 snapshot adjusters | Applied: `WithSoldier`, `WithOptions`, `WithPrisonFacility` (at (5, 5)) and `Hunter` are shared; `OnTheCraft`, `WithLayout` and two of the three hand-written soldier edits (the after screen's promotion and the armor edit of `BattleDebriefingFinishTests`) use `WithSoldier`; the third (`BattleDebriefingFinishTests` armor plus the base's `SPARE` items) stays written out, since it changes the base's items too. `StrategicWorldTestSupport.WithFacility` was left alone (it places at (1, 0)). About 50 lines. |
| D4 shared rule text | Applied in part: the `Soldiers`, `Body`, `Data` and prison constants and `DeploymentText` are shared by the six files that held word-for-word copies. Skipped: the next stage tests' `Body` (no `race` line, which they declare themselves) and `BattleAbortTests.WithDeployments`, whose text differs. About 25 lines. |
| D5 tile and escape constants | Applied: the debriefing's constants alias `BattleState`'s (`StartPointTile`, `EndPointTile`, `DeathTraps`, `EscapeExit`, `EscapeEntry`; the last three are now `internal`, `StartPointTile` and `EndPointTile` already were); `LostBaseEventReason` uses `BaseIsLost`. Skipped: dropping the `entrance` and `exit` parameters of `CountSurvivors` and its two siblings (a public-shape change for no gain). About 4 lines. |
| D6 `removeSpecialWeapons` | Applied: `BattleState.RemoveSpecialWeapons` replaces the three copies. About 12 lines. |
| D7 containment counts | Applied: `UsedContainment` is the stores' aliens plus `ExternalContainment`, which uses `IsPrisonerTransfer`; the cleanup uses the same predicate. Skipped: removing the `ContainmentAvailable` and `ContainmentUsed` wrappers (a rename across callers). About 8 lines. |
| D8 first and next stage steps | Applied: `BattleGenerator.ApplyEnviroEffects`, `AlienDeploymentFor`, `RequireSupportedSize`, `RequireNonEmptyMap` and `PickMusic`, each called at the point of the old code. About 20 lines. |
| D9 lost base removal | Applied: `RemoveBaseAndCrafts` ends `DestroyBase` and `RemoveLostBase`. About 6 lines. |
| D10 `Live`, `Win`, `KillByXcom` | Applied: shared `Live`, `Win` and `KillByXcom` (the 16 inline kills and the paired win lines use them). Skipped: `PrivateBattleOutcomeAcceptanceTests.Live` and `WinByEndingTheTurn` (they touch the slow private acceptance class and has a diagnostic message there). About 30 lines. |
| D11 `PutItem` | Applied: one item-on-the-floor helper for the debriefing, recovery and next stage tests; the item IDs come in the same order. About 20 lines. |
| D12 `hasGainedAnyExperience` | Applied: `PostMissionProcedures` calls `HasGainedAnyExperience`. 3 lines. |
| D13 `removeItem` on stores | Applied: `CampaignState.TakeFromStores` replaces `Take` and the containment kill's copy (the picks are beyond zero and within the stock, so the two forms agree). The pre-existing copies were left. About 6 lines. |
| D14 promotion test | Applied: `CampaignState.BelowTopRank` for the loop, `Promote` and `Inspect`. About 3 lines. |
| D15 soldier lookups | Applied in part: `MarkCorpseRecovered` is `ChangeSoldier` (soldier IDs are unique, so one match is all there is). Skipped: a shared memorial walk for `KillSoldierInDebriefing` (it needs the soldier's rule, not only its personal state). About 8 lines. |
| D16 stream put back | Applied: `RandomStreamScope.WithStreamRestored` for the four new copies. The two older copies (`TrialRefusal`, `CampaignState`) were left. About 15 lines. |
| D17 battle screens | Applied: `BattleScreenBase.Inside`, `DrawButton` and `FinishBattleOrShowRefusal`; the text offsets are passed so the pixels are the same. The after-screen's hit test stays (its Y check is split from the X loop). About 20 lines. |
| D18 defended base | Applied: one `BattleDebriefingFinishTests.Defended` (with a `facilities` parameter) serves both classes. Skipped: the three-command `OpenFirstTurn` sequence in three other classes. About 12 lines. |
| D19 stocking a debriefed base | Applied: `BattleContainmentTests.Stock` is shared by `Debriefed` and the after-screen's `Open`. About 10 lines. |
| D20 acceptance artifacts | Applied: `BattleAcceptanceTurns.Build`, `ILabelledTiming`, `RecordTiming` and `RecordOutcome` for the three recorders. About 15 lines. |
| D30 `UnitById` | Applied (a Maybe, near-cosmetic and the same first-match semantics): `BodyOf`, `OwnerOf` and the loop's carrier lookup. 2 lines. |
| D21 to D29 | Skipped (Maybe): the vehicle clip helpers differ in what a slot past the list does; the rating, region and country helpers reach into Phase 6 code and the reference keeps separate loops; the sort order, `TryGetValue`, client attaching, next stage copy, forecast and save-list helpers save only a few lines each for churn or format risk. |

Tests: all of `Oxce.UnitTests`, the compatibility classes of the debriefing, abort, finish, containment, after screen, end client, next stage, multi stage, start, end turn, casualty, base defense and strategic logistics, interception, monthly and generation subsystems pass in Debug. The slow classes are left to the driver's verify.

## Next

1. **Branch 7 is done:** its slices (S0 to S11) are built and audited, and the branch audit's and the re-audit's findings (A, B, C and X each) are closed. The driver verifies and commits, then the branch is reported ready.
2. **What branch 8 inherits.**
   - `BattleAcceptanceFinish.Finish` and `RecordStage` for later acceptance, and `PrivateBattleOutcomeAcceptanceTests.WithoutAlternateEquipment` for a corpus campaign that debriefs. S11's long runs (`PrivateBattleGenerationTests`, `PrivateBattleSaveTests`) finish every played battle; their artifacts
     `private-battle-acceptance-finish.json` and `-finish-timings.json` list how each ended (debriefed, refused with the Phase 8 equipment reason, or not finishable).
   - The first acceptance scenario on Rosigma closes once branch 8's bindings lift the briefing and save refusals (the three Rosigma battles stay refused at the briefing and in their saves, recorded as not finishable).
   - `battle.return-from-mission-script-unsupported` (the `returnFromMissionUnit` binding) is asked at the briefing (the aliens' crash included), the end of turn, the abort and the debriefing.
3. **Open refusals this branch carries on:** `oxceAutoSell` (Phase 8), `battle.debriefing-unsupported` (including `oxceAlternateCraftEquipmentManagement` with a soldier who may be wounded and has a layout, Phase 8), the debriefing's Sell and Transfer (Phase 8),
   `containment.global-unsupported` (Phase 8), `event.follow-ups-unsupported` (the cutscene and the Ufopaedia articles of an event's OK, Phase 8), and the branch's own list in "Refusals this branch adds". The permanent ones are `battle.outcome-pending`, `containment.pending`,
   `containment.price-unavailable` and the debriefing's reasons ADR 0044 names. Open Low findings: C-L5, X-L5, X-L6, X-L7, RA-L3 and the earlier escapes listed in the closures. The containment window now has `IContainmentQuery.IsPending` for its frame poll and refreshes its view every 30 frames; the first base of an event's storage warning is chosen by the host's `FirstBaseId` hook (pinned).
