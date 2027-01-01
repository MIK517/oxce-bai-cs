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
  battle stays in its briefing with the outcome pending: every battle command is refused with `battle.outcome-pending` and
  saving too, until `FinishBattle` (S7) consumes it. The crash has no first turn and no start wave, so a trial on a copy of the battle
  decides it first (the casualty check and the spawns leave no live alien) and the wave and first-turn script refusals are not asked
  for it; a battle that goes on is checked as before. The debriefing the crash ends in is asked at the briefing, before the outcome is recorded (`BattleDebriefing.Refusal`: a defended base's hunters, the research and event forecasts), because every input of those checks is fixed by then and a recorded crash that `FinishBattle` refuses would leave a battle that takes no command and cannot be saved (the re-audit's RX-L8).
- **The abort window's entrance label for a save with no recorded map script.** `AbortMissionState` falls back to
  `deployment->getRandomMapScript()` when the battle records no last used map script (an old save), which draws from the stream
  when the deployment lists several scripts. A query must not draw, so the port reads the first listed script (or the single
  `script`). Every battle the port generates, and every save it writes, records its script, so only a reference save from before
  the field existed meets this.
- **`QueryAbort` stores no surrender decision.** `AbortMissionState` runs `tallyUnits()` when its window opens, and through `BattlescapeGame::isSurrendering` that stores
  `setSurrendering(true)` on the units even when the window is cancelled, so the decision holds for the rest of the turn. A query must change nothing, so the port's `QueryAbort` tallies with
  `record: false` and a cancelled window leaves no stored decision; `AbortMission` itself records the tally as the reference does.

## The debriefing up to the units loop (S3)

