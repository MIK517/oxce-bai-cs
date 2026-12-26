[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-campaign-start-rules\campaign-start-rules.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/mods/campaign-start-rules/fixture/Ruleset'
Invoke-ReferenceCapture -Name 'campaign-start-rules' -Probe 'fixtures/reference-probes/mods/campaign_start_rules_probe.cpp' `
    -Arguments (Join-Path $fixture '20-base.rul'), (Join-Path $fixture '10-patch.rul') `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
