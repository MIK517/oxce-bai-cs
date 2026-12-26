[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-personnel-tactical-rules\personnel-tactical-rules.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/mods/personnel-tactical-rules/fixture/Ruleset'
Invoke-ReferenceCapture -Name 'personnel-tactical-rules' -Probe 'fixtures/reference-probes/mods/personnel_tactical_rules_probe.cpp' `
    -Arguments (Join-Path $fixture '20-base.rul'), (Join-Path $fixture '10-patch.rul') `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
