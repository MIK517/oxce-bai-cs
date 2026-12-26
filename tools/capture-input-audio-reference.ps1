[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\platform\input-audio.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/platform/input-audio-semantics.tsv'
Invoke-ReferenceCapture -Name 'input-audio' -Probe 'fixtures/reference-probes/platform/input_audio_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
