# Phase 7 branch 8 S19a to S19g: the reference battle oracle (the battle record, the legal actions, the field of view, the transitions and, for each save, the abort and the forced win through the debriefing).
# Builds the pinned reference out of tree (every source of its build list but main.cpp, with its own deps/ and libs/) into
# artifacts/reference-battle-oracle/, links fixtures/reference-probes/battle/battle_oracle_probe.cpp (the headless harness) and runs it on each
# active-battle save of the private corpus with a temporary user folder. The oracles and their manifests go under fixtures/private/ (the mods
# and saves are not redistributable); the reference tree is not written. Object files are reused while the commit and the flags match.
[CmdletBinding()]
param(
    [string]$ReferenceRoot = 'D:\Development\Projects\CPP\oxce-bai',
    [string]$Installation,
    [switch]$BuildOnly,
    # A regular expression on the save's oracle name (the part after `battle-oracle-`): captures only the matching saves.
    [string]$Only = '')
$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$reference = (Resolve-Path -LiteralPath $ReferenceRoot).Path
$commit = (& git -c "safe.directory=$reference" -C $reference rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $commit -ne '4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15') { throw 'Unexpected reference revision.' }
if (-not $Installation) { $Installation = Join-Path $repository 'artifacts/private-install' }
$Installation = (Resolve-Path -LiteralPath $Installation).Path
$work = Join-Path $repository 'artifacts/reference-battle-oracle'
$objects = Join-Path $work 'obj'
[IO.Directory]::CreateDirectory($objects) | Out-Null

# The build: the flags of OpenXcom.2010.vcxproj's release configuration (C++17, /utf-8 /bigobj, the deps' include folders and rapidyaml).
$flags = @('/nologo', '/c', '/std:c++17', '/EHsc', '/utf-8', '/bigobj', '/O2', '/MD', '/W0', '/DWIN32', '/D_CRT_SECURE_NO_DEPRECATE',
    '/D_SCL_SECURE_NO_WARNINGS', '/DNDEBUG', '/D_CONSOLE', "/I$reference\deps\include", "/I$reference\deps\include\SDL", "/I$reference\libs\rapidyaml",
    "/I$work")
