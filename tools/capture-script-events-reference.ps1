[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-script-events\script-events.actual.json")
)

$arguments = @{
    OutputPath = $OutputPath
    ProbeStem = "script_events_probe"
}
if (-not [string]::IsNullOrWhiteSpace($ReferenceRoot)) {
    $arguments.ReferenceRoot = $ReferenceRoot
}
& (Join-Path $PSScriptRoot "capture-script-core-reference.ps1") @arguments
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
