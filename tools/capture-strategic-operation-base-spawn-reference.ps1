[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_operation_base_spawn_probe.cpp'))
$body=Select-ReferenceBlock $mission 'void AlienMission::start('
$template=$template.Replace('// START',$body)
Invoke-ReferenceCapture -Name 'strategic-operation-base-spawn' -Source $template
