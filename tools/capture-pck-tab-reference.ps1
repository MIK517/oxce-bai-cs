[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\images\pck-tab-sprites.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/images/pck-tab-sprites.hex'
Invoke-ReferenceCapture -Name 'pck-tab' -Probe 'fixtures/reference-probes/images/pck_tab_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
