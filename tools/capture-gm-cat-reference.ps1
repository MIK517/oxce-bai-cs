[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\audio\gm-cat.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/audio/gm-cat-entry.hex'
Invoke-ReferenceCapture -Name 'gm-cat' -Probe 'fixtures/reference-probes/audio/gm_cat_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
