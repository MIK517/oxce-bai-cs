# Writes what AdlibPlayerTests compares with (fixtures/expected/audio/adlib-player.expected.json, manifest adlib-player) from
# the reference's own adlplayer.cpp and fmopl.cpp (Phase 8 branch 5 S10). With -CatPath the tracks are those of a CAT file of
# the original game, whose hashes PrivateAdlibCorpusTests holds.
[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $CatPath,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-adlib-player\adlib-player.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
# The reference's files include others by relative paths, so they are compiled from a copy beside the stub.
$work = Join-Path $repository "artifacts\reference-adlib-player"
[IO.Directory]::CreateDirectory((Join-Path $work 'stubs\Engine\Adlib')) | Out-Null
Copy-Item -Path (Join-Path $repository "fixtures\reference-probes\opl\*") -Destination $work -Recurse -Force
foreach ($file in "fmopl.cpp", "fmopl.h", "adlplayer.cpp", "adlplayer.h") {
    Copy-Item -LiteralPath (Join-Path $reference "src\Engine\Adlib\$file") -Destination (Join-Path $work "stubs\Engine\Adlib\$file") -Force
}
$arguments = if ($CatPath) { @((Resolve-Path -LiteralPath $CatPath).Path) } else { @() }
Invoke-ReferenceCapture -Name 'adlib-player' -Probe 'artifacts/reference-adlib-player/adlib_player_probe.cpp' -Include 'stubs' -Options '/O2' -Arguments $arguments -OutputPath $OutputPath -Normalize
