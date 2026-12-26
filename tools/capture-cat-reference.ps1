[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\containers\cat-entries.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/containers/cat-entries.hex'
Invoke-ReferenceCapture -Name 'cat' -Probe 'fixtures/reference-probes/containers/cat_entries_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
