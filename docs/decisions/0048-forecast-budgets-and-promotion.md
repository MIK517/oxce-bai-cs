# ADR 0048: Forecast work budgets mark; then every half-hour and longer tick is promoted

Status: accepted for Phase 8 (planning slice, 2026-12-13; maintainer's choice). Part 1 is Phase 8 branch 1 S1, part 2
is branch 6 ([Phase 8 plan](../phase-8-plan.md)), whose [ADR 0058](0058-longer-ticks-on-a-shadow.md) carries it out and
goes further: the maintainer left the level to the branch on 2026-12-31, and since its S5 ten-minute ticks are promoted too, and a
five-second tick by a test of its events. With them part 1 ends: no forecast runs on the campaign before a tick, so there is
no budget to exhaust and no mark to set; its S14 deleted `ForecastLimits` and the marks, so part 1 below is history. Its S1 made the measurement that part 2 asks for. Amends
[ADR 0035](0035-staged-ticks-on-a-shadow-copy.md) ("Forecasts kept").

## Context

A strategic tick is preflighted before it changes anything: forecasts prove that its handlers will complete, and a
tick they cannot prove carries a mark and runs on a shadow copy that is adopted (ADR 0035, "Promotion"). The
forecasts charge a work budget (`ForecastLimits.Work` and the per-family bounds, `ref long work` in 110 methods); a
forecast that exhausts it refuses the tick with one of 59 work-limit sentences ("exceeds the supported work limit",
"exceeds the supported discovery work limit"), and a
refused tick never passes, so the campaign stops for good ([audit](../project-audit-2026-12-13.md), ST1).

Measured on 2026-12-13 ([performance
baselines](../performance-baselines.md#audit-measurements-before-phase-8-2026-12-13)):

- The vanilla saves stand 1,000–5,000 times below every bound; Rosigma `Middle.sav` and `_autogeo_.asav` only 5–10
  times (the production population forecast that new hunter-killer UFOs charge peaks at 100,000–200,000 of
  1,000,000 in one day). A longer or larger campaign can reach a bound.
- Rosigma already promotes all 48 half-hour ticks a game day (its global `detectUfoFromCraft` script marks them): a
  steady day costs 36–64 ms and 11–16 MB in Release, under the reference's 80 ms one-day frame.

The forecast layer is 3,878 lines of forecast files and 2,186 lines of forecast-named methods; every strategic
feature that runs in a tick is written twice while it stays (ST3).

## Decision

**Part 1 (branch 1).** A forecast that exhausts its work budget returns a mark, not a refusal: the tick is promoted
and runs on a shadow, whose execution needs no forecast.

- **Sorted by return site.** The slice sorts every return site of the 59 work-limit sentences (one sentence can
  cover two bounds: "New UFO retargeting exceeds the supported work limit." is returned both for `ForecastLimits.Work`
  and for a population over 1,000,000, `CampaignProductionPopulationForecast.cs`) into budgets a forecast charges
  (they become marks, one mark reason per family, listed as the world's marks are in `CampaignWorld.WorldMarkReasons`)
  and bounds the execution itself needs, where a loop or an identity would overflow or never end (they stay refusals,
  in the inventory's bounds class).
- **The pass stays complete.** Execution read the pass the preflight built (ADR 0035; `CampaignWorldPreflightPass`, gone since
  Phase 8 branch 6 S10, as no handler reads one any more; the ceiling below still holds for the forecasts that are left).
  The shadow repeats the tick's preflight, and there a forecast runs with its work budget lifted to 1,000 times its
  bound (`ForecastLimits.UnbudgetedCeiling`), so the pass execution reads is complete on any save the budgets were sized
  for. The ceiling is not unbounded because not every forecast does only execution's work: some charges are products of
  save and rule values, and the proof-style forecasts (the region proof, the spawn land search, the research branch
  enumeration) can do far more than the execution they prove. A forecast past the ceiling refuses the tick on the
  shadow with nothing changed (S1 audit, H1 and M3). Execution bounds still apply on the shadow. The real campaign's
  preflight still stops at the budget and marks. The battle debriefing's research grant, a one-off check whose grant
  follows at once, runs with the same lifted budgets (S1 audit, M2).
- **At a stage recheck too.** ADR 0035 refuses a mark found after a stage point of a tick that had none. For a budget
  mark this would keep the cliff where budgets were exhausted before (a month tick's later levels, audit ST1). A stage
  recheck runs before any real change, so a budget mark found there promotes the whole tick instead: the stage shadow
  is dropped and the tick runs from its start on a promoted shadow. Other marks found at a stage point stay refusals.
  (Until Phase 8 branch 6: only a tick that is already on a shadow has stage points since, [ADR 0058](0058-longer-ticks-on-a-shadow.md).)
- **Regression check.** `PrivateStrategicOneDayTests`' headroom measure becomes a check: with the bound divided past a
  save's peak the day now completes by promotion in the undivided day's state, and the headroom per save (the largest
  divisor at which no preflight meets a budget, with the bound on the campaign budget's peak charge it gives) is
  recorded in its JSON artifact. The
  divisor (`ForecastLimits.WorkBoundDivisor`, now `[ThreadStatic]`) becomes an `AsyncLocal`, as AGENTS.md asks of test
  switches.

**Part 2 (branch 6; the level amended by [ADR 0058](0058-longer-ticks-on-a-shadow.md#the-level-is-ten-minutes)).** Every
half-hour and longer tick runs on a shadow and is adopted; the five-second level keeps
its own preflight (17,280 ticks a day are too many to copy; it has the test of its events instead since branch 6 S5). The forecasts whose only job is to prove those ticks,
and their work-limit and "requires world simulation" sentences, are deleted. Conditions, checked at the branch's S0:

- the allocation of a vanilla and a Rosigma game day with every tick promoted is measured against the
  [performance targets](../performance-targets.md); if it is over them, the branch first makes the copy cheaper
  (copy the capabilities a tick can change, or copy on write), and measures again;
- a forecast is deleted only once execution no longer reads what it put in the pass: each pass entry it fills is
  computed by execution itself or by a check that stays;
- the staged mode (`OXCE_VERIFY_STAGING=1`) and the oracles pass before and after the deletion;
- ADR 0035's "Forecasts kept" is replaced by what remains.

## Consequences

- No campaign stops for good on a forecast budget once part 1 lands, at a stage point included; a tick past a budget
  costs one shadow copy. An execution bound can still refuse a tick, as before.
- The refusal inventory's bounds class shrinks in part 1 and the forecasts' sentences go in part 2; a strategic rule
  that runs in a tick and is added after part 2 (the newborn wave case) is written once, on the execution path.
- A promoted tick was not profiled per handler (`CampaignTimeProfile` recorded its preflight only); part 2 added the
  shadow's time to the profile.
