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
such a script before a command changes anything (the visibility family's gate, `battle.visibility-script-binding-unsupported`, was retired in S3; the status doc lists the open ones).

## The two random sources (D7, S1; S4 and S6 apply it)

The reference has two sources of script-visible randomness:

- the global stream: `BattleGame.randomChance` and `randomRange` (`SavedBattleGame.cpp:3489-3510`), the `RandomState` of
  `GeoscapeGame.getRandomState` (`SavedGame.cpp:3486-3491`) and `RuleDamageType.getRandomDamage`;
- a sub-sequence: the `RandomState` handed to the hit scripts (`BattleUnit.cpp:1759`) and to the psi and melee tries
  (`TileEngine.cpp:5159`, `:5325`) is a local state seeded by one draw of the global stream (`RNG.h:57-60`), so the draws a script
  makes there do not move the game's stream.

The port draws all of them from the battle's stream in call order, with no extra draw, as ADR 0041 decided for the hit's own rolls
(exact streams are out of scope there). The script-visible `RandomState` of the tries (S4) is the battle's
stream too. A script that draws from the sub-sequence therefore moves the stream the reference leaves alone, and a corpus run
cannot be compared to a reference run draw for draw after one. Branch 6 S13's psi roll, drawn outside the item hook, has no
sub-sequence either; S4 moves it into the default item script's place with this entry as its record.

## Creation scripts stay refused until S9 (S1)

*S9 ran them and retired the refusal (the section "The creation scripts (S9)" below); the text that follows records the interim.*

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

## The write side of units, items and tiles (S2)

The editable bindings of `BattleUnit`, `BattleItem` and `Tile` keep the reference's clamps (`Clamp(x, min, max)` is `min(max(x, min), max)`, so
`setAmmoQuantity` of an item with no clip size, whose maximum is -1, writes -1). Two choices where the reference leaves a state undefined or
the port holds it differently:

- `makeVisible` sets the player's spotting of the unit (`BattleUnit::_visible`, which the port keeps per faction, D2); `Tile.makeDiscovered`
  discovers the player's flags only, never the other factions' (ADR 0039). A unit's `getVisibleUnitsCount` is the length of its visible list;
  for a null unit the result register keeps the value it held, as the reference's wrapper leaves `ret` alone.
- A `RuleList` tag value is the index of a mod in load order (`master` 0, `current` the last), -1 for a name no mod has. A save writes the
  mod's name, and an empty name for a value no mod has (the reference writes an empty node); it reads an unknown or empty name as -1. The
  names come from the content's tag catalog (`ScriptTagCatalog.RuleListNames`), which the compiled content cache carries (format version 2).
  The reference's value of mod *i* is 1000 times the running sum of the earlier mods' `reservedSpace` (`Mod::addMod`, `setMod`), and a plain
  integer such as 1 names no mod there, so it saves as an empty node. The port keeps the index, which is what its `RuleList.<mod>` constants
  have been since Phase 4: a script that logs or computes with a `RuleList` value sees the index, and an index saves as that mod's name.
  A strategic owner's `RuleList` tags are saved and read the same way.
- The armor's sides are the nine of the reference's `SIDE_MAX` (`Unit.h`): the writers and getters take sides 0 to 8. The reference does not
  initialise the maximum of the four diagonal sides (5 to 8), which the port starts at 0.

## The write side of the battle game, the soldier and the offsets (S3)

- **The message's audience.** `flashMessage` and `flashLongMessage` raise the event `BattleMessageFlashed` (the key and up to four integer arguments,
  which the client translates); the reference calls `BattlescapeState::warningRaw` on the one screen it has, X-COM's, so the event reaches the
  viewers of X-COM's side only (`BattleEventAudience`), never the aliens' or the neutral side's. A battle that has not confirmed its briefing has no screen in the
  reference either (`flashMessageVariadicScriptImpl` returns when `getBattleState()` is null, which holds through generation and the briefing's spawn from
  primed items), so the port raises no event in the briefing phase. A flash is no state of the battle: it does not change the revision. A headless
  battle in the reference flashes nothing; the port's always has the event stream.
- **The offsets' `RuleList` argument.** `RuleMod.getSoundOffsetBattle`, `getSoundOffsetGeo` and the six `getSpriteOffset*` add the second argument to
  an index at or above the set's shared count (`Mod.cpp:6602`, `offset<f>`), and the reference's argument is a `RuleList` value, which there *is* the
  mod's offset (1000 times the running sum of the earlier mods' reserved space, `Mod::addMod`). The port's `RuleList` value is the mod's index (S2), so the
  binding names the mod by that index and adds the mod's `ModOffsets` entry (the same allocation the resource resolver gives the mod's own indices); the
  shared counts are `SharedSoundCounts` and the new `SharedSpriteCounts`, both carried by the compiled content cache (format version 3). A value no mod
  has (a plain integer, an index past the last mod) is added as it stands, as the reference adds any integer. A script that passes a `RuleList`
  constant gets the same runtime index as the reference. A raw integer that a script computed itself and that is also a mod's index (0 to the mod
  count minus one) is read as that mod, where the reference adds it: the two cannot be told apart once `RuleList` is an index. A set with no shared
  count in the content (an installation without its TAB; the reference fails the load there) shares nothing, so every index of it moves.
