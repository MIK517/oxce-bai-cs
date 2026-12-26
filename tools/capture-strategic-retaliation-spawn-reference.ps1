[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_retaliation_spawn_probe.cpp'))
$template=$template.Replace('// SPAWN',(Select-ReferenceBlock $mission 'if (_rule.getObjective() == OBJECTIVE_RETALIATION || _rule.getObjective() == OBJECTIVE_INSTANT_RETALIATION)'))
$template=$template.Replace('// SELECT',(Select-ReferenceBlock $mission 'Base* AlienMission::selectXcomBase('))
Invoke-ReferenceCapture -Name 'strategic-retaliation-spawn' -Source $template
