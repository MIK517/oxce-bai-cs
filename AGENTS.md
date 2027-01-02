# Agent instructions

These instructions apply to the entire repository.

## Mission

Implement a .NET 10 version of OXCE that:

1. Loads existing OXCE mods, including the existing script language.
2. Reads existing supported save files and writes saves accepted by this port; when
   feasible, new saves should also load in the reference C++ engine.
3. Reads the same original UFO: Enemy Unknown and Terror from the Deep assets.
4. Implements the same player-visible game rules and mod-visible semantics.

Exact RNG stream parity, pixel-perfect rendering, and an identical UI are explicitly
out of scope. Do not accidentally turn those non-goals into weaker data, scripting,
or gameplay compatibility.

## Authoritative references

- Reference engine: separate `oxce-bai` checkout, conventionally at `../oxce-bai`. Only for reference, no changes expected.
- Where a reference area lives in this port: `docs/reference-map.md`
- Compatibility definition: `docs/compatibility-contract.md`
- Architecture and dependency direction: `docs/architecture.md`
- Current roadmap: `docs/implementation-plan.md`
- Test/oracle rules: `docs/testing-strategy.md`

The C++ tree is a behavioral specification, not a template that must be translated
line by line. Inspect the exact reference implementation before porting a behavior.
Do not modify the C++ tree as part of work in this repository unless the user asks.

## Required workflow

Before implementing a compatibility-sensitive feature:

1. Identify the corresponding C++ files and record them in the PR/change summary.
2. Write or capture a small fixture that demonstrates the existing behavior.
3. Implement the behavior in the owning project; do not bypass project boundaries.
4. Add unit tests for local rules and compatibility tests for external behavior.
5. Update the relevant compatibility matrix or plan item.

Prefer vertical slices that load real data and produce observable output. Avoid large
mechanical translations with no executable acceptance test.

## Compatibility rules

- Preserve ruleset keys, default values, merge order, error conditions, and script
  semantics. C# property names are not the external schema.
- Do not use a reflection serializer as the compatibility model for YAML. A library
  may parse YAML, but OXCE node semantics must live in our own adapter.
- Preserve integer widths, signedness, overflow, rounding, coordinate systems, and
  ordering wherever they affect gameplay, saves, resources, or scripts.
- Do not depend on dictionary enumeration unless ordering is explicitly defined.
- Keep randomness behind `IRandomSource`. Reproducible tests are required even though
  the sequence need not match C++.
- Treat save and mod parsing as untrusted input: validate sizes, offsets, recursion,
  and resource limits.
- Never commit copyrighted original game assets. Private fixtures belong under the
  ignored `fixtures/private/` directory.

## Engineering rules

- Target `net10.0`; use nullable reference types and keep warnings as errors.
- Keep the core and compatibility libraries platform-independent.
- Keep UI decoupled from gameplay logic so multiplayer, modding and other expansions stay
  possible: gameplay owns every rule (availability, validation, outcomes) behind commands,
  events and queries, and screens only lay out what queries return and send commands. No UI
  types in gameplay projects and no gameplay decisions in UI code.
- Native calls belong only in `Oxce.Platform.Sdl` or another explicitly approved
  platform project. Prefer source-generated `LibraryImport` and safe lifetime wrappers.
- The canonical software surface is 8-bit indexed data. Do not make RGBA textures the
  domain model merely because the display backend uses them.
- Avoid per-frame and inner-loop allocations. Measure before using unsafe code; keep
  unsafe blocks small, documented, and covered by tests.
- Add external packages only when their license, maintenance status, Native AOT impact,
  and compatibility implications have been reviewed.
- Record consequential architectural choices in `docs/decisions/`.
- `docs/code-map.md` indexes projects, public types, test helpers and fixture ownership. It is not committed: write it
  with `python3 tools/generate-code-map.py` (a few seconds) before you read it; `tools/verify-local.py` writes it too.

## Host-authoritative design (future multiplayer)

The game runs as a host (state, rules, randomness, clock, saves) and thin clients (presentation and
per-player view state), single-player included: one host plus one local client in the same process.
Multiplayer later adds only a wire protocol and remote clients. Keep new code compatible with that
([ADR 0037](docs/decisions/0037-host-authoritative-session.md)):

- Commands are immutable data: primitives, strings, enums and stable IDs; no object references,
  delegates, runtime rule handles or live entities.
- A command that cannot run returns a classified refusal before any mutation; do not throw on invalid
  player input after state has changed.
- Every observable change produces an event or a query revision; clients refresh from queries and never
  assume their own command was the only change.
- Queries return immutable views. Anything with hidden information (all battlescape queries) takes the
  viewer (faction, later player) as a parameter.
- Nothing that crosses the host/client boundary may become code, in either direction: no type names, scripts,
  extensions, file paths or format strings from the other side (ADR 0037, rule 11). Cheating by a modified
  client is not defended against: players of a session trust each other.
