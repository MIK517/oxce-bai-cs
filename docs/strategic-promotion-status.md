# Strategic promotion status

Phase 8 branch 6 (`claude/strategic-promotion`), from `main` after PR #104 (`dc08b5ec`). Plan: [Phase 8 branch
6](phase-8-plan.md#branch-6--strategic-promotion). Decisions: [ADR
0058](decisions/0058-longer-ticks-on-a-shadow.md) (this branch's own),
[ADR 0048](decisions/0048-forecast-budgets-and-promotion.md) part 2,
[ADR 0035](decisions/0035-staged-ticks-on-a-shadow-copy.md) (the shadow);
[ADR 0045](decisions/0045-battle-script-intentional-differences.md) (S15f) for the newborn UFO,
[ADR 0038](decisions/0038-battle-aggregate.md) for the trial copies.

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-31): the slices, ADR 0058, this record |
| S1 the measurement, the profile, a cheaper copy | Done (2026-12-31): the goal is met by the first measure |
| S2 every half-hour and longer tick promoted | Done (2026-12-31) |
| S3 the staged mode, the days against direct runs | Done (2026-12-31) |
| S3b replanning: the level decided anew | Done (2026-12-31): documents only |
| S4 the defects of today in a five-second tick, with the test of the events of S5 | Done (2026-12-31) |
| S5 ten-minute ticks promoted, five-second ones by a test of their events | Done (2026-12-31) |
| S6 the forecasts of mission sites | Done (2026-12-31) |
| S7 the forecasts of newborn ships and of a base's hunting | Done (2026-12-31) |
| S8 the forecasts of saved missions' waves and of alien bases | Done (2026-12-31) |
| S9 the forecasts of the UFOs' half hour, movement and events | Done (2026-12-31) |
| S10 the forecasts of hunting, crafts and fuel | Done (2027-01-01) |
| S11 the month and the entry into the world | Done (2027-01-01) |
| S12 the forecasts of production, transfers and servicing | Done (2027-01-01) |
| S13 the forecasts of research | Done (2027-01-01) |
| S14 what is left made plain | Done (2027-01-01) |
| S14b dismantling and building over facilities as in the reference | Done (2027-01-01) |
| S15 the newborn UFO of the reference, and a craft that only a save sends off | Done (2027-01-01) |
| S16 manufacture shortcuts | Done (2027-01-01) |
| S17 the memorial soldier's transformation, the starting base's flags | Done (2027-01-01) |
| S18 BA7, TD8, acceptance | Done (2027-01-01) |
| S19a branch audit: what a copy refuses | Done (2027-01-01) |
| S19b branch audit: the other findings | Done (2027-01-01) |
| S20 the findings of the independent reviews | Done (2027-01-02) |
| S20b the findings of the review of S20 | Done (2027-01-02) |

## S0 — Planning (2026-12-31)

