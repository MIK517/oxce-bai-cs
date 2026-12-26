[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\terrain\terrain-data.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$mcdFixture = Join-Path $repository 'fixtures/public/terrain/mcd-record.hex'
$loftempsFixture = Join-Path $repository 'fixtures/public/terrain/loftemps-values.hex'
Invoke-ReferenceCapture -Name 'terrain-data' -Probe 'fixtures/reference-probes/terrain/mcd_loftemps_probe.cpp' `
    -Arguments $mcdFixture, $loftempsFixture `
    -OutputPath $OutputPath -Normalize
