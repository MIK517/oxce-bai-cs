[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\audio\wave-pcm.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$u8Fixture = Join-Path $repository 'fixtures/public/audio/wave-pcm-u8.hex'
$s16Fixture = Join-Path $repository 'fixtures/public/audio/wave-pcm-s16.hex'
Invoke-ReferenceCapture -Name 'wave-pcm' -Probe 'fixtures/reference-probes/audio/wave_pcm_probe.cpp' `
    -Arguments $u8Fixture, $s16Fixture `
    -Sdl SDL `
    -OutputPath $OutputPath -Normalize
