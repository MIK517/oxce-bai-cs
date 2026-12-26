[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\images\indexed-screen-codecs.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/images/indexed-screen-codecs.hex'
Invoke-ReferenceCapture -Name 'indexed-screens' -Probe 'fixtures/reference-probes/images/indexed_screen_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
