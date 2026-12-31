# Testing strategy

The reference C++ engine has little automated behavioral coverage, so the port must
create its own executable specification while features are understood.

## Test layers

### Unit tests

Use focused tests for arithmetic, coordinates, parsing helpers, merge operations,
script instructions, path costs, damage calculations, and serialization decisions.
Every discovered edge case gets a named regression test.

### Fixture tests

Fixture tests feed external data to one subsystem and compare a stable semantic result:

- YAML input -> normalized node tree, diagnostics, and source locations.
- Resource file -> dimensions, palette indices, records, links, or decoded sample hash.
- Script -> tokens, typed IR, diagnostics, execution trace, and final variables.
- Save -> external representation -> staged gameplay restoration -> semantic snapshot
  -> save through the external adapter -> reload -> equivalent snapshot.

Do not assert emitted whitespace unless the reference parser requires it.

### Differential tests

Where practical, run the same fixture through the reference engine and this port, then
compare normalized results. Reference output must include its commit hash. Never let a
silent reference-engine update rewrite expected data.

Random behavior can be compared by one of these methods:

1. Supply fixed decisions or a scripted random source to both harnesses where possible.
2. Compare pre-random eligibility, ranges, weights, state transitions, and invariants.
3. Compare distributions statistically only when individual outcomes are irrelevant.

Different next random outcomes are acceptable; different available actions or formulas
are not.

