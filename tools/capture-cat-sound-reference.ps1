[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\audio\cat-sound.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$ufoFixture = Join-Path $repository 'fixtures/public/audio/cat-sound-ufo-entry.hex'
$tftdFixture = Join-Path $repository 'fixtures/public/audio/cat-sound-tftd-entry.hex'
Invoke-ReferenceCapture -Name 'cat-sound' -Probe 'fixtures/reference-probes/audio/cat_sound_probe.cpp' `
    -Arguments $ufoFixture, $tftdFixture `
    -Sdl SDL `
    -OutputPath $OutputPath -Normalize
