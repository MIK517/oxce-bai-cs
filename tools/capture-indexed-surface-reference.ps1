[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\rendering\indexed-operations.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/rendering/indexed-operations.hex'
Invoke-ReferenceCapture -Name 'indexed-surface' -Probe 'fixtures/reference-probes/rendering/indexed_operations_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
