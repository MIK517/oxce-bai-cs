[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\audio\sample-rate.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$null = Open-Reference $ReferenceRoot
Invoke-ReferenceCapture -Name 'sample-rate' -Probe 'fixtures/reference-probes/audio/sample_rate_probe.cpp' `
    -Sdl SDL, SDL_mixer `
    -OutputPath $OutputPath -Normalize
