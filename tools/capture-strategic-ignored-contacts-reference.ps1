[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_ignored_contacts_probe.cpp'))
$template = $template.Replace('// ADD_IGNORE', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'void SavedGame::addUfoToIgnoreList('))
$template = $template.Replace('// HAS_IGNORE', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool SavedGame::isUfoOnIgnoreList('))
$detect = Read-ReferenceBlock 'src/Geoscape/GeoscapeState.cpp' 'void GeoscapeState::ufoDetection('
$start=$detect.IndexOf('if (!_game->getSavedGame()->isUfoOnIgnoreList(')
$end=$detect.IndexOf('{',$start)
if($start -lt 0 -or $end -le $start){throw 'Missing alert condition.'}
$template = $template.Replace('// ALERT_CONDITION', $detect.Substring($start,$end-$start)+'return true;')
$source=Read-ReferenceFile 'src/Savegame/SavedGame.cpp'
if([regex]::Matches($source,'_ignoredUfos').Count -ne 3){throw 'Reinspect ignore-set persistence; reference source changed.'}
Invoke-ReferenceCapture -Name 'strategic-ignored-contacts' -Source $template
