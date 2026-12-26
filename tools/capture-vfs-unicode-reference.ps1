[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\vfs\unicode-paths.expected.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$fixture = Join-Path $repository 'fixtures/public/vfs/unicode-paths.tsv'
Invoke-ReferenceCapture -Name 'vfs-unicode' -Probe 'fixtures/reference-probes/vfs/vfs_unicode_probe.cpp' `
    -Arguments $fixture `
    -Options '/utf-8' -LinkOptions 'User32.lib' `
    -OutputPath $OutputPath -Normalize
