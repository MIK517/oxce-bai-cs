[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_mission_strategy_probe.cpp'))
$weighted=Read-ReferenceFile 'src/Savegame/WeightedOptions.cpp'
$strategy=Read-ReferenceFile 'src/Savegame/AlienStrategy.cpp'
$template=$template.Replace('// CHOOSE',(Select-ReferenceBlock $weighted 'std::string WeightedOptions::choose() const'))
$template=$template.Replace('// SET',(Select-ReferenceBlock $weighted 'void WeightedOptions::set('))
$template=$template.Replace('// INIT',(Select-ReferenceBlock $strategy 'void AlienStrategy::init('))
$template=$template.Replace('// REGION',(Select-ReferenceBlock $strategy 'std::string AlienStrategy::chooseRandomRegion('))
$template=$template.Replace('// MISSION',(Select-ReferenceBlock $strategy 'std::string AlienStrategy::chooseRandomMission('))
$template=$template.Replace('// REMOVE',(Select-ReferenceBlock $strategy 'bool AlienStrategy::removeMission('))
Invoke-ReferenceCapture -Name 'strategic-mission-strategy' -Source $template
