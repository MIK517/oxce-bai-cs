# 0035: Staged ticks on a shadow copy

Status: accepted for Phase 6 branch 6 (2026-10-17). Since Phase 8 branch 6 S2 every half-hour and longer
tick is promoted ([ADR 0058](0058-longer-ticks-on-a-shadow.md)), so in the game no tick is staged on a shadow that is thrown
away: the stage points below are rechecked on the promoted tick's own shadow, with the short check after the half hour. S3 took the
discarded shadow out of the code: "Shadow copy", "Random state" and "Real tick" below describe what Phase 6 and 7 had. S5 of that
branch promotes from ten minutes, and a five-second tick by a test of its events, and takes out the promotion by a mark; S6 to S13
delete the forecasts, and S14 rewrites the stage points and "Forecasts kept" here. Until each is built, the text below says what the code does.

## Problem

Each tick is preflighted once, completely, before it changes anything, so a tick the port cannot
simulate is refused atomically ([ADR 0025](0025-strategic-time-and-mobile-save-ownership.md),
[ADR 0033](0033-shared-per-tick-flight-projection.md)). The preflight reads the state as it is
before the tick and forecasts whatever earlier handlers in the same tick change.

On a month-boundary tick, `GeoscapeState::time1Month` runs first. The same tick then falls through
the day, hour, half-hour, ten-minute and five-second handlers. The month changes a lot of what
those handlers read: new missions and alien bases from `determineAlienMissions`, psi stats, funds
and score histories, country funding and pacts, a discovered alien base, months passed. Most of
these outcomes are random. A due event payload (`GeoscapeEventState::eventLogic`, in the half-hour
handler) also changes research, funds, stores, crafts and personnel before the ten-minute and
five-second handlers run.

