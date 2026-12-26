[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\audio\wave-ima-adpcm.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$monoFixture = Join-Path $repository 'fixtures/public/audio/wave-ima-adpcm-mono.hex'
$stereoFixture = Join-Path $repository 'fixtures/public/audio/wave-ima-adpcm-stereo.hex'
Invoke-ReferenceCapture -Name 'wave-ima-adpcm' -Probe 'fixtures/reference-probes/audio/wave_ima_adpcm_probe.cpp' `
    -Arguments $monoFixture, $stereoFixture `
    -Sdl SDL `
    -OutputPath $OutputPath -Normalize
