# Phase 8 branch 3 S11, S13, S14, S15, S16, S18: the reference's own Map::drawTerrain, UnitSprite, ItemSprite and BattlescapeState's panel over the active-battle saves of the private corpus.
# Links fixtures/reference-probes/battle/battle_map_probe.cpp with the reference's objects, which tools/capture-battle-oracle-reference.ps1 -BuildOnly compiles out of tree into
# artifacts/reference-battle-oracle/, and runs it on each save with the scenario file that the battle oracle's capture wrote for it. The expected files and their manifests go under
# fixtures/private/ (the mods and the saves are not redistributable); the reference tree is not written.
[CmdletBinding()]
param(
    [string]$ReferenceRoot = 'D:\Development\Projects\CPP\oxce-bai',
    [string]$Installation,
    # A regular expression on the save's name, as battle-map-<name> has it: captures only the matching saves.
    [string]$Only = '',
    # A folder for the pixels of each draw, to compare with the port's by hand; no expected file is written then.
    [string]$Dump = '')
$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$reference = (Resolve-Path -LiteralPath $ReferenceRoot).Path
$commit = (& git -c "safe.directory=$reference" -C $reference rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $commit -ne '4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15') { throw 'Unexpected reference revision.' }
if (-not $Installation) { $Installation = Join-Path $repository 'artifacts/private-install' }
$Installation = (Resolve-Path -LiteralPath $Installation).Path
$work = Join-Path $repository 'artifacts/reference-battle-oracle'
$stampPath = Join-Path $work 'build.stamp'
if (-not [IO.File]::Exists($stampPath) -or -not [IO.File]::ReadAllText($stampPath).StartsWith($commit)) { throw 'Compile the reference first: tools/capture-battle-oracle-reference.ps1 -BuildOnly' }
# The commit's line is followed by the flags of the build.
$flags = @(([IO.File]::ReadAllText($stampPath).Split("`n")[1]) -split ' (?=/)' | Where-Object { $_ -ne '/c' })

$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$devCommand = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find Common7\Tools\VsDevCmd.bat
if (-not $devCommand) { throw 'Visual Studio C++ tools not found.' }
$probe = Join-Path $repository 'fixtures/reference-probes/battle/battle_map_probe.cpp'
$exe = Join-Path $work 'battle_map_probe.exe'
$response = Join-Path $work 'link-map.rsp'
$objects = @(Get-ChildItem -LiteralPath (Join-Path $work 'obj') -Filter *.obj -Recurse | Sort-Object FullName | ForEach-Object { '"' + $_.FullName + '"' })
if ($objects.Count -lt 300) { throw "Unexpected count of reference objects ($($objects.Count))." }
[IO.File]::WriteAllLines($response, $flags + "/I$reference\src" + ('"' + $probe + '"') + "/Fo$work\battle_map_probe.obj" + "/Fe$exe" + $objects)
foreach ($value in @($devCommand, $work, $response)) { if ($value -match '["&|<>^]') { throw 'Unsafe cmd.exe path.' } }
$libraries = 'SDL_image.lib SDL_mixer.lib SDL_gfx.lib SDLmain.lib SDL.lib opengl32.lib shell32.lib user32.lib advapi32.lib ole32.lib'
& $env:ComSpec /d /c ('call "{0}" -no_logo -arch=x64 -host_arch=x64 && cd /d "{1}" && cl.exe @"{2}" /link /LIBPATH:"{3}\deps\lib\x64" /SUBSYSTEM:CONSOLE {4}' -f $devCommand, $work, $response, $reference, $libraries) | Write-Host
if ($LASTEXITCODE -ne 0) { throw 'Probe link failed.' }

