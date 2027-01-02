# ADR 0058: Longer ticks, and short ones whose event needs it, run on a shadow; the strategic rules left

Status: accepted for Phase 8 (branch 6 planning slice, 2026-12-31); the level and the budgets decided anew the same day
(S3b), as the maintainer left the level to the branch. Implemented by Phase 8 branch 6
([Phase 8 plan](../phase-8-plan.md#branch-6--strategic-promotion)), which records what it changes. The level, the test of the events and the
end of budgets and marks on the campaign are built (S5), every forecast of a tick is gone (S6 to S13) and with them what carried them (S14). Carries out part 2 of
[ADR 0048](0048-forecast-budgets-and-promotion.md) and goes further than it; amends
[ADR 0035](0035-staged-ticks-on-a-shadow-copy.md) (marks, stage points, the staged mode, "Forecasts kept"). Builds on
[ADR 0033](0033-shared-per-tick-flight-projection.md), whose shared flights went with the forecast of the movement (S9), and
[ADR 0038](0038-battle-aggregate.md).

## Context

ADR 0048 decided that every half-hour and longer tick runs on a shadow that is adopted, and that the forecasts which
only prove those ticks go. Its conditions were to be checked at this branch's S0. What reading the code shows:

- **Execution hardly reads the preflight's pass** (gone in S10, with its last reader). Of the timed handlers, only the helpers that hunting shares with its
  preflight (`ProjectHunting`, `MarkUfoMovement`) touch `WorldPreflightPass`. This comes from scans of the call graph by
  text, not from a compiler; each slice proves it for what it deletes, as the code no longer builds otherwise.
- **The short ticks need a part of the same forecasts.** A ten-minute tick burns fuel, lets UFOs find bases, lets alien
  bases hunt (which starts missions whose first wave is born at once) and gives UFOs new targets
  (`GeoscapeState::time10Minutes`). A five-second tick turns a UFO into a mission site or lands it to make a base. Of
  about 7,300 lines that only preflights reach, about 4,000 serve the half hour and longer alone
  ([by family](../strategic-promotion-status.md#s0--planning-2026-12-31)); about 2,000 of the rest only prove a
  ten-minute tick, and most of what is left proves the few five-second ticks in which a UFO arrives.
- **The cost** was measured in S1 and S2 ([performance
  baselines](../performance-baselines.md#promoted-ticks-by-level-phase-8-branch-6-s1-2026-12-31)), with the numbers below.

## Decisions

### The level is ten minutes

Every tick whose highest level is ten minutes or longer runs on a shadow: 144 a day. The level is one constant.

S0 took the half hour, the maintainer's choice of 2026-12-13, and put ten minutes to the maintainer as a proposal. They
left the level to the branch on 2026-12-31, and the branch took ten minutes, for these reasons:

- **About 2,000 lines of rules would stay written twice**: alien bases that hunt, the waves of the missions they start
  with their newborn hunters, leaders and escorts, flight fuel, base detection and new targets. All of them return at
  once below ten minutes. A change to a wave would be made in the handler and in its forecast.
- **The machine has room.** With every ten-minute tick promoted a steady day takes 25 to 69 ms and allocates 23 to
  34 MB; from the half hour it is 15 to 36 ms and 8 to 13 MB. The target for a day is 600 ms. These numbers hold a second
  preflight for each ten-minute tick, which goes.
- **It costs more than S1's goal allowed, and that goal is dropped.** S1 set at most 25 ms a day more than with marked
  ticks alone. From the half hour it measured up to 11 ms more, from ten minutes up to 35 ms (Rosigma `_autogeo_`, 32.8
  to 67.4 ms). Those 35 ms are 6% of the target and buy the 2,000 lines; the marks that the goal compared with go too.
- Gameplay stays the same: the same handlers, order and random draws. Only a tick that is refused today and can be
  played differs.

**The goal** is one, for the whole steady day with its promoted five-second ticks: at most **100 ms** and at most
**48 MB** allocated, in Release, on every staged save. The soft 0.6 s stays the outer target. After the ten-minute ticks
it leaves 31 ms and 14 MB on the dearest save (Rosigma `Early`), 52 ms and 22 MB on UFO and TFTD. S1's 32 MB were twice
what Rosigma allocated then, a measure of the change and no limit of the machine. The [performance
targets](../performance-targets.md#initial-budgets) hold the goal.

**Not every five-second tick.** There are 17,280 a day. At what one promoted tick costs, 0.13 ms and 0.17 MB (UFO) to
0.5 ms and 0.25 MB (Rosigma), they would take about 2 to 9 s and 3 to 4.5 GB a day, 4 to 14 times the target. This is
an estimate from the measured ticks, not a measurement.

*The copy (S1):* the shadow's parts are moved into the campaign at adoption, not captured and restored a second time, by
an operation that each capability registers. Two further measures (a restore without the checks meant for files, and
sharing what a tick cannot change) were not needed for the first goal and are taken only if the new one is missed.

### A five-second tick is promoted by a test of its events

A five-second tick runs on the campaign itself, unless something is due in it that needs more than movement. A cheap
**test of its events** says so. It never refuses and never throws. It answers "direct" or "on a shadow", and whatever is
doubtful goes to the shadow, where execution plays or refuses it. It looks at what is due, never at how it ends.

*Where:* in `TimeEffects.Preflight`, for a tick whose highest level is five seconds, after the clock's checks
(`CampaignPreflightOrder` 110 to 122) let it pass, on the state the tick starts from and with its speed. It is asked
again for each tick, so it does not matter what a command did in between.

*What:* the tick is promoted when any of these holds. Every number is read by the function that execution uses itself.

| Handler (order) | Promoted when |
|---|---|
| New targets (50) | a flying UFO has no destination; or `ProjectHunting`, called for each UFO that execution calls it for, due (the fast retarget option) or not, returns a reason or an alert: a hunt begins and may take a marker number |
| UFO movement (100), flying | the ship arrives (`WorldGeometry.Arrives`, as in `MoveUfos`: it is within its step and the place after the step is the target's; one with a negative speed only where it already stood there), neither hunting nor escorting; or it hunts, its craft is within the step and not destroyed (`CraftLogistics.IsDestroyed`), and no UFO has an attack window open or pending; or its shield numbers are out of range. A hunter that reaches a destroyed craft goes on with its mission there, as at a waypoint; that tick is promoted by the craft's loss |
| UFO movement, on the ground | it lifts in this tick (5 seconds left), or its timer is not a positive multiple of five, or it is not at ground level |
| UFO movement, the end | a crashed ship without seconds, or a destroyed one |
| Craft movement (200) | a craft is lost; its shield, or in flight its speed, fuel or takeoff, is out of range; it comes home, and a UFO without a valid original waypoint has it as its target; or an interception would open: its target is a flying UFO, the conditions of `ArriveAtFlyingUfo` hold, and the UFO is within the craft's step at the place where its own step puts it, which is on the globe ("Off the globe" below; for an escort by its leader's place, which has moved already if the leader comes first in the list, as in `MoveUfos`) |

*In execution's order and on its state:*

- The missing destination is asked before `ProjectHunting`, which reads it when an escort begins.
- Every later clause reads the UFO **as `ProjectHunting` leaves it**, not as it was saved. A hunter may turn back to its
  waypoint in the tick in which it moves, and a new escort takes another speed without an alert, by which "faster than
  the craft" changes.
- Every clause for a craft reads its destination **as `RepairCraftPursuit` leaves it**, by the same function
  (`LosesPursuit`): a craft whose target is gone turns back to its base before it moves, and one that has just taken off
  comes home in that same tick, without a step.
- `ProjectHunting` keeps what it reads of the crafts for the rest of its pass, which only `RetargetUfos` clears. The test
  clears it as well: on a promoted tick no handler of the campaign would, and the crafts from before the adoption would
  stay alive.
- A craft that takes off does not move (`CraftThink`), so its step is 0 there. With the step of its speed an interception
  would be seen, and promoted, for up to 60 ticks before it opens.
- No budget: S5 takes the comparisons out of `ProjectHunting` for execution's calls, which are the test's. Otherwise both
  would have to add up one count over all UFOs in the same way, as a sum past it stops execution.

A mission site, a landing's base, a base assault, a follower that lands with its leader and the end of a mission's ship
all come from an arrival; so the forecasts that looked into them (`UfoSiteConversionsReason`,
`LandingObjectiveBaseReason`, `ReserveObjectiveBase`, `CampaignWorldUfoSiteFollowers`) lose their last reader.

*Not in it, on purpose:* a craft's arrival as such. A craft that waits over a landed UFO, escorts another or fights in a
minimized window "arrives" every five seconds for hours. Its return to the base, a waypoint and the landing window need
nothing but the two numbers that the test reads and the hunter's waypoint above.

**No clause may hold for a state that lasts**, or every tick would be promoted for as long as it does. Either the event
ends it (an arrival goes to the next waypoint, an open window counts as fighting), or it is a broken state that the
shadow refuses, by which the clock stands. From this follows:

- A UFO without a mission is no clause of its own, as it may load before the first month and flies on: only its arrival
  and its lift ask for the mission.
- The hunter's clause asks for a craft that is not destroyed, by the function that the attack asks. A craft whose rule
  gives it no damage capacity is not lost in the port (`IsLostCraft`) and not attacked either, so the hunter would stay
  near it, and every tick be promoted.
- A UFO that has a craft as its target but no valid original waypoint is asked for only when that craft comes home, where
  the reference throws. A hunter's is refused before by `ProjectHunting`. Without the flags of a hunt only a forecast
  refused it for as long as the craft flew (until S10).
- A slice that makes a broken state playable takes its clause out. S15 did so for a negative speed (the ship arrives only
  where it already is), a negative shield capacity, and a craft in flight off the globe's range, which stays there while it patrols.
- A craft flies if it is out or has a destination, whatever its status (`Craft::think` asks none). One that is not out and
  has one comes only from a save; the clauses for a craft in flight hold for it as well.

**What it costs:** one pass over UFOs and crafts, with a distance for each flying UFO, a second projection for each hunter
or escort and the sums of each craft's equipment. It replaces the whole preflight of today on the 17,136 five-second
ticks a day, and takes 0.05 to 0.8 microseconds in each (S5).

**When it is narrowed:** S5 measured the day with the promoted five-second ticks against the goal above, and it is met, so
the test stays as it is. They have no bound of their own. By what one costs, the allocation binds first: there is room for
about 55 of them a day on Rosigma and 130 on UFO and TFTD; the private saves have 0 to 6 on the average of
three days, and up to 17 on a first one. If a day misses the goal later, the test is narrowed to arrivals
that make a site, a base or an assault, and to broken states; the ordinary waypoints and lifts then run directly, and the
slice says for each value that they read which check proves it.

### Why a direct five-second tick needs no proof

An exception on the campaign itself stops it for good, so nothing that can refuse or fail may be left in a direct tick.
**The code did not meet this before S4.** A five-second tick could stop the campaign in three places that no check refused,
found by reading (S3b and its audit). S4 mended them at their source, before the level changes, so that none needs a
clause; the text says how it was:

- *A craft that comes home* sums up its fuel capacity with a check (`CraftLogistics.Arrive`), and a rule with its weapons'
  bonuses past 32 bits stops the campaign. Only its ten-minute check would have refused it. The capacity is only compared
  with the fuel there, so the sum is taken in 64 bits. The reference adds in `int`, where this overflow is undefined.
  Burning and refuelling, which use the number, still refuse it by name.
- *A minimized window whose craft is gone.* A window waiting for its UFO to descend looks its craft up, and so do the
  query of the windows and each command on one. No sale, transfer from the hangar or production that uses up a craft closes
  its window. The reference ends the fight of a craft that no longer heads for the UFO in the window's next step
  (`DogfightState::update`), and a craft that is sold or used up leaves it a dangling pointer. The port closes the window
  with the removal, whatever removes the craft; the award of the pilots reads the windows that are open then, so none of
  them is met there either.
- *A step or an arrival past `WorldPosition.CoordinateLimit`:* near a pole ("The length of a step", below), or at a docked
  craft whose saved position has a number that large. Moving folds any finite number, in both cases.

A fourth defect throws nothing, but would break the argument: a hunter's attack puts other UFOs back to what their windows
last saw (`ClearInterceptionsForHunterKiller`), and one put back could lift or arrive later in the same pass. S4 mended it too.

**With S4 done**, and as long as the test sees the state that the handlers see, with nothing between them, a direct tick
cannot fail. By handler, from `GeoscapeState::time5Seconds` and the port's code, checked again by S5, with a test for
each clause:

- **New targets:** execution calls the same function on the same state. The projection of one UFO reads missions,
  crafts and its leader's position, which the ones before it do not change. Without a reason or an alert it writes the
  projection and allocates nothing. The recheck of the campaign's ending only counts.
- **UFOs:** a flying ship moves by one step, recharges its shield and does nothing else. The destination and the shield's
  numbers are in the test. No speed is refused: a negative one gives a step like any other, and `setShield` lifts a negative shield to 0. A ship on the ground counts down by five. No earlier UFO of the same pass can
  give a later one an event: that needs an arrival or an attack, and both are in the test.
- **The step** is finite for every number, and so is an arrival (S4). The one fold of a UFO's step refuses only a number that is
  not finite. The raw latitude grows by 868 radians a step at the most, from 10^12 at the most, so it stays one.
- **Crafts:** takeoff counts down, the step is the same, and shields recharge from the numbers in the test. A return to
  the base (S4's comparison), a reached waypoint and the request for a landing change the craft and queue a window. The
  hunters of a craft that came home get their waypoint back, which the test has looked at. A pursuit whose target
  is gone returns or patrols. Waypoints without followers are removed.
- **Interceptions:** none opens in a direct tick, so none is numbered. Waiting windows compare their UFO's place and
  altitude with their craft's rule, and the craft exists (S4). No UFO is destroyed, so nothing is cleaned up.

So the five-second level keeps no forecast at all, and a slice that changes one of these handlers asks one question: can
what I add refuse or fail? If so, its event joins the test.

### The shape of a promoted tick

1. The real campaign checks only what holds the clock: the monthly report, event windows, the containment decision, open
   interceptions, the battle and landings (`CampaignPreflightOrder` 110 to 122). These read the present state. Until S10 the check
   of destroyed crafts (125) was among them; the craft pass asks the same now, on the shadow on which such a tick runs.
2. The level or the test promotes the tick. A shadow is made and runs the levels from the highest down, in the
   reference's order (`GeoscapeState::timeAdvance`).
3. The validators run and the campaign adopts the shadow (ADR 0035, "Adoption").

No preflight runs on a shadow: execution checks what it does, where it does it. Nor does the campaign ask step 1 again within the tick: what
a level opens holds the next tick, as the reference's popups pause after one.

`UnsupportedTickException`, `InvalidDataException` and `OverflowException` refuse the tick before it, with the campaign
untouched and the random source put back. Any other exception is a defect and reaches the host. The three are defects too
where no rule or save is judged: in the copy, which restores what the campaign has just captured, and in the adoption. An
overflow of plain checked arithmetic is refused with a sentence of the port's that names the tick. An `ArgumentException` is the
caller's only where the arguments of the command are wrong; from a step of time or of the dogfights with good ones it is a
defect too, also in a direct tick, and the campaign is not saved after it.

**The copy takes the state as it is** (S19). What a load makes of a save whose rules or links are gone (`AlienMission::load`
gives a mission a region and a race, and interrupts it) is for a load alone: the copy of every longer tick did it as well, and the adoption brought it into play.

**One function judges a campaign** (S19). `CampaignState.ValidateState`, with the handlers' own `Validate`, is asked alike by a load, a new campaign, the
copy and the adoption. Until S19 the copy asked more than the adoption, so a tick could leave a state that the next copy refused, which stops the campaign.
Now such a tick is refused. What a direct tick, a landing, a debriefing or another command leaves is still judged by the next copy alone; the game does not
ask after each, and a defect there stops the campaign. The tests do ask (`VerifyAfter`): after every command on a campaign without a battle the state is judged, and where time
could go on the next tick is tried on a copy with a random stream of its own, and so is the level of an hour. How many of a thing a base holds or awaits is no part of it.

**On the way there** nothing is unchecked. S2 built the shape from the half hour with a **short check**, the preflight of a
direct ten-minute tick, once more on the shadow after its half hour. From S5 on a direct five-second tick has had the test
alone, and until S14 every shadow still ran the old preflight at the tick's start, the recheck after the month and the short
check. They shrank with each family, and S14 deleted them, as they asked only for what holds the clock.

### A forecast is deleted with a reason for each of its sentences

The forecasts go family by family, the readers before what they read (S6 to S13). For each refusal sentence that a slice
deletes, its record says which of these holds:

- **Played:** the reference plays the case and execution plays it as well. The test that expected the refusal now
  expects the reference's outcome.
- **Refused by execution:** a check at the place of the change, or checked arithmetic, refuses the tick. The test with
  the malformed or extreme input stays and names the new sentence.
- **A guard made a refusal:** execution has a check there, but it throws `InvalidOperationException`, as the forecast in
  front of it made it unreachable. It becomes `UnsupportedTickException` in the slice that deletes the forecast;
  otherwise the input would stop the campaign for good as a defect.
- **Moved:** execution would have gone on with a wrong value. The check moves from the forecast to the place of the
  change.

The last case is the danger of this branch: a value that only the forecast looked at. A sentence without one of the four
is not deleted. The guards and the moved checks known now are in the
[status record](../strategic-promotion-status.md#s3b--replanning-2026-12-31).

Tests that assert an outcome stay as they are; only those of budgets, marks and limits change or go.

### No budgets and no marks

ADR 0048's part 1 made an exhausted budget a mark, and a mark promotes a tick. With S5 the campaign runs no forecast
before a tick but the check of destroyed crafts (order 125, gone in S10), whose one budget, that of
`CraftRemoval.PlanReason`, goes in S5. So no mark can be set there and none is needed: the promotion by a mark, the
counting of marks and the clock's checks passing over one go in S5. On the shadow the forecasts ran on with their
budgets lifted (`ForecastLimits.Unbudgeted`), so each family took its budgets and its marks with it. The last went in S13,
with `BudgetMarkReasons`; S14 deleted what carried them: `Unbudgeted`, `WorkBoundDivisor`, `Restriction` and the fixtures' work bounds.

Three proofs and one check are kept for callers that are no tick. The proofs are the debriefing's of a research grant and
of an event's ad hoc missions, and the interception's of a new operation base (all below). Nothing promotes these callers,
so their bounds are literals, and past them the command is refused.

The check is the one before a craft is removed (`CraftRemoval.PlanReason`): a craft that follows it must have a speed to
return with, and a UFO that hunts it a waypoint to go back to. Two commands ask it on the campaign itself: starting a
production that uses up a craft (`StartProductionUnit`), and the answer to a base defense whose missiles may hit the
hangars (`BaseDefenseOutcomeReason`). Without it the first would fail with the materials already gone. It looks once at
each craft and UFO, so it needs no bound.

Execution charges no budget. Some handlers compared with one: `ProjectHunting` without the fuel forecast and
`CraftRemoval.PlanReason` (gone since S5, as five-second ticks and the clock's checks use them), `EvolvedRace` and the three
schedulers with `ScriptCountBudget` (S11). Where
a loop needs a bound to end, it keeps a literal one that is no budget, as `EvolvedRace` does with its 100 transitions.

### Commands that run a longer level use a shadow too

`EnterCampaignWorld` starts the first month's missions, arcs and events. Until S11 it did so on the real campaign, after the
same forecasts that the month's tick asked for. It runs on a shadow that the campaign adopts, by the same helper as a
promoted tick (`CampaignState.RunOnShadow`): a refusal blocks the command and changes nothing. The internal seams that tests use (`ScheduleMonthlyWorldArcs`,
`-Missions`, `-Events`, `ScheduleAdhocWorldMissions` and `AdvanceMonthlyWorldAlienBases`) go the same way. So the
reasons of the month's scheduling had no reader left and are gone since S11, but for the proof of mission scripts:

### The debriefing keeps its proof of an event's ad hoc missions

A mission may end with an event, whose payload may start missions by ad hoc scripts (`CampaignState.SpawnInstantEvent`).
It runs on the real campaign, after the debriefing changed it. `InstantEventReason` tries it on a shadow before that,
but one run sees one outcome, and the stream has moved by the time of the real one: another draw could throw in a
debriefing that is half done. So `MissionScriptReason`, which looks at every choice, stays with `SiteScriptReason` and
`ReserveOperationBaseCreation`, without what only the month gave it (runs, markers and births of the scripts before it).

- With it goes a look at each entry that the event's lists may draw: its items, its regions and its soldiers (`ProveEveryDraw`, S19).
- `InstantEventReason` asks for it, on its shadow. The real run and a tick's payload do not ask: the first was proved,
  the second runs on a shadow, where execution itself refuses.
- Its bounds are the literals of today's game: 100,000,000 steps and 4,096 scripts. The 1,000,000 steps that the fixtures'
  tests had went with the fixtures' work bounds (S14).
- As today, what the debriefing itself changes (score, funds, stores, research) can make a script eligible that the
  proof did not see. The proof covers the draws, not this.

An adopted shadow for the event was the alternative. It is not simpler: the battle is still attached and the debriefing
holds the campaign's bases while the event runs, so the adoption would have to replace both under it. Nor is it safer: a
refusal would come when the debriefing is already done, with an event that the reference plays and no way back.

### The interception keeps its proof of a new operation base

A dogfight's outcome may start a retaliation whose mission makes its operation base at once. The interception command
does so on the real campaign and asks `ReserveOperationBaseCreation` first (`CampaignWorldInterceptionOutcomes`). That
stays, by the same literal of 100,000,000 steps.

### The debriefing keeps its proof of a research grant

The debriefing asks before it changes anything whether the mission's research can be granted, for every outcome: each
needed item may be in the stores by then or not, and the bonus topic is random. One run on a shadow would see one bonus
and the stores as they stand, so it proves less, and a grant that fails afterwards would leave a debriefing half done.
So `MissionResearchForecast` stays for this caller alone, as a grant in a tick refuses only what it draws (S19), without what only a tick
gave it (the research, births and removals before it, sequences of grants). Its bound is a literal of 1,000,000,000
steps, which is what the lifted budget allows today, and `RunUnbudgeted` goes. All that add to the same count compare
with that literal: the forecast, the choice of the free topic that it hands its bound to, and
`ICampaignMissionResearchInterruption.ValidationReason`, which reads `ForecastLimits.Work` by itself and would otherwise
refuse at 1,000,000 a grant that is taken today. (Built in S6: `MissionResearchForecast.MaximumWork`.) (`ScoreBounds` gets the count too, but returns at once below an hour;
the call goes.) A grant that fails in a tick throws `UnsupportedTickException`.

Only the items that the grant asks for are tried both ways (S20): the proof runs with the stores as they stand, looks which uncertain
items it asked for, tries those both ways and begins again until it asks for no other. Before, every item that any topic of a
cost of 0 needs was split, so a large mod's grant was refused for topics that it never came near. The limit that is left: each item
that the grant does reach doubles the outcomes, and the proof keeps at most 256. With the ninth such item (fewer where bonus topics are drawn
too) the debriefing is refused before its first change, where the reference grants.

### The test switch and the staged mode

A test switch (`CampaignState.PromotedFrom`, an `AsyncLocal`) sets the level from which every tick is promoted. The game
never sets it.

- **None** runs every tick directly on the real campaign, with the same handlers. It promotes nothing: what the test of
  the events says is ignored. It is the control:
  without it, both sides of every comparison would run on a shadow, and state that the copy lacks would be lost in both.
  The private saves' days are compared with it, final snapshots and events included, to the end of the branch.
- **Five seconds** is the meaning of `OXCE_VERIFY_STAGING=1` (S3): it promotes the five-second ticks too, every one in the
  fixtures' tests and each 97th on the private saves
  (`CampaignState.FiveSecondShare`, which a test of a real mod sets). The mode is a default of the switch, so a test that sets a level
  itself keeps it. On the fixtures it also shows a mistake of the test of the events: a direct tick that differs from its
  shadow, or fails where the shadow refuses. It hardly can on the private saves, where only each 97th is promoted, and
  nor can their days against the level "none", as both sides run such a tick directly. There the test was held against
  the preflight of that time instead: S5 built the test beside it, and a five-second tick of the
  private saves' days that the preflight refused or marked had to be one that the test sends to the shadow, but for budgets
  and for the [refusals that the reference plays](../strategic-promotion-status.md#s3b--replanning-2026-12-31).

A new shadow's snapshot is compared with the original's in test runs: the first two of each campaign, all in the staged
mode.

### A newborn UFO is what the reference makes of it

The three cases that ADR 0045 (S15f) left are played by the ordinary spawn, with no path of their own (S15).

**Born crashed.** On the ground with a damage capacity of 0 or less, `Ufo::setAltitude` gives `CRASHED`, since
`isDestroyed` is `0 >= 0`. An ordinary wave gives the ship its ground timer; the supply and retaliation branches of
`spawnUfo` set none, so it has 0 seconds. A living ship of those two stays refused, as `Ufo::think` asserts that it has time.
The same holds for one that lands at a waypoint whose trajectory has a ground timer of 0: it crashes there and is gone in the
next five seconds, and a living one is refused. When a newborn goes:

- With 0 seconds, in the tick of its birth, whichever level that is: `time5Seconds` ends every tick, destroys a crashed
  ship without seconds and removes it in the same call (`GeoscapeState.cpp:1129-1136`, `:1452-1457`).
- With less than 1,800 seconds, in the same half hour if a half-hour tick made it, as the missions run before the
  crashed ships are looked at. One that a base's hunting made in a ten-minute tick, by an ordinary wave, goes at the
  next half hour.

**Negative shield capacity.** `setShield` clamps to `max(0, min(capacity, shield))`, so the shield is 0 after the first
five seconds and stays there.

**Negative speed.** `UfoTrajectory::applySpeedPercentage` multiplies an `int` by a `size_t` percentage, divides by 100
and returns an `int`. In the 64-bit build a small negative speed becomes a huge one: -5,000 at 100% gives -171,803,692,
about -69 radians every five seconds. The ship jumps about the globe and never arrives, as `MovingTarget::move` compares
a distance with a negative step; only a ship that is at its destination already has no direction, stays and arrives. The port computes the same value, in one function for all five callers: the product in
unsigned 64 bits, divided by 100, the low 32 bits taken as an `int`. This also plays a quotient outside `int`, as the
reference cuts it. A hunting or escorting UFO's speed is set without that function, from the
maximum alone. A negative maximum (a race bonus) gives the small negative number, and the ship flies away from its
target. Where only the trajectory's percentage is negative, the maximum is positive and the ship hunts and escorts as
any other; a hunter whose rule has no `huntSpeed` keeps the speed it had. No check refuses a negative maximum, and the
test of the events has no clause on a negative speed: such a ship flies for good and its step cannot fail. A maximum with its race
bonus, or a hunter's product, past an `int` stays refused.

**Off the globe.** `Target::setLatitude` folds once, so such a ship's latitude leaves [-π/2, π/2] in the reference, and
the save keeps it so. No region or country contains it then (`RuleRegion::insideRegion`, `RuleCountry::insideCountry`):
the ship scores no activity. By the formulas the latitude is in range in about 1% of the steps, so the reference scores
such a ship about once in two days, and a port that only folded would score it in nearly every half hour, for as long as
the ship lives. That would move the monthly rating, so the port keeps what the reference has:

- `UfoSnapshot` has the **raw point**, the reference's longitude and latitude; null while the ship is on the globe, and
  for every ship that never left it. `Position` is always that point folded onto the globe, as often as needed: the same
  point of the sphere. A mark alone would not do, as whether the next step ends in range depends on the raw latitude.
- A step, its speeds and the direction are computed from the raw point with the reference's one fold, and `Position`
  from the result. An escort that is at its leader, or is born to it, has the leader's raw point after that one fold.
- Every lookup of a region or a country for a UFO finds none while there is a raw point: activity by the half hour, at
  lifting and by a dogfight (a landing is at a waypoint, so on the globe). All else (distance, radar, land, drawing) uses `Position`, as it is periodic in
  the reference.
- **Saves.** The reference writes the raw numbers as `lon` and `lat`, and the port writes the same. The loader
  takes them for a UFO, keeps them as the raw point and folds, so a game goes on after a load as
  without one, and a save of the reference's loads. A `dest` that names such a UFO is read folded; a craft's position
  stays as the save has it, and its first step puts it on the globe. A raw latitude past 10^12, or one that is not finite, is refused as damaged: the
  fastest ship (868 radians a step) would need 180 years in one direction to get there.
- **A craft does not reach such a ship.** `MovingTarget::move` puts it at the ship's numbers by the setters, which fold its
  latitude, and `reachedDestination` compares the result with the ship's own number. So no interception opens, a wreck or a
  landed ship off the globe asks for no landing, and the craft stands at the same point of the sphere, burns its fuel and goes
  home when it is low. The port compares the raw point (`TryGetCraftDestinationPosition`), in the handler and in the test of the
  events, so that such a flight promotes no tick of its own, however long it lasts. Each step of a ship with an ordinary speed
  brings its latitude nearer by half a turn and a waypoint puts it on the globe, where the craft arrives; otherwise the fuel
  ends the flight of a craft that is out. One that only a save sends off burns none and follows for as long as the ship lives.
- *Difference:* the port gives a craft no raw point. For a ship more than one fold away the reference's craft has numbers off
  the globe as well, until its next step or two; in the port it is at the folded point, in the region there.
- The last position of such a ship that is lost is folded onto the globe (the reference's waypoint folds once).

**The length of a step.** The longitude's step is divided by the cosine of the new latitude, so near a pole it is as
large as 10^21. `WorldPosition` throws above its `CoordinateLimit` (1,000,000), which such a ship passes about once a
day, and which any ship or craft can pass that comes near enough to a pole, in a move on the real campaign. S4 therefore
takes the limit out of moving, of UFOs and crafts alike: up to it the wrap is the reference's loop, as today, and beyond
it a remainder by 2π, which any finite number has. The cosine of a `double` is never 0, and a direction that is no number
gives a step of 0, as in the reference, so every step is finite. The limit stays where a number from a rule or a save is
checked.

- *An arrival* takes over the target's numbers and folds them in the same way, the latitude as often as needed. The one
  target whose numbers no load checks is a docked craft. As in the reference, a craft that follows one whose numbers are
  out of range stands at the folded point and has not arrived, since `reachedDestination` compares the numbers as they are.

- *Difference in rounding only:* the loop subtracts 2π many times, the remainder once. From about 7·10^16 on the
  reference's loop never ends, as the subtraction is rounded away, and the game hangs; the port goes on.
- A test compares single steps with the reference's formulas, among them one near a pole. It must not compare a long
  path: after such a step the smallest difference of rounding grows to another path within a few steps.
- *Undefined or build-dependent:* the 32-bit build gives about +42,900,000 for the same rule, and the ship arrives at
  once. The port follows the 64-bit build.

### Manufacture shortcuts are rules made at the load

`Mod::afterLoad` makes a manufacture rule for each shortcut, in the order of their names, before the lists are sorted.
The port does the same while it links the content, so commands, queries, saves and screens see an ordinary rule.

- `startFrom` and every entry of `breakDownItems` may name a shortcut whose name sorts before, as each is looked up
  among the rules made so far. An entry of `breakDownItems` may name the shortcut itself, which then stands for its numbers so far.
  One that is empty or `STR_NULL` names nothing.
- The copy has its source's list order, so the two are always equal in it. The reference sorts by the list order alone,
  with an unstable sort. The port keeps its rule for the whole list: equal orders go by the name.
- *Undefined there:* time, cost and counts are added up in `int`, which can overflow. The port computes with 32-bit
  numbers that wrap, which is what the reference's build does. So a shortcut that ends there gives the same numbers
  here, and then meets the ordinary checks of a manufacture rule.
- *Difference: a time of 0 or less is a load error.* The reference checks the time in `RuleManufacture::afterLoad`
  (`Mod.cpp:2332`), before the shortcuts are made (`:2420`), so one whose time wraps to 0 or less starts there. Here the
  ordinary check refuses it, by name: a project that needs no time has no meaning to production.
- *Difference: a breakdown without an end is a load error.* When projects need each other's products in equal numbers,
  the reference's loop never ends and the game hangs at its start. A pass over the list depends only on the counts, so
  a repeated state of them is exactly this case. The port detects it and names the rule. It also stops after 1,000,000
  passes, as content is untrusted input. No mod that the reference can start is lost by this.

### Trial copies of a battle stay

BA7 names four things. They stay, and [ADR 0038](0038-battle-aggregate.md#trial-copies) says why for each (S18):

- the next stage, which is made twice (41 ms on Cydonia, once a mission), and the briefing's crash check and primed
  spawns: the reference throws where the port refuses, and scripts of the creation write to the campaign, so the trial
  cannot simply be kept as the real one;
- the debriefing's shadows of the campaign, for an event and for the grant after a lost first base;
- the rule on `IsTrialCopy`: a write from the battle to the campaign goes through the battle's link, which a trial copy has
  in a form that drops it, or asks `IsTrialCopy` first. Tests hold that a trial changes nothing of the campaign, by its
  snapshot, on the battles and scripts they play.

### The tests' process-wide switches

TD8: `GameplayVerification.Enable` sets static switches. The one for the comparison of new copies also has the campaign judged after every command (above). They are set once, before any test, and never changed;
`AGENTS.md` names this as the one exception to the rule on test switches.

## Consequences

- A strategic rule is written once, on the execution path, whichever level reaches it. What a five-second handler can
  refuse must also be an event of the test, but the test names the event and not its outcome.
- The days get faster where nothing happens, as a five-second tick loses its preflight, and dearer by a copy each ten
  minutes and at each event.
- A tick that was refused may now be played, and a refused one may name another reason: execution words it, or meets
  another cause first. The refusal inventory is made again in every slice that deletes a sentence.
- Nothing else in a campaign's history changes: the shadow draws from the same source in the same order as the direct
  tick did.
- Every capability's state must be in its snapshot or in its `Transient` copy, on every game day. An omission shows as a
  wrong game, so the staged mode runs at each slice's validation.
- **A mistake in the test of the events stops the campaign** where a mistake in a forecast did so too: a direct tick that
  fails is a defect, which a load ends.
- `CampaignTimeProfile` records the shadow, its handlers and the adoption, so the cost can be seen.

## Alternatives

- **Promote from the half hour only** (S0's plan). The proof of ten-minute ticks stays, about 2,000 lines, with budgets
  and marks for it.
- **Promote every tick.** One shape for all and no test, for 4 to 14 times the target of a day.
- **Promote a five-second tick by a forecast of its outcome.** Less often on a shadow, but the forecast is the second
  copy of the rule that this branch removes.
- **Keep the forecasts and promote only marked ticks.** The double writing stays (audit, ST3).
- **Run the ticks directly and let a failure stop the campaign.** Cheapest, but a refused tick would leave a
  half-changed campaign (ADR 0035, "no rollback").
- **An undo journal.** Rejected in ADR 0038: every place of a change would need a record.
- **A small negative speed for a newborn UFO, or none.** Neater, but a third behaviour that no build of the reference
  has.
