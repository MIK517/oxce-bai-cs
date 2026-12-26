[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_alien_base_hunt_timer_probe.cpp'))
$weighted=Read-ReferenceFile 'src/Savegame/WeightedOptions.cpp'
$craft=Read-ReferenceFile 'src/Savegame/Craft.cpp'
$deployment=Read-ReferenceFile 'src/Mod/AlienDeployment.cpp'
$template=$template.Replace('// CHOOSE',(Select-ReferenceBlock $weighted 'std::string WeightedOptions::choose() const'))
$template=$template.Replace('// SET',(Select-ReferenceBlock $weighted 'void WeightedOptions::set('))
$template=$template.Replace('// DESTROYED',(Select-ReferenceBlock $craft 'bool Craft::isDestroyed() const'))
$template=$template.Replace('// IGNORED',(Select-ReferenceBlock $craft 'bool Craft::isIgnoredByHK() const'))
$template=$template.Replace('// HUNT_MISSION',(Select-ReferenceBlock $deployment 'std::string AlienDeployment::generateHuntMission('))
$template=$template.Replace('// ACTIVE',(Select-ReferenceBlock $geoscape 'const std::vector<Craft*>* GeoscapeState::updateActiveCrafts()'))
$template=$template.Replace('// HUNTING',(Select-ReferenceBlock $geoscape 'void GeoscapeState::baseHunting()'))
Invoke-ReferenceCapture -Name 'strategic-alien-base-hunt-timer' -Source $template
