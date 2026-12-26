[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\video\flc-indexed.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/video/flc-indexed.hex'
Invoke-ReferenceCapture -Name 'flc' -Probe 'fixtures/reference-probes/video/flc_indexed_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
