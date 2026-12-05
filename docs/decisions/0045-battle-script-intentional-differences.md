# ADR 0045: Battle script intentional differences

Status: accepted for Phase 7 branch 8 (created by S1, 2026-12-05). Each later slice adds its own section when it decides a
difference; the [plan's branch decisions](../phase-7-plan.md#branch-8--battle-scripts-and-the-corpus) say which slice owns which.

## Context

The reference runs a battle's scripts in one worker (`ScriptWorker::execute`, `Script.h:781-807`) that sets the output
registers, runs the global events of the parser before the owner's script and after it, and reads the registers back. Two things
in it differ from the port's VM, and one source of randomness has two forms. The port follows the reference's rules and records
here each place it answers differently, with the reason.

## A script error ends that program only (S1)

`ScriptWorkerBase::executeBase` ends with a switch on the program's last return code (`Script.cpp:497-515`). An invalid operation
(`RetError`: a zero divisor of `div` or `mod`, `Script.cpp:263-264`, and the like) logs "Invalid script operation" (the first
100 times) and returns. Nothing is rolled back and nothing is reported to the caller: the registers stand as they were when the
operation failed, the next program of the event chain runs (`reset` restores only the read-only registers) and `get` copies the
output registers as they stand.

The port's VM committed outputs and writable arguments only when a program succeeded, which suits a strategic tick that is
refused before it changes anything but is not the reference's rule for a battle. `ScriptExecutionOptions.ContinueOnRuntimeError`
adds the reference's mode and the battle's runner (`BattleScriptRunner.Options`) sets it. A program that meets a runtime error
stops where it is, its registers stand, and the run counts as completed with the failure kept in the outcome's message. So a
script's runtime error never refuses or faults a command after its first change (ADR 0038, D4); the step bound, the call depth and a missing binding
still do, as the next section says. The visibility family, which branch 6 S8 built
to fault the battle on any failed run, moves onto the runner and takes this mode: **a visibility script that divides by zero no
longer faults the battle, and its outputs and the rest of its chain stand**. That is its only behaviour change.

**The step bound stays a defect.** The reference has no bound on a script's length. The port's VM stops a program after
`ScriptLimits.DefaultMaximumExecutionSteps` (1,000,000) steps and a call chain at its depth, and the option does not turn either
into a completed run: the runner throws, which faults the battle (`BattleRuntime` refuses every later command and the host offers
the last save), as branch 6 S8 decided for visibility. A mod whose script needs more steps than that does not run in the port; no
corpus script comes near it. A binding the host lacks (`MissingCapability`) is a defect of the same kind, and the gates refuse
such a script before a command changes anything (`battle.visibility-script-binding-unsupported` and its successors).

## The two random sources (D7, S1; S4 and S6 apply it)

The reference has two sources of script-visible randomness:

- the global stream: `BattleGame.randomChance` and `randomRange` (`SavedBattleGame.cpp:3489-3510`), the `RandomState` of
  `GeoscapeGame.getRandomState` (`SavedGame.cpp:3486-3491`) and `RuleDamageType.getRandomDamage`;
- a sub-sequence: the `RandomState` handed to the hit scripts (`BattleUnit.cpp:1759`) and to the psi and melee tries
  (`TileEngine.cpp:5159`, `:5325`) is a local state seeded by one draw of the global stream (`RNG.h:57-60`), so the draws a script
  makes there do not move the game's stream.

The port draws all of them from the battle's stream in call order, with no extra draw, as ADR 0041 decided for the hit's own rolls
(exact streams are out of scope there). The script-visible `RandomState` of the hit family (S6) and of the tries (S4) is the battle's
stream too. A script that draws from the sub-sequence therefore moves the stream the reference leaves alone, and a corpus run
cannot be compared to a reference run draw for draw after one. Branch 6 S13's psi roll, drawn outside the item hook, has no
sub-sequence either; S4 moves it into the default item script's place with this entry as its record.

## Creation scripts stay refused until S9 (S1)

`SavedBattleGame::initUnit` and `initItem` run the armor's `createUnit`, the item's `createItem` and the mods' global events of
`createUnit`, `createItem` and `applySoldierBonuses` wherever the reference creates a unit or an item (S9 lists every caller). The
port ran them nowhere, with no refusal, so a battle that bound one played on without them. `battle.creation-script-unsupported`
refuses such a battle over the armors and items it can bring into play (`ReachableRules`), at the briefing, the first turn, the end
of a turn, a running battle's commands, the next stage and the debriefing, after the older script gates. S9 retires it.

A soldier bonus owns no script in the port's loader yet: `scripts:` under `soldierBonuses` is refused as the mod loads
(`OXCE-MOD-0027`), so the bonuses' `applySoldierBonuses` is asked through its global events only until S9 adds the owner script
with the load.

## The battle game's values (S1)

The const getters of `BattleGame`, `GeoscapeGame`, `Time`, `Country` and `RuleCountry` answer from the battle and the campaign its
link names. A battle with no link (one built by hand) has no `GeoscapeGame`: `getGeoscapeGame` answers null and `difficultyLevel`
0, where the reference's battle always has a saved game. `GeoscapeGame.getTime` is one object for the whole run, as the
reference's is the game's own. `Time.getDaysPastEpoch` reads the UTC calendar, as the strategic scripts do (`CampaignTimeScriptValues`).
`SavedGame::isResearched(rule, false)` is the finished topic, whatever the debug mode.
