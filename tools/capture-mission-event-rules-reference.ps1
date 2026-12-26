[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-mission-event-rules\mission-event-rules.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/mods/mission-event-rules/fixture/Ruleset'
Invoke-ReferenceCapture -Name 'mission-event-rules' -Probe 'fixtures/reference-probes/mods/mission_event_rules_probe.cpp' `
    -Arguments (Join-Path $fixture '20-base.rul'), (Join-Path $fixture '10-patch.rul') `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
