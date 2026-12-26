[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\rendering\sprite-font.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/rendering/sprite-font.hex'
Invoke-ReferenceCapture -Name 'sprite-font' -Probe 'fixtures/reference-probes/rendering/sprite_font_probe.cpp' `
    -Arguments $fixture `
    -OutputPath $OutputPath -Normalize
