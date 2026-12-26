[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-yaml\yaml.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/yaml/reference-semantics.yml'
Invoke-ReferenceCapture -Name 'yaml' -Probe 'fixtures/reference-probes/yaml/yaml_probe.cpp' `
    -Arguments $fixture `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
