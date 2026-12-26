[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-terrain-deployment-rules\terrain-deployment-rules.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/mods/terrain-deployment-rules/fixture/Ruleset'
Invoke-ReferenceCapture -Name 'terrain-deployment-rules' -Probe 'fixtures/reference-probes/mods/terrain_deployment_rules_probe.cpp' `
    -Arguments (Join-Path $fixture '20-base.rul'), (Join-Path $fixture '10-patch.rul') `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
