# ADR 0044: Battle outcome intentional differences

Status: accepted for Phase 7 branch 7 (created by S1, 2026-12-03). Each later slice adds its own section when it decides
a difference; the [plan's branch decisions](../phase-7-plan.md#branch-7--battle-outcome) say which slice owns which.

## Context

The reference ends a battle in `BattlescapeState::finishBattle` and `DebriefingState`. Some of what it does there is a
crash or undefined behaviour in a situation the rules allow, some of it fails only when the battle happens to end that
way, and some depends on the screens' order. The port follows the reference's rules and records here each place it
answers differently, with the reason.

## Link-time checks of the names a battle's end looks up (S1)

The reference looks a name up when the end needs it, and `Mod::getRule` throws `"<kind> <name> not found"` only when
the call asks for an error (`error = true`) and the name is neither empty nor `"\0"`:

- `getVideo(cutscene, true)` for the win, lose and abort cutscene (`BattlescapeState.cpp:3674`, `CutsceneState.cpp:55`);
- `getDeployment(missionType, true)` for the next stage (`BattlescapeGenerator.cpp:538`).

Both would throw after the battle has changed, in the middle of a debriefing. The port checks them **when the runtime
rules link** (`RuntimeRuleLinker`), reports `Video <name> not found` or `Alien Deployment <name> not found` against the
deployment's property, and so refuses the content instead of a battle that cannot end. The message is the reference's.
The private corpus (vanilla UFO, vanilla TFTD and Rosigma, 2026-12-03) names none that fails, so the earlier check
rejects no content the reference would have played.

A STR_NULL name (`"\0"`, what a YAML `"\0"` or a null read by `loadNameNull` gives) is not an unknown name to the reference:
`isEmptyRuleName` skips only the lookup, and every consumer then tests `getNextStage().empty()` or `!cutscene.empty()`, which a
`"\0"` fails. The result is a crash or undefined behaviour: `getVideo("\0", true)` returns null and `videoRule->getWinGame()`
dereferences it (`BattlescapeState.cpp:3667-3675`, `CutsceneState.cpp:55`); a `"\0"` next stage first takes the branches of a
real next stage (the abort's `exit` flag, the alien base kept in `DebriefingState.cpp:1492`, `BattlescapeState.cpp:3607`) and
then `BattlescapeGenerator.cpp:538` gets a null deployment and reads its turn limit. The port gives one deterministic answer:
a `"\0"` cutscene or next stage is refused at link as `Video \0 not found` or `Alien Deployment \0 not found`, like an unknown
name, so the debriefing's `NextStage` and cutscenes are either empty or a rule that exists.

The lookups without an error flag stay optional: the unlocked research (`getResearch`), the bounty item (`getItem`) and the
success and failure events (`getEvent`) are none when the name is unknown, and the debriefing skips them
(`handleResearchUnlockedByMissions` returns on null, `if (bountyItem)`, `chooseSuccessEvent` with an unknown name).
`RuntimeDeploymentDebriefing` keeps the name and an unresolved reference, as Phase 6 does for
`unlockedResearchOnDespawn`; the weights of the events keep their names in order and leave out zero weights.

## The aliens' crash, the abort window and the old save's map script (S2)

- **The crash is an outcome of its own.** `BriefingState::btnOkClick` deletes the battlescape and pushes `AliensCrashState` when
  the tally after the primed items' spawns has no live alien (`BriefingState.cpp:294-301`); its OK pushes the debriefing directly
  (`AliensCrashState.cpp:80-84`), so `finishBattle` never runs. The port records it where the briefing is confirmed
  (`BattleOutcomePending { Crash = true }`: not aborted, no count), with the spawns already made as in the reference, and the
  battle stays in its briefing with the outcome pending: every battle command is refused with `battle.outcome-unsupported` and
  saving too, until `FinishBattle` (S7) consumes it. The crash has no first turn and no start wave, so a trial on a copy of the battle
  decides it first (the casualty check and the spawns leave no live alien) and the wave and first-turn script refusals are not asked
  for it; a battle that goes on is checked as before.
- **The abort window's entrance label for a save with no recorded map script.** `AbortMissionState` falls back to
  `deployment->getRandomMapScript()` when the battle records no last used map script (an old save), which draws from the stream
  when the deployment lists several scripts. A query must not draw, so the port reads the first listed script (or the single
  `script`). Every battle the port generates, and every save it writes, records its script, so only a reference save from before
  the field existed meets this.

## What is not decided here

The plan names more differences that belong to later slices and are recorded when they are built: a landed UFO's `ufoShotDown` and a facility whose module map block is missing (S3), the hostile unit
that recovers nothing (S4), the ending that skips the debriefing and the permanent `battle.outcome-pending` hold (S7),
the pending containment decision and the hold it puts on time and saves (S10a).