- **Rule and mod tag writes.** `RuleMod.setTag` and `RuleSkill.setTag` write into the content's one `ScriptTagTable` (`ScriptTagTable.For`), which
  every battle, load and strategic script of that content reads. The reference keeps these values in the `Mod`, which `Game::loadMods` builds once at
  start-up and when the mod list changes, and never saves them: a write survives the next battle and a load until the game restarts. The port does the
  same for as long as the content object lives (a load with the same mods keeps it) and does not put them into a save.
- **Trial copies.** The briefing's spawn check and the other trial copies run scripts on a copy of the battle whose campaign link takes a write to the
  geoscape soldier, the geoscape game or a country without effect (as it takes a death), and which drops a `RuleMod` or `RuleSkill` tag write (the
  content's table is shared with the live battle): a script run there changes the copy's own battle values only. The reference has no trial copy.
- **Soldier tags the content lacks.** A soldier's saved `tags` entry the content does not declare is dropped on load, as `ScriptValuesBase::loadBase`
  does. The other owners' (game, country, craft, UFO) still refuse such a save.
- **Random draws.** Every `randomChance`, `randomRange` and `randomRangeSymmetric` of the battle game and of a `RandomState` draws from the one
  battle stream, in call order, and `randomChance` draws even for a chance of 0 or 100 (`RNG::percent`). The reference's global stream and the
  sub-sequences of a `RandomState` are one here (the second source of the section above).

## The const combat hooks (S4)

The reactions, the target weight, the experience and the melee and psi tries run scripts on `BattleScriptRunner` (the runner's error mode and the
bound step limit of the first section apply). The decisions of the slice:

- **The tries' roll is the default script's.** The reference runs `tryMeleeAttackItem` and `tryPsiAttackItem` on the weapon's rules, and the
  parser's default script draws the roll (`BattleItem.cpp`, `random.randomRange r 0 99` and `0 55`). A weapon with a script of its own, or with
  global events around the default, runs that program instead, and the engine draws nothing before it (branch 6 S13's native roll is the default's
  place only for a weapon with neither). The default is the content's compiled default script, so an event around it sees the same output the
  reference's would. The `random` the script is handed is the battle's stream (the section above): the reference seeds a local state from one draw
  of the global stream on every try, scripted or not, and the port draws nothing extra.
- **The skill and the original action.** `skill` is the skill of the unit's action in the running command (`BattleState.ActionSkillOf`), null for
  an action no skill chose. A reaction's `skill` is the skill of the unit that drew it, its `action_target` the unit on the original action's target
  tile and its `move` the original action's move type.
- **`moveUpDown`'s move type.** The reference walks up and down with the current action's flags, which keep what the last walk command set. The
  battle keeps the move type of each player's last walk command (a command the armor does not allow resets it to normal, a turn command clears a strafe, as
  `secondaryAction` sets the flag again) and `MoveUpDown` plans and walks with it. The reference has one client and one such action; the port keeps one per commanding player (the unit's
  controller), as the host-authoritative design asks. It is not saved: a loaded battle starts normal, as a restarted client's current action would.
- **The action of a player's walk.** The reference's walk state keeps the client's current action: its type is none (only the AI's walk is `BA_WALK`), its target the walk's destination, its
  weapon the last item the player clicked and its skill whatever was left there. The port gives the reaction scripts the type none, the destination as `action_target` and the move type, but a
  null `weapon` and `skill`, so `reactionWeaponAction` does not run for a player's walk: the stale weapon may belong to another unit and the client's last click is no host state.

## The stat bonus and recovery scripts (S5)

The 20 bonus parsers run on `BattleScriptRunner` like the rest. The decisions of the slice:

- **Coefficients keep the native form.** The reference generates a script for every coefficient bonus (`RuleStatBonus.cpp`). The port evaluates a coefficient bonus natively unless a global
  event is bound to its parser, and then runs the same generated text (`RuleStatBonus.NativeSource`) between the events, so an event sees the same `bonus` the reference's would.
- **The scaling is the reference's.** A coefficient is multiplied by 1000 twice in float and truncated (`RuleStatBonus.Scaled`), which the native form and the generated script share; the
  stat functions (`<stat>BonusStats`) compute in float as the reference does. The compiled content cache's format is 4 for it.
- **Which form runs** is decided by the bonus (`IsScript`), not by the presence of a compiled artifact, because the content compiles an artifact for every bonus that has a key. The artifact
  of a coefficient bonus (`ContentSnapshot.GenerateStatBonus`) is the same text by separate code and is not run by the hooks; `BattleStatBonusScriptTests` runs it once to pin its scaling.
- **Float to int.** A bonus's result and the `<stat>BonusStats` functions convert with C#'s `(int)` cast, which saturates; the reference's cast is undefined out of range (x86's gives `int.MinValue`).
  The two paths agree with each other, and a bonus that large is a mod's overflow.
- **The ammunition of a read after the shot.** The reference reads `ammo` as the one taken when the action began, and a thrown psi amplifier has none. The port derives it at the read the
  way `UpdateAmmo` does for the weapon (its own for a grenade, a proximity grenade or a psi amplifier, else the clip the action uses), so a script that reads `ammo` after the last round was spent
  sees null where the reference keeps the clip, and a thrown psi amplifier sees itself. The values the script returns are not affected unless it reads `ammo`.
- **Generation and a loaded battle** install the content's hooks before the map is lit and before the generator's explosions, as the reference's one container runs wherever a bonus is read.

## The hit family (S6)

`hitUnit`, `damageUnit` and `damageSpecialUnit`, each with its ammunition form, run on `BattleScriptRunner` where `BattleUnit::damage` calls them (`BattleHitHooks.cs`). The decisions of the slice:

