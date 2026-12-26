[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-position\position.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
Invoke-ReferenceCapture -Name 'position' -Probe 'fixtures/reference-probes/position/position_probe.cpp' `
    -Include (Join-Path $reference 'src'), (Join-Path $reference 'deps/include/SDL'), (Join-Path $reference 'libs/rapidyaml') `
    -OutputPath $OutputPath -Normalize
