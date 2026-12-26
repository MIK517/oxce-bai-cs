[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_alien_base_cleanup_probe.cpp'))
$template = $template.Replace('// TARGET_DESTRUCTOR', (Read-ReferenceBlock 'src/Savegame/Target.cpp' 'Target::~Target()'))
$template = $template.Replace('// CANCEL_PACT', (Read-ReferenceBlock 'src/Savegame/Country.cpp' 'void Country::setCancelPact()'))
$template = $template.Replace('// CLEAR_LINKS', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'void SavedGame::clearLinksForAlienBase('))
$source = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$start = $source.IndexOf('// check and self-destruct alien bases if necessary')
$end = $source.IndexOf('// handle regional and country points for alien bases', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Missing base self-destruction block.' }
$template = $template.Replace('// SELF_DESTRUCT', $source.Substring($start, $end - $start))
Invoke-ReferenceCapture -Name 'strategic-alien-base-cleanup' -Source $template
