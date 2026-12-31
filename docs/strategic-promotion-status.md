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
| S4 the forecasts of mission sites | Planned |
| S5 the forecasts of hunting, crafts and fuel | Planned |
| S6 the forecasts of saved missions' waves and of alien bases by day | Planned |
| S7 the half hour of the UFOs, detection, events | Planned |
| S8 the month and the entry into the world | Planned |
| S9 the forecasts of production, transfers and servicing | Planned |
| S10 the forecasts of research | Planned |
| S11 what is left made plain | Planned |
| S12 the newborn UFO of the reference | Planned |
| S13 manufacture shortcuts | Planned |
| S14 the memorial soldier's transformation, the starting base's flags | Planned |
| S15 BA7, TD8, acceptance | Planned |
| S16 branch audit | Planned |

## S0 — Planning (2026-12-31)

The scope of each slice is in the [plan](phase-8-plan.md#branch-6--strategic-promotion), the decisions in
[ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md). Nothing was built, run or measured for this slice but scans of
the source by text.

**Sizes.** Estimates in lines of source and tests together. "Changed" is what is added or edited, and is what the limit
of about 1,200 is for. "Deleted" is methods, files and tests that go whole; it costs a reviewer little by itself, but
each sentence deleted with them needs its reason (ADR 0058).

| Slice | Changed | Deleted | Slice | Changed | Deleted |
|---|---|---|---|---|---|
| S1 | 950 | 50 | S9 | 1,000 | 1,500 |
| S2 | 1,200 | 150 | S10 | 1,000 | 1,300 |
| S3 | 750 | 250 | S11 | 850 | 600 |
| S4 | 1,000 | 1,100 | S12 | 1,200 | – |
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

**Open, and stopping nothing:** whether ten-minute ticks are promoted too is the maintainer's to say
([ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md#proposed-to-the-maintainer-ten-minute-ticks-too)). A yes adds two
or three slices after S11; without an answer the branch ends as planned.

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

## Left to build on

From earlier branches, by the name of the entry in their own "Left to build on" or section:

- **The shadow and its tests:** ADR 0035 with "Promotion"; `CampaignState.TimeEffects`, `CreateShadow`, `AdoptFrom`.
  Tests: `StrategicWorldTestSupport` (`AssertTimePromoted`), `StrategicPromotionTests`, `StrategicStagedTickTests`,
  `StagingVerification`.
- **The days on real saves:** `PrivateStrategicOneDayTests` (`artifacts/private-one-day-measurements.json`),
  `PrivateStrategicPromotionTests`; the benchmarks `StagedTickBenchmarks` and `CampaignTimeAdvanceBenchmarks`.
- **What must sound the same:** [branch 5](game-audio-status.md#left-to-build-on)'s "S15" (`PrivateCampaignHeardTests`).

From this branch:

- **S0:** the table of the forecasts by slice and the list of the guards, above.
- **S1:** `CampaignState.PromotedFrom` (the switch; tests use `StrategicWorldTestSupport.PromotedFrom` and `Direct`); `CampaignCapabilityRegistry.Adopt`
  and `Install`; `CampaignTimeProfile.PromotionPrefix` with the five steps of a promoted tick; `StrategicAdoptionTests`,
  whose lists of fields a new field joins (a live one is also given a value there); the levels of `PrivateStrategicOneDayTests`.
- **S2:** `StrategicWorldTestSupport.Direct` (the control) and `AssertTimeRefused`; `StrategicLongerTickTests` (the shape of
  a promoted tick); `CampaignPreflightOrder.LastOfTheClock`; `CampaignState.ComparedShadows` (0 where a test measures
  promoted ticks); the file `StrategicWorldShortTickBudgetTests.cs` (the budgets of the short check, a case for each);
  `SupportedRangeException` for an overflow that names its number. Left open: the sentence of the mission sites' weights
  (S4); a craft whose saved position is off the globe's range, refused in the tick that launches it (S12).
- **S3:** the staged mode over the whole suite, `python tools/verify-local.py --staging`; a test of what a short tick does on the
  campaign itself sets `CampaignState.StageEveryTick` to false. `StrategicWorldTestSupport.Described` compares events in order, `AssertSameState` states with their lists in order;
  `PrivateStrategicWorldTests.AssertLikeADirectRun` runs the control of a private save.

## Next

**S4: mission sites without longer ticks' forecasts** ([plan](phase-8-plan.md#branch-6--strategic-promotion), row S4; ADR 0058, "A
forecast is deleted with a reason for each of its sentences" and "The debriefing keeps its proof of a research grant").

- Goes: `CampaignWorldSiteResearch`, the half-hour parts of `CampaignWorldSites`, `CampaignWorldSiteSpawning` and `CampaignWorldUfoSites`,
  the parts of `MissionResearchForecast` that only a tick gave it, and `ForecastLimits.RunUnbudgeted`. S0's table has the sizes and what
  stays for the short check (the UFO that becomes a site, a hunting mission's direct site).
- The record says for each deleted sentence which of the four reasons of ADR 0058 holds: played, refused by execution, a guard
  made a refusal, or moved.
- The proof of a grant gets a literal bound of 1,000,000,000 steps, for all that add to its count
  (`ICampaignMissionResearchInterruption.ValidationReason` too). A grant with between 1,000,000 and that is still taken by
  the debriefing.
- The guard of `CampaignMissionResearch.Grant` becomes an `UnsupportedTickException`.
- Weights past the range in a mission site's texture or despawn events get a sentence of their own (S2, "A sentence of another subject").
- The budget `MissionSiteDespawnChecksWork` goes with its forecast.

Uses "S0", "S2", "S3" and "The shadow and its tests" above. Open decisions: none.
