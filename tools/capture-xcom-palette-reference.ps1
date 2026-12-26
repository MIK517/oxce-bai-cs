[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\images\xcom-palettes.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/images/xcom-palettes.hex'
Invoke-ReferenceCapture -Name 'xcom-palettes' -Probe 'fixtures/reference-probes/images/xcom_palette_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
