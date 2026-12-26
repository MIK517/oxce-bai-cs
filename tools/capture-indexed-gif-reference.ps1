[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $FixturePath,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\images\indexed-gif.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = if ([string]::IsNullOrWhiteSpace($FixturePath)) { Join-Path $repository 'fixtures/public/images/indexed-gif.hex' } else { [IO.Path]::GetFullPath($FixturePath) }
Invoke-ReferenceCapture -Name 'indexed-gif' -Probe 'fixtures/reference-probes/images/indexed_gif_probe.cpp' `
    -Arguments $fixture `
    -Sdl SDL, SDL_image `
    -OutputPath $OutputPath -Normalize
