[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\terrain\map-route.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$mapFixture = Join-Path $repository 'fixtures/public/terrain/map-layout.hex'
$routeFixture = Join-Path $repository 'fixtures/public/terrain/route-nodes.hex'
Invoke-ReferenceCapture -Name 'terrain' -Probe 'fixtures/reference-probes/terrain/map_route_probe.cpp' `
    -Arguments $mapFixture, $routeFixture `
    -OutputPath $OutputPath -Normalize
