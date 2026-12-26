[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\images\indexed-lbm.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$pbmFixture = Join-Path $repository 'fixtures/public/images/indexed-pbm.hex'
$ilbmFixture = Join-Path $repository 'fixtures/public/images/indexed-ilbm.hex'
Invoke-ReferenceCapture -Name 'indexed-lbm' -Probe 'fixtures/reference-probes/images/indexed_lbm_probe.cpp' `
    -Arguments $pbmFixture, $ilbmFixture `
    -Sdl SDL, SDL_image `
    -OutputPath $OutputPath -Normalize
