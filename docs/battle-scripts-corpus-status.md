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
| S0 planning | Done (2026-12-05); audited, findings closed |
| S1 battle script runner | Done (committed) |
| S2 write side: units, items, tiles | Done (committed) |
| S3 write side: the battle game and the soldier | Done (committed) |
| S4 the const combat hooks | Done (committed) |
| S5 stat bonus and recovery scripts | Done (committed) |
| S6 the hit family | Done (committed) |
| S7 `healUnit` and `skillUseUnit` | Done (committed) |
| S8 the new-turn family | Done (committed) |
| S9 the creation scripts | Done (uncommitted; awaiting audit) |
| S10 `returnFromMissionUnit` and the reserved craft equipment | Not started |
| S11 Rosigma: the first acceptance scenario and the timings | Not started |
| S12 shadow promotion, the mechanism | Not started |
| S13 promotion, the strategic scripts | Not started |
| S14 promotion, production and stocks | Not started |
| S15 promotion, UFOs, missions and waves | Not started |
| S16 promotion, mission sites, bases and markers | Not started |
| S17 promotion, alien bases and retaliation | Not started |
| S18 promotion, the remainder and airborne transfers | Not started |
| S19 representative deployments | Not started |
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

The [plan](phase-7-plan.md#branch-8--battle-scripts-and-the-corpus) splits the branch into S1–S20 and a branch audit:
- the scripts: the runner and the battle game's values (S1), the write side (S2, S3), the families (S4–S10);
- the Rosigma scenario and the timings on the largest map (S11);
- shadow promotion: the mechanism and the triage (S12), then the families of named restrictions (S13–S18);
- the representative deployments (S19) and Phase 7 closure (S20).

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
- which corpus campaign can be staged into an alien base assault and T'leth (S19).

Open questions for the maintainer (the plan, the ADRs and the reference do not settle them; the plan's default is given):
- **The exit gate's "scenario snapshots agree".** No reference engine runs battles in the workspace, so nothing captures the
  reference's legal actions or transitions for a battle. The plan pins the port's snapshots per deployment under fixed seeds,
  with each rule's reference citation in its tests (S19). S20 names the missing C++ battle oracle as not covered, as Phase 6
  named the missing C++ reload. Does the closure need a captured reference oracle instead?
- **"Custom" deployments.** The plan reads the term as mod-defined deployments: Rosigma's terror site and a deployment with a
  `customUfo`. Is another meaning intended (a craft's custom deployment, the new battle menu)?
- **"Completed".** Does a deployment that the acceptance driver aborts after ten turns count as completed, and may a final
  mission's win be forced in a stage the driver does not win? The plan's default is yes to both (it reaches the debriefing),
  as branch 7 S11's acceptance already did.
- **The reserved craft equipment (plan change).** S10 moves the debriefing's `setCraftAndMoveEquipment` rule from Phase 8 to this
  branch and amends ADR 0044's entry, because Rosigma `Early.sav` plays with `oxceAlternateCraftEquipmentManagement` on. Is
  that accepted? The other choice is the scenario with the option off, as branch 7 S11 ran the corpus, and ADR 0044 unchanged.
- **Recommended user options.** The reference applies a mod's `recommendedUserOptions` once, on the first load of a mod that
  has them while the user's `oxceRecommendedOptionsWereSet` is false, and then saves the user's options (`Mod.cpp:2443-2458`;
  `maximizeInfoScreens` and `oxceModValidationLevel` excepted). The port reads only a mod's fixed options, so the reference's
  first load is not modelled. The reach is more than airborne transfers: Final Mod Pack Extended also recommends
  `oxceEnableOffCentreShooting`, `battleAutoEnd` and `alienBleeding` (`vars_FMPE.rul:28-56`), which
  `battle.fixed-option-unsupported` refuses when on, and strategic options such as `craftLaunchAlways` and
  `storageLimitsEnforced`. Should the port model the first-load application (with Phase 8's user options, refusing the battle
  options it applies until Phase 8), or keep reading fixed options only, with S18's rule off for FMPE until Phase 8's options
  screen? The plan's default is the second.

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
| `battle.debriefing-unsupported`'s `oxceAlternateCraftEquipmentManagement` reason (owned by Phase 8 until now; ADR 0044's entry) | branch 7 S7 | S10 (plan change: the rule part only; ADR 0044 amended) |
| `PrivateBattleOutcomeAcceptanceTests.WithoutAlternateEquipment` and the long runs' artifacts recording the Phase 8 equipment reason | branch 7 S11 | S11 (the corpus runs with the option on) |
| The minimap and the extended-battlescape link screens (owner left as "Phase 8 or branch 8") | branch 3 | Phase 8 (presentation screens; `oxceLinks` is a user option a mod cannot fix; the minimap's `battle.minimap-unsupported` names Phase 8 already) |
| The named restrictions (137 strings in the inventory's class today, with misfiled ones) | Phase 6 ([plan](phase-7-plan.md#inherited-refusals)) | S12 (triage), S13–S18 |
| The unsupported strategic script bindings (detection, price, country) | Phase 6 | S13 |
| `canTransferCraftsWhileAirborne` | Phase 6 | S18 |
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

## Next

1. **S10**: `returnFromMissionUnit` and the reserved craft equipment, in the plan's order, retiring its refusal with its tests. S4 left the pattern: a family adds its hooks to `BattleScriptHooks` (a partial; `BattleCombatHooks.cs`
   is the model: `ScriptOf`/`ArmorScript` cache a `BattleScript` per owner through `BattleScriptRunner.Find`, `Put` fills an input by the catalog's name, `Run` sets the output and runs), adds the
   family's parsers to `CombatFamilies` so `For` installs the hooks, and retires its refusal (`ReturnFromMissionScriptRefusal` is the one script gate left). A hook that needs the battle takes it as an argument. A parser with a
   default script (`Scope.Default` in `Content.Scripts`) runs it for an owner with none once events are bound. `BattleCombatHookScriptTests` is the pattern for a family's tests (`Melee`/`Psi`
   build the arena, `ArmorScript`/`ItemScript`/`Event` write the rules, `ScriptedDraws` orders the draws); S6 left the hit family's two-script chain (`RunOutputs` carries the outputs from the ammunition's script to the armor's; `HitScripts` finds both). S7 retired `battle.combat-script-unsupported`, S8 `battle.new-turn-script-unsupported` (`BattleNewTurnHooks.cs` is the model for a family with no outputs: `ScriptOf`/`ArmorScript`, `Put`, `script.Run(battle)`). S9 retired `battle.creation-script-unsupported` (`BattleCreationHooks.cs` is the model for a family called from several creation sites: the hook takes the battle, the call sits in `UnitEquipment`, `CreateItemForUnit`/`ForTile` and the corpse sites; a soldier bonus is a script owner of group `soldier`).
2. **S11**: Rosigma's first acceptance scenario, its battles and saves finished, and the timings on the largest map; the battle screen's reads above are placed by its coverage check.
3. **S12–S18**: shadow promotion's mechanism and triage, then the families of named restrictions. S12 may re-cut S13–S18,
   and the plan records it.
4. **S19**: the representative deployments of the exit gate. The maintainer's answers to the open questions above may change S10,
   S18 and S19 before they start.
5. **S20**: Phase 7 closure (`docs/phase-7-status.md`).
6. **The branch audit** (`git diff main...HEAD`), whose closures update this record and the Phase 7 status record before the
   branch is reported ready.

Open refusals: `battle.return-from-mission-script-unsupported` (owner S10); the others are in the table above (`battle.visibility-script-binding-unsupported`, `battle.combat-script-unsupported`, `battle.new-turn-script-unsupported` and `battle.creation-script-unsupported` are retired).

S9 left for the next readers: the next stage's `Trial` runs the creation scripts on its copy with the trial link (S11 deletes the trial); the pre-battle inventory's armor change has no call site in the port (`InitUnit` is the call to make).
