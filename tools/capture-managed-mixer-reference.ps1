[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\audio\managed-mixer.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/audio/managed-mixer-stereo.hex'
Invoke-ReferenceCapture -Name 'managed-mixer' -Probe 'fixtures/reference-probes/audio/managed_mixer_probe.cpp' `
    -Arguments $fixture `
    -Sdl SDL, SDL_mixer `
    -OutputPath $OutputPath -Normalize
