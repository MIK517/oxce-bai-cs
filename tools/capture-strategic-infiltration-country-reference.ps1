[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_infiltration_country_probe.cpp'))
$body=Select-ReferenceBlock $mission 'if (_rule.getObjective() == OBJECTIVE_INFILTRATION && _nextWave == _rule.getWaveCount())'
$template=$template.Replace('// INFILTRATION',$body)
$template=$template.Replace('// CHOOSE' ,(Select-ReferenceBlock $mission 'AlienDeployment *AlienMission::chooseAlienBaseType('))
$texture=Read-ReferenceFile 'src/Mod/Texture.cpp'
$template=$template.Replace('// TEXTURE',(Select-ReferenceBlock $texture 'std::string Texture::getRandomDeployment('))
Invoke-ReferenceCapture -Name 'strategic-infiltration-country' -Source $template