- Only the host advances time. Do not add pause or speed decisions to UI clients.
- Per-player interaction state (selections, quotes, drafts) is client state or keyed by actor; never a
  single campaign-wide slot that another player's action or a time advance invalidates.
- Decisions with gameplay effects are pending state with an ID that a command answers.
- No process-wide mutable state in simulation code; test switches use `AsyncLocal` or options. One exception:
  `GameplayVerification.Enable` (`tests/Shared`) sets two static switches as the test assembly loads, before any test, and
  nothing changes them after (ADR 0058, "The tests' process-wide switches"). Add no other.
- Phase 7 battles: an action resolves fully in the simulation (animation replays its events), every unit
  has a controller (AI or human), and visibility is per faction.

## Test conventions

- Shared helpers live in `tests/Shared/TestFixtures.cs` (linked into both test
  projects). Use them instead of local copies: `LoadVerifiedManifest`,
  `ReadVerifiedExpected`/`VerifiedExpectedPath` (the only way to read an oracle; `privateOracle: true` reads
  a manifest under `fixtures/private/manifests/` and skips the test when it is absent, for the reference battle
  oracle, whose inputs are non-redistributable),
  `CreatePlan`, `CreateRuntimeRuleLinkingPlan`, `LoadStrategicLogistics`,
  `CreateLogisticsCampaign`, `LoadLogisticsSave`, `CopyDirectory`.
- Tests must be deterministic: fixed campaign IDs, `FixedClock`, explicit
  `SplitMix64RandomSource` seeds; never `Guid.NewGuid()` or the system clock
  for campaign identity.
- Compare fixture output with `TestFixtures.AssertJsonEqual(expected, actual)` (an oracle
  `JsonElement` or a value serialized with its static type, against actual UTF-8 JSON). It
  canonicalizes both sides, so failures print the difference; never compare raw JSON text.
- Strategic save checks use `StrategicWorldTestSupport.Reload`, `ReloadRepeatedly` and
  `AssertContinuesLike` (a reloaded campaign advances like a never-saved control).
- Battle tests build their battle with `BattleScenario` (`using static`, in `tests/Oxce.CompatibilityTests`): `Requested`
  and `Started` (a landing's battle over `Rules` and `TerrainFiles`), `Open` (past its first turn), `Flat` (a cleared
  arena) and `Duel` (the same with round numbers for damage). Do not take builders from another test class.
- Iterate oracle arrays through `TestFixtures.Rows(...)`, which fails on an
  empty array.
- A unit test class that asserts exactly zero bytes from
  `GC.GetAllocatedBytesForCurrentThread` joins
  `[Collection(AllocationMeasurement.Name)]`, which runs alone after the
  parallel tests; under parallel load, runtime work can add stray bytes. It takes
  its first reading from `AllocationMeasurement.Start()`, which first ends any
  garbage collection that earlier tests left running.
- `StrategicReadinessTestContent.Load` builds each distinct ruleset fresh, restores it from the compiled
  cache and compares the two, and shares it among the tests that ask for the same input: never change a loaded
  rule, and ask for different rules where a test needs two catalogs. `OXCE_VERIFY_SHARED_CONTENT=1` checks at
  every reuse that no test did; `verify-local.py` and CI's Linux tests set it.
  Do not add fresh/cache theory parameters.
- Private-asset tests must skip when their assets are absent: use `TestFixtures.RequirePrivateMods`,
  `RequireOwnedData` or `RequirePrivateInstallation` (each returns the path), or `Assert.SkipUnless`
  for a narrower requirement. Corpus scans use `TestFixtures.CorpusFiles` (ordered) and
  `ForEachCorpusFile` (names the failing file).
- Order file-system enumerations (`StringComparer.Ordinal`) before selecting
  entries.
- Verify with `python tools/verify-local.py` from the repository root: the build, `dotnet format`, the code map, the
  refusal inventory and every test suite in Release (the compatibility tests with the server GC); `--routine` leaves
  out the slow classes below, `--quick` runs the checks only, `--staging` promotes the five-second ticks
  without an event too, as every longer one is (`OXCE_VERIFY_STAGING=1`, ADR 0058; on the private saves a part of
  them), `--fail-on-skip` fails on a skipped test (proves the private corpus was present). Each run writes a summary
  to `artifacts/verify/`. A plain `dotnet test` runs everything in Debug, over an hour; for a routine run by hand use
  `dotnet test --filter-not-trait "Category=PrivateCorpus" --filter-not-trait "Category=BattleOracle"`. Run times are
  in `docs/testing-strategy.md`, "Running the suites".