$expectedRoot = Join-Path $repository 'fixtures/private/expected/battle-map'
$manifestRoot = Join-Path $repository 'fixtures/private/manifests'
[IO.Directory]::CreateDirectory($expectedRoot) | Out-Null
function Get-FileEntry([string]$Path) {
    return [ordered]@{ path = [IO.Path]::GetRelativePath($repository, $Path).Replace('\', '/'); size = (Get-Item -LiteralPath $Path).Length
        sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
}
$saves = Join-Path $repository 'fixtures/private/saves'
$files = @(Get-ChildItem -LiteralPath $saves -Recurse -File | Where-Object { $_.Directory.Name -eq 'battlescape' -and $_.Extension -in '.sav', '.asav' } | Sort-Object { $_.FullName.Replace('\', '/') })
if ($files.Count -ne 8) { throw 'Expected eight active-battle saves.' }
$env:PATH = "$work;$env:PATH"
foreach ($file in $files) {
    $relative = [IO.Path]::GetRelativePath($saves, $file.FullName).Replace('\', '/')
    $name = ($relative -replace '/battlescape/', '-' -replace '[^A-Za-z0-9]+', '-').Trim('-').ToLowerInvariant()
    # A unit of this save panics when it loads, and flees at random.
    if ($name -eq 'vanilla-ufo-autobattle-asav') { continue }
    if ($Only -and $name -notmatch $Only) { continue }
    $scenario = Join-Path $repository "fixtures/private/scenarios/battle-oracle-$name.scenario"
    if (-not [IO.File]::Exists($scenario)) { throw "No scenario for ${name}: run tools/capture-battle-oracle-reference.ps1." }
    $master = ([IO.File]::ReadAllLines($scenario) | Where-Object { $_.StartsWith('master ') }).Substring(7)
    $user = Join-Path ([IO.Path]::GetTempPath()) ("oxce-battle-map-" + [Guid]::NewGuid().ToString('N'))
    try {
        [IO.Directory]::CreateDirectory((Join-Path $user $master)) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $user "$master/$name.sav")
        New-Item -ItemType Junction -Path (Join-Path $user 'mods') -Target (Join-Path $Installation 'user/mods') | Out-Null
        $actual = Join-Path $user 'map.json'
        if ($Dump) { $env:ORACLE_MAP_DUMP = (Resolve-Path -LiteralPath $Dump).Path }
        & $exe -scenario $scenario -output $actual -data $Installation -user $user 2>&1 | Where-Object { $_ -notmatch '^\[' } | ForEach-Object { Write-Host $_ }
        if ($LASTEXITCODE -ne 0) { throw "The probe failed on $relative." }
        if ($Dump) { continue }
        $expected = Join-Path $expectedRoot "$name.expected.json"
        [IO.File]::WriteAllText($expected, [IO.File]::ReadAllText($actual), [Text.UTF8Encoding]::new($false))
    }
    finally {
        $env:ORACLE_MAP_DUMP = $null
        # The junction goes first, so that the installation's mods stay.
        if ([IO.Directory]::Exists($user)) { (Get-Item -LiteralPath (Join-Path $user 'mods') -ErrorAction SilentlyContinue)?.Delete(); Remove-Item -LiteralPath $user -Recurse -Force }
    }
    $inputs = @($file.FullName, $scenario, $probe, (Join-Path $repository 'fixtures/reference-probes/battle/battle_oracle_probe.cpp'), $PSCommandPath, (Join-Path $Installation '.oxce-private-install-manifest.json'))
    $manifest = [ordered]@{
        schemaVersion = 1
        id = "battle-map-$name"
        description = "Hashes of the indexed pixels that the reference's Map::drawTerrain draws of $relative at 48 random places, sizes, levels, cursors, fogs and steps of the animation, 96 times around a unit between two tiles, around items on forgotten floors, and 160 times with a cursor that aims or a path that is previewed, and of single units, items and armors in random poses."
        reference = [ordered]@{ kind = 'cpp-reference'; repository = 'oxce-bai'; commit = $commit
            buildOptions = [ordered]@{ harness = 'fixtures/reference-probes/battle/battle_map_probe.cpp'; capture = 'tools/capture-battle-map-reference.ps1'
                compiler = 'MSVC x64 /std:c++17 /O2, every source of src/CMakeLists.txt but main.cpp, SDL dummy video and audio drivers' } }
        inputs = @($inputs | ForEach-Object { Get-FileEntry $_ })
        normalization = @('compact-json')
        expected = [IO.Path]::GetRelativePath($repository, $expected).Replace('\', '/')
    }
    [IO.File]::WriteAllText((Join-Path $manifestRoot "battle-map-$name.json"), ($manifest | ConvertTo-Json -Depth 8) + "`n", [Text.UTF8Encoding]::new($false))
    Write-Output $expected
}
