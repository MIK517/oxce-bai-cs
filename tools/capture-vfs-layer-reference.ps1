[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\vfs\layered-catalog.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/vfs/layered-catalog.tsv'
Invoke-ReferenceCapture -Name 'vfs-layer' -Probe 'fixtures/reference-probes/vfs/vfs_layer_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
