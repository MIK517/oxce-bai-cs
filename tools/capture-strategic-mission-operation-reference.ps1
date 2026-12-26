[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_mission_operation_probe.cpp'))
$start=$mission.IndexOf('void AlienMission::start(')
$end=$mission.IndexOf('// 3. spawn a new base', $start)
if($start -lt 0 -or $end -le $start){throw 'Missing operation initialization block.'}
# Preserve all timer, candidate collection, selection and abort statements. The
# deferred new-base creation branch is an explicit sentinel beyond this capture.
$body=$mission.Substring($start,$end-$start)+"throw Exception(`"new-base boundary`");`n}`n}`n}`n}"
$template=$template.Replace('// START',$body)
Invoke-ReferenceCapture -Name 'strategic-mission-operation' -Source $template