- Private corpus classes (`Private*`, `Phase3ContentCorpusTests`, `ModLoadingFixtureTests`) need `fixtures/private/`
  and `data/` and carry `[Trait(TestFixtures.CategoryTrait, TestFixtures.PrivateCorpus)]`; a new class that needs the
  private corpus carries it too. `OXCE_WRITE_DEPLOYMENT_SAVES=1` rewrites the deployment saves
  (`PrivateBattleDeploymentSaveTests`), after which the oracles are captured again.
- The reference battle oracle's per-oracle theories (`BattleOracleTests`, `BattleOracleSaveTests`,
  `BattleDebriefOracleTests`, `BattleGenerationOracleTests`) carry the trait `Category=BattleOracle`.
  One deployment's comparison: `dotnet test --project tests/Oxce.CompatibilityTests -e DOTNET_gcServer=1
  -e OXCE_ORACLE=ufo-cydonia --filter-trait "Category=BattleOracle"` (`OXCE_ORACLE` is a regular expression of
  the save's name as the capture script's `-Only` matches it, such as `vanilla-ufo-ufo-cydonia-sav`; one word
  takes the deployment's first turn, outcomes, generation and next stage). Unset it after: a run with it set
  takes fewer oracle rows and reports `ARunWithASelectionNamesItAsASkippedTest` skipped. A failure names the
  first 20 differing paths (`-e OXCE_ORACLE_PATHS=0` names all). See the S19k record in
  `docs/battle-scripts-corpus-status.md`. `BattleOracleTests.KnownDisagreements` stays empty since the Phase 7
  closure (`TheKnownDisagreementListIsEmptyAtThePhase7Closure`): a new disagreement is fixed, or listed with its
  follow-up and `docs/phase-7-status.md` reopened.
- Do not lower test strictness just because they fail, consider whether it weakens the coverage first
- Run formatting and checksum tests before major branch push

## Documentation ownership

- Record each fact once and link to it elsewhere; do not copy paragraphs between documents.
- Phase 6 world work: subsystem slices, audits and evidence belong in the matching
  `docs/strategic-*-status.md`; cross-cutting checkpoints, current scope and remaining guards
  belong in the Progress section of the branch's delivery plan
  (`docs/phase-6-world-integration-plan.md` for branch 4, `docs/phase-6-interception-plan.md`
  for branch 5, `docs/phase-6-campaign-cycle-plan.md` for branch 6).
  `docs/phase-6-ownership.md` keeps the ownership and fixture ledger, and
  `docs/implementation-plan.md` keeps phase-level status; both link to those records.
- Phase 7 battle work: `docs/phase-7-plan.md` keeps branch scope and decisions; each branch's slices, audits and
  evidence belong in its status record (`docs/battle-generation-status.md` for branch 1,
  `docs/battle-save-status.md` for branch 2, `docs/battle-session-ui-status.md` for branch 3,
  `docs/battle-movement-status.md` for branch 4, `docs/battle-combat-status.md` for branch 5,
  `docs/battle-turns-ai-status.md` for branch 6, `docs/battle-outcome-status.md` for branch 7,
  `docs/battle-scripts-corpus-status.md` for branch 8). `docs/phase-7-status.md` keeps the phase's closure: the exit
  gate's evidence, the refusal inventory's classes and owners, and what Phase 8 inherits.
- Phase 8 work: `docs/phase-8-plan.md` keeps the phase's scope, exit gate, decisions (ADRs 0048–0058), the hand-off
  owners and each slice's scope (a branch's S0 adds its slices); the branch's status record keeps the slices' state,
  audits and evidence (`docs/presentation-foundation-status.md` for branch 1,
  `docs/menus-saves-options-status.md` for branch 2, `docs/battle-map-status.md` for branch 3,
  `docs/battle-screens-inventory-status.md` for branch 4, `docs/game-audio-status.md` for branch 5,
  `docs/strategic-promotion-status.md` for branch 6; later branches add theirs here).
  `docs/screen-inventory.md` (from branch 1 S15) is generated by `tools/generate-screen-inventory.py`; give a screen
  its owner or state in the script's table, never in the generated file.
- The refusal inventory (`docs/refusal-inventory.md`) is generated by `tools/generate-refusal-inventory.py`;
  classify a new reason sentence there (a pattern or a reviewed override), never in the generated file.

## Completion standard

A subsystem is not complete because it compiles. It is complete when its agreed
fixtures pass, malformed inputs fail intentionally, relevant plan/matrix entries are
updated, and no compatibility behavior remains hidden in placeholder code.

A branch is not ready to merge while it still has named refusals (time or a command stopping
with a "requires ..." reason), unless a plan explicitly assigns the underlying work to a later
phase or branch. Follow the reference; where its behavior is a bug (a crash or undefined
behavior), choose a deterministic behavior and record it in an ADR. After the refusals are
resolved, audit the whole branch (`git diff main...HEAD`) before reporting it ready. The
maintainer pushes and merges branches; agents commit locally only.
