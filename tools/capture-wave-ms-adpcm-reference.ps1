[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\audio\wave-ms-adpcm.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$monoFixture = Join-Path $repository 'fixtures/public/audio/wave-ms-adpcm-mono.hex'
$stereoFixture = Join-Path $repository 'fixtures/public/audio/wave-ms-adpcm-stereo.hex'
Invoke-ReferenceCapture -Name 'wave-ms-adpcm' -Probe 'fixtures/reference-probes/audio/wave_ms_adpcm_probe.cpp' `
    -Arguments $monoFixture, $stereoFixture `
    -Sdl SDL `
    -OutputPath $OutputPath -Normalize
