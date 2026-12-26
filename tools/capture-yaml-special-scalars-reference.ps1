[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-yaml-special-scalars\yaml-special-scalars.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/yaml/special-scalar-conversions.yml'
Invoke-ReferenceCapture -Name 'yaml-special-scalars' -Probe 'fixtures/reference-probes/yaml/yaml_special_scalar_probe.cpp' `
    -Arguments $fixture `
    -RapidYaml `
    -OutputPath $OutputPath -Normalize
