# Writes what BattleMapTests.TheCameraDoesWhatTheReferencesDoes compares with (fixtures/expected/battle/camera.expected.json, manifest
# battle-camera) from the reference's own Camera.cpp (Phase 8 branch 3 S10).
[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-camera\camera.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
# Camera.cpp includes its neighbours by relative paths, so it is compiled from a copy beside the stubs.
$work = Join-Path $repository "artifacts\reference-camera"
[IO.Directory]::CreateDirectory($work) | Out-Null
Copy-Item -Path (Join-Path $repository "fixtures\reference-probes\camera\*") -Destination $work -Recurse -Force
foreach ($file in "Battlescape\Camera.cpp", "Battlescape\Camera.h", "Battlescape\Position.h", "fmath.h") {
    Copy-Item -LiteralPath (Join-Path $reference "src\$file") -Destination (Join-Path $work "stubs\$file") -Force
}
Invoke-ReferenceCapture -Name 'camera' -Probe 'artifacts/reference-camera/camera_probe.cpp' -Sources 'stubs\Battlescape\Camera.cpp' `
    -Include 'stubs', (Join-Path $reference 'deps/include/SDL') -OutputPath $OutputPath -Normalize
