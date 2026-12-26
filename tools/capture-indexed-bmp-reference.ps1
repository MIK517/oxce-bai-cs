[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\fixtures\expected\images\indexed-bmp.expected.json")
)

$fixture = Join-Path $PSScriptRoot "..\fixtures\public\images\indexed-bmp.hex"
& (Join-Path $PSScriptRoot "capture-indexed-gif-reference.ps1") `
    -ReferenceRoot $ReferenceRoot `
    -FixturePath $fixture `
    -OutputPath $OutputPath
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