The battlescape's differential test is the reference battle oracle (Phase 7 branch 8, S19a-S19k): a headless
harness over the pinned reference loads each private battle save, records the battle, the legal actions, the field
of view, the rule-driven transitions, the saves, the outcomes through the debriefing and the generation, and the
port builds the same records from its host queries. What a draw decides is masked by a named rule with its cause
(method 2 above); a disagreement is fixed or listed in `BattleOracleTests.KnownDisagreements`, which is empty since
the Phase 7 closure ([Phase 7 status](phase-7-status.md#scenario-snapshots-agree), storage in `fixtures/README.md`).
The oracle theories carry the trait `Category=BattleOracle` and `OXCE_ORACLE` selects one deployment (AGENTS.md).

### Scenario tests

Headless scenarios exercise player-visible flows:

- Start campaign, advance time, detect/intercept a UFO, resolve consequences.
- Build facilities, transfer inventory, research, manufacture, and monthly accounting.
- Generate a battle, deploy units, move/pathfind, attack, end turns, and debrief.
- Save/reload at strategic and tactical checkpoints.
- Run scenarios under representative vanilla and community mods.

Scenarios compare semantic snapshots: rule IDs, positions, ownership, stats, inventories,
events, legal actions, and outcomes with random-specific fields masked when appropriate.
Save scenarios also verify that invalid graphs are never published, stable identities
survive round trips, forward/cyclic references resolve deliberately, and eligible
unknown fields remain attached only to surviving entities. These tests cross the
gameplay-owned capture/restoration boundary defined by ADR 0008; they do not serialize
runtime objects directly.

### Presentation tests

Use exact indexed-buffer assertions for software primitives and resource decoders. For
complete screens use structural assertions and tolerant snapshots; UI and final pixels
are allowed to differ. The screen harness (`tests/Shared/ScreenHarness.cs`, ADR 0049) gives the structural dump
and indexed snapshots (Phase 8 branch 1 S15; [2026-12-13 audit](project-audit-2026-12-13.md), TD4). Always test that gameplay-relevant information is present.

The path-scoped `SDL validation` workflow publishes `Oxce.App` and stages a
checksum-pinned SDL 3.4.10 native library beside it. Linux and macOS build the pinned
source; Windows uses the official checksum-pinned x64 development archive. Linux must
report X11 under Xvfb, macOS must report Cocoa, and Windows must report the dummy
backend. Every platform must present at least one indexed frame, suppress unchanged
frame uploads, and complete the dummy-audio callback smoke. A macOS dummy-video
fallback is diagnostic only and deliberately leaves the job failed.

`tools/measure-windows-publish-size.ps1` recreates the Release `win-x64`
framework-dependent and self-contained outputs, stages the checksum-pinned SDL3 library into a
copy of the self-contained output, and reports raw directory and optimal-ZIP sizes. It leaves
trimming, single-file publication, and Native AOT disabled. Results are local release-planning
evidence rather than CI gates; generated publications remain ignored under `artifacts/`.

### Robustness and performance

Fuzz or property-test binary readers, YAML adapters, script parsing, and save loading.
Set explicit limits for file size, decompression, recursion, collections, and scripts.
Maintain representative performance budgets for mod loading, save loading, pathfinding,
AI turns, and frame allocations. Measure consistent strategic and tactical snapshot
latency and allocation before adopting segmented capture, visitors, or copy-on-write.
`ScriptVmBenchmarks` keeps allocating adapters and prepared scalar, host, and event
frames side by side. A repeated unit fixture enforces zero managed allocation for a
prepared, successful, non-traced binding-free scalar program; BenchmarkDotNet records
the broader host and event costs. Long-run unit workloads additionally exercise
bounded cache churn, 100 stable save/reload cycles, 10,000 prepared script-event
executions, 200,000 deterministic campaign ticks, and concurrent mixer control updates
across 10,000 callbacks. These are regression/soak checks, not substitutes for
statistical microbenchmarks or full-install acceptance.

## Fixture layout

```text
fixtures/
  public/          # Redistributable synthetic or freely licensed inputs
  expected/        # Normalized expected output plus reference metadata
  private/         # Ignored locally: original game data and non-redistributable mods
  manifests/       # Hashes and instructions for obtaining external corpora
```

Each expected fixture records:

- Fixture schema version.
- Reference engine commit and build options.
- Mod/version list.
- Input hashes.
- Normalization/masking rules.
- Expected diagnostics or semantic output.

Do not commit original X-COM data. Prefer tiny synthetic files that isolate a format
feature; use manifests and local hashes for end-to-end tests requiring owned assets.

Virtual-path compatibility uses `vfs-unicode-canonicalization`, captured from pinned
Windows OXCE `CharLowerW` behavior. It covers representative BMP and supplementary
case pairs, compatibility characters, and composed/decomposed spellings. Generated
directory and ZIP tests separately prove collision, prefix, original-spelling, and
loose-over-archive behavior on every CI platform. Physical-path tests cover Unicode mod
directories, archive names, save directories, and save filenames.

## Running the suites

`python tools/verify-local.py` is the local verify (AGENTS.md, test conventions). CI runs the build and
both suites on three systems, and format and the refusal inventory and screen inventory checks on Linux, without the private corpus, so the
`Category=PrivateCorpus` classes and the `Category=BattleOracle` theories skip there: their evidence is the local
run's summary in `artifacts/verify/`. Recorded times (Release with the server GC unless noted):

| Run | Time | Source |
|---|---|---|
| Full verify (`verify-local.py`; the driver's `verify.py` before it) | 21–37 min | [Phase 7 status](phase-7-status.md#validation-at-the-closure), the branch 8 records |
| Without the slow private battle classes and the oracle (`--routine` keeps fewer) | about 7 min | branch 8 S19k |
| The fixtures' compatibility tests in the staged mode (part of `--staging`) | 27 min | [branch 6 S3](strategic-promotion-status.md#s3--the-staged-mode-and-the-days-against-direct-runs-2026-12-31) |
| The private strategic classes in the staged mode (part of `--staging`) | 20 min; 2 min without it | branch 6 S3 |
| The 279 oracle rows (`Category=BattleOracle`) | 13 min; 1 h 30 min in Debug | [Phase 7 status](phase-7-status.md#costs) |
| One deployment's oracle rows (`OXCE_ORACLE`) | about 3 min in Debug | branch 8 S19k |
| A private acceptance class (one or a few battles) | 9–25 min | [performance baselines](performance-baselines.md#the-private-acceptance-battles-one-class-each-2026-12-07) |

The summary files of `verify-local.py` record later runs; update this table when a run's time changes by more than
a third.

Its compatibility runs, and the Linux tests of a pull request in CI, set `OXCE_VERIFY_SHARED_CONTENT=1`, by which every
reuse of a test ruleset checks that no test changed it. Measured on the public compatibility suite (2026-12-24, 16 threads,
other work on the machine): 403 s instead of 391, 2,796 s of CPU instead of 2,395 and a peak of 3.3 GB instead of 2.2. In
CI it stays off on Windows and macOS, whose tests take longest. Coverage is measured on `main` only; to see a branch's
before the merge, start the CI workflow on it by hand.

## Test and fixture runners

Unit and compatibility tests use centrally pinned xUnit v3 packages on Microsoft
Testing Platform v2. Coverlet provides cross-platform coverage. Both test projects link
`tests/Shared/TestFixtures.cs` for verified manifest loading, public-mod load plans,
deterministic logistics campaigns (fixed ID, clock, and seed), save options, and
non-empty oracle row access; fixture comparisons assert on normalized canonical JSON
so a failure prints the differing document. The separate
`Oxce.FixtureTool` command-line application validates manifests and supports hashing,
canonical JSON normalization, YAML semantic-tree normalization, and semantic comparison
outside the test runner. `audit-typed-install` accepts an isolated mod root, an owned
external-resource root, an active master ID, and a manifest destination.
`audit-content-install` accepts a complete installation root, master ID, add-on ID, and
destination; it discovers the installation's standard and user mod trees and runs the
durable content snapshot through script compilation. Both commands report the content
stage, parsed-file and diagnostic counts, and manifest size. The content audit also
reports attempted and retained scripts, event plans, tags, initial values, and the first
errors so complete private installations can be checked without copying or committing
their assets.

`measure-content-install` uses the same discovery and activation path but publishes
only `RuntimeContent` across an isolated build boundary. Its retained-memory result
therefore excludes diagnostics, parsed documents, composed operation history, audit
normalization, manifest buffers, and the explicit cold compatibility sidecar. A GC
regression test verifies that compatibility, parsed, and composed graphs are not
reachable from the hot root. Use the audit and measurement commands together;
the former is the compatibility oracle and the latter is the runtime ownership probe.

`measure-cached-content-install` exercises the production loader and reports cache
status, elapsed time, current-thread allocation, content counts, and cache size. Pass
`-` as its cache directory for a fresh no-cache comparison. Cache tests require a new
generation on restore and compare scripts, runtime rules, diagnostics, scoped script
visibility, and retained deferred YAML. Corrupt or mismatched images must rebuild rather
than weakening startup. `audit-content-install` deliberately bypasses the cache and
remains the semantic compatibility oracle.

The command also emits `startupStages` and `startupTotal`. Samples distinguish
discovery/planning, key hashing, compressed cache read plus JSON deserialization,
resource restoration, rule linking, and runtime publication on hits, or fresh build
and optional cache write on misses. Stages do not overlap; totals include unassigned
orchestration and sampling overhead. Allocations cover the calling thread only and
timings exclude process launch. Existing content build measurements remain separate,
so a cache hit does not claim to have parsed or compiled source. Tests cover stage
presence on fresh/hit/disabled/rejected paths and bounded nonnegative measurements.

Both CI workflows cancel superseded runs only within the same workflow and PR.
Non-PR groups use unique run IDs, preserving all main and manual runs (including pending
runs). OS matrices, coverage, SDL paths, native builds, and smoke requirements remain
unchanged. See the [startup/CI follow-up](startup-ci-efficiency-status.md).

`CompiledResourceDependencyTests` builds tiny redistributable TAB/CAT inputs alongside
the public runtime-rule fixture. The expected shared-index/offset boundary follows
`Mod.cpp`, `ExtraSprites::getFrame`, and `ExtraSounds::loadSound` at pinned commit
`4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15`. Tests replace same-size headers and lengths
in loose files and whole ZIP mods, compare cached/fresh descriptors and indexes, and
reject malformed/truncated replacements. They also cover VFS winners, preferred CAT
fallbacks, explicit count overrides, and payload-only updates that should retain a hit.

`StartingPersonnelFixtureTests` applies the synthetic `starting-personnel.rul` fixture
to the public runtime-rule installation. Reference inspection of `Mod.cpp` and `Base.cpp`
at `4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15` establishes template selection, overlay,
and zero defaults. The tests assert counts before saving, then verify fresh/cached
creation, queries, atomic save/reload, malformed inputs, and negative-count rejection.

`campaign-scenario` is the headless acceptance path for the first persisted strategic
slice. It uses the same structured, cancellable installation bootstrap as the
application, creates a deterministic campaign, places the starting base, advances time,
atomically writes a save, reloads it, and emits a compact JSON result. Use `-` when there
is no add-on:

```powershell
dotnet run --project tools/Oxce.FixtureTool --configuration Release --no-build -- campaign-scenario artifacts/private-install xcom1 - artifacts/campaign-foundation/xcom1.sav
dotnet run --project tools/Oxce.FixtureTool --configuration Release --no-build -- campaign-scenario artifacts/private-install xcom2 - artifacts/campaign-foundation/xcom2.sav
dotnet run --project tools/Oxce.FixtureTool --configuration Release --no-build -- campaign-scenario artifacts/private-install 40k 40k_ROSIGMA_edits artifacts/campaign-foundation/rosigma.sav
```

When private fixtures are present, compatibility tests round-trip every supplied
vanilla UFO, vanilla TFTD, and 40k/Rosigma `.sav`/`.asav` through the implemented
snapshot while retaining opaque fields. CI skips this owned-data check when those
ignored fixtures are absent.

Installation-bootstrap unit tests cover the complete stable progress sequence,
mid-composition cancellation without publication, missing-installation failures, and
normalization of the command-line no-add-on marker. Staged UFO, TFTD, and Rosigma
campaign scenarios exercise the production runtime loader. Content audit and retained
runtime measurement exercise the shared plan builder while preserving their own build
and GC lifetimes.

For owned full-install acceptance, `tools/stage-private-install.ps1` copies the
complete data trees into an isolated destination below `artifacts/`, writes per-file
sizes and SHA-256 hashes, and validates the published corpus. Its default destination
is `artifacts/private-install`; `-ValidateOnly` rechecks every file without consulting
the source data, and `-Refresh` replaces only the explicitly selected staged directory
after a new copy validates. The source installation is never modified.

```powershell
.\tools\stage-private-install.ps1 -SourceRoot D:\path\to\owned-install
.\tools\stage-private-install.ps1 -ValidateOnly
```

After a Release build, `tools/capture-private-content-baseline.ps1` runs the complete
content audit in separate processes and records timing, allocation, conservative
retained-managed-memory and process working-set measurements under the ignored
`artifacts/baselines/` directory. The installation and output roots can be overridden
explicitly. A staged corpus has already been fully read for hashing, so the first run
is labelled `first-process`, not cold-cache; a controlled cold-cache result must be
captured separately.

```powershell
dotnet build Oxce.slnx --configuration Release --no-restore
.\tools\capture-private-content-baseline.ps1 -Runs 3
```
