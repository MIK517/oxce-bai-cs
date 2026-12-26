[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\images\indexed-png.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/images/indexed-png.hex'
Invoke-ReferenceCapture -Name 'indexed-png' -Probe 'fixtures/reference-probes/images/indexed_png_probe.cpp' `
    -Arguments $fixture `
    -Include (Join-Path $reference 'src') -Sources (Join-Path $reference 'src/lodepng.cpp') `
    -OutputPath $OutputPath -Normalize
