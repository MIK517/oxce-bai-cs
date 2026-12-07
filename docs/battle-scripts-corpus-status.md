# Battle scripts and corpus status

Phase 7 branch 8 (`claude/battle-scripts-corpus`), from `main` after PR #84 (branch 7 merged, `42f81399`). Plan:
[Phase 7 branch 8](phase-7-plan.md#branch-8--battle-scripts-and-the-corpus). Decisions:
[ADR 0035](decisions/0035-staged-ticks-on-a-shadow-copy.md) (staged ticks; S12 adds its "Promotion" section),
[ADR 0037](decisions/0037-host-authoritative-session.md), [ADR 0038](decisions/0038-battle-aggregate.md) (D4 and the
shadow promotion of named restrictions), [ADR 0041](decisions/0041-battle-combat-intentional-differences.md) to
[ADR 0045](decisions/0045-battle-script-intentional-differences.md) (battle script intentional differences; S1 created it) and the plan's branch decisions. What branch 7 leaves to build on is in [its "Next"](battle-outcome-status.md#next).

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-05); audited, findings closed; replanned with the maintainer's answers (R1, 2026-12-06), audited, findings closed |
| S1 battle script runner | Done (committed) |
| S2 write side: units, items, tiles | Done (committed) |
| S3 write side: the battle game and the soldier | Done (committed) |
| S4 the const combat hooks | Done (committed) |
| S5 stat bonus and recovery scripts | Done (committed) |
| S6 the hit family | Done (committed) |
| S7 `healUnit` and `skillUseUnit` | Done (committed) |
| S8 the new-turn family | Done (committed) |
| S9 the creation scripts | Done (committed) |
| S10 `returnFromMissionUnit` and the reserved craft equipment (the move from Phase 8 accepted 2026-12-06; amends ADR 0044) | Done (committed) |
| S11 Rosigma: the first acceptance scenario and the timings | Done (committed; a played outcome and an explosion's cost on the largest map stay open, owned by S19a-S19d, see "S11") |
| S12 shadow promotion, the mechanism | Committed `1f542485` (2026-12-06): the mark, the promoted tick, the adoption, the typed exception, ADR 0035 "Promotion", adoption measured, the 136 strings triaged and the families fixed, the audit's findings closed (see "S12") |
| S13 promotion, the strategic scripts | Committed `996e5052` (2026-12-07): the detection, price and country scripts (see "S13"); the 78 other named restrictions are S14-S18b's |
| S14 promotion, production and stocks | Committed `42bd440d`, `7050cbbd` (2026-12-07): the 17 retargeting-input and production-stock refusals are one mark and the random-production sale command (see "S14"); the forecast code that stays is the bounded, exact part |
| S14c several projects of one production rule in a base | Committed `fced46f5` (2026-12-07): the load refusal is retired and the production notification carries the project's place (see "S14c") |
| S14d naming a production project in a command | S14d committed `bb58b7ff` (2026-12-07): `ConfigureProductionProject` and `CampaignProductionChanged` carry the project's place, the client selects a project row (see "S14d") |
| S15 promotion, UFOs, missions and waves | S15a committed `4b39b947` (2026-12-07): the UFO movement mark and the unplaced follower base; S15b committed `0eebb81c` (2026-12-07): the UFO mission link; S15c built, uncommitted (2026-12-07): the hunting forecast's coordinate refusals and the destroyed-craft arrival (see "S15"); S15d is the rest |
| S16 promotion, mission sites, bases and markers | Not started |
| S17 promotion, alien bases and retaliation | Not started |
| S18 promotion, the remainder | Not started |
| S18a1 the user options, the catalog and the store | Not started (added 2026-12-06; S18a split by R1) |
| S18a2 the recommended user options at the first load | Not started (added 2026-12-06; S18a split by R1) |
| S18b airborne craft transfers | Not started (split from S18 2026-12-06) |
| S19a the reference battle oracle: the build and the battle record | Not started (added 2026-12-06) |
| S19b the oracle: legal actions | Not started (added 2026-12-06) |
| S19c the oracle: rule-driven transitions | Not started (added 2026-12-06) |
| S19d the oracle: the debriefing | Not started (added 2026-12-06) |
| S19e representative deployments: UFO, terror, base defense, custom | Not started (S19 re-cut 2026-12-06) |
| S19f representative deployments: alien base, final, underwater | Not started (S19 re-cut 2026-12-06) |
| S20 Phase 7 closure | Not started |
| Branch audit | Not started |

## S0 — Planning (2026-12-05)

Reference studied:
- `Engine/Script.h` (`ScriptWorker::execute` with and without events, `set`, `reset`, `get`) and `Script.cpp` (`executeBase`'s
  end: `RetError` logs and returns; `div` and `mod` by zero).
- `Mod/ModScript.h`: every parser, its outputs and inputs, the parser groups (`BattleUnitScripts`, `BattleItemScripts`,
  `BonusStatsScripts`, `SkillScripts`, `SoldierBonusScripts`) and the strategic ones (`CountryScripts`, `UfoScripts`,
  `CraftScripts`).
- Every call site of a battle script: `BattleUnit::damage`, `postMissionProcedures` and the recovery reads, `TileEngine`'s
  reactions, experience, psi and melee tries, heal and skill use, `AIModule`'s target weight, `RuleStatBonus`' two workers,
  `SavedBattleGame::newTurnUpdateScripts`, `initUnit` and `initItem` with every caller of the last two.
- `Soldier`'s script values (saved as `tags`), `Mod::ScriptRegister`'s sound and sprite offsets,
  `Soldier::setCraftAndMoveEquipment` and its debriefing caller, `canTransferCraftsWhileAirborne` (`Options.cpp`,
  `TransferItemsState`, `ConfirmDestinationState`), and the call sites of the strategic scripts (`Base::detect`'s and
  `Craft`'s detection, `RuleItem`'s buy and sell cost, `Country::newMonth`).
- In the port:
  - `IBattleHooks` and `DefaultBattleHooks`, `BattleScriptHooks`, `BattleScriptBindings` and its rule, inventory and tag
    parts;
  - the script gates (`BattleCombatScripts.cs`, `BattleFirstTurn.cs`' briefing and first-turn checks, `BattleTurns.cs`'
    end-turn check);
  - `OxceBattleSave`'s tag reader, `RuleStatBonus`, `UnitEquipment`;
  - the staged ticks (`CampaignState.TimeEffects`, `StagingVerification`);
  - the refusal inventory and its generator;
  - the acceptance tests of branches 1, 6 and 7 (`PrivateBattleGenerationTests`, `PrivateBattleSaveTests`,
    `PrivateBattleOutcomeAcceptanceTests`, `BattleAcceptanceTurns`, `BattleAcceptanceFinish`).
- The reference script API catalog's bindings by parser group and receiver (the 154 editable bindings of the battle groups).
- The private corpus' use of each parser. Rosigma binds every battle family but `tryPsiAttackItem`, `damageUnitAmmo`,
  `damageSpecialUnitAmmo`, `awardExperience` and `vaporParticleWeapon`. 40k binds the hit, damage, creation, new-turn and return
  families. Final Mod Pack Extended binds `hitUnit` and `damageUnit` and recommends `canTransferCraftsWhileAirborne` on (no
  corpus mod fixes it).

S0's cut (2026-12-05) split the branch into S1–S20 and a branch audit. That cut had the representative deployments as one slice,
S19. The maintainer's decisions below re-cut it on 2026-12-06, and the replan audit R1 split S18a. The
[plan](phase-7-plan.md#branch-8--battle-scripts-and-the-corpus) now has:
- the scripts: the runner and the battle game's values (S1), the write side (S2, S3), the families (S4–S10);
- the Rosigma scenario and the timings on the largest map (S11);
- shadow promotion: the mechanism and the triage (S12), then the families of named restrictions (S13–S18);
- the user options:
  - S18a1, the catalog and the store;
  - S18a2, the recommended options at the first load;
  - S18b, airborne transfers (split from S18);
- the reference battle oracle (S19a–S19d), and the representative deployments compared with it (S19e, S19f);
- Phase 7 closure (S20).

That is 29 slices with S0.

The reference facts behind the plan are recorded once, with the decisions they support, in the
[plan's branch decisions](phase-7-plan.md#branch-decisions-6) (the creation-script gap and its interim refusal, the script
error rule, the two random sources). One fact is not in the plan: **the reference always runs the stat bonuses as
scripts.** `RuleStatBonus` compiles even the coefficient form (`RuleStatBonus.cpp:566`, `:580`), so a mod's global event of a
bonus parser runs over a coefficient bonus too. The port's native form stays for coefficients, and S5 runs the events around
it.

Not checked against the reference yet, left to the owning slice:
- each editable setter's clamp and side effects (S2, S3: done);
- what follows `newTurnUpdateScripts` at the first turn, which has no casualty check of its own (S8);
- where `initUnit` runs for the reinforcements and the next stage relative to their draws (S9);
- the families of named restrictions and whether each has an execution path (S12's triage);
- which corpus campaign can be staged into an alien base assault and T'leth (S19f).

### Maintainer decisions (2026-12-06)

S0 asked five questions that the plan, the ADRs and the reference did not settle. The maintainer answered them on 2026-12-06,
and the [plan's branch decisions](phase-7-plan.md#branch-decisions-6) carry each answer:
- **A captured reference oracle closes Phase 7.** The question was whether the exit gate's "scenario snapshots agree" needs a
  captured reference oracle, not only the port's pinned snapshots. Answer: "Yes, make an oracle for closure." No reference
  binary or battle capture exists in the workspace: the reference probes compile excerpts of methods over stubs, and Phase 6
  named the missing C++ reload. So S19a–S19d build the pinned reference out of tree with a headless capture harness. It
  records a battle's state, legal actions, deterministic transitions and debriefing on the corpus battle saves, and the port
  compares its own records after named masks (plan: "A captured reference battle oracle closes Phase 7"). S19e and S19f
  capture it for every representative deployment, and S20 publishes the agreement as the gate's evidence.
- **"Custom" deployments are mod-defined.** Answer: "For now "custom" is just mod-defined." The custom row stays Rosigma's
  terror site and a `customUfo` deployment (S19e). A craft's custom deployment and the new battle menu are not part of the gate.
- **"Completed" stays as the plan read it.** Answer: "Keep as "yes" for now." A deployment the driver aborts after ten turns and
  then debriefs counts as completed, and a final mission's win may be forced in a stage the driver does not win.
- **The reserved craft equipment moves to this branch.** Answer: "Move accepted." S10 ports `setCraftAndMoveEquipment` as the
  debriefing calls it and amends ADR 0044's entry; S11 runs the corpus with `oxceAlternateCraftEquipmentManagement` on.
- **Recommended user options are applied at the first load.** Answer: "Yes, recommended options should be applied for the first
  load." S18a1 adds host-level user options and creates ADR 0046. S18a2 models `Mod.cpp:2443-2479` with them (plan: "Recommended
  user options are applied at the first load"). S18b's airborne transfers then read the option that Final Mod Pack Extended's
  first load turns on.

The re-plan left four questions open, each with the plan's default. The maintainer accepted the four defaults on 2026-12-06, and
the plan's branch decisions carry them:
- **The oracles live under `fixtures/private/`.** They hold no asset bytes, only rule names, coordinates and numbers, but they
  are derived from non-redistributable mods and owned data. So they and their manifests stay under `fixtures/private/`, and their
  tests skip without the corpus, as every corpus test does. They are not committed under `fixtures/expected/`. S20's evidence
  records their reference commit and input hashes instead.
- **Final Mod Pack Extended's first-load battle options stay refused until Phase 8.** These are `oxceEnableOffCentreShooting`
  and `battleAutoEnd`. Its battles stop with `battle.fixed-option-unsupported` (Phase 8's), and no acceptance run plays an FMPE
  battle. This branch does not port the two rules. For Phase 8, here is what they are with realistic accuracy off, as the rules
  model it:
  - the off-centre shot is `ProjectileFlyBState.cpp:374-389`'s left and right origins through `TileEngine::getOriginVoxel`'s
    offsets (`:6382-6513`, the offsets from `:6456`). That is the whole rule. The cursor's `Map.cpp:1558` sits inside
    `else // Realistic Accuracy` (`Map.cpp:1506`), so like `TileEngine.cpp:1685`, `:1915` and `:3025` it applies only with
    realistic accuracy;
  - the auto end is `BattlescapeGame::autoEndBattle` (`:3440`), whose confirmation would become a pending decision.
- **A loaded save keeps its recorded campaign options, and only the battle options follow the user options.** The reference
  takes every option from the user's options. A reference save records every option, battle options included, as a debugging
  snapshot (`SavedGame.cpp:895-899`), and the reference never reads it back. The port keeps the campaign options a save records,
  with the mods' fixed ones over them (`CampaignState.cs:439`). A battle's options, which the port's save does not hold and the
  reference does not read back, follow the user options. The oracle harness plays a save with its snapshot's options on both
  sides, so this difference does not reach the comparison (plan, the harness; audit R1-H1 below).
- **The oracle slices stay in branch 8.** S19a–S20 stay in this branch, which closes Phase 7 as planned. No branch 9 is planned.
  The branch has 29 slices with S0 after R1's split of S18a (branch 6 had 30).

No question is open.

### Replan audit R1 (2026-12-06)

An independent audit of the re-plan found 1 High, 8 Medium and 5 Low findings, each checked against the reference at
`4df3a5e5`. All are closed in the plan's branch decisions and slices, and in this record:

| Finding | Closed by |
|---|---|
| H1 the harness plays a save with other options than the port | The harness writes the scenario's options into its temporary `options.cfg` before `Options::init`. The capture script fills them from the save's `options` snapshot (every corpus save has one), or from the port's user options for a port-written save, adds the harness's named presentation overrides, and `loadMods` lays the fixed ones over them. The port's side gives its user option store the same options. S19a's row tests a save whose snapshot sets a campaign and a battle option |
| M1 the fixed pass's `Options::save` | Ported, not an intentional difference: S18a2 saves the store after the fixed pass too (`Mod.cpp:2478`), and tests a fixed value still in the store after its mod is removed |
| M2 the fixed pass's removed keys | The decision names both lists (`Mod.cpp:2464-2469`). S10, which ports `oxceAlternateCraftEquipmentManagement`'s rule, makes `CampaignOptions.WithFixedUserOptions` drop the six keys, and tests a mod fixing each. S18a2 applies the two passes with their own lists, and tests a recommended value of the option applied where a fixed one is not |
| M3 the off-centre cursor's citation | The FMPE decision above: `Map.cpp:1558` sits under realistic accuracy (`:1506`), and the whole rule with it off is `ProjectileFlyBState.cpp:374-389` through `getOriginVoxel` |
| M4 S19d's forced win | One step defined for both sides (plan, the records): each hostile unit in play killed by the player (`instaKill` and `killedBy` in the harness, the port's `BattleAcceptanceFinish.ForceWin` moved out of `BattleMultiStageAcceptanceTests.WinTheStage` with health 0), then the player's end of turn (`NextTurnState.cpp:549-552`). `finishBattle(false, …)` with live aliens is not used. A battle where killing the hostiles is not enough has no forced win in S19d. S19f's final stages also destroy the objectives |
| M5 a second oracle reader | None is added. S19a extends `LoadVerifiedManifest`, `VerifiedExpectedPath` and `ReadVerifiedExpected` with a private manifest root (`fixtures/private/manifests/`) that skips when absent, and updates AGENTS.md's test conventions. S20 checks both AGENTS.md sections |
| M6 S18a's size | Split into S18a1 and S18a2. S18a1 is the catalog (268 of 416 entries, desktop Windows' defaults: the `#else` of `__MOBILE__` and `_WIN32`), the store, the probe and ADR 0046, about 650 lines. S18a2 is the first-load application, the cache bump and the readers (`CampaignFactory` and the four battle sites), about 550 lines |
| M7 no limit on the oracle slices' fixes | The plan's disagreement rule. A slice spends at most about 300 added lines on fixes, and stops sooner when a fix needs a rule ported. Each disagreement left goes into the test's known-disagreement list with its follow-up slice. That list is not a mask: a stale entry fails the test. The follow-up slice is named here and added to the plan's table. S20 requires every list to be empty |
| M8 the deployments' generation setup | S19e cites `ConfirmLandingState::btnYesClick` (`:243-305`) and the base defense (`GeoscapeState.cpp:3696-3708`). S19f cites the alien base's branch (`ConfirmLandingState.cpp:292-300`) and `ConfirmCydoniaState.cpp:88-102`. The harness inserts each caller's body without its window. The save writer's fixes fall under M7's bound |
| L1 the harness's loop and modal states | `Game::_states` is read through a member pointer from an explicit template instantiation, with no tree or layout change (`Game.h:46-51`). `NextTurnState` is closed through its public `close` (`:310-316`). The states `btnOkClick` pushes (`:895-921`) are recorded and popped. An unnamed state on top stops the capture. `skipNextTurnScreen` and the animation speeds are named overrides |
| L2 the stale cut paragraph | Reworded as S0's cut, then the current list (S18a1–S18b, S19a–S19f) |
| L3 "which no save records" | "which the port's save does not hold and the reference does not read back" in the plan and above |
| L4 S18b's destination-screen tests | S18b's row tests each of the four refusals (hangar, quarters, stores with `storageLimitsEnforced`, fuel), the crew's psi training and training stopped with `setReturnToTrainingWhenHealed`, the craft `STR_OUT` and its low-fuel flag (`ConfirmDestinationState.cpp:430-485`) |
| L5 `implementation-plan.md`'s "Next" item | Its item 1 names the user options and the reference battle oracle with the deployments as Phase 7's closure condition |

### Audit (2026-12-05)

An independent audit of the S0 text found 1 High, 5 Medium and 8 Low findings, each checked against the reference. All are
closed in the plan's branch decisions and slices, and in this record:

| Finding | Closed by |
|---|---|
| H1 the creation-script gap with no refusal, widened by S7 and S8 before S9 | S1 adds `battle.creation-script-unsupported` over `ReachableRules` at the briefing, the first turn, `EndTurn`, the command gate, the next stage and the debriefing, after the existing gates so today's reasons stay; S9 retired it; S1's tests include a synthetic mod with no new-turn script and a loaded save's first command |
| M1 S9's caller list | Every reference caller listed with its line (`UnitDieBState.cpp:355`, `DebriefingState.cpp:1269`, `:1551`, `BattlescapeGame.cpp:3269`, `BattlescapeGenerator.cpp:285`, `:578`, `:1250-1301`, `:2280-2359`, `:2579`, `InventoryState.cpp:496`, `setSpecialWeapon`); S9 tests a corpse's `createItem` at a death and in the debriefing, a special built-in weapon and the death trap |
| M2 the random streams | D7 states both sources (`SavedBattleGame.cpp:3489-3510`, `SavedGame.cpp:3486-3491` global; `TileEngine.cpp:5159`, `:5325` sub-sequences, `RNG.h:57-60`); the port keeps the battle's stream as ADR 0041 decided, and ADR 0045 records it for the script-visible `RandomState` (S4; the hit parsers of S6 bind none), branch 6 S13's psi roll included |
| M3 S10 against ADR 0044 and branch 7's hand-over | S10 amends ADR 0044's entry; S11 runs branch 7's corpus runs with the option on (`WithoutAlternateEquipment` removed); both are in the table below |
| M4 the recommended options question | It cites `Mod.cpp:2443-2458` and states the reach (`oxceEnableOffCentreShooting`, `battleAutoEnd`, `alienBleeding` and strategic options) |
| M5 the extended-battlescape links' owner | Phase 8, in the plan's out of scope and the table below |
| L1 136 against 137 | The plan's "Inherited refusals" gives both counts and the reason |
| L2 S1's "no behaviour change" | S1 names the visibility family's error-mode change and tests a zero divisor |
| L3 S10's reference | `autoMoveEquipment` and `calculateTotalSoldierEquipment` named; the reserved list is derived, no saved state added |
| L4 facts repeated from the plan | Only the stat bonus fact stays here; the rest link to the plan |
| L5 "Completed" not a question | Asked as a question with the plan's default |
| L6 S2 and S18 sizes | S2 names its split (S2b) if it passes one worker; S18 is re-cut by S12 as the plan already allows |
| L7 S13's price scripts in commands and the step bound | The plan's strategic script decision and S13's row name both, with tests |
| L8 S11 meeting a named restriction | S11 records it and the family slice completes the run |

### What earlier branches hand to this branch, and the slice that closes each

| Item | From | Closed by |
|---|---|---|
| `battle.combat-script-unsupported` (the hit, damage, special, melee, psi, reaction, target weight, experience, heal and skill scripts, checked over `ReachableRules`) | branch 5 S1, with branch 6 S13–S15's additions | S4 (the const hooks), S6 (the hit family), S7 (heal and skill; retired) |
| `battle.stat-bonus-script-unsupported` (with branch 4's `battle.flare-power-bonus-unsupported`, merged into it) | branch 5 S1, branch 4 S3 | S5 (retired) |
| `battle.turn-recovery-script-unsupported` (the scripted recovery, narrowed by branch 6 S10; a mind control asks it too) | branch 3 S3 | S5 (retired) |
| `battle.new-turn-script-unsupported` (kept the three Rosigma battles at the briefing; they now stop at `battle.return-from-mission-script-unsupported`, S10's) | branch 3 S3 | S8 (retired) |
| `battle.visibility-script-binding-unsupported` (the `RuleMod` offsets and the soldier's own tags) | branch 6 S8 | S3 (retired) |
| `battle.return-from-mission-script-unsupported` | branch 7 S5a | S10 |
| `OxceBattleSave.UnsupportedTagType` (battle tags of the `RuleList` type) | branch 2 S1 | S2 |
| The `CreateUnit` and `CreateItem` scripts and `applySoldierBonuses` (no hook and no refusal; `ConvertUnit`, explosion spawns and corpse items in branch 5's hand-over) | branches 1, 3 and 5 (plan C2 row) | S1 (the interim `battle.creation-script-unsupported`), S9 (the scripts at every caller; the refusal retires) |
| The const getters of `BattleGame`, `GeoscapeGame`, `Time`, `Country` and `RuleCountry` answered for a null receiver only | branch 6 S7 | S1 |
| The write side of the object model (setters, `makeDiscovered`, `disableIndicators`) | branch 6 S7 | S2, S3 |
| `origTarg`, `skillRules` and `moveUpDown`'s move type for the reaction scripts | branch 5 S9 | S4 |
| The psi roll drawn outside the item hook (a bound `tryPsiAttackItem` owns it), and drawn from the battle's stream where the reference hands the tries a sub-sequence, with no ADR entry | branch 6 S13 | S4 (the roll in the default script; ADR 0045 records the stream) |
| ADR 0041's side reset at 5 for the hit script (the reference's `SIDE_MAX` is 9) | branch 5 S5b | S6 |
| The stat bonus scaling (one multiplication by 1,000,000 against the reference's two by 1000) | branch 5 S1 | S5 (closed) |
| The field of view at a load with the visibility script, the attack and explosion costs and the AI turn's cost on the largest map (Rosigma) | branches 4 S11, 5 S11, 6 S28 | S11 |
| The first acceptance scenario on Rosigma, and the Rosigma battles and saves recorded as not finishable | branch 7 (plan change), S11 | S11 |
| `battle.debriefing-unsupported`'s `oxceAlternateCraftEquipmentManagement` reason (owned by Phase 8 until now; ADR 0044's entry) | branch 7 S7 | S10 (plan change accepted 2026-12-06: the rule part only; ADR 0044 amended) |
| `PrivateBattleOutcomeAcceptanceTests.WithoutAlternateEquipment` and the long runs' artifacts recording the Phase 8 equipment reason | branch 7 S11 | S11 (the corpus runs with the option on) |
| The minimap and the extended-battlescape link screens (owner left as "Phase 8 or branch 8") | branch 3 | Phase 8 (presentation screens; `oxceLinks` is a user option a mod cannot fix; the minimap's `battle.minimap-unsupported` names Phase 8 already) |
| The named restrictions (136 strings in the inventory's class before S12's triage, 100 after it) | Phase 6 ([plan](phase-7-plan.md#inherited-refusals)) | S12 (triage), S13–S18 |
| The unsupported strategic script bindings (detection, price, country) | Phase 6 | S13 (closed: the eight `RuleMod` sound and sprite offset bindings are ported on every strategic parser; the other declarations the closure test lists need a receiver no strategic input provides, so no script reaches them) |
| `canTransferCraftsWhileAirborne` | Phase 6 | S18b (read from the user options S18a1 adds and S18a2 applies) |
| A mod's `recommendedUserOptions` not read (the port has no user options; the key is in the reference inventory only) | the content loader | S18a1 (the user options), S18a2 (read and applied at the first load) |
| A mod's fixed `oxceAlternateCraftEquipmentManagement` applied, which the reference's fixed pass drops with five other keys (`Mod.cpp:2464-2469`; `CampaignOptions.WithFixedUserOptions`) | branch 7 and earlier (the fixed options' reader) | S10 (replan audit R1-M2) |
| No C++ battle oracle (no reference binary; branch 2 checks "the reference loads written saves" by a proxy, and Phase 6 named the missing C++ reload) | branch 2, Phase 6 | S19a–S19d (the oracle), S19e and S19f (the first C++ load of port-written battle saves) |
| `BriefingOpened` not saved | branch 3 | No work: it is derived on restore from the briefing lines the reference saves (`strTarget`, `strCraftOrBase`), so nothing is lost |

Kept by their owners: "A battle is in progress; the campaign continues after its debriefing." (a hold while a battle exists);
the permanent refusals of branches 6 and 7; every refusal branches 6 and 7 leave to Phase 8 ([branch 6's "Next"](battle-turns-ai-status.md#next),
[branch 7's "Next"](battle-outcome-status.md#next)); the briefing's trial copy (`TrialRefusal`, branch 5's record).

Refusals this branch adds: `battle.creation-script-unsupported` (S1, retired by S9; the plan's creation-script decision). S12 adds the typed unsupported exception of a promoted tick, whose reasons are the
retired restrictions' until their family slice ports the execution. A slice that adds one names it here with its owner.

## S1: the battle script runner (2026-12-05)

Ported (reference: `Script.h` `ScriptWorker::execute` and `set`, `reset`, `get`; `Script.cpp` `executeBase`, `div`, `mod`; `ModScript.h`;
`SavedBattleGame.cpp:3489-3710` and `SavedGame.cpp:3470-3700` `ScriptRegister`; `Country.cpp`):
- **`BattleScriptRunner` and `BattleScript`** (`BattleScriptRunner.cs`): one runner for every battle parser. `Find(parser, section,
  ownerId)` builds the owner's program with the global events around it, or the identity between the events when the owner has no
  script (null when the parser binds neither). A `BattleScript` keeps its programs, its execution frame and its provider; the family
  fills `Inputs` by `BattleScriptRunner.InputIndex(parser, name)` (the catalog's input order), sets `Outputs` to the outputs it starts
  with, calls `Run(battle)` and reads `Outputs`. A run allocates nothing (the allocation test of the visibility hook passes
  unchanged). `Programs(content, parser, section, owners)` lists what a gate checks. A family that runs two parsers in a row (the
  ammunition's script before the armor's, S6) calls two scripts and carries the outputs.
- **The reference's error mode in the VM**: `ScriptExecutionOptions.ContinueOnRuntimeError`, set by `BattleScriptRunner.Options`
  (ADR 0045). The step bound still throws and faults the battle.
- **The visibility family on the runner**: `BattleScriptHooks` keeps its hooks, its `Programs` gate list and its per-armor cache,
  and drops its own invocation code. Its only behaviour change is the error mode (a visibility script that divides by zero keeps its
  outputs and the chain goes on, instead of faulting the battle).
- **The const getters of `BattleGame`, `GeoscapeGame`, `Time`, `Country` and `RuleCountry`** (`BattleScriptGameBindings.cs`, 37
  declarations; `RegisterNullOnly` is gone): the receivers are `BattleState`, the `CampaignState` the battle's link names
  (`IBattleCampaignLink.Campaign`, new), `CampaignTime`, `CampaignState.CountryState` and `RuntimeCountryRule`. The country list, the
  country values and the time getters reuse the strategic scripts' code (`GeoscapeCountryQueries`, `CampaignTimeScriptValues`). The
  tag getters of the four types with tags (`BattleGame`, `GeoscapeGame`, `Country`, `RuleCountry`) are in `BattleScriptTagBindings.cs`.
  No parser of S1 hands a script a `BattleGame` yet (the writable parsers of S4 on do), so the getters are tested by calling the
  binding handlers with their receivers.
- **`battle.creation-script-unsupported`** (`BattleCreationScripts.cs`): an armor's `createUnit` or an item's `createItem` over
  `ReachableRules`, or a global event of `createUnit`, `createItem` or `applySoldierBonuses`. Asked at the briefing and the first turn
  and the next stage's trial copy (`FirstTurnRefusal`; the next stage also asks it of the generated stage in `BattleNextStage.Make`),
  `EndTurn` (`TurnEndRefusal`), a running battle's commands (`ScriptRefusal`, so a loaded save's first command) and the debriefing
  (`BattleDebriefing.Refusal`), each after the older gates. A soldier bonus owns no script in the loader yet (`scripts:` under
  `soldierBonuses` is refused as the mod loads, `OXCE-MOD-0027`), so only the bonuses' global event is asked; S9 adds the owner script
  and its check together.
- ADR 0045 (created): the error mode and the step bound, the two random sources (D7), the interim creation refusal and the game's
  values.

Tests: `BattleScriptRunnerTests` (every catalog parser's inputs mapped by name and its identity compiled, the events in offset order,
a zero divisor keeping an earlier binding's write with the chain going on, a visibility script that divides by zero not faulting, the
step bound throwing), `BattleScriptGameBindingTests` (each getter against its value, null receivers, the tag getters),
`BattleCreationScriptTests` (every check with each kind of script, the older reasons ahead of it, the unreachable armor, the next
stage with the stream unchanged, a loaded battle's first command), and `ScriptRuntimeFrameTests` in the unit tests (the error mode and
the step bound). Each was checked to fail with the line it pins undone (every check's call, the armor script, the error mode, a getter).

The S1 audit's findings (1 High, 4 Medium, 4 Low) are closed: a trial copy's link forwards the campaign (S1-H1), a new country has no script
values and the rule's tags stay the rule's (S1-M1), the getter tests use a finished topic, a non-zero month count and tag values (S1-M2), the
next stage's own creation check has a test with an armor only the stage brings (S1-M3), the step bound's fault is driven through a command
(S1-M4), ADR 0045's sentence is qualified (S1-L1), the program list's source text reads again (S1-L2), the identity is compiled once per parser
(S1-L3) and the end of a turn computes the reachable rules once (S1-L4).

Observations left for their owners:
- The content cache numbers a global event's `Sequence` differently from a fresh build when the events are declared out of offset
  order (`StrategicReadinessTestContent.AssertSameContent` fails on such a mod). The order of the run does not depend on it; the
  composer's ordering is tested in the unit tests, and the runner test declares its events in offset order.
- A country rule's `tags:` load into the rule's own `RuleCountry` tags (`RuleCountry.cpp:83`; the loader resolves them as `RuleCountry`
  tags, `ContentSnapshot.cs`), and a new `Country` has no values (`Country.cpp:34-42`, `:63`; only a save's are loaded). `CampaignFactory`
  copied the rule's values into the `Country` instance, which crashed a new campaign (`Unknown script tag`) for any rule tag without a
  same-named `Country` tag and gave the instance a value the reference does not. Closed in S1 (audit S1-M1): a new country starts with no
  values and `RuleCountry.getTag` reads the rule's, tested in `BattleScriptGameBindingTests`.

## S2: the write side of units, items and tiles (2026-12-05)

Ported (reference: `BattleUnit.cpp:6405-7050` and `:7262-7440` `ScriptRegister`, `Unit.h:300-421` (`UnitStats` templates), `BattleItem.cpp:1470-1573`,
`Tile.cpp:1225`, `Mod.cpp:325-415` (`ModScriptGlobal::loadRuleList`, `saveRuleList`), `Script.cpp:4316-4360` (`loadBase`, `saveBase`)):
- **`BattleScriptWriteBindings.cs`**: the editable bindings of the three receivers that were not bound before (with the earlier getters, all 95 editable overloads are bound). Unit: the current values (`setTimeUnits`, `setHealth`, `setHealthWithOverkill`,
  `setMana`, `setEnergy` and their adders, kept within the stat maximum, the overkill form down to four times it, the addend limited to 8000 first), `setStun` and
  `addStun` (four times the health), `setMorale` and `addMorale` (0 to 100), `getMoraleMax`, `setFire` (not for a unit that burns floors), the armor sides and
  maxima, the wounds, `Stats.set*` and `Stats.add*` (1 to 8000, the current value pulled down with its maximum), the base move costs, `setMovementType`,
  the hostile counters (`setTurnsSinceSpotted`, `setTurnsLeftSpottedForSnipers`, `setTurnsSinceStunned`), `makeVisible`, `disableIndicators`, the spawn unit
  setters and getters and `getVisibleUnitsCount`. Item: the ammunition, fuse (timer and flag), medikit quantities and the inventory move cost. Tile:
  `makeDiscovered` for the player. Each write to an object marks the battle changed; a null receiver does nothing. The two `ByFaction` counter setters stay
  unbound because the compiler refuses them as the reference's metadata does.
- **`setTag` of `BattleUnit` and `BattleItem`** (`BattleScriptTagBindings.cs`): an object's values are created by its first write from the content's tag
  catalog (`ScriptTagTable.Catalog`). The other owners' `setTag` are S3.
- **`RuleList` battle tags** (`OxceBattleSave.UnsupportedTagType` is gone; a tag of another value type is an invariant failure; strategic owners read and write them too): the value is a mod's index in load order; a save writes the mod's
  name and reads `master`, `current` or a name back (ADR 0045). `ScriptTagCatalog.RuleListNames` (new, set by the content compiler and carried by the compiled
  content cache, format version 2) and `ScriptValueEntry.Text` (the mod's name, filled by `ScriptValueState.Capture`) hold it.

Tests: `BattleScriptWriteBindingTests` (each setter at, under and over its limits, the armor side and wound ranges, the stat maximums pulling the current
values down, the move costs, the spawn unit rules, the item limits, the tile's parts, null receivers and the revision, both tag owners saved and reloaded,
a script run through `BattleScript` on `createUnit` and reloaded, the coverage of all 95 editable bindings of the three receivers against the catalog),
`BattleSaveRootTests` (the `RuleList` names read and written, `RuleListIndex` with several mods), the unit and item save tests (an unknown mod name is -1) and
`ScriptEventsAndValuesTests` (a `RuleList` value names its mod and restores). Each was checked to fail with the line it pins undone (the fire guard, the stun
maximum, the spawn unit's size test, the ammunition's minimum, the floor's walls).

Not split: the slice came to about 320 source lines, so no S2b exists.

## S3: the write side of the battle game, the geoscape game, the soldier and the offsets (2026-12-05)

Ported (reference: `SavedBattleGame.cpp:3489-3790`, `SavedGame.cpp:3486-3540`, `Soldier.cpp:2348`, `Mod.cpp:6602-6723`, `RuleItem.cpp:2860`):
- **`BattleScriptGameWriteBindings.cs`** (new): `BattleGame.randomChance`, `randomRange` (the battle's stream; `randomRange` with `max < min` answers 0), `setAlienItemLevel` and
  `setReinforcementsItemLevel` (clamped to 0 .. the number of rows, one past the last as the reference does), `tryConcealUnit`, `flashMessage` and `flashLongMessage` (each overload
  raises the new event `BattleMessageFlashed`, audience X-COM's viewers only: `BattleEventAudience`), the filtered loops `getUnits`, `getUnits.byFaction` and `getItems`
  (`BindListInit`/`BindListLoop`), `GeoscapeGame.getRandomState` (`BattleScriptRandom`, the battle's stream), `RandomState.randomChance`, `randomRange`, `randomRangeSymmetric`,
  `RuleDamageType.getRandomDamage`, the 24 stat writers of `GeoscapeSoldier` plus `setHealthMissing`, `setManaMissing` and `setWoundRecovery` (through
  `IBattleCampaignLink.ChangeSoldier`, new, which the campaign's link answers and a trial copy's link takes without effect), and `RuleMod`'s eight sound and sprite offsets
  (`BattleScriptBindings.RuntimeIndex`).
- **Tags** (`BattleScriptTagBindings.cs`): `setTag` of `BattleGame`, `GeoscapeGame` and `Country` (through `IBattleCampaignLink.ChangeCampaign`, new; a trial copy drops it),
  `GeoscapeSoldier` (typed `SoldierPersonalState.ScriptValues`, saved as the soldier's `tags` by `OxceSaveAdapter`), `RuleMod` and `RuleSkill` (kept in the content's one `ScriptTagTable`, `ScriptTagTable.For`, shared by every
  battle, load and strategic script of the content as the reference's `Mod` is; not saved; a trial copy drops them). A soldier's saved tag the content lacks is dropped on load. `GeoscapeSoldier.getTag` reads the soldier's own values.
- **Offsets**: `ResolvedResourceCatalog.SharedSpriteCounts` (new; carried by the compiled content cache, format version 3). The second argument is a `RuleList` value, a mod's index
  here, so it names the mod and the offset is its `ModOffsets` entry; the reference's value is the offset itself, so a value no mod has is added as it stands (ADR 0045, checked
  against `Mod.cpp:6602` and `Mod::addMod`: the port's choice keeps a script's `RuleList.<mod>` constant meaning the same runtime index).
- **`BattleScriptSoldier`** is one object per soldier whose `Soldier` follows the campaign (a held pointer sees its own writes).
- **`battle.visibility-script-binding-unsupported` is retired**: the reason, `VisibilityScriptRefusal` and its callers (the briefing and first turn, `EndTurn`, a running battle's
  commands, the load's hooks) are gone; the visibility group has no unbound binding. Tests that asserted it now assert the command proceeds (`BattleSightTests`,
  `BattleSightCoverageTests`, `BattleCombatGroundworkTests`, `BattleTurnEndTests`); `BattleVisibilityScriptTests` lost its refusal tests and `PrivateBattleSaveTests` its refusal term.
- ADR 0045 has the section "The write side of the battle game, the soldier and the offsets (S3)": the message audience, the offsets' argument, rule and mod tag writes living with the content's tag
  table, trial copies dropping campaign, soldier, mod and skill writes, the dropped unknown soldier tag, the one random stream. **For S9**: a `flashMessage` of a creation script raises
  no event in the briefing phase (the reference has no screen then); the port keys that on `BattleState.Phase`.

Tests: `BattleScriptGameWriteBindingTests` (16: the draws against a twin stream in call order including a chance of 0 and 100 and an empty range, the random state and damage, the item
level clamps, `tryConcealUnit` refused and applied, the five `flashMessage` overloads and both lengths, the loops through a compiled `createUnit` script with a dead, an ignored and a
carried-by-ignored unit and a null game, each of the 12 soldier stats at, under and over 1 and 8000 with a null receiver and no link, a script's soldier writes seen by its own
pointer, a soldier's tag and stat through a snapshot restore and a save file, a trial copy dropping soldier and campaign writes, the five other tag owners saved or not, the offsets
per mod below and above the shared count, the coverage of the editable bindings), `BattleEventFilterTests` (the message's audience), `BattleVisibilityScriptTests` (a soldier's tag
and stat read by a visibility script before and after a save) and `InstallationContentLoaderTests` (`SharedSpriteCounts` through the cache). Each ported line was checked to fail
with it changed (the item level maximum, the conceal refusal, the unit filter, the stat minimum, the shared count test, the draw for a chance of 0, the flash's long flag, the empty
range, the soldier following the campaign, the symmetric range, the audience, the trial link's soldier write).

Unbound and not S3's: the battle screen's reads (`BattleGame.getSelectedUnit`, `isAltPressed`, `isCtrlPressed`, `isShiftPressed`, `isNightVisionEnabled`, `isPersonalLightEnabled`,
`getDebugVisionMode`, `getNightVisionColor`; sprite parsers only), for S11's coverage check to place.

## S4: the const combat hooks (2026-12-06)

Ported (reference: `TileEngine.cpp:3308-3326`, `:3557`, `:5162-5169`, `:5329-5336`, `AIModule.cpp:2996`, `BattleItem.cpp:1711-1760`, `BattleUnit.cpp:7643-7900`):
- **`BattleCombatHooks.cs`** (new, a partial of `BattleScriptHooks`, the class `BattleScriptHooks` was renamed to in the S4 audit's closing, so one set of hooks serves a battle whatever it binds; `For(content)` installs it when any of the ten parsers is bound):
  `reactionWeaponAction` (the original action's weapon rules), `reactionUnitAction` (the armor of the unit that drew the reaction), `reactionUnitReaction` (the reactor's armor),
  `aiCalculateTargetWeight` (the weighing unit's armor), `awardExperience` (the target's armor, `attacker` the experience's unit), `tryMeleeAttackItem` and `tryPsiAttackItem` (the weapon's
  rules, with `random` the battle's stream) and `tryMeleeAttackUnit` and `tryPsiAttackUnit` (the victim's armor, on the item's result). Inputs by the catalog's names; the output starts at
  the engine's value (0 for a try's item script, whose default script draws the roll).
- **`IBattleHooks`**: `HasItemAttackScript(weapon, psi)` (new): the melee and psi calculations draw no native roll when the weapon has a script or events around the default
  (`BattleMelee.cs`, `BattlePsi.cs`); the hooks of the tries, the target weight and the experience take the battle as their first argument, and `BattleReactionHookContext` carries it.
  `BattleScriptRunner.Find` runs the parser's default script (the content's compiled `Default` artifact) between the events of an owner with no script, instead of the identity.
- **Skill, original target, move type**: `BattleState.ActionSkillOf(unit)` (the skill of the unit's action in the running command) is `skill`. A reaction's `action_target` is the unit on the
  original action's target tile and `move` its move type (`BattleReactionFire.TryReaction`). A player's walk or up and down move is the reference's `_currentAction` of the client, an action of
  none (`BA_NONE`; only the AI's walk is `BA_WALK`) whose target is the walk's destination: its origin is `BattleActionType.None` with `Target` the destination and `Move` the move type
  (`RunWalk`'s `playerTarget`); its weapon is null (ADR 0045). `MoveUpDown` walks with the move type of the player's last walk command (`_currentActionMoves`, one per commanding player, the unit's
  controller; not saved) and a turn command clears a strafe, as `secondaryAction` sets the strafe flag again.
- **Gate**: the nine parsers leave `CombatScriptRefusal`'s lists (`hitUnit`, `damageUnit`, `damageSpecialUnit`, `healUnit` and the three ammunition forms stay). `ReachableRules` stays.
- ADR 0045 has the section "The const combat hooks (S4)": the tries' roll as the default script's, `skill`, and `moveUpDown`'s move type.

Tests: `BattleCombatHookScriptTests` (24: the melee and psi item scripts replacing the default and drawing from the stream, the global event around the default drawing once, the
victim's armor script on the result, every input of the melee, psi and reaction parsers, the three reaction scripts on their owners with the distance an input only, a reaction stopped by
a unit script, a weapon script reading the original target, the weight and experience scripts on their armors, a saved and loaded battle running its script, the move type of
`moveUpDown`), `BattleCombatGroundworkTests` (the nine parsers now confirmed at the briefing, with a global event of each, the others still refused). Checked to fail with the line changed: the native roll
drawn for a scripted weapon, the default script for an events-only owner, `moveUpDown`'s move type. The test hooks of `BattleMeleeTests`, `BattlePsiTests`, `BattleReactionTests` and
`BattleRuntimeTests` take the battle argument.

The S4 audit's findings (2 High, 5 Medium, 3 Low) are closed, each with a test checked to fail on the line it pins: a player's walk draws its reactions with an action of none and the
destination as target, as the client's current action does (S4-H1, `AScriptReadsTheMoveTypeTheActionAndTheTargetOfTheWalkThatDrewTheReaction`; the reference's stale last-clicked weapon is not
copied, ADR 0045); a turn command clears a strafe (S4-H2); the skill read by the three reaction scripts, the melee and psi tries on a skill's hit, psi and aimed shot (S4-M1); `battle_game`, the
reaction count against the arc and the attack against the defense strength (S4-M2); a move type the armor refuses resets to normal (S4-M3; the `strafeAction` argument of a vertical walk has no
observable effect, a vertical step never turns the unit); the move type kept per controller (S4-M4); this record and ADR 0045's trial-copy sentence removed, since a trial copy runs only the
briefing's spawn (S4-M5); the class renamed `BattleScriptHooks` and `ScriptHooksOf` (S4-L1); a script reading `move` on a real walk (S4-L2); a global event of each of the nine parsers confirmed at the
briefing (S4-L3).

## S5: the stat bonus and recovery scripts (2026-12-06)

- **Hooks**: `BattleBonusHooks.cs` (a partial of `BattleScriptHooks`) runs the 20 bonus parsers: the six item keys (`damageBonus`, `meleeBonus`, `accuracyMultiplier`, `meleeMultiplier`,
  `throwMultiplier`, `closeQuartersMultiplier`), the armor `psiDefence` and `meleeDodge`, the six armor and the six soldier bonus recovery parsers. `IBattleHooks.StatBonus` takes the kind,
  the owner's `RuleStatBonus` and a `BattleBonusContext` (unit, weapon, ammo, action type, skill); the default hooks evaluate the bonus natively. A coefficient bonus with no event on its
  parser keeps the native fast path (`RuleStatBonus.Evaluate`); a script-form bonus runs its program, and a coefficient bonus with events runs the reference's generated script
  (`RuleStatBonus.NativeSource`, compiled once per owner) between the events. `ammo` is derived as `UpdateAmmo` does for the weapon (the before-shot read; ADR 0045 records the after-shot difference); `external_bonuses` is the caller's value (the flare's power bonus included).
- **Bindings**: `BattleScriptBonusBindings.cs` registers the 50 `BattleUnit.<stat>BonusStats` functions (`bonus += pow4; *= stat; ...; ret += bonus/1000`, in float as the reference).
- **Call sites**: `BattleWeaponUse.AttackBonus` (firing accuracy, throw, close quarters), `BattleMelee` (melee bonus, dodge), `BattleExplosions` (power bonus), `BattleLighting` (the flare's range),
  `BattlePsi` (accuracy, defence), `BattleReserve.ArmorBonus`/`SoldierBonusRecovery` for `updateUnitStats`, `recoverTimeUnits` (mind control), `hasNegativeHealthRegen` and the AI's energy estimate.
- **Scaling**: `RuleStatBonus.Scaled` is the reference's two multiplications by 1000 (`coefficient * 1000f * 1000f`, truncated); `ContentSnapshot` uses it and the compiled content cache's format is 4.
- **Generation and load**: `BattleGenerator.Generate` and `BattleState.Restore` install the content's hooks before the map is lit (a glowing flare's range) and before the generator's junk explosions (their radius).
- **Gates**: `battle.stat-bonus-script-unsupported` and `battle.turn-recovery-script-unsupported` are retired with their checks (`RecoveryScriptRefusal`, `ReachableArmorRecoveryRefusal`,
  `MindControlRecoveryRefusal`, `RecoveryEventRefusal`, `HealthRecoveryScriptRefusal` and the stat-bonus lists).

Tests: `BattleStatBonusScriptTests` (24: the scaling at 0.065, the grenade, proximity grenade and psi amplifier as their own ammunition, the skill of a running action, the six item keys as code, the accuracy multiplier in the firing accuracy, the armor `psiDefence` and `meleeDodge`, input reads, a zero divisor ending
that program only, events before and after a coefficient, events with no unit, and the generated script equal to the native result for every stat at rounding-edge coefficients), and the
refusal tests of `BattleDamageTests`, `BattleLightingTests`, `BattlePsiTests`, `BattleFirstTurnTests`, `BattleEndTurnTests`, `BattleTurnEndTests` and `BattleUnitTurnTests`
turned into behaviour (a scripted recovery of each kind, a negative scripted health regeneration with the murderer rule, the mind control's time recovery, a scripted flare). `BattleCombatGroundworkTests` has three refusal tests turned into confirmations and `BattleCreationScriptTests` two refusal assertions deleted; `BattleMeleeTests` and `BattleRuntimeTests` only take the new hook signature.

The S5 audit's findings (1 High, 5 Medium, 7 Low) are closed, each with a test checked to fail on the line it pins, except S5-L7: generation and restore install the content's hooks before the map is lit
and before the junk explosions (S5-H1, `AMapGrenadeWithADamageBonusWrittenAsCodeGoesOffWithTheRadiusOfTheScriptsPowerWhenTheBattleIsGenerated`, `ALoadedBattleLightsAFlareWithADamageBonusWrittenAsCodeByTheScript`);
the scaling pinned at 0.065 against a fixed value, through the native form, the hooks and the content's compiled script (S5-M1); the grenade, proximity grenade and psi amplifier as their own ammunition and the
`skill` input (S5-M2); the AI's energy estimate with a script on the AI unit's armor (S5-M3); ADR 0042's mind control sentence (S5-M4); this record (S5-M5); the stale comments (S5-L1); the after-shot ammunition
difference and the float-to-int conversion recorded in ADR 0045 (S5-L2, S5-L5); a missing script is an invariant exception naming the owner (S5-L3); the 20 parsers' event flags read once per hooks (S5-L4);
the recovery tests tightened (S5-L6). S5-L7 stays: the cached artifact of a coefficient bonus and `NativeSource` are two generators of one text, and the hooks never run the artifact; the scaling test
runs it once, so a drift in its scaling shows.

## S6: the hit family (2026-12-06)

Ported (reference: `BattleUnit.cpp:1837-2104`, the parsers at `:7705-7800`):
- **`BattleHitHooks.cs`** (new, a partial of `BattleScriptHooks`): `HitUnit`, `DamageUnit` and `DamageSpecialUnit` run the damage item's script of the `*Ammo` parser (when the attack has a damage item) and then the
  victim's armor's script, each with the global events of its own parser around it, on the same outputs (3, 9 and 6 registers), so the armor's script reads what the ammunition's left. The inputs are the
  catalog's names (`unit`, `damaging_item`, `weapon_item`, `attacker`, `battle_game`, `skill` as `ActionSkillOf(attacker)`, null for an attack of the type none, `orig_power`, `damaging_type`, `battle_action`, `rules`, and `currPower` or `health_damage`, `part`, `side`
  for the other two; `transform` and `self_destruct` are writable inputs, not read back). The six parsers join `CombatFamilies`, so `For` installs the hooks for them.
- **`IBattleHooks`**: the three methods take the battle as their first argument (`BattleDamage.DamageUnit` passes `this`); nothing else of `BattleState.DamageUnit` changed, since the hooks were already called at the reference's points
  (the side reset from 5 is ADR 0041's; the damage and special hooks run only for a hit with damage and with a battlescape).
- **Gate**: `CombatScriptRefusal` now lists only `healUnit` (armors) and the skill script; the item-side list is gone. `battle.combat-script-unsupported` stays for S7.
- ADR 0045 has the section "The hit family (S6)": the order of the two scripts, the side reset, `skill`, the two writable inputs and the absence of a `RandomState`.

Audit fixes: a hit script's side is cut to its low byte before the reset (the reference's `Uint8` enum), a negative body part is the head (recorded as the port's choice in ADR 0045), a chain explosion or fire of an attack of none gets no skill, the refusal's text names `healUnit` and `skillUseUnit`; the tests give the victim armor and a hit script so `currPower`, `orig_power`, `health_damage`, `part` and `side` all differ, read the engine-seeded special outputs (morale loss, fire, 255 turns with no attacker), `self_destruct`, `to_transform`, the ammunition's damage and special events, and a skill's shot; the save test shoots both a loaded and a never-saved battle through `ShootAction` and compares them.

Tests: `BattleHitScriptTests` (23: the default hooks with no script, each output of the three parsers, the side and part resets, the environment's overrides after the script, every input of the three parsers, an attack with no damage
item, the ammunition's script before the armor's for each family, a global event before and after the armor's script and the ammunition event only with a damage item, the transform chance and the self-destruct chance from the special
script, a script writing the victim's stun and health during the hit, a skill's hit against a chain explosion's, a scripted battle saved and loaded against a never-saved one). `BattleCombatGroundworkTests` has the three hit parsers, their ammunition forms and their events confirmed at the briefing;
the tests that used `hitUnit` as an example of a refused hook (`BattleCreationScriptTests`, `BattleEndTurnTests`, `BattleTurnEndTests`, `BattleCombatGroundworkTests`) use `healUnit`. The test hooks of `BattleRuntimeTests` take the battle argument.

## S7: healUnit and skillUseUnit (2026-12-06)

Ported (reference: `TileEngine.cpp:5421-5435` `medikitUse`, `:5531-5534` `skillUse`, the parsers at `BattleUnit.cpp:7804-7845`):
- **`BattleHealSkillHooks.cs`** (new, a partial of `BattleScriptHooks`): `HealUnit` runs the target's armor's `healUnit` script (with the global events around it) on the nine values of the use
  (action, body part, wound, health, energy, stun, mana and morale recovery, the painkiller's strength in percent) with `actor`, `item`, `battle_game`, `target`, `battle_action` and `rules`;
  `SkillUseUnit` runs the skill's own `skillUseUnit` script (owner section `skills`, so an owner with none runs the identity between the events) on `continue_action` and `spend_tu`
  with `actor`, `item` (the skill's weapon, null for none), `battle_game`, `skill`, `battle_action` and `have_tu`. Both parsers join `CombatFamilies`, so `For` installs the hooks for them.
- **`IBattleHooks`**: `HealUnit` and `SkillUseUnit` take the battle as their first argument (`MedikitUse` and the skill choice pass `this`); nothing else of the callers changed, since the hooks were
  already called at the reference's points (`MedikitUse` is the medikit screen's and the AI's own heal).
- **A skill script that wrote the battle**: the skill choice takes the battle's revision before the hook, and a script that changed it (a write, not only `spend_tu`) is treated as one that paid: every refusal
  that is left after it (no time units for the skill, no weapon, the use check, the launch, hit and priming shortfalls) answers in the `SkillUsed` event instead, since the runtime faults a refusal after a change.
- **Gate**: `CombatScriptRefusal`, `SkillScriptRefusal`, `CombatUnitHooks` and `BattleFlowReasons.CombatScriptUnsupported` are deleted: `battle.combat-script-unsupported` is retired, and the three
  gates (`FirstTurnRefusal`, `TurnEndRefusal`, `ScriptRefusal`) keep the creation scripts' only. `ReachableRules` stays for `CreationScriptRefusal` (S9) and goes with it.

Tests: `BattleItemUseTests` (the heal script: identical to the unscripted use when it changes nothing, every input read (the game by its turn, the rules by a lookup, the actor, target and item by their ids), the action, part and every value changed (the mana and painkiller outputs
included), a global event before and after the armor's script and alone, the heal of a unit on itself that the AI's heal calls, a saved and loaded battle healing like the never-saved one), `BattleSkillTests` (the skill script's four outcomes against the hook that returns the same values, with and without the time units to pay, every input (the skill by a lookup of the same rule, the game by its turn), a global
event around the skill's script and alone, a script of another skill not running, a script that writes the battle and then meets a refusal answering in the event through the runtime, a saved and loaded battle choosing a skill like the never-saved one), `BattleCombatGroundworkTests` (the briefing confirms the heal, skill and event scripts; the reach tests that used
`healUnit` as the refused example use `createUnit` and `battle.creation-script-unsupported`), `PrivateBattleSaveTests.EveryRosigmaSkillScriptRunsOnTheHooksOfALoadedBattle` (every Rosigma skill
used by a unit of a loaded battle, which runs the global skillUseUnit events Rosigma binds; skipping without the private fixtures). `PrivateBattleOutcomeAcceptanceTests` now ends Rosigma's saves at `battle.creation-script-unsupported`.

## S8: the new-turn family (2026-12-06)

Ported (reference: `SavedBattleGame.cpp:1256` `newTurnUpdateScripts`, called at `:1250` (`startFirstTurn`) and `:1638` (`endTurn`); the parsers at `BattleUnit.cpp:7859` and `BattleItem.cpp:1704`):
- **`BattleNewTurnHooks.cs`** (new, a partial of `BattleScriptHooks`): `NewTurnUnit` runs the armor's `newTurnUnit` script and `NewTurnItem` the item rules' `newTurnItem` script, each with the global events of its parser around it
  (an owner with none runs the events alone). Inputs by the catalog's names: `unit` or `item`, `battle_game`, `turn`, `side` (the side whose turn begins, after the change), `rules`; no outputs, so a script acts by writing the battle. Both parsers join `CombatFamilies`.
- **`BattleState.NewTurnUpdateScripts`** (in `BattleFirstTurn.cs`): each unit not out of the game (`IgnoreMe`), then each item whose owner is not (`OwnerIgnored`), then `ReviveUnconsciousUnits(false)` and `ConvertInfected`. `StartFirstTurn` and `ChangeSide` call it where they ran the last two before (ChangeSide's casualty check follows in `EndTurn`, as `BattlescapeGame::endTurn`'s does).
- **Gate**: `NewTurnScriptRefusal` and `BattleFlowReasons.NewTurnScriptUnsupported` are deleted: `battle.new-turn-script-unsupported` is retired at the briefing, `StartFirstTurn` and `EndTurn`. `FirstTurnRefusal` and `TurnEndRefusal` keep the return-from-mission, auto combat, fixed option, line of fire and creation checks.
- **`IBattleHooks`**: `NewTurnUnit` and `NewTurnItem` (no-ops by default). ADR 0045 has the section "The new-turn scripts (S8)": the snapshot of the units and items, no preview, no outputs.

Tests: `BattleNewTurnScriptTests` (8: an armor's script at each side change with the turn and the side, a unit out of the game skipped and an unconscious one not, an item's script for a ground item and a carried one with the owner out of the game skipping the carried, global events before and after the armor's script, the units run before the items and both before the wake-up, a script killing a unit at turn 2 reported as a casualty of the turn's end, the first turn running the scripts at turn 1 and side 0, a saved and loaded battle playing the next three side changes like the never-saved one). `BattleFirstTurnTests` (a spawned unit's script, a bound armor or item script and a global event now confirm and run), `BattleTurnEndTests` (no refusal at any side), `BattleCreationScriptTests` (a new-turn script no longer stands ahead of the creation gate).
The content cache check (`StrategicReadinessTestContent.AssertSameContent`) differs for two global events of one parser declared in the order offset 1 then -1 (the cached sequence numbers follow the sorted order, the fresh ones the declaration order): the tests declare them in offset order. Left as found; it is a cache round-trip defect in a field nothing reads (`ScriptGlobalEvent.Sequence` is the declaration index fresh and the sorted position restored, `CompiledContentCache.cs` `CachedScriptEventPlan.Restore`; run order and programs are the same). Owner: a one-line renumbering of `Sequence` to the sorted position in `ScriptEventComposer.Compose`, or storing it with a cache format bump; neither is done.

`PrivateBattleGenerationTests`: the three Rosigma battles now stop at the briefing with `battle.return-from-mission-script-unsupported` (the 40k master binds a `returnFromMissionUnit` global event; S10 owns it), and the test's three expectations say so. The class takes over 15 minutes in Debug, which is its normal cost.

## S9: the creation scripts (2026-12-06)

Ported (reference: `SavedBattleGame.cpp` `initUnit` `:1949`, `initItem` `:2014`, `createItemForUnit` `:2027`, `createItemForUnitSpecialBuiltin` `:2051`, `createItemForTile` `:2068-2088`; the parsers at `BattleUnit.cpp:7850`, `BattleItem.cpp:1697`, `RuleSoldierBonus.cpp:163`):
- **`BattleCreationHooks.cs`** (new, a partial of `BattleScriptHooks`): `CreateUnit` (the armor's `createUnit`), `ApplySoldierBonuses` (the `applySoldierBonuses` script of each soldier bonus of a soldier's unit, in `Soldier::getBonuses`' order: by list order; the runtime linker now refuses two soldier bonuses of one `listOrder` as `Mod::loadAll` does, so the order is total) and `CreateItem` (the item rules' `createItem` with the unit the item was made for, or none), each with the global events of its parser around it (an owner with none runs the events alone). Inputs by the catalog's names: `unit`, `item`, `battle_game` (`save_game` for the soldier bonuses'), `turn`, `soldier_bonus`, `rules`; no outputs. The three parsers join `CombatFamilies`.
- **Call sites** (every creation the port makes): `UnitEquipment.InitUnit` ends with `CreateUnit` and `ApplySoldierBonuses` (the generator's X-COM soldiers and vehicles, aliens, civilians, the reinforcements' waves, a spawned unit, a converted unit, the next stage's aliens); `CreateItemForUnit` and `CreateItemForTile` run `CreateItem` after the item joins the battle (the loadouts, the built-in and fixed weapons, the living weapon, the vehicle's clip, the craft's inventory pile, the map blocks' and random items, the alien fuel, the death trap's item); `AddSpecialWeapon` runs it before the unit keeps the item (the built-in special weapons of a new unit, of a unit whose armor a next stage changes and of an older save's unit that has none: `BattleState.Restore` installs the content's hooks and the campaign link before its items, for this); the corpses of a death, of the debriefing's out-threshold units and of the next stage's units run it with the unit set and no owner; a spawned item (`PlaceSpawnedItem`: an explosion's and the briefing's primed item's) runs it with its owner after its previous owner is set (`CreateItemForTile(..., initialize: false)` leaves it to the caller, as `createTempItem` does).
- **Loader**: `soldierBonuses` is a script-owning section of group `soldier` (`ContentScriptCompiler.SectionGroups`), so a soldier bonus's `scripts: applySoldierBonuses` compiles (it was refused as `OXCE-MOD-0027`). `RuleSoldierBonus` is a bound script type: its `getTag` and the twelve `Stats.get*` getters answer from `RuntimeSoldierBonusRule` (`BattleScriptRuleBindings.RegisterSoldier`, `BattleScriptTagBindings`), and the content's tag table holds the initial tag values of a soldier bonus (`ScriptTagTable`).
- **The battle's stream during generation**: `BattleGenerator.Generate` hands the campaign's stream to the battle (`state.Random`) before the units and items are made, where it did so after, so a creation script that draws takes the stream the generator's own draws take. The map blocks' items are made inside the map's draws as in the reference: the battle is made as the map generator makes its map (`BattleMapGenerator.Generate` takes a factory for an `IBattleMapItemSink`, `BattleGenerator.MapItemSink` on the battle), each item is created with its script as its block places it and its fuse timer is drawn after, and the next stage's new map takes the battle's place as it is laid down. `Generate` and `BattleState.Restore` take the campaign's link (`CampaignLink`) too, and the next stage's copy takes the live link for the stage that goes on and the trial link, marked `IsTrialCopy`, for its trial, so a creation script reads the difficulty and the soldiers and writes the campaign at generation, at a load and at a stage.
- **Retired**: `battle.creation-script-unsupported`, `BattleFlowReasons.CreationScriptUnsupported`, `BattleCreationScripts.cs` (`CreationScriptRefusal`) and `ReachableRules` (nothing asked it any more; `BattleCombatScripts.cs` keeps `ScriptRefusal`, now static, for the fixed options only). `FirstTurnRefusal`, `TurnEndRefusal` and `BattleDebriefing.Refusal` no longer ask a creation check; the next stage's `Make` neither. The `Programs` helpers of `BattleScriptHooks` and `BattleScriptRunner`, with `BattleScriptProgramRef`, are deleted (no caller was left).
- **`IBattleHooks`**: `CreateUnit`, `ApplySoldierBonuses` and `CreateItem` (no-ops by default). ADR 0045 has the section "The creation scripts (S9)".

Left out:
- **The pre-battle inventory's armor change** (`InventoryState.cpp:496`, `initUnit` after `updateArmorFromSoldier`): the port has no pre-battle inventory command that changes a soldier's armor, so there is no call site (the base's armor change before a battle is made on the soldier, and the next stage's change is ported). A branch that adds that command calls `UnitEquipment.InitUnit`.
- **`isPreview`'s early returns**: the port has no preview battle.

Tests: `BattleCreationScriptTests` (24 tests: an armor's script for each generated unit with the turn, the global events around it and alone, a soldier's bonuses after the armor in list order, a bonus's own rule as input with the events around each bonus (the test rules' PILOT_BONUS included), an item made for a unit and for a tile with the turn, every generated item, a special built-in weapon, a spawned item with its owner and its previous owner, a corpse with its unit set, a converted unit and a spawned unit, the debriefing's body, a battle with all three families confirming and playing its briefing, a next stage's units; at generation a script that reads the difficulty and the soldier and writes the geoscape game; a script that draws finds its value in the campaign's stream; the count of runs equal to the generated items; the map items made through the sink, and their scripts' draws found in the campaign's stream between the grenades' fuse draws, the pick and the clips (the order of `loadMAP`: a script, a fuse draw, a script, a fuse draw, the pick, a script); the next stage's corpses and armor-change special weapons; the load's special weapons with the campaign link; the next stage's trial and adoption writing the campaign once). `BattleGravityTests` has the death trap's item, `BattleReinforcementTests` a wave's units, `BattleEndTurnTests` the loaded battle's panic kept pending under the fixed `autoCombat` option and `RuntimeRuleLinkerTests` the unique list order. Each call site was checked by removing its call (or its argument) on a scratch edit: the test of the site fails. `BattleCombatGroundworkTests`, `BattleTurnEndTests` and `PrivateBattleOutcomeAcceptanceTests` lose the creation refusal (Rosigma's saves now end at `battle.return-from-mission-script-unsupported`); `BattleReinforcementTests` loses the `ReachableRules` test.
Not tested: the alien fuel's own call and the random items' (both are `CreateItemForTile`, which the map items' and the death trap's tests cover). A creation script cannot write the mod's or a skill's tags (`rules` is read-only in the reference's parser), so the trial's `IsTrialCopy` mark is checked on the copy's flag alone.
The next stage's `Trial` runs the stage on a copy and runs the creation scripts on it too; the copy has the trial link and the trial mark, so its writes (the campaign's, a soldier's, the mod's and skills' tags) are dropped and the adoption writes them once. S11 deletes the trial (plan A3).

## S10: returnFromMissionUnit and the reserved craft equipment (2026-12-06)

Ported (reference: `BattleUnit.cpp` `postMissionProcedures` `:4411-4506`, `ModScript.h` `ReturnFromMissionUnitParser`, `Soldier.cpp` `autoMoveEquipment` `:491-545` and `setCraftAndMoveEquipment` `:569-590`, `Craft.cpp:665`, `DebriefingState.cpp:921-929`, `Mod.cpp:2461-2479`):
- **`BattleReturnHooks.cs`** (new, a partial of `BattleScriptHooks`): `ReturnFromMissionUnit` on the returning soldier's armor with the global events around it; inputs `unit`, `battle_game`, `soldier`, `statChange`, `statPrevious`, `health_loss`, `mana_loss`, `rules`; outputs `recovery_time`, `final_mana_loss`, `final_health_loss`. The parser joins `CombatFamilies`; `StatAdjustment`'s twelve getters are bound (`BattleScriptStatAdjustment`). `PostMissionProcedures` writes the grown statistics and rank to the soldier before the script, reads his statistics back after it, then sets the wounds and losses from the outputs. ADR 0045 has the section "The return-from-mission script (S10)".
- **Refusals retired**: `battle.return-from-mission-script-unsupported` (`ReturnFromMissionScriptRefusal` and its callers at the first turn, the end of turn, the abort and the debriefing) and the equipment reason of `battle.debriefing-unsupported` (`ReservedEquipmentReason`).
- **The reserved craft equipment**: `RemoveWoundedFromCrafts` moves, with the option on, one piece of each non-fixed layout item and of each loaded ammunition from the craft to the stores before the soldier leaves the craft (`MoveLayoutToStores`); the reserved list is derived and not saved. ADR 0044's entries are amended.
- **`CampaignOptions.RemovedFixedUserOptions`**: the six keys of `Mod.cpp:2464-2469`; `WithFixedUserOptions` skips them, so a mod cannot fix `oxceAlternateCraftEquipmentManagement` (the other five are not modelled).

Tests: `BattleDebriefingUnitsTests` (a script reading the grown soldier and the growth and changing growth, recovery and losses; `mana_loss` and `health_loss` read as the battle's losses with the replenish switch off; the events around the armor's script and alone; no growth listed for the missing or the dead (the hook is only called for a returning soldier); the outputs overriding direct writes), `BattleFinishTests` (the layout's move with the fixed item and the fixed item's clip, and no move for an unhurt soldier, no layout or before the first month; the debriefed game saved, reloaded and continued like the never-saved one with the moved equipment and a script's growth; the aliens' crash debriefed with the armor's script and refused at the briefing when its debriefing would refuse; the refusal tests now use a failing mission event), `BattleScriptBindingTests` (the twelve getters), `StrategicWorldOptionsTests` (the fixture fixing the six keys leaves a new campaign's and a loaded save's value; the loaded save's own false against the fixture's true). Scratch checks: dropping the key from the set, the fixed-item test, the ammunition loop, the pre-script write and the `statChange` input each fail a test.
Private tests: the Rosigma saves are no longer refused at the briefing, so `PrivateBattleGenerationTests` meets their play-through, which fails in the acceptance harness (Release run before the exemption: `STR_UNABLE_TO_THROW_HERE` for a battle with a grenade, and a viewer's overview lacking a unit seen at `UnitWalkOpenedDoor` and at `UnitConverted`). That play-through is S11's first acceptance scenario, so `AssertPlaysOrIsRefusedAtTheBriefing` takes `play: false` for the Rosigma family (the briefing's inventory phase is still checked), and the three refusal entries of `AssertShapes` are gone. `PrivateBattleSaveTests` skips the turn loop of `BattleAcceptanceTurns.Play` for the Rosigma family for the same reason (`Player saw unit ... at UnitHit, but never has it in its overviews`), still reloads each save at its player's turn with the validation and sight checks the loop made before its first `EndTurn`, and finishes their battles; `PrivateBattleOutcomeAcceptanceTests` now debriefs all its saves, Rosigma's included. S11 removes both exemptions.
Left: `PrivateBattleOutcomeAcceptanceTests.WithoutAlternateEquipment` and the long runs' artifacts still carry the old reason: S11 turns the option on again.

## S11: Rosigma's first acceptance scenario (2026-12-06)

Reference: none new. Plan: S11's row of the Branch 8 section.
Built:
- **S10's two exemptions removed.** `AssertPlaysOrIsRefusedAtTheBriefing` has no `play` parameter and `PrivateBattleSaveTests.AssertFreeUnitWalks` no `playTurns`: the three Rosigma battles and its three active-battle saves play their turns (Release: the Early landing battle takes about 11 minutes, `PrivateBattleSaveTests` about 9). What the exemptions hid were three harness assumptions, not port defects: (1) `BattleAcceptanceTurns.AssertFiltered` required a unit that the player saw when an event named it to be in an overview, spotted or with a tile afterwards, which a unit that died, was knocked out, converted or walked on in the same turn cannot satisfy (the stamp is exact at the event; only the check after the turn was too strict, so it now accepts a unit that `IsOut`, was converted or stepped); (2) `BattleAcceptanceCombat.Throw` tried only the soldier's own level's discovered tiles, of which a soldier standing in its craft (Rosigma's 40x40x9 PLAINSSAND/PLAINS landing, level 1) has one to three at distance 3 to 9, so every throw was refused with `STR_UNABLE_TO_THROW_HERE`; the harness now tries the soldier's level, then the level below and above (up to 200 tiles), and the grenade assertion passes (Release, 3 minutes), no port defect; (3) `BattleAcceptanceFinish.AssertSoldiersBack` asserted the reference's recovery bounds (none for an unhurt soldier, at most one and a half times the loss), which Rosigma's infection script breaks legitimately (`scripts_infection_mechanics.rul:52` adds the infection damage to `recovery_time`), so the bounds are asserted only for a content without scripts (`BattleScriptHooks.For(content)` is null); the health-missing check stays.
- **The corpus runs with `oxceAlternateCraftEquipmentManagement` on:** `PrivateBattleOutcomeAcceptanceTests.WithoutAlternateEquipment` and the option-off restore in `EachActiveBattleSaveIsAbortedAndFinished...` are gone; the long runs finish with the saves' own options.
- **The first acceptance scenario:** `PrivateBattleOutcomeAcceptanceTests.RosigmasEarlyTerrorLandingIsPlayedAndFinishedAndTheCampaignRunsOnToTheMonthlyReportSavedAtEachStep` (the vanilla chain's body, now `AssertLandingChain`): `early/Early.sav` to its terror landing, saved and reloaded before the battle, the battle played 3 turns with its reloads and aborted and finished, saved and reloaded after the debriefing, on to the monthly report with the report's rating checked. It passes (6 minutes). `PrivateBattleGenerationTests.RosigmaEarlyTerrorLandingGeneratesTheFirstAcceptanceBattle` plays ten turns and finishes.
- **`OxceSaveAdapter.BuildSoldier` writes `equipmentLayout`** (`EquipmentLayoutItem::save`: position and fuse only when set, `ammoItem`, `ammoItemSlots` up to the last loaded one with `NONE`, `fixed` only when set), as S10's fixes worker found missing: a soldier whose closing inventory saved a layout lost it at the next save. The soldier's layout in memory is always what is written and an empty one writes no key, as `Soldier::save` does (the audit's S11-H1: the source node's entries are no longer kept, so a layout the inventory emptied or whose entries the load dropped for missing rules is not written back). Tested by `CampaignSaveRegressionFixtureTests.ASoldiersLayoutIsWrittenAsEquipmentLayoutItemSavesIt`.

**The defect `PrivateBattleSaveTests.ActiveBattleRootsLoadAndRewriteToTheirSource` found (closed, second part):** `rosigma/battlescape 2.sav`, turn 1 (battle turn 3): a reload at the player's turn lit (4,7,2) at 15 where the live battle had 13 (shade 0 against 2; the ambient layer). Not a port defect: a roof object above the tile (4,7,3) burned away in turn 0's end (`SpreadFireAndSmoke` -> `DestroyPart`), and the end of turn recomputes the light from the fire layer up (`BattlescapeGame.cpp:702`, `calculateLighting(LL_FIRE, invalid, 0, true)`; the port's `BattleTurns.cs:131` does the same), which keeps the ambient layer, where the sun's shading under a roof lives (`calculateSunShading` only for `layer <= LL_AMBIENT`). The reference's live battle keeps the stale 13 until a load recomputes the whole map from `LL_AMBIENT` (`SavedBattleGame.cpp:481`), so the port's live side and its load are each the reference's. Pinned by `BattleLightingTests.ARoofThatBurnsAwayLeavesTheSunShadingUntilTheAmbientLayerIsRecomputed` (fast). The harness's `ForgetWhatTheSaveDrops` now also recomputes the live battle's ambient light as a load does (derived state a save drops), so the live battle and its reload play on from the same light; `AssertSameSight` names the save and the turn first in its message. The class passes in Release (25 minutes for its tests).

**The second part built:** the cost rows of "Rosigma's largest map with its scripts on" in `docs/performance-baselines.md` (the field of view at a load, a reachable and level query, a throw, a shot, the AI turn, `FinishBattle`, and each script family's per-call cost from the new `PrivateBattleSaveTests.EachRosigmaScriptFamilyRunsOnTheLargestMapAndItsCostIsRecorded`); the coverage tests `BattleScriptBindingTests.NoBindingOfABattleParserGroupIsUnbound` (every catalog binding of the battle parsers' groups is bound; the battle screen's reads, listed under S3, belong to the sprite parsers' groups alone) and `NoScriptRefusalCodeIsLeftInTheSources` (no `-script-unsupported` code in `src`; `BattleState.ScriptRefusal` only gates the fixed user options).

**Findings for the next readers:** an AI turn on Rosigma's 60x60x8 maps costs 30 to 86 seconds in Release (23 aliens); the scripts' share is about 20 ms, so the cost is the brutal AI's whole-map scoring, a candidate for a later optimisation (it also makes the three Rosigma play-throughs 6 to 18 minutes). No Rosigma sample fired a blast, so the explosion's cost on that map is the grenade's throw command. Not done (the plan's S11 row asks for both, so they are open, owned by S19a-S19d's oracle which plays a forced win on both sides): (1) a battle played to an outcome on Rosigma, rather than the ten-turn or three-turn abort (the first scenario's chain reaches the debriefing and the monthly report by an abort, not by a played outcome); (2) an explosion's cost on the largest map, since no Rosigma sample fires a blast (branch 5's plan staged a blast from the corpus for such a case; S11 did not stage one); the next stage's `TrialRefusal` stays for the briefing's one caller, as the plan's A3 row says.

## S12: shadow promotion, the mechanism (2026-12-06)

Reference: none new (`GeoscapeState`'s time handlers are what the shadow runs through the port's own handlers). Plan: S12's row of the Branch 8 section, "Shadow promotion" decision, [ADR 0038](decisions/0038-battle-aggregate.md), [ADR 0035](decisions/0035-staged-ticks-on-a-shadow-copy.md) ("Promotion", written by this slice).
Built:
- **The mark.** `CampaignCapabilityRegistry.Restriction(order, name, check)` registers a preflight whose reason is an unproven mark, not a refusal; `CampaignHandlerTable.Preflight` collects the marks of a pass (`ref List<string>`, created on the first mark, so an ordinary tick allocates nothing more) and goes on with the later checks, so a hard refusal after a mark still stops the tick and the pass that execution reads is built to its end. `TimeEffects.Marks` and `HasPromotion` expose them. No existing preflight is converted: the family slices (S13-S18) do that, each deleting its forecast and variant tests in the same commit.
- **The promoted tick** (`TimeEffects.Promote`, called by `CampaignTimeDispatcher.Advance` instead of the staged path when the pass has marks): `CreateShadow`, the shadow's own first preflight, then every level from the highest to the five-second one on the shadow, with the stage points' recheck after each (the shadow's failing recheck refuses the tick; it does not fault the campaign as the real tick's recheck does). `UnsupportedTickException` (typed, `Reason`), `InvalidDataException` and `OverflowException` thrown by a handler refuse the tick with their reason, nothing changed and the random source's state put back (`finally`, unless adopted).
- **The adoption** (`CampaignState.AdoptFrom`, `CampaignPromotion.cs`): the promoted tick first asks the adoption gates (below) and validates the shadow (`ValidateState`, the capabilities' validators), refusing the tick with the message if either fails. Then the campaign takes over its clock, histories, counters, countries, regions, a clone of each base (own craft lists, so the restore's load-style normalization of craft destinations leaves the shadow's live ones to be copied back), dead soldiers, script values, restrictions and flags, restores every capability from the shadow's capture and copies the shadow's transient state back (`CopyTransientTo`, whose world copy now clears its target first, so it serves both directions). The random source is shared, so its advanced state is already the shadow's; the notifications and the auto-patrol candidates of the shadow's effects are added to the real effects, which pause as a notification does. "No rollback" holds: the real campaign never ran the tick.
- **The guard.** A shadow shares the interceptions with the campaign (ADR 0035), and a promoted tick runs the five-second level, which changes them. `registry.PromotionGuard(inUse)` (the world registers "an interception or a pending one exists") keeps a mark a refusal while shared state is in use: the same reason as before promotion, so no case gets worse. The family slice that needs promoted ticks with a live interception clones them first. The audit's H2 and H1: what a promoted tick leaves on the shadow that the campaign cannot take over is refused by an adoption gate (`registry.AdoptionGate`, run on the shadow after the tick): an interception started by the tick (a dogfight is bound to the world that made it; "A promoted tick that starts an interception cannot be adopted yet.") and the base-defense window (it parks its UFO with no destination and is not saved, so no snapshot holds it; "A promoted tick that opens the base defense window cannot be adopted yet."). Both are named restrictions owned by S15, which rebinds interceptions to the adopting world and gives the window a snapshot form. The staged stage-point recheck (H3) treats a mark found after a stage point as a refusal on the unpromoted path (`PreflightStages` and the real `Restage`), as the restriction was before it could mark.
- **Tests.** `StrategicPromotionTests` (twelve; the audit added the transient and craft-destination adoption, an `InvalidDataException` refusal, a failed validation of the shadow, a mark found at a stage point of an unmarked tick, and an interception started by the tick) and `StrategicBaseAttackTests` (the defense window opened by a promoted tick), each checked against a scratch edit of the line it pins. The first seven: a marked tick adopted like an unmarked control (events, notifications, random state, snapshot, and each capability restored once more), adopted state saved, reloaded and continuing like the control for 40 ticks, an unsupported case refusing twice with the campaign and the stream unchanged, the guard keeping the mark as the refusal, a hard refusal after a mark, a failing recheck after a stage point refusing without faulting, and an unmarked tick not promoted. Checked against scratch edits: without the stream put back the two refusal tests fail on `RandomState`, and without the capabilities' restore the adoption test fails on the restore count. `PrivateStrategicPromotionTests` measures the mechanism on the 11 staged campaign saves.
- **Adoption measured** (`artifacts/private-promotion-measurements.json`, Debug build, median of three; the ADR 0038 gate before any forecast goes): the shadow copy costs 0.4-0.6 ms on the vanilla saves and 1.4-2.0 ms on Rosigma (`Begining.sav` 1.5, `Early.sav` 1.7, `Middle.sav` 1.4, `_autogeo_.asav` 2.0), the adoption of an unchanged shadow 0.1-0.2 ms and 0.6-0.8 ms. On every save one hour played on a shadow and adopted leaves the campaign exactly where the same hour played on a control does (`Assert.Equivalent`, strict, and the random state). Against the month tick's 62-151 ms, a promoted tick's overhead is small; against an ordinary tick (3-26 us) it is large, which is why only a tick with a mark pays it (ADR 0033's budget is unchanged).
- **The triage** (`tools/generate-refusal-inventory.py`, `docs/phase-6-refusal-inventory.md`): 38 of the 136 named restrictions (the count at S10's commit; the plan's 137 included a string S10 retired) were not restrictions (30 in the first pass, 8 after the audit: the retaliation spawning's three content checks, the event payload's and arc research's missing base, the script listing's timeline, the monthly accounting's armor rule and a site's dormant UFO): save and extension input (`Missing required mapping/string`, the research diary date, the extension manifest and state schema), content and save checks (a world mission with no race or region, two sites on one UFO, a transfer arriving with no hours left, a UFO with no valid link, a craft or soldier without its state, a campaign made or restored from content that is not runtime-linked), invariants (`Unsupported campaign command`, the score bounds, a globe target kind) and command refusals the reference also makes (a transfer's destination, an order's selection, a soldier outside a transformation's requirements). They moved to `input` (561), `invariant` (68, with the adoption fault) and `action` (77). The 98 that remain, and the two promotion refusals above, are each given an owner by a pattern table in the generator (`FAMILIES`; a new restriction with no owner stops the generator): S13 22 (the detection, price and country scripts' forecasts and bindings, and the price forecasts of research and of alien-base deletion, both spellings in one slice), S14 19 (production and stock forecasts, the retargeting inputs, the fuel refund), S15 18 (the world simulation of UFOs, waves, escorts, mission scripts, craft removal, hunting coordinates, the two promotion refusals), S16 27 (sites, objective and operation bases, marker namespaces and counters, latitude domains, the research forecasts of sites), S17 12 (alien base generation, hunting, upgrades, self-destruction, retaliation), S18 1 (the debriefing's soldier template fields) and S18b 1 (airborne craft transfers). The families keep the plan's S13-S18 rows: none outgrows a worker on its count, S18 shrank from the plan's list (logistics, servicing, recruitment and transformation strings were input or command refusals), and S13's two promotion-specific parts stay as the plan has them (the price scripts in player commands, the VM step bound).
- **The plan's S18 row** says "logistics, servicing, recruitment, transformations, arc research, events, monthly context and script selection": after the triage only one string (the debriefing's soldier template fields) is left, so S18 is a small slice; it may take S18a1 or S18b's neighbours when its turn comes.

Not done, by design: no forecast is deleted and no existing preflight becomes a mark (the family slices do both). A promoted tick with an interception in use stays refused (the guard above), as does one that starts an interception or opens the base-defense window (the gates above). A promoted tick is not profiled: the shadow has no `CampaignTimeProfile`, so a host's profile records only the real preflight of a promoted tick.

## S13: promotion, the strategic scripts: the detection, price and country scripts (2026-12-07)

Reference: `Base.cpp:567-570`, `Craft.cpp:1215-1218` (the callers), `Script.cpp` `executeBase` (the error rule, ADR 0045). Plan: S13's row of the Branch 8 section, "The strategic script bindings are this branch's".
Built:
- **The mark.** `registry.Restriction(WorldSimulation + 1, "detection scripts", ...)` (`CampaignWorldDetection.cs`): `DetectionScriptsMayRun` marks a half-hour tick of a campaign with a base when a flying or landed UFO (or, with a mission present or a day tick with an alien base, whose day handler can create the mission, any UFO rule) has a detection script that is not the identity. The tick runs on a shadow and is adopted (S12). The world simulation's own preflight stays a hard refusal for the other families, so a mark after it does not weaken them.
- **Execution as the reference.** `RunDetectionScript` runs with `ContinueOnRuntimeError` (a zero divisor or modulus, a wave period: the program ends with its registers standing and the chain goes on). The step bound, the event-chain bound, an unsupported binding, a missing mod inventory role, a missing inventory move cost, a null move destination and a `getRandomDamage` with a profile and a state throw `UnsupportedTickException` (the reference crashes or has no such bound; ADR 0045, "The strategic scripts"); a loop with no end simply runs up to the step bound, so a promoted tick is refused with the campaign untouched. A null `RuleMod` receiver of `getSmokeReduction` reads 0 as the reference's wrappers do; the conversions of a damage query, a UFO or craft percentage and the UFO and craft statistic sums are unchecked (`DetectionInt`: a double or float that does not fit an int reads as `int.MinValue`, as x86 converts it).
- **Deleted** (forecast and its tests): `WorldDetectionScriptSafety`, `NumericSafety`, `ReferenceForecast`, `ScalarForecast`, `ScalarRanges`, `ScalarConditions`, `TextForecast`, `WaveRanges`, `BoundedQueries`, `InventoryCosts`, `ModSafety`, the damage queries' forecast, `ReserveDetectionScriptWork` with its craft-source and stat scans and their `ForecastLimits` strings; the forecast tests of the `StrategicWorldDetection*` classes (the type-level tests of the deleted classes and the variants that asserted a refusal).
- **Tests** (`StrategicWorldDetectionScriptsTests`): scripts the forecast refused (an unbounded loop, a zero divisor, a zero modulus) detect as the identity control on a promoted tick and reload like it; a null Mod receiver; an unsupported binding refusing with nothing changed; the oversized literal loop meeting the step bound and refusing the tick. The surviving detection classes (276 tests before, 18+ rewritten) pass.

`StrategicWorldEnduranceTests` allows the promoted boundary 1,600 B and cleanup 1,024 B per additional UFO with the query rules (they mark the half-hour tick; measured about 1.1 kB and 0.55 kB), the unpromoted bounds unchanged; `CampaignCapabilityRegistryTests` lists the new preflight.

### The price and country scripts (second portion)

Reference: `RuleItem.cpp:970`, `:999` (the callers), `Country.cpp:233-235`, `Script.cpp` `executeBase` (the error rule).
- **Execution as the reference.** `ItemPrice` (`CampaignPriceScripts.cs`) runs the item's `buyCostItem`/`sellCostItem` chain with `ContinueOnRuntimeError` on today's state: no forecast context, no work charges, no daily or country-activity projection (the script reads what the tick has made when it runs). The step bound, the event bound, an unsupported binding, a missing inventory role or move cost, a null move destination and a `getRandomDamage` with a profile and a state (`WorldDetectionDamageQueries.RandomDamage`, shared with the detection scripts; the state is unreachable from a strategic script, so the helper is what the test pins) leave `unavailable` set: a quote row is unavailable, a sale, purchase or containment command is refused before its first change, a promoted tick throws `UnsupportedTickException` from `CompleteProductionUnit`. A null Mod receiver of `getSmokeReduction` reads 0 and a damage query that does not fit an int reads as `int.MinValue` (`CampaignWorld.DetectionInt`), as in the detection scripts.
- **The mark.** `registry.Restriction(ResearchProduction + 1, "production price scripts", ...)` marks a tick whose "research and production" preflight finds a selling production, with units due, of an item with a price script (`_productionPriceScripts`, `PriceInvocationFor`); the tick runs on a shadow. The production price forecast of that preflight is deleted (the days range, the aggregate work, the research and country projections).
- **The UFO retargeting forecast** (`CampaignProductionStockForecast.cs`, S14's strings) cannot price a scripted sale: that project's proceeds are uncertain (`scriptedSale`), so what the funds decide later (a later project's cost or a non-final start of this one) is refused with "UFO retargeting requires shared production accounting forecasts"; an unscripted sale is priced as before.
- **A month tick is marked** whenever a detection script could run (`DetectionScriptsMayRun`): the month's handlers create the missions and UFOs its half-hour pass detects, and a mark found only after a stage point is a refusal (the Rosigma saves stopped one tick before the monthly report). `PrivateStrategicWorldTests`, `PrivateStrategicLogisticsTests`, `PrivateCampaignSaveTests` and the two Rosigma battle classes (Release, `gcServer`) pass with the corpus present, none skipped.
- **Deleted**: `WorldActivityPreflight` and `CampaignWorldCountryActivity.cs` (the hourly country activity projection), `PreparePriceResearchForecast` and `PriceForecastContext`, `ForecastLimits`' four production-price strings, `WorldDetectionDamageQueries.InIntegerRange`, the two projection tests of `StrategicProductionPriceCountryTests`.
- **The country script** (`RunNewMonthCountry`): the same options (the reference's error rule), the cumulative work budget gone, a call the reference crashes on or the step bound failing the month (a refusal of the staged tick) as before; an unsupported binding stays that refusal.
- **Tests**: price (`StrategicProductionPriceMetadataTests`' partials, `StrategicPriceInvocationTests`): a zero divisor ends the script in a quote, a sale command and a tick; the step bound refuses a quote row, the sale command and the tick with nothing changed; an unsafe inventory call makes a quote row unavailable; a null Mod smoke reads 0; damage conversions out of the int range; `RandomDamage`; country (`StrategicMonthlyCycleTests`): a zero divisor and the step bound. Detection (the tests the first portion left out): a null move destination, `RandomDamage`, the damage query's int-range reading. Reworked in `StrategicWorldHuntingTests`: the scripted-sale retargeting cases (refused with the reason above), the daily research price cases (the price reads the draw the tick made), the zero divisor (runs) and the step bound (refuses). Each new test was checked against the line it pins (undone, failed, restored).

**The bindings (audit S13-H2).** The eight `RuleMod.getSoundOffset*`/`getSpriteOffset*` bindings (`Mod.cpp:6716-6723`) are bound on the detection and price/country parsers (`CampaignWorld.ResourceOffset`, the battle scripts' `OffsetOf` over `ScriptTagTable.Resources`; a null receiver reads 0); `StrategicPriceInvocationTests` pins one, and the tests that used one as the unsupported example use `RuleArmor.getArmor` (price, country, containment) or a missing `STR_GROUND` (detection). The closure ledger no longer lists them.

**Audit closures (S13 audit, 2026-12-07).** H1: a day tick with an alien base is marked (`ADayTickWithAnAlienBaseIsMarked...`); H3: the price sentinels fail with `set cost_current 3; return cost_current;` and the detection ones with `return DETECTION_NONE 0;`, values distinct from the identity result; M1: `ConversionsAndSumsThatDoNotFitAnIntRead...` (a zero UFO damage maximum, a damage maximum sum, a speed sum, a craft zero maximum); M2: a purchase charged the scripted price and a step-bounded purchase refused; M3: ADR 0045's new section; M5: S14's row takes the retargeting forecast's accounting input and the random-production sale caller (L4: `ProductionCompleteState.cpp:215-240` prices a random output through `getSellCostAdjusted`; the port has no such command, S14 owns it with the production).

Open in S13: the 78 restrictions of S14-S18b stay. The 12 strings left to S13 are the two marks (detection, production price scripts) and the typed refusals of a call the reference crashes on or has no bound for (a null move destination, a missing move cost, a missing inventory role, random damage with a state, the step and event bounds; detection and price). Those are decided differences recorded in ADR 0045, not work for a later slice.

## S14: promotion, production and stocks (2026-12-07)

Reference: `GeoscapeState::time1Hour`, `Base`'s production, `ProductionCompleteState.cpp:215-240`. Plan: S14's row of the Branch 8 section.
Built:
- **The mark.** The 17 refusals of the retargeting input forecast (craft consumption, fuel stock, ammunition reuse, shared accounting, material and personnel, the stochastic craft, facility and production material forecasts, the arrivals, the daily research identity and fuel-stock cases) return `ForecastLimits.RetargetingInputsUnproven`. `ForecastHuntingCrafts` turns it into the pass's `RetargetingInputsUnproven` flag (cleared by `BeginWorld`) and fills the crafts' states as they stand; `registry.Restriction(WorldSimulation + 2, "UFO retargeting inputs")` marks the tick. The scripted-sale accounting refusal of S13 is one of the 17.
- **Execution.** The 15 "changed after world preflight" checks of the world's handlers and the retargeting step throw `UnsupportedTickException` (a subclass of what they threw); a production transfer that cannot be numbered throws it with "Production arrivals exhaust the transfer identity range." (an overflow before).
- **The random-production sale.** `SellRandomProducedItems` (`CampaignRandomProductionSales.cs`), see ADR 0045's S14 section.
- **S14b: the offer is the project's.** The reference opens one `ProductionCompleteState` per finished project (`GeoscapeState.cpp:2354`) for any end type of a rule with random outputs, holding a copy of the project's list; a click sells the row (up to what the stores hold, the row shrinking or going), OK closes the window and what is not sold stays in storage. `SellRandomProducedItems` is now `(BaseId, ProductionRuleId, ProjectIndex, ItemId, Quantity)`, the index being the project's place in the base's production list as the advance found it before it removed the finished ones; `RandomProducedItemsSold` carries it; the rights are keyed by base, rule, project and item. S14b refused a load of a base with two projects of one rule (`ValidateBase`), although `Base::load` accepts such a save and plays both; S14c (below) retires the refusal on the maintainer's decision, so the place separates projects of one rule as well; `TheOffersOfAPromotedTickSurviveItsAdoption` sells after a tick the mark ran on a shadow; `AProjectIsNamedByItsPlaceInTheBasesList` (scratch-checked by keying the offers without the place) pins it with two productions that end together. Not saved and cleared on the next advance, as before.
- **Triage.** "Production rule contains an unsupported negative value." (content the reference does not check) and "Item flight fuel refunds require a positive refuel rate." (an unguarded division, typed as invalid data) are `input`. S14 owns one string, the mark.
- **Tests.** The refusal tests of the sites the suites reach (11 of the 17: `AssertTimePromoted`'s control run, with the hunters or the alien base removed so that the tick is not marked, must leave the same funds, research and base stores, and the adopted campaign must capture and restore equal; the helper's own scratch check is that dropping the incomes from the adoption fails the price tests) became `AssertTimePromoted`; the other sites have tests of their own (see "S14 sites reached" below); where they compare against the native rows (`StrategicWorldHuntingMaterialTests`, the ammunition and random-production classes) the same rows are still checked. `StrategicRandomProductionSaleTests` (16 after S14c), the capability registry test lists the new restriction. The production preflight bounds item arrivals too (`ItemArrivalIdentityReason`: exact within the hour, as a whole on a day tick), `PreflightStages` refuses an `UnsupportedTickException` like the other refusals, `SellRandomProducedItems` sells only what the summaries of the productions that ended in the advance still offer (cleared when time advances, shrinking as the reference's list does; not saved).

Left: the forecast's exact part stays (the hunting forecast for a tick it can bound), as do the many other forecasts of the world pass (S15-S17's). In a marked tick the preflight reads the crafts as they stand, so a later preflight that would have refused on a predicted state may pass and its handler then stops the tick with the typed exception; the handlers that throw a plain `InvalidOperationException` for a case the preflight guaranteed away are not all converted (the 15 above are).

## S14c: several projects of one production rule in a base (2026-12-07)

Maintainer's decision of 2026-12-07: the port accepts a base holding several projects of one production rule, as `Base::load` does (`Base.cpp:199-212`, no duplicate check), and plays them as the reference does (`GeoscapeState::time1Hour` steps each `Production`, `GeoscapeState.cpp:2346-2356`, and opens one `ProductionCompleteState` per ended one).
Built:
- **The load refusal is gone.** `ValidateBase` no longer refuses "A base cannot contain duplicate production projects." (the refusal inventory loses the string); research projects keep their duplicate check (not in this decision).
- **The advance tells projects apart by place.** `AdvanceProductionHourly` walks the list by index and removes the ended projects by index (it located them by `IndexOf` on record equality before, which tells two projects only by their dictionaries' identity); the place it found a project at, before any removal, names its window (`OfferRandomProduction`, as S14b) and is carried by the notification: `CampaignProductionProgress(BaseId, RuleId, ProjectIndex, Produced, StopReason)` (closes S14b audit L2). The client's text is unchanged.
- **The save writer.** `BuildBase` no longer refuses two projects of one rule; the nth project of a rule overlays the nth saved project of that rule, so the opaque keys of each survive a rewrite while the list is unchanged (a lookup by rule alone gave both the first one's; the port has no project identity, so the keys follow the position within the rule and move if an earlier project of the rule has ended, and the reference writes no unknown keys at all).
- **Where a command names a project.** `ConfigureProduction` finds a project by rule, so with several projects of the rule in the base it refused ("Several projects of this production rule are in the base; a command cannot name one of them.", retired by S14d, see "S14d") and changed nothing, instead of editing or cancelling the first (the reference's manufacture screen opens the selected row, `ManufactureState.cpp:236-240`); naming a project by place in the command and `CampaignProductionChanged` was left open and is S14d. The start screen lists no rule with an ongoing project (`SavedGame::getAvailableProductions`, `SavedGame.cpp:1918-1930`), so neither side can add a second project in play: the choice list carries "Production is already in progress." for such a rule and `ConfigureProductionProject` has a `Start` flag, which the client's Enter sets, that refuses a start of one (the edit of a single project without the flag is unchanged). Capacity (`UsedWorkshopSpace`) now excludes the edited project by place, not by record value. Everything else (facility damage, the forecasts) walks the list and never keys by rule.
- **Tests** (`StrategicRandomProductionSaleTests`, replacing `ABaseWithTwoProjectsOfOneRuleIsRefusedAtLoad`): `TwoProjectsOfOneRuleFinishTogetherAndEachOpensItsOwnWindow`, `TwoProjectsOfOneRuleProgressApartAndTheNotificationCarriesThePlace` (one ends in the hour and the other the next, now at place 0, with both hours' random outputs), `ASaveWithTwoProjectsOfOneRuleLoadsAndReloadsLikeAControl` (a reload before the hour and one after continue like the never-saved control), `TheSaveWriterKeepsTheOpaqueKeysOfEachProjectOfOneRule`, `ACommandCannotNameOneOfSeveralProjectsOfARuleAndTheStartListOffersNoRuleInProduction` (renamed and rewritten by S14d); two tests outside the class were adapted (`StrategicResearchProductionFixtureTests`' former duplicate-production rejection now asserts a two-project restore, `GeoscapeNotificationsTests` takes the new constructor argument). Scratch-checked: the refusal put back fails five of them (four here and the fixture test); the notification's place fixed at 0 fails the progress test; the window's place fixed at 0 fails the same-hour test (and the two S14b tests); the writer matching by rule alone fails the writer test. The command test was checked by disabling the several-projects refusal, the `Start` refusal and the choice reason in turn: each fails it.

## S14d: naming a production project in a command (2026-12-07)

Closes S14c audit H1. Reference: the production list window selects a project row and the project settings window edits or cancels that very project (`ManufactureState.cpp:236-240`); a new start offers only rules not already in production (`SavedGame::getAvailableProductions`, `SavedGame.cpp:1918-1930`).
Built:
- **The command.** `ConfigureProductionProject` has `ProjectIndex` (null by default): the project's place in the base's production list. A place outside the list or of another rule is blocked ("Production queue was not found.") and changes nothing; without a place the first project of the rule is meant (the only one unless the save holds several, so the existing callers are unchanged). The S14c refusal "Several projects of this production rule are in the base; a command cannot name one of them." is retired. The `Start` refusal ("Production is already in progress.") stays, as it matches the reference's start list, and checks the whole list for the rule (the same outcome as before, written so that a place cannot hide it).
- **The event.** `CampaignProductionChanged(BaseId, RuleId, ProjectIndex, Assigned, Amount, Removed)`: the place the project was at (before a removal) or was added at (a start).
- **The client.** `CampaignLogisticsClient` keeps a selected project row (`_projectRow`, Left/Right in the production view, marked `>` in the active list); X cancels the selected project by place (it cancelled the first before).
- **Tests.** `ACommandNamesOneOfSeveralProjectsOfARuleByPlaceAndTheStartListOffersNoRuleInProduction` (replaces the S14c refusal test: edit the second by place, cancel the first, a command without a place edits the first of the rule, the start event carries its place after an existing project, cancel of place 1 leaves the first, a place outside the list or of another rule blocked, the start refusal and choice reason as before). Scratch-checked: ignoring the place fails it. The client's row selection has no test (the client has no test harness for the economy view); it resets on a base or view switch. A place is not a project identity: a list that shifted between a query and a command (a project ending, another actor's cancel) is not detected, which a future multiplayer protocol would close with an identity (ADR 0037).

## S15: promotion, UFOs, missions and waves (S15a, S15b, S15c, 2026-12-07)

Reference: `Ufo::think` and `GeoscapeState::time5Seconds` (a UFO in a battle is stepped, `Ufo.cpp:699-727`), `Craft::returnToBase`. Plan: S15's row of the Branch 8 section. S15 is too large for one worker (18 strings over about 14 forecast sites, plus the two interception adoption gates); S15a is the UFO movement forecast and the craft removal followers, S15b the UFO mission link, S15c the hunting forecast's two coordinate refusals, S15d the rest and the S15c leftovers (see "Next").
Built:
- **The mark.** `registry.Restriction(WorldSimulation + 3, "UFO movement")` reads `_pass.UfoMovementUnproven` (the first reason, cleared by `BeginWorld`; `MarkUfoMovement`). `UfoMovementReason` marks and goes on for a flying or landed UFO in a battle (the reference's `think` never reads the flag; the forecast has no proof for it, so a shadow runs the tick) and for a UFO flying to something other than its own waypoint. It marks and skips the UFO for a UFO with no destination and for an arrival `CanAdvanceOrdinaryWaypoint` rejects (a waypoint altitude or wave the reference reads past its table for, a ground timer, a negative speed). The old reason strings are kept as constants and the execution throws `UnsupportedTickException` with them (`MoveUfos`: the arrival, and a missing destination for a flying UFO; a landed one without a destination is unreachable and would skip its checks), so such a tick is refused with the campaign untouched as before, but only when the shadow reaches the UFO. While interceptions keep a mark a refusal, a later UFO's hard refusal or an earlier-ordered preflight can now win over the mark's reason (both refuse; only the reported reason can differ).
- **A visible difference.** The forecast refused an arrival on a UFO the flight pass never reaches (an earlier arrival destroys its UFO and ends the pass; a mission interrupted by the day's research roll destroys the UFO instead of advancing it). The shadow runs the true outcome, so such a tick now completes. `AnEarlierTerminalArrivalEndsThePassBeforeALaterUnsupportedGroundArrival` and `PossibleContinuationStillRequiresSafeWaypointAndInterceptionProofs` (32 seeds: both a refused and a completed tick) pin it.
- **Unplaced follower bases.** `ForecastFollowers` and `RemovedFollowerReason` no longer refuse a follower whose base is unnamed (`Craft::returnToBase` does not read the name), and the string "Craft target removal requires placed follower bases." is gone: base coordinates are validated at restore (`CampaignState.cs:963-966`), so the `IsNormalized` check behind it could not fail. `AFollowerOfAnUnplacedBaseReturnsToItWhenItsLeaderIsConsumed` (both variants, saved and reloaded, the follower's base destination asserted in the hangar and in its transfer) replaces the refusal test.
- **Tests.** `StrategicWorldUfoMovementPromotionTests` (a flying UFO in a battle, and a landed one that counts down and lifts, each compared with the same UFO outside a battle and continued after a save like a never-saved control), the two reworked arrival tests (the research test compares each completed seed with a control whose interruption is certain, and reloads it; the terminal arrival test continues a reloaded campaign like a second run), the registry's preflight list.
- **Not reachable.** A UFO with no destination, and one that is neither hunting nor escorting but flies to a non-waypoint, cannot exist at a preflight: `NormalizeDestinations` gives every other UFO a waypoint of its own at restore, and the base-defense window's parked UFO is not saved. Those two marks have no test.

S15b, the UFO mission link:
- **Decision: a mark and a typed refusal, not a restore refusal.** `Ufo::load` reads the `mission`, `trajectory` and `trajectoryPoint` keys only `if (game.getMonthsPassed() != -1)` (`Ufo.cpp:130-157`), so a save before the first month with such a UFO loads in the reference, with no mission and no trajectory (the C# writer omits them at -1 and the reader gives mission 0 and trajectory `""`), and the reference plays it: `Ufo::think` reads no mission, the shield recharge and the hunter-killer retargeting read the UFO's `_stats`, which for such a UFO have no race bonus (`Ufo.cpp:62` against `:148`). It crashes where it dereferences the null `_mission`: the arrival (`GeoscapeState.cpp:1053`), the lift, the escort search (`:1707`), and `time30Minutes`, which reads every UFO's mission before the status switch, a crashed one included (`:2001-2006`). Refusing at restore would refuse a save the reference loads and plays (the debriefing code keeps the `MonthsPassed != -1` guard for such a UFO, `CampaignWorldDebriefing.cs:152`), and ADR 0045 (S15a) already decides the shape for a crash site: the shadow's execution stops with `UnsupportedTickException`.
- **Built.** `UfoMovementReason` (`WorldSimulation + 3`, the existing `UFO movement` mark, no new restriction): a missionless UFO whose tick reaches a mission read (a landed UFO at 5 seconds or less, a flying one arriving at its waypoint, which also looks up a trajectory it has none of) is refused with "UFO mission link requires world simulation." at once, as before (S15b audit H1/M2: marking it let later forecasts throw `KeyNotFoundException` for the empty trajectory); any other tick marks and skips the UFO and a shadow plays it. `CampaignWorldDetection`'s half-hour check marks any missionless UFO of any status (audit H2); `ProcessUfoHalfHour` reads the mission through `RequireUfoMission` before its status test and throws. `RechargeUfoShield` and `ProjectHunting` use no race bonus (`RuntimeUfoStats.Empty`) for a UFO without a mission, as the reference's stats (audit M1); only an escort that would search (`ufo.Escort` idle) marks in the forecast and returns the reason from the execution. The arrival in `MoveUfos` and `LiftUfo` also read the link through `RequireUfoMission`. `NewLeaderCraftPursuit` is an invariant (`UnsupportedTickException`): both callers have found the source's mission (audit L1). `CampaignWorldBaseAttacks:267, :449` are reached only after the arrival read the mission.
- **A visible difference.** A tick that plays in the reference (a landed missionless UFO counting down, a flying one moving and recharging, a hunter-killer retargeting with its own stats, no half-hour in it) is no longer refused and runs on a shadow. A landed UFO with a timer that is not a positive multiple of 5 (above 5 seconds) is no longer refused either and counts down past the check, as the reference does in a release build (`Ufo.cpp:712` is an assert; audit L3).
- **Left.** `ForecastMission` and `CampaignWorldMissionInterruption:38` ("UFO forecast requires a mission link.", input) still throw `InvalidDataException` where a forecast outside the movement loop reads the mission of a UFO the arrival test did not catch (the escort and newborn forecasts). The race fallback `?.Race ?? ""` (`RaceBonus("")`, not the reference's no bonus) remains at `CampaignWorld.cs:283`, `CampaignWorldInterceptions.cs:311`, `CampaignWorldDetectionScripts.cs:113` and `CampaignWorldPursuit.cs:109`; the first three matter once a hunter-killer attack of a missionless UFO can be forecast (audit L2). A -1 save that carries `mission`, `trajectory` and `trajectoryPoint` keys is read with them, while `Ufo::load` ignores them (audit L4, pre-existing).
- **Tests.** `StrategicWorldUfoMovementPromotionTests`, on the shape a -1 save gives (mission 0, no trajectory, no missions): a landed UFO counting down, a flying one moving and recharging, and a hunter-killer retargeting, each promoted (`PromotedTicks`), equal to a control and continuing like it after a save round trip; `AMissionlessUfoIsRefusedWhereTheReferenceReadsTheLink` (the lift, the arrival); `AMissionlessUfoOfAnyStatusIsRefusedAtTheHalfHourWhereTheReferenceReadsItsMission` (landed, flying, crashed). Scratch-checked: the arrival refusal made a mark fails the refusal test; removing the half-hour mark fails the crashed case; the shield recharge reading the mission fails the flying and the hunter tests. `MissingMissionLinkInPreCampaignStateReportsItsPreflightReason` (a flying UFO refused) is gone: the reference plays that tick. The marks of the landed and flying half-hour cases are not separated from a forecast refusal by a test (the reason is the same); the crashed case is.

S15c, the hunting forecast's coordinate refusals (a small first portion; the rest moved to S15d):
- **Built.** `ForecastHuntingCraftState` (an auto-patrolling craft that refuelling makes ready) and `ForecastExactHuntingCrafts` (an airborne or returning craft) no longer test `owner.IsPlaced`: the reference reads a base's id and coordinates, never its name (`Craft::returnToBase`, the relaunch). A craft position or auto-patrol coordinate that is not normalized returns `RetargetingInputsUnproven` (S14's mark) instead of a string, so "Airborne craft coordinates require a placed base and normalized positions." and "Auto-patrol hunting coordinates require a placed base and normalized positions." are gone. Restore checks only that base and craft coordinates are finite, not normalized, so a craft's own position can be out of range; the auto-patrol coordinates are already refused for every craft by `CraftConditionReason`.
- **Left: the unnamed base is still refused once a craft is airborne.** `CraftMovementReason` (`CampaignWorldCrafts.cs:244`) and `CampaignWorldAlienBaseCleanup.cs:106` still refuse an `STR_OUT` craft of an unnamed base ("An airborne craft belongs to a base that is not placed.", input class, pinned by `AirborneCraftAtUnplacedBaseReportsItsPreflightReason`), where the reference never reads the name. So the airborne site's change only moves the reported reason, and a relaunch from an unnamed base is refused on the next tick. Porting those two (and the test) is the first item of S15d. An unnamed base exists in practice only before the starting base is placed.
- **Left: an unnormalized craft position is refused after the mark.** A docked auto-patrolling craft at a position outside the globe range reaches the mark (the hunter has no craft destination yet), the shadow plays it, but the hunter's new destination at that position fails `CampaignWorld.ValidateReference` ("A UFO destination position is outside the globe coordinate range.", input class) and the tick is blocked with the campaign untouched. The reference flies such a craft (`MovingTarget` setters normalize it). Closing it means normalizing or tolerating the position in the validation (S15d).
- **Destroyed craft arriving by transfer, ported.** "Destroyed craft removal requires world simulation." (`CraftConditionReason`) is dropped. `GeoscapeState::timeAdvance` runs the hour before the 5-second pass in one tick; `Transfer::advance` lands the craft and calls `Craft::checkup`, which gives a damaged (so a destroyed) craft `STR_REPAIRS` (`Craft.cpp:1162-1165`, `CraftLogistics.cs:425`), so it neither refuels nor relaunches, and the same tick's craft pass removes it (`GeoscapeState.cpp:1150`). The hunting forecast reads only the base's crafts, not transfers, so no forecast needed a change. S15c's first draft of this note misread the order and kept the refusal.
- **Tests.** `AnAutoPatrolRelaunchFromAnUnnamedBaseIsForecastLikeANamedOne` (the relaunch tick completes unmarked like the named base's and reloads; the next tick of the unnamed base is refused as above, the named one's runs); scratch-checked by restoring `!owner.IsPlaced`. `ADockedAutoPatrolCraftAtAnUnnormalizedPositionIsMarkedAndTheShadowsHuntRefusesItsPosition` (scratch-checked: the mark replaced by a string changes the reason and fails it). `ADestroyedCraftArrivingByTransferIsLostByTheCraftPassOfItsArrivalTick` replaces the `destroyed` case of `IncomingCraftConditionsAreCheckedBeforeTheirArrivalTick` (scratch-checked: restoring the refusal fails it). The airborne site's mark for a craft returning home from a site or base has no test.

## V1: the private battles, one class each (2026-12-07)

Not a plan slice. The private acceptance battles that S10 and S11 describe above (`PrivateBattleSaveTests`' save loop, `PrivateBattleGenerationTests`' `AssertShapes` and the Rosigma scenarios) now play one per class (`PrivateBattleSavePlayTests`, `PrivateBattleGenerationStagedTests`, `PrivateBattleGenerationRosigmaEarlyTests`, `PrivateBattleOutcomeAcceptanceRosigmaTests`); the layout and its timings are in `docs/performance-baselines.md`, "The private acceptance battles, one class each".

## Next

1. **S15d-S18**: S15c is done (see "S15"). S15d is the rest of S15 (owners in `docs/phase-6-refusal-inventory.md`, the `FAMILIES` table of `tools/generate-refusal-inventory.py`: S15 14 strings after S15c, of which the UFO state, destination, waypoint arrival and mission link strings are now marks with typed refusals that stay): wave spawning (`CampaignWorldDetection:164`, `CampaignWorldMissions:161`, `CampaignWorldGeneratedWaves`), the newborn escort and leader cases (`CampaignWorldNewLeaderPursuit`, `CampaignWorldMissions:583, :618`, `CampaignWorldNewLeaderFlight:101`), mission scripts (`CampaignWorldMissionScripts:17`), the S15c leftovers (an airborne craft of an unnamed base, `CampaignWorldCrafts:244` and `CampaignWorldAlienBaseCleanup:106`, input-class strings; an unnormalized craft position refused by `ValidateReference` after the shadow), and the two interception adoption gates (`CampaignPromotion.cs`: rebind interceptions to the adopting world, give the base-defense window a snapshot form). The UFO movement mark is `WorldSimulation + 3` (it also carries the mission link, S15b); a forecast that skips a UFO after marking leaves `UfoWaypointLandWork` unset for it (and `ArrivalLossFollowerScanRequired` too for a missing destination), which is safe only because the execution refuses that UFO or destroys it; a missionless UFO is skipped only where it neither arrives nor lifts, so no later forecast reads its trajectory. The remaining missionless-UFO gaps are listed under "Left" in "S15" (the `ForecastMission` input refusal, the `RaceBonus("")` fallbacks). Then S16 27, S17 12, S18 1, S18b 1. For each restriction: register its check with `registry.Restriction` (it returns its reason after building what execution reads), make the execution throw `UnsupportedTickException` where it cannot run a case it used to forecast, delete the forecast and its variant tests in the same commit, and test a synthetic tick that reaches the restriction, completes and reloads like a never-saved control (`StrategicPromotionTests` is the pattern: the `Build` helper with a test capability). A promoted tick runs every level on the shadow, so execution that mutates an object shared with the shadow must clone it first; the world's interceptions are the only shared state today and `PromotionGuard` keeps a mark a refusal while one is in use. S14's mark is the pattern for a forecast that cannot bound a state: the forecast stops, the caller reads the state as it stands, and the handlers that assumed the preflight throw `UnsupportedTickException`; a plain `InvalidOperationException` guard in a handler converts the same way. A flag set in a preflight that runs before the world's (the production and removal forecasts) is cleared by `BeginWorld`: keep it outside the world pass.
2. **S18a1, S18a2, S18b**: the user options (S18a1: the catalog, the store and ADR 0046; S18a2: the recommended options at the
   first load and the fixed pass saved, the readers), then airborne craft transfers reading them; the inventory's restriction
   class is left with no Phase 7 owner. FMPE's battles stay refused with `battle.fixed-option-unsupported` (Phase 8's).
3. **S19a–S19d**: the reference battle oracle (the out-of-tree build and headless harness, then legal actions, transitions and
   the debriefing), compared on the eight corpus battle saves. The harness plays each save with its snapshot's options on both
   sides, the forced win is the plan's shared step, and the oracles and manifests stay under `fixtures/private/`, read by the
   extended verified helpers. Fixes beyond about 300 lines go to a named follow-up slice through the known-disagreement list.
   S11's two open items (a battle played to an outcome on Rosigma, an explosion's cost on its largest map) are theirs.
4. **S19e, S19f**: the representative deployments of the exit gate, completed and compared with the oracle in both directions.
5. **S20**: Phase 7 closure (`docs/phase-7-status.md`), with the oracle's agreement as the "scenario snapshots agree" evidence
   and every known-disagreement list empty.
6. **The branch audit** (`git diff main...HEAD`), whose closures update this record and the Phase 7 status record before the
   branch is reported ready.

Open refusals: no battle script refusal is left; the 72 named restrictions are owned by S13-S18b (above; S13's 12 are the two marks and decided typed refusals, S14's one is the retargeting inputs mark, ADR 0045); the others are in the table above.

S14 sites reached (S14 audit M1): each of the 17 sites that return `ForecastLimits.RetargetingInputsUnproven` is reached by a test that completes under `AssertTimePromoted` (control run without the hunter included) except one that cannot be reached. `StrategicWorldRetargetingMarkTests.cs` adds `UnboundedProductionStocksRunOnAShadow` (craft consumption, same-tick ammunition reuse, shared material, shared personnel, the craft identity and the soldier identity of two productions; the first production's random output is a non-battle item, so the forecast cannot bound it, and the hunter has no refuel item, so no earlier site decides), `UnforecastResearchStocksRunOnAShadow` (the daily research transfer identity with a delayed arrival, the research ammunition reuse with a weapon short of ammunition; the research forecast fails on the duplicate research rule) and `FutureArrivalsOfAnUnforecastTickRunOnAShadowWithTheNextTransferIdentity` (the other-production effects site, with the counter where it stands). Each was scratch-checked by making its site return no mark: exactly its case failed. `CampaignWorldHuntingInputs.cs`'s stochastic transition (`TryForecastRearmRange` false) is unreachable: the two endpoints of `CraftServicing.Rearm` differ only in the clips used (`saved`), the ammunition is `Clamp(ammo + used)` in both, and `MissingAmmo` differs only for a weapon that is still rearming, while a saved clip needs `overused > 0`, which leaves the weapon full. A sweep of clip size, stock and ammunition found no state where the endpoints differ. The site stays as a guard against a rearm rule that makes them differ. The random-production sale is per production (S14 audit, second item): `SellRandomProducedItems` drew (before S14b) on the offer of the named production (the reference opens one window per production), tested with two productions of one base that end in the same advance (`EachProductionThatEndedOffersItsOwnRandomOutputs`, scratch-checked by keying the offers per base again). (S14b: the offer is the project's, see the S14 section.)

S9 left for the next readers: the next stage's `Trial` runs the creation scripts on its copy with the trial link (S11 deletes the trial); the pre-battle inventory's armor change has no call site in the port (`InitUnit` is the call to make).
