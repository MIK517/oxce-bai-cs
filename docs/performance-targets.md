# Runtime performance targets

Target policy date: 2026-08-30.

These are initial engineering budgets for the post-Phase-4 runtime work. They protect
architecture from unbounded retention or hot-path allocation; they are not permission
to weaken compatibility. Controlled baselines may revise a number when representative
evidence shows it is unrealistic, but revisions must record the workload, hardware,
and reason.

## Supported system class

The project targets an average modern household desktop or laptop rather than the old
hardware supported by the original engine. The initial reference class is:

- a maintained x64 or Arm64 desktop operating system;
- a mainstream 2020-or-newer processor with at least four physical cores and eight
  logical processors;
- 16 GiB of system memory;
- SSD storage;
- an SDL3-supported graphics device capable of ordinary desktop composition.

The current development host's Ryzen 9 7940HS is the controlled comparison machine
already used by `performance-baselines.md`; it is intentionally not the minimum system.
Measurements on it establish regressions and relative improvements. Release-level
budgets should also be sampled on hardware near the reference class before becoming
hard gates.

## Initial budgets

| Area | Initial target on the reference class | Measurement boundary |
|---|---:|---|
| Full staged `xcom1` -> `40k` -> `rosigma` cold startup | <= 10 s | Process start through linked rules, compiled scripts, and resolved resource descriptors; no bulk decode. |
| Same warm startup | <= 5 s | Identical corpus after OS filesystem cache warm-up. |
| Runtime content metadata retained after build | <= 512 MiB | Rules, scripts, descriptors, IDs, provenance, and required sidecars; excludes decoded-resource cache and diagnostic/audit tooling. |
| Default decoded-resource cache | <= 512 MiB | Size-accounted cache with eviction; streaming buffers have separate explicit bounds. |
| Normal total managed steady state before a battle | <= 1.5 GiB | Modded campaign with default cache; excludes native driver allocations and optional audit artifacts. |
| Strategic save capture and write | <= 500 ms | Representative implemented mid-sized campaign, including durable atomic replacement. |
| Strategic save load and transactional restore | <= 1 s | Parse through validated publication. |
| Active-battle save capture/write or load/restore | <= 2 s | Representative large tactical state once Phase 7 supplies the workload. |
| Successful non-traced scalar script invocation | 0 B allocated | VM call including outputs through the runtime API; tool/result adapters are excluded. |
| Interactive frame construction | p95 <= 8 ms | Main-thread state snapshot to indexed frame on a representative busy screen. |
| Presentation conversion/upload | p95 <= 4 ms | Changed 640x400 indexed frame through SDL present path; unchanged frames remain suppressed. |
| Audio callback work | p99 <= 25% of buffer duration | Maximum supported effect voices plus music/ambient on the reference class. Met once the code is compiled: 1.4%. Missed at times in the first second of a process: 19 to 30% ([measured](performance-baselines.md#the-audio-callback-and-midi-phase-8-branch-5-s15-2026-12-30)). |
| Strategic time at one-day speed (soft) | <= 0.6 s tick work per in-game day | 17,280 five-second ticks at one-day speed for every `CampaignTimeAdvanceBenchmarks` one-day scenario; see below. |

The startup and memory budgets are deliberately generous relative to the current
content-only measurements. They allow a large scripted installation while still
detecting retained YAML graphs, duplicated catalogs, unbounded caches, or eager decode.
The cache budget must be configurable downward and upward; eviction correctness cannot
depend on the default.

The one-day speed target is soft. A scenario may exceed it only when a strong architectural
reason makes that the better trade-off, and the reason must be stated openly in the table
below with the measured value; an exceedance without a stated reason is a defect. The
reference performs one in-game day per 80 ms `geoClockSpeed` step and slows down when the
ticks take longer; the port spreads the same ticks over host frames (ADR 0032). Check with
`dotnet run --project benchmarks/Oxce.Benchmarks -c Release -- --time-profile`, which also
prints where the time goes by phase, and confirm with the benchmark.

| Scenario | Measured (2026-10-12, Linux VM on the comparison machine) | Status |
|---|---:|---|
| 8, 32 flying UFOs; 32 with pursuit; 8 leaders with 24 escorts; 32 hunters with 16 craft | 0.12–0.43 s | Within target. |
| 128 flying UFOs | 0.91 s; about 0.63 s after branch 5 S1 ([Windows paired runs](performance-baselines.md#shared-per-tick-flight-projection-branch-5-s1-2026-10-12)) | Exceeded. Reason: every tick is preflighted completely before it mutates anything, so a tick the port cannot simulate is refused atomically ([ADR 0025](decisions/0025-strategic-time-and-mobile-save-ownership.md), [4c closure](phase-6-world-integration-plan.md#branch-4c-closure-2026-10-11)). Since S1 each UFO's flight is projected once per tick ([ADR 0033](decisions/0033-shared-per-tick-flight-projection.md)); the remaining preflight (one projection, distance and validation per UFO) costs about as much as the movement it guards. Capture-and-restore ticks would not be cheaper (ADR 0033). |

Ticks that run on a shadow copy have a goal of their own within that target
([ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md#the-level-is-ten-minutes)), measured by
`PrivateStrategicOneDayTests` on every staged save, on the days after the first. It is for a day with every tick of ten
minutes and longer promoted and every five-second tick in which one of ADR 0058's events is due, which the game has from
Phase 8 branch 6 S5 on. The measured numbers are from the test switch at ten minutes (S1 and S2): without the five-second
ticks, and with a second preflight for each ten-minute tick, which S5 to S14 take away:

| Goal for a steady day, Release, every staged save | Measured (2026-12-31, Release, Windows) | Status |
|---|---:|---|
| at most 100 ms | 25 to 69 ms from ten minutes; 15 to 36 ms from the half hour, the level until S5 | Met without the five-second ticks, which S5 measures. |
| at most 48 MB allocated | 23 to 34 MB from ten minutes; 7.9 to 13.0 MB from the half hour | The same ([S1's](performance-baselines.md#promoted-ticks-by-level-phase-8-branch-6-s1-2026-12-31) and [S2's numbers](performance-baselines.md#every-half-hour-and-longer-tick-promoted-phase-8-branch-6-s2-2026-12-31)). |

The soft 0.6 s above stays the outer target. If a day misses the goal, fewer five-second ticks are promoted (ADR 0058).
The allocation goal was 32 MB while only half hours were promoted, twice what Rosigma allocated before; neither number is
a limit of the machine. **S1's other goal, at most 25 ms a day more than with marked ticks alone, is dropped.** From the
half hour S1 measured up to 11 ms more, but from ten minutes, the level now chosen, up to 35 ms more
([its table](performance-baselines.md#promoted-ticks-by-level-phase-8-branch-6-s1-2026-12-31)): the day stays far
within the target, and the level takes out about 2,000 lines of rules written twice.

Tactical simulation, pathfinding, visibility, and AI budgets will be added with their
first representative scenarios. AI turns may legitimately exceed one display frame,
but input, rendering, and audio must remain responsive while bounded background or
incremental work proceeds.

### Battle AI turns

The first representative scenario is Phase 7 branch 6 S28 ([baselines](performance-baselines.md#battle-ai-turns-branch-6-s28-2026-11-29)):
the `EndTurn` command with the AI's whole turn in it, on the acceptance battles and the private active-battle saves.

| Scenario | Measured (Release, Windows) | Status |
|---|---:|---|
| One AI turn, 4 to 7 aliens on a 40x40 map | 0.7–1.3 s | Exceeds one frame; no budget is set. |
| One AI turn, 19 to 25 aliens on a 50x50 to 60x60 map | 5–11 s (the first turn the slowest) | Exceeded. Reason: the turn runs inside one host command (ADR 0038: a command resolves a whole action and its events are replayed), and the brutal AI scores every tile each alien can reach (the reference's algorithm; [profile](performance-baselines.md#battle-ai-turns-branch-6-s28-2026-11-29)). The client's frame loop sends the command, so input, rendering and audio waited for it until S29 (below). |

Branch 6 S29 keeps the window responsive: the command runs on a worker thread while the client draws its last view with the
reference's hidden-movement message and the AI's progress ([ADR 0043](decisions/0043-host-commands-off-the-frame-loop.md)). The wait itself is unchanged
by S29 (the table's times stand; the host app runs the AI turn on a dedicated thread, tests and any client with no worker run it inline). No budget is set for the turn itself; the plan's
phase 9 names "performance tuning using representative large mods" only. Since 2026-12-24 a turn takes 0.7 to 0.75 of the
time before ([baselines](performance-baselines.md#the-brutal-ais-turns-with-kept-directions-and-views-2026-12-24)), and since
2026-12-26 a turn on Rosigma's largest map 0.4 of that ([baselines](performance-baselines.md#the-brutal-ais-turns-with-kept-inventories-and-stat-bonuses-2026-12-26)).

## Dependency and redistribution policy

Media dependencies are selected per format for the most convenient compatible
redistribution without compromising licensing or package size. Evaluation order is:

1. Correct decoding/synthesis for the complete required corpus and malformed-input
   behavior.
2. GPL-compatible licensing and permission to redistribute all required binaries/data.
3. Maintained Windows, Linux, and macOS support without host-wide installation.
4. Bounded operation, deterministic testability, and acceptable security history.
5. Self-contained deployment size and operational simplicity.
6. Native AOT implications, which remain informative rather than a current gate.

A managed implementation is preferred when compatibility and maintenance are equal.
A project-local native dependency is acceptable when it materially improves format
coverage, correctness, redistribution, or size. System-installed codecs and mandatory
external tools are not acceptable runtime dependencies. Each selected library requires
the package review mandated by `AGENTS.md` and an ADR when it establishes a lasting
runtime/deployment policy.