- **A landed UFO's `ufoShotDown` changes nothing.** `prepareDebriefing` calls `mission->ufoShotDown(*ufo)` on a landed UFO before the retaliation odds
  (`DebriefingState.cpp:1367`). `AlienMission::ufoShotDown` asserts on `LANDED` and only delays the next wave for a crashed or destroyed UFO
  (`AlienMission.cpp:1028-1046`); a debug build stops there. The port follows a release build: no draw, and the mission's spawn countdown and wave stay as they were
  (a test pins both). Phase 6's `UfoShotDown`, the crashed path that draws and delays, is not called. The retaliation's odds, the beginner delay, the region
  choice and the new mission's `start` follow, then `Ufo::setDamage(damageMax)`'s interrupt roll, then the UFO is deleted (its mission's live count drops).
- **A facility whose block the saved module map lacks is not demolished.** The loop over a base defense's facilities reads `getModuleMap()[x][y].second == 0`
  without a check (`DebriefingState.cpp:1209-1223`), which indexes past the grid of a restored save that lacks the block. The port counts a missing block (an
  absent row, a position past the row, or a block that never counted: (-1, -1)) as not demolished, so the facility stays. This replaces ADR 0039's request that
  branch 7 refuse such a block, as ADR 0041 did for the destruction; the AI (branch 6) keeps that rule.
- **A zombie conversion that spawns nothing is skipped.** The units that turn into their spawn unit run `convertUnit` and then set the new unit's faction
  (`DebriefingState.cpp:1518-1555`); `convertUnit` returns null when the old unit stands on no tile, another unit stands on its place, or the spawn unit's footprint
  is taken, and the reference dereferences it. The port leaves the new unit out, as ADR 0041 does for the other callers of `convertUnit`; the old unit is dead all the
  same and is marked as killed by the aliens (no kill is counted).
- **A hunter with no original waypoint refuses the debriefing.** `SavedGame::stopHuntingXcomCrafts` runs for every craft of the defended base and throws when any UFO that
  follows one has no original waypoint, hunter or not (`SavedGame.cpp:3140-3149`, `Ufo.cpp:853-880`), after the battle has changed. `BattleDebriefing.Refusal` finds the UFO
  first and refuses with `battle.debriefing-unsupported`, so nothing has changed when it does. The port's other reasons for the same refusal: an iron man game with no base
  or craft in the battlescape (the reference throws there too), a craft that the debriefing sends home whose speed the port cannot work out, a deleted UFO whose mission has
  no live count left (the reference's `Ufo::~Ufo` lowers it unguarded, and the port's tick takes the same state as corrupt), and a retaliation or interrupt roll the world
  cannot apply, found by running it on an overlay with the stream put back. The forecast runs only where the reference reaches the retaliation: the battle was not aborted
  and a unit survives (`AnySurvivorAfterDebriefing` predicts the survivors without changing the battle), so an aborted or lost mission over a landed UFO is finished with
  no retaliation as in the reference. The case needs a mod with a bad retaliation or wave rule.
- **A body item for a part the armor lists no corpse for is skipped** when a unit past its out threshold falls before the units are counted
  (`DebriefingState.cpp:1253-1273` reads `getCorpseBattlescape()[part]`): ADR 0041's rule for the same read, with the same defensive guard.
- **`Base::cleanupDefenses(false)` changes nothing the port keeps.** It empties the base's defense and vehicle lists, which the port derives from the facilities
  and the stores each time; the vehicles taken from the stores are the debriefing's recovery (S4).

## The recovery routines (S4)

- **A hostile unit with no live alien item that is not recoverable as a civilian recovers nothing.** `recoverAlien` throws for it
  (`DebriefingState.cpp:2770-2790`, after the debriefing has begun to change the campaign); the port returns with no stat, no store, no
  transfer and no draw.
- **A recoverable body item with no unit recovers nothing.** `recoverItems` reads `bi->getUnit()->getStatus()` for every recoverable, non-X-COM body item (battle type 11) with no null check
  (`DebriefingState.cpp:2517-2519`), so a body item that a mod's map block, deployment or craft places with no unit crashes the reference. The port gives no stat, no store and no draw for it.
- **A civilian recovered as a soldier whose rule the port cannot generate refuses the debriefing.** `BattleDebriefing.Refusal` asks, for every
  unit type in the battle, whether its civilian recovery type names a soldier rule with a generation restriction (`SoldierGeneration.GenerationRestriction`,
  the same limits as recruiting and manufacturing a soldier), so `genSoldier` never fails after the first change. It is asked of every unit in the battle, not only of
  those that end up recovered.
- **A soldier template with a possible random transformation bonus already at the counter limit refuses the debriefing.** The unit's `spawnedSoldier` is refused with the recruiting and manufacturing limits, as the draw would fail after the first change. Its nested fields (`diary`, `equipmentLayout`, `personalEquipmentLayout`, `tags`, `death` and `dailyDogfightExperienceCache`) are applied as `Soldier::load` reads them (Phase 7 branch 8 S18), so no template field is refused any more.
- **A resurrected soldier still on a base's list is removed from it and transferred (a reference defect, S18).** A soldier whose template carries `death` is on a base's list with a death record. `SoldierTransformationState::transform` (`SoldierTransformationState.cpp:510-546`) looks for such a soldier only in the memorial and finds nothing, so a non-clone resurrection leaves it on `_base->getSoldiers()` and also pushes a `Transfer` holding the same `Soldier*`: the soldier is listed twice on arrival (`Transfer::advance`, `Transfer.cpp:298-305`), saved twice under one id, and deleted twice by `~Base` and `~Transfer` (undefined behaviour). The port removes the soldier from the base and transfers it (24 hours, or the rule's time), so it is listed once. A `producedItem` rule (`retire()`, `:552-583`) is defined behaviour in the reference and is followed: the template-dead soldier stays on the base.
- **The order of the maps the reference keeps by pointer is the port's.** The recovery transformations of an item, the rounds of the clips and
  the items of a craft are `std::map`s keyed by rule pointer, so their order (which fixes the order of the weighted draws and of the missing items) is the
  allocation's. The port goes by name for the transformations, and by `listOrder` then name for the craft's items and vehicles; the draws follow that order.
- **A weighted transformation whose weights total less than one draws nothing and adds nothing.** The reference's `RNG::generate(1, total)` divides by zero for a total of 0 and
  gives a deterministic value for a negative one; the port skips the item.
- **A transformation or a count of zero or less changes nothing.** `ItemContainer::addItem` with 0 leaves an empty entry that the reference saves, and a negative quantity
  subtracts from the entry (which may go negative); the port's stores hold no empty or negative entry. A stores total past `int` saturates where the reference wraps,
  that of the cargo of a craft lost with its hangar included (Phase 8 branch 6 S12).
- **A vehicle that loads no clips is limited by the stores of vehicles only.** `reequipCraft` divides by `getVehicleClipsLoaded()`, which is the ammunition's clip size
  when either clip size is not positive (a division by zero for a size of 0 in the reference); the port skips the division. A negative size is the reference's own result: no vehicle is added.

## The units loop (S5a)

- **The stat string is not worked out.** `Soldier::calcStatString` sets a string the reference does not save and only the soldier screens show; Phase 8 computes it from the statistics
  when it shows it (the mod's stat strings and the psi requirements are already projected for it).
- **`returnFromMissionUnit` runs (amended by Phase 7 branch 8 S10).** The armor's script, with the global events around it, runs in `postMissionProcedures` for each returning soldier; nothing refuses a battle that binds one any more (`battle.return-from-mission-script-unsupported` is retired). ADR 0045's S10 section has the details.
- **A clip with no size does not divide a tank's fixed ammunition.** `unloadWeapon` divides the rounds by the ammunition's clip size when the weapon has one; for a clip size of 0 the
  reference divides by zero and the port returns no clips.
- **A debriefing with no base recovers nothing.** The reference dereferences the null base for the first item it recovers; every battle the campaign starts has a base, so the loop's recoveries are skipped
  instead (and the iron man game with neither is already refused by S3).

## The debriefing after the units loop (S5b)

- **The clips and medikits are made in the mod's list order.** The reference keeps `_rounds`, `_roundsPainKiller` and the others in maps ordered by item pointer, and `statisticalBulletConservation`
  draws once per clip type (once per non-zero quantity for a medikit); the port draws in `listOrder`, then item ID order, as S4 does for the recovery transformations. A consumable medikit with no
  painkiller, stimulant or healing quantity makes `INT_MAX` medikits in the reference; the port ports it (the stores saturate).
- **The deployment's research, counters and events are checked before any change.** The outcome is not known at `BattleDebriefing.Refusal`, so research the port cannot grant (`GrantReason`), a
  custom counter at its limit and event weights past the roll's range refuse the debriefing for either outcome's rules. The research is forecast for the state the grant will meet, not the one at
  the refusal: `handleResearchUnlockedByMissions` works on the first base, whose stores the debriefing changes first (the recoveries, the bounty and the craft's reequipment), so every item that a
  free research needs counts as possibly present or missing. A defended first base that is lost (the mission aborted, or no X-COM unit surviving) is removed before the grant, which then goes to
  `_bases.front()` of what is left (to none when it was the last base: `handleResearchUnlockedByMissions` returns at once); the grant is forecast on a copy of the campaign without the first base, whose
  stores the debriefing does not change (the re-audit's RB-M1 closed the earlier refusal of every defended first base with another base behind it, which had no owner). A campaign before its first month
  keeps the lost base, so the first base's forecast applies. The copy does not carry the world changes of the lost base's removal (its crafts' removal and their interceptions); the forecast reads none
  of them. Nothing throws after a change for a research the forecast let through.
- **A craft or base that may be lost needs its hunters' original waypoints.** `stopHuntingXcomCraft` and `stopHuntingXcomCrafts` throw for a hunter without one; the port refuses it first. A defended
  base is checked whatever the outcome (`stopHuntingXcomCrafts` runs before the outcome matters, `DebriefingState.cpp:1206`); a craft on the ground only for an aborted mission or one
  with no survivor (a won mission keeps its craft, and the reference never stops its hunters). The refusal also covers a craft that a keep flag will save, as the
  outcome of the flags is the debriefing's own.
- **The UFO that waited on the mission site takes off again only if the port can lift it.** `ufoLifting` asserts on a flying or destroyed UFO and does nothing; the port does nothing too, a crashed one is
  destroyed, and a landed or ignored UFO whose lift cannot be worked out refuses the debriefing, whatever the outcome: a mission that fails its VIP test or objective lifts the UFO with survivors, so the
  lift cannot be told from a destruction before the debriefing runs.
- **A defended base's retaliation mission is the region's first mission with the retaliation objective** when the base names none (`findAlienMission` with no race), of the region the craft's or base's place named
  (none outside every region); `RemoveLostBase` leaves a campaign before its first month with the base, as the reference does.

## The statistics, diaries and promotions (S6)

- **A mod's soldiers per rank of zero refuses the debriefing.** `handlePromotions` divides the soldier count by `soldiersPerSergeant`, `soldiersPerCaptain` and `soldiersPerColonel`; a zero ends the reference (a division by zero).
  `BattleDebriefing.Refusal` refuses it (`battle.debriefing-unsupported`) before any change, while `oxceAutomaticPromotions` is on. A negative value divides as the reference does.
- **The mission statistics entry is added once, before the diaries, with its injury list worked out first.** The reference pushes the entry and fills `injuryList` later in the soldiers' loop; nothing reads the list in between, so the
  port works the days out in a pass before the entry is added. The days are the soldier's recovery rounded up after `postMissionProcedures`, as `getWoundRecovery(0, 0)`.
- **The saved diary and statistics only grow.** The save writer keeps the entries and kills the save already has and writes the new ones in `MissionStatistics::save`'s and `SoldierDiary::save`'s form; an imported entry
  is never rewritten. The reference conformance reader is not available to this port, so the written form is pinned by a round trip through the port's own reader.
- **The unit statistics the diary reads that the port does not save** (`KIA`, `MIA`, `daysWounded` and the stat `delta`) come from the debriefing's own records (`KilledInAction`, `MissingInAction`, the wound days and the soldier's
  current and initial statistics). The reference saves `KIA`, `MIA` and `daysWounded` with the battle (only `delta` is unsaved) but sets them in the debriefing before it reads them, so the port, which does not save them, behaves the same.
- **The best soldier counter is the best overall score, not a flag.** `awardBestOverall(score)` stores the score in the int `_bestSoldier`, and a commendation with `bestSoldier` thresholds above 1 is
  judged against it (`SoldierDiary.cpp:398`). The port stores the score, reads and writes it as an integer (only `globeTrotter` is a flag). Phase 6's commendation probe
  (`strategic_commendations_probe.cpp`) declares the field as `bool`: its captured scenarios use the value 1, where the two agree, and it was not recaptured (no C++ compiler in this environment).
- **Quirks kept:** the best-of award compares every dead soldier's score and gives the winning ID to the dead unit being looked at; a dead unit with ID 0 matches a rank with no best soldier; the post-mortem kills and the best-of
  counters are assigned, not added.

## FinishBattle (S7)

- **`battle.outcome-pending` is a permanent hold.** The reference never acts or saves while a battle is over but not finished (`finishBattle` runs in the same step that finds the end), so the port's recorded outcome has no
  counterpart. Every other battle command, the save and time are refused with `battle.outcome-pending` until `FinishBattle` runs; the command is exempt from the battle's script gates, which are for a battle that goes on.
  A battle with no recorded outcome is refused with `battle.no-outcome`.
- **An ending skips the debriefing and the battle is dropped.** A cutscene that wins or loses the game ends the campaign, requests the ironman save as an event and deletes the battle
  with no `prepareDebriefing`: no row, no mission statistics entry, no promotion and no craft sent home. The battle's rule is its own (`BattlescapeState.cpp:3675-3682`: `if (getWinGame()) END_WIN; else if (getLoseGame()) END_LOSE`),
  so a video with both flags wins here, unlike D4's rule for the research, bonus and event sites (two plain `if`s: both lose). The reference's ironman save still holds the battle, but an ended campaign takes no command, so nothing can
  read it; the port's ended campaign keeps the crafts, base and UFO flagged in the battlescape with no battle for the same reason. The port emits `CampaignEnded` before `CampaignSaveRequested`; the reference's save runs before the
  cutscene plays, which is presentation only. `finishBattle`'s part on the units (the borrowed equipment, the summoned VIPs) is skipped with it, as nothing reads the battle afterwards.
- **The next stage is made on a copy and adopted (S8b).** A deployment with a next stage and units counted in the exit (or every alien dead) enters a new map in the reference, which throws after the battle has changed
  (no X-COM unit or not all placed, no alien placed, a missing script or terrain). `FinishBattle` makes the whole stage on a copy of the battle with the stream put back (`BattleNextStage.Trial`) and refuses what the reference
  throws on with `battle.generation-failed` before any change; otherwise it makes the stage again with the same draws and the copy replaces the battle in its briefing (`BattleStarted`, no debriefing). The stage's alien
  facing test reads the first unit's position, which is the invalid `(-1, -1, -1)` when that unit is in timeout and the craft tile when it is an unconscious unit whose body came along (the port's `Position` is null for both, and the facing reads `Position ?? SavedPosition`). The visibility flag of a placed X-COM unit (`setVisible(false)`) is the
  port's derived one (X-COM's units are always visible to X-COM). An abort with nobody in the exit, a lost battle and the aliens' crash go on to the debriefing, as the reference's `inExitArea` test does.
- **The stage's copy keeps the live battle's item order and inventory order (branch audit).** The reference runs `nextStage` on the live battle, whose item lists are in live order and whose units keep their inventory vectors, while a load sorts the lists by ID. The copy is a restore from a capture, so `BattleState.TakeLiveItemOrder` gives it the live lists' order and every item's arrival order before the stage runs; a stage after the second walks the earlier stage's live order, and the AI, the drops of a dead unit and the unload path read the inventory order. What a reload sorts (the lists, by ID) is the reference's own, and the acceptance now pins it. A unit's `_specab` after an earlier stage's armor change (the armor's alone, with no fallback to the unit rule's) is live-only state too: `BattleState.TakeLiveUnitState` carries it to the copy, so a unit that lost its ability at one stage change does not get the unit rule's back at the next (the re-audit's RC-H1). The other live-only unit state (the visible lists, the spotted counters, the fire, the AI's reserve and hiding) is cleared by the stage or rebuilt by the constructor.
- **Any exception of the port's own in the stage is a generation failure, and the exit may save a stage (S8b).** `BattleNextStage.Trial` answers `battle.generation-failed` for the reference's throws and also, with the text "The next stage cannot be generated: ...", for
  an `InvalidOperationException`, `ArgumentException`, `KeyNotFoundException`, `InvalidDataException` or `IndexOutOfRangeException` of the port (an unknown unit or armor rule the stage names, terrain files that cannot be read, a state the restore refuses). The plan retires
  `battle.next-stage-unsupported` with S8b; these are the places where the reference would throw or crash on the same data (a rule it looks up and does not find, a file it cannot open), and a separate code would only keep an interim name alive. The refusal stops the finish before any change, as the trial's does.
  The app's exit sends `FinishBattle` for a pending outcome, so a won multi-stage battle is finished into the next stage's briefing and the save holds that briefing: a save the reference never writes (it saves no battle that is over), kept so that quitting after the win loses neither the won stage nor the campaign. Without terrain files the refusal is `battle.no-terrain-files` and no save is written.
- **The event is tried on a copy first.** The success or failure event is chosen by a draw inside the debriefing and its payload runs last (`btnOkClick`), where a payload the port cannot run (an ad hoc script it
  refuses, a city-specific event with no region, a full history, a soldier count past the range) would fail after the debriefing changed the campaign. `BattleDebriefing.Refusal` therefore runs each event the
  deployment may choose on a copy of the campaign (no battle, the stream put back) and refuses the debriefing with `battle.debriefing-unsupported`. As the event draws anew later, every item, region and list of soldiers that it may draw is asked there too (Phase 8 branch 6 S19). The copy is the campaign before the debriefing, so a failure that only
  the debriefing's own changes cause (an arithmetic overflow at the limit of funds or score) is not found; the payload's overflow guards are those of Phase 6's events. The trial skips what `btnOkClick` never runs (before the first month,
  and an event of weight 0, which `WeightedOptions::choose` never picks). Whether research interrupts an event is judged on the campaign before the debriefing's own research grant, so an event that only the grant would interrupt is still tried (an over-refusal the port accepts).
- **A wounded soldier leaving his craft moves his layout to the stores (amended by Phase 7 branch 8 S10; it was refused, awaiting Phase 8).** `btnOkClick`'s loop runs `setCraftAndMoveEquipment(nullptr, ...)` for each wounded soldier with a craft; with `oxceAlternateCraftEquipmentManagement` on, `autoMoveEquipment` moves one piece of each non-fixed item of his layout, and of each ammunition loaded in any layout item, fixed or not, from the craft to the stores when the craft has it. The craft's reserved list (`Craft::calculateTotalSoldierEquipment`) is derived from the layouts and not saved, so the port keeps none. Only the craft equipment and inventory screens stay Phase 8's.
- **A failure event after the lost defense of the first base is refused.** `DebriefingState` pushes the event after `prepareDebriefing` removed the lost base, and `eventLogic` reads `getBases()->front()`: undefined behaviour with no base
  left (a crash), another base from the one the trial met otherwise. `BattleDebriefing.Refusal` stops a defense of `_bases[0]` that is aborted or has no survivor (the summoned units removed by `finishBattle` do not count) when the deployment
  has a failure event of positive weight and the first month has passed. A permanent reason: the reference crashes in the single-base case; the inventory files it as invalid input.
- **`btnOkClick`'s rules are skipped before the first month**, as the reference goes back to the main menu there: no event, no wounded leaving, no containment refresh and no autosave request.
- **The app's exit finishes the battle before its save.** `HostSaveGuard.Close` runs the finish after waiting for the run in flight and before the save; a refusal writes no save and leaves the last one on disk. A debriefing that opens an event window (the deployment's success or failure event) or raises a containment decision leaves the campaign refusing saves, so the exit writes no save then either and reports that refusal (`A strategic event window is open.` or `containment.pending`); the reference writes no save on quitting at all (the re-audit's RX-M3).

## The client's end (S9)

- **The client finishes the battle itself, and the abort window needs a window from the rules.** The reference's `finishBattle` runs inside the battlescape state; the port's client sends `FinishBattle` once the outcome is recorded and nothing is playing back (the end turn run's screens and frames, the abort window), then replaces its screen with what the rules answer (the debriefing, the next stage's briefing, the ending). A finish the rules refuse stays on the battlescape with the code, and any input tries again.
  The abort button when `QueryAbort` answers nothing (not X-COM's turn, or an outcome pending) is refused by the client's `battle.abort-unavailable`, where the reference's click does nothing off X-COM's turn (`allowButtons`).
- **A finish this client lost to another is shown, not retried; the ending's save goes to the host.** With two human slots both clients may send `FinishBattle` and the first wins; the other shows what it hears (the report, the next stage, the ending). The reference has one client and no such race. The ironman save a game-ending finish requests is
  made through the host's `SaveRequested`, as the turn's autosave is.
- **Counted strings use the language's plural rules** (closed by Phase 8 branch 1 S17). `BattleUiContext.Count` follows `Language::getString` (the zero form, the form `LanguagePlurality` gives for the layer's language, `_other`, the id); without a layer it uses English's.
- **The debriefing screen's sell and transfer buttons follow the report and refuse by Phase 8's names.** `MissionDebriefReport.SellShown` is `_showSellButton` (hidden for a craft that is gone away from a base, or a destroyed base); the Transfer button's test for more than one base is not made. The loot rows carry no ammo indentation or colour, the soldier page no heading tooltips, the
  lists no height caps, the score page's rating sits on the buttons' line as the reference's, and the stats, sell and transfer buttons have keys the reference lacks. The deployment's cutscene before the debriefing is named on the score page, not played (Phase 8).

## The pending containment decision (S10a)

- **A prison type the debriefing leaves overfull is campaign state that holds time and saves.** The reference's containment screen opened from the debriefing hides OK and Cancel while the prison type is overcrowded, so it cannot close until the aliens fit, and its autosave waits below it; with `storageLimitsEnforced` off nothing checks containment again later. The port holds each such prison type as a decision with an ID (`CampaignState.RaiseContainmentDecisions`) that refuses time and saves with `containment.pending` (a permanent hold) until it closes. It is never saved, as saving is refused while it is pending. The hold also stops an exit's save; the reference has no exit save and cannot save under its modal screen (its autosave waits below it), so the refusal matches it.
  While a decision is pending the port still accepts the other geoscape commands (research, manufacture, sales, facility changes), where the reference's screen is modal and allows only kill, sell, Transfer and Cleanup: the plan holds time and saves only.
- **Raising and closing are observed through the report and the query.** A decision is raised inside `FinishBattle`, which returns the report whose state 2 and the query tell the client of it (a state 2 has a decision exactly when the query lists one); the two commands report `Closed`, and a closing by any other command (Phase 6's transfer) is announced by `ContainmentDecisionClosed` after that command's events. The query has no revision: a client reads it after each such event.
- **A decision closes by the state of the stores, not by the screen.** The reference's screen closes with its OK; the port closes the decision after any command that leaves the prison type able to hold its aliens (a kill, a sale, a cleanup, or Phase 6's transfer). The overcrowded test is the screen's own (`available == 0 || storageLimitsEnforced`, then used above available). The screen the reference keeps open after a cleanup or a transfer that makes the type fit (OK and Cancel shown again, for more kills or sales) therefore closes by itself here, and further sales go through the base screens (the re-audit's RC-L2).
- **The screen's OK is the command's `Sell` flag.** `ManageContainment` refuses the action the options hide: a kill when `canSellLiveAliens` is on and `retainCorpses` off (OK sells then), a sale when `canSellLiveAliens` is off. The storage-overfull sell screen the reference pushes after the screen is not pushed for the debriefing's origin either (its own comment says so). A sale the price script cannot compute (the port's work bound) is refused with `containment.price-unavailable`, a reason the reference has no equivalent of (it always sells at the adjusted cost): with live aliens sellable and corpses not kept, OK only sells, so such a decision can be answered only by a transfer or a cleanup, and `containment.pending` holds time and saves until one makes the prison type fit (permanent with Phase 6's price bound).

- **(Replaced in S10b, below.) Phase 6's transfers were refused by an open event window while a decision is pending.** The reference shows the event below the containment screens, so its Transfer button works before the event window; the port's gate exempts only `ManageContainment` and `CleanupPrisons` (answers that change no logistics), so a transfer waits for the event's acknowledgement. S10b either acknowledges the event first or adds the transfer commands to the exemption.

## The windows after the debriefing (S10b)

- **The event window's gate admits the two screens the debriefing pushes above its event, and nothing else of Phase 6's logistics.** The reference opens the event window last, under the containment and stores screens, and those screens' Transfer and Sell are Phase 6's logistics orders (`PrepareLogisticsQuote`, `SubmitLogisticsOrder`); with the event open from `FinishBattle` they would be refused (S10a's Next, item 2). The alternative, acknowledging the event first, would show it before the screens it is below in the reference. So the gate lets through a Sell quote at a base whose stores are overfull while the limits are enforced (`SellState`) and a Transfer quote out of the base of a pending decision (`TransferBaseState`), and the order that answers such a quote (the actor's open quote decides); a purchase, a sale at a base that is not overfull, a transfer from another base and an order for a quote of another kind are refused as before (`CampaignEvents.cs`, `DebriefingLogistics`). The port cannot tell which base the report names, so any base that meets the condition is admitted. This replaces S10a's line that Phase 6's transfers are refused by an open event window.
- **The client reaches `IContainmentQuery` and `ICampaignEventWindowQuery` through the session.** Both were registered as the `CampaignState` itself, which a `SessionHandle` never hands out. They are now registered as small adapters over it, and `CampaignUiSession.Containment` and `EventWindows` read them as the other typed queries; `BattleUiContext.After` carries them to the windows.
- **The sequence is one screen** (since Phase 8 branch 4 S17 only the stores, the containment and the event: the promotions, the medals and the missing items have the reference's windows, [ADR 0056](0056-battle-screens-and-inventory.md)). `BattleAfterScreen` replaces the debriefing when OK closes it and shows the windows in the reference's display order, ending with the report's autosave request (taken after the stores' base screens close, and refused by the host while a decision is pending). A state of 2 with no decision (the limits off and room in a prison) opens no screen, as there is nothing to answer. The promotions list is the report's `PromotedSoldiers`, as `PromotionsState` walks it: each base's soldiers, then the soldiers in transfer to it. The commendation windows are Phase 8's. After an event's OK this screen shows an ending, then the first base's storage-exceeded warning with its stores as the geoscape's own path does (the stores window again: OK opens that base's screens), and for the cutscene and the Ufopaedia articles one window naming what it left out (`event.follow-ups-unsupported`, Phase 8).
- **Port-only and simplified parts of the windows (not differences in the rules).** The keys `v`, `t`, `c`, `k` and `g` are the port's (the reference has buttons and the global-containment key only). The stores window's OK opens Phase 6's base screens on the base, not `SellState`, so the reference's hiding of Cancel while the stores are overfull is not reproduced there; the containment window's Transfer opens the same base screens, not `TransferBaseState` directly. The containment window draws the space lines and the rows, not the value of sales, the sell-price column or the column headings (the rules' sell cost is applied by the command). A host that gives the client no `BattleAfterHooks` closes the debriefing as before, with no windows and no autosave request. A custom `GeoscapeClientSetup.OpenBases` is called without the base's ID.

## The acceptance (S11)

S11 recorded no difference in the rules; its decisions are in the [status record](../battle-outcome-status.md#s11--acceptance-2026-12-05): the stage is made twice with no handoff of the trial's copy (the cost is in the performance baselines), the corpus campaigns are run with `oxceAlternateCraftEquipmentManagement` off (the Phase 8 refusal above), no conformance reader exists for a campaign save (the post-debriefing save is checked for its shape and reload), and `KillSoldier` now clears a dead soldier's equipment layout as `Soldier::die` does (a fix of the port, not a difference).

## What is not decided here

Nothing of branch 7's is left open: the plan's later slices are built and recorded above.
