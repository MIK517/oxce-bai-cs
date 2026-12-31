# ADR 0058: Every half-hour and longer tick runs on a shadow; the strategic rules left

Status: accepted for Phase 8 (branch 6 planning slice, 2026-12-31), but for one section that is only
[proposed to the maintainer](#proposed-to-the-maintainer-ten-minute-ticks-too). Implemented by Phase 8 branch 6
([Phase 8 plan](../phase-8-plan.md#branch-6--strategic-promotion)), which records what it changes. Carries out part 2 of
[ADR 0048](0048-forecast-budgets-and-promotion.md) at the level that the maintainer chose there; amends
[ADR 0035](0035-staged-ticks-on-a-shadow-copy.md) (stage points, the staged mode, "Forecasts kept"). Builds on
[ADR 0033](0033-shared-per-tick-flight-projection.md) and [ADR 0038](0038-battle-aggregate.md).

## Context

ADR 0048 decided that every half-hour and longer tick runs on a shadow that is adopted, and that the forecasts which
only prove those ticks go. Its conditions were to be checked at this branch's S0. What reading the code shows:

- **Execution hardly reads the preflight's pass.** Of the timed handlers, only the helpers that hunting shares with its
  preflight (`ProjectHunting`, `MarkUfoMovement`) touch `WorldPreflightPass`. This comes from scans of the call graph by
  text, not from a compiler; each slice proves it for what it deletes, as the code no longer builds otherwise.
- **The short ticks need a part of the same forecasts.** A ten-minute tick burns fuel, lets UFOs find bases, lets alien
  bases hunt (which starts missions whose first wave is born at once) and gives UFOs new targets
  (`GeoscapeState::time10Minutes`). A five-second tick turns a UFO into a mission site or lands it to make a base. Both
  run on the real campaign and are proved first. Of about 7,300 lines that only preflights reach, about 4,000 serve the
  half hour and longer alone; the rest stays ([by family](../strategic-promotion-status.md#s0--planning-2026-12-31)).
- **The cost on record** ([performance
  baselines](../performance-baselines.md#audit-measurements-before-phase-8-2026-12-13), Release): Rosigma, which
  promotes its 48 half-hour ticks already, 36 to 64 ms and 11 to 16 MB a day, so at most 0.33 MB and 1.3 ms a promoted
  tick. The vanilla games promote nothing. S0 builds nothing, so the measurement that ADR 0048 asks for is this branch's
  S1.

## Decisions

### The level is the half hour

Every tick whose highest level is the half hour or longer runs on a shadow: 48 a day. Ten-minute and five-second ticks
keep their preflight, their marks and the promotion of a marked one. The level is one constant, and is the maintainer's
choice of 2026-12-13 (ADR 0048). No measurement changes it, in either direction.

S1 measures the cost on every staged save in Release and makes the copy cheaper. The goal: a steady day stays under the
soft target of 0.6 s, costs at most 25 ms more than today and allocates at most 32 MB, twice what Rosigma allocates
today. S1 records it in the [performance targets](../performance-targets.md). The order of the measures, each taken only
as far as the goal needs:

1. The shadow's parts are moved into the campaign at adoption, not captured and restored a second time (nobody uses the
   shadow afterwards). A capability has only `Restore` and `Transient` today, so it registers a third operation, which
   takes its whole state over from the shadow's instance. It replaces both at adoption, and with them the step that puts
   the crafts' live destinations back after `Restore` normalized them. The bases still get their own craft lists.
2. A snapshot that was just captured is restored without the checks that are meant for files.
3. A capability that a tick cannot change is shared and not copied.

If the goal is still missed, the number is recorded with its reason, as the targets ask, and the branch goes on.

*S1 (2026-12-31):* the first measure met the goal, so the second and third are not taken
([numbers](../performance-baselines.md#promoted-ticks-by-level-phase-8-branch-6-s1-2026-12-31)).

### The shape of a promoted tick

1. The real campaign checks only what holds the clock: the monthly report, event windows, the containment decision, open
   interceptions, the battle, landings and destroyed crafts (`CampaignPreflightOrder` 110 to 125). These read the
   present state. One of them charges a budget until S5 (`DestroyedCraftReason`, through `CraftRemoval.PlanReason`): a
   mark from these orders is ignored, as the tick is promoted anyway and the shadow checks again.
2. A shadow is made and runs the levels from the highest down to the half hour, in the reference's order.
3. The **short check** runs on the shadow's state as it now is, then the ten-minute and five-second handlers. It is
   exactly the preflight that a direct ten-minute tick has. As it sees what the longer levels really did, it needs no
   forecast of them.
4. The validators run and the campaign adopts the shadow (ADR 0035, "Adoption").

So there is one check with two callers: the real campaign before a direct short tick, and the shadow after its half-hour
level. ADR 0035 does the second already when an event's payload is due (`Restage` with `TenMinutes`).

`UnsupportedTickException`, `InvalidDataException` and `OverflowException` refuse the tick before it, with the campaign
untouched and the random source put back. Any other exception is a defect and reaches the host.

*S2:* this holds from the shadow's first preflight to the validators, where rules and saves are judged. The three are defects too
in the copy, which restores what the campaign has just captured, in the first preflight of a tick that only a mark promoted, as
the campaign passed the same one, and in the adoption. An overflow of plain checked arithmetic is refused with a sentence of
the port's that names the tick.

**On the way there** nothing is unchecked. From S2 on every longer tick is promoted, and the shadow still runs the old
preflight at the tick's start and the rechecks after the month and after an event's payload. They go in S11, once no
forecast of a longer level is left for them to run.

### A forecast is deleted with a reason for each of its sentences

The forecasts go family by family, the readers before what they read (S4 to S10). For each refusal sentence that a slice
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
is not deleted. The guards known now are in the
[status record](../strategic-promotion-status.md#s0--planning-2026-12-31).

A method that the short check calls too is reduced to what it needs below the half hour, not deleted. Tests that assert
an outcome stay as they are; only those of budgets, marks and limits change or go.

### Budgets belong to the short check alone

ADR 0048's part 1 holds for the short check as it is: a budget that a direct short tick exhausts marks it, and the
promoted tick's short check runs with its budgets lifted to the ceiling (`ForecastLimits.Unbudgeted`). So
`Unbudgeted`, `WorkBoundDivisor`, `BudgetMarkReasons` and the fixture's work bounds stay, with fewer budgets in them.

Three proofs are kept for callers that are no tick: the debriefing's of a research grant and of an event's ad hoc
missions, and the interception's of a new operation base (all below). Nothing promotes these callers, so their bounds
are literals, which neither the divisor nor the lifting changes, and past them the command is refused. The sentences
that only they can still return leave `BudgetMarkReasons`.

Execution charges no budget. Today some handlers compare with one: `ProjectHunting` without the fuel forecast,
`EvolvedRace`, `CraftRemoval.PlanReason`, and the three schedulers with `ScriptCountBudget`. Those comparisons go. Where
a loop needs a bound to end, it keeps a literal one that is no budget, as `EvolvedRace` does with its 100 transitions.

### Commands that run a longer level use a shadow too

`EnterCampaignWorld` starts the first month's missions, arcs and events on the real campaign, after the same forecasts
that the month's tick asks for. It runs on a shadow that the campaign adopts, by the same helper as a promoted tick: a
refusal blocks the command and changes nothing. The internal seams that tests use (`ScheduleMonthlyWorldArcs`,
`-Missions`, `-Events`, `ScheduleAdhocWorldMissions` and `AdvanceMonthlyWorldAlienBases`) go the same way. Then the
reasons of the month's scheduling have no reader left and go with S8, but for the proof of mission scripts:

### The debriefing keeps its proof of an event's ad hoc missions

A mission may end with an event, whose payload may start missions by ad hoc scripts (`CampaignState.SpawnInstantEvent`).
It runs on the real campaign, after the debriefing changed it. `InstantEventReason` tries it on a shadow before that,
but one run sees one outcome, and the stream has moved by the time of the real one: another draw could throw in a
debriefing that is half done. So `MissionScriptReason`, which looks at every choice, stays with `SiteScriptReason` and
`ReserveOperationBaseCreation`, without what only the month gave it (runs, markers and births of the scripts before it).

- `InstantEventReason` asks for it, on its shadow. The real run and a tick's payload do not ask: the first was proved,
  the second runs on a shadow, where execution itself refuses.
- Its bounds are the literals of today: 100,000,000 steps (1,000,000 with the fixtures' bounds) and 4,096 scripts.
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
So `MissionResearchForecast` stays for this caller and for `CampaignMissionResearch.Grant`, without what only a tick
gave it (the research, births and removals before it, sequences of grants). Its bound is a literal of 1,000,000,000
steps, which is what the lifted budget allows today, and `RunUnbudgeted` goes. All that add to the same count compare
with that literal: the forecast, the choice of the free topic that it hands its bound to, and
`ICampaignMissionResearchInterruption.ValidationReason`, which reads `ForecastLimits.Work` by itself and would otherwise
refuse at 1,000,000 a grant that is taken today. (`ScoreBounds` gets the count too, but returns at once below an hour;
the call goes.) A grant that fails in a tick throws `UnsupportedTickException`.

### The test switch and the staged mode

S1 adds a test switch (an `AsyncLocal`) for the level from which ticks are promoted: the half hour, ten minutes, five
seconds; S2 adds the level "none". The game never sets it.

- **None** runs longer ticks directly on the real campaign, with the same handlers and the same short check after the
  half-hour level. It promotes nothing: marks are ignored and the budgets lifted, as on a shadow, or Rosigma's half-hour
  ticks, which are all marked, would promote themselves and a plain budget would stop the control. It is the control:
  without it, both sides of every comparison would run on a shadow, and state that the copy lacks would be lost in both.
  The private saves' days are compared with it, final snapshots and events included, from S3 to the end of the branch.
- **Five seconds** is the new meaning of `OXCE_VERIFY_STAGING=1` (S3): it promotes the ten-minute and five-second ticks
  too, every one in the fixtures' tests and a part of them on the private saves.

A new shadow's snapshot is compared with the original's in test runs. Today only the stage points do so, which a
promoted tick skips, so the comparison moves into the promotion in S2, the slice that makes a copy the rule. As every
longer tick then has a shadow, an ordinary run compares the first shadows of each campaign only (two, S2), or the suite would
become slow; the staged mode compares every one.

*S3:* on the private saves the staged mode promotes every ten-minute tick and each 97th five-second one, 177 a day. The mode is a
default of the two switches (the level, the shadows compared), so a test that sets one itself keeps it. The shadow that was
thrown away after its rechecks went with the mode's old meaning, and a stage point needs a level from which every tick is promoted.

### A newborn UFO is what the reference makes of it

The three cases that ADR 0045 (S15f) left are played by the ordinary spawn, with no path of their own.

**Born crashed.** On the ground with a damage capacity of 0 or less, `Ufo::setAltitude` gives `CRASHED`, since
`isDestroyed` is `0 >= 0`. An ordinary wave gives the ship its ground timer; the supply and retaliation branches of
`spawnUfo` set none, so it has 0 seconds. When it goes:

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
a distance with a negative step. The port computes the same value, in one function for all five callers: the product in
unsigned 64 bits, divided by 100, the low 32 bits taken as an `int`. This also plays the quotient outside `int` that the
port refuses today, as the reference cuts it. A hunting or escorting UFO's speed is set without that function, from the
maximum alone. A negative maximum (a race bonus) gives the small negative number, and the ship flies away from its
target. Where only the trajectory's percentage is negative, the maximum is positive and the ship hunts and escorts as
any other; a hunter whose rule has no `huntSpeed` keeps the speed it had. The checks that refuse a negative maximum go;
all of them are in the short check or shared with it (the [status
record](../strategic-promotion-status.md#s0--planning-2026-12-31) names them).

**Off the globe.** `Target::setLatitude` folds once, so such a ship's latitude leaves [-π/2, π/2] in the reference, and
the save keeps it so. No region or country contains it then (`RuleRegion::insideRegion`, `RuleCountry::insideCountry`):
the ship scores no activity. By the formulas the latitude is in range in about 1% of the steps, so the reference scores
such a ship about once in two days, and a port that only folded would score it in nearly every half hour, for as long as
the ship lives. That would move the monthly rating, so the port keeps what the reference has:

- `UfoSnapshot` gets the **raw point**, the reference's longitude and latitude; null while the ship is on the globe, and
  for every ship that never left it. `Position` is always that point folded onto the globe, as often as needed: the same
  point of the sphere. A mark alone would not do, as whether the next step ends in range depends on the raw latitude.
- A step, its speeds and the direction are computed from the raw point with the reference's one fold, and `Position`
  from the result. A UFO that arrives at another UFO takes over its raw point.
- Every lookup of a region or a country for a UFO finds none while there is a raw point: activity by the half hour, at
  landing and lifting and by a dogfight, and the short check's forecast of the same. All else (distance, radar, land,
  drawing) uses `Position`, as it is periodic in the reference.
- **Saves.** The reference writes the raw numbers as `lon` and `lat`, and the port writes the same. The port's loader
  refuses them today. It takes them for a UFO, keeps them as the raw point and folds, so a game goes on after a load as
  without one, and a save of the reference's loads. A `dest` that names such a UFO is read folded; a craft's position
  stays as the save has it, as today. A raw latitude past 10^12, or one that is not finite, is refused as damaged: the
  fastest ship (868 radians a step) would need 180 years in one direction to get there.
- *Difference:* the port hands no raw point to a craft. One that catches such a ship (a hunter, whose speed is positive)
  stands at the folded point, and its loss or its battle counts for the region there, where the reference finds none.

**The length of a step.** The longitude's step is divided by the cosine of the new latitude, so near a pole it is as
large as 10^21. `WorldPosition` throws above its `CoordinateLimit` (1,000,000), which such a ship passes about once a
day, in the five-second move on the real campaign. The step of a UFO therefore does not use the limit: up to it the wrap
is the reference's loop, as today, and beyond it a remainder by 2π, which any finite number has. The cosine of a
`double` is never 0, and a direction that is no number gives a step of 0, as in the reference, so every step is finite.
The limit stays for numbers from rules and saves.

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
  among the rules made so far. The port's loader refuses both today and is corrected.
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

BA7 names four things. They stay, and S15 records them in ADR 0038:

- the next stage, which is made twice (41 ms on Cydonia, once a mission), and the briefing's crash check and primed
  spawns: the reference throws where the port refuses, and scripts of the creation write to the campaign, so the trial
  cannot simply be kept as the real one;
- the debriefing's shadows of the campaign, for an event and for the grant after a lost first base;
- the rule that every write from the battle to the campaign asks `IsTrialCopy` first. A test holds that a trial changes
  nothing of the campaign, by its snapshot, on the battles and scripts it plays.

### The tests' process-wide switches

TD8: `GameplayVerification.Enable` sets static switches. They are set once, before any test, and never changed; S15
names this in `AGENTS.md` as the one exception to the rule on test switches.

## Proposed to the maintainer: ten-minute ticks too

**Not decided. The branch is planned, built and accepted without it, and no measurement stands for a yes.**

*What:* the constant becomes ten minutes, so 144 ticks a day run on a shadow in place of 48, and only the five-second
level keeps a preflight.

*Why:* the short check keeps about 3,300 lines, and about 2,000 of them only prove what a ten-minute tick does:
alien bases that hunt, the waves of the missions they start with their newborn hunters, leaders and escorts, fuel, base
detection and new targets. These rules stay written twice, so a change to a wave is made in the handler and in its
forecast. Gameplay would be the same: the same handlers, order and random draws; only a tick that is refused today and
can be played would differ.

*What it would cost:* by the record above at most about 48 MB and 190 ms a day for Rosigma with today's copy, less with
S1's. S1 measured it, for this proposal alone
([numbers](../performance-baselines.md#promoted-ticks-by-level-phase-8-branch-6-s1-2026-12-31)): a steady day takes 25 to 67 ms and
allocates 23 to 34 MB, which is 15 to 35 ms and 16 to 26 MB more than today, and 8 to 35 ms and 15 to 21 MB more
than from the half hour. That is far under the 0.6 s of a day; on Rosigma it passes the 32 MB of the half hour's goal by
up to 2.3 MB, with the first measure alone. The numbers keep the preflight that a direct tick has beside the shadow's, which
a yes would remove.

*What it would change:* two or three slices more, after S11 and with nothing of S1 to S11 undone: hunting, fuel and
detection; the waves with `CampaignWorldNewborn*`, `CampaignWorldNewLeader*`, `CampaignWorldGeneratedWaves` and the
rest of `CampaignWorldMissions`' preflight; `CampaignWorldAlienBaseHunting` and what hunting alone needs of
`CampaignWorldObjectiveBases`, `CampaignWorldSiteSpawning` and `CampaignWorldInfiltration`.

## Consequences

- A strategic rule that runs only in a half-hour or longer tick is written once, on the execution path. One that a
  ten-minute or five-second tick can reach still needs its forecast there.
- A tick that was refused may now be played, and a refused one may name another reason: execution words it, or meets
  another cause first. The refusal inventory is made again in every slice that deletes a sentence.
- Nothing else in a campaign's history changes: the shadow draws from the same source in the same order as the direct
  tick did.
- Every capability's state must be in its snapshot or in its `Transient` copy, on every game day and not only on marked
  ticks. An omission shows as a wrong game, so the staged mode runs at each slice's validation.
- A longer tick costs a copy whether or not it changes anything. `CampaignTimeProfile` records the shadow, its handlers
  and the adoption, so the cost can be seen.

## Alternatives

- **Keep the forecasts and promote only marked ticks, as today.** The double writing stays (audit, ST3).
- **Run the longer levels directly and let a failure stop the campaign.** Cheapest, but a refused tick would leave a
  half-changed campaign (ADR 0035, "no rollback").
- **An undo journal.** Rejected in ADR 0038: every place of a change would need a record.
- **A small negative speed for a newborn UFO, or none.** Neater, but a third behaviour that no build of the reference
  has.
