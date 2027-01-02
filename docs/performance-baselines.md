# Performance baselines

`benchmarks/Oxce.Benchmarks` is the controlled microbenchmark suite for operations that
are expected to become hot as compatibility coverage grows. It uses BenchmarkDotNet
with memory diagnostics and deterministic synthetic inputs; private assets and mods are
not required.

## Current benchmark workloads

| Area | Workload |
|---|---|
| VFS scanning | Recursively scan 5,000 files distributed across 50 directories. |
| Catalog construction | Finalize eight layers of 2,000 resources each, with overlapping virtual paths. |
| Path handling | Normalize 1,024 mixed-case backslash paths, perform mixed hit/miss catalog lookups, and compare legacy per-layer normalization with one-time slice normalization. |
| Finalized maps | Compare `Dictionary` and `FrozenDictionary` construction, allocation, and mixed hit/miss lookup at 2,000 and 16,000 entries. |
| YAML | Parse a 1,000-entry ruleset-shaped mapping and repeatedly look up keys near its end plus missing keys. |
| Phase 3/4 content | Compose, type, dependency-validate, compile defaults/tags/events/rule scripts/stat bonuses, and normalize the bundled script-content fixture through the aggregate snapshot. |
| Indexed rendering | Opaque 320x200 blit, transparent 64x80 sprite blit, six-point polygon fill, and 640x400 indexed-to-RGBA conversion. |
| Audio (`--audio-profile`) | The mixer's buffers from the first one of a process on, with every voice and a track; the pieces of a folder's MIDI files with a given font. |
| Audio | Mix 1,024 stereo frames from sixteen looping 48 kHz stereo voices, both uncontended and while a control thread continuously changes bus gain. |
| Content lifetime | Compare normal runtime publication with explicit audit-artifact retention for the public script-content fixture. |
| Script VM | Compare the allocating result adapter with prepared scalar, host-call, and three-program event frames. |
| Geoscape frames | Render a busy synthetic globe (48×24 land quads, 64 markers, 16 radars, 12 paths, 48 labels at dusk) and redraw the geoscape client with the interception list open over 32 detected UFOs, at the nearest and farthest zoom. |

Setup constructs files, layers, YAML, surfaces, palettes, clips, and output buffers
outside the measured operations. Batched benchmarks declare their operations-per-invoke
count, so reported time and allocation columns remain per logical operation.

The aggregate Phase 3 workload is retained as an end-to-end startup signal, but it must
not be the only content measurement. The architecture review requires separate
parse/compose, type/link-from-composed-input, and manifest workloads plus parse-pass
instrumentation. Optional private runs should exercise complete `xcom1` and large
community-mod chains. See
[`architecture-performance-review.md`](architecture-performance-review.md).

## Running and comparing results

Build validation, including CI, compiles the benchmark project as part of `Oxce.slnx`
but does not execute it. Shared CI machines are unsuitable for performance gates.

List or smoke-test the discovered benchmarks:

```powershell
dotnet run --project benchmarks/Oxce.Benchmarks -c Release --no-build -- --list flat
dotnet run --project benchmarks/Oxce.Benchmarks -c Release --no-build -- --job Dry --filter "*VirtualPathLookupBenchmarks*"
```

For a comparison used to justify an optimization, use the same machine, SDK, runtime,
power profile, command, and idle-process conditions for the before and after commits:

```powershell
dotnet run --project benchmarks/Oxce.Benchmarks -c Release --no-build -- `
  --job Short --artifacts artifacts/benchmarks/<commit-or-label>
