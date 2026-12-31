# General implementation plan

Current bootstrap evidence and remaining gates are tracked in
[`phase-0-status.md`](phase-0-status.md).

Phase 2 evidence and explicit playback deferrals are tracked in
[`phase-2-status.md`](phase-2-status.md).

The completed Phase 3 mod-loading and typed-rule closure, including its explicit
later-phase deferrals, is tracked in [`phase-3-status.md`](phase-3-status.md).

Controlled optimization measurement is defined in
[`performance-baselines.md`](performance-baselines.md); CI compiles but does not execute
the BenchmarkDotNet project.
Post-Phase-4 engineering budgets and dependency-selection policy are defined in
[`performance-targets.md`](performance-targets.md).
The current Windows x64 framework-dependent, self-contained, and SDL3-staged distribution
sizes are recorded in [`performance-baselines.md`](performance-baselines.md); release packaging
changes must be compared with the matching profile rather than a cross-profile total.

## Objective and delivery strategy

Deliver a compatibility-complete .NET 10 engine in executable vertical slices. The C++
engine remains the playable reference until the release gate is met. Each phase produces
fixtures and working behavior; phases are not bulk source-translation milestones.

Status terms used below:

- **Gate:** required before dependent phases claim compatibility.
- **Parallel:** may advance concurrently once its prerequisites are stable.
- **Done:** exit criteria are demonstrated by automated tests and updated matrices.

## Phase 0 — Bootstrap and specification harness

Deliverables:

- Install/pin the .NET 10 SDK in development and CI environments.
- Add the selected unit-test framework, coverage, formatting, static analysis, and CI
  builds for Windows, Linux, and macOS.
- Add the full GPL-3.0-or-later license and preserve upstream attribution.
- Inventory supported OXCE rule nodes, script APIs, save nodes, formats, options, and
  gameplay subsystems into compatibility matrices.
- Implement `Oxce.FixtureTool` manifests and normalized JSON/text output.
- Capture a small, redistributable oracle corpus from a pinned C++ reference build.
- Establish benchmark and allocation baselines for mod loading, tactical pathfinding,
  AI turns, and indexed rendering.

Exit gate:

- CI builds every project on the three desktop platforms.
- At least one synthetic fixture flows through the reference capture and .NET comparison
  pipeline, and expected output records the reference commit.

## Phase 1 — Files, YAML, diagnostics, and common primitives

Deliverables:

- Virtual file catalog with OXCE search precedence, normalized paths, case rules, and
  mod-aware provenance.
- Buffered binary readers/writers with explicit endian and bounds behavior.
- YAML compatibility DOM supporting maps, sequences, scalars, null/missing distinction,
  multiple documents, locations, references/aliases, and deterministic emission.
- Typed conversion helpers matching OXCE defaults, numeric parsing, enum handling, and
  error reporting.
- Owned structured diagnostics with bounded collection and a standard logging adapter;
  command-line paths, options foundation, localization primitives, IDs, coordinates,
  clocks, and injected random sources.

Exit gate:

- The YAML feature matrix required by bundled rules and saves is compatible.
- Malformed-input and resource-limit tests are present.
- Representative ruleset and save YAML can be parsed and semantically normalized.

## Phase 2 — Original asset formats and indexed rendering foundation

Status: **Done**. See the [Phase 2 closure audit](phase-2-status.md).

Deliverables:

- Palette and indexed-surface implementation with blit, crop, shade, transparency,
  primitives, text support, and palette conversion.
- Decoders for SCR/DAT, SPK, BDY, PCK/TAB and general images used by OXCE.
- Parsers for CAT, maps, routes, MCD/terrain, voxel/LOFT data, fonts, palettes, and other
  original resources identified by the matrix.
- SDL3 window/input/presentation spike with an indexed frame displayed cross-platform.
- Audio abstraction and a decision on SDL audio/mixer replacement; defer rare codecs
  only with explicit matrix status.

Exit gate:

- A resource-browser tool loads owned UFO and TFTD installations through normal search
  rules and displays representative geoscape/battlescape assets.
- Exact decoded indexed data tests pass where formats are deterministic.

