[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_objective_base_spawn_probe.cpp'))
$body=Select-ReferenceBlock $mission 'if (_rule.getObjective() == OBJECTIVE_BASE && _nextWave == _rule.getWaveCount() && !wave.objectiveOnTheLandingSite)'
$template=$template.Replace('// OBJECTIVE',$body)
$template=$template.Replace('// LANDING',(Select-ReferenceBlock $mission 'if (_rule.getObjective() == OBJECTIVE_BASE && wave.objectiveOnTheLandingSite && trajectory.getZone(curWaypoint)'))
$template=$template.Replace('// CHOOSE' ,(Select-ReferenceBlock $mission 'AlienDeployment *AlienMission::chooseAlienBaseType('))
$texture=Read-ReferenceFile 'src/Mod/Texture.cpp'
$template=$template.Replace('// TEXTURE',(Select-ReferenceBlock $texture 'std::string Texture::getRandomDeployment('))
$template=$template.Replace('// REVEAL',(Select-ReferenceBlock $geoscape 'if (abCount < _game->getSavedGame()->getAlienBases()->size())'))
Invoke-ReferenceCapture -Name 'strategic-objective-base-spawn' -Source $template
