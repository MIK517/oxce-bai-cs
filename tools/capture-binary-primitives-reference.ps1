[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\binary\endian-primitives.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/binary/endian-primitives.hex'
Invoke-ReferenceCapture -Name 'binary-primitives' -Probe 'fixtures/reference-probes/binary/binary_primitive_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