Forecasting all of this in the single preflight would mean outcome envelopes for every month
effect that a later handler reads. That is the same forecast growth that left branch 4c with named
restrictions R4–R6
([4c closure](../phase-6-world-integration-plan.md#branch-4c-closure-2026-10-11)), and it would
apply to every month. The [Phase 6 plan](../phase-6-plan.md#work-required-before-the-first-new-gameplay-action)
forbids running scripts speculatively, rewinding random choices or inventing rollback to discover
eligibility. The 4c closure rejected transactional ticks because execution handlers do not detect
boundaries themselves: the boundary reasons live only in the preflight.

## Decision

A tick that contains a stage point is preflighted in stages. Every stage is checked by the existing
preflights, used as designed, on the state that stage really starts from.

- **Stage points.** A stage point falls between two trigger levels of the fallthrough. There are
  two: after the month handlers (the rest of the tick is checked with `highest = OneDay`), and after
  the half-hour handlers when an event payload is due (the rest with `highest = TenMinutes`). The
  event handler is the last half-hour handler, so both points fall on level boundaries. Handlers
  before the first stage point are checked by the ordinary preflight with the tick's real
  `highest`. That check is conservative for the later levels: stage two checks them again.
- **Shadow copy.** To check a later stage, the campaign is copied into a shadow: the save-neutral
  snapshot restored with `CampaignState.Restore`, and the transient state that saves drop, which each
  capability copies through a named `Transient` registration. It also gets the same selected speed. The shadow first repeats the
  tick's own preflight, because execution reads the pass that preflight builds, then runs the handlers
  down to each stage point and preflights the rest of the tick there. It is discarded, together with its
  notifications.
- **Random state.** The shadow draws from the campaign's own random source, and the source's state is
  put back when the shadow is done (`IStatefulRandomSource.Restore`, the same contract saves use). The
  real tick then draws exactly the values the shadow drew. A shadow never runs five-second handlers or
  dogfight steps, so the interception objects it shares with the original are only read.
- **Real tick.** If any shadow stage refuses, time stops before the tick with that reason and the
  real campaign is untouched, random state included. Otherwise the real tick runs. At each stage
  point it computes the remaining preflight again on real state, because execution reads that
  pass. The result must agree with the shadow's; a mismatch is a determinism defect. It throws, and
  because the higher levels have already run, the campaign refuses every later command.
- **No rollback.** The real campaign never runs a handler it may have to undo. Speculative work
  happens only on the shadow, which is an exact copy and has no observable effects. This amends the
  Phase 6 plan rule for exact shadow staging only: the shared random source is put back to the state it
  had before the shadow drew, and no real draw happens in between. That relies on `State` and `Restore`
  capturing all of a source's state, which `IStatefulRandomSource` now requires. Probabilistic guesses,
  partial undo of real state and any other rewinding of the random source stay forbidden.
- **Completeness of the copy.** Anything a handler or preflight reads must be in the snapshot or in
  the declared transient capture. A capability that adds state outside both must add it to the
  transient capture. The staged mode, for tests alone (`CampaignState.StageEveryTick`; `OXCE_VERIFY_STAGING=1` turns it
  on for a whole test run), promotes ten-minute and five-second ticks too: every one on the fixtures, a part of the
  five-second ones on the private saves ([ADR 0058](0058-longer-ticks-on-a-shadow.md#the-test-switch-and-the-staged-mode)). The test
  assemblies compare a new shadow's snapshot with the original's (`CampaignState.CompareNewShadows`): the first two of
  each campaign, in the staged mode all. Both are compared as they are, lists in their order and with no load in between, so a
  part that `Restore` drops shows, as long as the snapshot has it; state in neither the snapshot nor a transient copy does not. That a shadow ends where the campaign would is checked against runs that make
  none (the level "none"), events and final snapshots included. Tests that measure the cost of ticks, ask what a short tick does on the
  campaign itself or record every random draw turn the mode off for themselves. The transient state each capability copies is listed in
  the [branch 6 status](../strategic-campaign-cycle-status.md#s2--staged-ticks-2026-10-17).

## Consequences

- The `MonthBoundary` and `EventPayloadReason` refusals can be lifted without month-effect
  forecasts. A later handler that cannot handle a month outcome refuses through its ordinary
  preflight, before the month is applied.
- Cost is one shadow copy per staged tick: once a month, plus ticks with a due event. Branch 4c
  measured whole-state capture at 0.03 ms and restore at 0.27 ms (TFTD `Middle.sav`). Ordinary ticks
  are unchanged, so ADR 0033's per-tick budget still holds. Branch 6 S2 measures the staged tick.
- Preflights keep their single-state contract. No preflight learns about stages; only the
  dispatcher boundary does.
- Instant despawn events (`SavedGame::canSpawnInstantEvent`) run inside the half-hour site handler,
  before the event countdown handler, so their stage point does not fall on a level boundary.
  Branch 6 S5 either generalizes stage points to handler positions or shows that the event handler's
  own preflight covers the payload. It records the choice here. *Choice (S5):* neither. A
  half-hour tick where a payload can run has a stage point after its level, so the shadow runs the
  whole level, despawn and countdown payloads included, before real state changes. That is a tick
  with a due event, a site within half an hour of expiry, a mission whose wave is due, a mission the
  preflight generates this tick, or a month: the only ways a site can be born and despawn in one
  tick. A payload failure inside the level, or a later site's research grant that a payload left
  without capacity, fails the shadow and refuses the tick; the rest of the tick is preflighted again
  on the state the payloads leave. Staging every half-hour tick would cost about 1 MB of copies each
  (48 a day), which the allocation budgets reject.
- The 4c restrictions R4–R6 are re-evaluated against this mechanism in branch 6 S9
  ([plan D5](../phase-6-campaign-cycle-plan.md#decisions)).

## Promotion

Accepted for Phase 7 branch 8 (S12, 2026-12-06), as [ADR 0038](0038-battle-aggregate.md) decided. The shadow also carries the
named restrictions that a forecast cannot prove.

- **The level** (Phase 8 branch 6 S2). A tick whose highest level is the half hour or longer is promoted without a mark. The
  campaign checks only what holds the clock, and a refusal by the shadow's preflight is the tick's. The marks below decide for
  ten-minute and five-second ticks alone. S5 of that branch puts the level at ten minutes
  ([ADR 0058](0058-longer-ticks-on-a-shadow.md#the-level-is-ten-minutes)).
- **The mark** (gone with S5 of that branch: a five-second tick is promoted by
  [a test of its events](0058-longer-ticks-on-a-shadow.md#a-five-second-tick-is-promoted-by-a-test-of-its-events), and no forecast runs on the
  campaign that could set one). A restriction is registered with `CampaignCapabilityRegistry.Restriction`. Its reason is an unproven mark, not a
  refusal: the preflight goes on to the later checks (a hard refusal still stops the tick) and builds the pass execution reads.
  A tick with no mark is checked and run as before, with no extra allocation.
- **The promoted tick.** A tick with a mark is not run on the real campaign. A shadow is made (the copy above), repeats the
  tick's preflight and runs every level, the five-second one included, with each stage point's recheck on its own state. A
  failing recheck refuses the tick; it does not fault the campaign, which the shadow alone has run.
- **Adoption.** If the handlers complete, the campaign takes the shadow's state: its clock and counters, histories, graph and
  every capability's state and its notifications. The shadow passes the validators first; one that fails them refuses the tick. Nobody
  uses the shadow afterwards, so its state is moved, not captured and restored (Phase 8 branch 6 S1, [ADR 0058](0058-longer-ticks-on-a-shadow.md)):
  a capability with state registers an `Adopt` that takes over all that its `Restore` and `Transient` do, and one that has state but no
  `Adopt` does not install. An open logistics quote belongs to its actor and stays the campaign's. The random source is the one the
  shadow shared, so it is already where the tick left it. The real campaign never ran the tick, so nothing is undone and
  "no rollback" holds.
- **Refusal.** A handler that meets a case it cannot run throws `UnsupportedTickException` (an `InvalidDataException` or an
  `OverflowException` refuses the same way). The tick is refused with the reason, before it, with the campaign untouched and the
  random source put back, as for a staged refusal. A defect (any other exception) is not refused: the random source is put
  back and the exception reaches the host.
- **Shared state.** A shadow shares no state a promoted tick changes. The `PromotionGuard` a capability could register for such
  state (its mark then stayed a refusal) had no user since the branch 8 audit (X-H2) and is
  gone (Phase 8 branch 1 S17): the world copies its open and pending interceptions to the shadow, each with its craft, one copy of each
  UFO and a step view of the shadow, which reads the shadow's own windows (`CopyInterceptionsTo`), so a promoted tick plays with every dogfight minimized as the
  reference's timer does (`GeoscapeState.cpp:778-786`), a refused one leaves the campaign's windows as they were, and adoption
  copies the shadow's windows back bound to the campaign. Everything a tick leaves on the shadow is handed over, so none is refused after it
  ran (the `AdoptionGate` that did so had no user since S15e and is gone). The base-defense window,
  which parks its UFO with no destination and is not saved, is handed over with the live UFO record (`MoveTo` moves
  the record and copies the window with `CopyWindowsTo`; the shadow's validation lets that one UFO have no destination, and one that is crashed or destroyed, since a shot down UFO loses
  its own, `DogfightState.cpp:1171`, which no save shows). A mark found after a stage point leaves the tick
  promoted: only a tick on a shadow has stage points.
  Adoption gives the campaign its own copy of each base.
  The test-only counter `CampaignState.PromotedTicks` (an `AsyncLocal`, so per test flow and no process-wide state) counts the
  adopted ticks for `AssertTimePromoted`; the simulation increments it and reads nothing from it.
- **Forecasts kept (S14).** Amended by [ADR 0048](0048-forecast-budgets-and-promotion.md) (Phase 8): an exhausted
  work budget is a mark, and branch 6 deletes the forecasts of every tick, but for the three proofs that a debriefing and an
  interception ask for and the check before a command removes a craft ([ADR 0058](0058-longer-ticks-on-a-shadow.md#no-budgets-and-no-marks)).
  The production stock, craft and staffing forecasts stay, with their refusals for what they bound
  exactly (ranges, identities, work), because a tick they prove is not marked and so skips the shadow copy: the plan row's
  "deleted" meant their unproven cases. Those 17 cases return one mark (`ForecastLimits.RetargetingInputsUnproven`) and the tick
  runs on the shadow with the crafts as they stand; an exact forecast is not rebuilt for them.
- **Cost.** One shadow copy and one adoption per promoted tick: 0.4-2.0 ms and 0.1-0.8 ms on the staged saves (Debug build,
  [status record](../battle-scripts-corpus-status.md#s12-shadow-promotion-the-mechanism-2026-12-06)). Ordinary ticks are
  unchanged. `CampaignTimeProfile` records a promoted tick's copy, preflight on the shadow, handlers, validators and adoption;
  the present numbers are in the [baselines](../performance-baselines.md#every-half-hour-and-longer-tick-promoted-phase-8-branch-6-s2-2026-12-31).