## Phase 3 — Mod system and typed rules

Status: **Done**. See the [Phase 3 closure audit](phase-3-status.md). Resource
decoding/offset publication and script compilation remain assigned to their owning
later phases.

Deliverables:

- Mod metadata discovery, master selection, master-chain dependencies, activation,
  ordering, resource overlays, and diagnostics. OXCE has no general dependency/conflict
  collections; do not invent a port-specific schema as part of compatibility work.
- Generic ruleset merge pipeline reproducing OXCE inheritance, replacement, deletion,
  list ordering, and reference resolution.
- Typed rule objects grouped by vertical slice, starting with interfaces/resources and
  campaign-start data, then strategic and tactical rules.
- Localization, extra strings/sprites/sounds, interface themes, and platform-neutral
  resource declarations. Decoded resources and final shared offsets advance through the
  separate `resources-resolved` gate owned by resource/runtime integration.
- A rule dump/diff command that compares normalized C++ and .NET resolved rules.

Implemented closure uses deterministic composed and typed audit dumps. The typed dump
is a schema-versioned manifest rather than reflection serialization of the runtime
graph; it includes normalized provenance, deferred counts, and a composed semantic
digest suitable for fixture comparison.

Exit gate and evidence:

- Bundled standard mods resolve without unsupported nodes.
- Selected large community mods parse and link; unsupported features fail explicitly,
  never by silent ignore.

Bundled public fixtures satisfy the automated repository gate. The optional private
corpus exercises the large script-heavy 40k chain, but a synthetic empty `xcom1` master
cannot supply copyrighted base rules; that run proves parsing and typed-manifest breadth,
not a complete `linked` result.

Installation-level acceptance on 2026-08-28 closes the Phase 3 gate. Complete `xcom1`
and `xcom1` -> `40k` -> `40k_ROSIGMA_edits` installations both reach `linked` with zero
validation issues or error diagnostics. Corpus-scale inputs exposed and now cover
`refNode` identity consumption, reference-compatible Ufopaedia type dispatch,
alien-mission waves that may spawn a UFO, a deployment, or no object, and the
distinction between eager `afterLoad` links and IDs retained for runtime lookup. The
Rosigma run reports 204 unresolved runtime IDs as explicit warnings and preserves five
unsupported transformation properties as deferred-property warnings; neither class is
silently discarded or mistaken for a completed later-phase capability.

## Phase 4 — OXCE scripting language

Status: **Done**. See the [Phase 4 closure review](phase-4-status.md).

The detailed baseline, completion contract, implementation slices, and five-branch
delivery sequence are recorded in the [Phase 4 implementation plan](phase-4-plan.md).
The completed implementation boundary and corpus evidence are recorded in the
[Phase 4 closure review](phase-4-status.md).
Binding declarations are completed in this phase; gameplay binding implementations
remain part of their owning vertical slices as defined by
[ADR 0013](decisions/0013-compiled-scripting-and-host-bindings.md).

Deliverables:

- Lexer/parser with source positions and reference-compatible diagnostics.
- Type system, constants, registers, overload resolution, expressions/statements, limits,
  and script IR/bytecode.
- VM with deliberate integer and error semantics and no runtime C# code generation.
- Global/event scripts, inheritance/override/delete behavior, persistent script values,
  and debugging traces.
- Binding registration generated or declared from a single auditable catalog. Bindings
  arrive with the owning gameplay rule, but the complete catalog is tracked centrally.

Exit gate:

- Script grammar/operation matrices are complete for the targeted branch.
- Corpus scripts compile with matching accept/reject behavior.
- Execution fixtures match final state and event order for deterministic inputs.

This phase may overlap later gameplay work, but no gameplay subsystem is mod-compatible
until all of its script bindings and events are implemented.

## Phase 5 — Runtime content and first persisted gameplay slice

The ordered architecture and performance work that begins this phase is specified in
the [post-Phase-4 implementation plan](post-phase-4-implementation-plan.md). It
separates build/audit content from runtime content, compacts script execution, resolves
and owns resources, and links the first strategic rules to runtime handles before
gameplay depends on bootstrap representations.

