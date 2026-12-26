# ADR 0043: Host commands off the frame loop

Status: accepted for Phase 7 branch 6 S29 (2026-12-02).

## Context

The `EndTurn` command resolves every side's turn up to the next human-played side, the AI's whole turn included
([ADR 0038](0038-battle-aggregate.md): an action resolves completely and the client replays its events). The battle
client sends it from the frame loop, and `CampaignSession.Execute` holds the session's lock for the whole command, so
input, drawing and audio stop for 0.7 to 11 seconds in Release on the acceptance maps
([performance targets](../performance-targets.md#battle-ai-turns)), against the target that the window stays responsive.
The first branch audit raised it as B3 ([status record](../battle-turns-ai-status.md#next)). The reference never freezes
because `BattlescapeGame::think` runs one AI step per frame and `Map::draw` shows the hidden-movement message meanwhile.

Options considered:

1. **Bounded steps on the frame thread** (the reference's shape): the command would have to become resumable across
   frames, which splits one command into many results or keeps a half-run command as host state. That breaks ADR
   0038's rule that an action resolves completely in one command whose events the client replays, and a single brutal
   think still takes up to a second on large maps.
2. **Cheaper AI** (cache `visibleTilesFrom` per position and direction): shortens the wait but does not end it; it
   stays open as phase 9 tuning.
3. **Accept the wait with a budget**: leaves the frozen window.
4. **Run the command on a worker** while the frame keeps drawing the last view: chosen.

## Decision

A command marked as a background command (`IBackgroundCommand`; `EndTurn` only) may be submitted to the session
(`SessionHandle.Submit`), which runs it on a scheduler and keeps the session **busy** until the run is completed on
the frame thread. This amends nothing in ADR 0037 or 0038 and adds these rules:

1. **One command, one result.** The run is the same command with the same result; it is delivered, filtered per viewer
   and broadcast once, when it is completed. The replay (`BattleTurnPlan`, `StartTurn`) is unchanged.
   *(Phase 8 branch 3 S23 removed that replay; `BattlescapeState` and its sequencer show the result, [ADR 0050](0050-battle-presentation.md).)*
2. **A busy session changes nothing else.** Every command, host command (the clock, the dogfight timer, a host-routed
   extension command, which before S29 nested inside the running command) and clock request is refused with
   `session.command-running` before any change; the save and load entry points refuse too, and an exit waits for the
   run (`WaitForRun`) before saving, and writes no save when the run's exception escaped.
3. **Nothing on the frame thread reads the campaign in flight.** The worker holds the campaign's transaction gate and
   the extension session's lock for the whole run, and every campaign read takes that gate, so any read would block the
   frame (and one taken under the session lock while the worker asks for it would deadlock). The busy flag is a
   volatile field read with no lock, and it is tested before the session lock in `Execute` and `ExecuteAsHost` and before
   any campaign read in every member under that lock; clients test it before they poll (busy is not "no battle").
   The player battle queries answer null with the busy refusal and a viewer snapshotted at the submit; clients keep
   their last view. The one value readable in flight is the published AI progress, an immutable record written with a
   volatile write and read through a query that takes no lock, filtered with the snapshotted viewer: counts only for a
   side the viewer's faction plays.
   The typed strategic queries a client caches at attach (the world, landings, interceptions, logistics) read the campaign directly and
   are not guarded: only `SessionHandle.GetQuery`, `QueryOverview` and `QueryStores` throw while busy, so a frame-thread path that is not
   behind the busy test would freeze the window instead of failing loudly. Every path the clients take is behind it today (`TickGlobe`,
   the polls, the cover report; `Replace` and `EnterWorld` run only after a load, which is refused while busy), and a new one must be.
4. **The frame thread owns delivery.** Completion (the per-viewer filter, `ISessionClient.OnEvents`, the sender's
   result, an escaped exception rethrown to the sender) runs on the frame thread under the session lock, in `Pump` or
   `SessionRun.TryTake`; the run keeps the sender's result, which `TryTake` returns (or whose exception it rethrows)
   exactly once. A battle failure stays the runtime's `battle.faulted` result.
5. **Determinism and tests.** The run is the same code over the same state with nothing else running, so ADR 0037 rule 9
   holds; the worker captures the execution context (`AsyncLocal` switches flow), and no battle or script code keeps
   `[ThreadStatic]` state (the two that exist are strategic diagnostics). The scheduler is a seam: inline by default
   (synchronous, every existing test unchanged), manual in tests that pin the busy state, a thread in the app.
   `Execute` stays synchronous for every command.

The hidden-movement message is the reference's, and so is the bar on it (`BattlescapeMessage`, `Map::refreshAIProgress`: 100 less the mean
percentage of the time units that the side's units have left), which every viewer gets as `BattleAiProgress.Percent` since Phase 8 branch 3 S22.
The counts beside it are an addition of the port's with no rule effect. The scope, the tests and the files are [S29's](../phase-7-plan.md#slices-4).

## Consequences

- The window stays responsive during an AI turn; the wait itself is unchanged (option 2 stays open for phase 9).
- A remote client later sees the same contract: it sends the command and gets one result when the host has run it;
  the busy refusal is what a second player meets meanwhile.
- New long host commands (a later strategic batch, say) can take the marker; each must be checked for state the frame
  thread reads outside the session.
