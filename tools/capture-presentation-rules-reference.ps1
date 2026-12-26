[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-presentation-rules\presentation-rules.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/mods/presentation-rules/fixture/Ruleset/fixture.rul'
Invoke-ReferenceCapture -Name 'presentation-rules' -Probe 'fixtures/reference-probes/mods/presentation_rules_probe.cpp' `
    -Arguments $fixture `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