Deliverables:

- A compact immutable runtime content package that can release parse/audit-only state
  after scripts and resources have explicit owners.
- A reusable compact script execution ABI suitable for gameplay hot paths.
- Resolved resource descriptors, exact shared offsets, lazy decoded ownership, bounded
  caches, and an honest `resources-resolved` capability.
- Content-scoped typed rule handles and strongly typed runtime projections for the first
  strategic slice while preserving external IDs.
- Distinct mutable campaign state owned by `Oxce.Gameplay`, including stable persistent
  identities and save-neutral capture/restoration contracts for new-campaign creation,
  calendar/time, countries/regions, and the starting base.
- `Oxce.Savegames` adapters for the implemented state only, covering object
  IDs/references, mod validation, script values, versions, migrations, and
  persistence-owned unknown-field sidecars. `Oxce.Gameplay` retains no persistence
  reference, as required by ADR 0008.
- Staged restoration that validates the complete object/rule/script graph in gameplay
  before publishing it; no reflection, persistence-only public setters, or partially
  initialized runtime entities.
- Stable save writing and atomic/recoverable file replacement.
- Consistent semantic capture plus round-trip comparison tooling. Measure snapshot
  allocation and latency before adding segmented or copy-on-write capture.

Exit gate:

- Vanilla and representative modded new campaigns can be created headlessly with
  compatible starting state and installed script providers for the implemented slice.
- Representative C++ saves containing the implemented state load, inspect, save, and
  reload without semantic loss. Broader campaign, active-battle, and original-save
  conversion support advances with the gameplay state that can validate it.
- Missing-mod and corrupt-save failures are actionable and covered.

Status (2026-09-03): the campaign foundation satisfies this gate for public,
vanilla UFO, vanilla TFTD, and staged 40k/Rosigma scenarios. Supplied vanilla UFO,
TFTD, and Rosigma saves,
including opaque active-battle state, load and round-trip their implemented strategic
subset. See [campaign foundation status](campaign-foundation-status.md) and
[ADR 0018](decisions/0018-campaign-state-and-oxce-save-overlay.md). A minimal indexed
SDL view now creates and operates this slice without coupling gameplay to SDL.

## Phase 6 — Playable strategic vertical slice

The detailed [Phase 6 delivery plan](phase-6-plan.md) defines sequential feature
branches, including the branch 4 foundation/ordinary-operations/integration split, their commit purposes,
prerequisites, reference entry points and
acceptance gates. Prerequisite time-dispatch and mobile save-ownership work belongs in
the first logistics branch. The strategic deployment request closes this phase's side
of mission launch; playable tactical generation and consumption remain Phase 7.

Branch 1 now satisfies its [bounded logistics acceptance](strategic-logistics-status.md),
including fresh/cache corpus classification, indexed UI, mobile saves and preflight guards.
Branch 2 satisfies its [bounded strategic-readiness acceptance](strategic-readiness-status.md),
including base/facility management, personnel development, transformations, craft loadout,
servicing, save reload and indexed UI actions. Branch 3 satisfies its
[research and production acceptance](strategic-research-production-status.md), including
ordered unlocks, active projects and queues, resource/fund accounting, save reload and
indexed UI actions. Branch 4a implements the bounded
[world foundation](strategic-world-foundation-status.md); branch 4b implements bounded
[ordinary UFO and craft operations](strategic-world-operations-status.md) and satisfies
its supported UFO lifecycle closure gate with headless acceptance evidence. The
2026-09-26 scope revision assigns remaining mission/arc/event scheduling, broader
world lifecycles, scripts and pursuit to branch 4c; the approved
[4c/4d split](phase-6-world-integration-plan.md) assigns globe UI and combined branch 4
acceptance to 4d before branch 5. Branch 4b merged in `ec91f48`. Campaign-event payload
effects remain guarded until branch 6; 4c owns scheduling and persistence.
Branch 4c now includes [alien-base activity and discovery](strategic-world-alien-base-activity-status.md):
daily scoring, facility sight and craft patrol sight with save/reload and precise
transition guards. [Daily alien-base mission generation](strategic-world-alien-base-generation-status.md)
now schedules linked missions with region/race selection and persistent limits.
[Monthly upgrades and race evolution](strategic-world-alien-base-monthly-status.md)
now execute through an isolated registered world operation, including link repair
and save preservation. Existing operation-base initialization, broader ordinary
objective waves and delayed hunting mission creation now execute; see
[mission status](strategic-mission-script-status.md). Creation-tick immediate waves,
new-base/deployment effects, special UFO hunting/escorts and actual monthly caller
composition remain open with the other 4c capabilities. Research-driven linked
base deletion is covered by its cleanup slice below.

