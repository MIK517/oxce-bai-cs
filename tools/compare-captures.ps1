# Runs the reference captures again and compares each output with the expected file its manifest names. Run it after a change to
# ReferenceCapture.psm1, a capture script or a probe, before the digests in the manifests are updated. It writes nothing under fixtures/.
#
#     tools/compare-captures.ps1                 # every capture (minutes; needs the reference checkout and the Visual Studio C++ tools)
#     tools/compare-captures.ps1 -Only 'yaml*'   # the manifests whose id matches
[CmdletBinding()]
param([string]$Only = '*', [string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$fixtureTool = Join-Path $repository 'tools\Oxce.FixtureTool'
& dotnet build $fixtureTool --configuration Release --verbosity quiet --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'The fixture tool did not build.' }
$shell = (Get-Process -Id $PID).Path
$work = Join-Path $repository 'artifacts\compare-captures'
[IO.Directory]::CreateDirectory($work) | Out-Null

$different = @(); $compared = 0
foreach ($file in Get-ChildItem (Join-Path $repository 'fixtures\manifests\*.json') | Sort-Object Name) {
    $manifest = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json
    $capture = "$($manifest.reference.buildOptions.capture)"
    if ($manifest.id -notlike $Only -or $capture -notlike 'tools/capture-*') { continue }
    $script, $extra = $capture -split ' '
    $path = Join-Path $repository $script
    $arguments = @('-NoProfile', '-File', $path) + @($extra | Where-Object { $_ })
    if ($ReferenceRoot) { $arguments += '-ReferenceRoot', $ReferenceRoot }
    # A script that can write elsewhere may write the expected file itself by default.
    if ((Get-Command $path).Parameters.ContainsKey('OutputPath')) { $arguments += '-OutputPath', (Join-Path $work "$($manifest.id).json") }
    $log = @(& $shell @arguments 2>&1 | ForEach-Object { "$_" })
    $result = 'capture failed'
    if ($LASTEXITCODE -eq 0) {
        $actual = $log | Where-Object { $_ -match '\.json$' -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -Last 1
        $result = if (-not $actual) { 'no output' }
        else { & dotnet run --project $fixtureTool --configuration Release --no-build -- compare (Join-Path $repository $manifest.expected) $actual }
    }
    $compared++
    Write-Output ('{0,-60} {1}' -f $manifest.id, $result)
    if ("$result" -ne 'equivalent') {
        $different += $manifest.id
        [IO.File]::WriteAllLines((Join-Path $work "$($manifest.id).log"), [string[]]$log)
    }
}
Write-Output "$compared compared, $($different.Count) different or failed (logs in artifacts/compare-captures)"
if ($compared -eq 0 -or $different.Count -gt 0) { exit 1 }
