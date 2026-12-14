# Presentation foundation status

Phase 8 branch 1 (`claude/presentation-foundation`), from `main` after PR #86 (the audit's housekeeping and
correctness branch, `573f8594`). Plan: [Phase 8 branch 1](phase-8-plan.md#branch-1--presentation-foundation).
Decisions: [ADR 0048](decisions/0048-forecast-budgets-and-promotion.md) (part 1),
[ADR 0049](decisions/0049-presentation-layer.md), [ADR 0051](decisions/0051-input-actions-and-display.md),
[ADR 0053](decisions/0053-client-session-port.md); [ADR 0037](decisions/0037-host-authoritative-session.md) for the
session rules.

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-13): the Phase 8 plan, ADRs 0048–0053, this record; audited, findings closed |
| S1 forecast budgets as marks | Implemented (2026-12-13), awaiting audit |
| S2 the session port | Implemented (2026-12-14), awaiting audit |
| S3 the geoscape as a session client | Implemented (2026-12-14), awaiting audit |
| S4 the presentation projection: interfaces and palettes | Not started |
| S5 the presentation projection: fonts, backgrounds, cursor | Not started |
| S6 the language service | Not started |
| S7 the Engine's strings to keys | Not started |
| S8 the surface tree and the screen base | Not started |
| S9 widgets 1 | Not started |
| S10 widgets 2 | Not started |
| S11 widgets 3 | Not started |
| S12 widgets 4 | Not started |
| S13 the compositor and the display | Not started |
| S14 the input action map | Not started |
| S15 the screen harness and the screen inventory | Not started |
| S16 the battle's small screens on the layer | Not started |
| S17 branch audit | Not started |

## S0 — Planning (2026-12-13)

The maintainer's choices are in the plan's [goal and scope](phase-8-plan.md#goal-and-scope); the
[hand-off table](phase-8-plan.md#hand-off-from-phase-7-and-the-audit) gives every inherited item and audit finding one
owner branch.

**Audit.** An independent audit of the slice (`.agent-tmp/audit/phase-8-plan-S0.md`) found 3 High, 16 Medium and 12
Low; all are closed in the plan and the ADRs. The Highs: accessibility had no owner (now branch 12, with an ADR);
ADR 0048 part 1 still refused a budget mark found at a stage recheck (now it promotes the tick); automatic sale was
planned as a tick rule in branch 6, but the reference reads `autoSales` only in `SellState` opened from the debriefing
(now wholly branch 9). The Mediums changed: the exhausted forecast's pass on the shadow (ADR 0048), the counts (17,280
five-second ticks a day, 59 work-limit sentences sorted by return site), a generated screen inventory for the exit
gate, a testable play-through, the matrix closure, the ownership of the training, popup and first-base states, two
stale matrix rows, the layering exemptions' owners, the dependencies of branches 5 and 13, branch 1 split from 11 to
17 slices to fit the slice size, the transition between legacy and logical screens (ADR 0049), the walk sound's
inputs and the views' script fields and random source (ADR 0050), owned-asset snapshots kept out of the repository,
and the reference's display scaling options.

Not yet decided, for the slices to settle: the exact allow-list of client queries (S2); whether a reference layout
probe (a headless reference state dumping its widgets) is worth building for the harness (S15).

## S1 — Forecast budgets as marks (2026-12-13)

[ADR 0048](decisions/0048-forecast-budgets-and-promotion.md) part 1. No reference code: the budgets are the port's own
(the reference has no forecasts).

**Sorted by return site.** Of the 59 work-limit sentences, 58 are budgets: every return site compares a forecast's charge
with a budget built on `ForecastLimits.Budget` (`ForecastLimits.Work`, `ForecastLimits.ScriptCountBudget` and the world's
`MaximumWorldWork`, `MaximumMissionScriptChecks`, `MaximumSpawnLandWork`). The month's arc, mission and event script
counts, once a literal 4,096 in the scheduling preflight and its seams, are now `ScriptCountBudget` (the reference caps
none of them, audit M1). Their sentences are constants in `ForecastLimits` (the 28 that were
literals or local constants moved there by `.agent-tmp/s1/move.py`) and listed in `ForecastLimits.BudgetMarkReasons`,
which `tools/generate-refusal-inventory.py` reads into the mark class as it reads `CampaignWorld.WorldMarkReasons` (bound
248 to 191, mark 20 to 78). Two sites that shared a budget sentence with a bound were sorted: the craft populations of
`CraftPopulationBound` and `CraftTargetRemoval` only size forecast work, so their literal 1,000,000 became the budget; the
alien base and site populations over 100,000 in the monthly base processing are an identity bound and got their own
sentence ("Alien bases or mission sites exceed the supported population limit."). The one work-limit sentence left a
refusal is `CampaignWorld.WaveWorkReason`: an endless infiltration whose waves all spawn at once never ends in the
reference, and its 4,096-step bound is unscaled.

**Mark, stop, promote.** `CampaignHandlerTable.Preflight` takes a budget reason from any check as a mark and stops: the
checks after it would read a pass the exhausted forecast left incomplete. The promoted shadow runs with
`ForecastLimits.Unbudgeted` (an `AsyncLocal`, for the whole promoted tick, restages included): each budget is lifted to
1,000 times its bound (`ForecastLimits.UnbudgetedCeiling`), so its preflight builds the complete pass execution reads. A
refusal its preflight finds past a budget the real first preflight met refuses the tick with nothing changed; a budget
past its lifted ceiling, at the shadow's first preflight or a restage, refuses the tick too (audit H1: a product-shaped
charge such as the craft population reaches 2^62; audit M3: the region proof, the spawn land search and the research
branch enumeration do more work than the execution they prove). A stage recheck (`PreflightStages`) that meets a budget
drops the stage shadow and leaves the mark, and the dispatcher promotes the tick from its start; an unproven mark found
at a stage point, also before a budget mark there, stays a refusal (audit L3). The battle debriefing's research check and
the grant it guards run with the lifted budgets (`ForecastLimits.RunUnbudgeted`): the battle never stops on a forecast
budget (audit M2).

