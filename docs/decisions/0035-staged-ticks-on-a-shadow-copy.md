# 0035: Staged ticks on a shadow copy

Status: accepted for Phase 6 branch 6 (2026-10-17). Since Phase 8 branch 6 a shadow is adopted or thrown away whole: every tick of ten
minutes and longer is promoted, and a five-second one by a test of its events ([ADR 0058](0058-longer-ticks-on-a-shadow.md)).
No preflight but that of the clock is left, and so no stage points. "Shadow copy", "Completeness of the copy" and "Promotion" below say what the
code does; "Problem", "The stages of Phase 6" and "Consequences" record why the shadow was made.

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

- **Shadow copy.** The campaign is copied into a shadow: the save-neutral snapshot restored with `CampaignState.Restore`, and the
  transient state that saves drop, which each capability copies through a named `Transient` registration. It also gets the same selected speed.
- **Random state.** The shadow draws from the campaign's own random source. If the tick is refused, the source's state is put back to what it
  was before the shadow drew (`IStatefulRandomSource.Restore`, the same contract saves use), and no other draw happens in between. That relies on
  `State` and `Restore` capturing all of a source's state, which `IStatefulRandomSource` requires.
- **No rollback.** The real campaign never runs a handler it may have to undo. Work that may fail happens only on the shadow, which is an
  exact copy and has no observable effects. This amends the Phase 6 plan rule for exact shadow copies only: probabilistic guesses, partial
  undo of real state and any other rewinding of the random source stay forbidden.
- **Completeness of the copy.** Anything a handler reads must be in the snapshot or in
  the declared transient capture. A capability that adds state outside both must add it to the
  transient capture. The staged mode, for tests alone (`CampaignState.StageEveryTick`; `OXCE_VERIFY_STAGING=1` turns it
  on for a whole test run), promotes the five-second ticks without an event too: every one on the fixtures, a part of
  them on the private saves ([ADR 0058](0058-longer-ticks-on-a-shadow.md#the-test-switch-and-the-staged-mode)). The test
  assemblies compare a new shadow's snapshot with the original's (`CampaignState.CompareNewShadows`): the first two of
  each campaign, in the staged mode all. Both are compared as they are, lists in their order and with no load in between, so a
  part that `Restore` drops shows, as long as the snapshot has it; state in neither the snapshot nor a transient copy does not. That a shadow ends where the campaign would is checked against runs that make
  none (the level "none"), events and final snapshots included. Tests that measure the cost of ticks, ask what a five-second tick does on the
  campaign itself or record every random draw turn the mode off for themselves. The transient state each capability copies is listed in
  the [branch 6 status](../strategic-campaign-cycle-status.md#s2--staged-ticks-2026-10-17).

## The stages of Phase 6

Gone: the discarded shadow in Phase 8 branch 6 S3, the stage points in S14. A tick with a stage point was preflighted in stages, each by the
forecasts of that time on the state that the stage really started from. There were two points, after the month handlers and after the half hour when
an event payload was due. The shadow ran the handlers down to each and preflighted the rest there, and was then thrown away; the real tick ran the
same again and repeated each check, as its handlers read the pass that the preflight built. From branch 6 S3 to S13 the points were rechecked on the promoted
tick's own shadow. They went when their checks asked only what holds the clock: nothing that a tick's level opens holds the rest of the same tick
([S14's record](../strategic-promotion-status.md#s14--what-is-left-made-plain-2027-01-01)).

## Consequences

Of the stages, as Phase 6 had them:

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

Accepted for Phase 7 branch 8 (S12, 2026-12-06), as [ADR 0038](0038-battle-aggregate.md) decided. It was made for the restrictions
that a forecast could not prove, and carries every longer tick since Phase 8 branch 6.

- **The level** (Phase 8 branch 6). A tick whose highest level is [ten minutes](0058-longer-ticks-on-a-shadow.md#the-level-is-ten-minutes)
  or longer is promoted, and a five-second one by
  [a test of its events](0058-longer-ticks-on-a-shadow.md#a-five-second-tick-is-promoted-by-a-test-of-its-events). The
  campaign checks only what holds the clock, once before the tick.
- **The promoted tick.** It is not run on the real campaign. A shadow is made (the copy above) and runs every level, the five-second one
  included. It is asked no check: each handler checks what it does, where it does it.
- **Adoption.** If the handlers complete, the campaign takes the shadow's state: its clock and counters, histories, graph and
  every capability's state and its notifications. The shadow passes the validators first; one that fails them refuses the tick. Nobody
  uses the shadow afterwards, so its state is moved, not captured and restored (Phase 8 branch 6 S1, [ADR 0058](0058-longer-ticks-on-a-shadow.md)):
  a capability with state registers an `Adopt` that takes over all that its `Restore` and `Transient` do, and one that has state but no
  `Adopt` does not install. An open logistics quote belongs to its actor and stays the campaign's. The random source is the one the
  shadow shared, so it is already where the tick left it. The real campaign never ran the tick, so nothing is undone and
  "no rollback" holds.
- **Refusal.** A handler that meets a case it cannot run throws `UnsupportedTickException` (an `InvalidDataException` or an
  `OverflowException` refuses the same way). The tick is refused with the reason, before it, with the campaign untouched and the
  random source put back. A defect (any other exception) is not refused: the random source is put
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
  its own, `DogfightState.cpp:1171`, which no save shows).
  Adoption gives the campaign its own copy of each base.
  The test-only counter `CampaignState.PromotedTicks` (an `AsyncLocal`, so per test flow and no process-wide state) counts the
  adopted ticks for `AssertTimePromoted`; the simulation increments it and reads nothing from it.
- **Forecasts kept.** None of a tick. Three proofs stay for callers that are no tick, and one check before a command removes a craft, all
  by literal bounds ([ADR 0058](0058-longer-ticks-on-a-shadow.md#no-budgets-and-no-marks)). Phase 7 had kept the forecasts of production, crafts and staffing for
  what they bound exactly, and [ADR 0048](0048-forecast-budgets-and-promotion.md) had made their budgets marks; branch 6 deleted them family by family (S6 to S13).
- **Cost.** One shadow copy and one adoption per promoted tick: 0.4-2.0 ms and 0.1-0.8 ms on the staged saves (Debug build,
  [status record](../battle-scripts-corpus-status.md#s12-shadow-promotion-the-mechanism-2026-12-06)). Ordinary ticks are
  unchanged. `CampaignTimeProfile` records a promoted tick's copy, handlers, validators and adoption;
  the present numbers are in the [baselines](../performance-baselines.md#the-days-with-a-runtime-that-compiles-nothing-more-phase-8-branch-6-s18-2027-01-01).