```

Record the commit, CPU, OS, .NET SDK/runtime, power profile, and command with retained
results. BenchmarkDotNet records the main runtime and hardware details in its output.
`artifacts/` is ignored; results should only be committed when they support a documented
decision and the environment metadata accompanies them. A dry job validates execution
but is not statistical performance evidence.

## Item 7 VFS evaluation

Measured on 2026-08-20 from the item 7 candidate based on `c094c28`, using the
documented `Short` job on Windows 11, a Ryzen 9 7940HS, .NET SDK 10.0.302, and .NET
runtime 10.0.10. These short runs guide the implementation decision; they are not CI
performance gates.

Normalizing a requested path once before probing all eight VFS layers reduced layered
slice lookup from 678.76 ns and 1,752 B to 178.18 ns and 296 B per lookup. This is a
74% time reduction and an 83% allocation reduction in the synthetic workload. The
public layer lookup continues to normalize untrusted caller input; only the catalog's
internal canonical-path route bypasses repeated normalization.

Removing per-directory sorting left the required final whole-layer ordinal sort in
place. The scan workload changed from 114.59 ms and 4.49 MB to 119.30 ms and 4.38 MB.
The short-run timing difference is not evidence of a speedup, but the intermediate
arrays and sorts are eliminated and deterministic catalog order remains covered by
tests and the C++-derived VFS fixture.

`FrozenDictionary` is not adopted for VFS catalogs at this stage. The evaluation found:

| Entries | Dictionary build | Frozen build | Dictionary lookup | Frozen lookup |
|---:|---:|---:|---:|---:|
| 2,000 | 8.61 us / 65,456 B | 134.01 us / 172,872 B | 9.68 ns | 4.84 ns |
| 16,000 | 100.26 us / 491,237 B | 1.59 ms / 1,430,418 B | 10.34 ns | 6.62 ns |

Freezing made construction about 16 times slower and allocated 2.6-2.9 times as much
for a 3.7-4.8 ns lookup saving. Even the conservative replacement-cost comparison
requires roughly 26,000 lookups at 2,000 entries or 400,000 at 16,000 entries to repay
construction time; converting the already-built mutable catalog would cost more. Keep
`Dictionary` until end-to-end profiling demonstrates enough repeated lookups in a
long-lived finalized catalog. Reconsider freezing the resolved catalog first, rather
than every individual layer.

The Phase 3 lazy ZIP-source implementation was checked against the same directory scan
workload on 2026-08-20. Its specialized loose-file representation measured 93.74 ms and
4.38 MB, retaining the item 7 allocation level; ZIP-only state does not enlarge ordinary
directory entries. Short-run timing remains informational rather than a performance
gate.

The portable Unicode canonicalization slice was measured on 2026-09-04 on the same
Ryzen 9 7940HS host, .NET SDK 10.0.302, and runtime 10.0.10. The established ASCII
normalization workload measured 102.4 ns and 376 B per operation, compared with the
earlier 90.9 ns and 376 B baseline. A new representative Unicode workload measured
343.6 ns and 216 B. The compatibility path remains a small part of discovery and content
startup; ASCII inputs bypass rune mapping, while non-ASCII inputs receive scalar
validation and the pinned-reference-compatible mapping.

## 2026-08-29 content-build and YAML evaluation

Measured on Windows 11 with a Ryzen 9 7940HS, .NET SDK 10.0.302, runtime 10.0.10,
BenchmarkDotNet 0.15.8, and the documented `Short` job. The before content result is
from documentation commit `9b4611e`; the after result is from the single-parse candidate
on `codex/architecture-performance-foundations`.

Parsing every ordered ruleset once and sharing the resulting immutable document catalog
across composition, typed family loading, special sections, and manifest normalization
reduced the public Phase 3 end-to-end workload from 3.198 ms and 3.62 MB to 424.285 us
and 485.98 KB. That is approximately a 7.5-times throughput improvement and an 87%
allocation reduction on the fixture. The after benchmark also separates the stages:

| Stage | Mean | Allocated |
|---|---:|---:|
| Parse ruleset documents | 218.344 us | 290.30 KB |
| Compose parsed documents | 8.413 us | 33.15 KB |
| Load and validate aggregate catalog | 422.549 us | 417.05 KB |
| Normalize a prebuilt manifest | 57.053 us | 70.03 KB |

The parsed-file count is exposed by the build result and asserted by tests, so future
aggregate consumers cannot silently reintroduce multiple parse passes without changing
observable instrumentation.

Phase 4 retains the parsed document catalog in the durable snapshot and adds
`LoadValidateAndCompileScripts` beside the earlier stage measurements. It uses the
public `script-content` fixture and covers the seven defaults plus global tags/events,
rule scripts, initial values, and legacy stat conversion. No timing is recorded here:
the benchmark is compiled in CI and dry-run validated locally, while statistical
baselines must follow the controlled-machine procedure above.

A lazy ordinal scalar-key index for mappings with at least 16 entries reduced the
representative repeated lookup from 2.891 us and 32 B to 8.450 ns and zero allocation,
approximately 342 times faster. Representative parse allocation increased from
4,329,992 B to 4,338,000 B (8,008 B, or 0.18%). Parse timing changed from 3.155 ms to
3.391 ms, but the short-run confidence intervals are broad and overlap, so this is not
evidence of a parse regression. The index preserves the ordered entries, first-value
`TryGet` behavior, and duplicate enumeration through `GetAll`; the measured lookup gain
justifies retaining it.

The SDL host compares each drawn frame's pixels, palette and placement with the presented
one's and keeps its RGBA staging buffer pinned for the run. An unchanged frame performs no indexed-to-RGBA conversion,
texture upload, clear, copy, or present operation. This is a structural elimination of
the entire idle-frame workload rather than a faster implementation of it; native SDL
smoke validation remains part of the platform validation workflow.

### Private 40k/Rosigma installation acceptance

The same candidate was checked against the user-owned complete
`xcom1` -> `40k` -> `40k_ROSIGMA_edits` chain on 2026-08-29. The audit consumed 512
ruleset files sourced from the installation and mapped its declared external `UFO`
resource directory. Both candidate runs reached `linked`, reported the expected 8,818
warnings and zero errors, and emitted the same 9,274,826-byte typed manifest with SHA-256
`6153996A44CFB42DD39FEAB6B56FD1BB7A55530FB2CF8A14B3B9655AFFE3728C`.

As a direct behavioral and wall-clock comparison, documentation commit `9b4611e` was
run against the identical isolated input. Its two process-level runs took 14.593 and
14.869 seconds; the candidate took 4.888 and 4.918 seconds. The averages are 14.731
versus 4.903 seconds, approximately a 3.0-times end-to-end improvement. All four output
manifests were byte-identical. These timings include process startup, mod/resource
discovery, parsing, composition, typing, validation, and manifest writing. They are
acceptance evidence rather than a BenchmarkDotNet performance gate, but they confirm
that the synthetic-fixture improvement carries over to the intended large mod chain.

### Phase 4 full-installation script acceptance

The merged Phase 4 result and its corrective candidate were audited on 2026-08-30
against the same user-owned installation with `audit-content-install`. The corrective
run parsed 512 ruleset files, attempted 3,875 scripts, retained 3,536 compiled script
artifacts, composed 31 event plans, registered 580 tags, and validated 13,651 initial
values. It reached `scripts-compiled` with the installation's expected 8,818 warnings
and zero errors. Three process-level runs emitted byte-identical 9,591,410-byte typed
manifests with SHA-256
`C52A5EA199A378EA557ACD9E86B87977DB107A81C1A92817ACF421B2C579B02D`.

The corrective audit closed failures in unique-best editable-pointer overload scoring,
catalog list-loop lowering, custom-type operations that share scalar core names, the
hidden typed `set` binding, and file-scoped `RuleList.current`. The manifest hash differs
from the Phase 3 acceptance above because later content work changed normalized output;
the earlier result remains the historical performance comparison baseline.

### Campaign time-event retention

Campaign time advancement originally retained one `CampaignTimeTrigger` per five-second
tick. The maximum command therefore created a one-million-element event array even
though consumers only needed aggregate notification and deterministic ordering. The
campaign now accumulates a fixed-size six-counter summary and can replay the ordered
sequence from its previous time and tick count through a struct enumerator. A warmed
one-million-tick unit scenario must allocate no more than 16 KiB on the calling thread.
This is a regression gate for retained memory, not a timing benchmark; per-tick gameplay
and script actions will continue to execute synchronously in the authoritative loop.

### Post-Phase-4 staged-corpus baseline

The self-contained staging workflow was exercised on 2026-08-30 against the same owned
40k/Rosigma installation. The staged corpus contains 29,926 files and 2,648,645,693
bytes across `common`, `standard`, `UFO`, `TFTD`, and `user/mods`; an independent
validation pass checked every size and SHA-256 hash. Raw content and the detailed
manifest remain ignored under `artifacts/private-install/`.

Three separate Release audit processes ran on Windows 11 build 26200, Ryzen 9 7940HS,
16 logical processors, x64, and .NET SDK 10.0.302. The two labelled warm-process runs
had these medians:

| Measurement | Median |
|---|---:|
| Process elapsed, including discovery, audit normalization, and manifest write | 9.135 s |
| Content snapshot build | 7.617 s |
| Allocation during content snapshot build | 2.452 GiB |
| Managed bytes retained over the pre-build baseline | 299.9 MiB |
| Peak process working set | 657.2 MiB |

All runs parsed 512 files, attempted 3,875 scripts, retained 3,536 artifacts, reported
8,818 expected diagnostics with zero errors, and reproduced the 9,591,410-byte semantic
manifest with SHA-256
`C52A5EA199A378EA557ACD9E86B87977DB107A81C1A92817ACF421B2C579B02D`.

This capture does not claim a cold-cache number because staging validation reads every
file immediately beforehand. The retained-managed figure is a conservative process
delta and can include build diagnostics still rooted by the audit call; therefore it
establishes that content itself is below the 512 MiB budget, not its exact exclusive
size. The content-build median alone exceeds the 5 s warm-startup target before later
resource resolution exists, and the roughly 2.45 GiB transient allocation confirms
that runtime ownership and build-session separation should remain the first
optimization slice.

### Runtime-content ownership result

Slice 1 was measured on 2026-09-01 with the same staged corpus, host, x64 environment,
and .NET SDK 10.0.302. Each of three samples used a semantic-audit process followed by
a separate runtime-only measurement process. The two warm samples produced these
medians:

| Measurement | Pre-slice baseline | Slice 1 |
|---|---:|---:|
| Audit process elapsed | 9.135 s | 9.272 s |
| Audit content-build elapsed | 7.617 s | 7.279 s |
| Runtime build allocation | 2.452 GiB conservative audit measurement | 1.883 GiB |
| Retained managed bytes | 299.9 MiB conservative audit delta | 156.1 MiB runtime-only |
| Source-file/API scopes | one full catalog per source | 510 file views / 50 shared scopes |

The allocation change is approximately a 23% reduction. The retained figures have
different boundaries: the earlier result included diagnostics and audit state, while
the new runtime-only command deliberately drops those objects before its forced-GC
measurement. The new number is the repeatable publication baseline, not a claim that
all of the apparent 48% difference came from runtime content.

No wall-clock improvement is established. The audit-process boundary was about 1.5%
slower while the audited build was about 4.4% faster than the earlier run. The runs
occurred on different days without a pinned power or thermal state, so neither change
is evidence of a regression or speedup. Stage measurements on the runtime-only warm
runs were approximately 2.345 s parse, 0.106 s compose, 2.152 s type/link, and 3.039 s
script compilation. Those boundaries identify parsing and script compilation as the
next profiling targets.

All three audits retained the established 512 files, 3,875 attempted scripts, 3,536
artifacts, 31 event plans, 580 tags, 13,651 initial values, 8,818 warnings, and zero
errors. Their 9,591,410-byte manifests were byte-identical with SHA-256
`C52A5EA199A378EA557ACD9E86B87977DB107A81C1A92817ACF421B2C579B02D`.
Audit-mode retained memory remained approximately 300 MiB, demonstrating that the
normal runtime reduction comes from releasing ownership rather than weakening the
audit oracle.

### Compact script-runtime result

Slice 2 added `ScriptVmBenchmarks` before changing the runtime representation. On
2026-09-01, the pre-change Dry smoke job reported 1,336 B for scalar execution, 1,504 B
for scalar host-call execution, and 5,520 B for a three-program event chain through the
only available result API.

After introducing packed programs and prepared execution frames, the same six-workload
Dry job on the Ryzen 9 7940HS, .NET SDK 10.0.302, and .NET runtime 10.0.10 reported:

| Workload | Allocated | Dry elapsed |
|---|---:|---:|
| Result adapter, scalar | 2,168 B | 1.243 ms |
| Result adapter, host call | 2,256 B | 1.225 ms |
| Result adapter, three-program event | 7,824 B | 2.454 ms |
| Prepared scalar frame | 0 B | 236.7 us |
| Prepared host frame | 0 B | 245.2 us |
| Prepared three-program event frame | 0 B | 324.7 us |

The allocating adapter now includes construction of a bounded frame and intentionally
remains a convenience API; gameplay hot paths must use the positional frame API. The
zero-allocation result is also asserted over repeated scalar execution in the unit
suite. Dry timings include cold-launch and single-iteration effects, so they establish
workload operation and allocation boundaries but are not statistical speedup evidence.

The staged Rosigma audit still compiled 512 files and 3,875 attempted scripts into
3,536 artifacts with 8,818 warnings and zero errors. Its normalized 9,591,410-byte
manifest retained SHA-256
`C52A5EA199A378EA557ACD9E86B87977DB107A81C1A92817ACF421B2C579B02D`.

### Resource-runtime result

Slice 3 was measured on 2026-09-02 on the same Ryzen 9 7940HS host, .NET SDK
10.0.302, and .NET runtime 10.0.10. The staged 40k/Rosigma audit reached
`scripts-compiled`, resolved 24,623 final immutable descriptors after overrides, and retained the established
512 files, 3,875 attempted scripts, 3,536 script artifacts, 8,818 warnings, and zero
errors. Across the two warm processes, resource resolution had a 203.2 ms median and
allocated 32.1 MiB; the complete build had a 6.753 s median and retained 159.2 MiB of
runtime content over its pre-build baseline. No resource body was decoded during startup.

The `ResourceRuntimeBenchmarks` ShortRun used one 256 KiB payload through directory and
compressed-ZIP VFS sources:

| Workload | Mean | Allocated |
|---|---:|---:|
| Directory cold load into an empty runtime | 345.9 us | 849.3 KiB |
| ZIP cold load into an empty runtime | 349.8 us | 1,239.2 KiB |
| Directory warm cache hit | 32.7 ns | 0 B |
| ZIP warm cache hit | 26.3 ns | 0 B |

ZIP cold time was about 1.1% above directory cold time. Although opening an archive
allocated more, the normal repeated path is the allocation-free decoded cache hit.
This result does not justify adding an archive pool with shared lifetime, locking, and
file-handle complexity. The benchmark remains in-tree so that decision can be revisited
if future streaming or uncached workloads show a material difference.

### Runtime-rule-linking result

Slice 4 was measured on 2026-09-02 on the same Ryzen 9 7940HS host, .NET SDK
10.0.302, and .NET runtime 10.0.10. The `RuntimeRuleLinkingBenchmarks` ShortRun used
the public multi-mod strategic fixture and allocated no managed memory per operation:

| Workload | Mean | Relative to compatibility lookup |
|---|---:|---:|
| Compatibility-model string lookup | 6.073 ns | 1.00 |
| Runtime-model boundary string lookup | 4.987 ns | 0.82 |
| Pre-linked direct rule access | 1.256 ns | 0.21 |
| Pre-linked relationship plus external-ID access | 2.289 ns | 0.38 |

The intended gameplay path is pre-linked direct access; string lookup remains available
at external boundaries. The nanosecond-scale fixture is a controlled representation
comparison, not an end-to-end gameplay forecast.

The three-process staged 40k/Rosigma capture reached `runtime-linked` with 12,542
projected rules/scripts, 24,623 resource descriptors, 512 parsed files, 3,875 attempted
scripts, 3,536 script artifacts, 8,818 warnings, and zero errors. Across the two warm
runs, runtime linking had a 125.1 ms median and allocated 12.6 MiB. Complete build time
was 7.189 s and runtime content retained 165.5 MiB over the pre-build baseline, about
6.3 MiB above the Slice 3 result. All three semantic manifests remained byte-identical
at 9,591,410 bytes with SHA-256
`C52A5EA199A378EA557ACD9E86B87977DB107A81C1A92817ACF421B2C579B02D`.

### Campaign capture and save result

Slice 5 was measured on 2026-09-03 on the same Ryzen 9 7940HS host, .NET SDK
10.0.302, and .NET runtime 10.0.10. `CampaignSaveBenchmarks` uses the supplied early
40k/Rosigma save and its retained opaque YAML sidecar:

| Workload | Mean | Allocated |
|---|---:|---:|
| Save-neutral capture | 12.98 us | 14.06 KiB |
| OXCE YAML overlay emit | 241.81 us | 515.55 KiB |
| YAML parse, link, validate, and restore | 1.361 ms | 1,761.91 KiB |

The representative capture is small enough that segmented or copy-on-write snapshots
are not justified yet. YAML parsing dominates allocations, but save operations are not
a frame-time path. Revisit the design after personnel, inventory, missions, and the
tactical graph are modeled; preserve this benchmark so growth is visible.

### Runtime performance-hardening result

Slice 6 was measured on 2026-09-03 on the same Ryzen 9 7940HS host, .NET SDK
10.0.302, and .NET runtime 10.0.10. ShortRun results use 1,024-frame stereo output at
48 kHz, so the buffer duration is 21.33 ms:

| Workload | Mean | Allocated | Derived callback share |
|---|---:|---:|---:|
| Mix sixteen looping stereo voices | 110.886 ns/frame | 0 B | 113.55 us/callback; 0.53% |
| Same mix while another thread continuously changes bus gain | 120.302 ns/frame | 0 B | 123.19 us/callback; 0.58% |

Even deliberately continuous control activity adds only about 8.5% to mixer time and
leaves the callback far below the 25%-of-buffer target. This does not justify replacing
the current synchronization with a bounded command queue or immutable voice snapshots.
The contention benchmark and a 10,000-callback deadlock/liveness test remain in-tree so
that decision can be revisited when decoding and streaming voices are integrated.

The indexed rendering baseline measured a changed 640x400 conversion at 280.937 us
with zero allocation. A six-point polygon initially measured 6.245 us and 72 B per
call. Caller-provided scratch storage plus stack/pooled convenience storage reduced the
same workload to 6.192 us and zero allocation without changing raster output. The
conversion result is well below the 4 ms presentation target and does not justify SIMD,
dirty rectangles, locked textures, or a palette shader at this stage.

The pinned SDL 3.4.10 Windows x64 dummy-backend smoke presented one changed 160x100
frame in 2.560 ms and suppressed 123 unchanged presentation attempts during its
two-second run. This is a local integration observation rather than a percentile.
Runtime diagnostics and all three native CI jobs now expose changed-frame duration and
idle suppression, allowing representative UI workloads to supply the eventual p95.

Long-run regression tests cycle a three-entry resource working set 10,000 times under
an eight-byte cache budget, emit/load a stable save 100 times, execute a prepared
three-program script event 10,000 times with zero managed allocation, and compare two
same-seed campaigns after 200,000 five-second ticks. These tests establish boundedness,
stability, and determinism; they are not throughput benchmarks.

### Script-compilation allocation result

The September compiler-allocation slice was measured on 2026-09-04 on the same Ryzen 9
7940HS host, .NET SDK 10.0.302, and .NET runtime 10.0.10. Tag scopes now use a monotonic
catalog revision and materialize only on a scope-cache miss. Initial-value validation
uses builder indexes directly. Binding candidates are indexed once by name and parser
group, and ordinary/list overload selection uses one pass without temporary score and
winner arrays.

The public `script-content` ShortRun comparison produced:

| Version | Mean | Allocated |
|---|---:|---:|
| Before | 827.2 us | 802.52 KiB |
| After | 840.3 us | 778.83 KiB |

Allocation fell by 23.69 KiB, or 2.95%. The timing confidence intervals overlap, so
this workload establishes no speedup or regression. An attempted per-scope constant
index increased allocation to 963.31 KiB and was removed before publication.

The staged 40k/Rosigma comparison used the preceding runtime-rule-linking capture as
its baseline and the same three-process audit/runtime harness. Warm medians were:

| Measurement | Before | After | Change |
|---|---:|---:|---:|
| Script compilation | 2,433.1 ms | 1,926.1 ms | -20.8% observed |
| Script compilation allocation | 816.7 MiB | 717.7 MiB | -12.1% |
| Complete content build | 7,188.9 ms | 6,165.1 ms | -14.2% observed |
| Complete build allocation | 1,942.1 MiB | 1,852.9 MiB | -4.6% |
| Retained runtime content | 165.5 MiB | 168.6 MiB | +3.1 MiB |

The retained increase includes the shared parser-group binding index and remains well
inside the 512 MiB budget; it is accepted in exchange for about 99 MiB less transient
script allocation. Wall-clock changes are observations rather than hard gates because
the captures are not interleaved. All runs retained 512 files, 3,875 attempted scripts,
3,536 artifacts, 580 tags, 13,651 initial values, 8,818 warnings, and zero errors. The
50 API scopes caused 51 tag-catalog materializations including final publication, and
all semantic manifests remained byte-identical at 9,591,410 bytes with SHA-256
`C52A5EA199A378EA557ACD9E86B87977DB107A81C1A92817ACF421B2C579B02D`.

### Compiled-content cache result

The versioned-cache slice was measured on 2026-09-04 on the same Ryzen 9 7940HS host,
.NET SDK 10.0.302, and .NET runtime 10.0.10. Each value below is the median of three
separate production-loader processes against the staged 40k/Rosigma installation,
except the one-time cache publication row:

| Production load | Elapsed | Current-thread allocation | Change from fresh |
|---|---:|---:|---:|
| Cache disabled, fresh median | 7,811.5 ms | 1,888.6 MiB | baseline |
| Stale rejection and cache publication | 11,621.3 ms | 2,078.2 MiB | +48.8% elapsed; +10.0% allocation |
| Warm cache-hit median | 5,366.8 ms | 943.0 MiB | -31.3% elapsed; -50.1% allocation |

The gzip image plus identity header is 19,037,803 bytes (18.16 MiB). All runs published
512 parsed files, 3,536 script artifacts, 24,623 resource descriptors, and 3,387
compatibility entries.
The cache persists the cold compatibility graph but deliberately recreates generation
handles and runtime-rule projections, so the remaining warm cost is not merely file I/O.
The stale identity was rejected from the fixed header before decompression. The slower
publication run is accepted because caching is optional, atomic, and amortized
over later launches; a no-compression experiment produced a 231 MiB image and was
rejected. Wall-clock values remain local observations rather than CI gates.

### Resource dependency correction validation (2026-09-05)

After adding bounded TAB/CAT metadata fingerprints, four separate Release
`measure-cached-content-install` processes exercised the staged 40k/Rosigma installation
with an isolated cache. The publication run took 13,867.3 ms; subsequent hits took
7,585.6, 7,267.9, and 7,333.6 ms (median 7,333.6 ms). Median current-thread allocation
was 961.7 MiB. Each load published 512 parsed files, 3,536 scripts, 24,623 descriptors,
and 12,542 runtime rules/scripts. The cache image was 19,037,799 bytes.

These are current integration observations, not a controlled before/after benchmark:
the earlier September baseline was collected in a different session. They establish
successful cache publication/restoration on the representative installation, not a
performance improvement. Warm startup remains above the 5-second target and belongs
to the planned startup-measurement follow-up. The new dependency probes read at most
four logical bytes plus length metadata per selected shared-count input; VFS construction
and archive opening still have costs. Raw outputs remain under ignored
`artifacts/cache-resource-dependency-20260905/run-*.json`.

### Startup stage attribution and metadata lookup (2026-09-05)

The startup/CI branch measured the same staged 40k/Rosigma install on the existing
Windows host with SDK 10.0.302. The instrumented baseline and candidate each used
one excluded publication/rebuild process and three separate warm-hit processes. No
build or test run overlapped these measurements. Raw JSON is retained under ignored
`artifacts/startup-stages-20260905/{baseline,candidate}-*.json`.

| Stage | Baseline median | Candidate median | Baseline allocation | Candidate allocation |
|---|---:|---:|---:|---:|
| Discovery and planning | 773.1 ms | 680.2 ms | 50,108,232 B | 50,108,232 B |
| Cache key | 182.5 ms | 116.9 ms | 16,511,536 B | 7,847,720 B |
| Cache read, decompress, deserialize | 6,204.1 ms | 5,834.6 ms | 915,615,120 B | 914,915,032 B |
| Resource restoration | 70.8 ms | 57.2 ms | 9,611,888 B | 9,611,888 B |
| Runtime rule linking | 173.3 ms | 144.8 ms | 13,427,952 B | 13,427,952 B |
| Runtime publication | 19.3 ms | 17.4 ms | 418,000 B | 418,000 B |

The change replaces full VFS catalog construction during key hashing with reverse
layer lookups for the bounded metadata inventory. It removes 8,663,816 B (52.5%) of
median key-stage allocation. Overall observed warm median changed from 7,435.4 ms
to 6,874.3 ms, but this is a short sequential sample without confidence intervals:
unchanged stages also ran faster, so the whole timing difference cannot be attributed
to this change. The allocation reduction is the primary acceptance evidence.

All runs published 512 input files, 3,536 scripts, 24,623 resource descriptors, and
12,542 runtime rules/scripts. Cache read/deserialization is about 85% of candidate
startup; the 5-second target remains open. Further work should profile converters and
the cold reconstruction graph before considering parallel loading or a new cache format.
See [startup/CI status](startup-ci-efficiency-status.md) for scope and CI deferrals.

### Hot runtime-content retention result

The hot/cold content-partitioning slice was measured on 2026-09-04 on the same Ryzen 9
7940HS host, .NET SDK 10.0.302, and .NET runtime 10.0.10. Three separate
`measure-content-install` processes loaded staged 40k/Rosigma content and returned only
`RuntimeContent` across a non-inlined boundary. The retained-byte results were
31,676,376, 31,676,376, and 31,707,096; the 31,676,376-byte median is 30.2 MiB after
full collection:

| Retained content | Before | After | Change |
|---|---:|---:|---:|
| Production `RuntimeContent` | 168.6 MiB | 30.2 MiB | -138.4 MiB; -82.1% |

The hot root still contains 12,542 runtime rules/scripts, 24,623 resource descriptors,
3,536 compiled script artifacts, 580 tags, and 13,651 initial values. The complete typed
catalog, 3,387 deferred compatibility entries, YAML nodes, and rule provenance are now
owned by `ContentCompatibilityData` and are collectible after publication. Median build
time was 7.036 s and build allocation remained about 1.81 GiB; this slice targets
steady-state size rather than construction work. The fresh semantic manifest remained
9,591,410 bytes with SHA-256
`C52A5EA199A378EA557ACD9E86B87977DB107A81C1A92817ACF421B2C579B02D`.

### Geoscape time-advance and price-script result (2026-10-06)

`CampaignTimeAdvanceBenchmarks` and `PriceScriptBenchmarks` run on public fixtures
(`strategic-logistics` plus the `strategic-world`/`strategic-hunting` overlays), so they
need no private data. Time advance is reported per five-second tick over one in-game hour.
Each scenario is validated outside the timed region: full advance, unchanged actor
population, and active pursuit or escort formations at the end. The reference performs
17,280 ticks per in-game day, which at one-day speed is one `geoClockSpeed` frame
(80 ms by default).

Measured in the Linux VM (2 cores, .NET SDK 10.0.401) with the in-process toolchain and 12
warmup iterations; absolute values are host-dependent. "Before" is `1ab61ff`.

| Scenario | Before | After | Allocated |
|---|---:|---:|---:|
| 32 flying UFOs | 36.8 us/tick | 18.3 us/tick | 6.5 KiB/tick |
| 128 flying UFOs | 133.4 us/tick | 63.2 us/tick | 26.1 KiB/tick |
| 32 UFOs, two crafts pursuing | 52.5 us/tick | 21.0 us/tick | 7.0 KiB/tick |
| 8 leaders with 24 hunter-killer escorts, 5-second speed | 50.0 us/tick | 35.8 us/tick | 25.9 KiB/tick |
| 8 leaders with 24 hunter-killer escorts, one-day speed | 40.8 us/tick | 26.9 us/tick | 17.6 KiB/tick |
| Purchase quote, 400 items, one global price event | 795.8 us | 371.2 us | 1.23 MiB -> 169 KiB |
| Purchase quote, 400 items, one script per item | 696.5 us | 366.4 us | 1.05 MiB -> 156 KiB |

The world preflight recomputed each UFO's waypoint distance and full movement step in
several independent checks. Status-only checks now skip the movement step, a step reuses
its distance, and distances are memoized for one preflight pass by the exact coordinate
bits. The craft-movement preflight evaluates the craft-independent terminal UFO arrival
once instead of once per pursuing craft. Price invocations cache their ordered programs,
binding checks and host providers per item and parser, and replay the original setup
work charges and refusal order.

This addresses audit items P1-P3 and shares the country read operations between price
and detection callers. P4's reuse of hunting craft facts and candidate buffers remains
a separate optimization. The behavior is pinned by the existing movement, hunting and
country-script fixtures; reference methods include `MovingTarget::move/calculateSpeed`,
`GeoscapeState::time5Seconds/timeAdvance`, `SavedGame::ScriptRegister` and the `Country`
getters at commit `4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15`.

Windows review validation passed all 3,195 root tests without failures or skips,
including private corpus, fixture checksums, endurance and allocation gates. Full
formatting and code-map verification passed. All twelve new benchmark parameter cases
completed an in-process Dry smoke run; those cold-run timings are not performance
baselines.

With `IterationSetup`, BenchmarkDotNet runs one invocation per iteration. Use at least ten
warmup iterations; with three, the hunter-killer escort scenario is still tiering up and
reports up to three times its steady-state cost.

### Geoscape frame and one-day speed result (2026-10-12)

`GeoscapeFrameBenchmarks` measures frame construction for the branch 4d geoscape against the
[interactive frame target](performance-targets.md) (p95 <= 8 ms). `RenderBusyGlobe` renders a
synthetic globe with every layer populated from a still view, where land polygons stay projected
between frames; `RenderRotatingGlobe` takes one 10 ms rotation step before each frame, so every
polygon is projected again. `RedrawGeoscapeWithPopup` was one 100 ms client tick of the public
`strategic-world` campaign with 32 detected UFOs and the interception list open: the popup stops
time, so each tick is a blink redraw of the globe, sidebar and popup without time advance.
Measured in the Linux VM (Ryzen 9 7940HS, 2 logical cores, .NET SDK 10.0.401, runtime 10.0.12)
with the in-process toolchain, 8 warmup and 20 measured iterations:

| Workload | Zoom | Mean | P95 | Allocated |
|---|---:|---:|---:|---:|
| Busy globe, still | 0 | 2.40 ms | 2.42 ms | 0 B |
| Busy globe, still | 5 | 3.99 ms | 4.03 ms | 55 B |
| Busy globe, rotating | 0 | 2.62 ms | 2.63 ms | 27 B |
| Busy globe, rotating | 5 | 4.05 ms | 4.33 ms | 55 B |
| Client redraw with popup | 0 | 1.72 ms | 1.74 ms | 662 B |
| Client redraw with popup | 5 | 3.54 ms | 3.57 ms | 675 B |

*(2026-12-26)* A geoscape under a popup does not think since then, so `RedrawGeoscapeWithPopup` measured nothing (45 ns).
`RedrawGeoscape` replaces it: the same campaign without the popup, its time standing still because the host's loop does not
run. On Windows (Ryzen 9 7940HS, runtime 10.0.16), same iterations:

| Workload | Zoom | Mean | Allocated |
|---|---:|---:|---:|
| Busy globe, still | 0 / 5 | 1.77 / 2.98 ms | 0 / 25 B |
| Busy globe, rotating | 0 / 5 | 1.89 / 2.92 ms | 26 / 26 B |
| Client redraw | 0 / 5 | 1.29 / 2.68 ms | 1,812 / 1,826 B |

The globe renderer does not allocate per frame (the few bytes are below one object per operation
and amortized). The client's remaining allocation is the clock, date, funds and wrapped popup text
formatted each frame.

The monthly scheduling check runs once before the month's transaction and again inside it. On Rosigma's `Middle.sav` and
`Early.sav` one run takes about 15 ms (2026-12-26), so keeping its result would save 15 ms a game month: not done.

Time advance is measured separately. The same run of `CampaignTimeAdvanceBenchmarks` at commit
`0b84f667` matched the 2026-10-06 results within noise (one-day speed: 32 UFOs 18.0 us/tick,
128 UFOs 59.1 us/tick). One-day speed owes 17,280 ticks per 80 ms step; spread over frames within
the 12 ms budget ([ADR 0032](decisions/0032-geoscape-ui-intentional-differences.md)), a world with
32 flying UFOs needs about 0.31 s of tick work per game day and 128 UFOs about 1.0 s, instead of
the reference's one day per 80 ms frame.

Per-phase cost of time advance: `--time-profile [scenario...] [--speed OneDay|FiveSeconds]
[--seconds N] [--top N]` runs the `CampaignTimeAdvanceBenchmarks` scenarios outside
BenchmarkDotNet. It prints the cost per tick and per in-game day from an unprofiled run (exit
code 3 when a one-day scenario exceeds the soft target in
[performance targets](performance-targets.md)) and, from a profiled run, the time of every
registered preflight check (`preflight:`), time handler (`apply:`) and world-simulation preflight
step (`world simulation/`) through the opt-in `CampaignState.TimeProfile`, which never changes
gameplay. With 32 flying UFOs at one-day speed (VM, 2026-10-12): the world-simulation preflight
9.2 us/tick, of which the UFO movement forecast 4.0 and the site-conversion check 2.5, against
5.0 us for the UFO movement itself. Each clock read adds about 20 ns per phase.

```powershell
dotnet run --project benchmarks/Oxce.Benchmarks -c Release -- --time-profile Flight32 Flight128 --seconds 5
```

The Windows SDL smoke (`--campaign-sdl-smoke`, owned installation, Direct3D 11) reported an average
presentation of 7.2 ms over 151 frames. That figure includes `SDL_RenderPresent`, which can wait for
the compositor, so it is not comparable with the 4 ms presentation target. The smoke now also prints
the average and maximum conversion and upload time without the present call (the host keeps no
per-frame samples, so no p95) and the client tick p50/p95/maximum. Since 2026-12-24 the host presents a frame only when
it changed or the window may have lost it, so the smokes' counts and average times cover changed frames only and are not
comparable with the figures recorded before.

### Shared per-tick flight projection (branch 5 S1, 2026-10-12)

Before S1, Flight128 projected each UFO's flight (`ProjectFlightTarget(UfoForFlight(...))`) seven
times per tick and looked up the distance memo seven times (one miss), checked site arrival three
times and the flight-pass end twice; no UFO arrived, and for ordinary UFOs the projection is the
identity. The cost was the repeated memo hashing and call overhead. S1 shares one projection and
its distance per saved UFO across the movement, site-conversion and half-hour steps
([ADR 0033](decisions/0033-shared-per-tick-flight-projection.md)).

Windows workstation, `--time-profile Flight128 Flight32 --seconds 6`, three alternating runs of
`main` (`1991902b`) and S1; the machine was noisy, so the pairs are the comparison:

| Scenario (one-day speed) | `main` | S1 | Change |
|---|---:|---:|---:|
| 128 flying UFOs | 61.4–65.6 us/tick | 45.1–47.1 us/tick | about -28% |
| 32 flying UFOs | 15.8–16.4 us/tick | 11.5–11.7 us/tick | about -28% |

In the profiled run the site-conversion step fell from about 10 to 3–4 us/tick and the half-hour
step from about 3.4 to 0.9; the movement step (first projection, distance and validation per UFO,
about 12–16 us) and the movement itself (about 18 us) remain. On the kickoff's quiet baseline of
50.2 us/tick this is about 36 us/tick, 0.63 s per in-game day.

### Windows x64 publish-size baseline

The distribution profiles were measured on 2026-09-04 with .NET SDK 10.0.302 on
Windows 10.0.26200 x64. `tools/measure-windows-publish-size.ps1` performed Release
RID-specific publishes with trimming, single-file publication, and Native AOT explicitly
disabled. These raw `dotnet publish` directories include the default portable PDB files.
The staged profile adds the checksum-pinned SDL 3.4.10 x64 library to a copy of the
self-contained output.

| `win-x64` profile | Files | Uncompressed | Optimal ZIP |
|---|---:|---:|---:|
| Framework-dependent | 32 | 5,776,074 bytes (5.51 MiB) | 1,976,790 bytes (1.89 MiB) |
| Self-contained | 219 | 85,965,530 bytes (81.98 MiB) | 38,765,994 bytes (36.97 MiB) |
| Staged self-contained with SDL3 | 220 | 88,770,266 bytes (84.66 MiB) | 39,969,597 bytes (38.12 MiB) |

SDL3 contributes 2,804,736 bytes before compression. Compare future packaging work with
the same profile and symbol policy; framework-dependent and self-contained totals are not
interchangeable. Cross-platform distribution measurements are deferred until those hosts are
available for release packaging.

## Dependency review

BenchmarkDotNet 0.15.8 is pinned centrally. It is the current stable release at the time
of adoption, is MIT-licensed, actively maintained, and is used only by the executable
benchmark project. It adds no production runtime, mod-compatibility, deployment, or
Native AOT dependency. Version upgrades should be deliberate because harness changes
can affect comparisons across historical results.

### Interception steps in a populated world (branch 5 S10, 2026-10-13)

`InterceptionStepBenchmarks` times `AdvanceInterceptions`, one dogfight timer step of a single open
interception closing in at standoff, with 8 or 128 other flying UFOs in the world. Windows
workstation, BenchmarkDotNet short job:

| Other UFOs | Mean per step | Allocated per step |
|---:|---:|---:|
| 8 | 3.83 us | 2.68 KB |
| 128 | 3.75 us | 2.68 KB |

The step does not scale with world population, and against the reference's 30 ms dogfight timer it
is negligible. Game time does not run while a window is open, so the time-advance profile above is
unchanged by interceptions.

```powershell
dotnet run -c Release --project benchmarks/Oxce.Benchmarks -- --filter "*InterceptionStep*" --job short
```

### Staged ticks on a shadow copy (branch 6 S2, 2026-10-17)

*History:* since Phase 8 branch 6 S2 no tick of the game is staged, and `StagedTickBenchmarks` measures the same midnight tick
promoted (its validators and adoption included) and run directly, so this table cannot be repeated. The present cost is [measured on the
real saves](#the-days-with-a-runtime-that-compiles-nothing-more-phase-8-branch-6-s18-2027-01-01).

`StagedTickBenchmarks` timed one midnight tick of a world with 8 or 128 flying UFOs, run directly and staged
after its day level on a shadow copy ([ADR 0035](decisions/0035-staged-ticks-on-a-shadow-copy.md)). Windows
workstation, BenchmarkDotNet short job, one invocation per iteration so that every measurement is a fresh
midnight tick (which makes each one a cold, single tick):

| Flying UFOs | Direct | Staged | Direct allocation | Staged allocation |
|---:|---:|---:|---:|---:|
| 8 | 470 us | 1,666 us | 9 KB | 101 KB |
| 128 | 1,693 us | 3,432 us | 77 KB | 238 KB |

A stage point adds about 1.2 ms with 8 UFOs and 1.7 ms with 128 (about 92 KB and 161 KB): one capture, one
restore and the shadow's preflights and day handlers. Month ticks pay it once a month and event-payload ticks once per due event, so the
one-day-speed target is unaffected. Ordinary ticks have no stage point and are unchanged.

## Campaign-cycle months (branch 6 S8, 2026-10-18)

Measured by `ImportedCampaignsPlayThreeMonthsAcrossReloadsAtEveryReport` (Debug build, one-day speed; recorded in
`artifacts/private-campaign-cycle-measurements.json`). The scenario advances to the last tick before each month
boundary and runs the month tick as its own command, so the month tick (staged, with its rollover and report) is
timed alone; other commands are timed per tick. Each value is the lower middle of the save's samples (two or three
month ticks and one or two reloads per save).

| Save | Ordinary tick (µs) | Month tick (ms) | Save and reload (ms) |
|---|---|---|---|
| UFO `Middle.sav` | 3.0 | 6.6 | 7.2 |
| TFTD `IronMode.sav` | 3.3 | 7.8 | 4.1 |
| Rosigma `Begining.sav` | 5.0 | 150.9 | 10.0 |
| Rosigma `Early.sav` | 25.7 | 62.8 | 12.9 |

Saving and reloading a campaign takes about 4 to 13 ms; the first reload of the run (UFO `Begining.sav`, 69 ms)
includes JIT warm-up.

## Battle movement queries and field of view (branch 4 S11, 2026-11-08)

Measured by the acceptance tests (`PrivateBattleGenerationTests` after each played battle's reload, `PrivateBattleSaveTests` on each loaded active-battle save; Debug build, recorded in
`artifacts/private-battle-acceptance-timings.json`). Each value is the median of nine runs after one warm-up, for the local player's first unit with reachable tiles: `QueryPath` to its farthest
reachable tile that has a visible path (the table gives the path's length in steps; a unit with no such tile is not measured), `QueryReachable` (the discovered tiles it can reach), a whole `RecalculateFov`
(every unit sees again, as on a load) and `QueryLevel` of the unit's level. `QueryPath` and `QueryReachable` allocate a `BattlePathfinder` per call and the model asks again only when the revision, the
camera's level or the preview changes. Paths are short where discovery is small (the units inside the Triton or at a Rosigma load, whose saved discovery is what the viewer knows).

| Battle or save | Map | Units | Path steps | QueryPath (us) | QueryReachable (us) | RecalculateFov (ms) | QueryLevel (us) |
|---|---|---:|---:|---:|---:|---:|---:|
| UFO farm landing | 40x40x4 | 12 | 14 | 4,383 | 6,592 | 35.7 | 266 |
| TFTD island terror | 50x50x4 | 41 | 1 | 28 | 155 | 131.2 | 578 |
| TFTD sunken escort | 50x50x4 | 15 | 1 | 14 | 174 | 37.4 | 518 |
| TFTD port terror | 50x50x4 | 38 | 13 | 2,637 | 4,903 | 95.3 | 512 |
| UFO base defense | 60x60x2 | 18 | 12 | 1,637 | 1,683 | 20.6 | 1,435 |
| TFTD base defense | 60x60x4 | 33 | 13 | 2,464 | 3,334 | 62.4 | 982 |
| Rosigma `_autobattle_.asav` (largest map) | 60x60x8 | 47 | 1 | 51 | 7,362 | 1,121.0 | 647 |
| Rosigma `battlescape 1.sav` | 60x60x8 | 47 | 1 | 64 | 7,237 | 1,062.8 | 801 |
| Rosigma `battlescape 2.sav` | 60x60x8 | 49 | 2 | 79 | 6,488 | 720.9 | 1,054 |
| TFTD `battlescape 1.sav` | 50x50x4 | 45 | 12 | 2,239 | 4,027 | 175.9 | 805 |
| TFTD `battlescape 2.sav` | 50x50x4 | 45 | 3 | 55 | 551 | 255.2 | 609 |
| UFO `_autobattle_.asav` | 40x40x4 | 15 | 14 | 177 | 12,385 | 11.9 | 920 |
| UFO `battlescape 2.sav` | 40x40x4 | 15 | 4 | 113 | 780 | 40.5 | 524 |
| UFO `battlescape.sav` | 40x40x4 | 15 | 11 | 3,303 | 4,809 | 22.8 | 359 |

On the largest acceptance map (Rosigma, 28,800 tiles) one unit's reachable query takes about 7 ms and a level's query under 1.1 ms, so a selection change fits a frame; its path query is measured over one or two
steps only, so it says little there. Paths of 11 to 14 steps on the 40x40 to 60x60 maps cost 1.3 to 4.4 ms (a pathfinder allocation and the search). The whole field of view takes 11 to 255 ms on the 4-level maps
and about 0.7 to 1.1 s on the 8-level Rosigma maps in a Debug build; **the Rosigma figure is `RecalculateFov` called directly: the port does not run it on loading those battles (their visibility script is refused,
branch 8), so it is a cost branch 8 will add, not one measured at a load.** For the other battles it runs once per load (`recalculateFOV`); a walk's own field of view is the sector around the unit. **But each `WalkUnit` and `MoveUnitUpDown` on a battle with terrain files also restores a trial copy of the battle first (`CampaignBattles.TrialRefusal`), and that restore rebuilds the map and runs a full lighting calculation and `RecalculateFov` again, so a walk command costs about one of these figures (11 to 255 ms on the 4-level maps in Debug) on top of the walk itself. The walk command's total was not measured.** A Release build was not measured. (S11 deleted that per-command copy; see the next section for the cost it had and what stays.)

## Battle attack and explosion commands (branch 5 S11, 2026-11-15)

Measured by the acceptance tests (`BattleAcceptanceCombat`, called from `PrivateBattleGenerationTests` after the first turn of each played battle and from `PrivateBattleSaveTests` on each loaded
active-battle save; recorded in `artifacts/private-battle-acceptance-attack-timings.json`, what the soldiers did in `private-battle-acceptance-attacks.json`). A soldier's shot (aimed, else snap, else auto) is sent as `Attack` (the median of
four more shots after the first, which goes through the client and is not timed, with the unit's time units made up between them, so the later ones turn less), a primed grenade's throw is sent as `Attack` too (up to five grenades, one sample each), and
the explosion is the `ExplosionBState` a primed grenade gets when it goes off, pushed at its tile with its casualties and falls (`PushExplosion`, `RunStates`, `ResolveFalls`; branch 6's end of turn will push the same
state, so the acceptance does it where the throw left the grenade). A battle whose soldiers hold nothing (the staged TFTD landings and base defenses) measures none, and the Rosigma saves refuse the soldiers'
commands (their visibility script is branch 8's). The last column is the cost of one restore of the battle, the copy `CampaignBattles.TrialRefusal` still makes at the briefing (median of five). Microseconds, Debug build; Release in
the second table.

| Battle or save | Map | Units | Shot (us) | Throw (us) | Explosion (us) | Battle copy (us) |
|---|---|---:|---:|---:|---:|---:|
| UFO farm landing | 40x40x4 | 12 | 2,719 | 6,996 | 61,694 | 105,294 |
| TFTD port terror | 50x50x4 | 38 | 10,955 | 41,957 | none thrown | 247,147 |
| TFTD island terror (no weapons) | 50x50x4 | 41 | - | - | - | 274,661 |
| TFTD sunken escort (no weapons) | 50x50x4 | 15 | - | - | - | 150,659 |
| UFO base defense (no weapons) | 60x60x2 | 18 | - | - | - | 150,563 |
| TFTD base defense (no weapons) | 60x60x4 | 33 | - | - | - | 355,635 |
| Rosigma `_autobattle_.asav` (largest map) | 60x60x8 | 47 | refused | refused | refused | 452,645 |
| Rosigma `battlescape 1.sav` | 60x60x8 | 47 | refused | refused | refused | 437,987 |
| Rosigma `battlescape 2.sav` | 60x60x8 | 49 | refused | refused | refused | 406,137 |
| TFTD `battlescape 1.sav` | 50x50x4 | 45 | 16,708 | 25,985 | none thrown | 296,933 |
| TFTD `battlescape 2.sav` | 50x50x4 | 45 | 1,312 | 25,282 | none thrown | 276,820 |
| UFO `_autobattle_.asav` | 40x40x4 | 15 | 213 | 11,416 | 37,280 | 96,342 |
| UFO `battlescape 2.sav` | 40x40x4 | 15 | 245 | 9,265 | 38,595 | 108,119 |
| UFO `battlescape.sav` | 40x40x4 | 15 | 213 | 6,548 | 26,669 | 94,807 |

*(Superseded since branch 8 S11 (2026-12-06): the Rosigma battles are no longer refused and no longer unmeasured; see "Rosigma's largest map with its scripts on" below.)*

Release build (the same runs):

| Battle or save | Shot (us) | Throw (us) | Explosion (us) | Battle copy (us) |
|---|---:|---:|---:|---:|
| UFO farm landing | 601 | 1,536 | 14,501 | 16,435 |
| TFTD port terror | 1,670 | 6,626 | none thrown | 40,917 |
| TFTD island terror | - | - | - | 39,365 |
| TFTD base defense | - | - | - | 52,371 |
| Rosigma `_autobattle_.asav` (largest map) | refused | refused | refused | 49,139 |
| Rosigma `battlescape 2.sav` | refused | refused | refused | 45,822 |
| TFTD `battlescape 1.sav` | 1,869 | 4,668 | none thrown | 36,814 |
| UFO `_autobattle_.asav` | 187 | 9,411 | 40,696 | 48,027 |
| UFO `battlescape.sav` | 154 | 1,874 | 8,001 | 28,755 |

*(Superseded since branch 8 S11 (2026-12-06): the Rosigma battles are no longer refused and no longer unmeasured; see "Rosigma's largest map with its scripts on" below.)*

Without the copy an attack is cheap: a shot costs 0.2 to 17 ms in Debug and an explosion with its casualties and falls 27 to 62 ms. **Until S11 every walk, kneel, attack, throw, launch and priming first restored a
copy of the battle and ran the command on it** (`BattleRuntime.RunOnTrialCopy`): in the first run of this table the same shots cost 95 to 363 ms in Debug, so the copy was most of a command's cost. S11 deleted that
copy (see the status record: no state refuses after it has changed something). What stays is the copy at the briefing, which runs once per battle: `CampaignBattles.TrialSpawnRefusal` (only for a battle with primed items
that spawn; it refuses with `battle.no-live-aliens` or a spawned unit's script code). `TrialFirstTurnRefusal` is deleted too. A restore of the battle costs 95 to 453 ms in Debug (16 to 52 ms in Release, 49 ms on the largest map, Rosigma). The Rosigma copy is a restore with no field of view (the
port does not run it on loading those battles, branch 8), so it is a floor for what branch 8 adds. **The attack and explosion costs on the largest map (Rosigma, 60x60x8) are not measured**: its soldiers' commands are refused (the visibility script, branch 8), so the acceptance cannot run an attack there; branch 8 measures them when it lifts that refusal. Each figure is one run, with one sample per grenade, so the Release explosion of the first UFO save being slower than *(Superseded since branch 8 S11 (2026-12-06): the Rosigma battles are no longer refused and no longer unmeasured; see "Rosigma's largest map with its scripts on" below.)*
its Debug run is the noise of different landing tiles; the tables are for the order of magnitude.

## Battle sight with a visibility script (branch 6 S8, 2026-11-21)

Since branch 6 S8 the armor's `visibilityUnit` script (and the mods' global events of that name) runs in `TileEngine::visible` and `isTileInLOS`, so the Rosigma battles of the two tables above no longer skip their field of view on a load: a load runs `recalculateFOV` with the script, and their whole-field-of-view figures are the cost with the script on, to be refreshed by the private acceptance run (`artifacts/private-battle-acceptance-timings.json`); the sentences above that call the visibility script refused are of their date. The synthetic probe (a one-off stopwatch, not kept in the tree) on the 30x30 flat arena of `BattleSightTests` (Debug build, median of 15 runs, two units and one cross-faction look): `RecalculateFov` takes 3.0 ms with no script, with an identity script and with a script that hides a unit past a distance alike, and one script call (the parser's twelve inputs, one armor, no events) takes about 2 us; a script run allocates nothing (`BattleVisibilityScriptTests.ARunOfAScriptAndOfItsEventsAllocatesNothing`). A script that loops over `getInventoryItem` or `getSpecialItem` rebuilds and sorts the unit's list on every call (not measured: no visibility script of the private corpus does).

## Battle AI turns (branch 6 S28, 2026-11-29)

Measured by the acceptance tests (`BattleAcceptanceTurns`, called from `PrivateBattleGenerationTests` after the walk, fight and reload of each played battle and from `PrivateBattleSaveTests` on each loaded active-battle save; recorded in `artifacts/private-battle-acceptance-turn-timings.json`, what the turns did in `private-battle-acceptance-turns.json`). The cost is the whole `EndTurn` command of the player: the end of X-COM's turn, the hostile side's AI turn (every alien thinks through the brutal AI, as the option's default has it), the neutral side, the new turn's conditions, reinforcements and panics, and the commit; one sample per turn, up to ten turns for a generated battle (it stops when the outcome is pending) and four for a save; the reloaded battle's own turns are not timed. Microseconds in the artifact, milliseconds here (the figures are milliseconds; 3,044 is three seconds). A battle with a few AI units shows the first turn, the median and the slowest of the turns played.

| Battle or save | Map | Units | AI units | Turns | Debug first / median / slowest (ms) | Release first / median / slowest (ms) |
|---|---|---:|---:|---:|---|---|
| UFO farm landing | 40x40x4 | 12 | 4 | 4 | 2,249 / 2,760 / 3,273 | 1,253 / 1,253 / 1,344 |
| TFTD island terror | 50x50x4 | 41 | 21 | 10 | 59,041 / 36,524 / 59,041 | 6,654 / 3,443 / 6,654 |
| TFTD sunken escort | 50x50x4 | 15 | 7 | 10 | 10,663 / 10,316 / 10,842 | 1,052 / 992 / 1,118 |
| TFTD port terror | 50x50x4 | 38 | 20 | 10 | 49,464 / 32,618 / 49,464 | 5,180 / 3,060 / 5,297 |
| UFO base defense | 60x60x2 | 18 | 16 | 5 | 77,491 / 51,476 / 77,491 | 4,811 / 4,036 / 4,811 |
| TFTD base defense | 60x60x4 | 33 | 25 | 10 | 127,792 / 10,797 / 127,792 | 11,304 / 1,274 / 11,304 |
| Rosigma `_autobattle_.asav`, `battlescape 1.sav`, `battlescape 2.sav` (largest map) | 60x60x8 | 47-49 | 18-23 | 0 | refused | refused |
| TFTD `battlescape 1.sav` | 50x50x4 | 45 | 20 | 1 (no AI turn: no X-COM unit lived at the turn's end) | 1,081 | 109 |
| TFTD `battlescape 2.sav` | 50x50x4 | 45 | 19 | 4 | 93,606 / 56,255 / 93,606 | 8,068 / 4,464 / 8,068 |
| UFO `_autobattle_.asav` | 40x40x4 | 15 | 4 | 1 (the AI's turn left no X-COM unit alive) | 17,686 | 900 |
| UFO `battlescape 2.sav` | 40x40x4 | 15 | 6 | 4 | 26,818 / 26,818 / 44,692 | 930 / 930 / 1,017 |
| UFO `battlescape.sav` | 40x40x4 | 15 | 7 | 4 | 22,904 / 18,567 / 22,904 | 677 / 726 / 816 |

*(Superseded since branch 8 S11 (2026-12-06): the Rosigma battles are no longer refused and no longer unmeasured; see "Rosigma's largest map with its scripts on" below.)*

An AI turn costs 0.7 to 11 seconds in Release (the slowest turns of the maps with 19 or more aliens are 5 to 11 seconds) and 2 to 128 seconds in Debug (a Debug figure moves by a half between runs when the run shares the machine with another); with four to seven aliens on a 40x40 map it is 0.7 to 1.3 seconds in Release. The 0.1 second of TFTD `battlescape 1.sav` is not an AI turn: its nine X-COM units are dead when the turn ends, so the end check finishes the battle before the aliens think. **This is a cost a player waits for on every end turn.** **Where it goes (the branch audit's profile, 2026-11-30):** a stopwatch inside the functions of the slowest Release turn of the private active-battle saves (8.7 s in the profiling run, 8.1 s in the table's; 130 brutal thinks, each scoring every tile its alien can reach) split the time as follows (inclusive, so the parts nest): the whole-map search `FindReachableNodes` 28% (2,073 searches of about 1.2 ms), `TileEngine::visibleTilesFrom` for the peeks 26% (29,917 calls of about 76 microseconds, one cone of lines each), the cross-vision count of each node's path (the enemy's visible-tile list walked for each tile of the path of each node, as the reference does) 8%, `hasTileSight` 6% (1.7 million calls) and the `getReachableBy` maps 18% with their searches. So the allocation residual is not the cost; the cost is the algorithm, which is the reference's (the original thinks one unit a timer tick and keeps drawing). Two changes that keep the behaviour were made: the whole-map search keeps its open set and visited list and sorts its nodes by a numeric key instead of LINQ (`OrderBy().ThenBy().Select().ToArray()`), and the cross-vision count reads a count of each enemy's visible tiles built once a think instead of walking the list; together they took the 36 AI turns of that run from 47.6 s to 44.8 s (6%). Cutting the turn to a frame needs a different approach (a cache of `visibleTilesFrom` per position and direction, a smaller search, or running the think off the frame loop) and no branch or ADR owns it (see [performance-targets.md](performance-targets.md#battle-ai-turns)). The first turn is the slowest where the aliens have not met X-COM and every alien's reach is whole (the base defense's 148 s Debug first turn, 25 aliens, falls to a median of 14 s), and the later turns cost less as the aliens' knowledge narrows the search and as units die. The Rosigma saves play their end turns now that the creation scripts are bound (S9) and stop at `battle.return-from-mission-script-unsupported` (S10's); their AI turn on the largest map is not measured, and S11 owns the measurement. The three generated Rosigma battles stay refused at the briefing with the same refusal. The table is one run of the whole acceptance for each build, so its order of magnitude is what it says (a run that shares the machine with another test run moves a time by a third; both columns are of the one run whose artifact, `private-battle-acceptance-turn-timings.json`, holds each battle's Debug and Release rows, taken after the audit's fixes, with the reloads at every turn whose forgotten caches make a turn after a reload a little dearer; the cross-vision count then kept a sparse count per enemy where it first built a map-sized one, which the table does not measure); the 25 aliens of the base defense are why its Debug first turn is the slowest. *(Superseded since branch 8 S11 (2026-12-06): the Rosigma battles are no longer refused and no longer unmeasured; see "Rosigma's largest map with its scripts on" below.)*

### The brutal AI's turns with kept directions and views (2026-12-24)

Pull request 89 keeps the blocked directions and the peeks' views until the terrain changes and walks its lines without allocating ([what is kept and the rule for code that writes the map](battle-map-status.md#s2--the-map-and-sight-component-2026-12-22)). Its audit measured the whole `EndTurn` on the private saves on the branch at 2d9d96c4, without and with it: Release, server GC, one run at a time, alternating. Seconds of all the turns of a save and megabytes allocated:

| Save | Turns | Before (s) | With it (s) | Ratio | MB before / with |
|---|---:|---:|---:|---:|---|
| TFTD `battlescape 1.sav` | 4 | 33.6 | 23.3 | 0.69 | 16,385 / 4,936 |
| `tftd-port-terror` | 4 | 16.0 | 11.1 | 0.69 | 5,747 / 2,493 |
| `tftd-tleth` | 4 | 15.8 | 12.7 | 0.80 | 4,980 / 3,131 |
| `ufo-alien-base` | 4 | 9.4 | 6.7 | 0.71 | 3,831 / 2,362 |
| `ufo-base-defense` | 4 | 17.0 | 10.1 | 0.59 | 7,628 / 2,487 |
| All five | 20 | 91.9 | 63.9 | 0.69 | 38,571 / 15,409 |
| Rosigma `battlescape 1.sav` (60x60x8) | 3 | 256.1 | 203.0 | 0.79 | 42,769 / 34,806 |

A second round of the five saves, disturbed by other work, gave 0.75, so the ratio is 0.7 to 0.75; Rosigma was measured once. The allocations do not depend on the load. A turn on Rosigma's largest map still takes 48 to 88 seconds. The tables of "Battle AI turns" above and of Rosigma's map below are from before this and from other runs: compare the ratio, not the seconds.

### The brutal AI's turns with kept inventories and stat bonuses (2026-12-26)

A profile of Rosigma's `battlescape 1.sav` showed two causes for most of the AI's turn. 55% went to looking through all items of the battle for what one unit carries (`InventoryOf`, asked for every tile the AI scores and by the mod's scripts). 62% of what then remained went to the stat bonus scripts: 6.27 million runs in one turn, of which 99.94% asked what had been answered since the battle last changed. Both answers are now kept: what the units carry until an item changes its place (`BattleChangeCounter.ItemPlaces`), and the stat bonuses while the AI thinks about one unit and nothing is written (`BattleState.ThinkStatBonuses`, which says why no longer).

Release, workstation GC, each run a process of its own, alternating, two `EndTurn` commands per run, medians of three:

| Save | Before (s) | With it (s) | Ratio | MB before / with |
|---|---:|---:|---:|---|
| UFO `battlescape.sav` | 3.25 | 3.26 | 1.00 | 323 / 251 |
| TFTD `battlescape 1.sav` | 15.66 | 13.36 | 0.85 | 3,136 / 1,763 |
| Rosigma `battlescape 1.sav` (60x60x8) | 92.5 | 37.4 | 0.40 | 23,467 / 8,291 |

The first turn on Rosigma takes 24.7 seconds instead of 60.4. All events, the units, the fire and smoke and the random state after the turns were the same in every run, and the whole test suite with the private saves was run once with every kept answer compared with a fresh one. What is left has no single cause: lines of sight (`VoxelCheck` 18%, `TilesInView` 7%) and path costs (`GetTuCost` 14%).

`TieredPGO=0`, which makes a warm start 0.6 s shorter, makes these turns slower (Rosigma 52.9 s, TFTD 16.2 s), so it stays on.

## Battle end: FinishBattle and the next stage (branch 7 S11, 2026-12-05)

Measured by the acceptance tests (`BattleAcceptanceFinish`, called at the end of `PrivateBattleGenerationTests` and `PrivateBattleSaveTests` and from `PrivateBattleOutcomeAcceptanceTests`; recorded in `artifacts/private-battle-acceptance-finish-timings.json` and `-stage-timings.json`, which hold these figures). `FinishBattle` (the whole debriefing: statistics, diaries, recovery, the campaign's changes, the battle deleted) after an abort or an outcome, in milliseconds as the command ran:

| Battle or save | Map | Units | Debug (ms) | Release (ms) |
|---|---|---:|---:|---:|
| UFO farm landing (aborted) | 40x40x4 | 12 | 4.6 | 59.3 |
| UFO farm landing (won) | 40x40x4 | 12 | not run | 8.3 |
| TFTD island terror | 50x50x4 | 41 | not run | 11.6 |
| TFTD sunken escort | 50x50x4 | 15 | not run | 0.7 |
| UFO base defense | 60x60x2 | 18 | not run | 6.5 |
| TFTD base defense | 60x60x4 | 33 | not run | 0.7 |
| TFTD port terror | 50x50x4 | 38 | not run | 1.5 |
| UFO `_autobattle_.asav` | 40x40x4 | 15 | 59.6 | 1.7 |
| UFO `battlescape.sav` | 40x40x4 | 15 | 12.9 | 2.2 |
| UFO `battlescape 2.sav` | 40x40x4 | 15 | 0.6 | 0.4 |
| TFTD `battlescape 1.sav` | 50x50x4 | 45 | 2.8 | 1.2 |
| TFTD `battlescape 2.sav` | 50x50x4 | 45 | 2.6 | 0.6 |

The first command of a process pays the jitting (the farm landing's Release figure is the first call of its run); a debriefing costs under a tenth of a second, far below a frame budget it never has to meet (it runs once per mission). The Rosigma saves and battles are not finishable (branch 8's scripts). *(Superseded since branch 8 S11 (2026-12-06): the Rosigma battles are no longer refused and no longer unmeasured; see "Rosigma's largest map with its scripts on" below.)*

The next stage is made twice, a trial and then for real (S8b), and both are timed the same way, the trial with the copy of the battle it is made on. Cydonia's final assault generated from the corpus' files on a 50x50x4 map: the trial costs 88 ms in Debug (41 ms in Release); the whole `FinishBattle` into the stage (trial, the stage made again, adoption) 396 ms in Debug (57 ms in Release). On the public test rules (20x20x2) the figures are 44 and 100 ms in Debug (26 and 41 ms in Release). A stage change happens once per multi-stage mission, so the trial's copy and stream were not handed to `Adopt`.

## Rosigma's largest map with its scripts on (branch 8 S11, 2026-12-06)

Release build, one machine, from the acceptance run of `PrivateBattleSaveTests` (recorded in `artifacts/private-battle-acceptance-timings.json`, `-attack-timings.json`, `-turn-timings.json`, `-finish-timings.json` and `private-battle-script-family-timings.json`). The three Rosigma active-battle saves are 60x60x8 (28,800 tiles) with 47 to 49 units; every script family is on (visibility, combat, heal and skill, new turn, creation, soldier bonuses, return from mission).

| Cost | `_autobattle_.asav` | `battlescape 1.sav` | `battlescape 2.sav` |
|---|---:|---:|---:|
| Whole field of view at the load, visibility script on (ms) | 104.9 | 104.4 | 69.7 |
| One unit's reachable query (ms) | 0.66 | 0.60 | 0.42 |
| A level's tile query (ms) | 0.23 | 0.23 | 0.25 |
| A grenade throw, command (ms, 2 / 2 / 5 samples) | 22.0 | 21.5 | 36.0 |
| A snap or aimed shot, command (ms, 4 samples) | no shooter | no shooter | 4.9 |
| An explosion's own command | no sample | no sample | no sample |
| An AI turn, the whole `EndTurn` (s, first / median / slowest of 4) | 85.6 / 67.2 / 85.6 | 84.2 / 66.8 / 84.2 | 49.1 / 71.2 / 84.0 |
| `FinishBattle` after the abort, with the return-from-mission scripts (ms) | 13.8 | 4.0 | 6.5 |

Where a shot or a blast has no sample the soldiers of that save hold no weapon the acceptance can fire or no grenade that explodes inside its ten turns; the grenade's throw is the explosion's launch (its detonation is the same code `BattleExplosionTests` times on the smaller maps). **An AI turn on this map costs 30 to 86 seconds in Release (23 aliens, the brutal AI of the option's default, each scoring every tile it can reach on 28,800 tiles); this is the cost the player waits for on every end turn and it is the branch's largest figure.** It is of the same cause as the smaller maps' AI turns (the whole-map search of `AIModule`, see "Battle AI turns") times the map, with the scripts' share small (below).

Each script family on the same battle (`battlescape 1.sav`, 47 units, 228 items), the median of seven rounds over every unit or item, microseconds per call (`EachRosigmaScriptFamilyRunsOnTheLargestMapAndItsCostIsRecorded`):

| Family | Calls per round | Per call (us) | One whole round (ms) |
|---|---:|---:|---:|
| `newTurnUnit` (every unit's armor) | 47 | 208.3 | 9.8 |
| `newTurnItem` (every item's rules) | 228 | 48.7 | 11.1 |
| `createUnit` (every unit's armor) | 47 | 90.9 | 4.3 |
| `createItem` (every item's rules) | 228 | 48.5 | 11.0 |
| `applySoldierBonuses` (soldiers only) | soldiers | 0.1 | below 0.1 |
| `healUnit` (one medikit use on each unit) | 47 | 27.6 | 1.3 |
| `skillUseUnit` (each skill's own script) | the skills | 35.4 | below 0.1 |
| Whole-map field of view with the visibility script (ms) | 1 | 162.7 ms | 162.7 |

A new turn runs `newTurnUnit` and `newTurnItem` once for each unit and item still in play, so a turn's scripts cost about 20 ms of the 30-86 second AI turn, a creation pass about 15 ms; the scripts are not where the time goes. The field of view with the visibility script on is 70 to 160 ms for the whole map at a load (it also runs after each move at a smaller radius).

## The private acceptance battles, one class each (2026-12-07)

Since S11 the private acceptance plays Rosigma's battles through, and the compatibility suite in Release with the server GC took 2,790 s, of which the last
35 minutes ran on about three of the sixteen threads: the battles were played one after another inside four classes (an xUnit class is a collection, whose
tests run in sequence), `PrivateBattleSaveTests`' one test playing the eight active-battle saves in a row (1,841 s) and `PrivateBattleGenerationTests`'
six tests the eleven generated battles (2,550 s). Each played battle is now a class of its own (`PrivateBattleSavePlayTests`' eight classes,
`PrivateBattleGenerationStagedTests`' eight, `PrivateBattleGenerationRosigmaEarlyTests` and `PrivateBattleOutcomeAcceptanceRosigmaTests`) with the same
assertions, scenarios, saves and turns, each loading its family's content afresh; a test in the original class checks that the classes cover every staged
battle and every corpus save. Run beside the other classes (in their own process, all started at once), the slow classes took 1,252-1,343 s and the rest of the suite 504-688 s, so the
suite's wall is its longest battle: Rosigma's `Early.sav` base defense (60x60x4, 31 AI units, 9 turns each played twice for the reload check, 920 s of AI turns alone).
**The timings these classes record (the turn, attack, finish and script-family artifacts above) are measured with the other battles running beside them on
the same machine**, which slows a turn by about 5% to 60% against a run of the class alone (Rosigma's `Middle.sav` landing 101 s to 160 s, the `_autobattle_.asav` save 208 s to 281 s, the `Early.sav` base defense 460 s to 577 s, the others 4% to 12%); their order of magnitude is what they say.

## Generated deployments at their first player turn (branch 8 S19e2, 2026-12-11)

The same quantities as the table of [battle movement queries and field of view](#battle-movement-queries-and-field-of-view-branch-4-s11-2026-11-08), measured by `PrivateBattleDeploymentSaveTests.EachDeploymentsFirstTurnCostIsMeasured` on the eight deployments the port generates from the corpus campaigns (the UFO farm
landing, the TFTD island and port terror sites, Rosigma's terror site and `customUfo` landing, the three base defenses), at the first player turn (briefing and inventory passed), run alone, Debug build,
recorded in `artifacts/private-battle-acceptance-timings.json` under `deployment/<name>`. Microseconds except the field of view (ms). The first eight rows are the run of 2026-12-11 21:08, the S19f rows of 2026-12-12 (a heavier machine load) (the test fails when the artifact was not written by its own run).

| Deployment | Map | Units | Path steps | QueryPath (us) | QueryReachable (us) | RecalculateFov (ms) | QueryLevel (us) |
|---|---|---|---|---|---|---|---|
| Rosigma base defense | 60x60x4 | 41 | 14 | 6,701 | 7,916 | 185.1 | 931 |
| Rosigma `customUfo` landing | 40x40x9 | 27 | 13 | 2,343 | 3,707 | 241.9 | 315 |
| Rosigma terror site | 60x60x8 | 44 | 12 | 2,988 | 4,366 | 301.4 | 552 |
| TFTD base defense | 60x60x4 | 33 | 13 | 143 | 3,058 | 51.3 | 950 |
| TFTD island terror site | 50x50x4 | 41 | 12 | 2,482 | 4,726 | 98.5 | 627 |
| TFTD port terror site | 50x50x4 | 38 | 13 | 3,624 | 5,513 | 83.1 | 603 |
| UFO base defense | 60x60x2 | 18 | 8 | 1,032 | 2,358 | 17.9 | 1,044 |
| UFO farm landing | 40x40x4 | 12 | 12 | 3,070 | 4,964 | 41.4 | 479 |
| TFTD alien base assault (S19f) | 60x60x4 | 44 | 12 | 2,397 | 5,233 | 131.1 | 559 |
| TFTD sunk UFO landing (S19f) | 50x50x4 | 15 | 12 | 2,092 | 4,147 | 25.3 | 403 |
| T'leth (S19f) | 60x60x2 | 28 | 6 | 66 | 3,232 | 39.0 | 1,086 |
| UFO alien base assault (S19f) | 50x50x2 | 25 | 7 | 1,007 | 3,067 | 44.0 | 387 |
| Cydonia (S19f) | 50x50x4 | 24 | 12 | 3,203 | 5,182 | 66.0 | 377 |

None is above the corpus battles' figures by more than their map's size explains: the largest map (Rosigma's 60x60x8 terror site, 28,800 tiles) takes 0.30 s for a whole field of view, the Rosigma saves' own
direct call 0.7 to 1.1 s above (those ran on a busier machine). The save and reload of these battles before the briefing and over their turns is the acceptance's (`PrivateBattleGenerationTests` plays the corpus campaigns' landings, terror sites and staged base attacks with a reload after each turn); the oracle tests load each deployment's first-turn save in the reference.

## Audit measurements before Phase 8 (2026-12-13)

Step 3 of the [2026-12-13 project audit](project-audit-2026-12-13.md#part-f--recommended-order). Windows
workstation, Release build, .NET 10.0.12, server GC, nothing else running.

### Game days at the one-day speed (ST2)

`PrivateStrategicOneDayTests` plays three game days (17,280 ticks each) of every staged campaign save at the one-day
speed, a headless player answering every window, without staging verification; raw values in
`artifacts/private-one-day-measurements.json`. "Steady" is the mean of days 2 and 3 (day 1 pays the JIT and, on some
saves, the month tick's staged copies).

| Save | Steady day (ms) | Steady allocation (MB) | Promoted ticks a day |
|---|---:|---:|---:|
| UFO `Begining.sav` | 90.7 | 0.5 | 0 |
| UFO `IronMode.sav` | 83.2 | 0.0 | 0 |
| UFO `Middle.sav` | 131.2 | 1.9 | 0 |
| UFO `_autogeo_.asav` | 36.1 | 1.9 | 0 |
| TFTD `Begining.sav` | 21.2 | 0.1 | 0 |
| TFTD `IronMode.sav` | 9.6 | 0.0 | 0 |
| TFTD `Middle.sav` | 9.3 | 0.1 | 0 |
| Rosigma `Begining.sav` | 38.3 | 11.3 | 48 |
| Rosigma `Early.sav` | 53.0 | 15.3 | 48 |
| Rosigma `Middle.sav` | 56.8 | 14.3 | 48 |
| Rosigma `_autogeo_.asav` | 40.4 | 14.3 | 48 |

Rosigma's global `detectUfoFromCraft` script marks every half-hour tick, so all 48 run on a shadow and are adopted.
A whole Rosigma day costs 36–64 ms with them, under the reference's 80 ms one-day frame and far under the 0.31–1.0 s
a day the [geoscape budget](#geoscape-frame-and-one-day-speed-result-2026-10-12) allows; the allocation is 11–16 MB a
day, about a third of what the audit inferred from the copy size. Promotion is not a one-day-speed problem today. These are
isolated runs; inside a full `tools/verify-local.py` run, beside the other private classes, the same days take 3 to
10 times as long (177–607 ms a steady day), so compare only isolated runs.

### Forecast work headroom (ST1)

The same test plays each save's first day again with every forecast work bound divided by 2, 5, 10, 20, 50 and so on
up to 10,000 (`ForecastLimits.WorkBoundDivisor`, test-only). Measured before S1: the largest divisor at which no preflight
met a bound is how far the production bounds stand above the save's peak charge:

| Save | Headroom (at least) | First bound reached at the next divisor |
|---|---:|---|
| UFO `IronMode.sav`, `Middle.sav`, `_autogeo_.asav`; TFTD `IronMode.sav` | 5,000 | research custom counters |
| UFO `Begining.sav`, TFTD `Begining.sav` | 2,000 | UFO waypoint land selection |
| TFTD `Middle.sav` | 1,000 | research diary forecasts |
| Rosigma `Begining.sav`, `Early.sav` | 500 | research custom counters |
| Rosigma `Middle.sav`, `_autogeo_.asav` | 5 | new UFO retargeting |

The two later Rosigma saves stand only 5–10 times below a bound: the production population forecast that new
hunter-killer UFOs charge (`CraftPopulationBound`, against `ForecastLimits.Work`, 1,000,000) peaks between 100,000
and 200,000 in their first day. The charge grows with bases, crafts, transfers and production assignments, so a
longer Rosigma campaign can reach the bound. Since Phase 8 branch 1 S1 ([ADR 0048](decisions/0048-forecast-budgets-and-promotion.md)
part 1, [S1 record](presentation-foundation-status.md#s1--forecast-budgets-as-marks-2026-12-13)) a budget reached is a
mark and the tick is promoted, and the test is a regression check: each divided day must end where and as the undivided
day ends.

### Startup and memory (ST9)

The staged 40k/Rosigma installation through the fixture tool, each run its own process (raw JSON in ignored
`artifacts/startup-stages-20261213/`): three `measure-content-install` fresh builds, then one cache miss and three
warm hits of `measure-cached-content-install` on a new cache directory. The content is the same size as in September:
512 files, 3,536 scripts, 24,623 resource descriptors, 12,542 runtime rules and scripts.

| Measure | 2026-09 | 2026-12-13 |
|---|---:|---:|
| Fresh build | 7.0 s, 1.81 GiB allocated | 9.6–9.9 s, 2.52 GiB |
| Retained `RuntimeContent` after a full collection | 30.2 MiB | 244.6 MiB |
| Peak working set of a fresh build | — | 766–781 MiB |
| Cache miss (build and write the 21.1 MB cache) | — | 13.8 s |
| Warm start (cache hit), median of three | 6.9 s, 0.95 GiB | 7.3 s, 1.79 GiB |
| of which cache read and deserialization | 5.8 s | 5.5 s |
| of which resource restoration | 57 ms | 340 ms |
| of which runtime rule linking | 145 ms | 680 ms |

Warm start stays above the 5 s target and is still mostly the cache read.

**Attribution and fix.** Measuring `measure-content-install` at each `main` merge and bisecting put the retained
growth in one commit, `45af5a80` (2026-10-11, the geoscape assets of Phase 6 branch 4d): subdivided extra sprites
resolve one descriptor per cell, as `ExtraSprites::loadSurfaceSet` makes one frame per cell, and Rosigma's unit
sprite sheets (2,256 images, 1,454 sets, mostly 32x40 frames) became 415,819 cells: 437,610 descriptors instead of
24,623, each with its record, ID string, index entry and two dictionary entries (about 400 bytes a cell). The resource
counts above were the same only because the September column predates the change. The retained content went from
52.0 MiB just before it to 218.3 MiB after, and grew to 244.6 MiB with the battle phases' rules since.

`ResolvedResourceCatalog` now keeps a run of cells that differ only in handle, ID, runtime index and position as
one block, and index entries that step together as one run; a cell's descriptor is built when it is read, and a
cell a later declaration replaced stays explicit. The resolver, the cache format and every consumer are unchanged.

| Measure (2026-12-13) | Before the fix | After |
|---|---:|---:|
| Retained `RuntimeContent` | 244.6 MiB | 81.7 MiB |
| Peak working set of a fresh build | 766–781 MiB | 696–699 MiB |
| Fresh build | 9.6–9.9 s, 2.52 GiB | 9.8–10.3 s, 2.53 GiB |
| Warm start, median of three | 7.3 s, 1.79 GiB | 7.5 s, 1.80 GiB |

What remains above September (30.2 MiB) is the strategic world's and the battle phases' rules (52.0 MiB on
2026-10-11 before the change, about 26 MiB more since). Startup time is unchanged: a cache read still deserializes
every cell and the resolver still builds them before the catalog compacts them, and resource restoration and rule
linking still walk 437,610 entries. Storing the runs in the cache and resolving cells as runs would cut those; that
is part of the warm-start work, not of this fix.

### Sectioned compiled content cache (2026-12-26)

The image of the compiled content cache is written and read as ten sections at the same time, and holds runs of sprite cells
and flat script programs ([ADR 0022, amendment](decisions/0022-versioned-compiled-content-cache.md#amendment-sections-2026-12-26)).

Measured on the real 40k and Rosigma installation (add-on `40k_ROSIGMA_edits`: 512 rule files, 3,536 scripts, 12,542 runtime
rules) on Windows, Release, at `a892c1b1` against `b6e25c3a`, the commit before the change to the cache and to the script
constants. Each run is a process of its own (`tools/Oxce.FixtureTool`), the two sides alternating; medians:

| Rosigma | Before | After |
|---|---:|---:|
| Warm start (cache hit), whole process, 6 runs | 9.79 s (9.69–9.93) | 5.10 s (4.97–5.22) |
| of which cache read and deserialization | 7,167 ms | 2,861 ms |
| of which resource restoration | 528 ms | 95 ms |
| of which runtime rule linking | 982 ms | 1,022 ms |
| Peak working set, warm | 856 MiB | 688 MiB |
| Size of the image | 21,960,844 B | 12,549,491 B |
| Fresh build without a cache, 5 runs | 12.68 s | 11.41 s |
| of which script compilation | 2,195 ms, 747 MB allocated | 924 ms, 154 MB allocated |
| Cache miss (build and write), 1 run | 17.05 s | 12.73 s |
| of which writing the image | 4,202 ms | 1,442 ms |

The warm start is just over its 5 s target there. Much of what is left is the runtime compiling code: with
`DOTNET_TieredPGO=0` the start takes 4.64 s and with ReadyToRun code (`dotnet publish -r win-x64 -p:PublishReadyToRun=true`)
4.63 s, against 5.24 s in the same six alternating rounds. Without PGO the AI's turns are slower
([measured](#the-brutal-ais-turns-with-kept-inventories-and-stat-bonuses-2026-12-26)), so it stays on; ReadyToRun keeps it and
is worth setting where a release for one platform is packaged, which the project does not do yet.

Measured before that in a Linux container (4 virtual cores, .NET SDK 10.0.405) on a **synthetic** installation made to
Rosigma's size: 3,341 scripts, 321,950 resource descriptors and 10,957 runtime rules. Each run is a process of its own, eight
warm hits a side in alternating groups of four:

| Warm start (cache hit), median | Before | After |
|---|---:|---:|
| Whole start | 6.6 s | 3.3 s |
| of which cache read and deserialization | 5.7 s | 2.4 s |
| of which resource restoration | 193–276 ms | 36–39 ms |
| of which runtime rule linking | 605–640 ms | 766–797 ms |
| Processor time of all threads | 8.1 s | 6.3 s |
| Peak working set | 972 MB | 652 MB |
| Size of the image | 17.4 MB | 8.4 MB |

Rule linking is unchanged code. Its higher time is probably the garbage of the sections, which is now collected while it runs.
Writing the image after a fresh build takes 1.8–1.9 s instead of 2.4–2.5 s. The 5 s target for a warm start is met on this
installation. The items section is the longest, so splitting the others further would gain nothing; splitting the items in
eight was tried and gained nothing either.

## The audio callback and MIDI (Phase 8 branch 5 S15, 2026-12-30)

Release, AMD Ryzen 9 7940HS (8 cores, 16 threads), Windows 11, .NET 10; nothing else ran, with 4 to 10% of the processor in use, but for the one run that the table names.

**The callback** against its target, 99% within 25% of a buffer. `--audio-profile` mixes 1,024 frames with the 15 voices of the mixer in use and a track at another rate; two runs, the higher number:

| Rate of the device (a buffer) | Median | 99% | Slowest |
|---|---:|---:|---:|
| 22,050 Hz (46.4 ms) | 0.16 ms | 0.29 ms (0.6%) | 1.1 ms |
| 48,000 Hz (21.3 ms) | 0.16 ms | 0.29 ms (1.4%) | 1.1 ms |

In the application, over SDL's dummy driver, which runs at 44,100 Hz and so asks the mixer's 22,050 Hz for 512 frames (23.2 ms) at a time:

| Run | Calls | 99% | Slowest but for the first | Allocated |
|---|---:|---:|---:|---:|
| UFO from the menu through a battle to the globe, AdLib | 1,596 | 0.07 ms | 0.18 ms | 0 |
| TFTD, the same, MIDI with `gm.dls` | 3,664 | 0.08 ms | 0.13 ms | 0 |
| Rosigma, the same, OGG, with a test suite beside it | 6,158 | 0.08 ms | 1.8 ms | 0 |
| The geoscape alone, UFO, TFTD and Rosigma | 421 to 477 | 0.09 to 0.21 ms | 4.1 to 6.6 ms | 0 |
| `--sdl-audio-smoke`, every voice, one second | 44 to 55 | 4.4 to 6.9 ms (19 to 30%) | the same | 0 |

**The target is met once the code is compiled, and is missed at times in the first second,** which has the compilation in it. A quarter of the smoke run's buffer is 5.8 ms: six of eleven later runs were over it. With so few calls the 99% is the slowest one.
The very first call is not in these numbers. In the profile, which counts it, it took 9 to 10.8 ms at 22,050 Hz, 23% of the buffer at most. No buffer was late.

**MIDI**, `--audio-profile --midi`, TFTD's 20 files, 15,608 pieces of 4,096 frames, 92.9 ms of sound each, of which 2 s are decoded ahead:

| Font | Median | 99% | 99.9% | Slowest |
|---|---:|---:|---:|---:|
| Windows' `gm.dls` | 0.79 ms | 2.2 ms | 3.2 ms | 13.3 ms |
| GeneralUser GS 2.0.3 | 1.27 ms | 3.2 ms | 5.1 ms | 13.3 ms |

## Promoted ticks by level (Phase 8 branch 6 S1, 2026-12-31)

`PrivateStrategicOneDayTests`, Release, server GC, AMD Ryzen 9 7940HS, Windows 11, .NET 10,
nothing else running. Three days at the one-day speed on each staged save, with the ticks promoted that are today (marked ones), every one
from the half hour, and every one from ten minutes. Two rounds warm up, then the levels take turns for five; the median round counts. The
numbers are the mean of the second and third day, in ms / MB. Every level ends in the same state.

The test writes `artifacts/private-one-day-measurements.json` anew at every run, also under load or in Debug, so that file need not hold
the numbers below. They are of the second of three runs on that day. The third, also with nothing else running, came within 8 ms and 0.2 MB of
every one. The first is not used: its times were disturbed (UFO `Begining` 123.8 ms today, 157.6 from the half hour and 85.3 from ten minutes,
which is the most work), while it allocated the same within 1.5 MB.

| Save | Today | From the half hour | From ten minutes |
|---|---:|---:|---:|
| UFO `Begining` | 19.8 / 0.5 | 30.8 / 9.0 | 47.4 / 25.5 |
| UFO `IronMode` | 11.1 / 0 | 16.2 / 8.4 | 35.5 / 24.7 |
| UFO `Middle` | 15.1 / 1.9 | 20.5 / 9.7 | 31.4 / 24.9 |
| UFO `_autogeo_` | 14.8 / 1.9 | 20.2 / 9.7 | 30.4 / 24.9 |
| TFTD `Begining` | 10.2 / 0.1 | 18.4 / 8.8 | 26.7 / 25.8 |
| TFTD `IronMode` | 9.3 / 0 | 14.7 / 8.4 | 24.7 / 24.8 |
| TFTD `Middle` | 9.6 / 0.1 | 15.2 / 8.0 | 25.3 / 23.5 |
| Rosigma `Begining` | 24.9 / 9.4 | 22.8 / 9.4 | 56.2 / 25.9 |
| Rosigma `Early` | 39.3 / 13.1 | 34.8 / 13.1 | 67.0 / 34.3 |
| Rosigma `Middle` | 32.5 / 12.1 | 32.8 / 12.1 | 66.6 / 33.0 |
| Rosigma `_autogeo_` | 32.8 / 12.1 | 32.5 / 12.1 | 67.4 / 33.0 |

Rosigma promotes its 48 half-hour ticks already, all marked, so its first two columns are the same work and their difference is noise.
Its days allocated 11.7 to 15.7 MB before the campaign took the shadow's state over by moving it.

Where a promoted tick's time goes from the half hour (`CampaignTimeProfile`), in microseconds:

| Step | UFO and TFTD | Rosigma |
|---|---:|---:|
| Shadow copy | 102–130 | 391–463 |
| Preflight on the shadow | 12–31 | 29–40 |
| Handlers | 3–12 | 14–18 |
| Validators | 3–4 | 43–46 |
| Adoption | 2–4 | 4–5 |

The copy is what is left to make cheaper, if it is ever needed: its restore checks a snapshot that was just taken as if it came from a file.

## Every half-hour and longer tick promoted (Phase 8 branch 6 S2, 2026-12-31)

The same test and machine, one run with nothing else running, now that the game promotes from the half hour. The first column is the
control "none": the same steps on the campaign itself, without a copy, which on Rosigma is less than "today" was in S1, as its marked half hours
had copies then. The tests' comparison of a new shadow is off. In ms / MB:

| Save | None | From the half hour (the game) | From ten minutes |
|---|---:|---:|---:|
| UFO `Begining` | 21.0 / 0.5 | 29.8 / 9 | 47.2 / 25.2 |
| UFO `IronMode` | 10.2 / 0 | 15.8 / 8.3 | 30.7 / 24.5 |
| UFO `Middle` | 15.4 / 1.9 | 20.8 / 9.6 | 30.4 / 24.7 |
| UFO `_autogeo_` | 14.8 / 1.9 | 20.6 / 9.6 | 32.2 / 24.7 |
| TFTD `Begining` | 10.6 / 0.1 | 17.6 / 8.7 | 26.8 / 25.5 |
| TFTD `IronMode` | 9.6 / 0 | 15.6 / 8.3 | 25.1 / 24.6 |
| TFTD `Middle` | 9.8 / 0.1 | 15.4 / 7.9 | 25.2 / 23.3 |
| Rosigma `Begining` | 7.2 / 0.6 | 24.5 / 9.3 | 56.9 / 25.7 |
| Rosigma `Early` | 15.8 / 1.9 | 35.3 / 13 | 69.1 / 34.1 |
| Rosigma `Middle` | 14.6 / 1.1 | 33.2 / 12 | 68.8 / 32.8 |
| Rosigma `_autogeo_` | 14.3 / 1.1 | 33.5 / 12 | 68.8 / 32.8 |

A promoted tick's steps from the half hour, in microseconds, for UFO and TFTD and for Rosigma: shadow copy 100–131 and 362–424; shadow preflight 12–23 and 33–45; handlers 7–15 and 16–22; validation 3–4 and 43–46; adoption 2–4 and 3–4.

A mark or a budget can now be met by ten-minute and five-second ticks only. With every budget divided by up to 10,000, UFO and TFTD `Begining` meet
one first at more than 2,000 and Rosigma `Early`, `Middle` and `_autogeo_` at more than 1,000; the other six saves meet none, so the test records
no headroom for them.

## Ten-minute ticks and five-second events promoted (Phase 8 branch 6 S5, 2026-12-31)

The same test and machine, now that the game promotes every ten-minute and longer tick and a five-second one in which an event is due; a
direct five-second tick has the test of its events in place of the preflight. The last of three runs in a row, in ms / MB, with the promoted
five-second ticks a day (the average of all three days):

| Save | None | The game | Events a day |
|---|---:|---:|---:|
| UFO `Begining` | 26.5 / 0.5 | 69.6 / 26.9 | 5.3 |
| UFO `IronMode` | 12.4 / 0 | 37 / 23.9 | 0 |
| UFO `Middle` | 19 / 1.9 | 33 / 25.4 | 4.3 |
| UFO `_autogeo_` | 26.3 / 1.9 | 29.3 / 25.4 | 4.7 |
| TFTD `Begining` | 17.8 / 0.1 | 27.5 / 25.6 | 5.7 |
| TFTD `IronMode` | 11.9 / 0 | 26.4 / 24.7 | 0 |
| TFTD `Middle` | 12.2 / 0.1 | 26.6 / 23.4 | 1 |
| Rosigma `Begining` | 12.1 / 0.6 | 87.8 / 26.3 | 2 |
| Rosigma `Early` | 19.4 / 1.9 | 76.9 / 34.8 | 4 |
| Rosigma `Middle` | 17.5 / 1.1 | 75.2 / 33.3 | 2.7 |
| Rosigma `_autogeo_` | 17.3 / 1.1 | 75.5 / 33.3 | 2.7 |

The machine was slower than for the tables above, with other programs open: the control "none", whose steps did not change, took 1.2 to 1.8
times S2's time. In the three runs the dearest day took 85 to 102 ms, once above the goal of 100 ms: Rosigma `Begining` with 101.6 in the second run, whose
controls were the slowest (85.4 and 87.8 in the last two). The allocation is the same within 1 MB and does not depend on the machine.

A promoted tick's steps, in microseconds, for UFO and TFTD and for Rosigma: shadow copy 113–192 and 348–420; shadow preflight 10–24 and
16–27; handlers 4–19 and 7–16; validation 3–9 and 48–52; adoption 2–7 and 3–5. The test of the events takes 0.05 to 0.8 microseconds a
tick, so 1 to 14 ms a day; the whole preflight that a five-second tick had before is gone.

## Without the forecasts of mission sites (Phase 8 branch 6 S6, 2026-12-31)

The same test and machine in Release, with no verify or test beside it; three runs in a row. "None" (ms / MB) and the allocation of the game are
those of the last run, the game's time in ms is given for each run:

| Save | None | Run 1 | Run 2 | Run 3 | MB |
|---|---:|---:|---:|---:|---:|
| UFO `Begining` | 27.7 / 0.5 | 81.6 | 77.1 | 73.4 | 25.5 |
| UFO `IronMode` | 11.4 / 0 | 41.4 | 39.4 | 34.2 | 24.1 |
| UFO `Middle` | 29 / 1.9 | 45.8 | 44.7 | 45.4 | 25.3 |
| UFO `_autogeo_` | 26.8 / 1.9 | 35 | 29.9 | 29 | 25.3 |
| TFTD `Begining` | 19.2 / 0.1 | 37.6 | 39.2 | 41.2 | 25.4 |
| TFTD `IronMode` | 11 / 0 | 26.8 | 26.4 | 26.3 | 24.5 |
| TFTD `Middle` | 11.3 / 0.1 | 37.2 | 25.8 | 26.4 | 23.2 |
| Rosigma `Begining` | 13 / 0.6 | 76.1 | 109.3 | 74.9 | 26.2 |
| Rosigma `Early` | 17.2 / 1.9 | 78.3 | 78.6 | 79.3 | 34.7 |
| Rosigma `Middle` | 16 / 1.1 | 78.6 | 76.3 | 76.2 | 33.1 |
| Rosigma `_autogeo_` | 15.6 / 1.1 | 77 | 77.8 | 77 | 33.1 |

The goal of 100 ms is missed once, by Rosigma `Begining` with 109.3 in the second run (106.5 and 112.1 for its two steady days); the other two runs
gave 76.1 and 74.9. The same save alone passed the goal in S5, with 101.6 in one of three runs. The recorded times of a promoted tick's steps are the same in all
three runs (shadow copy 362 to 376 microseconds), so they do not show where the second run lost its time, and the cause is not known. Every other day
stays below 82 ms, and the allocation is within 35.2 MB of the goal's 48. S6 took out forecasts that these saves rarely ran, so no gain was expected and none is seen.

## Without the preflight on the shadow (Phase 8 branch 6 S14, 2027-01-01)

Every forecast, the preflight on the shadow, its stage points and its short check are gone. The same test in Release, with no verify or test beside it; three runs in a row.
"None" (ms / MB) and the allocation of the game are those of the last run, the game's time in ms is given for each run:

| Save | None | Run 1 | Run 2 | Run 3 | MB |
|---|---:|---:|---:|---:|---:|
| UFO `Begining` | 9 / 0.5 | 59.2 | 73 | 77.2 | 25.2 |
| UFO `IronMode` | 5.4 / 0 | 29.5 | 28.3 | 27.7 | 23 |
| UFO `Middle` | 10 / 1.8 | 43.6 | 42.8 | 42.5 | 23.9 |
| UFO `_autogeo_` | 6.7 / 1.8 | 33.2 | 27.8 | 36.6 | 23.9 |
| TFTD `Begining` | 6.5 / 0 | 38.2 | 33.2 | 32.6 | 24.1 |
| TFTD `IronMode` | 6.8 / 0 | 23.8 | 26.7 | 30 | 23.2 |
| TFTD `Middle` | 4 / 0 | 23.6 | 22.6 | 23.4 | 21.9 |
| Rosigma `Begining` | 3.2 / 0.5 | 103 | 100.8 | 79.9 | 24.5 |
| Rosigma `Early` | 6.2 / 1.8 | 71.6 | 73.4 | 72.6 | 33 |
| Rosigma `Middle` | 5.8 / 1.1 | 70.7 | 71.2 | 70.6 | 31.4 |
| Rosigma `_autogeo_` | 5.8 / 1.1 | 70 | 71.4 | 70 | 31.4 |

**The goal of 100 ms is missed by 0.8 ms** in the run that counts, the middle one, by Rosigma `Begining` alone: 103, 100.8 and 79.9 ms in the three runs. Every other save stays
below 78 ms, and a steady day allocates at most 33 MB of the goal's 48. The same save was over it in one run of S5 and in one of S6.

A fourth run, which noted the garbage collections and the methods that the runtime compiled during each day, shows where a part of that save's time goes. It is the first of Rosigma,
right after the mod's content was loaded. 16 of the 21 days that its seven plays take still compiled 21 to 450 methods, where most days of a TFTD save compile none, and two lost 24 and 33 ms to a
collection. These days took 57 to 136 ms. Its days with at most 13 methods compiled took 56 to 79. This is no full account: in that run `Early`, the next save, had days of 99 and 103 ms with nothing
compiled. But the test's two rounds of warm-up look too few for the first save of Rosigma. The test is unchanged.

A promoted tick's steps, in microseconds, for UFO and TFTD and for Rosigma: shadow copy 106–181 and 336–442; handlers 3–27 and 7–35; validation 3–11 and 48–56; adoption 2–9 and
3–5. The preflight on the shadow, 10 to 27 before, is gone. The test of the events takes 0.05 to 1.1 microseconds a tick.

`StagedTickBenchmarks` (BenchmarkDotNet short job, in process, one invocation per iteration, so with wide errors): one midnight tick of a world with flying UFOs.

| Flying UFOs | Direct | Promoted | Direct allocation | Promoted allocation |
|---:|---:|---:|---:|---:|
| 8 | 75 us | 565 us | 7 KB | 146 KB |
| 128 | 302 us | 923 us | 61 KB | 260 KB |

## The days with a runtime that compiles nothing more (Phase 8 branch 6 S18, 2027-01-01)

`PrivateStrategicOneDayTests` warmed up in two rounds until now. Since S18 it does so until two rounds in a row have compiled no method, 40 rounds or 15 seconds at most, and its record tells for each
day the methods compiled in it and the time that the garbage collector held it. Nothing else of the test changed. Three runs of each kind, one after the other, in Release with server GC and nothing else
running; the game's milliseconds of a steady day in each run, the rounds of warm-up that the new kind took, and its largest allocation:

| Save | Two rounds of warm-up | Until nothing is compiled | Rounds | MB |
|---|---:|---:|---:|---:|
| UFO `Begining` | 61 / 73.3 / 79.2 | 33.2 / 28.1 / 27.8 | 21 / 35 / 34 | 25.2 |
| UFO `IronMode` | 33.9 / 24.3 / 29.2 | 22.4 / 23.2 / 23.3 | 4 / 2 / 7 | 23.6 |
| UFO `Middle` | 41.8 / 41.2 / 35 | 34.1 / 28.6 / 27 | 2 / 2 / 2 | 24.6 |
| UFO `_autogeo_` | 33.2 / 36.1 / 25.7 | 25.2 / 25.6 / 25.7 | 8 / 8 / 8 | 24.6 |
| TFTD `Begining` | 36 / 37.6 / 31 | 23.6 / 25.4 / 32.3 | 9 / 17 / 3 | 24.6 |
| TFTD `IronMode` | 23.8 / 24 / 24.8 | 22.4 / 25 / 23.3 | 2 / 2 / 2 | 23.7 |
| TFTD `Middle` | 24.1 / 23.5 / 23.6 | 22.3 / 25.5 / 23.4 | 12 / 12 / 15 | 22.3 |
| Rosigma `Begining` | 106.7 / 75.2 / 85 | 54.8 / 56.4 / 54.3 | 18 / 18 / 13 | 25.1 |
| Rosigma `Early` | 71 / 72.6 / 75.1 | 71.6 / 73.1 / 70.8 | 13 / 13 / 18 | 33.6 |
| Rosigma `Middle` | 69.9 / 70.4 / 71.4 | 70.4 / 71.6 / 70.1 | 2 / 2 / 2 | 32 |
| Rosigma `_autogeo_` | 69.9 / 70.2 / 70.4 | 71.9 / 72.2 / 69.8 | 2 / 2 / 2 | 32 |

**With the longer warm-up every save meets the goal of 100 ms in all three runs**, Rosigma `Begining` with 54.3 to 56.4. With the short one that save took 106.7, 75.2 and 85 ms on the same code: one run over
the goal, the middle value within it. In S14 its middle value was 100.8, and that miss stays recorded above. So its time over the goal was the runtime's compiling, 3,700 to 3,900 methods in its rounds of
warm-up, which the short warm-up left in the measured days. No day had to be profiled. The goal is the same.

The runtime can compile again after two quiet rounds, when it makes a method anew that ran often: a steady day that counts for a vanilla save still compiled up to 58 methods (TFTD `Begining`, third run).
In the steady days of Rosigma it compiled none. A player's first days after a load are those of the first rounds and cost more than these numbers.

## The check of a campaign without its item limits (Phase 8 branch 6 S19, 2027-01-01)

The same test, for Rosigma `Begining` alone, in Release with server GC: three runs on the code before the slice and three after it. The game's milliseconds of a steady day, and the microseconds of a promoted tick's steps:

| | Before | After |
|---|---:|---:|
| Steady day, ms | 44 / 43.8 / 42.4 | 25.6 / 27 / 29.6 |
| Copy | 268 / 250 / 255 | 209 / 196 / 197 |
| Validation before the adoption | 50.9 / 46.1 / 44.8 | 2.8 / 2.2 / 2.4 |

S19 moved every check of a soldier, a craft and a transfer into the function that a promoted tick asks twice, on the copy and before its adoption. It costs less than before, as the three limits that went
(a base's people, its arriving items, its prisoners by type) looked through all items of the mod for each base. The other saves were not measured again.
