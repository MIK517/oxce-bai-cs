[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-yaml-containers\yaml-containers.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/yaml/container-conversions.yml'
Invoke-ReferenceCapture -Name 'yaml-containers' -Probe 'fixtures/reference-probes/yaml/yaml_container_probe.cpp' `
    -Arguments $fixture `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