The scope of each slice is in the [plan](phase-8-plan.md#branch-6--strategic-promotion), the decisions in
[ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md). Nothing was built, run or measured for this slice but scans of
the source by text. [S3b](#s3b--replanning-2026-12-31) replaces the sizes, the order, the table of the forecasts and the
list of the guards below, and numbers the slices anew from S4 on; S0 to S3 keep the old numbers.

**Sizes.** Estimates in lines of source and tests together. "Changed" is what is added or edited, and is what the limit
of about 1,200 is for. "Deleted" is methods, files and tests that go whole; it costs a reviewer little by itself, but
each sentence deleted with them needs its reason (ADR 0058).

| Slice | Changed | Deleted | Slice | Changed | Deleted |
|---|---|---|---|---|---|
| S1 | 950 | 50 | S9 | 1,000 | 1,500 |
| S2 | 1,200 | 150 | S10 | 1,000 | 1,300 |
| S3 | 750 | 250 | S11 | 850 | 600 |
| S4 | 1,000 | 1,100 | S12 | 450 | 2,000 |
| S5 | 1,000 | 600 | S13 | 700 | – |
| S6 | 1,000 | 800 | S14 | 950 | – |
| S7 | 900 | 500 | S15 | 900 | 50 |
| S8 | 1,150 | 450 | S16 | by its findings | |

The tests are most of what S4 to S10 change. Assertions of a refused tick or command in the strategic tests, by the
names of their files: hunting and crafts 234, research 112, waves and missions 92, production and transfers 79, sites
73, bases 51, detection, events and the month 41. Many of hunting's are of ten-minute ticks and stay.
`AssertTimePromoted` (26 uses) asserts that its control tick is not promoted, which S2 changes, and 18 test files name
`ForecastLimits` or the work bounds.

If a slice grows, its last piece becomes the next part: in S1 the sharing of what a tick cannot change, in S2 the
switch's level "none", in S8 the internal scheduling commands, in S9 servicing and transfers, in S10 the counters, in
S12 the negative speed with the ship off the globe (refused until then). A slice that finds many sentences whose check
must move (ADR 0058, "Moved") is cut by family, never by leaving a sentence without its reason.

**Order.** S2 needs S1's switch, S3 needs S2, and S4 to S11 need S3, whose comparison is their proof. The world's
forecasts read those of production and research (stocks, the day's topics, crafts made and lost), so the readers go
first: S4 to S8 before S9 and S10. Where a forecast that stays for now reads, for a longer tick, what a slice deletes,
the slice deletes that part of the reader too, so that nothing refuses a tick for what it can no longer see. S12 comes
after S11, so that the newborn's rules are written once where only a longer tick needs them. S13 and S14 need nothing of
the others and may move forward if a measurement has to wait. S15 needs all.

**Where the forecasts are.** By a scan of the call graph by text, about 7,300 lines are in methods that only preflights
reach. About 4,000 serve the half hour and longer alone: 3,000 in methods that only those levels reach, the rest in
branches of others (estimated by reading). The scan misses the reasons of the month's scheduling, which a command
reaches too.

| Slice | Goes, about | Main files | Stays for the short check |
|---|---|---|---|
| S4 | 750 | `CampaignWorldSiteResearch` (490), `CampaignWorldSites` (150), `MissionResearchForecast` (90) | `CampaignWorldSiteSpawning` (220), `CampaignWorldUfoSites` (100), `CampaignWorldUfoSiteFollowers` |
| S5 | 250 | `CampaignWorldHuntingInputs` (170), `CampaignWorldHuntingCrafts` (60) | the rest of `CampaignWorldHuntingCrafts` (150), `CampaignWorldHunting` (125), `CampaignWorldFlightFuel` (100), `CampaignWorldPursuit`, `CampaignWorldCraftLosses`, `CampaignWorldBaseDetection` |
| S6 | 500 | `CampaignWorldAlienBaseCleanup` (210), `CampaignWorldAlienBaseGeneration` (90), `CampaignWorldMissionInterruption` (65) | `CampaignWorldMissions` (590), `CampaignWorldObjectiveBases` (260), `CampaignWorldAlienBaseHunting` (180), the newborn hunters, leaders and escorts (475, of which the 163 of `CampaignWorldNewLeaderFlight` and `CampaignWorldConditionalLeaderFlight` go after all: S2, "What the tests of budgets say now"), `CampaignWorldGeneratedWaves` (115), `CampaignWorldInfiltration` (110) |
| S7 | 350 | `CampaignWorldDetection`, `CampaignWorldEvents` (70), `CampaignWorldDetectionScripts` | about 150 of `CampaignWorldDetection`, `CampaignWorldUfos` (230) |
| S8 | 350, not in the scan | `CampaignWorldAlienBaseMonthly`, `CampaignWorldArcScripts`, `CampaignWorldEventScripts`, `CampaignWorldScheduling`, the month's parts of `CampaignWorldMissionScripts` | nothing for the short check; for the debriefing's events `MissionScriptReason` (350) and `CampaignWorldSiteScripts` (65), for them and the interception command `CampaignWorldOperationBaseCreation` (110) |
| S9 | 1,150 | `CampaignProductionStockForecast` (390), `CampaignProductionForecast`, the preflight parts of `CampaignProductionCraftPreflight` (150; `ProducedCraftLogistics` is execution's and stays), `CampaignProductionSoldierPreflight` (100) | identity scans of `CampaignWorldProductionCounters` |
| S10 | 1,000 | `CampaignResearchStockForecast` (330), `CampaignResearchStockAlternatives` (210), `CampaignResearchProduction` (190), `CampaignResearchCounterPreflight` (100) | `CampaignCustomCounters`' `BeforeWorldCreation` |

**Execution's guards that throw `InvalidOperationException`** behind a forecast, to become refusals where the forecast
goes (ADR 0058, "A guard made a refusal"); each slice looks for more:

- S4: `CampaignMissionResearch.Grant`.
- S6: the searches past their finite bound in `WorldInfiltration`, `WorldObjectiveBaseSpawn` and
  `WorldOperationBaseSpawn`.
- S7: `CampaignWorldEvents.Schedule` (timer, capacity); the "not preflighted" providers in
  `CampaignWorldDetectionBindings`, `CampaignWorldDetectionUnitStats`, `WorldDetectionArmorLinks`,
  `WorldDetectionItemQueries`, `WorldDetectionRuleQueries`, `WorldDetectionTextQueries` and `CampaignTimeScriptValues`.
- S8: the month handler of `CampaignWorldScheduling`, `CampaignWorldAlienBaseMonthly` (the evolved race), the lost
  candidates in `WorldMissionSiteSelection`.
- S9: the arrival's provider in `CampaignLogistics`, `CampaignPriceScripts`.
- S10: `CampaignResearchDiary`'s capacity.

Those of an invalid result of the random source stay defects.

**ADR 0048's conditions, checked:**

- *The measurement:* not made here, as this slice builds nothing. It is S1, with a goal (ADR 0058).
- *Execution and the pass:* by the scan, only the helpers that hunting shares with its preflight read the pass while
  handlers run. S5 takes them apart.
- *The staged mode and the oracles:* run at every slice from S2 on. S2 moves the snapshot comparison into the promotion,
  as it lives in the stage points today, which a promoted tick skips.
- *ADR 0035's "Forecasts kept":* S11 rewrites it.

**Found in the code while planning**, for the slices named:

- A promoted tick copies the campaign twice: `CreateShadow` captures and restores with every check, and `AdoptFrom`
  captures the shadow and restores its capabilities again (S1).
- `EnterCampaignWorld` runs the month's scheduling on the real campaign behind the same reasons as the month's tick
  (S8).
- `CampaignReadinessQueries` asks `PreflightServicing` (S9). The debriefing asks `CampaignCustomCounters.CapacityReason`
  and the forecast of a research grant (S4, S10).
- Execution compares its work with budgets: `ProjectHunting` and `CraftRemoval.PlanReason` (S5), `EvolvedRace` and the
  schedulers' `ScriptCountBudget` (S8).
- `ManufactureShortcutRule` is loaded and checked, but nothing makes a manufacture rule of it. `ValidateShortcuts`
  reports a `startFrom` or an entry of `breakDownItems` that names another shortcut as missing; the reference takes one
  whose name sorts before (S13).
- `CampaignTransformations` puts the rank to rookie whenever the destination type does not allow promotion. The
  reference does so only when the type changes (`Soldier.cpp:1786-1818`); whether a soldier can have a rank there
  otherwise is to be checked (S14).
- `inBattlescape` and `retaliationTarget` of the starting base are read by the save's loader and named by a warning in
  the rules (`RuntimeRuleLinker`, `DeferStartingBaseKey`) (S14).
- `WorldUfoShields` refuses a negative capacity, and gives a new ship its capacity without `setShield`'s clamp (S12).
- A negative maximum speed is refused by the short check in `CampaignWorldHunting`, `CampaignWorldUfos` (`TryUfoLiftSpeed`,
  which execution uses too), `CampaignWorldMissions` (`NewEscortSpawnReason`), `CampaignWorldNewbornHunting` (twice) and
  `CampaignWorldNewLeaderPursuit`, and from the half hour on only, so gone with S6, in `CampaignWorldNewLeaderFlight` and
  `CampaignWorldConditionalLeaderFlight`; the last also refuses a negative speed (S12).
- `ValidatePosition` in `CampaignWorld` refuses a save whose UFO is off the globe, which the reference writes (S12).
- The payload of a debriefing's event runs on the real campaign, and its ad hoc scripts ask `MissionScriptReason` (S8).

**The audit** (5 High, 9 Medium, 6 Low) changed the plan before it was built. The level is the maintainer's half hour,
and ten minutes only a proposal (M4, L5); each slice names what the short ticks still need (H1), its guards (H2) and
every file (M3, L1); the entry into the world runs on a shadow (H3); execution charges no budget and the short check
keeps its own as they are (H4); a newborn's negative speed is the 64-bit build's (H5), and a ship born crashed without
seconds is gone in the same half hour (L6); the rechecks stay until S11 (M1); the debriefing keeps its proof (M2); a
direct run stays as the control (M5); the debriefing's shadows and `IsTrialCopy` belong to BA7 (M6); `breakDownItems`
and equal list orders (M7); the tests are counted and S2 is cut in two (M8); S3 updates the texts on the staged mode
(M9); the consequences, the goal's place and the width of the lines (L2, L3, L4).

**The second audit**, of the plan so changed (2 High, 6 Medium, 9 Low), changed it again. The proof of mission scripts
stays for the debriefing's events (H1) and that of a new operation base for the interception too (M1), both by literal
bounds, as does all that counts with the proof of a grant (M2); a negative speed's step passes the coordinate limit
(H2), and the ship keeps the reference's raw point, so that it scores as rarely as there (M3); a ship born crashed
without seconds is gone in the tick of its birth, also in a ten-minute one, which corrects the first audit's L6 (M4);
the headroom assertion and the snapshot comparison change in S2 (M5, M6). The Low ones: hunting with a negative
percentage (L1), the refusals of a negative maximum (L2), no long path in a test (L3), the refund's ten-minute form
(L4), `ProducedCraftLogistics` (L5), the mark of order 125 (L6), what "none" ignores (L7), how a capability hands its
state over (L8), a shortcut without time (L9). S2, S8 and S12 grew by it; S8 deletes less.

**Open, and stopping nothing:** whether ten-minute ticks are promoted too is the maintainer's to say. They left it to the
branch, which decided in [S3b](#s3b--replanning-2026-12-31).

## S1 — The measurement, the profile and a cheaper copy (2026-12-31)

**The switch.** `CampaignState.PromotedFrom` (an `AsyncLocal`, null in the game) is the level from which every tick is
promoted, read once for each command that advances the time. A tick below it still promotes itself by a mark.

**The copy.** Measure 1 of ADR 0058: each capability with state registers an `Adopt` that takes its whole state over
from the shadow's instance, in place of a second capture and restore. One that has state and no `Adopt` does not
install. `StrategicAdoptionTests` holds that nothing is forgotten: every field of `CampaignState` and `CampaignWorld` is
named as in a snapshot, as live state that no snapshot holds, or as the campaign's own; every part of a snapshot and
every live field differs before the adoption and is equal after it. The number of the last containment decision was not copied to a shadow before; it is now. Measures 2 (a
restore without the checks for files) and 3 (sharing) are not taken, as the goal does not need them.

**The numbers** are in the [baselines](performance-baselines.md#promoted-ticks-by-level-phase-8-branch-6-s1-2026-12-31),
the goal in the [targets](performance-targets.md#initial-budgets), and the ten minutes' in ADR 0058's proposal: from the
half hour a steady day costs at most 11 ms more than today and allocates at most 13.1 MB. Every level ends each save's
days in the same state. A promoted tick is preflighted on the campaign and on the shadow; S2 takes the first away.

**Found and mended: a shot down UFO stopped every promoted tick.** It loses its destination in the dogfight
(`DogfightState.cpp:1171`, `:1263`), as does one that attacked a base (`GeoscapeState.cpp:1078`), and `CampaignWorld.Validate`
refused a shadow with "A UFO must have a destination.", since only a base's attacker with its window open was let through.
In a mod whose half-hour ticks are all marked (Rosigma) the clock therefore stood still from the first crash site until a
reload, which gives the UFO a destination again. Crashed and destroyed UFOs may lack one now; the sentence stays for the rest. A run of all
strategic tests with every tick from the half hour promoted showed it; its other failures were counts of promoted ticks,
of profile calls and of allocation, which S2 meets again where it changes the default.

## S2 — Every half-hour and longer tick promoted (2026-12-31)

**The level** is the constant `CampaignState.PromotionLevel`, the half hour. `TimeEffects.Preflight` asks the campaign only
for what holds the clock (`CampaignHandlerTable.ClockPreflight`, orders 110 to 125), where a mark is ignored and not counted.
`Promote` then does the rest on the shadow: the old preflight at the start, the levels from the highest down, the month's
recheck, the **short check** once after the half hour (it is the recheck after an event's payload too), the validators and
the adoption. A refusal by any of them is the tick's; for a tick that only a mark promoted, a shadow that refuses at its
start is still a defect, as its whole preflight passed on the campaign. From the shadow's first preflight to the validators
`UnsupportedTickException`, `InvalidDataException` and `OverflowException` refuse the tick; those of the shadow's preflights
stopped the campaign as a defect before. They stay defects in three places, where no rule or save is judged: in the copy, which
restores what the campaign has just captured; in the first preflight of a tick that only a mark promoted; and in the adoption.
A defect stops the campaign until a load, as before S2. Six tests with broken rules (an endless chain of waves, weights past the range, a missing
texture or zone area) expected that exception and expect the refusal now, by `StrategicWorldTestSupport.AssertTimeRefused`.

**An overflow** of checked arithmetic says only that an operation overflowed. The refusal now says that a number computed in the
month's (day's, hour's, half hour's) tick exceeds the supported range (`CampaignState.InputRefusal`, which the month's scheduling and
the entry into the world use too); an overflow with a sentence of its own is a `SupportedRangeException` and keeps it. The months
and days passed are counted with a check: a wrapped count failed the validators with an exception that refuses nothing. The
reference's signed overflow is undefined.

**The order of the levels** is `GeoscapeState::timeAdvance`'s (`GeoscapeState.cpp:895-921`): each trigger falls through to all
shorter ones, and `_pause` is only read between ticks. `StrategicLongerTickTests` holds the sequence of levels and checks for a
month, a half hour and ten minutes.

**The level "none"** (`CampaignState.NeverPromoted`) runs the same steps on the campaign itself, marks ignored and budgets
lifted for the whole command. A refusal after the longer levels stops the campaign, as nothing can be put back. The tests use it
as the control of the copy (`StrategicWorldTestSupport.Direct`): `AssertTimePromoted`, `AssertTimeBlocked` on a budget and
`AssertShadowPlaysLikeThePlainTick` now compare whole states with it, where they compared with an unmarked tick or some of the
stores, and so do the tests of the adoption, events, interceptions, budgets, staged ticks and the time profile that need a control.
`StrategicPromotionTests` keeps its unmarked ten-minute tick, which runs directly by itself.

**The comparison of a new shadow** is in `CampaignState.VerifyNewShadow`: the first two of each campaign, all in the staged mode.

**What the tests of budgets say now.** A longer tick meets no budget, however small, since its forecasts run on the shadow
alone. `AssertBudgetMarked` therefore asks for the mark only below the half hour; above, that none is counted and that the tick
ends as a direct one does. `StrategicForecastBudgetTests` and `StrategicPromotionTests` moved their marks to ten-minute ticks.

Seventeen budgets were then met by no test's tick. The ten that a short tick can still meet have a ten-minute case each.
Nine have a divided budget, beside the same tick with the whole one, in
`ATenMinuteTickPastABudgetIsPromotedAndPlaysLikeADirectOne` (of the class `StrategicWorldAlienBaseGenerationTests`, in the
file `StrategicWorldShortTickBudgetTests.cs`: land selection, spawn geometry, activity, escort selection, base objectives,
infiltration, direct sites and retargeting with generated missions, by a mission that a base's hunting starts; and craft
removal, by a destroyed craft). The tenth, `UfoWaypointLandSelectionWork`, is met whole by a UFO's ordinary arrival over
5,000 polygons, in `StrategicWorldConditionalLeaderLandSelectionTests`, with no tick within it beside. The other seven are
charged from the half hour on only and go with their forecasts: `MissionSiteDespawnChecksWork` (S4),
`BaseObjectivePatrolDiscoveryWork` (S6), `CraftProductionWork`, `SoldierProductionWork` and `ArrivalItemReuseWork` (S9),
`ResearchDiaryForecastsWork` and `ResearchScoreForecastsWork` (S10). `ForecastNewLeaderFlight`, the one caller of
`CampaignWorldConditionalLeaderFlight`, returns below the half hour, and the only other method of its file serves these two,
so neither `CampaignWorldNewLeaderFlight` nor `CampaignWorldConditionalLeaderFlight` stays for the short check as S0's table
has it (S6).

**One tick earlier.** What the longer levels leave and the next tick's preflight would refuse is now refused by the short
check, in the same tick. One test showed it: a docked craft whose saved position is outside the globe's range, which the half
hour launches. The clock stopped one tick after the launch, and stops before it now. The reference flies such a craft
(`Target::load` does not normalize, and the first step's `setLongitude` brings it back). S12, which handles positions off the
globe, plays it so.

**A sentence of another subject.** Weights past the range in a mission site's texture or in its despawn events are refused as "Alien base
mission weights exceed the supported range.", since `WorldAlienMissionGeneration.Total` words it for all its callers. S4 gives those
of the mission sites their own.

**The days** were measured again in Release with nothing else running ([numbers](performance-baselines.md#every-half-hour-and-longer-tick-promoted-phase-8-branch-6-s2-2026-12-31)): 15 to
36 ms and 7.9 to 13.0 MB for a steady day, at most 20 ms more than with no copy at all. Six of the eleven saves no longer meet
a budget, even with every one divided by 10,000, so `PrivateStrategicOneDayTests` records the headroom only of a save that does;
that a marked ten-minute tick is counted and promoted is held by `StrategicForecastBudgetTests` and `StrategicPromotionTests`.

## S3 — The staged mode, and the days against direct runs (2026-12-31)

**The mode.** `OXCE_VERIFY_STAGING=1` (`CampaignState.StageEveryTick`) now sets two defaults: ticks are promoted from five
seconds on (`PromotedFrom`), and every new shadow is compared with its campaign (`ComparedShadows`). A level that a test
sets goes before it. On the fixtures every tick is promoted. On a real mod (`CampaignWorld.ProductionWorkBounds`, which
every class of the private saves that plays time sets) every ten-minute tick is, and of the shorter ones each 97th of the
day, 177 a day (`FiveSecondShare`): a prime number, so that they fall at every place between two ten-minute ticks.

**What went.** The discarded shadow: `PreflightStages` in the dispatcher and in `TimeEffects`, `StagedTicksOnThisThread`,
`_stagedSnapshots`, `_budgetAtStage` and `ForecastLimits.StageBudgetMarks`. No tick of the game had one since S2. A stage point
below the half hour is refused at registration now, since nothing could put the campaign back after a recheck there; only tests
had one. Three cases that only a discarded shadow could have went with it: a refusal at a ten-minute stage point, a budget found
there and an unproven mark found there. A mark that a longer tick's recheck finds leaves the tick promoted, which was so and has a
test now; the refusal at a recheck is tested at the half hour.

**Tests of the short tick itself.** A tick promoted by its level meets no budget, counts no mark and refuses what a direct
tick has as a defect, so `StrategicForecastBudgetTests`, `StrategicPromotionTests` and `StrategicLongerTickTests` turn the
mode off for the class, others for the test; `AssertBudgetMarked` and `AssertTimePromoted` ask `PromotedFrom` where they
asked the constant. The mode's first run over the suite failed 33 tests, all of this kind: marks and budgets, numbers of
promoted ticks, bounds on a short tick's allocation, a defect that a shadow makes a refusal, and one comparison of a craft's
collections by reference. None was a difference of state.

**The private saves against the level "none"**, events in their order (`StrategicWorldTestSupport.Described`) and final
states: the three days of `PrivateStrategicOneDayTests` at each level, and in `PrivateStrategicWorldTests` both long
horizons (to the first stop, and 40 days with every window answered) and the three months with a reload at each report,
where the control is reloaded from the same save. The states are compared with every list in its order, which xUnit's
equivalence ignores (`StrategicWorldTestSupport.AssertSameState`). Every save agrees in ordinary runs, and those of
`PrivateStrategicWorldTests` in the staged mode too. `PrivateStrategicOneDayTests` sets its own levels and compares no new
shadow, as it measures, so the mode changes nothing there: its shortest promoted ticks are of ten minutes in either.

**The comparison of a new shadow** takes both snapshots as they are. It restored and captured both first, by which whatever a
load loses was lost on both sides. The repairs that this was to hide do not occur: the shadow gets the live UFOs and
craft destinations with the transient state (`CampaignWorld.CopyTransientTo`).

**The time**, Release: the fixtures' compatibility tests take 27 minutes in the staged mode, the private strategic classes
20 (2 without it).

**Outside ticks**, from the review of S2's fixes: an event of the debriefing whose payload overflows is refused with the
port's sentence ("... computed in the event's payload ..."), and the sentences of the entry into the world and of the
scheduling command have tests.

## S3b — Replanning (2026-12-31)

Documents only: nothing was built, run or measured. The maintainer left the level to the branch, which decided it anew:
every tick of ten minutes and longer is promoted, and a five-second tick when a cheap test finds an event due in it. A new
S4 comes first, which mends the defects of today that a five-second tick can meet. The
decision, its reasons, the test's clauses and the argument for a direct tick are in
[ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md#the-level-is-ten-minutes), the slices in the
[plan](phase-8-plan.md#branch-6--strategic-promotion).

**The numbers of the slices** changed from S4 on. The sections S0 to S3 above use the old ones:

| Old | New | Old | New |
|---|---|---|---|
| S4 mission sites | S6 | S10 research | S13 |
| S5 hunting, crafts, fuel | S10; base detection S9 | S11 what is left made plain | S14 |
| S6 waves and alien bases | S7 and S8 | S12 the newborn UFO | S15; the step near a pole S4 |
| S7 half hour, detection, events | S9 | S13 manufacture shortcuts | S16 |
| S8 the month, the entry | S11 | S14 the memorial, the starting base | S17 |
| S9 production, transfers, servicing | S12 | S15 BA7, TD8; S16 audit | S18; S19 |

The new S4 and S5 (the defects of today, the level with the test of the events) have no old number.

**What reading the five-second handlers settled** (`GeoscapeState::time5Seconds`, `:951-1534`; `RetargetUfos`, `MoveUfos`,
`MoveCrafts`, `CampaignWorldInterceptionStart`):

- *The test replaces the proof, not only its deep part.* The decision was made with "movement alone" left to prove. As
  whatever is doubtful can go to the shadow, and S4 mends what today's code gets wrong, nothing is left: from S5 on a direct
  five-second tick runs no forecast, sets no mark and charges no budget. So nearly all 7,300 lines go, and marks and budgets
  with them.
- *More events than arrivals.* A lift (it reads the mission and scores activity with checked arithmetic), a crashed ship at
  its end, a destroyed one, a lost craft, a hunt that begins (it may take a marker number after other UFOs were written), a
  craft that comes home to a hunter without a waypoint, and an interception that opens. Each is over with its tick.
- *Craft arrivals stay out.* A craft over a landed UFO, an escort at its leader and a craft in a minimized window arrive every
  five seconds, 720 times an hour.
- *A hunter may turn back in the tick in which it moves*, so the test looks at the UFO as `ProjectHunting` leaves it, not
  as it was saved. Otherwise it would miss an arrival at the waypoint that the ship goes back to.

**Defects of today, found by reading** (mended in [S4](#s4--the-defects-of-today-and-the-test-of-the-events-2026-12-31),
each with a test):

- *A craft that comes home.* `CraftLogistics.Arrive` asks `EffectiveFuelMaximum`, which throws `SupportedRangeException`
  when the rule's `fuelMax` and the weapons' bonuses pass `int`. No five-second check looks at it
  (`FlightFuelValuesReason` returns below ten minutes) and no load does. It takes a craft less than ten minutes from its
  base in the save. `Craft::checkup` compares the number with the fuel and no more, so a sum in 64 bits is enough.
- *The windows of a craft that is gone.* A water-only craft may wait minimized for its UFO to descend
  (`WaitForAltitude`). Recalled, it comes home in a tick that also opens another window, under which no dogfight step
  runs; sold or transferred there, its own window stays. `CheckInterceptionWaits` then throws "An intercepting craft no
  longer exists." in the next tick, and `QueryInterceptions` and every command that refreshes the windows do so before.
  A production that uses up a craft takes the first of its type, in flight or not, as the reference does
  (`Production::startItem`), so it leaves a window too. Only `LoseDestroyedCraft` and a lost base close them. The place
  is `ICampaignCraftRemoval.Removed`, and for the sale and the transfer, which do not call it, where the craft has left its
  base for good: at a transfer after `RemoveStock`; at a sale, for which `RemoveStock` works on a planned copy that may
  still be refused, where the plan's crafts are published (`CompleteSale`). An airborne transfer keeps its window
  (`Rebased`).
- *Moving past `WorldPosition.CoordinateLimit`* (`WorldGeometry.Move`): a step near a pole, for any UFO or craft, and an
  arrival at a docked craft, whose saved position is only checked to be finite.
- *A hunter's attack writes back old state.* `ClearInterceptionsForHunterKiller` ends the other windows with
  `WriteBack`, which writes the UFO's and the craft's state as the window last saw it. Those copies are refreshed by the
  interception commands only, not by ticks. After some ticks with minimized windows this puts back another UFO's speed,
  altitude, timer, shield, damage, status, hunter flag, crash and landing numbers and counters, and the craft's damage,
  shield and ammunition. The reference changes only the crafts (`setInDogfight(false)`, `setInterceptionOrder(0)`). A
  UFO put back could also lift or arrive later in the same pass.

**Sizes**, estimated in lines of source and tests together, in place of S0's table. "Goes" is the source of forecasts among
the deleted lines, by S0's scan; the test of the events adds 150 to 200. S4 is small, so it is briefed together with the
first piece of S5 ("Next").

| Slice | Changed | Deleted | Goes | Slice | Changed | Deleted | Goes |
|---|---|---|---|---|---|---|---|
| S4 | 400 | – | | S12 | 1,000 | 1,500 | 1,150 |
| S5 | 1,200, of which 600 with S4 | 600 | 100 | S13 | 1,000 | 1,300 | 1,000 |
| S6 | 1,150 | 1,800 | 1,100 | S14 | 650 | 1,100 | 500 |
| S7 | 1,000 | 1,400 | 850 | S15 | 1,100 | – | |
| S8 | 1,200 | 2,000 | 1,450 | S16 | 700 | – | |
| S9 | 1,100 | 1,100 | 750 | S17 | 950 | – | |
| S10 | 1,200 | 1,300 | 850 | S18 | 900 | 50 | |
| S11 | 1,150 | 450 | 350 | S19 | by its findings | | |

If a slice grows, its last piece becomes the next part: in S5 the deletion of what marks and their tests leave behind
(they have no effect by then), in S8 the bases by day, in S9 the events, in S10 fuel, in S11 the internal scheduling
commands, in S12 servicing and transfers, in S13 the counters, in S15 the negative speed with the ship off the globe
(refused until then).

**Order.** S4 is first, as S5's argument needs it, then S5, so that each family goes whole. Then the readers before what
they read: the sites read waves, flights and research; the newborn ships' forecasts are asked by those of missions and
base hunting and read the crafts; the half hour reads flights and crafts; all of them read the stocks and topics of
production and research. A reader that is left for a later slice loses the part that reads what goes now, with two
exceptions, where that part still proves something: `SiteResearchItemForecast` (S6) moves to
`CampaignWorldFlightFuel.cs`, whose check of refunds reads it until S10, and `ICampaignCraftRemoval.ForecastFollowers`
(S10) stays until S12 for `CampaignProductionStockForecast`. S14 needs S6 to S13, S15 needs S14 for one place to write
its rules. S16 and S17 need nothing of the others and may move forward. S18 needs all.

**What goes and what stays**, in place of S0's table. No family keeps anything for a tick, but some for a command, and helpers
with it (below the table):

| Slice | Goes, main files | Stays, for whom |
|---|---|---|
| S5 | promotion by a mark, the counting of marks, every preflight of a direct five-second tick, the budgets of `ProjectHunting` and `CraftRemoval.PlanReason` | the preflights on the shadow, lifted budgets, until their slices |
| S6 | `CampaignWorldSiteResearch` (490), `CampaignWorldSites` (150), `CampaignWorldSiteSpawning` (220), `CampaignWorldUfoSites` (100), `CampaignWorldUfoSiteFollowers` (50), `MissionResearchForecast` (90) | the proof of a research grant, for the debriefing |
| S7 | newborn hunters, leaders and escorts (475), `CampaignWorldGeneratedWaves` (115), `CampaignWorldAlienBaseHunting` (180), `CampaignWorldRetaliationSpawning` | – |
| S8 | `CampaignWorldMissions` (590), `CampaignWorldObjectiveBases` (260), `CampaignWorldAlienBaseCleanup` (210), `CampaignWorldInfiltration` (110), `CampaignWorldAlienBaseGeneration` (90), `CampaignWorldIdentityNamespaces` (90), `CampaignWorldMissionInterruption` (65) | `ReserveOperationBaseCreation` (110), for the interception command and the debriefing's events |
| S9 | `CampaignWorldDetection` (300), `CampaignWorldUfos` (230), `CampaignWorldEvents` (70), `CampaignWorldDetectionScripts`, `CampaignWorldBaseDetection` (20) | – |
| S10 | `CampaignWorldHuntingCrafts` (210), `CampaignWorldHuntingInputs` (170), `CampaignWorldHunting` (125), `CampaignWorldFlightFuel` (120), `CampaignWorldPursuit`, `CampaignWorldCrafts`, `CampaignWorldCraftLosses`, the preflight in `CampaignWorldCraftRemoval` | `CraftRemoval.PlanReason`, for the start of a production (`StartProductionUnit`) and the answer to a base defense (`BaseDefenseOutcomeReason`, itself kept) |
| S11 | the month's reasons (350), as in S0 | `MissionScriptReason` (350) and `CampaignWorldSiteScripts` (65), for the debriefing's events |
| S12 | as S0's S9 (1,150), `CampaignWorldProductionCounters` and `ForecastFollowers` | `PreflightServicing`, for `CampaignReadinessQueries` |
| S13 | as S0's S10 (1,000), and `BeforeWorldCreation` of `CampaignCustomCounters` | `CapacityReason`, for the debriefing |
| S14 | `WorldPreflightPass` (230), `ForecastLimits`, stage points, `Restage`, `Restriction` | the clock's checks; the test of the events |

*Helpers that the kept proofs share with what goes* and that stay when their file's forecasts go: `ActivityRange`
(`CampaignWorldDetection`, S9; `CampaignWorldInterceptionOutcomes` uses it too), `SpawnAreaBound`
(`CampaignWorldMissions`, S8), `IsTargetKindMarker` (`CampaignWorldSiteSpawning`, S6) and `LocateGenerationRegion`
(`CampaignWorldAlienBaseGeneration`, S8, which execution uses too).

*What other places read of the budgets* that S14 takes out: `CampaignState.FiveSecondShare` asks `ProductionWorkBounds`
whether a campaign is a real mod's and gets a switch of its own, and `tools/generate-refusal-inventory.py` reads
`BudgetMarkReasons`.

**Guards that throw `InvalidOperationException`**, S0's list by the new slices: S6 `CampaignMissionResearch.Grant`; S8 the
searches past their bound in `WorldInfiltration`, `WorldObjectiveBaseSpawn` and `WorldOperationBaseSpawn`; S9
`CampaignWorldEvents.Schedule` and the "not preflighted" providers of the detection scripts and `CampaignTimeScriptValues`;
S11 the month handler of `CampaignWorldScheduling`, `CampaignWorldAlienBaseMonthly`, `WorldMissionSiteSelection`; S12
`CampaignLogistics` (the arrival's provider), `CampaignPriceScripts`; S13 `CampaignResearchDiary`'s capacity. Each slice looks
for more.

**Values that only a forecast looks at** (ADR 0058, "Moved"), found so far. Execution must check them where it uses them,
as from S5 on the test only sends such a tick to the shadow:

- S6: a crashed ship that a mission site still names; the limits on the number of sites; the crafts' part of
  `AllocateMarkerId`, whose comment relies on the forecast. `CraftIdCollision` is asked for sites
  (`CampaignWorldSiteSpawning`, `CampaignWorldUfoSites`) and for objective bases (`CampaignWorldObjectiveBases`, S8),
  and execution draws all these numbers in the one place, so S6 moves the check for both. Without it a site could take
  the number of a craft of the same type name (ADR 0045).
- S8: the area of a waypoint (`ValidateWaypointAreas`); the limits on objective bases.
- S9: a UFO's negative speed and its shield's numbers (until S15 plays the negative ones), the timer and altitude of a ship on
  the ground.
- S10: the original waypoint wherever `WorldHunting.Restore` is called (`HuntStateReason`), and a craft's position, fuel and
  takeoff in flight.

**Refusals of today's five-second check that the reference plays** (ADR 0058, "Played"). From S5 on a direct tick no
longer asks for them, but until S10 the next ten-minute tick refuses them on the shadow, so the clock stands there:

- *A craft whose destination is itself* (`WorldCommandReasons.TargetSelf`), from a save alone. It stays where it is
  (`Craft::think`, and the arrival does nothing for a craft in flight).
- *An automatic patrol whose saved point is off the globe's range* ("Craft auto-patrol coordinates are invalid.").
  Nothing reads the point before the relaunch, which folds it (`GeoscapeState.cpp:1964-1966`). The port's relaunch takes
  it as it is, so S10 has to fold it there, or the validators refuse the waypoint.

**Further states that today's check refuses or marks and the test calls direct** (the review of S3b, R1), so that the two
may be compared on the private saves' days alone, where none occurs. What today's check marks is played, by the direct
tick as by the ten-minute shadow, where a mark has no effect. What it refuses stands, as the two above, at the next
ten-minute tick until the slice in brackets:

- *Marked, so played:* a UFO in flight, or landed with more than five seconds left, without a mission (S9); a UFO in a
  battle (S9); a UFO that neither hunts nor escorts and flies to something else than its own waypoint, which no load gives
  (S9).
- *Refused by the shadow's preflight:* a UFO without a valid original waypoint that has a craft in flight as its target
  (S10; a direct tick in which that craft comes home is promoted, by its clause); a landed UFO with a negative speed or
  one that its lift cannot take, or with shield numbers out of range (S9; the clauses for these are for a flying one, and
  the lift itself is an event); a docked craft on automatic patrol whose speed is out of range (S10).

**For S5**, beside its row in the plan and ADR 0058:

- Tests with a five-second tick for a lasting mark or refusal: `StrategicWorldUfoMovementPromotionTests` (the UFOs in a battle
  and those without a mission assert one more promoted tick, and the tick becomes a direct one), and
  `StrategicWorldReturnedCraftHuntingTests.NonArrivalRetainsHuntingAndCorruptOriginalRemainsAtomic` (a missing waypoint: a
  hunter in flight is refused by the projection, and for the UFO that does not fly the craft comes home in that very tick,
  so both are promoted and the shadow refuses them; with the craft farther away the second would be direct).
- The level is the constant `CampaignState.PromotionLevel`. `TimeEffects.Preflight` asks the test for a five-second tick
  after the clock's checks, and a direct one runs no other preflight. Outside ticks nothing reads the pass or a mark
  (`CampaignReadinessQueries` asks `PreflightServicing` alone). Check the argument for each handler against the code
  again: what can still refuse or fail in a direct tick is mended at its source or joins the test.
- Promoted ticks still run the old preflight, the recheck after the month and the short check on the shadow, budgets
  lifted. The marks stay in the forecasts without effect until their slices.
- `CraftRemoval.PlanReason` loses its budget in the same slice as `ClockPreflight` its test for one
  (`ForecastLimits.IsBudgetMark`), never after it: the sentence, taken for a refusal at order 125, would hold the clock
  for good. `AMarkOfTheClocksChecksIsIgnoredOnTheCampaign` goes then.
- Measured in Release on each private save: promoted five-second ticks a day, their cost, and the whole day against 100
  ms and 48 MB (else the test is narrowed). Baselines and targets brought up to date.
- Texts with old headings or old numbers: ADR 0058's "The level is the half hour" (`CampaignPromotion.cs`,
  `CampaignCapabilities.cs`) and "Budgets belong to the short check alone" (`StrategicWorldShortTickBudgetTests.cs`);
  "until S11" (now S14) and "until S5" (its case goes) in `StrategicLongerTickTests.cs`; ADR 0035's level and mark;
  `AGENTS.md` on `--staging`; the help of `tools/verify-local.py`.

**The audit** of this slice (2 High, 8 Medium, 6 Low) changed it before it was committed. Two more defects of today (F1,
F2) and a third (F3) made the new S4 (F13), with the two found before (F8). The goal is one for the whole day, and S1's
25 ms are dropped in words (F4, F11). The hunter's clause asks for a craft that can be attacked (F5); while closing it,
the clause on a UFO without a waypoint turned out to hold for a craft's whole flight once S10 is done, and is now asked
at the craft's return. What the test reads and in which order is said (F6), and the two refusals without a disposition
are listed (F7). A craft's removal keeps its check (F9), the marker's check moves in S6 (F10), hunting leaves what
production reads (F12), the shared helpers are named (F14), the clock's one budget goes in S5 (F15), and the wording is
corrected (F16).

## S4 — The defects of today and the test of the events (2026-12-31)

The level stays the half hour. This part has S4 whole and the first piece of S5, the test alone.

**The defects**, each played as in the reference, with a test that failed before:

- `CraftLogistics.Arrive` compares the fuel with the capacity summed up in 64 bits. Burning and refuelling still refuse a
  capacity past 32 bits by name, so the clock stands at such a craft's next refuelling.
- `ICampaignCraftRemoval.CloseInterceptionsOfRemovedCrafts` closes the open and pending windows whose craft is no longer at
  its base. `Removed` calls it itself, so the two places that closed windows on their own
  (`LoseDestroyedCraft`, `RemoveBaseAndCrafts`) no longer do. A sale calls it after its last refusal, so a refused one leaves
  the window (R4). A pending window can lose its craft too: a missile destroys the craft's base later in the pass in which
  a hunter attacked the craft.
- `WorldPosition.Fold` takes any finite numbers, for a step and an arrival; `Create` and the setters keep the limit. Within
  the limit the loop is the reference's, bit for bit. Two numbers that are not finite still throw; nothing found gives them.
- `ClearInterceptionsForHunterKiller` sets the live crafts' order to 0 and writes nothing else back.
- *Older, found by the audit:* a window kept a copied list of the windows that were open before it, by which the pilots are
  awarded when the UFO goes down. One that opened in play, not by a test's `StartInterception`, never awarded its own pilots,
  and a window whose craft was gone stopped the campaign there. `InterceptionWorld` now reads the world's open and pending windows
  at that moment, as `handleDogfightExperience` does, and a window that ends leaves the list within its step, as in
  `handleDogfights`. `StrategicInterceptionExperienceTests`.

**The test of the events** is `CampaignWorldFiveSecondEvents.cs`, `IFiveSecondEvents.DueEvent`, which names the first event
(`FiveSecondEvent`), so that a test and the count on the private saves can tell them apart. Execution and the test now
share `Retargets`, `LosesLastBase`, `TryFindAttackedCraft`, `HunterAttackIsOpen`, `OpensInterception`, `LosesPursuit` and
`StepCraft`, taken out of the handlers. It asks for nothing once the campaign is lost, as `MoveUfos` returns then. It
clears what `ProjectHunting` caches (R5). In a plain tick it allocates nothing.

- *A hunter beside a craft without a damage capacity* lasts only where the projection takes it: with hunt mode 0 and
  retargeting due, `ProjectHunting` refuses the craft's attraction (a division by that capacity in the reference), as
  before.
- *Not reachable by a load*, so tested on the live state: a flying UFO without a destination, a landed one with a negative
  timer, a hunter whose saved target is older than its craft's place, an original waypoint off the globe, and a craft in flight
  with negative fuel or takeoff.

**Held against today's preflight** (`CampaignState.FiveSecondEvents`, a switch for tests): on each private save the three
days at the longest speed and one at the shortest, at which hunters look for targets in every tick. No tick that today's
preflight refuses or marks, budgets excepted, is one that the test calls direct. Ticks that it would promote, a day:

| Saves | Longest speed, three days' average | Shortest speed, the first day | Events |
|---|---|---|---|
| UFO (4) | 0 to 5.3 | 0 to 13 | arrivals, lifts, ends |
| TFTD (3) | 0 to 5.7 | 0 to 17 | arrivals, lifts, ends |
| Rosigma (4) | 2 to 4 | 0 to 6 | arrivals, lifts, ends |

That is a tenth of the room that ADR 0058 names (about 55 a day on Rosigma, 130 on UFO and TFTD) or less, but for the
first day of two saves, with 17 of the 130 and 6 of the 55. None of these days has a hunt or an interception, so the clauses for
them are held by the fixtures' tests alone.

**Found and left:** the port never numbers a fight (`Craft::setInterceptionOrder`, `DogfightState.cpp:536-549`). It keeps the
number of a save, or sets it to 0, and numbers its windows by their slot; a save of the port has none.

**The review of the plan** (R1 to R5, `d9604091`) is closed here: the comparison is for the private saves' days alone and the
states that it left out are listed in "S3b" (R1); a craft's destination is read as the repair of its pursuit leaves it, in
ADR 0058 and with a test (R2); two numbers of S0's table (R3); the window at a sale (R4); the caches (R5).

## S5 — Ten-minute ticks and five-second events promoted (2026-12-31)

`CampaignState.PromotionLevel` is ten minutes. `TimeEffects.Preflight` asks the clock's checks of every tick, then promotes it
by its level or, at five seconds, by `IFiveSecondEvents.DueEvent`. A direct five-second tick runs no other check. A
shadow, and a test's run at the level "none", run the whole old preflight with lifted budgets.

- **Gone:** the promotion by a mark and the counting of marks; the defect "a shadow disagreed with its original's
  preflight", as the campaign has no such preflight any more; the comparison of S4's test with it; the budgets of
  `CraftRemoval.PlanReason` and of `ProjectHunting` for execution and the test of the events, which call an overload
  without one (its forecasts compare until S10); `AssertBudgetMarked`; `StrategicWorldShortTickBudgetTests.cs`; the
  headroom of the private saves. A mark has no effect. A forecast past even its lifted ceiling still refuses the tick,
  whichever check says so (`CampaignHandlerTable.Refusal`), as it leaves the pass incomplete.
- **The switch** takes five seconds, ten minutes or "none" alone: a direct ten-minute tick would have no check.
- **The argument for each handler of a direct tick** (ADR 0058, "Why a direct five-second tick needs no proof"), read
  again against `RetargetUfos`, `CheckCampaignEnding`, `MoveUfos`, `MoveCrafts` with `CraftThink`, `RepairCraftPursuit`,
  `ArriveAtWorldTarget` and `QueueLanding`, the hunters of a returned craft, the waits and the clean-up of interceptions
  and `RemoveDestroyedUfos`: nothing found that can still refuse or fail, and none of them reads the preflight's pass.
  A window's craft is found by its key: a transfer in flight renames it (`Rebased`), a sale or a transfer from the hangar closes the
  window (S4).
- **States that last** (a UFO in a battle or without a mission, a craft whose target is itself) play their five-second
  ticks directly. The level "none" still asks the old preflight there, so until S10 it refuses the last of these where the
  game goes on to the next ten-minute tick.
- **Better than before:** invalid data of a rule that an arriving UFO meets refuses the tick; in a direct tick it was a
  defect (`InvalidRegionalWaypointIsRefusedBeforeTimeOrRandomStateChanges`).
- `AssertTimeBlocked` with a budget's sentence now asserts that the tick plays like one with no promotion. These tests, and
  names of theirs that still say "refuses" or "marked", go with their families (S6 to S13).

**Measured** ([table](performance-baselines.md#ten-minute-ticks-and-five-second-events-promoted-phase-8-branch-6-s5-2026-12-31)):
a steady day takes 26 to 88 ms and 23 to 35 MB, within the goal of 100 ms and 48 MB, on a machine that ran the unchanged
control 1.2 to 1.8 times slower than in S2. One of three runs had one save at 102 ms. The private saves promote 0 to 5.7
five-second ticks a day on the average of three days, and up to 17 on a first day at the shortest speed, as S4 counted.
The test of the events takes 0.05 to 0.8 microseconds a tick. So it is not narrowed.

**The review of S4's fixes** (one Medium, three Lows) is closed here: a pending window has no waiting message (text), the
order in which several windows draw for their pilots has a test, two saves and not three are the exception (text), and the plan's
row names the pilots' award.

## S6 — The forecasts of mission sites (2026-12-31)

`CampaignWorldSiteResearch.cs` and `CampaignWorldProductionCounters.cs` are gone, and so are the forecasts of
`CampaignWorldSites`, `CampaignWorldSiteSpawning`, `CampaignWorldUfoSites` and `CampaignWorldUfoSiteFollowers`, those of an
objective base's number and of the activity that a site, a lift and a conversion score, and `BeforeWorldCreation` of the
custom counters (S13's row had it; its only reader went). What a site does on a tick is checked where it does it.

**Each deleted sentence with its reason** (ADR 0058):

| Sentence | Reason |
|---|---|
| The ten budgets (site creation, activity, counters, markers, despawn checks, follower lookups and repair, conversion, research links and stocks) | Played |
| "A base or site marker's identity can repeat one the forecast does not follow.", "A mission site's research grant can follow a state the forecast does not order." (marks) | Played; a number that is held is refused at its draw |
| "Direct mission site counters would reuse the identity of a living UFO." | Played where no UFO draws the number; otherwise refused by execution (`AllocateUfoId`) |
| "Mission site marker IDs are exhausted or collide with a saved target.", "Base objective IDs are exhausted or collide." | Refused by execution: `AllocateMarkerId`, which now sees crafts and those in a transfer; an exhausted counter by checked arithmetic |
| "Mission site discovery postponement exceeds the supported timer range.", the site's counter past its range | Refused by execution: checked arithmetic, the general sentence for a number out of range |
| The score of an activity past its range | Refused by execution: `ScoreUfoActivity`, same sentence |
| A grant's score, diary or outcome | A guard made a refusal: `CampaignMissionResearch.Grant` |
| "Direct mission site duration ..." and "UFO mission site duration ..." | Moved: `SiteIdentityAndTimer`, one sentence "Mission site duration is outside the supported range." |
| The number of sites, the marker of another kind | Moved: `SiteIdentityAndTimer`, same sentences |
| A missing texture; a missing deployment, which had no sentence | Moved: `SelectSiteDeployment` |
| Weights past the range, which had the sentence of alien base missions | Moved: one of their own, "Mission site deployment or despawn event weights exceed the supported range." |
| "Direct mission site wave counters or trajectory are invalid." | Moved: `ThinkMission` |
| "Mission site UFO reactivation requires a dormant UFO." | Played for a landed and a crashed UFO, as `ufoLifting` does; a flying or destroyed one, on which it asserts, refused by `AdvanceSites`: "The UFO of an expiring mission site already flies or is destroyed." |
| "... reactivation speed ...", a follower without its waypoint | Moved: `AdvanceSites`, `LiftUfo` |
| "Crashed UFO cannot expire while a mission site references it." | Moved: `RemoveDestroyedUfos` |
| "UFO site follower craft cannot change destination." | Moved: `TransferUfoSiteFollowers`. Played since S15 |
| "Mission site research item stocks exceed the supported range." | Cannot happen any more: it said that the forecast's bounds of the stores contradicted each other. A grant reads the stores as they are |
| "... follower speed changed after world preflight." (two), "UFO takeoff changed after world preflight." | Refused by execution, which now names the speed that is out of range |

Each moved check was taken out in turn and a test failed.

- **A possible refusal is one no more.** A forecast refused a tick if any draw could fail. Now the tick is refused only if its
  own draws do, as in the reference. The random state is put back with the refusal, so the same tick fails again.
- **The proof of a grant** (`MissionResearchForecast`) is for one grant, with the literal `MaximumWork` of 1,000,000,000 steps,
  also for `ICampaignMissionResearchInterruption.ValidationReason`. `ForecastLimits.RunUnbudgeted` is gone.
- **Kept until their readers go:** `UfoAfterTimedTransitions`, `SiteExpiresThisTick` and `ReturnsFromSiteBeforeMovement` (S9,
  S10); `SiteResearchItemForecast`, now in `CampaignWorldFlightFuel.cs` (S10). Until S9 a UFO that arrives in the tick in which
  a site's grant interrupts its mission is forecast as if not interrupted, and one whose
  conversion finds no deployment for its site is forecast as dormant where execution destroys it, which ends the pass. The forecasts
  that stay can then refuse for a later UFO or craft that does not move in that tick; malformed rules alone could notice either.
- **A new operation base with the marker `ALIEN_MISSIONS`** takes the number after its mission's. An interception step and the
  scheduling command run on the campaign itself, as does the debriefing with its events' missions, so their proofs now hold
  that number against the sites, bases and crafts: the step's by the exact draw, for every marker and after what the step's earlier
  windows took and built; the command's and the debriefing's by a shared window. Without it `AllocateMarkerId` stopped the
  campaign there. The window refuses a held number that a script might draw. The month's own preflight, which runs on the
  shadow, leaves that to the draw, so a month plays where the command is refused (`numbersAreDrawn`).
- **For S10:** a docked craft with a destination, which only a save can hold, stays in its base, where the reference flies it.
  When the check of craft movement goes, `TransferUfoSiteFollowers` alone refuses a follower's speed out of range; no test reaches
  that line until then (`ReturnSiteCraftFollowers` has one, with a docked craft).
- **The review of S5** (two Lows) is closed: the documents and comments that gave a mark as the reason for a shadow. The marks that
  stay go with their families.

**Measured** ([table](performance-baselines.md#without-the-forecasts-of-mission-sites-phase-8-branch-6-s6-2026-12-31)), three runs in
Release with nothing beside them: a steady day takes 26 to 82 ms and 23 to 35 MB, but for Rosigma `Begining` in the second run, 109.3 ms, past the goal
of 100 ms (76.1 and 74.9 in the others). The same save passed it once in S5. The cause is not known: the steps of its promoted ticks took
the same time in all three runs. It promotes only two five-second ticks a day, so narrowing the test would hardly help it.
The goal of 100 ms stays. S18 measures with nothing beside it and looks for the cause if the middle of its runs is over.

## S7 — The forecasts of newborn ships and of a base's hunting (2026-12-31)

Gone: `CampaignWorldNewbornEscortOrigins`, `CampaignWorldNewbornHunting`, `CampaignWorldNewLeaderFlight`,
`CampaignWorldNewLeaderPursuit`, `CampaignWorldConditionalLeaderFlight`, `CampaignWorldGeneratedWaves`,
`CampaignWorldActivityAlternatives` and `WorldGenerationRegions`, the forecasts of `CampaignWorldAlienBaseHunting` and
`CampaignWorldRetaliationSpawning`, and what the forecasts of missions, UFOs, detection, bases and crafts asked of them. A
mission that a base sends in a tick, and a UFO born in it, are checked where they are made.

**Each deleted sentence with its reason** (ADR 0058):

| Sentence | Reason |
|---|---|
| Eleven budgets (activity forecasts, land selection, spawn geometry, regions of a new base's hunting, a new escort's selection, movement and origins, the conditional escort's arrival, destroyed UFOs with new waves, retaliation targets, retargeting with generated missions), and "Immediate generated site areas exceed the supported limit." | Played |
| The marks of "UFO waves" with their restriction: the immediate wave of a generated and of a hunting mission, the retaliation target that the same tick discovers, a new base's supply wave, new escorts, a loaded idle escort's pursuit and waypoint, "Immediate generated mission waves require creation-tick lifecycle forecasts." | Played |
| "UFO unique IDs are exhausted or collide with a saved UFO." | Refused by execution: `AllocateUfoId` names the number that is held; an exhausted counter by checked arithmetic |
| "Alien mission IDs or population ..." for a hunt | The number: refused by execution (`AllocateMissionId`). The population: moved to `RequireGeneratedMissionSource` |
| The contact and landing numbers of a newborn UFO | Played where nothing detects it, as no number is drawn; otherwise refused by execution |
| "Alien base hunting timer ...", "... initial timer ...", "... mission fields ...", "Immediate generated mission fields ...", "New base objective hunting timer ..." exceed the supported range | Refused by execution: checked arithmetic, the general sentence |
| "UFO initial trajectory speed exceeds the supported range." | Refused by execution: `OrdinaryUfoWaveRun`, "Alien mission wave spawning requires world simulation." |
| "New base objective hunting names a mission with no waves.", "New base hunting cannot locate every possible source region." | Refused by execution: `GenerateHuntingMission`, with the sentences of every hunt |
| "New base hunting's source region runs past a second pole or outside the coordinate range." | Moved: `SpawnMissionAlienBase`, "A mission area can generate an invalid alien base position."; a UFO's waypoint has one of its own (`NormalizeWaypoint`) |
| An undefined hunting mission, one without waves, no source region, an undefined fallback region, a site mission's zone | Moved: `GenerateHuntingMission`, same sentences |
| "Alien base hunting source identity is ambiguous." | Moved: `RequireGeneratedMissionSource`, with the sentence of the daily mission, "Immediate generated mission source identity is ambiguous." |
| The four sentences of a retaliation assault (its source, its UFO, its run, a run that starts on the ground) | Moved: `SpawnWave`, same sentences |
| The limits of a base that a generated mission builds (number, hunting timer, marker of another kind), an unavailable deployment | Moved: `SpawnMissionAlienBase` and `WorldObjectiveBaseSpawn.Deployment`, same sentences |
| A mission that ends in its tick while a UFO or a base names it | Moved: the removal in `AdvanceMissionCountdowns`, same sentences |
| The number of UFOs, an escort's negative speed, the length of a chain of waves | Moved: `SpawnOrdinaryUfo`, `ThinkMission`, same sentences; the speed plays since S15. The length had an `InvalidOperationException`: a guard made a refusal |
| The outcome of a base assault by a UFO born in the tick | Refused by execution: `ReturnRemovedCraftFollower`, same sentence; a UFO that hunts one of the base's crafts without its waypoint by the forecast of its own flight, until S10 |
| "A newborn leader's follower is not a flying escort with a waypoint, which the reference does not make." | Refused by what stays: the landed follower by "Landed UFO timer or altitude is invalid.", the flying one by `HuntStateReason` (S9 and S10 move both) |

- **A UFO's negative speed** is checked where the UFO flies (`MoveUfos`), which S9 had to do: an idle escort with one plays when a
  leader that is born in the tick gives it another, and is refused when it flies with its own (it plays since S15).
- **A mission of a base whose marker and number another base shares** plays when its base is the first of the two in the list,
  hunts and waves due at once included, which were refused; the mission finds that base before and after a save, as in the reference.
  The port's loader took the last of the two for the mission's position; it takes the first now.
  From a later one it is refused, a daily mission now whatever its first wave's countdown: it would get the other base (ADR 0045).
- **Until S9** the forecasts of the half hour read a saved idle escort as still flying to its old waypoint in the tick in which
  it gets a newborn leader. Only invalid data of the old flight could then refuse where execution plays.
- **The stage point before the event payloads** no longer asks the generated waves. Every promoted tick from the half hour on has
  that point in any case (`TimeEffects.StagePoints`), so its condition decides nothing; S14 takes it out.

Each moved check was taken out in turn and a test failed. The tests that only met a budget or a number that nothing draws are gone or
tell now that the tick plays.

**The review of S6's fixes** (1 High, 2 Medium, 6 Low) is closed: an interception step proves the exact number of every
operation base, after what its earlier windows took and built; the month plays past a held number that no script draws; a landed
UFO that lifts with its site keeps its timer, as in the reference; sites lose their link to a UFO that the debriefing or a base attack
deletes; and tests, texts and one line of the inventory. A crashed ship's half of `UfoAfterTimedTransitions` has hardly a reader
left; it goes with the rest in S9 and S10.

**The review of S7** (2 Medium, 3 Low) is closed: a month plays past an undrawn number that an alien base holds too, as the saved
bases enter `AlienBaseMonthlyReason` before the possible births; the shared marker and number as above; and texts and blank lines.

## S8 — The forecasts of saved missions' waves and of alien bases (2026-12-31)

Gone: `MissionSchedulingReason`, `DueWaveSteps` and the geometry work of `CampaignWorldMissions`; the forecasts of
`CampaignWorldObjectiveBases`, `CampaignWorldInfiltration`, `CampaignWorldAlienBases`, `CampaignWorldAlienBaseCleanup`,
`CampaignWorldAlienBaseGeneration` and `CampaignWorldMissionInterruption`; the scores and the landing numbers of the UFOs' half
hour, `ArrivesOnGround`, the research that a tick may or must complete (`GuaranteedResearchAfterDailyProgress`,
`PossibleResearchAfterDailyProgress`), and what all these kept in `CampaignWorldPreflightPass`.

**Each deleted sentence with its reason** (ADR 0058):

| Sentence | Reason |
|---|---|
| Seven budgets (base objective creation and patrol discovery, the infiltration's countries, a UFO's waypoint on land, alien base activity and sight, source base lookups, retaliation cleanup) | Played |
| The two marks of a deleted base's followers (craft and escort speed alternatives) | Played |
| "Immediate mission waves exceed the supported work limit." over all missions | Played: `ThinkMission` keeps the bound for one mission |
| "UFO alien activity exceeds the supported range." for a base, an objective or a UFO | Refused by execution: `ScoreUfoActivity`, same sentence, when the sum itself leaves the range; a landed UFO's doubled score past it plays where the sum stays inside |
| "UFO landing marker IDs are exhausted or collide with a saved UFO." | Exhausted: refused by execution, checked arithmetic, where a number is drawn. Held: played, as two UFOs may show one landing number in the reference, which finds a UFO by its unique number |
| "Base objective birth sequence is exhausted.", "Alien base mission initial timer exceeds ..." | Refused by execution: checked arithmetic, the general sentence |
| "Mission counter forecasts exceed ...", "Endless infiltration restart timer exceeds ..." | Refused by execution: `CanAdvanceWaveCounters` and `OrdinaryUfoWaveRun`, "Alien mission wave spawning requires world simulation." |
| "Alien mission IDs or population ..." for a daily mission | Refused by execution: `AllocateMissionId`, checked arithmetic and `RequireGeneratedMissionSource` |
| "Alien base generation counter is exhausted." | Cannot happen: a base sends a mission only while its count is below the limit |
| The markers' numbers, population, position and deployment of an objective base; a country without areas; weights past the range; a mission that ends while a UFO or a base names it; a wave that cannot run | Refused by execution since S6 and S7, or by `WorldInfiltration`, same sentences |
| "Alien base self-destruction references undefined research.", "... cannot resolve an ambiguous marker identity.", "A transferred craft follows the alien base ..." | Moved: `DestroyAlienBasesDaily`, same sentences; the last two only for a base that is destroyed, the last now also when the research is certain, where the day played before, and not for a delivered transfer, which is no craft any more |
| "Alien mission interruption references undefined research." | Moved: `InterruptMissionsDaily`, same sentence |
| The daily generation's: undefined mission; objective, operation and first wave; no player base, one without a region; empty, undefined and fallback region; source region; site zone | Moved: `GenerateAlienBaseMission`, same sentences. The undefined mission before the limit and the frequency, as in the reference; all else only for a mission that is sent |
| "A mission area can generate an invalid UFO waypoint." for a whole area | Moved: `AdvanceOrdinaryWaypoint` and `ArriveForBaseAssault`, for the place that is drawn |
| "UFO forecast requires a mission link." | Refused by what stays: `RequireUfoMission` |

- **Guards made refusals or gone:** "Craft sight range changed after world preflight." is "Craft weapon sight bonuses exceed the supported
  range." and "Deleted base follower speed changed after preflight." the sentence of a craft's speed; the searches of `WorldInfiltration`,
  `WorldObjectiveBaseSpawn` and `WorldOperationBaseSpawn` have no end past their last attempt, which always returned.
- **A tick is refused by its own draws alone:** a base that uncertain research may destroy, a score that only one outcome overflows.
- **The landing numbers were S9's.** They went now because the half hour can no longer tell which wave a UFO without a wave number belongs to
  after the missions' pass, by which it refused a tick that makes a site and draws no number.
- **Until S9 and S10** the forecasts of the UFOs' movement read a mission that the same tick interrupts as going on, and those of
  hunting a craft that follows a base destroyed in the tick as still flying to it. Only invalid data could then refuse where execution
  plays.
- **The debriefing** destroys a base by `ReturnAlienBaseCraftFollowers` and `ClearAlienBaseLinks`, which run without a shadow and got no new check.

The moved checks were taken out in three batches, and their tests failed. "Alien base mission selects an empty region." stands behind another
check of the same test in its batch and is known by reading: without it the next sentence, of an undefined region, comes. Tests that only met a
budget are gone.

**The review of S8** (5 Medium, 2 Low) is closed: a landed UFO's doubled score by the sum; tests of that, of a delivered transfer, of the
transferred craft under certain research and of the wave limit for each mission alone; and the texts of ADR 0045, a comment and the inventory's tool.

## S9 — The forecasts of the UFOs' half hour, movement and events (2026-12-31)

Gone: `UfoMovementReason` with `ArrivalContactLossReason` and `UfoLiftTargetReason`, `UfoHalfHourReason`, `UfoBaseDetectionReason`,
`BaseAssaultReason`, `EventSchedulingReason` and `DetectionScriptsMayRun`; the UFO's projected step (`ForecastUfoStep`) and the shared
flights of ADR 0033 with their recomputation in the tests; `CampaignProductionPopulationForecast`; the restrictions "UFO movement" and
"detection scripts" with the list of the world's marks; and what all these kept in `CampaignWorldPreflightPass`.

**Each deleted sentence with its reason** (ADR 0058):

| Sentence | Reason |
|---|---|
| Eight budgets (destroyed UFOs' cleanup and its followers, the base selection of aggressive retaliation, new UFOs' retargeting, an arrival's followers, escorts' movement, operation base and takeoff target lookups) | Played |
| The marks "UFO state requires world simulation." and "Detection scripts are not proven by a forecast." | Played |
| "UFO destination requires ...", "UFO waypoint arrival requires ...", "UFO mission link requires ..." as marks and refusals | Refused by execution, same sentences: `MoveUfos`, `RequireUfoMission`, `ProjectHunting` |
| "UFO shield arithmetic exceeds the supported range." | Moved: `RechargeUfoShield`, same sentence, where a UFO recharges: not on the ground, at its last waypoint, as a hunter begins its attack or as an assault reaches its base, which play as in the reference. A sum with the race bonus past the range is refused in two of them: at the attack by the checked sum, the general sentence, and at the assault, before the window of the defenses opens, by `HasUfoStatistics`, "UFO statistics with the race bonus exceed the supported range." |
| "UFO speed is invalid." | Refused by execution: `MoveUfos` for one that flies, `LiftUfo` for the speed of a lift, in the tick of the lift; a landed UFO's own speed is not read, as in the reference |
| "Landed UFO timer or altitude is invalid." | Moved: `MoveUfos`, same sentence, by `HasInvalidLanding`, which the test of the events asks too |
| "UFO hunting or escort state requires a valid original waypoint." for a UFO that flies | Refused by execution: `ProjectHunting` |
| The same for an escort of a destroyed UFO | Moved: `RemoveDestroyedUfos`, same sentence; only one on the ground gets there |
| The same for a hunter of a craft whose base missiles hit | Moved: `ArriveForBaseAssault`, same sentence |
| "Craft speed exceeds the supported range." for a craft that follows one of that base's | Refused by execution: `ReturnRemovedCraftFollower`, same sentence, for the followers of a craft that the missiles destroy |
| "Destroyed UFO count exceeds its mission's live count." | Refused by execution: `RemoveDestroyedUfos`, "A destroyed UFO has no live mission count to release.", in the tick that removes it. The debriefing keeps the old sentence |
| "UFO contact marker IDs are exhausted or collide with a saved UFO." | Refused by execution, for a UFO that is detected or begins a hunt: exhausted by checked arithmetic, the general sentence; held by `AllocateUfoId`, "A new STR_UFO identity ... is already held by another UFO." |
| "Base detection inputs are outside the supported range." | Moved: `DetectXcomBases`, same sentence, for a base that a UFO can see |
| "Strategic event timer exceeds ..." | A guard made a refusal: `Schedule`, same sentence, for the event that is drawn |
| "Strategic event population or generation count exceeds ..." | A guard made a refusal: `Schedule`, same sentence, for one event's count; the number of the events that wait and the length of the history by the validation of the shadow (`ValidateEventHistory`), same sentence, so that a tick which removes enough again plays |

- **Guards made refusals:** "Base detection changed after world preflight." has the sentence of the inputs; the eleven "... was not preflighted."
  of the detection scripts' providers and of `CampaignTimeScriptValues` are "... has no handler.". No content reaches these, as a script with a
  call that has none is refused before it runs; a test asks the eight that need no campaign. The month's wrapper around
  `Schedule` is gone.
- **A defect of before mended:** an assault run whose saved wave its mission does not have stopped the campaign with an index out of range. It is
  now refused with the sentence of an arrival.
- **A UFO on the ground whose sums pass the range** plays now, so that a craft can land there. The answer Yes to the landing and the debriefing of a won battle
  would have stopped the campaign by the sum; the first fix refused both, and since the review of that fix (below) neither makes the sum.
- **A tick is refused by its own draws alone:** a research or production with several events, a contact that no radar makes, a base with an
  invalid mind shield that no UFO sees.
- **A direct five-second tick** has nothing new to check: the moved checks stand in the tick of an event (`LandedUfoState`, `UfoEnd`,
  `UfoArrival`), the shield's numbers are asked by the test itself (`UfoNumbers`, by the same `TryUfoShields`), and bases are seen every ten minutes.
- The speed of a follower of a destroyed craft got its test in S10, which took the forecast in front of it.
- **Not changed:** an attack without missiles that destroys a base leaves a hunter without a waypoint at the craft it hunted, as before; the
  hunter is refused when it flies.

The moved checks were taken out in one batch, with the types of two guards put back, and for each a test failed. Checks of the number of events and of
the history's length in `Schedule` made no test fail, as the validation refuses the same, and were left out. Eight tests and two cases that only met a
budget are gone, with the test of the shared flights and that of the world's marks (`TheWorldsMarkFunctionsTakeOnlyTheDecidedMarks`).

**The review of S9** (1 High, 2 Medium, 2 Low) is closed: `HasUfoStatistics` at an assault, a landing and the debriefing, each with a test that fails
without it; the clause on the number of events in `Schedule` gone; a test of a hunter's attack with an unusable shield; and the comments and this record.

**The review of those fixes** (2 Medium, 1 Low) is closed with S10: a landing reads the custom deployment of the bonus, else of the rule, and the loss of a
landed UFO in the debriefing a view of the UFO without the bonus, as neither needs the sum; only the assault still asks `HasUfoStatistics`. A refused
debriefing had left a won battle without a way on. The rows of the compatibility matrix that still named forecasts and marks, and the row of the shield
sentence above, are corrected.

## S10 — The forecasts of hunting, crafts and fuel (2027-01-01)

Gone: `HuntingReason` with the forecast half of `ProjectHunting`, the files `CampaignWorldHuntingCrafts`, `CampaignWorldHuntingInputs`,
`CampaignWorldFlightFuel` and `CampaignWorldPreflightPass`, as no handler is left that reads the pass; `CraftMovementReason` with
`CraftConditionReason` and `CraftArrivalReason`; the check of destroyed crafts before a tick (order 125), so that landings are the last of the
clock's; the preflights "world simulation", "craft movement" and "production craft targets"; the restriction "UFO retargeting inputs"; the
site's helpers that only the hunting forecast read (`UfoAfterTimedTransitions`, `SiteExpiresThisTick`, `ReturnsFromSiteBeforeMovement`).

**Each deleted sentence with its reason** (ADR 0058):

| Sentence | Reason |
|---|---|
| The budgets "Craft flight fuel checks ...", "Craft flight fuel refunds ..." and, for a tick, "UFO retargeting exceeds the supported work limit." | Played |
| The mark "Production and stock forecasts of the UFO retargeting inputs are not proven." | Played |
| "Craft auto-patrol coordinates are invalid." | Played: the relaunch puts the point on the globe (`WorldPosition.Fold`), as `Waypoint::setLongitude` and `setLatitude` do |
| A craft told to escort itself, "TargetSelf" | Played: it stays where it is, as in `Craft::think` |
| "UFO hunting or escort state requires a valid original waypoint." | Refused by execution for a UFO that hunts or escorts: `ProjectHunting`. Moved for one that only has a craft as its target: `StopHuntingReturnedCrafts` and `LoseDestroyedCraft`, same sentence, when that craft comes home or is lost; while the craft flies on, the tick plays. `PlanReason`, for a craft that a production uses up, asks it only of a UFO that hunts or escorts, as it did before |
| "Craft speed exceeds the supported range.", "Airborne craft fuel or takeoff state is out of range.", "Airborne craft coordinates are invalid." | Moved: `AirborneCraftReason`, same sentences, asked by `MoveCrafts` of each craft in flight and by the test of a five-second tick's events. The last one is played since S15 |
| The speed of a docked craft on automatic patrol | Moved: the relaunch, same sentence. A craft that is not launched plays |
| "Craft geoscape shield stats exceed the supported range." | A guard made a refusal: `MoveCrafts`, same sentence |
| "Waypoint IDs are exhausted or collide with a saved waypoint." | A guard made a refusal: the relaunch, same sentence, for the number that it draws. The bound over every craft that may relaunch is gone |
| "Lost craft count exceeds the supported range." and the activity of a lost craft | Refused by execution: checked additions in `LoseDestroyedCraft`, the general sentence |
| "Transfer identity range is exhausted." for the crew of a lost craft | A guard made a refusal: `QueueTransfer`, same sentence, for a soldier who is evacuated. It was "Production arrivals exhaust ..." there, which the forecasts of production kept for a product until S12 |
| "Craft flight fuel values exceed the supported range.", "Item flight fuel refunds require a positive refuel rate." | Refused by execution: `CraftLogistics.Arrive` and the burn by checked arithmetic, the general sentence; the rate by `CraftLogistics`, same sentence |
| "Craft flight fuel refunds exceed ...", "Craft refuelling stock exceeds ...", "Transfer arrivals exceed the supported stock range." | Refused by execution: checked sums of the stores, the general sentence, and, until S19, what validated the shadow ("Incoming quantity for item ..."), a limit that is gone |
| The service capacities, rates and weapon values, "Facility service values cannot be negative.", "Undelivered transfer arrival requires positive remaining hours.", the stocks of research | Refused by what stays: the checks of servicing, transfers, production and research, same sentences |
| "Research arrivals exceed the supported stock range." | Played: no code asked it any more. The constant went with S11 |

- **Guards made refusals:** the five "... changed after world preflight." of the crafts have the sentences of the checks.
- **A production that uses up a craft:** in a tick `PlanReason` refuses the tick. Before, the production forecast stopped it; the answer as a
  reason, which a command gives, would have left the project without its unit and said nothing. The command still answers.
- **Two checks have no test of their own,** as the craft pass also asks it, with the same sentence: the speed at a waypoint's arrival and at
  the burn of fuel, for a craft in flight.
- **A direct five-second tick** keeps nothing unchecked: what `MoveCrafts` refuses there is named by `CraftNumbers`, by the same function; a lost
  craft, one that comes home to a UFO without a waypoint and an interception are events as before. The checks of fuel and relaunch belong to ten minutes and longer.
- **Not changed here:** a docked craft with a destination, which only a save holds, stayed in its base. Since S15 it flies.

Twelve changes, the checks above and the two of the review, were taken back in one batch, and a test failed for each. The tests that only met a budget
or a mark are gone (four of hunting, one of a craft that follows itself); the daily stock forecasts keep theirs until S13.

## S11 — The month and the entry into the world (2027-01-01)

**Commands on a shadow.** `CampaignState.RunOnShadow` is what a promoted tick and a command share: the copy, the run, the validators, the
adoption and the refusals. `ExecuteOnShadow` runs an operation of the shadow's for a command; the events that it gives back hold no object of a
campaign. `EnterCampaignWorld`, `ScheduleWorldScripts`, `ScheduleMonthlyWorldArcs`, `-Missions`, `-Events`, `ScheduleAdhocWorldMissions` and
`AdvanceMonthlyWorldAlienBases` use it. An entry that is not pending makes no shadow, as the clients ask at each opening of the geoscape. The
open quotes are no state that an adoption carries, so the entry ends them on the campaign itself (`ExpireQuotes`), after it ran and not when it is refused.

Gone: `WorldSchedulingReason`, `MonthlyWorldSchedulingReason` with the preflight "monthly world scheduling", `ArcScriptReason`, `EventScriptReason`,
`AlienBaseMonthlyReason`, what `ICampaignArcResearch` only forecast, `WorldScriptEligibility.MayMatch`, and of `MissionScriptReason` the month's parts.

**What stays.** `MissionScriptReason` with `SiteScriptReason`, for the ad hoc scripts of a debriefing's event: only the trial of
`InstantEventReason` asks it (`TimeEffects.ProvesAdhocMissions`). `ReserveOperationBaseCreation` serves it and the interception. Their bounds are
literals, 4,096 scripts and 100,000,000 steps (1,000,000 in the fixtures until S14), so their three sentences are bounds now and no marks.

**Each deleted sentence with its reason** (ADR 0058). The sentences that the kept proof still has are named too, for the month and the commands:

| Sentence | Reason |
|---|---|
| The work limits of arc, mission and event scripts, of "Alien base monthly processing ...", of a script's base targeting and of new operation bases | Played |
| "Arc scripts exceed the supported reference limit.", "Arc research exceeds the supported automatic-topic limit.", "Alien bases or mission sites exceed the supported population limit." | Played |
| "Site mission location history exceeds the supported limit." | Played in the month; the reference has no limit, and neither has a save |
| "Site mission script region listing and selection timelines disagree." | Played where a listed region has a weight. Where none has, the reference draws without end: a guard made a refusal, "Site script has no selectable candidate region." |
| "Arc research score exceeds the supported range.", "Mission script run counter is exhausted.", "Mission script condition is outside the supported range.", "A mission script's first wave spawn timer ...", "Mission operation base activity ...", "... birth sequence is exhausted." | Refused by execution: checked arithmetic, the general sentence; the activity by its own |
| "Arc research diary exceeds its supported population or identity range." | A guard made a refusal: `AppendResearchDiary`, "Research diary exceeds ...". It was "Research diary capacity was not reserved before the transition." |
| "Arc research requires a headquarters base.", "Required arc research '...' does not exist." | Moved: `ICampaignArcResearch.Grant`, same sentences |
| "Required event '...' does not exist.", an event's timer, its count and weights past the range | Refused by execution: `WorldEventScriptSelection` and `Schedule`. An event that an earlier script of the month spawned has no weight any more, as in the reference |
| "Mission scripts share label ...", "Mission script delay exceeds the supported range.", "Mission script cannot locate a valid player base region.", "Mission script strategy has no table for its selected region." | Moved: `RunMissionScriptCommands`, `Delay`, `SelectBaseTargetMission`, same sentences. A delay is refused for the sum that is drawn |
| "A mission script reaches a mission, region or race ...", "Mission script strategy references an unavailable region." | Moved: `RunMissionScriptCommands`, the first sentence for both |
| "Site mission script references an unavailable region.", "Site mission script cannot locate a player base region.", a site mission without waves | Moved: `SiteScriptCandidates`; the waves by the boundary's sentence |
| "Alien mission IDs or population exceed the supported limit." | The population moved, same sentence; a held number refused by its draw, an exhausted counter by the general sentence |
| "Mission operation base identity is ambiguous." | Moved: `InitializeMissionOperation`, same sentence. The first of two bases that share a marker and number plays, as in S7. The interception's forecast asks `MissionOperationReason` |
| "Mission operation references an unavailable alien base deployment." | Moved: `PlanMissionOperation`, same sentence, which the interception's forecast calls too |
| "Mission script strategy cannot refresh an empty region distribution." | Played in the month: the strategy gives no region and the script fails, as in a build of the reference without asserts (`AlienStrategy::chooseRandomRegion` asserts, `processCommand` returns false; ADR 0045). The debriefing's proof keeps it |
| "Earlier mission scripts can exhaust a required strategy region table." | Refused by execution where such a table is drawn: "Mission script strategy has no table for its selected region." |
| "Site mission script has no valid mission distribution." | An empty list fails the script, as in the reference; a mission that is not defined is refused by execution, by the boundary's sentence |
| "Site script generated mission is outside its candidate list." | Played where the generated mission has a valid area, as `processCommand` tries it first. Where it has none the reference reads past its list: refused by execution, "Site script generated a mission outside its candidate list that has no valid area." |
| "Cannot spawn mission site, invalid spawn zone." | Refused by execution, same sentence: `WorldMissionSiteSelection.Candidates` |
| "Mission operation base IDs are exhausted or collide.", "... marker is another kind ...", "... hunting timer cannot be negative." | Refused by execution: `SpawnMissionAlienBase` with the sentences of an objective's base, and the draw |
| "Alien base upgrade hunting timer cannot be negative.", "Alien base upgrades can collide with another world target's marker identity.", "Alien race evolution reaches the reference 100-transition limit." | Moved: the upgrade that is drawn, same sentences |
| "Monthly world preflight failed after calendar advancement: ..." | Gone: what execution refuses there refuses the month's tick |

- **A refusal follows the draws,** in the month as in the commands: a race, a mission, a region, a delay, an event or an upgrade that is not drawn
  refuses nothing. So the command also plays past a number that no script draws, which S7 had left to this slice.
- **Invalid data in a command** (a weight past the range, a base's zone that is empty) now blocks it. It threw before, and a throw stops the campaign:
  `EnterCampaignWorld` caught it only around the forecasts.
- **An upgrade of a base that shares its marker and number** takes what names them only if it is the first, which a load finds.
- **The interception's forecast** answers with a reason where the plan of its operation base throws; the step itself runs on the campaign. So does the
  debriefing's forecast of a landed UFO's loss. A retaliation whose region leads to one that no rule defines has a sentence of its own where the
  start of the mission reads the region. Any other begins interrupted, in the first region, as a load leaves it (ADR 0045), so that the battle can end.
- **An overflow in the month's accounts** is named "the month's tick", no longer "the month's scheduling", which the commands keep.
- **The proof has a test for each of its refusals** (`StrategicEventProofTests`), by scripts that the trial of the event does not run. The review of
  the fixes found six without one (the condition, the month of a timeline, weights, an ambiguous operation base, the bases' population, the empty
  region distribution); they are there since S12.
- **The proof is not wider than before:** what the debriefing itself changes can still make a script eligible that it did not see (ADR 0058).

Some twenty-five of the moved checks were taken back in one batch, and a test failed for each (`StrategicMonthPromotionTests` and the classes of the
scripts). The tests that only met a budget or a limit that plays now assert that it plays, or are gone (the monthly bases' two, one of the sites' history).

## S12 — Production, transfers and servicing (2027-01-01)

Gone: `CampaignProductionStockForecast` and the five other files of production's forecasts and preflights, `CampaignProductionCraftPreflight` (its
`ProducedCraftLogistics` is beside `ProduceCraft` now), `ProductionOutputEnvelope`, `ProductionAccountingCapacity`, `PreflightTransfers`, `TryForecastRearm*`,
`ForecastFollowers`, the counters' forecasts for production, the mark "production price scripts" and ten budgets.
The preflight "research and production" is "research" now and asks nothing below a day (S13). The one that refused before a tick of an hour is none
any more: what a production does in a tick refuses the tick where it does it.

**What stays.** `PreflightServicing` as `ServiceLimitation`, which only `CampaignReadinessQueries` asks: it looks at every craft and facility as it
stands, as before, so the screen can name a value that no tick uses. `ProductionRuleInvalid` for the start of a production, and `PlanReason`, run on the campaign itself and are as strict as they were.

**Each deleted sentence with its reason** (ADR 0058):

| Sentence | Reason |
|---|---|
| The work limits of production's arrivals, accounts, staffing, soldiers, crafts, craft numbers and random history, of an arrival's items, of a craft target's removal and of "UFO retargeting" | Played |
| "Production price scripts are not proven by a forecast.", "Production and stock forecasts of the UFO retargeting inputs are not proven." | Played: marks |
| "Undelivered transfer arrival requires positive remaining hours." | Played: `Transfer::advance` delivers it |
| "Soldier arrival requires complete personal state." | Played: a base may hold such a soldier too |
| "Produced craft service values exceed the supported range." | Played until servicing uses the value; then its own sentences |
| "Production progress exceeds ...", "Research and production scores exceed ..." (an hour's), "Random production history exceeds the supported range.", "Production arrivals exceed the supported quantity range.", "Production outputs exceed the supported stock range.", "Production craft unload quantities / stocks exceed ...", "Arrival exceeds the item quantity range.", "Arrival refuelling exceeds ...", "Fallback production staffing / capacity / progress forecasts exceed ..." | Refused by execution: checked arithmetic, the general sentence, for the sum that is reached |
| "Craft production exhausts the craft identity range.", "Soldier production exhausts the soldier identity range.", "A possible soldier production template bonus ...", "Soldier production template weights ..." | Refused by execution: the draw, the general sentence; a template only when it is drawn |
| "Production arrivals exhaust the transfer identity range." | Refused by execution: `QueueTransfer`, "Transfer identity range is exhausted." |
| "Production accounting exceeds the supported range." | Moved: `StartProductionUnit` in a tick, same sentence, for the cost of a unit that begins; `CompleteProductionUnit` had it for a sale |
| "Production rule contains an unsupported negative value." | Moved for a material's quantity: `StartProductionUnit`, same sentence. A produced quantity has "Production item quantities cannot be negative." A negative cost, and a space that only a queued fallback reads, play as in the reference; a time is above zero by the content's load |
| "Random production weights exceed the supported range." | Refused by execution: the draw had it past the range; weights of zero alone are refused there now, where the reference divides by zero |
| "Production references an unresolved item or craft.", "Random production references an invalid item quantity or ID." (the ID), for a tick | Nothing reaches it: the content's load proves that each item and craft exists. The sentences stay for the start of a production |
| An unknown `spawnedPersonType` | Played: nobody is made, as in `Production::step`. The start of a production still refuses it |
| "Craft production exceeds the supported population limit.", "Soldier production ..." | Moved: `RequireProductionPopulation`, same sentences: 100,000 crafts or soldiers, which end the loop over a number of a rule or a save |
| "Production personnel arrivals exceed the supported population limit.", "Production item arrivals ...", "Production craft arrivals ..." (the last two were made of the first by `Replace`) | Moved: `RequireProductionTransfers`, same sentences, for the unit that sends one: 50,000 transfers of all kinds, where it was 100,000. The reader refuses a save of more than a million nodes, which 100,000 transfers of items or staff are; one with 50,000 of them reloads. Crafts and soldiers are three to eight times larger: since S13 a campaign that could not be read is not written |
| "Craft production ID forecasts exceed the supported population limit." | Played: a craft's own limit above |
| "Production personnel exceed the supported population range.", "Production captive populations exceed the supported range." | Refused by the validation of the shadow: "Base personnel including incoming transfers ...", "Alien containment usage for prison type ...". Since S19 both are played |
| "Arrival exceeds the personnel quantity range." | Refused by execution since S19, with the general sentence: the validation that counted the arrivals with the base's own is gone, and the sums are checked |
| "Craft service capacity / rate ...", "Craft weapon bonuses ...", "Craft weapon service values ...", "Facility service values ...", for a tick | Refused by execution where servicing uses the value: "Craft maximum fuel cannot be negative.", the bonuses' own sentence, "Invalid craft weapon maintenance values.", "Facility service values cannot be negative.", and a rate past the range by the general sentence. A negative rate plays, and so do rounds near the end of the range while no clip is there to add any |
| "Arrival provider was not preflighted." | A guard made a refusal: "An arrival's kind is not defined." |

- **A refusal follows what the tick reaches.** A project without engineers, one that stops for money or material before a value is used, and a random
  output that is not drawn refuse nothing. A day whose research leaves room for the hour's score plays, where the forecast took the worst choice.
- **The start of a production** asks for its materials before its accounts. Where both fail, the reason is the material's.
- **The moved checks** were taken back in one batch, and a test failed for each (`StrategicWorldProductionCheckTests`, `StrategicWorldHuntingTests`).
- **Commands that return items to the stores** run on the campaign itself, where a stock past its range stopped the campaign, a production's start and
  cancel after they had changed it. Each plans the stock on a copy by `PlanRefusal` now and is blocked with "A number computed in the start of a
  production exceeds the supported range." or its like: the start that uses up a craft, the cancel with a refund, a craft's weapon or vehicle taken
  off, a changed armor, a facility dismantled or built over (`StrategicReturnedItemsTests`). A sale and a transformation asked already for the
  overflow. A sale of a craft whose clips cannot be counted still stopped the campaign; it is blocked since S13.
- **The cargo of a craft that is lost with its hangar** saturates a full stock (`AddToStores`), as what a debriefing recovers does (ADR 0044). A
  refusal would leave no way on: a finished battle has none, and the window of a base's defenses can be neither saved nor left. A tick in which
  missiles hit a base without defenses plays so too, where it was refused.
- **An hour that sends or makes many** took time by the square of their number, since each new number looked at all transfers or crafts. A counter that
  is known to be above them is taken as it is (`TryNextNumber`, `TakeNumber`): 50,000 transfers took 26 s and take 2 s, 20,000 crafts 16 s and 0.2 s.
  People still take the square: each new soldier looks at the numbers and the names of all others (`NextSoldierId`, `SpawnSoldier`).

## S13 — Research (2027-01-01)

Gone: `CampaignResearchStockForecast`, `CampaignResearchStockAlternatives`, `CampaignResearchCounterPreflight`, `CampaignResearchScorePreflight`,
`ResearchScoreCapacity`, `ICampaignResearchPreflight`, `PreflightDailyResearch`, `PreflightDailyResearchDiary`, `PreflightResearchRecovery`, the preflight
"research" with its order, the last four budgets with `BudgetMarkReasons`, and `ForecastLimits.Work` and `MaximumWorldWork`, which nothing read any more.
No forecast of a tick is left: a shadow's preflight asks only what holds the clock.

**What stays.** The proof of a mission's research grant (`MissionResearchForecast`, `CampaignMissionResearch.Grant`), `CapacityReason` of the counters for
the debriefing, `ResearchRecoveryReason` for the cancel of a project and `WeightsFit` for the start of one: they run on the campaign itself and are as strict as they were.

**Each deleted sentence with its reason** (ADR 0058). No check had to move: execution had each already.

| Sentence | Reason |
|---|---|
| "Research diary forecasts ...", "Research recovery ...", "Research score forecasts ...", "Research custom counters exceed the supported work limit." | Played: budgets |
| "Strategic event weights exceed the supported range." for a day | Refused by execution, same sentence: `SelectWeighted`, for a topic that is completed and for a free one that is drawn. Every topic of the content was asked before, so one such topic refused each day of its mod, with no project at all |
| "Research progress exceeds the supported range." | Refused by execution: checked arithmetic, the general sentence |
| "Research and production scores exceed the supported range." (a day's) | Refused by execution: `AddFinishedResearch`, the general sentence, for the sum of the topics that are discovered |
| "Research diary exceeds its supported population or identity range." | Refused by execution, same sentence: `AppendResearchDiary`, for an entry that is written |
| "Research refunds exceed the supported stock range." for a tick | Refused by execution: the checked stock, the general sentence. It stays for the cancel of a project |
| "Research custom counters exceed the supported range." | Refused by execution: `CustomCounterValue.Apply`, the general sentence, in the order of the changes |
| "Research arrivals exhaust the transfer identity range." | No tick was refused with it, as the projection's reason was not read. `QueueTransfer` refuses: "Transfer identity range is exhausted." |
| "Daily research exceeds the supported world outcome limit." | Played: a limit of the projection, whose reason was not read |
| "Score bounds are reversed." | Gone with its only function, `ResearchScoreCapacity`; nothing else computes bounds |

- **A refusal follows the draw.** A day whose free topic would pass a limit is refused only when that topic is drawn: a score, a counter on its way, a third
  entry of the diary by a lookup. The forecast took the worst choice. The scores' extremes on the way are checked against the reference's own
  (`researchDailyScorePrefixRows`) by the two starts on either side of the limit.
- **The tests** of the projections assert the outcomes of the reference still, which they did beside the forecast. The order of a reward's arrivals is read from
  the base's transfers at the start of the hour. Eight that only met a budget, a projection or its limits are gone,
  and the unit tests of `ResearchScoreCapacity`.
- **The checks of execution** were taken out in one batch, and a test failed for each.

**The six findings of the review of S12's fixes** are closed:

- A number that an order, an event or a transformation takes goes through `TakeNumber` like a production's (M1). The counter was remembered as free otherwise, and a rule
  that lowered it gave the number twice. A shadow starts without what the campaign knows, so this needed a production, another giver and the rule in one tick.
- A campaign of more than 1,000,000 nodes is not written (M2, `YamlWriteOptions.MaxNodes`): the save before stays, and the player is told: by the menus, by the quick save
  of the globe and of the developer command's base screens, and by the line of the exit's save. The limit of 50,000 transfers is
  for items and staff, which come from a rule's number; its comment says so.
- Where a craft's clips cannot be counted (M3: a weapon whose clip has no `clipSize` and whose `rearmRate` is 0), they take no room in the stores (`CraftLogistics.StoredSize`).
  Dismantling or building over a store, the query of the stores, an airborne transfer, a base's damage and the debriefing's report ask that size, and a refusal there stopped
  the campaign or left a battle without an end; the reference divides by zero. What returns such clips to the stores is refused still: the sale of that craft, and the quote of a sale
  from overfull stores, which lists what the crafts carry. A quote whose numbers pass the range is blocked too.
- The comment of the test with 50,000 numbers, the sentence above on people, and two names of tests' rules (L1 to L3).

## S14 — What is left made plain (2027-01-01)

Gone: `ForecastLimits` with `Budget`, `Unbudgeted`, `UnbudgetedCeiling` and its override, and `WorkBoundDivisor` (its sentences stay in `StrategicLimitReasons`);
`CampaignCapabilityRegistry.Restriction`, `StagePoint` and `ClockPreflight`, `CampaignHandlerTable.Promotable` and `StagePoints`; the preflight on the shadow, `Restage`, both stage points
("month rollover", "event payloads") and the short check; `CampaignPreflightOrder.LastOfTheClock`; the fixtures' work bounds (`FixtureWorkBoundsEverywhere`, `ProductionWorkBounds`); the class
of marks in `tools/generate-refusal-inventory.py`; `StrategicForecastBudgetTests`. A `Preflight` is now a check of what holds the clock, asked with the next time
on the campaign before the tick, and nothing else. `CampaignState.FiveSecondShare` is a switch of its own: 1, or 97 where a test of a real mod sets it.

**No check of the clock can change within a tick,** so asking them again on the shadow, at the start, after the month and after the half hour, could refuse nothing. Checked by
reading each one's state and everything that sets it:

| Check | What sets it, and why the rest of the same tick is not held |
|---|---|
| Monthly report | The month's own level, in the tick whose check is over |
| Event window | An event's payload in the day or half hour, in the tick whose check is over |
| Containment decision | A debriefing alone, which is no tick |
| Interceptions | The five-second level, the last of a tick (`StartPendingInterceptions`), and commands |
| Battle | Commands alone |
| Landings, a base's defense and deployment | The five-second level (the craft pass, a base attack), and commands |

`StrategicLongerTickTests` holds the shape: the checks run once, on the campaign, before the tick, and a window that a level opens lets the lower levels run and holds the next tick.

**The bound of an event's proof** (`MaximumMissionScriptChecks`) is the game's 100,000,000 in tests too. "targetWork" reaches it with 1,010 scripts and 98,000 missions,
where 1,000 scripts pass; the proof of new bases with 63 scripts on a globe of 2,000 more squares, where 62 pass. Until now no test saw where the game's own bound lies.

**Two older overflows** that the review of S13 found by reading are closed. Both stopped the campaign.

- `StrategicLogisticsMath.StoresOverfull` threw `InvalidDataException` past about 21 million units, where the hundredths pass an int. `CompleteSale` and `SubmitLogistics` asked it
  outside any catch. It compares in `double` there and never fails (`Base::storesOverfull`, `Base.cpp:858`, casts to int, which C++ leaves undefined); a size that is no number
  is overfull. So a sale from such stores is blocked until they fit, as any sale from full stores is, a purchase
  that fits is taken, and a quote for stores of that size is made, which was refused.
- The quarters of a base were summed in checked `int` in `QueryStores` and `FacilityUsageRestriction`, and its other rooms wherever a command, a tick or the loss of a facility asked them:
  with two psi labs of 2,000,000,000 places no soldier could be trained and no day or month ended. Every kind of room is summed in `long` now by one function (`AvailableRooms`) and by the check of a facility's use, which leaves facilities out, and so are the
  workshops, prisons and hangars in use and the items on their way. A query shows a sum past the range as the end of the range, and a logistics quote is blocked with the sentence it had.

**When a facility may go** (`FacilityUsageRestriction`, dismantling and building over) now follows `Base::isAreaInUse` (`Base.cpp:2378-2665`) in four things that the audit of this part found or led to,
all older than it: with the storage limits enforced a facility under upgrade gives no stores (`addWithoutStores`); besides the hangars of a type, which count those still being built too, all the
hangars that are finished or under upgrade must hold all the crafts; a soldier on the way home in psi training needs a psi lab; and the first reason is that of the reference's order within that
check. `StrategicFacilityUseTests` has a case for each, and for the other rooms past the range; stores and quarters past it are in `StrategicReturnedItemsTests`. The rest of both commands is S14b's.

| Sentence gone | Reason |
|---|---|
| "Storage quantity exceeds the reference integer range." | Played: the comparison needs no int |
| "A stage point needs a level from which every tick is promoted." | Gone with the stage points |

**Code that only a preflight used.** The scan over `Campaigns/` and `World/`, by every method that returns a reason and every member without a reader, finds the test of the events, the three kept
proofs, the check before a craft's removal, and what commands and queries ask: `PlanRefusal`, `CapacityReason`, `ResearchRecoveryReason`, `WeightsFit`, `ServiceLimitation` of the
readiness screen, and the trial of an interception's outcome on copies. The preflights left none to delete. `MissionExpiryReason` and `ProjectHunting` are execution's own.
Four members had no reader in `src` for other reasons: `CraftLogistics.EffectiveSpeedMaximum` and `CampaignWorldTarget`'s `ActionUnavailable` are deleted, and `WorldDetection.BaseDetection` and
`CampaignWorld.StartInterception` stay, as tests reach the reference's numbers and an interception through them.

**The tests.** Gone: `StrategicForecastBudgetTests`, the cases with a budget, a mark, a stage point or a check on the shadow in `StrategicLongerTickTests`, `StrategicPromotionTests` and the unit tests of the
dispatcher and the registry, `AFiveSecondTickMeetsNoBudget`, and the count of the checks in the tick of a daily mission. What they proved of a refusal is asked of a handler now: an overflow, a number out of
range, invalid data and a case it cannot run, at the half hour, at ten minutes and at five seconds, refuse the whole tick, and another exception is a defect. At the test level "none" such a case stops the
campaign, as before, now with the sentence of every defect. Each change of a sum, the comparison of full stores, the one check before the tick and the bound (by 5% down and 1.5% up) was undone, and a test failed for each.

**The days** ([numbers](performance-baselines.md#without-the-preflight-on-the-shadow-phase-8-branch-6-s14-2027-01-01)): in the middle one of three runs ten saves take 23 to 73 ms a steady
day, and Rosigma `Begining` 100.8, so **the goal of 100 ms is missed there by 0.8 ms** (103 and 79.9 ms in the other runs). That save is the first after Rosigma's content is loaded, and the
runtime still compiles methods during most of its days; those with few take 56 to 79 ms. That explains a part of it, not all. At most 33 MB are allocated, of 48. S18 measures
again with a longer warm-up ("Next").

## S14b — Dismantling and building over facilities (2027-01-01)

The review of S14's fixes found differences from the reference in the two commands, most of them older than this branch. The whole of both was compared with `BuildFacilitiesState`,
`BaseView::getPlacementError`, `PlaceFacilityState`, `BasescapeState::viewLeftClick`, `DismantleFacilityState` and `Base::isAreaInUse`. `FacilityListRestriction` is the list's check, and the
view of a base's facilities (`QueryBaseManagement`) gives its answer, so the screen shows the command's own reason; `PlacementRestriction` is the place's, in the reference's order.

What the review found:

- A facility under upgrade is not dismantled, after the checks of its use and of the base's connection.
- The building queue excuses an unfinished neighbour on empty ground only, and the reason is then `STR_CANNOT_BUILD_QUEUE_OFF`.
- What the new facility requires is asked of what is left and of itself. The reference's window has no text for that reason and says `STR_CANNOT_BUILD_HERE`; so does the port. Dismantling says
  `STR_FACILITY_IN_USE_PROVIDES_REQUIRED`.
- A negative refund that the funds cannot pay blocks the dismantling, with `STR_NOT_ENOUGH_MONEY` (the reference hides OK).
- A function that the region or the country gives stays when a facility with it goes.
- Building over asks the use first, and the laboratories' reason has the reference's key.

What the comparison found besides:

- A facility without `buildOverFacilities` that the base's others forbid is not offered, nor one past a negative `maxAllowedPerBase`. Other facilities are compared where they are placed.
  The limit is asked before the required functions, as in `populateBuildList`, so a facility that fails both has the limit's sentence.
- "Upgrade only" asks each square for a facility, not the sum of their sizes; the facility on the first square gives the reason; one that is not in the new one's list is
  `STR_CANNOT_UPGRADE_FACILITY_WRONG_TYPE`; a lift gives way to a lift only, with `STR_FACILITY_IN_USE`; the tenth kind of prison or hangar under one new facility blocks it.
- A facility is dismantled by any of its squares. The lift is asked for its use only when it is the last facility.
- With the queue on, every new facility brings forward the queued ones that it reaches, not only a queued one; one that is finished at once brings none forward.
- A remainder with a negative building time blocks the dismantling; it stopped the campaign.

The port's own refusals: a negative building time, a negative item cost (which said that items were missing, and has a sentence of its own now), an item to give back that is negative or
unknown, and a reduction of the building time past the range, a large negative one included, which overflowed before.

Left out:

- **Removing a base with its last access lift** (`DismantleFacilityState::btnOkClick`, `DismantleFacilityState.cpp:235-247`). The last lift with nothing in use is refused with a sentence that
  names Phase 8. Branch 8 owns the command, by the plan's hand-off table.
- Moving a facility by Ctrl and a click with the debug password (`BasescapeState.cpp:408-412`, `PlaceFacilityState.cpp:156-192`): branch 11, by the same table.
- **An intended difference:** with Shift the reference's window stays open after a facility is placed (`PlaceFacilityState.cpp:386-389`), and the next one is placed without the list's checks,
  past `maxAllowedPerBase` too. The port's command asks the list each time, so the limit holds.

`StrategicFacilityPlacementTests` has the cases, those of a dismantled facility's remainders and of the shorter time over an old one included, which had none; each was seen to fail without its line.

| Sentence gone | Reason |
|---|---|
| "Access lift is in use.", "Facility conflicts with another base function.", "Required base function is in use." | The reference's keys in their place |

## S15 — The newborn UFO of the reference (2027-01-01)

No wave is refused any more because its UFO is born crashed or has a negative shield capacity or speed. ADR 0058, "A newborn UFO is what the reference makes of it", has the rules.

- **Born crashed:** on the ground without a damage capacity. An ordinary wave gives it its timer, a supply or an assault none; with 0 seconds it is gone in the tick of its birth. It is not
  scored and no radar finds it; as any wreck it is on the globe from its first five seconds (`Ufo::think`) and can be landed at. One that lands at a waypoint with a ground timer of 0 crashes there and is
  gone five seconds later. A living ship of a supply or an assault on the ground stays refused, as `Ufo::think` asserts that it has time (ADR 0045, S15f and S17a).
- **A negative shield capacity** gives a shield of 0 after the first five seconds, and a saved shield below 0 is lifted.
- **The speed** is the one of the reference's 64-bit build, in one function (`RuntimeUfoTrajectoryRule.ApplyPercentage`), for a birth, a waypoint and a lift. A hunter and an escort take theirs
  from the maximum alone. A maximum with its race bonus, or a hunter's product, past an `int` stays refused.
- **Off the globe:** `UfoSnapshot.RawPoint`. A step, its direction and an arrival use it, with the reference's one fold (`WorldGeometry.MoveRaw`, `Arrives`). No region or country gives the
  score of such a UFO: in its half hour, at its lift and in a fight; at a waypoint it is on the globe again. A craft does not reach it, as
  `reachedDestination` compares the numbers: it follows without an interception or a landing until the UFO is on the globe or its fuel sends it home. A save has the raw numbers, and a load goes on with them.
- **A direct five-second tick** was looked at again: a negative speed or shield cannot fail there, so neither is an event, and nothing of the kind promotes every tick (100 ticks of such a UFO,
  none promoted but that of the ten minutes). ADR 0058 has the argument.

**A craft that only a save sends off.** `Craft::think` asks no status, so a craft that is not out and has a destination flies to it, with the status it has: it takes off for 60 ticks, opens an
interception, asks for its landing, fights, and goes home. `SetDestination` keeps the status as `Craft::setDestination` does, and takes none as the destination for a patrol at half the speed;
`Launch` is the player's order, which sets `STR_OUT`. Its fuel,
its radar and the hunters ask the status, as there. Its negative fuel or takeoff, which did no harm in the base, now refuses the tick, as for any craft in flight.

**A load gives a craft its destination anew** (`CampaignWorld.SetLoadedDestinations`, by `fromSave` of `CampaignState.Restore`), as `Craft::load` and `finishLoading` do: the full speed by the rules of today, whatever
the status, and the takeoff of one that is not out where the save has no ticks left. One whose target is gone keeps its numbers, and one in the battlescape stands still, but for a craft as its target. A craft in a transfer that is bound for its base is given it too (`Transfer::load`, S16). A shadow is no load.
In the private saves no craft's speed changes by it. Tests that gave a craft another speed by hand compare with `AsLoaded`.

**A craft off the globe's range** flies, and its first step puts it on the globe.

Tests: `StrategicWorldNewbornReferenceTests` (single steps against the reference's formulas, written out there), with one each in `BattleDebriefingFinishTests` and `StrategicGeneratedMissionCheckTests`; the
tests of the sentences that are gone, and those of docked crafts that follow a base or a craft, play now. Each of the changed lines was taken back in turn and a test failed; the raw point of a leader in the event's test has its test since S16
(`ACraftDoesNotMeetAnEscortWhoseLeaderIsOffTheGlobe`).

**An intended difference** (ADR 0058): a craft has no raw point, so that one which follows a UFO more than one fold off the globe stands at the folded point, where its loss counts for the region.

| Sentence gone | Reason |
|---|---|
| "An alien mission wave whose newborn UFO is born crashed, has a negative shield capacity or a negative speed is played by the reference and not ported (Phase 8)." | Played |
| "UFO escort speed exceeds the supported range." | Played: an escort flies away from its leader with a negative maximum |
| "Airborne craft coordinates are invalid." | Played |
| "UFO site follower craft cannot change destination." | Played |

"UFO speed is invalid." and "Mission site UFO reactivation speed exceeds the supported range." stay for the lift of a UFO whose maximum with its race bonus is past an `int`.

Beside it, the base defense preview that a click on an access lift opens (`BasescapeState.cpp:416-438`) had no owner in the plan: branch 8.

## S16 — Manufacture shortcuts (2027-01-01)

A mod's `manufactureShortcut` is a project like any other: `ManufactureShortcuts.Make` makes a rule of each while the content is linked, as `Mod::afterLoad` (`Mod.cpp:2419-2443`) and
`RuleManufacture::breakDown` (`RuleManufacture.cpp:150-210`) do. ADR 0058, "Manufacture shortcuts are rules made at the load", has the rules and the differences.

- The shortcuts are made in the order of their names (by their UTF-8 bytes), each from the rules made so far. So `startFrom` and `breakDownItems` may name one whose name sorts before, and
  an entry of `breakDownItems` the shortcut itself, which then has the numbers so far. The loader refused all of these.
- A copy keeps what `breakDown` does not touch: products, category, list order and the crafts that its source needs. The crafts that a project taken apart needs are lost, as there.
- Three load errors name the rule: a name that a manufacture rule has, a time of 0 or less, and a breakdown without an end.
- `EquipmentProductionRuleCatalog.Manufacture` stays what the files declare; `ManufactureWithShortcuts` is what the linker reads. The compiled cache holds the declarations, so its format is as before, and a load
  from it makes the same rules. The game and the tests load by the same way (`InstallationContentLoader.Load`). No private mod declares a shortcut.
- The hand-off said that a warning names the shortcuts. There was none: they did nothing, in silence.

Tests: `ManufactureShortcutTests` (the rules made and the errors), `StrategicManufactureShortcutTests` (a project of one offered, started, saved, finished, blocked and refunded).

**The second review of S15's fixes** is closed in this part: a craft in a transfer that is bound for its base gets its way home anew by a load (`Transfer::load`); a test for the raw point of an escort's leader
in the test of the events; `AssertContinuesLike` plays its control on itself instead of a copy; the other targets of a load in the tests; the save matrix and ADR 0058 say what a load and a craft that burns no fuel do.

**The audit of S16 and S17** found ten (4 High, 2 Medium, 4 Low), all closed; those on transformations are in S17. An entry of `breakDownItems` that is empty or `STR_NULL` names nothing and is passed over, as in the reference;
it was a load error.

## S17 — The memorial soldier's transformation, the starting base's flags (2027-01-01)

`TransformCampaignSoldier` takes a soldier of the memorial, whom the reference offers at every base (`SoldierTransformationListState.cpp:255-262`). The screen is branch 8's.

- **Brought back:** he leaves the memorial and comes by a transfer, of 24 hours where the rule has none. The armor he died in goes to the stores where he gets another. He keeps his node of the save, without `death`.
- **A clone:** the source stays in the memorial with its death and one more in its history.
- **An item made of the dead** (`retire`): he is gone from the memorial. The reference makes the item and no clone where a rule has both, and so does the port, which refused that.
- The free living space is asked of a clone and of the dead, even where an item is made (`SoldierTransformationState.cpp:193-197`).

Compared line by line: `SoldierTransformationState` (`initTransformationData`'s checks, `btnStartClick`, `performTransformation`, `retire`), `SoldierTransformationListState`'s choice of soldiers, `Soldier::isEligibleForTransformation`, `transform`,
`calculateStatChanges`, `prepareStatsWithBonuses`, `setCraftAndMoveEquipment` and `autoMoveEquipment`, and `SavedGame::spawnEvent`. Changed by it for the living too:

- The rank falls to what the soldier type allows only where the type changes (`Soldier.cpp:1786-1818`).
- A clone has the gender, the look and the name of its source, and its nationality where the type is the same. It had drawn ones.
- A soldier on a craft that is out is not transformed (`SoldierTransformationListState.cpp:247`); he left the flying craft before.
- **The event** that a rule chooses is scheduled, for an item made as well. It was named and then lost. One that no rule defines is none, and `CampaignTransformationEventSelected` is given only for one that is scheduled.
- **A clone under `keepSoldierArmor`** has the default armor of its type. It had its source's, for nothing.
- **With `oxceAlternateCraftEquipmentManagement`** the equipment that he wears in his craft goes to the stores, also for a clone's source, and not where an item is made. `AssignSoldierToCraft` moves it too, from the old craft to the stores and
  from the stores to the new one, but not before the first month; and it refuses a soldier whose craft is out, or a craft that is out, as the screens do.
- **A second death:** a soldier who was brought back and dies again is saved with his second death, its cause or none, where the save kept the first cause. The node of the loaded save counts only where its death has the same time.
- A required item that no rule defines is not needed, and a negative number of one adds to the stock that is there. `STR_NULL` is an empty name. A negative transfer time is none.
- Eligibility with bonuses: no statistic below 0, nor health below 1; no bonus unlocks the psi skill; a pilot's armor (`isPilotArmor`) counts as a bonus.
- A statistic's change is a 16-bit number at each step, which wraps before the limits apply.

What the command cannot do is refused before its first change and its first draw: an item, a soldier type or an armor that no rule defines and a soldier who cannot be made (both stopped the campaign), an event
whose timer or count is out of range or that the save could not hold, and a stock or account past its range.

Differences kept: eligibility uses the bonuses that hold now, where the reference has those that the last screen computed; a soldier of the memorial whose save has no `death` counts as dead; an item, a type or an armor that no rule defines is
refused, where the reference throws for the item (`getItem(..., true)`) and reads a null rule for the type and the armor.

**The starting base's `inBattlescape` and `retaliationTarget`** (`Base::load`) are taken by a new campaign, and their warnings are gone.

Tests: `StrategicMemorialTransformationTests` (the dead, a second death, the starting base as the target of a wave), `StrategicTransformationTests` (the living, and the refusals with nothing changed; those of a rank, a history, a medal, a base function and a research since S19b).

| Sentence gone | Reason |
|---|---|
| "Transformation transfer time cannot be negative." | Played: none |
| "Returned armor exceeds the supported stock range." | By `PlanRefusal`, with the other stocks and the account; a full stock that the rule takes from first is played |
| "A memorial soldier cannot be transformed yet." | Ported |
| "A transformation cannot both clone a soldier and produce an item." | Played: the item is made |

## S18 — BA7, TD8 and the acceptance (2027-01-01)

**The five findings of the second review of S16 and S17 are closed.**

- *A pilot's armor did not count in a dogfight.* `PilotStats` had its own, shorter copy of `Soldier::getStatsWithSoldierBonusesOnly`. It now uses the whole one (`CampaignState.StatsWithSoldierBonusesOnly`,
  which eligibility uses too): the armor of `isPilotArmor` counts, and no statistic is below 0. The other readers of a pilot's statistics are right as they are: `SoldierPiloting.MeetsRequirements` with its
  callers counts every armor, as the reference does; the battle adds the armor and the minimums; the experience of a dogfight uses the current statistics.
- *The arithmetic of a statistic's change had few tests.* `StrategicTransformationTests` has each part now: the gained value, the drawn parts, the tens of the bravery, and the upper limit by its kind. All of it
  already agreed with the reference.
- The bonus of a removed transformation takes `STR_NULL` as an empty name; the record of S17 says which undefined rule throws in the reference; the test rule `PSI_AT_MOST_MINUS_1` has its right name.

**BA7.** [ADR 0038, "Trial copies"](decisions/0038-battle-aggregate.md#trial-copies) says what each of the four trials finds, why it stays, by which two ways a battle may write to the campaign, and which tests hold
that a trial changes nothing of it. No trial changed anything, so no code changed.

**TD8.** The exception is in `AGENTS.md`.

**Documents.** ADRs 0025, 0028, 0030, 0031, 0036, 0038, 0045 and 0048, the matrices of saves and scripting, `architecture.md`, `performance-targets.md` and the Phase 7 record no longer describe a forecast, a budget, a
mark or the preflight of a tick as existing; a decision that tells its history says so. ADRs 0033 and 0035 did already. The full health that `CraftSoldiersState` asks for has its row in the plan's hand-off table.

### The acceptance

The wide run is `python tools/verify-local.py --staging`, once, on this slice's final code (Release, `artifacts/verify/2027-01-01T140831Z-4ebb2664.json`): **passed in 2,378 s**, with 3,885 unit tests, 8,592
compatibility tests and 131 of the private corpus, none failed and none skipped.

| Point of the [plan](phase-8-plan.md#branch-6--strategic-promotion) | Result |
|---|---|
| Ticks of ten minutes and longer, and a five-second one with an event, on a shadow | Met: `StrategicLongerTickTests`, `StrategicWorldFiveSecondEventTests` in the wide run |
| A refused tick leaves the campaign as it was, with its random source; no direct tick can refuse | Met by the tests of S4 to S15 in the wide run (`AssertTimeRefused`). That no direct tick can fail is an argument (ADR 0058) with a test for each clause, no proof by exhaustion |
| No forecast of a tick but the test itself, no budget that can stop a campaign | Met (S14). The bounds that stay are limits of execution, in the refusal inventory |
| Each deleted sentence has its reason | Met: every sentence that the inventory had at the start of the branch and has no more was looked for in this record by a script, and by reading where the record names a family. A few guards of deleted code had none; they are below |
| A new strategic rule is written on the execution path alone | Met (S5 to S13). A rule that can refuse in a five-second tick also needs its event (ADR 0058, "Consequences") |
| The private saves reach the days of before, with the same states | Met: `PrivateStrategicWorldTests` in the wide run. The expected tick and reason of each first stop, and of the 40 days with every window answered, are the ones from before the branch, and each run ends in the state of a control without a shadow; so do three months with a reload at each report |
| A day meets the goal of ADR 0058 | Met once the runtime compiles nothing more: 22 to 73 ms in each of three runs, at most 34 MB. With the old, short warm-up Rosigma `Begining` took 106.7, 75.2 and 85 ms; its miss in S14 (100.8) stays recorded. [The numbers](performance-baselines.md#the-days-with-a-runtime-that-compiles-nothing-more-phase-8-branch-6-s18-2027-01-01) |
| The staged mode and the oracles | Passed in the wide run, 279 oracle tests among them. The staged mode promotes every five-second tick of the suite, and a share of them on real mods (`RealModFiveSecondShare`) |
| The hand-off rows owned by 6, the memorial's transformation by a command | Met: S15, S16, S17, and BA7 and TD8 here |
| No sentence of the inventory's Phase 8 class is this branch's | Met: two are left, the removal of a base with its last lift and the craft deployment preview, both branch 8's |
| The routine suite | Its tests passed within the wide run, in the staged mode. The full verify in the ordinary mode is run after this slice |

| Sentence gone without a word before | Reason |
|---|---|
| "Accounting bounds are reversed.", "Guaranteed score bounds are inconsistent.", "Shared flight of UFO ... differs from its recomputation.", "Mission wave work changed after preflight.", "The mark '...' is not a decided mark.", "A stage point needs a later level to check." | Guards of the forecasts, marks and stage points, gone with them |
| "Site script region lost its preflighted candidates." | Gone with the preflight (S11); a region without candidates has the sentences of `SiteScriptCandidates` |
| "Craft weapon speed bonuses exceed the supported range." | `TryEffectiveSpeedMaximum` tells it, and each caller refuses or blocks by its own sentence |
| "A shadow campaign must have the same transient registrations." | Gone in S1: each capability registers its adoption |
| "Time script provider was not preflighted.", "A promoted tick's state could not be adopted.", "A staged tick's campaign differs from ...", "The transient copy '...' is registered twice." | Still there in other words |

Tests: `StrategicInterceptionTests` and `StrategicTransformationTests` (the findings), `BattleFirstTurnTests`, `BattleCreationScriptTests`, `StrategicEventProofTests`, `BattleDebriefingFinishTests` (the trials).
Each new one failed with its rule undone.

## S19a — The branch audit: what a copy refuses (2027-01-01)

The audit's reports are R1 to R9. This part closes R8 and R9, R3-1 (the same as R4-1), R6-4 and R1-2. Their common cause: the copy of a longer tick asked more than what had been asked before the
adoption, and repaired what only a load repairs. [ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md#the-shape-of-a-promoted-tick) has the decision.

| Finding | What closes it |
|---|---|
| R8-1, two exceptions of the preflights that never mattered | `_eventWindowTick` and `_monthlyReportTick` are gone |
| R8-2, a hangar lost under an incoming craft with a crew | The crew forgets the craft that is gone, as `Transfer::load` has it (`CampaignBaseFacilityDamage`) |
| R8-3, an event that gives 0 or fewer of an item | Played: 0 adds nothing and keeps its row, a negative number can leave a stock below 0, which is saved and loaded (`AddAnyNumber`); what reads it is S19b's |
| R1-2 and R8-4, other exceptions of a tick | An `ArgumentException` of a step with good arguments stops the campaign, so that no half tick is saved; the session halts its clock or its dogfights for it and for a `KeyNotFoundException` |
| R3-1 = R4-1, a mission of an empty race interrupted by the next tick | `CampaignState.IsCopy`: a copy takes missions, links, speeds and options as they are |
| R6-4, R9-7, sums past the range | No limit on a base's people, prisoners or arriving items; a view shows the end of the range. An arrival that the stock itself cannot take still refuses its tick (S12) |
| R9-1, a base defense that fires the last free round | The rounds set aside for the stored vehicles stay |
| R9-2, the numbers of a starting craft | Judged when the campaign is made, with a reason, where the reference would play them; 0 of an item is no entry |
| R9-3, nothing between a change and the next copy | `ValidateState` is the one judge, so a promoted tick is refused instead; the tests ask it after every command and try the next tick. In the classes run it found no further state; it tried no hour, which held S19a-1, and the long battle classes had not run with it. In them it then found one state, which only a test built (S19b) |
| R9-4, research of a negative cost | Starts with a cost of 0 and ends on the next day |
| R9-5, a rubble rule larger than one square | An error of the mod's check |
| R9-6, a soldier's number taken twice | A new number passes those of the memorial too |
| R9-8, odd fields | An unknown remembered armor is none, a negative medal level 0, an armor of size 0 loads, the smallest transfer time is played. A recovery that is no number was refused by the content already |
| R9-9, checks of other types | All are `InvalidDataException` |

**Sentences gone:** "Incoming quantity for item ...", "Base personnel including incoming transfers ..." and "Alien containment usage for prison type ..." are played; "Item ... has a non-positive quantity." and
"Starting item quantities must be positive." are left with the entry of 0 alone, "The stores hold an entry of 0 of ...", which no load makes.

**The days** got shorter, as the three limits looked through all items of the mod: [the numbers](performance-baselines.md#the-check-of-a-campaign-without-its-item-limits-phase-8-branch-6-s19-2027-01-01).

Tests: `StrategicOddNumbersTests` (new); `StrategicPromotionTests`, `StrategicBaseAttackTests`, `StrategicEventPayloadTests`, `StrategicReturnedItemsTests`, `StrategicMemorialTransformationTests`,
`StrategicWorldGeneratedVariantTests`, `HostClockTests`, `CampaignStartRuleCatalogTests`. Each new one failed on the code before the slice. Tests of the three limits now show what is played.

## S19b — The branch audit: the other findings (2027-01-01)

The findings of R1 to R7 that S19a left, the ten of its review (S19a-1 to S19a-10) and the test that failed in its full verify.

| Finding | What closes it |
|---|---|
| R2-1 (High), a hunter-killer stood still over a craft that its fight destroyed | It goes on with its mission as at a waypoint, with its draws (`AlienMission::ufoReachedWaypoint`), and its hunt ends with its next destination |
| R2-2 (High), a craft with a shield capacity below 0 stopped the clock | Played: nothing recharges and the shield that it has stays |
| R4-2 (High), a hunting UFO dropped off the radar | It stays detected until its hunt ends. A script's answer without the radar's bit keeps no contact |
| R6-1 (High), a vehicle put into a craft had the weapon's own clip size, 0 for the tanks of UFO and TFTD | `CraftLogistics.VehicleClipSize`. A load gives their rounds to the vehicles made before ([ADR 0045](decisions/0045-battle-script-intentional-differences.md)) |
| S19a-1 (High), ammunition of a facility below 0 held every hour | Played: the facility gives back what is owed, down to 0, and the entry is gone |
| S19a-2 (High), a craft stayed in rearming with a clip stock below 0 | It reports the missing clip and goes on, as with none |
| S19a-3 (High), reequipping after a battle and the sale of an overfull base | `TakeFromStores` erases such an entry; the sale counts it against what the crafts hold |
| The verify's failure, "Soldier refers to a craft outside its base." | A state that only the test built: its second base held the crew of a craft that it did not have. Every way that removes a craft clears its crew. The test has the craft now |
| R5-1, R3-7, a debriefing's event or a site UFO's score that failed after the changes | Every item, region and soldier that the event may draw is asked before (`ProveEveryDraw`), and so is the score (`UfoActivityFits`) |
| R3-2, R3-8, refusals of what was not drawn | A site's research grant and a dogfight's retaliation refuse only what they draw |
| R5-2, a script's region that leads to one that no rule defines | The mission begins interrupted, as the retaliation's does |
| R4-3, no window when the radar loses a UFO that something follows | `UfoContactLost` there too, for crafts and UFOs |
| R3-4, an area far past a pole in a dogfight's step | Refused by the step's forecast, where the step itself failed |
| R2-3, the window of a UFO that is gone | The command is refused |
| R6-2, R6-3, a vehicle's ammunition | `RuleItem::afterLoad`'s three checks with the mod; one copy of the clip, its size and its number |
| S19a-4, research that needs an item whose stock is below 0 | Started, as in the reference |
| S19a-5, S19a-9, tests that showed something else than their name | Renamed, with the numbers that the event gives |
| S19a-7, staff sums that wrapped | End at the range (`FreedStaff`) |
| R3-3, R7-1, refusals without a test | They have one. Two sentences of a dogfight's retaliation, an undefined region and an undefined race, are reached by nothing, as a load repairs both |
| R1-1, R1-3, R1-4, R1-6, R3-6, R4-4, R4-5, S19a-8 | Controls run directly, a dead line gone, comments and names, two guards' sentences; the inventory's tool stops on an override that no code holds (nine were there) |
| R1-5, R3-5, R5-3, R7-2, R7-3, S19a-6, S19a-10 | Documents |

**Other readers of a stock below 0** were looked at with the same question: purchase, transfer, sale, production, refuelling in a base (in flight since S20), armor, craft weapons and vehicles, containment, base defense, scripts, the month's costs and the save. They play it as the reference does, or refuse the player's command as with none.

**The check after each command** tries the level of an hour too, after a command and after a campaign's first hours. It found nothing more in the classes run, the battle classes that finish a battle among them.

**Sentences gone:** "Vehicle ammunition slot is outside the reference range.", "Vehicle item ... names ammo slot ..., which it does not have." (the mod's check), "Mission research diary exceeds its supported population or identity range." (the one of the diary itself), and the two of R4-5 in other words.

Tests: `StrategicWorldFiveSecondEventTests`, `StrategicWorldCraftShieldTests`, `StrategicWorldUfoLandingTests`, `StrategicOddNumbersTests`, `StrategicEventProofTests`, `StrategicInterceptionTests`,
`StrategicTransformationTests`, `StrategicMonthPromotionTests`, `StrategicMissionRegionRemapTests`, `StrategicBaseAttackTests`, `StrategicWorldDetectionScriptsTests`, `StrategicWorldSiteResearchTests`, `BattleDebriefingFinishTests`, `BattleDebriefingRecoveryTests`,
`PersonnelTacticalRuleCatalogTests`. Each new one of a behaviour failed on the code before the slice; those of R3-3 and R7-1 pin what was there.

## S20 — The findings of the independent reviews (2027-01-02)

The five findings of the review of S19b, and those of two reviews of the whole branch: A-1 to A-4, B-1 to B-10.

| Finding | What closes it |
|---|---|
| S19b-1, a hunter whose next point after the craft it destroyed is on the ground lost its speed | It keeps its speed, as `Ufo::think` stops only a UFO that neither hunts nor escorts |
| S19b-2 = B-4, a refund of fuel in flight into a stock below 0 held the clock | Added; only what is taken must be there |
| S19b-3, the debriefing showed too few recovered items where the stock was below 0 | The battle keeps every stock that is not 0 |
| S19b-4, S19b-5 | The command's name in ADR 0045, a documentation comment |
| A-1, a grant refused for the items of topics that it cannot reach | Only the items that the proof asks for are tried both ways. The limit that is left is in [ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md#the-debriefing-keeps-its-proof-of-a-research-grant) |
| A-2, the window of a UFO whose retaliation mission goes with the base | Closed with the UFO, pending or open |
| A-3, the check after each command passed over the half hour, the day and invalid data of the ten minutes | It tries a day, an hour and a half hour, each on its own copy, and invalid data fails in each. In the strategic classes it found two states that only a test built (an infiltration without a zone, a topic one day from a refusal) |
| A-4, that check had no test that could fail | Its steps are traced, and a level with invalid data and a link to what is gone must throw |
| B-3, a weapon changed without the craft's hull, fuel, shield and status | `Craft::addCraftStats` and `checkup`: a greater hull begins damaged, fuel above the tank goes back to the stores, the shield is cut to the capacity without the old weapon, and the craft goes into repair, rearming or refuelling |
| B-1, a weapon changed on a craft that is out | Refused, and a vehicle and an armor too |
| B-2, a craft that was never repaired after a change of its weapon | `checkup`, as in B-3 |
| B-5, what the craft's screens do not offer | Research of the launcher, the clip, the vehicle and the armor; the types of weapon that a slot takes; who may wear an armor (type, rank, medal, bonus), but for the default one, which the button gives to all; a capacity only where the weapon changes it |
| B-8, money of an event and of the world's first day outside the month's accounts | `SetFunds`, which counts the income and the expenditure |
| B-9, an assault that lands at its base told as a lost contact | Not told |
| B-10, a facility that fired its rounds did not tell again that they are missing | The note is taken back with its first round |
| B-6, B-7 | Rows of the [hand-off table](phase-8-plan.md#hand-off-from-phase-7-and-the-audit): the hour's and the day's warnings and the windows opened once for branch 7, the screen of the finances for branch 8; the wrong sentence in the Phase 7 plan corrected |

**Found while the three commands were compared as a whole:** the first vehicle of its kind is taken off, where the last one was; a vehicle is small or large by the space that it takes; an armor of another size is asked for
the limits of its own size alone; the launcher must be in the stores before the old one comes back; and the sale of a mounted launcher asks for no capacity and leaves fuel, shield, damage and status as they are, as `SellState` does.

**Sentences gone:** "Removing this weapon would exceed craft capacity." (now "Changing ...", as it tells of a new weapon too) and "Selling mounted equipment would exceed craft capacity." (played). New: a slot that does not take the
type of weapon, and an armor that the soldier cannot wear.

Tests: `StrategicCraftCommandTests` (new); `StrategicWorldFiveSecondEventTests`, `StrategicBaseAttackTests`, `StrategicLongerTickTests`, `StrategicWorldCompositionTests`, `StrategicEventPayloadTests`, `StrategicReadinessFixtureTests`,
`BattleDebriefingFinishTests`, `BattleFinishTests`. With the changes of this part undone, each finding's test failed (but for half of A-2 and of S19b-3: S20b).

### S20b — The review of S20 (2027-01-02)

| Finding | What closes it |
|---|---|
| S20-1, the sale of a mounted hull weapon could take the craft and its crew | The craft keeps at least one point of its own hull; [ADR 0045](decisions/0045-battle-script-intentional-differences.md#stocks-vehicles-and-rubble-phase-8-branch-6-s19) has the difference |
| S20-2, the interim keys `o` and `e` stood still at the first refusal | They go on to the next choice that the command takes. `v` has another form: it puts the first vehicle of the list on or off and never went through a list |
| S20-3, no test for an open window | The test of A-2 has a minimized window too, that of a craft which chases the UFO. One in which the UFO attacks cannot be minimized, and holds the clock |
| S20-4, no test of the owed stock in a base defense | `BaseDefenseDeploymentTests`, and a save and load in the landing's test |
| S20-5, S20-7, S20-9 | The numbers of B-1 to B-3 above, two comments, the row in the plan |
| S20-6, a vehicle that the screen hides | Refused (`ignoreInCraftEquip`), put on or taken off |
| S20-8, a tank below 0 between two weapons | Played as `Craft::setFuel` does; one that stays below 0 is refused as before |

**Found by the test of S20-3:** a craft that followed a UFO which went with its retaliation mission kept its destination, a state that the check after each command refuses and that would have stopped the campaign. The mission's UFOs now go by
`DeleteUfo`, which sends the crafts home as `Target::~Target` does.

**Found by the full verify of S20:** the kept save `tftd-base-defense` had no expenditure for the first day, which the reference enters (B-8). Its two files were written anew and its four oracles captured again:
in the saves only the expenditure differs, in the oracles the same and what the reference leaves to chance (memory that it does not set, the order of the stores in the generated battle).

Tests: `StrategicCraftCommandTests`, `StrategicBaseAttackTests`, `BaseDefenseDeploymentTests`, `BattleFinishTests`. Each new test of a behaviour failed without its change.

## Left to build on

From earlier branches, by the name of the entry in their own "Left to build on" or section:

- **The shadow and its tests:** ADR 0035 with "Promotion"; `CampaignState.TimeEffects`, `CreateShadow`, `AdoptFrom`.
  Tests: `StrategicWorldTestSupport` (`AssertTimePromoted`), `StrategicPromotionTests`, `StrategicStagedTickTests`,
  `StagingVerification`.
- **The days on real saves:** `PrivateStrategicOneDayTests` (`artifacts/private-one-day-measurements.json`),
  `PrivateStrategicPromotionTests`; the benchmarks `StagedTickBenchmarks` and `CampaignTimeAdvanceBenchmarks`.
- **What must sound the same:** [branch 5](game-audio-status.md#left-to-build-on)'s "S15" (`PrivateCampaignHeardTests`).

From this branch:

- **S0:** "Found in the code while planning", above, with the old numbers of the slices.
- **S1:** `CampaignState.PromotedFrom` (the switch; tests use `StrategicWorldTestSupport.PromotedFrom` and `Direct`);
  `CampaignCapabilityRegistry.Adopt` and `Install`; `CampaignTimeProfile.PromotionPrefix` with the four steps of a
  promoted tick; `StrategicAdoptionTests`, whose lists of fields a new field joins (a live one is also given a value
  there); the levels of `PrivateStrategicOneDayTests`.
- **S2:** `StrategicWorldTestSupport.Direct` (the control) and `AssertTimeRefused`; `StrategicLongerTickTests` (the shape of
  a promoted tick); `CampaignState.ComparedShadows` (0 where a test measures
  promoted ticks);
  `SupportedRangeException` for an overflow that names its number.
- **S3:** the staged mode over the whole suite, `python tools/verify-local.py --staging`; a test of what a five-second tick
  does on the campaign itself sets `CampaignState.StageEveryTick` to false. `StrategicWorldTestSupport.Described`
  compares events in order, `AssertSameState` states with their lists in order;
  `PrivateStrategicWorldTests.AssertLikeADirectRun` runs the control of a private save.
- **S3b:** the slices' new numbers, the tables of what goes and stays, the guards and the values to check in execution,
  above. Kept proofs, by literal bounds
  (ADR 0058): a research grant (built in S6) and an event's ad hoc missions (built in S11) for the debriefing, a new operation base (S8)
  for the interception too; and without a bound the check before a craft is removed (`PlanReason`), for a production's start and
  a base defense.
- **S4:** `IFiveSecondEvents.DueEvent` and `CampaignState.DueFiveSecondEvent` (asks it in a test);
  `StrategicWorldFiveSecondEventTests` (a test for each clause and lasting state; `AssertDirect` runs the tick on the campaign
  itself), which a new event joins;
  `CloseInterceptionsOfRemovedCrafts` for any new way to remove a craft.
- **S5:** `CampaignState.FiveSecondEvents` (counts the events asked for, in a test); `CampaignTimeProfile.FiveSecondEvents`.
- **S6:** `AllocateMarkerId` (every held number of a marker), `SiteIdentityAndTimer`; the third argument of
  `WorldAlienMissionGeneration.Choose` and `Total`, a sentence for the weights; `StrategicWorldTestSupport.OutOfRange`,
  `IdentityHeld` and `AssertTimeRefusedByItsDraws` (a tick that only some seeds refuse).
- **S7:** `RequireGeneratedMissionSource`, `MissionExpiryReason(mission, rule)`, the checks of `SpawnMissionAlienBase`; `StrategicGeneratedMissionCheckTests`
  (a mission that a base sends, daily and against a craft, with one invalid value each), which a check of a generated mission joins.
- **S8:** the checks of `GenerateAlienBaseMission`, `RequireDeletableAlienBase`; `StrategicGeneratedMissionCheckTests` with the daily
  mission's own values (`weights`).
- **S9:** `TryUfoShields`, `HasInvalidLanding` (execution and the test of the events share both); `StrategicWorldUfoCheckTests` (what a UFO's
  half hour, movement and events check where they do it), which such a check joins.
- **S10:** `AirborneCraftReason` (execution and the test of the events share it); `StrategicWorldCraftCheckTests` (a craft's numbers, its loss, its
  relaunch and its use by a production), which a check of a craft joins; `WorldPosition.Fold` at the relaunch.
- **S11:** `CampaignState.ExecuteOnShadow` (a command that runs a longer level); `TimeEffects.ProvesAdhocMissions`;
  `StrategicMonthPromotionTests` (what a script of the month cannot run, each in the month, the command and the entry), which a check of a
  script joins; `StrategicEventProofTests` for the proof of a debriefing's event; `BattleDebriefingFinishTests.OutcomeArena`. A command that adopts a shadow ends by hand what an adoption leaves, as the quotes.
- **S12:** `RequireProductionPopulation`, `RequireProductionTransfers`; `PlanRefusal` (a part of a command that works on copies), for any new command that returns
  items, with a row in `StrategicReturnedItemsTests`; `TryNextNumber` and `TakeNumber` for a number drawn in a loop; `StrategicWorldProductionCheckTests` (a saved project, an arrival and a craft or facility in service with one
  value each), which a check of them joins.
- **S13:** `StrategicWorldResearchCheckTests` (what a day's research cannot do), which a check of it joins; `StrategicWorldTestSupport.QueuedTransfers`
  (how many a tick sent); `YamlWriteOptions.MaxNodes`. `TakeNumber` is how every giver of a transfer or a craft counts on.
- **S14:** `CampaignCapabilityRegistry.Preflight`, for what holds the clock and nothing else: a check asked once before the tick, with the next time; `StrategicLongerTickTests`
  for the shape of a tick. `CampaignState.FiveSecondShare`, which a test of a real mod sets to `RealModFiveSecondShare`. `StrategicLimitReasons`, the sentences of limits
  that several places or tests name. `StoresOverfull` never fails, and `AvailableRooms` sums
  any kind of room in `long`; `Shown` makes a view's number of it. `StrategicFacilityUseTests`, which a check of a facility's use joins.
- **S14b:** `FacilityListRestriction` and `PlacementRestriction`, for the base screens of Phase 8 branch 8, which also owe the command that removes a base with its last lift; `StrategicFacilityPlacementTests`, which a check of a place or a dismantling joins.
- **S15:** `UfoSnapshot.Place` (the numbers the reference computes with) and `At`, for whatever moves a UFO; `ScoreUfoActivity(ufo, ...)`, which finds no region off the globe; `Flies`, whether `Craft::think` moves
  a craft; `SetDestination` and `Launch`; `StrategicWorldNewbornReferenceTests`, whose `ReferenceStep` is the reference's move and whose `DockedWith` is a craft that only a save holds.
- **S16:** `ManufactureShortcuts.Make`, for whoever needs the rules as the game has them (`ManufactureWithShortcuts`; `Manufacture` is what the files say); `ManufactureShortcutTests`.
- **S17:** `StrategicTransformationTests` and `StrategicMemorialTransformationTests`, for the screens of Phase 8 branch 8; the name of a clone that the command leaves out is its source's, as the window's edit field begins.
  `MoveLayout` (a soldier's equipment between his craft and the stores, on copies) for branch 8's other ways on and off a craft; `ICampaignEventScheduling.ScheduleReason` for a command that schedules an event.
  `AssignSoldierToCraft` does not ask for the soldier's full health yet, as `CraftSoldiersState::lstSoldiersClick` does: branch 8's.
- **S18:** `CampaignState.StatsWithSoldierBonusesOnly`, for every screen that shows a pilot's statistics; ADR 0038, "Trial copies", for a new way from a battle to the campaign; `PrivateStrategicOneDayTests` with its
  longer warm-up, whose record tells the methods compiled in each day.
- **S19a:** `ValidateState`, which every new number of a base, soldier, craft or transfer joins with an `InvalidDataException`; `CampaignState.IsCopy`, which every repair of a load asks;
  `VerifyAfter` (a `CampaignVerificationException` in a test is a state that would stop the game ten minutes later; `ComparedShadows` of 0 turns it off where a test measures); `AddAnyNumber` for what an event gives.
- **S19b:** `TakeFromStores`, the reference's `removeItem`, for whatever takes from a base's stores; `VehicleClip`, `VehicleClipSize` and `VehicleClipsLoaded`; `ProveEveryDraw`, which a new random list of an event joins.
- **S20:** `CraftLogistics.Checkup` and `HoldsItsLoadWith`, and `IsResearched` and `CanWear`, for branch 8's screens of a craft, which show what these commands refuse; `StrategicCraftCommandTests`, which a check of them joins;
  `GrantReason` with the uncertain items.

**Handed on by the branch:** to branch 8, the command that removes a base with its last lift, the craft deployment preview, the screens of the transformations and the soldier's full health in `AssignSoldierToCraft`; to branch 11, the move of a
facility by the debug password. Branch 7's screens get `UfoContactLost` with its marker, `FacilityListRestriction` and the clock that stands at a refused tick with its reason.

## Next

**The branch is complete.** What comes after it:

1. The full verify of its last commit, in which the long battle classes run with the check after each command.
2. The merge into `main`, by the user's word.

Then [branch 7](phase-8-plan.md#branch-7--geoscape-screens), the geoscape's screens, is planned.