- **The ammunition's script runs first on the same outputs.** With a damage item the attack runs the item's script of the `*Ammo` parser and then the victim's armor's script of the plain parser, each with the global events of its own parser around it; the armor's script reads what the ammunition's left. An attack with no damage item runs no ammunition script and none of the `*Ammo` events.
- **The side is reset from 5.** A hit script's side is cut to its low byte first (the reference's `UnitSide` is a `Uint8` enum, so 256 is the front, 257 the left and 260 the under side), and a byte of 5 or more is the front (ADR 0041 decided it for the port's five sides; the reference resets from `SIDE_MAX` 9 and indexes its armor array past the end for 5 to 8, which is undefined). A body part of 6 or more is the head, as the reference resets it; a negative body part passes the reference's check and indexes `_fatalWounds` before its start (undefined), and the port's deterministic choice is the head too. The environment's overrides come after the script.
- **`skill` is the skill of the attacker's running action** (`BattleState.ActionSkillOf`, S4), null for an attack no skill chose, such as fire, a fall or a self-destruct, and for every attack of the type none (a chain explosion or fire the skill user's shot set off, `ExplosionBState.cpp:480`), which the reference gives no skill rules. `battle_action` is the attack's action type, `damaging_type` the damage type's resistance type.
- **`transform` and `self_destruct` are inputs.** The catalog has these two of the special parser's names as writable inputs and the other six as outputs. They start as whether the damage item could convert this victim and whether the unit explodes by its ability; a script's write to them is not read back, as the reference reads only the chances.
- **No `RandomState`.** None of the six parsers binds one (the reference's local sub-sequence in `BattleUnit::damage` is the engine's own, drawn from the battle's stream in call order), so D7 changes nothing for them.

## The heal and skill scripts (S7)

`healUnit` (the target's armor) and `skillUseUnit` (the skill's own script) run on `BattleScriptRunner` where `TileEngine::medikitUse` and `skillUse` call them (`BattleHealSkillHooks.cs`). The decisions of the slice:

- **The painkiller's strength is an integer percent**, as the reference passes it (`getPainKillerRecovery() * 100` cut to int, back as `/ 100.0f`), so a script's value and a strength with a fraction of a percent
  come out as the reference's do.
- **A skill's `item` is the weapon the skill chose** (null when it chose none, as for a skill with no weapon), and `have_tu` is whether the unit could pay the cost when the script ran. A script that pays
  (`spend_tu`) with no time units left takes the unit below zero, as `spendCost` does.
- **Every heal runs the script**, the AI's own heal of itself included, since both go through `medikitUse`.

## The new-turn scripts (S8)

`newTurnUnit` (the armor) and `newTurnItem` (the item's rules) run on `BattleScriptRunner` in `newTurnUpdateScripts` (`BattleNewTurnHooks.cs`, called from `BattleState.NewTurnUpdateScripts`). The decisions:

- **A snapshot of the units and the items.** The reference walks its vectors while a script runs, so a script that added or removed one would invalidate the iterator (undefined behaviour). The port visits the units and the items as they stood when the loop began. A unit or item a script took out of the game stays in the snapshot and is skipped at its visit if it is ignored by then, as the reference's check at the visit does.
- **No preview.** The reference's early return for a deployment preview (`_isPreview`) has no counterpart: the port has no preview battle.
- **The scripts have no outputs**, so they act only by writing the battle. A script that takes a unit out is met by the casualty check the end of turn already runs after `newTurnUpdateScripts`; at the first turn the unconscious wake-up and the infection follow the scripts as in the reference.

## The creation scripts (S9)

`createUnit` (the armor), `applySoldierBonuses` (each soldier bonus of a soldier's unit) and `createItem` (the item's rules) run on `BattleScriptRunner` (`BattleCreationHooks.cs`) where `SavedBattleGame::initUnit` and `initItem` run them, which in the port is `UnitEquipment.InitUnit`, `CreateItemForUnit`, `CreateItemForTile`, `AddSpecialWeapon` and the corpse and spawned-item sites. The interim `battle.creation-script-unsupported` of S1 is retired. The decisions:

- **A soldier bonus owns a script.** `soldierBonuses` is a script-owning section of group `soldier` in the loader (the section the reference loads at `RuleSoldierBonus.cpp:67`), so the `OXCE-MOD-0027` refusal of `scripts:` under `soldierBonuses` is gone. The bonuses run in `Soldier::getBonuses`' order (by list order), where the port keeps a unit's bonuses by name. The reference never reaches a tie: `Mod::loadAll` throws "List order for soldier bonus types must be unique!" (`Mod.cpp:2402`), and the port's runtime linker refuses a mod with two soldier bonuses of one `listOrder` the same way (`OXCE-MOD` runtime link issue on the second bonus), so the order is total.
- **Initialization order.** As in the reference, `createUnit` runs after the unit's built-in items (`createItem` of each first), then `applySoldierBonuses` for each bonus. A special built-in item runs `createItem` before the unit keeps it as a special weapon (`createItemForUnitSpecialBuiltin` calls `initItem` before the assignment).
- **A spawned item** (`spawnNewItem`) runs `createItem` with its owner after its previous owner is set (the reference's `createTempItem` and `initItem(newItem, owner)`), where an item made for a tile (`createItemForTile`) runs it with no unit; a corpse runs it with its unit set and no owner.
- **The battle's stream during generation.** The generator hands the campaign's stream to the battle before the units and items are made, so a script's draws come from the one stream the generator's own draws use. The generator's order is kept for the units and for the items made with them, and for the map blocks' items too: each is created, with its script, as its block is laid down and before its fuse timer's draw, between the map generation's draws, as `loadMAP` does (exact stream parity of a script that draws is a non-goal).
- **The campaign link is there from the first unit.** The generator, a loaded battle (for the special weapons the load makes) and a next stage's copy each hold the campaign's link while the scripts run, as `getGeoscapeSave` answers through the static game in the reference: a creation script reads the difficulty and the soldier and writes the campaign. The next stage's trial copy has the trial link and is marked a trial copy (the mod's and skills' tags are left alone and the campaign takes no write), so its adoption is the stage's one run of each write.
- **No preview, no pre-battle armor change.** The reference's `_isPreview` returns have no counterpart, and the pre-battle inventory's `initUnit` (`InventoryState.cpp:496`) has no command to hang on.

## The return-from-mission script (S10)

`returnFromMissionUnit` (the armor of a returning soldier's unit) runs on `BattleScriptRunner` (`BattleReturnHooks.cs`) in `BattleDebriefing.PostMissionProcedures`, with the global events around it. The decisions:

- **The soldier holds the grown statistics and rank when the script runs.** The reference changes them in place before the script; the port writes them to the campaign's soldier first (only when the battle has hooks) and the script reads and writes him through the campaign link, as the other geoscape-soldier bindings do. The statistics read back afterwards are the final ones, and the growth of the report is counted from them.
- **Inputs and outputs.** `statChange` is the growth so far and `statPrevious` the statistics before the experience (`StatAdjustment`'s twelve getters, bound in `BattleScriptBindings`); `health_loss` and `mana_loss` are the battle's losses, which the script cannot change. The outputs are `recovery_time`, `final_mana_loss` and `final_health_loss`; the wound recovery, the mana and the health missing are set from them after the script, so a direct write to them inside the script does not last, as in the reference.
- **No refusal.** The check that refused a battle binding the script at the briefing, the end of turn, the abort and the debriefing is gone.

## The strategic scripts (S13)

The detection, price and country-activity scripts run on the strategic tick with `ContinueOnRuntimeError`, as the battle's do: a zero divisor or modulus or a wave period ends the program with its registers standing (`Script.cpp:497-515`) and the tick goes on. A null `RuleMod` receiver reads 0, as the reference's const wrappers do. Four cases the reference crashes on or leaves undefined get one deterministic behaviour, a refusal of the tick (`UnsupportedTickException`, a promoted tick keeps the campaign untouched; a purchase, sale or containment command is refused before its first change; the country script fails the month): a null move destination, a missing move cost (`RuleInventory.cpp:246-251`), a missing inventory role (`Mod.h:795`), and random damage with a state. The step bound and the event-chain bound are refusals too, as in the battle. **Float to int** differs from the battle bonuses: a float that does not fit an int reads as `int.MinValue` (x86's conversion, `DetectionInt`), not saturated, because these queries convert the reference's own float expressions (`Ufo::getDamagePercentage`, a damage query) and a script compares them with other reads of the same cast; the statistic sums wrap as int addition does.

## The production and stock forecasts (S14)

The UFO retargeting forecast predicts the crafts' states at the retarget caller (servicing, deliveries, production, refuelling) so that the preflight can check what the tick will do. Where it could not bound a stock (a random production output, a stock a later project reads, a scripted sale's proceeds, a research reward that changes fuel or ammunition, two outcomes of a bullet-saving rearm), it refused the tick. The refusal is now one mark, `UFO retargeting inputs` (`ForecastLimits.RetargetingInputsUnproven`, order `WorldSimulation + 2`): the forecast stops, the tick marks, and the callers read the crafts as they stand; the shadow run reads the real states. What the shadow cannot run stops with `UnsupportedTickException`: the "changed after world preflight" checks of the world's handlers, the retargeting step, and a production transfer that cannot be numbered ("Production arrivals exhaust the transfer identity range."). A mark found only after a stage point is a refusal, as before the mark existed.

The summary window's sale of a production's random outputs (`ProductionCompleteState::lstSummaryClick`, `ProductionCompleteState.cpp:215-240`) is the command `SellRandomProducedItems`: it names the project that ended, by rule and by its place in the base's production list as the advance found it (each project opens its own window, so projects of a base do not draw on each other's offers, those of one rule included: `Base::load` accepts several projects of one rule, the manufacture is stepped and ended per project, and the port loads, saves, plays and offers them so, `CampaignProductionProgress` carrying the same place; S14c replaced S14b's load refusal of such a base) and sells up to the quantity asked, within that production's offer, of the item the stores still hold, at the adjusted sell cost (a sell script included, run with the reference's error rule), as one accounting entry; an unknown item sells nothing; a script the port cannot run refuses the command before its first change.

## The UFO movement mark (S15a)

The UFO movement forecast refused a tick for cases it could not decide: a UFO in a battle, a UFO with no destination or flying to something other than its own waypoint, and a waypoint arrival it could not prove. These are now one mark, `UFO movement` (`WorldSimulation + 3`); the shadow runs the reference's flight pass. Where the reference crashes or reads past a table, the shadow's execution stops the tick with `UnsupportedTickException` and the campaign is untouched: a flying UFO with no destination (`Ufo::think`'s `MovingTarget::move` on a null destination, `Ufo.cpp:699-705`) and an arrival whose trajectory altitude, speed or wave `AlienMission::ufoReachedWaypoint` reads past the end of its table. **A visible difference:** a tick the forecast refused only because it could not see that the flight pass ends first (an earlier arrival destroys its UFO and `time5Seconds` returns, `GeoscapeState.cpp:1072-1074`) or that the day's research interrupts the mission and destroys the UFO now completes, as the reference's does. A follower of a consumed leader returns to an unnamed base as to any other (`Craft::returnToBase` does not read the name).

## The UFO mission link (S15b)

A UFO whose mission is missing loads only before the first month: `Ufo::load` reads the `mission`, `trajectory` and `trajectoryPoint` keys only when `getMonthsPassed() != -1` (`Ufo.cpp:130-157`), and a restore refusal would refuse a save the reference loads and plays (`Ufo::think` reads no mission; the shield recharge and the hunter-killer retargeting read the UFO's own stats, which carry no race bonus for it). The reference crashes where it dereferences `_mission`: the arrival, the lift, the escort search, and `time30Minutes` for a UFO of any status. A tick that reaches the lift or the arrival is refused with "UFO mission link requires world simulation." (the arrival would look up a trajectory the UFO has none of); the half-hour and the escort search mark the tick (the `UFO movement` mark) and the shadow's execution reads the link through `RequireUfoMission`, which stops it with `UnsupportedTickException`; every other tick is marked and played. **A visible difference:** a tick the reference plays (a landed UFO counting down, a flying one moving and recharging with no race bonus) is no longer refused.

## The rest of S15: waves, escorts, scripts and the unnamed base (S15f)

S15 ends with every string it owns ported, a mark with a test, or a refusal decided here, including the two escort forecast limits (S15g, below). The inventory keeps counting a decided refusal under its slice (as S13's), so "S15 12" stays in `docs/phase-6-refusal-inventory.md`.

**Ported or marked.** The two loaded-idle-escort reasons ("...same-tick newborn craft pursuit forecasts.", "...same-tick newborn waypoint forecasts.") are marks (`UFO waves`, S15e), and "UFO state requires world simulation." is the UFO movement mark of a UFO in a battle (S15a); each has a test that completes and reloads. A UFO with no mission has no race bonus in any read that can reach it, not only in the shield and the hunter-killer retargeting: its radar range (the world query), the dogfight's stats and the forecast's landed-UFO speed use the rule's stats alone (`UfoRaceBonus`), where `RuleUfo::getRaceBonus("")` would have added the unnamed bonus (`Ufo.cpp:62`, `:148`). The detection script's read and the landed-UFO speed read cannot be reached for such a UFO (the half-hour handler throws through `RequireUfoMission`, and the empty trajectory is looked up first). A mission script whose region or mission weights total zero is played: `WeightedOptions::choose` of an empty total returns "" without a draw, and `processCommand` returns false at the empty region and at the empty mission (`GeoscapeState.cpp:4752-4790`) before a race or a mission is made, so the script fails, its label is false and the month goes on (the forecast refused it as the boundary). This holds in the base-targeting branch too: with every mission weight zero the reference prunes the base regions, draws one, and fails at the empty mission (`:4667-4689`, `:4772-4776`); it does not pick the type uniformly. A script every branch of which fails this way asks for no race and counts no run or mission id (`:4787-4816`), so an unresolvable race list or an exhausted run counter does not refuse the month.

**Decided refusals** (the tick is refused with the campaign untouched, or the shadow's execution stops it with `UnsupportedTickException`):
- *"UFO destination requires world simulation."* is an invariant of the shadow's execution: a restore gives every UFO a destination of its own (S15a), so it is not reachable. *"UFO mission link requires world simulation."* and *"UFO waypoint arrival requires mission simulation."* are the crash sites of S15a and S15b (the arrival, the lift and the half-hour read a mission the UFO does not have, `GeoscapeState.cpp:1053`; the arrival reads past a trajectory's table). The input refusal "UFO forecast requires a mission link." refuses the same crash: its callers are an arrival or a lift at a waypoint, which the movement preflight refuses first, except an escort's leader position through `ForecastUfoStep`, where the input reason is reported first; the tick is refused either way.
- *"Alien mission wave spawning requires world simulation."* is what `CanRunOrdinaryUfoWave` returns for a wave the port's ordinary spawn cannot run after the site, supply and retaliation branches took theirs. Each case:
  - *A trajectory with fewer than two waypoints:* the ordinary branch throws "Missing second waypoint!" (`AlienMission.cpp:680-688`) and the supply branch reads the table out of bounds (`:611`): a crash.
  - *An altitude outside the table:* `UfoTrajectory::getAltitude` indexes `ALTITUDE_STRING` out of bounds (`UfoTrajectory.cpp:52-54`): undefined.
  - *A newborn speed outside the integer range:* the reference computes `baseSpeed * speed / 100` in `int` (`UfoTrajectory.h:81`), which overflows (undefined) before the division. The port computes in `long` and refuses only a quotient outside `int`. *A negative newborn speed* (a negative percentage or race bonus) is within `int` and the reference plays it; the port refuses it as a content defect, not ported.
  - *A ground start with a supply objective, or a ground timer of 0:* the UFO is born landed with no seconds, which `Ufo::think` asserts against (`Ufo.cpp:711-714`); a release build wraps the unsigned timer to about 2^64 seconds, which the port's integer seconds cannot hold. A ground timer above the integer range is refused for the same reason.
  - *A ground start with no damage capacity:* `setAltitude("STR_GROUND")` crashes a UFO whose damage reaches its capacity (`Ufo.cpp:572-583`), so it is born crashed and the reference plays it. The port refuses it as a content defect, not ported.
  - *A negative shield capacity:* the reference starts the shield at -1 and clamps it by the recharge; the port refuses it as a content defect (a shield the saved state cannot hold), not ported.
  - *A wave counter or the next wave's spawn timer the saved state cannot hold,* and a mission with the maximum live UFO count.
  - *An instant retaliation with no target whose wave is a marker deployment:* the reference interrupts the mission and spawns the direct site (`AlienMission.cpp:565-570`, `:189-216`). That is a played case and a direct site: it belongs to S16's direct-site restrictions, which own the marker deployments.

  *"Immediate generated mission waves require creation-tick lifecycle forecasts."* is the same refusal for the wave of a mission created in the same tick.
- *"Immediate generated mission source identity is ambiguous."*: a mission names its alien base by marker and id, and so does the reference's save (`AlienMission::load` looks the base up by both), but within the creation tick the reference holds a pointer. Two bases that share an id and a marker (restore only forbids a shared deployment and id) are told apart there and not in a save, so the port refuses the tick that would create a mission from one of them rather than create one it cannot reload.
- *"Mission script requires site or another unavailable world transition."* is what remains of the boundary after the zero-weight cases: a mission, region or race the content does not define (the reference throws, `GeoscapeState.cpp:4758-4809`), a mission without waves for a site (`getWave(0)`), a race list that totals zero in a script that can reach the race (the reference throws "has no available races") and an operation or delay the port cannot run.

**The two escort forecast limits (S15g).** *"New UFO escorts require craft retarget forecasts."* is a mark now (`UFO waves`, `LeaveToShadow`): it refused ticks the reference plays, and the forecast's limits (a newborn escort's hunting that cannot be proven, origins that cannot be enumerated) cannot throw in the execution, so a shadow plays them. It is reached by `NewEscortWithMoreSpawnAreasThanTheForecastEnumeratesRunsOnAShadow` (a hunt candidate craft and a spawn zone of 257 areas, one more than the forecast enumerates, so the hunting proof is not made): the tick is promoted, equals the same tick with 256 areas (which the forecast proves), and reloads; scratch-checked by removing the reason from `LeaveToShadow`, which refuses the tick. A marked escort wave the execution cannot run (`CanRunOrdinaryUfoWave`) keeps the wave spawn refusal above, and the origins' marks are tested by `NewEscortAfterAnEarlierWaveWithMoreSpawnAreasThanTheForecastEnumeratesRunsOnAShadow`. *"Regional newborn leader followers require flying escort forecasts."* stays a decided refusal: it refuses only a follower the reference does not hold. In the reference a follower is attached only by `Ufo::setEscortedUfo` (`AlienMission::spawnUfo`, `GeoscapeState::ufoHuntingAndEscorting`), and only to a UFO that is not a hunter-killer; no UFO becomes a hunter-killer afterwards (`setHunterKiller` is only called with false), so no follower chain the reference produces reaches the hunter-killer source of this forecast. A follower attached to a UFO is a flying escort or a landed one (an escort born on the ground, which is stationary: a countdown of five or more that is a multiple of five, or a lift in the tick that makes it a flying escort); the forecast proves both. What reaches the reason is a loaded save the reference does not make: a landed follower that is not stationary (`Ufo::think` asserts on it, and `setAltitude` ties landed to the ground), or a flying escort with no original waypoint (`backupOriginalDestination` sets it when it is attached). The two tests that reach it use the malformed landed follower.

**The unnamed base.** `IsPlaced` is `Name.Length != 0` and stays so: the starting base of a new campaign exists with no name until the player places it (the placement command names it), and the saved game has no placed flag, so a base with an empty name reads as not yet placed. The reference does create its starting base with an empty name before `BaseNameState` names it (`Mod.cpp:3922-3934`, `BaseNameState.cpp:139-141`), but no geoscape tick or save falls in that state, while a base with an empty name that a save holds is listed by `InterceptState` and `Globe`. A base with an empty name is therefore the one limit: it cannot launch a craft, is not in the world overview and is not a pursuit target in the port, while every other read of a base (S15c to S15e) takes it as a named base. No campaign the port creates has one; a loaded save may. The separation S15e planned for S15f is not made, for this reason.

## Markers and latitude domains (S16a)

Reference: `AlienMission::spawnMissionSite`, `AlienMission::spawnAlienBase`, `GeoscapeState::time10Minutes` (base creation), `SavedGame::getId`, `Target::setLatitude`. S16a owns twelve of S16's strings (four ported, four decided, four handed to S16b); the rest of S16 is S16b onward.

**Ported: a latitude past a pole.** A birth area (a mission site's zone area, an objective base's, an operation base's, the UFO site conversion's) whose latitudes run past the poles is no longer a refusal ("... coordinates require an unsupported latitude domain.", four strings). `RNG::generate` draws inside the raw rectangle and `Target::setLatitude` folds a latitude beyond a pole to the other side of the meridian, which the execution already does (`WorldPosition.Create`). The forecast's bound of such a birth is the whole globe (`SpawnAreaBound`: a centre and the radius pi), which every consumer of a `SpawnArea` already reads as "anywhere" (a radius other than zero never tests a region or country), so the forecast stays sound and needs no mark. `New base hunting requires normalized source-region bounds.` (`WorldGenerationRegions`) is not changed: it is a refusal of the newborn base's hunting proof, which is S16b's base hunting group.

**Decided refusals** (the preflight refuses the tick or command with the campaign untouched, as S15f's source identity). A decided refusal is a case the reference itself mishandles; what the reference does well and the port does not yet forecast is S16b's, below.
- *A marker that is another kind of target's type name* (`STR_UFO`, `STR_BASE`, `STR_WAY_POINT`, `STR_ALIEN_TERROR`; "Base objective uses an unsupported marker namespace.", "Mission operation base uses an unsupported marker namespace.", "Mission site marker is another kind of target's type name." for the direct site and the UFO site conversion): `Target::saveId` writes `type = getType()` and the id, a site's or alien base's type is its deployment's marker (`MissionSite::getType`), and `Craft::load` reads a saved destination by that type first: `STR_BASE` returns the craft to its base, `STR_UFO` looks the id up among the UFOs, `STR_WAY_POINT` among the waypoints, and `STR_ALIEN_TERROR` is renamed to `STR_TERROR_SITE` (`Savegame/Craft.cpp:199-253`; the destination of a craft type is the separate `finishLoading` re-resolution). The reference creates such a site or base, but a craft targeting it reloads with another target or none: its own reload defect, and the port's `OxceWorldSave.ReadTargetReference` classifies a target by the same names, so the refusal stops the tick before a creation that cannot be saved faithfully. It applies to sites exactly as to bases.
- *A decrease of the counter of the UFO identities* ("Direct mission site counters would reuse the identity of a living UFO."): a site that expires in its creation tick writes `decreaseCounterDespawn`, `decreaseCounterFailure` and `decreaseCounterAll`, and a decrease of `STR_UFO_UNIQUE` (a UFO's `uniqueId`) or `STR_UFO` (its marker `_id`, which `Craft::load` matches a destination by) gives the next UFO the identity of a living one; the reference does not detect it (two UFOs of one `uniqueId`) and the port cannot reload it as two UFOs. A decrease of `STR_LANDING_SITE` or `STR_CRASH_SITE` repeats only a marker label and is S16b's, as are the increases (they only skip ids).
- *"Mission operation base identity is ambiguous."*: two alien bases of one marker and one id (restore forbids only a shared deployment and id; the reference reaches two only through a decrease of a marker counter) are bound by `AlienMission::load` to the first match, silently, whichever the mission chose. A script that may choose such a base fails its checks as the script boundary (`ValidMission`); a retaliation start reports this reason. The port refuses where the reference binds the first base of the list, which the save could not tell apart.
- *"Crashed UFO cannot expire while a mission site references it."*: the site's `_ufo` pointer is not cleared when the UFO is deleted (`GeoscapeState.cpp:1457` removes a destroyed UFO; `MissionSite::_ufo` stays), and the site's despawn reads it (`GeoscapeState.cpp:1872-1877`): a use after free. A site links a UFO only while it is `IgnoreMe` (`AlienMission::spawnMissionSite`, `Ufo` ignoring), so only a save can hold a crashed UFO with a site link.

**Left to S16b (named refusals, not decided).** The reference handles these well; the forecast does not model them, so they stay refusals with an owner: a base or site whose marker is `STR_UFO_UNIQUE`, `STR_LANDING_SITE` or `STR_CRASH_SITE` (it draws from the counter of the UFOs or of the landing and crash sites, leaving gaps there, and the forecast reserves those ids apart: "Base objective marker shares an ID counter the forecast does not model.", "Mission operation base marker shares an ID counter the forecast does not model.", "Mission site and UFO creation share an unsupported ID namespace.", "UFO mission site marker namespace is unsupported."); the base marker `ALIEN_MISSIONS` (the mission id counter); counter increases and the `STR_LANDING_SITE` and `STR_CRASH_SITE` decreases of a site's deployment in those namespaces ("Direct mission site counters share an unsupported UFO ID namespace."); and the empty marker ("Direct mission site marker names require a nonempty ID namespace." and the same sentences above: `SavedGame::getId("")` is a valid key in the reference, but `CampaignState.NextId` and the restore of `ids` refuse an empty name). S16b ported all but the empty marker ("Shared identity counters (S16b)", below).

## Shared identity counters (S16b)

Reference: `SavedGame::getId`, `AlienMission::spawnMissionSite`, `AlienMission::spawnAlienBase`, `Craft::load`. The reference draws every identity from one counter per name, so a base or site whose marker is `STR_UFO_UNIQUE`, `STR_LANDING_SITE` or `STR_CRASH_SITE` takes ids from the counter of the UFOs, their landings and their crashes, and a base or site marked `ALIEN_MISSIONS` from the missions' (`AlienMission::spawnMissionSite` sets the site's id from `getId(deployment->getMarkerName())`, `AlienMission.cpp:1478`; `SavedGame::getId` has no check, `SavedGame.cpp:1168-1180`). The port keeps the reference's behaviour and the forecast stays unable to follow it: it reserves a marker's identities apart from the UFOs' and the missions'. What the reference defines is not refused: a UFO's `uniqueId`, `landId` and `crashId` are not target identities of a site's or base's marker (a UFO's target type is always `STR_UFO`, `Ufo.cpp:324-327`; a landing or crash number only names the UFO, `Ufo.cpp:365-371`; a site's type is its marker, `MissionSite.cpp:90-93`), so a site, a base and a UFO may hold the same number, and two UFOs may hold one landing or crash number. The outcomes the port cannot save, and the reference resolves by first match, are decided refusals:

- *Two UFOs of one `uniqueId` or one marker id, two missions of one id, two sites or two bases of one marker and id, a site or base and a craft of that type name and id.* The reference matches them by first match (`Craft::finishLoading`, `Craft.cpp:281-302`, for a craft and a site or base; the escort and site links by `uniqueId`, `Ufo.cpp:217-225`, `SavedGame.cpp:628-636`; `AlienMission::load`, `AlienMission.cpp:84`), the restore rejects the duplicate UFO unique ids, mission ids and (deployment, id) pairs, so an allocation that would create one refuses the tick with `UnsupportedTickException`: `CampaignWorld.AllocateUfoId` (the UFO's unique and marker ids against the saved UFOs), `AllocateMarkerId` (a site's or base's marker against the saved sites, bases and crafts) and `AllocateMissionId` (against the saved missions; a marker `ALIEN_MISSIONS` draws through it). The check is the narrow one, so the forecasts of the in-place callers prove it (`CanAllocateUfoIds`, `CanAllocateUfoMarkerIds`, the interception forecast's mission id check, the mission windows); it can only throw on a promoted shadow, where it is the refusal, and the births in the shared markers are marked, so they always run there.
- *The forecast marks instead of refusing.* A base or site in those namespaces, the site marker `ALIEN_MISSIONS` included (objective bases, direct sites, UFO site conversion, a site's counter increases and its `STR_LANDING_SITE` and `STR_CRASH_SITE` decreases) and a UFO site conversion in a tick with direct sites and a decreased counter mark the tick as the "mission marker identities" restriction (`_pass.SharedMarkerIdentity`, cleared by `BeginWorld`); a shadow plays it and the allocation checks decide. Every other refusal is still checked.
- *The operation base is a sound forecast, not marked.* It is created by a command (`ScheduleMonthlyWorldMissions`), which a mark cannot promote, and nothing else allocates in a command; the UFOs' numbers are no collision, so only its own collision window applies and, for `ALIEN_MISSIONS`, one window holds the missions' ids and the bases' in either order (`MissionScriptReason`, a union that refuses a saved mission or base anywhere in it).
- *Left refusals.* The decreased counters of landing base creation, late hunting and the UFO site conversion's craft production stayed named refusals for S16c (ported with the empty marker, below): their ids cross the craft production and the late hunting birth, whose cases no test of S16b reaches.
- *The empty marker (S16c).* `SavedGame::getId("")` is a valid key in the reference (`SavedGame.cpp:1168`), so a deployment whose `markerName` is empty draws its site's or base's id from the counter of the empty name. The port's `CampaignState` now takes the empty name in `NextId`, `PeekNextId` and the validation of the saved identity counters (it refuses only a null name), the four forecast refusals for it (the objective base, the operation base, the direct site and the converted site) are gone, and the allocations take the ordinary path: the empty key is saved and restored like another (the research counters still skip empty names, as the reference's custom counters do, so nothing else writes it). A wave whose deployment has an empty marker name is a direct site only through the mission's site objective and the wave's objective flag (`AlienMission.cpp:196`), as before.
- *The decreased marker counters (S16c).* A deployment's decreases (`decreaseCounterDespawn`, `decreaseCounterFailure`, `decreaseCounterAll`) lower the counter its marker draws from (`SavedGame::decreaseCustomCounter` and `getId` share `_ids`), so a base or site born later in the tick can draw the number of a target born earlier. The five forecast refusals for it (landing base creation after same-tick births or craft production, late hunting after a newborn birth or craft production, the UFO site conversion after craft production) are now marks (`MarkSharedMarkerIdentity`, under the same conditions): a shadow plays the tick and a draw that repeats a target of the marker is refused where it is born, by the forecast window (it runs again on the shadow with the earlier births as saved targets) or `AllocateMarkerId` (the saved and newborn sites and bases of the marker name; it has no craft clause, since production precedes every world birth and the window covers every craft that can hold the number). The forecast's saved-target window is unchanged, so a decrease that reaches a saved target is refused first. Decided: a craft and a site or base of one type name and id are a reload defect of the reference, not a difference of the port. `Craft::load` reads a destination among sites and bases, but `Craft::finishLoading` (`Craft.cpp:281-302`, called from `Base::finishLoading`) resolves the same destination again among all crafts and overrides it, so a craft heading for such a site escorts the other craft after a reload; `Ufo::finishLoading` (`Ufo.cpp:172-205`) reads a hunted craft among crafts only. The port's restore classifies a destination the same way (`OxceWorldSave.Classify` checks the crafts first), so a reloaded save does what the reference's does. The world's births refuse to create the pair (`AllocateMarkerId`, the project's guard against the redirect, as S16a's target-kind markers), because the birth that makes it can name the tick it refuses. A craft born after a site of its marker name and id (production earlier in a later tick after a decrease, an event craft, a transfer) is accepted: the craft allocations are commands, production and events with no refusal channel, `NextCraftId` skips existing crafts only (it takes the larger of the counter and the highest craft id plus one, so after a decrease below a craft's id it differs from `SavedGame::getId`, which returns the decreased value; a floor decided before S16c), and the reload reproduces the reference's redirect (`ACraftHeadingForASiteOfTheNameAndIdOfAnotherCraftReloadsHeadingForThatCraft`). Within one tick the order is fixed (`CampaignTimeDispatcher` runs the levels from the highest down, `CampaignTimeOrder`: hourly production before the 30-minute and 10-minute world births and the 5-second UFOs, as `GeoscapeState.cpp:901-917`), so a production craft can collide only with a later site or base, which the births refuse.