**Test switches.** `ForecastLimits.WorkBoundDivisor` is an `AsyncLocal`; `ForecastLimits.BudgetMarks` counts the
preflights that stopped at a budget in the flow. `PrivateStrategicOneDayTests` now divides the budgets by 2, 5, 10 … until
a preflight meets one and requires the divided day to stop where, and in the state in which, the undivided day stops; it
records the headroom (with the upper bound on the campaign budget's peak charge it gives, not the peak itself) and the
budget marks per save (2026-12-13: vanilla 1,000–5,000, Rosigma `Begining`
and `Early` 500, `Middle` and `_autogeo_` 5; every save meets a budget by 10,000 and completes its day).

**Tests.** `StrategicForecastBudgetTests`: the 58 budgets and the excluded bound; a month tick past a budget at its first
preflight and at its stage recheck is promoted, matches an unmarked control (events, state, random state), ran its check
unbudgeted on the shadow, and saves, reloads and continues like the control (`AssertContinuesLike`); a refusal behind an
exhausted budget refuses the tick on the shadow with nothing changed; a world campaign (the lifecycle fixture's landed UFO)
with every budget divided to nothing plays two hours by promotion like the control and reloads like it; the divisor
belongs to its async flow. Removing the budget mark (`IsBudgetMark` false) fails four of them. Added for the audit: a
shadow past its lifted ceiling (ceiling zero, `UnbudgetedCeilingOverride`) refuses the tick cleanly at its first
preflight and at a restage, and the campaign goes on (H1); an unproven mark before a budget at a stage recheck refuses
(L3); a month-end world with three mission scripts, an alien base and the lifecycle UFO, its budget classes divided down
to every small budget, marks the script count and world budgets, promotes each month and plays the next week like the
control (M1, M4); `BattleDebriefingFinishTests` finishes a battle and grants its research with every budget divided to
nothing (M2). In that world the month's first preflight already charges each forecast at least what the recheck after the
month level does, so no real forecast marks at the stage recheck there; the stage promotion is pinned by the synthetic
month test. The generator fails on a work-limit sentence that is neither a listed budget nor a named execution bound (L2).
`StrategicWorldTestSupport.AssertTimeBlocked` given a budget sentence now asserts the budget mark
(`AssertBudgetMarked`: the real preflight stopped at exactly that budget, then the tick was promoted and adopted; a caller
expecting a refusal on the shadow names it, audit L1), so the 44 fixture tests that pinned where a forecast charges keep pinning it; three that
asserted a repeated refusal or the base-population sentence were adapted. Command refusals with a budget sentence (the internal
fixture seams `AdvanceMonthlyWorldAlienBases` and `ScheduleMonthlyWorldMissions`/`Arcs`/`Events`) stay refusals: only a
tick preflight promotes, and the debriefing lifts its budgets.

## S2 — The session port (2026-12-14)

[ADR 0053](decisions/0053-client-session-port.md). No reference code: the reference's screens call the game directly; the
port is the host boundary of [ADR 0037](decisions/0037-host-authoritative-session.md).

**The port.** `ISessionPort` (`Oxce.Gameplay.Contracts`) is a command target and query provider with the player, `Busy`,
`ClockView`, `Battle`, `Submit` and `TakeEvents`. `Submit` returns an `IPendingCommand` (`IsOpen`, `TryTake`), which
`SessionRun` implements; `PendingCommands.Answered` is a result already answered, for a client over a bare command target.
`SessionClockView` is a value per call: the campaign's time (null while a command runs), speed, running, the halt reason,
whether the host lets time run (`TimeCanRun`) and busy; `Paused` is "halted or not allowed to run". `TakeEvents` is the
player's stream as an `ISessionClient` hears it (the player's view, another player's command left out, refusals never in
it), kept only after the first call asks for it, as `TakeHostNotices` does. `SessionHandle` implements the port.

**Queries by allow-list.** `SessionHandle.GetQuery` answers only the exact types of `SessionClientQueries.Types` (the
campaign overview, readiness, research and production, funding, the monthly report, event windows, containment, the
world, landings, base defense and interceptions), each behind the busy-refusing proxy; a busy session still refuses the
call first whatever the type. Left off: the battle's host queries (the player's own are `Battle`), `IBattleAiProgressQuery`
(the player reads `Battle.QueryRunProgress`), `IBattleOutcomeQuery` (the host's save guard), command targets, classes, and
an interface that merely derives from a registered one.

**The clients.** `BattleViewModel` submits its end of turn through `ISessionPort` (an interface test, no `SessionHandle`);
`CampaignUiSession` carries `Port`, which the logistics client's manual advance and the battle queries use. `Handle`
stays for the geoscape alone (its clock, notices and pump), which S3 moves to the port; `ForSession` still takes a handle
for the same reason. The battle client's `BattleSessionFeed` is built over the port in the app and reads
`ISessionPort.TakeEvents` at each `Take` (asked for at construction), so other players' turns reach the battlescape through
the one event stream; the feed attached as a session's `ISessionClient` stays for the tests that hand it events directly.
The geoscape's own session over a bare campaign sets `Port` with `Handle`, so the two cannot disagree.

**Layering.** `NamespaceLayeringTests` checks `Oxce.Engine` against `Oxce.Mods` by an allow-list of 34 types (the linked
runtime rules, the mission zones, and the resolved resources the geoscape's images load from, which S4 and S5 replace)
and forbids `Oxce.Savegames`; a listed type no Engine type names fails `TheEngineModsListIsStillUsed`. The contracts' allowed
campaign types gain `ICampaignQueryProvider` and `CampaignTime` (the port's). `SessionDataContractTests` walks every
command and event type of `Oxce.Gameplay` through its records, value types and read-only lists and finds no delegate,
`object`, interface value, non-record class or foreign type; a planted pair proves it finds them. It walks the views a
screen reads through the port the same way: what the registered client queries and `IBattlePlayerQueries` return, and
`SessionClockView`, `SessionEvents` and `HostNotice`.

Tests: `SessionPortTests` (the allow-list, the pending result, the clock view, the event stream),
`SessionDataContractTests`, `NamespaceLayeringTests`; the halted clock view and the battle feed over a port are in
`SessionPortTests`. The battle client's tests (`BattleClientTurnTests`,
`BattleEndClientTests`) run their end of turn through the port.

## S3 — The geoscape as a session client (2026-12-14)

[ADR 0053](decisions/0053-client-session-port.md). No reference code (the reference's geoscape calls the game directly).

**The port gains the geoscape's host access.** `ISessionPort` adds `Revision` (the players' commands the host committed,
any player's; a refusal, an event-less clock request such as a cover report and the host's own commands do not count: the
clock's chunks, dogfight steps and extension commands reach the client as notices once a step ends, so a one-day step split
across frames is not drawn half done, as `GeoscapeState::timeAdvance` draws once per step; the revision moves even when the
player's view keeps nothing of a batch, and per-viewer revisions wait for multiplayer), `TakeHostNotices` (the host's clock and dogfight
steps, asked for by the first call) and `PumpWithoutHostLoop` (a client's frame for a host no host loop pumps; nothing
while one runs). `SessionHandle` implements them over `CampaignSession.Revision` (counted in `Broadcast`).

**The geoscape.** `GeoscapeClient` reaches the host through `CampaignUiSession.Port` only: clock requests by
`Port.Execute`, `Busy`, `TimeCanRun` from `ClockView`, the pump and the notices; `Time` is the `SessionClockView` of the
frame. A session with no port is refused with an `ArgumentException` (at construction and at a load): it never builds
a host; a refused load leaves the running session, its cover and its clock as they were. After its pump and notices each globe tick it compares `Port.Revision` with the revision its last refresh read
and refreshes from its queries when a player's command moved it (the event stream stays the battle feed's, one
reader). `GeoscapeClientSetup.Stopwatch` goes with the session it built; the composer's session takes the stopwatch.

**Composition.** `CampaignSession.HostLocal(commands, queries, stopwatch, player)` composes a single-player session over a
campaign or any command target (one that does not take the actor gets the command without it) and attaches its player;
the app's SDL command already composes its session and now passes `ForCampaign(local, local, local)`. `CampaignUiSession`
loses `Handle`, `Clock` and `ForSession`. The tests compose through `GeoscapeTestSessions.Hosted` (compatibility) and
`GeoscapeClientTests.Hosted(campaign)`, both `ForCampaign(port, port, port)` over `HostLocal`, so commands and queries go
through the port as the app's do.

**Layering.** `NamespaceLayeringTests` forbids `Oxce.Engine` the types `SessionHandle`, `SessionRun` and `SessionClock`.
`HostPumpedLoopClient` (the app's host loop wrapper, in the Engine) still names `CampaignSession`, as does the geoscape's
`DogfightClock` constant.

Tests: `GeoscapeClientTests.AnotherPlayersCommandMovesTheRevisionAndTheGeoscapeRefreshesFromItsQueries` (fails without
the revision poll), `TheHostsClockStepsDoNotMoveTheRevisionSoAStepSplitAcrossFramesIsNotDrawnHalfDone`,
`ALoadWithoutASessionPortIsRefusedAndTheRunningSessionKeepsItsCover`, `HostLocalAttachesTheGivenPlayer` and
`AGeoscapeWithoutASessionPortIsRefused`; the geoscape's compatibility classes run over composed sessions.

## Next

1. **S4** — the presentation projection, part 1: interfaces and palettes with per-family link registration (the plan's
   branch 1 table, ST8).
2. **S5 to S16** as the plan's branch 1 table gives them.

Left to build on from S1: `ForecastLimits.BudgetMarkReasons` (a new forecast budget sentence goes there and into the mark
class), `ForecastLimits.Unbudgeted` and the promotion of a stage budget mark; branch 6 (ADR 0048 part 2) deletes the
forecasts. Left to build on from S2 and S3: `ISessionPort` (with `Revision`, `TakeHostNotices` and `PumpWithoutHostLoop`),
`IPendingCommand`, `SessionClockView`, `SessionClientQueries` (a query a screen needs is registered there),
`BattleSessionFeed(ISessionPort)`, `CampaignSession.HostLocal` for composing a screen test's session, and the Engine's Mods
allow-list in `NamespaceLayeringTests`, whose `Oxce.Mods.Files` and `Oxce.Mods.Resources` entries S4 and S5 drop with the
presentation projection. A port's event stream, once asked for, is kept until taken: a reader drains it every frame; a
second reader polls `Revision` instead. Two Engine names of `CampaignSession` remain, a follow-up
the branch audit (S17) checks, since no slice of the plan's table owns it: `HostPumpedLoopClient` (the app's host loop
wrapper) and the geoscape's `DogfightClock`, read from `CampaignSession.DogfightClock`. Open refusals: the execution bounds in the
inventory's bound class (`WaveWorkReason` among them) stay refusals by design; a promoted tick is still not profiled per
handler (part 2).
