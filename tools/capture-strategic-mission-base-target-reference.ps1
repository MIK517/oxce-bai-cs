[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_mission_base_target_probe.cpp'))
$template=$template.Replace('// BASE_TARGET',(Select-ReferenceBlock $geoscape 'else if (RNG::percent(command->getTargetBaseOdds()))'))
Invoke-ReferenceCapture -Name 'strategic-mission-base-target' -Source $template
