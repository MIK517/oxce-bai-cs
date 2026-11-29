# 0042: Battle turns intentional differences

Status: accepted for Phase 7 branch 6 (2026-11-22); later slices add entries.

## Problem

Turn processing and the AI (the [Phase 7 plan](../phase-7-plan.md#branch-6--battle-turns-and-the-ai)) reach reference paths that are tied to the
battlescape's screens, to the player's side alone, or to timing. The port must be deterministic there and record what it does
([AGENTS.md](../../AGENTS.md)). Evidence is in [battle turns and AI status](../battle-turns-ai-status.md). Each entry names its slice.

## Decision

**Panics of a human-played hostile or neutral side (S11).** The reference handles panics only for X-COM (`handlePanickingPlayer` tests `FACTION_PLAYER`, and
`_playerPanicHandled`, which `getPanicHandled` returns, is X-COM's flag); an alien's or a civilian's panic runs from `think` under the AI. The port lets a
side a player slot controls (a second human on the hostile or neutral side, ADR 0037) run its units' panics as X-COM's run: at its turn's start, before its
first command, and when a loaded battle opens on its turn (before the first command; a battle whose scripts or data the commands refuse keeps them pending).
`getPanicHandled` is one battle-wide flag, false from `init` until `handlePanickingPlayer` returns true, so everything the battle runs meanwhile reads it: the
flight keeps no time-unit reserve, a berserk shot is half as accurate and aims at the tile's centre and draws no reaction, and so does every reaction shot
fired at a fleeing or berserk unit. The port keeps the flag per shot (`BattleAimAction.PanicHandled`): the berserk's shot and each reaction shot made
while the panics run (`BattleState.PanicsRunning`) carry it, and the walk reads it from its `panic` parameter; a side's panics run the same whichever side it is. A
side the AI plays handles them before its think (S16, `RunAiTurn`), as the reference does, with the flag true as the reference's `getPanicHandled` is during the AI's turn (S16 part 2:
`HandlePanickingUnit(unit, aiTurn)` keeps the flight's reserve and makes the berserk shot fully accurate). The hostile side's percentage time-unit reserve (`checkReservedTU`'s hostile branch, by the AI's reserve mode) is ported
in S16, so a flight of a hostile unit a human plays through a door is no longer refused (`battle.hostile-reserve-unsupported` is retired).

**The panic message (S11).** `handlePanickingUnit` pushes an `InfoboxState` ("... has panicked" or "... has gone berserk") when the unit is visible or
`Options::noAlienPanicMessages` is off, which is the default, so the reference shows it for every unit, seen or not; it also plays the panic and berserk
sounds. The port raises `UnitPanicked(unit, berserk, flees)`, which each viewer receives only when its side sees the unit (the unit's own side always does);
a viewer that has not spotted a panicking alien does not learn of it, as it would not learn of any other event about the alien (ADR 0037). The message
text, the camera and the sounds are the client's, and the option is not modelled. The reference picks a sound with `RNG::generate(0, sounds.size() - 1)`
when the unit's or soldier's rule lists more than one, a draw of the game generator before the flight roll. The rules' panic and berserk sound lists are not
read (nothing else uses them), so the port draws nothing there: the flight roll and every later draw of a battle whose rules list several sounds differ from
the reference's stream (as with the animation draws of ADR 0040 and 0041; the stream is not compared).
With `extendedBerserkWithAimed` at 1, a berserk unit with nothing in its hands makes the reference read its weapon's waypoints through a null pointer (undefined);
the port goes on to try the aimed shot, which it cannot pay for.

**The autosave after the panics (S11).** `NextTurnState::close` calls `BattlescapeState::autosave(turn)` at X-COM's turn 1 and every
`Options::autosaveFrequency` turns, and the save is taken the next time the battlescape initializes, before `think` handles the turn's panics, so the reference
saves a battle that holds panicking units (which the load then handles at turn 2 or later). The port raises `CampaignSaveRequested(BattleTurnOne)` at the same
point (carrying the turn), but the host takes the save once the `EndTurn` command returns, and the command has run the panics by then: the saved battle holds them handled
(and the draws they used). A reload of either save plays on the same. `Options::autosaveFrequency` is fixed at its default, 5. Turn 1's request is the
client's (S26), as the first turn is not started by `EndTurn`.

**What a reload does not carry (S28).** A battle that is saved and loaded again plays its next turn as the live battle does (the same events, the same state of every unit, the same state of the generator), except for what the reference's save leaves out and the port leaves out as well. A tile with no part, smoke or item (`Tile::isVoid`) is not saved, so the turn it was last explored and what of it was discovered are lost with it (the brutal AI's `scoreVisibleTiles` sums `turn - lastExplored` over the tiles an alien sees, so on a map with void tiles above the ground a reloaded alien may walk elsewhere, as it does in the reference). The items on a tile are saved in the battle's item list, and a load adds them to the tile in that order with a corpse swapped to the front (`Tile::addItem`), where the live tile holds them in the order they arrived. The AI's tile sight cache, a unit's reachable tiles, the classic AI's scratch and the units' hit flags are not saved either. The acceptance (`BattleAcceptanceTurns.ForgetWhatTheSaveDrops`) makes the live battle forget the void tiles' exploration, the arrival order on the tiles and the two caches at the reload point, and then requires the reload's events, units and generator state to equal the live battle's for the turn. It found the difference in TFTD `battlescape 2.sav`, where the first alien walked south live and west after the load; the two caches alone did not change that walk, forgetting the void tiles' exploration did.

**Saving on a human-played hostile or neutral side's turn (S11).** `SavedBattleGame::save` writes no side and `load` starts every battle on X-COM's turn, and the
reference's pause menu saves only there. A human-played hostile side exists only in the port (ADR 0037), and a save on its turn would reload on X-COM's, so the port
refuses it with `battle.save-off-turn-unsupported` instead of inventing a field the reference's saves lack.

**An AI-played side with nothing to do (S11, retired by S25).** While the AI turn was being ported (S16 to S25), `EndTurn` passed through a side the AI plays when it had no unit that
could act and refused with `battle.ai-turn-unsupported` before any change otherwise (a unit that could be brutal, from S20 on). S25 retired that refusal with the brutal AI's
last part: a side the AI plays always takes its turn, the unit's rules and the options choosing the classic or the brutal think (`isBrutal`, `isNotBrutal`, `brutalAI`,
`brutalCivilians`), and the neutral side's turn in a battle without civilians still ends at once, as the reference's AI ends it.

**Reinforcements (S12).** The reference throws (an exception that ends the program) for a wave whose unit, race, alien item level or item set the mod lacks; the port refuses the command
before any change with `battle.reinforcements-invalid`, as a wave that could deploy now. A group with no item set is refused even when its unit would not be placed (the reference throws
only for a placed unit), and with random members every member the draw may pick must be usable, and every item level's weighted weapon set must exist (the draws are not made when the command is checked). The end of X-COM's turn
(fire, terrain explosions) can destroy the last objective before `NextTurnState` reads it, so an objective wave counts as one that could come when the command is checked (unless the objective is to destroy it, which ends the battle first).
A save in the inventory phase after a turn-0 wave came to its odds is refused (ADR 0039). A wave's units are AI-controlled whatever side a human plays. The reference has no human-played hostile side, so it never meets the case; the port (S25) runs the AI-controlled units of a hostile or neutral side a human plays
(a wave's units, a spawn or a zombie, an alien no slot took) after that side's panics, in the same command that ended the previous side's turn (`RunAiUnitsOfHumanSide`): they think and act as on a side the AI plays, the units a player slot
controls are never selected, waited for or reactivated, the turn does not end (the human's commands end it), and the side's selection afterwards is the earlier one when it is still a live unit a player controls, else the side's first such unit (the side change and the panics can select an AI unit, and the run can kill one). A unit X-COM holds by mind control is X-COM's until it is returned
and is not thought for. A side whose slot units are all out is played by the AI whole, and the command ends its turn when the run takes the last one out (nobody could send its end turn). The reference's nearest case is X-COM under `autoCombat`
(`BattlescapeGame.cpp:230`, `:259-264`): AI-controlled units think after the panics, only while the selected unit is AI-controlled, and the turn ends when none is left to select. The port follows that after the panics and skips the units a slot controls in the brutal wait (`AIModule.cpp:3225`), but differs in two ways: every AI unit acts before the human does, and the turn is not ended when none is left unless no human unit is. `autoCombat` itself is not run (an option no running game turns on). (The interim refusal `battle.human-side-ai-units-unsupported` is retired.) The turn screen's alert for a wave is the unit-less event `ReinforcementsArrived`, and the wave's
custom briefing (a button of the turn screen) is a client matter that is not read.

**A pending battle outcome (S9, S11).** The reference's end checks call `finishBattle` at once, which leaves the battlescape for the debriefing, and never save in that state.
The debriefing is branch 7's, so the port records the outcome (`PendingOutcome`, with a `BattleOutcomePending` event) and refuses every later battle command and saving
with `battle.outcome-unsupported`, which branch 7 retires. Nothing the reference does after `finishBattle` (the new side's panics, the autosave) is done either.

**A psi attack with no attacker or weapon (S13).** `TileEngine::psiAttackCalculate` and `psiAttack` dereference the attacker and its weapon, so a psi amplifier that explodes with no owner (a primed one on the
ground, thrown by nobody) would fault the reference. The port makes it a failed psi attack (no draw, no change, no event). A mind controlled unit is commanded through its attacker's controller (the plan's
rule: ownership follows), which the reference has no notion of; its own controller is kept in `HomeController` (saved in the port block with the controller) and comes back with its faction at its own side's
turn. The result infobox (`psiAttackMessage`) and the animation are presentation: the events `UnitPsiAttacked` and `UnitMindControlled` say what happened.
A successful mind control recovers the victim's time units and energy (`recoverTimeUnits`), which runs the recovery bonuses of its armor and soldier bonuses and the four global recovery events: those written as script code are branch 8's, so
the command gate refuses a mind control (not a psi amp's use line, which never reaches `psiAttack`; a sleeping unit's wake-up recovery is not counted) with `battle.turn-recovery-script-unsupported` before any change when a unit in play would run one, as the turn change does. The victim's psi strength trains under
`allowPsiStrengthImprovement`, which the battle reads from the campaign's option of the same name (saved, and fixed by a mod's `fixedUserOptions`) as the labs do. A battle command exists only on X-COM's turn (`SelectionAvailable`), so no
hostile or neutral attacker reaches `PsiAttackAction` and its knowledge of the target (`AIModule::validTarget` in `primaryAction`) is the AI's psi, S20 and S23.

**The answers of the scanner and the mind probe, and the medikit screen (S14).** The reference's `ScannerState`, `MindProbe`'s `UnitInfoState` and `MedikitState` are screens that read the live battle (the motion points of every unit, the probed
unit's statistics, the target's wounds), so a client of the port would be able to read a hidden unit's motion points or statistics for nothing. The port makes the answer of a paid action an event for the user's side only: `ItemScanned` (the blips of
`ScannerView::draw`, listed after the time units are spent), `MindProbed` (the unit's page) and `MedikitOpened`; the plan's "viewer-scoped query" is met by the event's audience (`BattleEventAudience`, own side), and no free query reads them.
`MedikitUsed` shows to the viewers that see the healer. `MedikitState`'s open screen is the unit's unsaved `MedikitScreen` (the medikit and its target), so the three buttons are one command, `UseMedikit`, that the host can validate: it works on the
remembered target while it is still within a tile of the user (a unit that woke is put beside the user), else on the use line's choice. A consumable medikit with nothing left is removed when the screen opens (the reference removes it as the screen
closes) or at the use that empties it. A mind probe at a tile with no spotted unit of another faction is a refusal (`battle.mind-probe-target-not-allowed`) where the reference does nothing and spends nothing; `ScannerState`'s screen, the sound, the infobox and
the scanned unit's arrow (`setScannedTurn`) are presentation or client state and not ported (the scanner's blips are an event). The remembered target also needs the user's tile, facing and turn to be unchanged since the screen opened (the
reference's screen is modal and closes on any of them). A `healUnit` script is refused as a combat script until branch 8 binds it.
The pass `BattlescapeGame::handleNonTargetAction` runs once a use line's screen has closed (`BA_USE`: `updateGameStateAfterScript` with no position, so the casualties, the revivals that found no tile, and the infected) runs as the scanner is
used and as a normal medikit's screen opens (`NonTargetUse`): the port has no event for the close, every use inside a screen runs its own pass, so nothing a screen changes waits for the close. A screen a skill opened on a medikit outside the hands
(`chooseWeaponForSkill` looks through the inventory) takes its buttons on that medikit and pays the skill's cost: the command runs as the skill's.

**A skill's action (S15).** The reference keeps the chosen skill in the current `BattleAction` while the player aims (`skillRules`), so the shot or hit that follows pays the skill's cost and uses the skill's weapon. The host has no such
slot (a selection is client state, ADR 0037), so `UseSkill` runs `skillUse` and the checks of `handleAction` and answers `SkillUsed` with the action and weapon the skill chose, and the attack that follows is an `Attack` that names the skill
(`Attack.Skill`): the host checks that the soldier offers the skill, that the attack is the skill's action and that the weapon is the one `chooseWeaponForSkill` finds, and the battle holds the skill (`_actionSkill`, never saved) only while that one
command runs, so only the unit's own action pays the skill's cost and no reaction or panic of another unit does (a medikit screen a skill opened keeps the skill for its buttons). The skill's weapon may be in the unit's inventory, so such a command finds a
weapon there, and the weapon's own menu offers (a cost for the shot, the throw, the hit or the psi action, the launcher rules, the psi and mana tests) are skipped for it, as the reference's skill menu applies none. The reference lets an `Attack.Skill`
exist only after the click that armed an instant grenade, so an attack that names the skill arms it itself and puts the fuse back if refused. The actions the reference runs from the player's targeting click, which the battle has no place for, are
refusals (S15) until S27b: the priming and unpriming (the menu returns without targeting and `handleNonTargetAction` primes with the fuse the current action last held, 0 for a new action, and charges the skill's cost; `UseSkill.Fuse` carries
that value, which the client keeps as the prime grenade menu's choice, -1 primes nothing, and the primed weapon gets no check of its own offers; the skill menu itself never opens `PrimeGrenadeState`, only a weapon's own priming line does. The client has no cancellable prime grenade menu, so it never holds -1: its value changes by the +/- keys and, as `ActionMenuState::btnActionMenuItemClick` does, becomes the weapon's default fuse when a weapon with no settable fuse is primed from the action menu; a priming or unpriming skill chosen while an aim is in progress is ported as the reference has it: `UseSkill.Aiming` says an aim was going on, nothing is primed, and the skill becomes an aim of the prime kind whose click only turns the unit) and the turn, walk, kneel, rethink and close quarters target modes (the click's `Attack` of `BattleAimKind.Turn` and its kin turns the unit towards the tile at the
usual turn cost, a turret unit its turret, then `ProjectileFlyBState` finds no ammunition for the action and stops; the skill's cost is only tested after the turn and never paid). A skill that cannot pay is a refusal (the reference sets the message and the next check fails the same way), except a throw of a grenade, which the click arms anyway and whose throw then fails; one whose
script paid is obeyed even when the soldier could not, and where the reference would then show a message (`STR_SKILL_NEEDS_ITEM`, the research message) the event carries it.

**The flight's tile draws (S11).** `handlePanickingUnit` builds the target as `Position(x + RNG::generate(-5, 5), y + RNG::generate(-5, 5), z)`, whose
arguments the C++ standard evaluates in an unspecified order. The port draws the x offset first.

**An item move with no cost, and tile sight above the top level (S16 part 2).** `RuleInventory::getCost` dereferences `end()` of its cost map for a section pair the ground section lists no cost for, which is undefined behaviour in the reference;
the AI's pick-up (`takeItem`'s load and `equipItem`) and its `reloadAmmo` count such a move as 0 time units (the inventory screen's own paths refuse it with `CostUnknown`; the AI cannot refuse). A load then costs the weapon's
load alone, and an `equipItem` with no other cost is not taken, since `haveTU` refuses an action of no time units, so the unit leaves the item. `AIModule::hasTileSight` raises each end of its tile line by a level
when the unit's height reaches over the terrain and then indexes the visibility array with it, past the map's end for a tile on the top level; the port answers no tile sight for a line with an end off the map.

**An AI walk to a tile outside the map (S16).** `handleAI` skips the path calculation when the target has no tile and then reads `getStartDirection()` of the previous path, so a stale path can start the walk (and
a walk to an item dereferences the null tile). The port treats a target outside the map as no path: the unit wants to end its turn. The decision never aims off the map, so the case is a defect of a test's decision.

**The classic AI's moves where the reference crashes or hangs (S18).** The port chooses a deterministic answer where the reference misbehaves. `getPatrolNode` for a unit with no from node draws random nodes until it finds a non-dummy one, which never ends on
a map with only dummy nodes; the port returns no node. `setupPatrol` in a base defense dereferences the unit's from node when no node on its level fits it; the port takes the walk-to-a-target-node branch instead. A link of a node past the node list makes
`getPatrolNode`'s `at()` throw; the port skips the link. A base module tile off the map is a null tile the reference dereferences; the port skips it. `setupAmbush` walks the enemy in thought and asks about a tile the walk left off the map; the port skips the step.
`setupEscape` checks that the tile is reachable before it counts the units that would see it (the reference counts first, with no draw or effect between, so nothing differs).

**The blaster's waypoints where the reference crashes (S19b).** `wayPointAction` reads `getAmmoForAction(BA_LAUNCH)` of a launcher with no ammunition and dereferences null; the port finds no target for it. It reads `waypoints.front()` of a list the path
produced no corner for; the port leaves the target as it was, and the attack is a rethink (the last waypoint is then the unit's own tile, not the target's, so the reference's own test makes it one). A target with no tile (not on the map) is skipped.

**The brutal AI's reach and cover where the reference crashes (S21).** `clearSight` reads the terrain level of both its tiles, and `quickLineOfFire` that of the tile it starts from, as tile pointers that are null off the map; the port answers no
sight and no line of fire. (`quickLineOfFire` does check each tile of its target and answers no line for one off the map; the port does the same.) `getReachableBy` hands a start that is not on the map (a unit last seen on no tile has the invalid
position, which the reference answers with nothing, and any other position off the map is a null tile the pathfinder dereferences) the same nothing. `getMaxTU` divides the unit's strength by its carried weight as floats, so a unit carrying nothing is
not encumbered (an infinite share, and with no strength too a number that is not one), as the reference's. `getCoverValue` divides by a total of enemies that is 0 when none is known and so gives a number that is not one for a wall's cover; that is
the reference's too and kept. The reference adds the left leg's fatal wounds twice in `getMaxTU` and never the right's, and reads the AI's own armor in `getEnergyRecovery` for the unit it is asked about: both kept. `getReachableBy` only ever sets the
flag it is given for running out of time units, where the port also clears it on entry; the reference's callers pass a flag nothing reads before or after, so nothing differs.

**The brutal AI's targets and attacks where the reference crashes or reads what it never set (S22).** `brutalScoreFiringMode` in its no-sight form (`checkLOF` off) asks `clearSight(originPosition, targetPosition)` of a `Position targetPosition;` it never assigns, so of the
tile (0, 0, 0); the port keeps that (a wall between the unit and the corner of the map stops a blind shot, whatever the target's position). A grenade thrown with that form takes the explosion's worth at `getTileCoords(getTileLastSpotted(faction, true))`, which for a target no blind shot
tile is known of is the invalid position and a null tile the reference dereferences; the port scores the throw 0. `brutalSelectSpottedUnitForSniper` keeps its one `costThrow` across all the (target, weapon) iterations and adds the way out of sight to it each time, so the throw's cost
grows with the iterations; kept. `damagePotential` overwrites the shotgun pellets in `numberOfShots` for the aimed, snap, auto and melee modes (they only count for a mode that has none of those settings); kept. The reference's `_tuWhenChecking` is the unit's time units when its module was
made; a unit whose module the port makes at its first think (the memory is made lazily) has the time units it has then, which differs only for a unit that thinks for the first time with fewer time units than it was made with. `getReachableBy`'s flag for running out of time units is the module's
`_ranOutOfTUs` in `brutalThink`; a cached answer assigns the unit's own flag, which can clear it (`AIModule.cpp:6616-6619`), but the module's flag is not read after the waiting step of a think and is reset at its start, so the port ORs each answer into it with no effect anyone can see.

**The brutal AI's first phase, blaster and grenade where the reference crashes or reads what is gone (S23).** `brutalBlaster` returns at the start-point check (`!Options::ignoreDelay`, an option that is on by default, so only a user who turned it off reaches it) with the
attack already a launch and no waypoints, which `brutalThink` copies and the launch then reads the front of an empty list; the port makes the attack a rethink there ("aborted out of pity"). (A launch at a target on the unit's own tile is no such case: the path has no node
with a previous one, but the target is pushed after the loop, so `waypoints.front()` is valid, and the port does the same.) A launcher with no ammunition for the launch (`getAmmoForAction` null) is dereferenced for its explosion radius; the port finds no target. `tryToPickUpGrenade` takes
from the tile's list while it walks it (undefined behavior): the port walks a copy, in the order the items lie. `blindFire` and `isEnemy`'s `ignoreSameOriginalFaction` argument change nothing the port can observe (the reference never calls `blindFire`; a unit that did not change sides has its
original faction already), the first is ported as the plan asks. The reference's `_allPathFindingNodes` points into the pathfinder's nodes, which every later search without an alternate start (the blaster's missile searches) overwrites; the port rebuilds
the unit's list from each such search (`ApplyLaterSearch`: the nodes the search visited take its costs and links, the others keep theirs, the order stays).

**The brutal AI's movement where the reference crashes or depends on an unspecified order (S24).** `brutalThink` scores the nodes with `getItemPickUpScore(getMainHandWeapon(true, false))`, which dereferences a null weapon for a unit with none: the port scores 0. `furthestToGoTowards`
and `closestToGoTowards` dereference `getTile(target)` of a target outside the map when a node is on another level: the port answers the unit's own position (the start for the second) for any target outside the map (the reference only faults when it meets a node on another level first; no caller passes such a target). The
walks back along the nodes' links (`furthestToGoTowards`, `closestToGoTowards`, `isPathToPositionSave`) follow pointers that always resolve in the reference; after a later missile search a node's link can point to a tile the walker's list does not hold, and the port ends the walk back there. The
reference keeps the scored tiles in an `std::unordered_map` and picks the peek that keeps most time units by walking it (the first of equal scores wins, in the order of its buckets): the port walks the tiles in the order the nodes were scored, the cheapest first. `getReachableBy(...)[position]`
adds a missing position to the unit's kept map with 0 (`std::map::operator[]`); the port does the same, so a later `size()` of that map counts it as the reference does. The reference's `_visibleEnemies`, which only the classic think sets, is the unit's `VisibleEnemies` (0 for a brutal one). The
`strafe` option is off, so `wantToRun` is never true, and `battleRealisticAccuracy` is off, so the exposure of a line of fire is never read (the reference's `aiPerformanceOptimization` branches are ported). `getPeakPosition` and `IsEnemyExposedEnough` have no caller in the reference's
`brutalThink` and are not ported; the encircle mode of `furthestToGoTowards` has none either.

**The battlescape client's turn (S26).** The rules ran the whole end turn run in one command (above), so the client replays it afterwards: `NextTurnScreenPushed` marks where the reference
pushes `NextTurnState`, so what a side's turn end did after the side change (the terrain explosions, the deaths) is shown before the next screen, as in the reference, and the conditions,
the reinforcements and the panics after it. A human-played neutral slot (a port-only case, ADR 0037) gets the neutral side's screen only when the battle is complete, as the reference's
neutral side does; no extra notice exists for it. The autosave a run asks for is requested by the client that ended the turn when the run starts, before its screens, where the reference
saves when X-COM's screen closes; the saved state is the same because the rules ran the whole run, so only the order against the screens differs. The panic infobox is the replay's line
(`handlePanickingUnit`: the gendered string with the unit's name, the camera on the unit) without the sounds; a soldier's name is the campaign's and the battle's view has none, so the line names a
soldier `Unit <id>` until Phase 8's unit screens bring the name (an alien is named by its localized type, as `getName` does). The hidden movement background and the tooltips of
`NextTurnState`, the touch buttons' toggle around the turn and the interface rules' palette colour of the turn limit warning are Phase 8's (the themed screens); the wave briefing's "tell me
more" button names `BriefingState`'s owner, Phase 8, in its refusal `battle.reinforcement-briefing-unsupported`. The `skipNextTurnScreen` and `noAlienPanicMessages` options are off
(the plan's "User options at their defaults"). A player with no unit in the battle gets the session's refusal as the geoscape client's status (the reference has one player).