$stamp = "$commit`n$($flags -join ' ')"
$stampPath = Join-Path $work 'build.stamp'
if (-not [IO.File]::Exists($stampPath) -or [IO.File]::ReadAllText($stampPath) -ne $stamp) {
    Get-ChildItem -LiteralPath $objects -Filter *.obj -Recurse | Remove-Item -Force
    [IO.File]::WriteAllText($stampPath, $stamp)
}
# git_version.h is configured by CMake; the harness does not need its value.
[IO.File]::WriteAllText((Join-Path $work 'git_version.h'), "#ifndef GIT_VERSION_H`n#define GIT_VERSION_H`n#define OPENXCOM_VERSION_GIT `"`"`n#endif`n")

$cmake = [IO.File]::ReadAllLines((Join-Path $reference 'src/CMakeLists.txt'))
$sources = @($cmake | ForEach-Object { if ($_ -match '^\s+(\S+\.(cpp|c))\s*$') { $Matches[1] } } | Where-Object { $_ -ne 'main.cpp' } | Sort-Object -Unique)
if ($sources.Count -lt 300) { throw "Unexpected source list ($($sources.Count))." }
$stale = @()
# One object folder per source folder: base names alone collide on a case-insensitive file system (Savegame/Node.cpp and rapidyaml's node.cpp).
function Get-ObjectFolder([string]$Source) { return Join-Path $objects ((Split-Path $Source -Parent) -replace '^(\.\./)+', '' -replace '[/\\]', '_') }
foreach ($source in $sources) {
    $path = [IO.Path]::GetFullPath((Join-Path (Join-Path $reference 'src') $source))
    $object = Join-Path (Get-ObjectFolder $source) ([IO.Path]::GetFileNameWithoutExtension($path) + '.obj')
    if (-not [IO.File]::Exists($object) -or [IO.File]::GetLastWriteTimeUtc($object) -lt [IO.File]::GetLastWriteTimeUtc($path)) { $stale += [pscustomobject]@{ Source = $source; Path = $path } }
}

$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$devCommand = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find Common7\Tools\VsDevCmd.bat
if (-not $devCommand) { throw 'Visual Studio C++ tools not found.' }
function Invoke-Cl([string]$ResponseFile, [string]$Description, [string]$Suffix = '') {
    foreach ($value in @($devCommand, $work, $ResponseFile)) { if ($value -match '["&|<>^]') { throw 'Unsafe cmd.exe path.' } }
    $command = 'call "{0}" -no_logo -arch=x64 -host_arch=x64 && cd /d "{1}" && cl.exe @"{2}" {3}' -f $devCommand, $work, $ResponseFile, $Suffix
    & $env:ComSpec /d /c $command | Where-Object { $_ -notmatch '^(\S+\.(cpp|c))$' } | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw "$Description failed." }
}
if ($stale.Count -gt 0) {
    Write-Output "Compiling $($stale.Count) of $($sources.Count) reference sources."
    $response = Join-Path $work 'compile.rsp'
    foreach ($group in $stale | Group-Object { Get-ObjectFolder $_.Source }) {
        [IO.Directory]::CreateDirectory($group.Name) | Out-Null
        $lines = @($flags + '/MP' + "/Fo$($group.Name)\")
        $lines += $group.Group | ForEach-Object { '"' + $_.Path + '"' }
        [IO.File]::WriteAllLines($response, $lines)
        Invoke-Cl $response 'Reference compilation'
    }
}

$probe = Join-Path $repository 'fixtures/reference-probes/battle/battle_oracle_probe.cpp'
$exe = Join-Path $work 'battle_oracle_probe.exe'
$linkResponse = Join-Path $work 'link.rsp'
$lines = @($flags | Where-Object { $_ -ne '/c' })
$lines += '/MP1'
$lines += "/I$reference\src"
$lines += ('"' + $probe + '"')
$lines += "/Fo$work\battle_oracle_probe.obj"
$lines += "/Fe$exe"
$lines += (Get-ChildItem -LiteralPath $objects -Filter *.obj -Recurse | Sort-Object FullName | ForEach-Object { '"' + $_.FullName + '"' })
[IO.File]::WriteAllLines($linkResponse, $lines)
$libraries = 'SDL_image.lib SDL_mixer.lib SDL_gfx.lib SDLmain.lib SDL.lib opengl32.lib shell32.lib user32.lib advapi32.lib ole32.lib'
Invoke-Cl $linkResponse 'Harness link' "/link /LIBPATH:`"$reference\deps\lib\x64`" /SUBSYSTEM:CONSOLE $libraries"
Get-ChildItem -LiteralPath "$reference\deps\lib\x64" -Filter *.dll | Copy-Item -Destination $work -Force
if ($BuildOnly) { Write-Output $exe; return }

# The corpus: the eight active-battle saves and the thirteen deployments' saves the port generated (S19e: PrivateBattleDeploymentSaveTests; the family's master and add-on mods are the save header's `mods`).
$saves = Join-Path $repository 'fixtures/private/saves'
$overrides = @('battleXcomSpeed: 1', 'battleAlienSpeed: 1', 'skipNextTurnScreen: true', 'displayWidth: 640', 'displayHeight: 400', 'geoscapeScale: 0', 'battlescapeScale: 0', 'battleAutoEnd: false')
$overrideKeys = @($overrides | ForEach-Object { $_.Split(':')[0] }) + 'oxceRecommendedOptionsWereSet'
$expectedRoot = Join-Path $repository 'fixtures/private/expected/battle-oracle'
$scenarioRoot = Join-Path $repository 'fixtures/private/scenarios'
$manifestRoot = Join-Path $repository 'fixtures/private/manifests'
foreach ($folder in @($expectedRoot, $scenarioRoot, $manifestRoot)) { [IO.Directory]::CreateDirectory($folder) | Out-Null }
function Get-FileEntry([string]$Path) {
    $relative = [IO.Path]::GetRelativePath($repository, $Path).Replace('\', '/')
    $stream = [IO.File]::OpenRead($Path)
    try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant() } finally { $stream.Dispose() }
    return [ordered]@{ path = $relative; size = (Get-Item -LiteralPath $Path).Length; sha256 = $hash }
}
function Find-ModMetadata([string]$Id) {
    foreach ($candidate in @("standard/$Id", "user/mods/$Id")) {
        $path = Join-Path $Installation "$candidate/metadata.yml"
        if ([IO.File]::Exists($path) -and (Select-String -LiteralPath $path -Pattern "^id: ['`"]?$([regex]::Escape($Id))['`"]?\s*$" -Quiet)) { return $path }
    }
    foreach ($folder in Get-ChildItem -LiteralPath (Join-Path $Installation 'user/mods') -Directory) {
        $path = Join-Path $folder.FullName 'metadata.yml'
        if ([IO.File]::Exists($path) -and (Select-String -LiteralPath $path -Pattern "^id: ['`"]?$([regex]::Escape($Id))['`"]?\s*$" -Quiet)) { return $path }
    }
    throw "Mod $Id is not in the installation."
}
$files = Get-ChildItem -LiteralPath $saves -Recurse -File | Where-Object { $_.Directory.Name -in 'battlescape', 'deployments', 'generation' -and $_.Extension -in '.sav', '.asav' } |
    Sort-Object { $_.FullName.Replace('\', '/') }
if (@($files | Where-Object { $_.Directory.Name -eq 'battlescape' }).Count -ne 8) { throw 'Expected eight active-battle saves.' }
if (@($files | Where-Object { $_.Directory.Name -eq 'deployments' }).Count -ne 13) { throw 'Expected thirteen deployment saves (run PrivateBattleDeploymentSaveTests with OXCE_WRITE_DEPLOYMENT_SAVES=1).' }
if (@($files | Where-Object { $_.Directory.Name -eq 'generation' }).Count -ne 14) { throw 'Expected fourteen generation saves (run PrivateBattleDeploymentSaveTests with OXCE_WRITE_DEPLOYMENT_SAVES=1).' }
foreach ($file in $files | Where-Object { $_.Directory.Name -eq 'generation' }) { if (-not [IO.File]::Exists("$($file.FullName).generate")) { throw "$($file.Name) has no .generate request." } }
foreach ($file in $files) {
    $relative = [IO.Path]::GetRelativePath($saves, $file.FullName).Replace('\', '/')
    $name = ($relative -replace '/(battlescape|deployments)/', '-' -replace '/generation/', '-generation-' -replace '[^A-Za-z0-9]+', '-').Trim('-').ToLowerInvariant()
    if ($Only -and $name -notmatch $Only) { continue }
    $deployment = $file.Directory.Name -eq 'deployments'
    $generation = $file.Directory.Name -eq 'generation'
    $text = [IO.File]::ReadAllLines($file.FullName)
    $modsAt = [Array]::IndexOf($text, 'mods:')
    # Assumption: a save lists a mod as `  - id ver: ...` with no space in the id, and its options snapshot as flat one-line `  key: value` scalars (true of the
    # eight corpus saves: 374 one-line options each); the test reads the snapshot the same way.
    $mods = @()
    for ($i = $modsAt + 1; $i -lt $text.Length -and $text[$i] -match '^  - [''"]?([^'' "]+) ver:'; $i++) { $mods += $Matches[1] }
    if ($mods.Count -lt 1) { throw "No mods in $relative." }
    $optionsAt = [Array]::IndexOf($text, 'options:')
    if ($optionsAt -lt 0) { throw "No options snapshot in $relative." }
    $options = @()
    for ($i = $optionsAt + 1; $i -lt $text.Length -and $text[$i].StartsWith('  '); $i++) {
        $line = $text[$i].Substring(2)
        if ($overrideKeys -notcontains $line.Split(':')[0]) { $options += $line }
    }
    # battleAutoEnd is overridden off on both sides (the save's own value is not played), and on for the two auto-end outcomes (S19j) alone, where the harness kills a whole side on the player's turn and autoEndBattle ends the mission.
    # Both sides play with the save's options (the reference never reads a save's `options` node), the recommended options already applied,
    # and the harness's own presentation overrides, which the port does not read.
    $scenario = @("master $($mods[0])")
    foreach ($mod in $mods | Select-Object -Skip 1) { $scenario += "mod $mod" }
    $scenario += "save $name.sav"
    $scenario += $options | ForEach-Object { "option $_" }
    $scenario += 'option oxceRecommendedOptionsWereSet: true'
    $scenario += $overrides | ForEach-Object { "override $_" }
    # The oracle of each save, then its outcomes (S19d: the abort and the forced win, each a process of its own, as the outcome destroys the battle).
    foreach ($kind in $(if ($generation) { @('') } elseif ($deployment) { @('', 'abort', 'win') } else { @('', 'abort', 'win', 'autowin', 'autoloss') })) {
    $oracleName = if ($kind) { "battle-debrief-$name-$kind" } else { "battle-oracle-$name" }
    $expectedName = if ($kind) { "$name-$kind" } else { $name }
    $variant = @($scenario | ForEach-Object { if ($kind -like 'auto*' -and $_ -eq 'override battleAutoEnd: false') { 'override battleAutoEnd: true' } else { $_ } })
    if ($kind) { $variant += "outcome $kind" }
    # The generation entry (S19e2): the request's words, which the harness runs the generator with.
    elseif ($generation) { $variant += "generate $([IO.File]::ReadAllText("$($file.FullName).generate").Trim())" }
    # The transitions (S19c): the deterministic commands of the player's turn, which the harness chooses the units of by rule and the port repeats.
    else { $variant += @('prime', 'kneel', 'turn', 'walk', 'door', 'updown', 'reserve', 'kneelreserve', 'endturn') | ForEach-Object { "step $_" } }
    $scenarioPath = Join-Path $scenarioRoot "$oracleName.scenario"
    [IO.File]::WriteAllText($scenarioPath, ($variant -join "`n") + "`n", [Text.UTF8Encoding]::new($false))

    $user = Join-Path ([IO.Path]::GetTempPath()) ("oxce-battle-oracle-" + [Guid]::NewGuid().ToString('N'))
    try {
        [IO.Directory]::CreateDirectory((Join-Path $user $mods[0])) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $user "$($mods[0])/$name.sav")
        New-Item -ItemType Junction -Path (Join-Path $user 'mods') -Target (Join-Path $Installation 'user/mods') | Out-Null
        $actual = Join-Path $user 'oracle.json'
        $env:PATH = "$work;$env:PATH"
        & $exe -scenario $scenarioPath -output $actual -data $Installation -user $user 2>&1 | Where-Object { $_ -notmatch '^\[' } | ForEach-Object { Write-Host $_ }
        if ($LASTEXITCODE -ne 0) { throw "The harness failed on $relative." }
        $expected = Join-Path $expectedRoot "$expectedName.expected.json"
        [IO.File]::WriteAllText($expected, [IO.File]::ReadAllText($actual), [Text.UTF8Encoding]::new($false))
    }
    finally {
        if ([IO.Directory]::Exists($user)) { (Get-Item -LiteralPath (Join-Path $user 'mods') -ErrorAction SilentlyContinue)?.Delete(); Remove-Item -LiteralPath $user -Recurse -Force }
    }
    # The staged installation's content manifest lists the SHA-256 of every file the mods and the owned data hold (tools/stage-private-install.ps1;
    # TestFixtures.RequirePrivateInstallation checks the tree against it), so pinning it pins the rulesets, maps and data both sides load.
    $inputs = @($file.FullName) + @($(if ($generation) { "$($file.FullName).generate" })) + @($scenarioPath, $probe, $PSCommandPath, (Join-Path $Installation '.oxce-private-install-manifest.json')) + @($mods | ForEach-Object { Find-ModMetadata $_ })
    $manifest = [ordered]@{
        schemaVersion = 1
        id = $oracleName
        description = $(if ($generation) { "The reference's generation of the battle of $relative (S19e2: the campaign save the port wrote when its request was raised, the request's words in the scenario's generate line, RNG::setSeed, then ConfirmLandingState::btnYesClick's or GeoscapeState::handleBaseDefense's generator run): the battle record and the save as generated, before the briefing, from a build of the pinned reference with a headless harness." } elseif ($kind) { "The reference's debriefing of $relative after the $kind (the save as loaded with its own options and the first think's panics handled; the abort: the battle aborted and finished with the units in the exit; the win: every hostile unit in play killed by the player and the player's end of the turn; the autowin and the autoloss, with battleAutoEnd on: every hostile unit, or every unit of the player's faction, in play killed on the player's turn, which autoEndBattle ends): the report's rows, the mission statistics entry, the names of the soldiers whose statistics grew, the recovered and missing items, the containment states and the commended soldiers, and, after the OK button, the funds, the states it pushed, the stores and soldiers of each base, the memorial, the regions' and countries' activity and the soldiers' missions and kills, from a build of the pinned reference with a headless harness." } else {
        "The reference's battle record of $relative as loaded with its own options (the first think's panics handled, the battleAutoEnd override): turn, side, selection, every unit and item, the units each unit sees and the player's discovered tile parts, and the legal actions of each player unit (the panel's buttons, the reachable tiles with their costs, the previewed paths, the action and skill menus, and for the classic accuracy the cursor's aim of each shot and throw at five targets), the field of view of every unit (the visibility cache, the tiles each unit sees, the same view from three tiles of its reach), and the transitions of the scenario's steps (priming, kneel, turn, walk, up or down, the aimed and kneel reserves, the end of the turn through the hostile turn), from a build of the pinned reference with a headless harness." })
        reference = [ordered]@{ kind = 'cpp-reference'; repository = 'oxce-bai'; commit = $commit
            buildOptions = [ordered]@{ harness = 'fixtures/reference-probes/battle/battle_oracle_probe.cpp'; capture = 'tools/capture-battle-oracle-reference.ps1'
                compiler = 'MSVC x64 /std:c++17 /O2, every source of src/CMakeLists.txt but main.cpp, SDL dummy video and audio drivers' } }
        inputs = @($inputs | ForEach-Object { Get-FileEntry $_ })
        normalization = @('compact-json')
        expected = [IO.Path]::GetRelativePath($repository, $expected).Replace('\', '/')
    }
    $json = ($manifest | ConvertTo-Json -Depth 8) + "`n"
    [IO.File]::WriteAllText((Join-Path $manifestRoot "$oracleName.json"), $json, [Text.UTF8Encoding]::new($false))
    Write-Output $expected
    }
}
