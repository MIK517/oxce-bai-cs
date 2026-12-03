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
| S2 abort and the other ends | Built (2026-12-03) ([S2](#s2--abort-and-the-other-ends-2026-12-03)) |
| S3 the debriefing up to the units loop | Not started |
| S4 the recovery routines | Not started |
| S5a the units loop | Not started |
| S5b the debriefing after the units loop | Not started |
| S6 statistics, diaries and promotions | Not started |
| S7 `FinishBattle` | Not started |
| S8a multi-stage missions, the battle's part | Not started |
| S8b multi-stage missions, the new stage | Not started |
| S9 battlescape client, the end | Not started |
| S10a after the debriefing, the rules (containment) | Not started |
| S10b after the debriefing, the client's windows | Not started |
| S11 acceptance | Not started |
| Branch audit | Not started |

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
| `battle.outcome-unsupported` (commands and saves after the outcome is pending) | branch 6 S9, S11 | S7: replaced by the permanent hold `battle.outcome-pending` until `FinishBattle` |
| `battle.abort-unsupported` (the client's abort button) | branch 3 | Rules: S2 added `AbortMission` and `QueryAbort`. Client: S9 retires the button's refusal |
| `battle.no-live-aliens` (the briefing with no live alien after the spawns) | branch 3 | Retired by S2: the aliens' crash records the outcome |
| `battle.no-live-soldiers` (the first turn with no live soldier) | branch 3 | Retired by S2: the first turn's close records the outcome |
| The client's `OutcomeCode` (`BattlescapeClient`, the pending outcome shown with branch 7's refusal) | branch 6 S26 | S9 |
| "Crashed UFO battlescape transitions require tactical simulation." (the world's tick) | Phase 6 ([plan](phase-7-plan.md#inherited-refusals)) | S3 |
| Surrender's effect on the debriefing (captured surrendering units) | branch 6 (its "Out of scope") | S4 (`recoverAlien`), S5a (the units loop) |
| `oxceAutomaticPromotions` (with `fieldPromotions`) | branch 6 (its "Out of scope") | S6 |
| `oxceAutoSell` | branch 6 (its "Out of scope", as branch 7's) | Phase 8, with the debriefing's sell screen (plan change) |

Kept by their owners: "A battle is in progress; the campaign continues after its debriefing." (a hold while a battle
exists, unchanged); every refusal branch 6's [Next](battle-turns-ai-status.md#next) leaves to branch 8, Phase 8 or as
permanent.

Refusals this branch adds (the reasons are in the [plan's decisions](phase-7-plan.md#branch-decisions-5)):
- permanent holds: `battle.outcome-pending` (S7) and `containment.pending` (S10a), both in ADR 0044;
- input validation: `battle.no-outcome` (S7), `AbortMission`'s refusals (S2), `ManageContainment`'s and
  `CleanupPrisons`' (S10a);
- a failed next stage: the existing `battle.generation-failed` (S8b);
- interim: `battle.next-stage-unsupported` (S7, retired by S8b);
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
  `battle.outcome-unsupported` once any outcome is pending. It records `(true, true, tally.InExit)`; nothing else changes.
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
- **`FinishBattleUnits`** (state-level, called by S7's `FinishBattle`): civilians and summoned units that are up drop the
  borrowed X-COM items and carried units through `ItemDrop`; `TallySummonedVips` (saved, lost or waiting outside by escape
  type, the unit rule's `value` as the score); `RemoveSummonedPlayerUnits` (the special weapons, inventories and body items
  removed with the unit, a recoverable unit resummoned as a bare neutral fake civilian on no tile numbered after the last unit left).
- **The client** shows `OutcomeCode` on the briefing and inventory screens when the confirmation or the first turn ends in
  an outcome and stays on that screen; the abort key stays `battle.abort-unsupported` until S9.

Tests (`BattleAbortTests`, 13): the tally's places with banned, summoned, VIP and dead units; the exit line for each escape type, a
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

## Next

1. **S3, the debriefing up to the units loop** (`docs/phase-7-plan.md`, slice S3), as the state-level entry `BattleDebriefing`.
   What S1 and S2 leave to build on: the debriefing's deployment, item, unit and craft fields are in the runtime rules (S1:
   `RuntimeAlienDeploymentRule.Debriefing`, `RuntimeItemRule.Recovery`, `RuntimeUnitRule.Value` and `CivilianRecoveryType`,
   `RuntimeCraftRule.KeepCraftAfterFailedMission`, `RuntimeCampaignSettings.Debriefing` and `PsiRequirements`); the battle holds
   `PendingOutcome` (`BattleOutcome`: `SaveAborted`, `FinishAbort`, `Count`, `Crash`), `Aborted`, the VIP counters filled by
   `TallySummonedVips`, and `FinishBattleUnits` for the units part of `finishBattle` (the crash outcome skips it, and `FinishBattle`
   (S7) must call it for every other outcome before the debriefing). The tally has the entrance, field and VIP counts.
   Still missing (S3 on): `Base::cleanupPrisons`, `postMissionProcedures`, `SoldierDiary::updateDiary`, `handlePromotions` and
   `nextStage`; `oxceAutomaticPromotions` and `fieldPromotions` join `CampaignOptions` in S6. The recovery order of
   `recoveryTransformations` is by item name (the reference's map is ordered by pointer, so any order is the port's); the draws
   must follow the order S4 documents. ADR 0044 still owes S3's records (a landed UFO's `ufoShotDown`, a missing module map block)
   and ADR 0039's line pointing there.
2. **S4–S11 in the plan's order.** S3–S6 build the state-level entry `BattleDebriefing` in `prepareDebriefing`'s order,
   which tests drive directly. S7 registers `FinishBattle` over it and replaces `battle.outcome-unsupported` (still the hold for
   commands and saves with an outcome pending, and the client's `OutcomeCode`) with `battle.outcome-pending`. S8a needs S7's
   interim refusal in place, and S8b retires it. S9 and S10b are the client (the abort window from `QueryAbort`, the crash
   screen); S10a is the containment decision. S11 is the acceptance and records the timings.
3. **Branch audit** (`git diff main...HEAD`) after S11, with its findings closed before the branch is reported ready.
