# Compatibility fixtures

Fixtures are small executable specifications for external OXCE behavior. Paths in a
manifest are relative to the repository root and use forward slashes.

- `public/` contains redistributable synthetic or freely licensed inputs.
- `expected/` contains normalized semantic output and reference metadata.
- `manifests/` describes inputs, hashes, normalization, and expected output.
- `private/` is ignored and reserved for original game data and non-redistributable mods.

`public/mods/load-order` is the redistributable Phase 3 mod-loading fixture. It exercises
master-chain expansion, active-master filtering, overlay provenance, and descending
per-mod ruleset order without containing original game or community-mod content. Unit
tests build complementary single-/multi-mod ZIP and external-resource layouts at runtime
from synthetic text so binary archive artifacts do not need to be retained.

Every file under `expected/` belongs to exactly one manifest, and tests read it only through
`TestFixtures.ReadVerifiedExpected` or `VerifiedExpectedPath`, which first check the pinned
input sizes and hashes (`FixturePipelineTests` enforces both rules). List every input the
oracle or the comparing test depends on: fixture mods and overlays, the probe source, and,
for probes whose method bodies a capture script inserts, that script. After intentionally
changing an input, recapture the oracle if its meaning changed, then update the recorded
size and hash with `dotnet run --project tools/Oxce.FixtureTool -- hash <path>`. Inputs are
hashed with LF line endings; `.gitattributes` pins text fixture types to LF.

Manifest schema version 1 is described by `manifest.schema.json`. A C++ oracle fixture
uses reference kind `cpp-reference` and must record the full reference commit. Fixtures
used to test the harness itself use `tool-self-test`; they do not claim C++ parity.

From the repository root:

```text
dotnet run --project tools/Oxce.FixtureTool -- inspect fixtures/manifests/bootstrap-json.json
dotnet run --project tools/Oxce.FixtureTool -- normalize fixtures/public/bootstrap/canonical-json.input.json
dotnet run --project tools/Oxce.FixtureTool -- normalize-yaml fixtures/public/yaml/representative-structures.yml
dotnet run --project tools/Oxce.FixtureTool -- compare fixtures/expected/bootstrap/canonical-json.expected.json <actual.json>
```

The first executable C++ oracle probe covers battlescape coordinates. On Windows with
Visual Studio C++ tools installed, capture it with:

```powershell
.\tools\capture-position-reference.ps1
```

The battlescape's camera is compared by hashes over random calls to the reference's own `Camera.cpp`
(`.\tools\capture-camera-reference.ps1`, manifest `battle-camera`). Its terrain, units and items are compared by hashes of the pixels that the
reference's own `Map.cpp`, `UnitSprite.cpp` and `ItemSprite.cpp` draw of private saves (`.\tools\capture-battle-map-reference.ps1`, private manifests `battle-map-*`).

The state and the output of the AdLib chip are compared by hashes over random writes to the registers of the reference's own `fmopl.cpp`
(`.\tools\capture-opl-state-reference.ps1`, manifest `opl-state`), and after each tick of made tracks that the reference's own `adlplayer.cpp` plays
(`.\tools\capture-adlib-player-reference.ps1`, manifest `adlib-player`).

The Phase 1 YAML oracle covers multiple documents, nulls, duplicate mappings, anchors,
aliases, and merge keys:

```powershell
.\tools\capture-yaml-reference.ps1
.\tools\capture-yaml-scalars-reference.ps1
.\tools\capture-yaml-containers-reference.ps1
.\tools\capture-yaml-normalization-reference.ps1
.\tools\capture-yaml-special-scalars-reference.ps1
.\tools\capture-binary-primitives-reference.ps1
.\tools\capture-vfs-layer-reference.ps1
.\tools\capture-indexed-screen-reference.ps1
.\tools\capture-pck-tab-reference.ps1
.\tools\capture-xcom-palette-reference.ps1
.\tools\capture-cat-reference.ps1
.\tools\capture-gm-cat-reference.ps1
.\tools\capture-flc-indexed-reference.ps1
.\tools\capture-script-core-reference.ps1
```

The script-core probe compiles the pinned reference `Script.cpp` itself and captures
accept/reject diagnostics plus deterministic final output for a binding-free integer
parser. It is the first Phase 4 compiler/VM oracle; later fixtures extend it by grammar,
type, control-flow, runtime-error, event, and binding families.

The scripts discover the conventional sibling checkout and the categorized
`C#/...` plus `CPP/...` layout. Otherwise pass `-ReferenceRoot` or set the portable
`OXCE_REFERENCE_ROOT` environment variable.

What the scripts share (finding the checkout at the pinned commit, cutting blocks out of its sources, compiling and
running the probe) is `tools/ReferenceCapture.psm1`. The manifests that pin a capture script pin the module too. After
a change to the module, a script or a probe, `.\tools\compare-captures.ps1` (`-Only <id>` for some) captures again and
compares every output with the committed expected file; update the digests only when it reports no difference. The
battle oracle's and the battle map's scripts stand alone: they pin private oracles that take much longer to capture.

## The reference battle oracle (private)

The Phase 7 battle oracle (`tools/capture-battle-oracle-reference.ps1`, harness
`fixtures/reference-probes/battle/battle_oracle_probe.cpp`) builds the pinned reference out of tree into
`artifacts/reference-battle-oracle/` and loads private battle saves headlessly. Its inputs are the
non-redistributable mods and owned data, so its files live under the ignored `private/` folder:

- `private/saves/<family>/battlescape/`: the corpus's active-battle saves;
  `private/saves/<family>/deployments/` and `.../generation/`: the first-turn and pre-battle saves the port
  writes for the representative deployments (`PrivateBattleDeploymentSaveTests`, rewritten only with
  `OXCE_WRITE_DEPLOYMENT_SAVES=1`);
- `private/scenarios/<oracle>.scenario`: the harness's words for each oracle;
- `private/expected/battle-oracle/` and `private/manifests/battle-*.json`: the 93 oracles and their manifests,
  each pinning the reference commit and the hashes of the save, the scenario, the harness, the capture script
  and the staged installation's manifest.

Tests read them with `ReadVerifiedExpected(..., privateOracle: true)`, which checks the pinned inputs and skips
the test when the manifest is absent. A change of the harness or the capture script captures all the oracles
again (`.\tools\capture-battle-oracle-reference.ps1`, about 11 minutes with the reference's objects reused,
about 20 under load; `-Only <regex>` captures the matching saves). The comparisons and their masks are described in `docs/phase-7-status.md`.
