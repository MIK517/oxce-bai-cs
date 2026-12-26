[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-typed-rule-replay\typed-rule-replay.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/mods/typed-rule-replay/fixture/Ruleset/fixture.rul'
Invoke-ReferenceCapture -Name 'typed-rule-replay' -Probe 'fixtures/reference-probes/mods/typed_rule_replay_probe.cpp' `
    -Arguments $fixture `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
