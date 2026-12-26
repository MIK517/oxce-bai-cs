[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-equipment-production-rules\equipment-production-rules.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/mods/equipment-production-rules/fixture/Ruleset'
Invoke-ReferenceCapture -Name 'equipment-production-rules' -Probe 'fixtures/reference-probes/mods/equipment_production_rules_probe.cpp' `
    -Arguments (Join-Path $fixture '20-base.rul'), (Join-Path $fixture '10-patch.rul') `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