The first branch of the [2026-09-05 review](project-review-2026-09-05.md) corrects
compiled-cache resource dependencies: shared TAB/CAT headers and lengths now participate
in cache identity, with public loose/ZIP, malformed-input, precedence, override, and
cached/fresh regression scenarios. The second repair now projects starting scientists
and engineers, preserves difficulty/overlay defaults, and verifies fresh/cached campaign
creation through atomic save/reload. The startup measurement and CI efficiency branch
is also implemented; see [startup/CI status](startup-ci-efficiency-status.md).
It adds stage attribution, reduces metadata-key allocation, and cancels superseded PR
validation. Cache deserialization remains the primary warm-start bottleneck; the
5-second target and native artifact caching are not claimed complete.

Suggested order:

1. New campaign and starting base.
2. Time progression and globe/world model.
3. Personnel, inventory, craft, transfers, facilities, and finance.
4. Research and manufacture.
5. Alien missions, UFO movement/detection, interception, and sites.
6. Monthly processing, events, strategic endings and underlying statistics/diary data;
   full presentation remains Phase 8 and battle-derived outcomes remain Phase 7.

Build a functional UI, but optimize for complete actions and information rather than
copying every legacy state. Every slice includes save fields, rules, and script bindings.

Exit gate:

- A modded campaign can be operated from creation through a validated, persisted
  strategic deployment request, with strategic save/reload at each major transition
  (met by branch 6: [Phase 6 status](phase-6-status.md#launch-gate)).
  Phase 7's first battle generator must consume that request to close the broader
  playable mission-launch gate; a request alone does not constitute a playable battle.

## Phase 7 — Playable battlescape vertical slice

The [Phase 7 delivery plan](phase-7-plan.md) splits the phase into eight branches and records the battle design in
[ADR 0038](decisions/0038-battle-aggregate.md). Branch 1 (battle generation) is complete
and merged: [battle generation status](battle-generation-status.md). Branch 2 (battle saves) is complete
and merged: [battle save status](battle-save-status.md). Branch 3 (session layer and battlescape UI) is complete and
merged: [battle session and UI status](battle-session-ui-status.md). Branch 4 (battle movement) is complete and merged
(PR #81): [battle movement status](battle-movement-status.md). Branch 5 (battle combat) is complete and merged
(PR #82): [battle combat status](battle-combat-status.md). Branch 6 (battle turns and AI) is complete and merged
(PR #83): [battle turns and AI status](battle-turns-ai-status.md). Branch 7 (battle outcome) is complete and merged
(PR #84): [battle outcome status](battle-outcome-status.md). Branch 8 (battle scripts, the corpus and Phase 7 closure) is complete and
merged (PR #85): [battle scripts and corpus status](battle-scripts-corpus-status.md). Phase 7 is closed. The
closure's evidence, the refusal inventory's owners and what Phase 8 inherits are in [Phase 7 status](phase-7-status.md).

Phase 7 inherits the Phase 6 named restrictions: every string in the
[refusal inventory](refusal-inventory.md)'s "Named restrictions" and "Tactical and battle boundaries"
classes (the 4c R3–R6 among them; [Phase 6 status](phase-6-status.md#refusal-inventory)). Its planning slice checks
them against the battle transitions and retires each through staged ticks or names its remaining owner. At the closure none
is left with a Phase 7 owner: the named restrictions are marks (a tick run on a shadow) or decided refusals of ADR 0045, and
the battle's own reasons are classified by what they are, eight of them owned by Phase 8
([Phase 7 status](phase-7-status.md#refusal-inventory)).

Suggested order:

1. Map generation, tiles, routes/nodes, deployments, units, inventories.
2. Camera/selection and action legality.
3. Movement, pathfinding, doors, falling, terrain interactions, fire/smoke/light.
4. Line of sight/voxel collision, projectiles, explosions, damage, death/unconsciousness.
5. Reactions, morale/panic, melee, psi, special abilities, environmental effects.
6. Turn processing, AI, objectives, abort/end mission, recovery and debriefing.
7. Tactical save/reload and all tactical script bindings/events.

Exit gate:

- Representative UFO, terror, base defense, alien base, final, underwater, and custom
  deployments can be completed under the compatibility corpus.
- Scenario snapshots agree on legal actions and rule-driven transitions; individual
  random outcomes and pixels may differ.

Both are met at the closure ([Phase 7 status](phase-7-status.md#exit-gate)); the acceptance play of the alien bases and
finals is a Phase 8 deliverable (below).

## Phase 8 — Feature breadth and user experience

The [Phase 8 delivery plan](phase-8-plan.md) splits the phase into fourteen branches, sets its exit gate and records
the audit's decisions as ADRs 0048–0053 (forecast budgets and promotion, the presentation layer, battle presentation,
input and display, audio, the client session port). Branch 1 (presentation foundation) is complete and merged (PR #87):
[presentation foundation status](presentation-foundation-status.md). Branch 2 (menus, saves and options) is complete and
merged (PR #88): [menus, saves and options status](menus-saves-options-status.md). Branch 3 (the battle map) is
complete and merged (PR #94): [battle map status](battle-map-status.md). Branch 4 (the battle's screens and the inventory) is
complete and merged (PR #103): [battle screens and inventory status](battle-screens-inventory-status.md). Branch 5 (game
audio) is complete and merged (PR #104): [game audio status](game-audio-status.md). Branch 6 (strategic promotion) is in
progress: [strategic promotion status](strategic-promotion-status.md).

Deliverables:

- Ufopaedia, statistics, diaries, graphs, mod manager, options, key binding, notes,
  debug/test facilities, screenshots, and remaining UI flows.
- Audio/music, AdLib/MIDI strategy, FLC/video playback, shaders/scalers, accessibility and high-DPI behavior
  (touch and controller support moved to Phase 9, below).
- Original UFO and TFTD save import and a Native AOT evaluation (maintainer, 2026-12-13).
- Packaging, data discovery, portable mode, crash reporting, localization, updater
  strategy, and migration documentation.
- The user folder's `mods` folder and log file (`Options.cpp:905`, `:1264-1268`): ported by Phase 8 branch 2 S1 and S2
  (ADR 0054); its S4 opens the game with them.
- The acceptance play of the alien base and final deployments: a staged acceptance class per UFO and TFTD
  alien base and final (`PrivateBattleDeploymentSaveTests.StageStrategic`), played for ten turns with a
  reload after each like the other deployments' classes. Phase 7 generates, reloads and compares them with
  the reference oracle only (`docs/battle-scripts-corpus-status.md`, "S19f2"; maintainer's decision
  2026-12-12).
- Close every remaining rule, script, asset, save, and gameplay matrix entry that names Phase 8 (the plan's exit gate).

## Phase 9 — Compatibility hardening and release

Deliverables:

- Automated runs across the full mod/save/asset corpus on supported operating systems.
- Long campaigns, repeated save cycles, memory/allocation profiling, malformed-input
  testing, and performance tuning using representative large mods.
- Documented intentional differences, known issues, minimum hardware, packaging, and
  upgrade/rollback procedures.
- Community beta with save backups and clear compatibility reporting.
- Whether to support controller and touch input, on the input action map
  ([ADR 0051](decisions/0051-input-actions-and-display.md)); moved from Phase 8 on 2026-12-13.

Release gate:

- No silent unsupported rules or script operations in the declared compatibility scope.
- Strategic and tactical save compatibility matrices are complete.
- Original asset format matrix is complete.
- Representative vanilla and large modded campaigns are finishable.
- Crashes, data loss, and incorrect rule execution are release blockers.

## Workstream coordination

The following can proceed in parallel after Phase 1 interfaces stabilize:

- Resource codecs and indexed rendering.
- YAML/rules inventory and typed rule batches.
- Script parser/VM core.
- Reference fixture capture and scenario harness.

Gameplay work should be sliced end-to-end across rules, state, scripting, persistence,
and minimal UI. Avoid assigning all saves or all UI to a late integration phase.
Each slice uses gameplay-owned capture/restoration contracts and an external save
adapter; persistence representations must not become runtime models.

Time advancement now publishes fixed-size trigger summaries with allocation-free
ordered replay, and presentation uses separate lightweight campaign query and command
ports instead of persistence capture. See
[ADR 0019](decisions/0019-bounded-time-events-and-campaign-queries.md).

Installation discovery, activation planning, runtime content publication, progress,
cancellation, and structured failures are now centralized for application and headless
scenario startup. Audit and memory-measurement tools reuse planning without surrendering
their specialized lifetime controls. See
[ADR 0020](decisions/0020-installation-bootstrap.md).

Every front end runs through a host-client boundary
([ADR 0037](decisions/0037-host-authoritative-session.md)): the host owns state, rules, randomness,
the clock and saves; clients own presentation. The first public release uses this boundary for
single-player, as one host and one local client in one process, so multiplayer later needs only a
protocol and thin remote clients. A session layer is built before the battlescape UI:
- player identity on commands;
- broadcasting committed events;
- the host-side clock and pause policy moved out of `GeoscapeClient`;
- per-actor logistics quotes.

See the audit's [recommended order](project-audit-2026-10-18.md#part-4--recommended-order), step 4. Until
then, new code follows ADR 0037's rules (summarized in `AGENTS.md`).

Trusted managed extensions use a separate versioned abstractions assembly, manual
installation, narrow capabilities, callback failure containment, and a bounded
save-neutral state envelope. Tactical AI and live save integration remain attached to
their owning gameplay slices. See
[ADR 0021](decisions/0021-versioned-managed-extensions.md).

## Immediate next tasks

Phase 7 is closed and merged (PR #85; [Phase 7 status](phase-7-status.md)). The
[2026-12-13 project audit](project-audit-2026-12-13.md) reviewed the code before Phase 8; its
[recommended order](project-audit-2026-12-13.md#part-f--recommended-order) comes first:

1. The audit's housekeeping branch (documentation drift, the compatibility matrices, a strict refusal inventory, the
   local verify; done on `claude/audit-housekeeping`, see the audit's progress) and its correctness fixes (the
   two staging-mode failures, a refused battle finish, query faults, the campaign's fault model and the host's
   exception boundary; done on the same branch).
2. The measurements the audit asks for before deciding the forecasts' future (Rosigma's one-day speed with promotion,
   startup and memory, the forecasts' peak work; done, see the audit's progress: promotion is cheap, two Rosigma
   saves stand only 5–10 times below a forecast bound, and retained content memory grew eightfold since September, from per-cell sprite descriptors, now compacted).
3. The Phase 8 planning slice: done, the [Phase 8 plan](phase-8-plan.md) with ADRs 0048–0053.
4. Phase 8 branch 1, `claude/presentation-foundation` ([status](presentation-foundation-status.md)): done. Branch 2,
   `claude/menus-saves-options` ([status](menus-saves-options-status.md)): done. Branch 3, `claude/battle-map`
   ([status](battle-map-status.md)): done. Branch 4, `claude/battle-screens-inventory`
   ([status](battle-screens-inventory-status.md)): done. Branch 5, `claude/game-audio`
   ([status](game-audio-status.md)): done. Branch 6, `claude/strategic-promotion`
   ([status](strategic-promotion-status.md)): in progress.
5. Continue adding focused executable C++ probes, compatibility matrix entries, and controlled benchmarks with every
   compatibility-sensitive slice.

The Phase 6 branch 4c checkpoints that were kept here are in the
[4c plan](phase-6-world-integration-plan.md#checkpoints-formerly-in-the-implementation-plan-2026-10-03).
