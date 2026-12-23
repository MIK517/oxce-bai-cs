# Writes what BattleMapTests.TheCameraDoesWhatTheReferencesDoes compares with (fixtures/expected/battle/camera.expected.json, manifest
# battle-camera) from the reference's own Camera.cpp (Phase 8 branch 3 S10).
[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-camera\camera.actual.json"),
    [string] $ExpectedCommit = "4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15"
)

$ErrorActionPreference = "Stop"
$referencePath = @(
    $ReferenceRoot,
    $env:OXCE_REFERENCE_ROOT,
    (Join-Path $PSScriptRoot "..\..\oxce-bai"),
    (Join-Path $PSScriptRoot "..\..\..\CPP\oxce-bai")
) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if (-not $referencePath) {
    throw "Could not find the C++ reference checkout. Pass -ReferenceRoot or set OXCE_REFERENCE_ROOT."
}
$reference = (Resolve-Path -LiteralPath $referencePath).Path
$repository = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$referenceCommit = (& git -c "safe.directory=$reference" -C $reference rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $referenceCommit -ne $ExpectedCommit) {
    throw "Reference checkout must be at pinned commit $ExpectedCommit; found '$referenceCommit'."
}

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$devCommand = & $vswhere -latest -products * `
    -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 `
    -find Common7\Tools\VsDevCmd.bat
if (-not $devCommand) {
    throw "A Visual Studio C++ x64 toolchain was not found."
}

# Camera.cpp includes its neighbours by relative paths, so it is compiled from a copy beside the stubs.
$probe = Join-Path $repository "fixtures\reference-probes\camera"
$work = Join-Path $repository "artifacts\reference-camera"
[IO.Directory]::CreateDirectory($work) | Out-Null
Copy-Item -Path (Join-Path $probe "*") -Destination $work -Recurse -Force
foreach ($file in "Battlescape\Camera.cpp", "Battlescape\Camera.h", "Battlescape\Position.h", "fmath.h") {
    Copy-Item -LiteralPath (Join-Path $reference "src\$file") -Destination (Join-Path $work "stubs\$file") -Force
}
$sdl = Join-Path $reference "deps\include\SDL"
foreach ($value in @($devCommand, $work, $sdl)) {
    if ($value -match '["&|<>^]') {
        throw "Reference capture paths contain a character that is unsafe for cmd.exe."
    }
}
$compile = 'call "{0}" -no_logo -arch=x64 -host_arch=x64 && cd /d "{1}" && cl.exe /nologo /std:c++20 /EHsc /I"stubs" /I"{2}" camera_probe.cpp stubs\Battlescape\Camera.cpp /Fe:camera_probe.exe' -f `
    $devCommand, $work, $sdl
& $env:ComSpec /d /c $compile | Write-Verbose
if ($LASTEXITCODE -ne 0) {
    throw "The C++ camera probe failed to compile."
}
$raw = & (Join-Path $work "camera_probe.exe")
if ($LASTEXITCODE -ne 0) {
    throw "The C++ camera probe failed."
}

$rawPath = Join-Path $work "camera.raw.json"
[IO.File]::WriteAllText($rawPath, ($raw -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
$destination = [IO.Path]::GetFullPath($OutputPath)
& dotnet run --project (Join-Path $repository "tools\Oxce.FixtureTool") --configuration Release --no-restore -- normalize $rawPath $destination
if ($LASTEXITCODE -ne 0) {
    throw "The C++ camera output could not be normalized."
}

Write-Output $destination
