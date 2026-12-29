# Writes what OplChipTests.TheStateIsTheReferencesAfterEachWrite and TheTablesAreTheReferences compare with (fixtures/expected/audio/opl-state.expected.json, manifest
# opl-state) from the reference's own fmopl.cpp (Phase 8 branch 5 S8).
[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-opl-state\opl-state.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
# fmopl.cpp includes RNG.h by a relative path, so it is compiled from a copy beside the stub.
$work = Join-Path $repository "artifacts\reference-opl-state"
[IO.Directory]::CreateDirectory((Join-Path $work 'stubs\Engine\Adlib')) | Out-Null
Copy-Item -Path (Join-Path $repository "fixtures\reference-probes\opl\*") -Destination $work -Recurse -Force
foreach ($file in "fmopl.cpp", "fmopl.h") {
    Copy-Item -LiteralPath (Join-Path $reference "src\Engine\Adlib\$file") -Destination (Join-Path $work "stubs\Engine\Adlib\$file") -Force
}
Invoke-ReferenceCapture -Name 'opl-state' -Probe 'artifacts/reference-opl-state/opl_state_probe.cpp' -Include 'stubs' -OutputPath $OutputPath -Normalize
