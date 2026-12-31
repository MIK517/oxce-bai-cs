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
| S1 the measurement, the profile, a cheaper copy | Planned |
| S2 every half-hour and longer tick promoted | Planned |
| S3 the staged mode, the days against direct runs | Planned |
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
| S6 | 500 | `CampaignWorldAlienBaseCleanup` (210), `CampaignWorldAlienBaseGeneration` (90), `CampaignWorldMissionInterruption` (65) | `CampaignWorldMissions` (590), `CampaignWorldObjectiveBases` (260), `CampaignWorldAlienBaseHunting` (180), the newborn hunters, leaders and escorts (475), `CampaignWorldGeneratedWaves` (115), `CampaignWorldInfiltration` (110) |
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
- A negative maximum speed is refused by the short check in `CampaignWorldHunting`, `CampaignWorldUfos`
  (`TryUfoLiftSpeed`, which execution uses too), `CampaignWorldMissions` (`NewEscortSpawnReason`),
  `CampaignWorldNewbornHunting` (twice), `CampaignWorldNewLeaderFlight`, `CampaignWorldNewLeaderPursuit` and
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

## Next

**S1: the measurement, the profile and a cheaper copy** ([plan](phase-8-plan.md#branch-6--strategic-promotion); ADR
0058, "The level is the half hour" and "The test switch and the staged mode").

- A test switch (an `AsyncLocal`, no option of the player's) for the level from which ticks are promoted.
  `PrivateStrategicOneDayTests` measures the staged saves as today, from the half hour, and from ten minutes: time,
  allocation, promoted ticks. The last is a number for the proposal to the maintainer and decides nothing.
- `CampaignTimeProfile` records a promoted tick's copy, handlers and adoption.
- Measure in Release with nothing else running: a loaded machine gave times 3 to 10 times too high before, while the
  allocation agreed.
- Then make the copy cheaper in the ADR's order, only as far as the half hour's goal needs: at most 25 ms more than
  today and at most 32 MB a steady day, under 0.6 s. If it is still missed, record the number with its reason and go on.
- The first measure gives each capability an operation that takes its state over from the shadow's, in place of
  `Restore` and `Transient` at adoption.
  `StrategicPromotionTests.AMarkedTickRunsOnAShadowAndIsAdoptedLikeAnUnmarkedControl` counts three restores and then
  sees two; its craft on the way to a target holds the destinations.
- Write the goal to `docs/performance-targets.md`, the numbers to `docs/performance-baselines.md` and here, and the ten
  minutes' numbers into ADR 0058's proposal.

It changes no rule and no refusal: without the switch every tick runs as before. "None", direct longer ticks with the
short check, is S2's. A cheaper copy also serves the ticks promoted today, so the staged mode and the promotion tests
run with it.

Uses "The shadow and its tests" and "The days on real saves" above. Open decisions: none.
