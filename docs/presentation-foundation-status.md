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
| S1 forecast budgets as marks | Not started |
| S2 the session port | Not started |
| S3 the geoscape as a session client | Not started |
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

## Next

1. **S1** — forecast budgets as marks ([ADR 0048](decisions/0048-forecast-budgets-and-promotion.md), part 1). The
   shadow path is `CampaignState`'s promotion (ADR 0035). Sort every return site of the 59 work-limit sentences into
   forecast budgets (they become mark reasons, listed as `CampaignWorld.WorldMarkReasons` lists the world's) and
   execution bounds (they stay refusals); run exhausted forecasts without the budget in the promoted shadow's
   preflight; promote a tick whose stage recheck finds a budget mark; update `tools/generate-refusal-inventory.py`'s
   classes; make `ForecastLimits.WorkBoundDivisor` an `AsyncLocal`; make `PrivateStrategicOneDayTests` complete a day
   with the bound divided past each save's peak and record the peak charge per save. Tests: a
   world forecast whose pass execution reads, past its budget, is promoted, adopted and reloads like a control
   (`StrategicWorldTestSupport.AssertContinuesLike`); the same for a month tick past a budget at its stage recheck.
2. **S2 to S16** as the plan's branch 1 table gives them.
