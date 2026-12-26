[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_mission_origin_probe.cpp'))
$start=$mission.IndexOf('std::pair<double, double> pos = getWaypoint(wave, trajectory, 0,')
$end=$mission.IndexOf('Waypoint *wp = new Waypoint();',$start)
if($start -lt 0 -or $end -le $start){throw 'Missing ordinary origin block.'}
$template=$template.Replace('// ORDINARY_ORIGIN',$mission.Substring($start,$end-$start))
$start=$mission.IndexOf('std::pair<double, double> pos;', $mission.IndexOf('else if (_rule.getObjective() == OBJECTIVE_SUPPLY)'))
$end=$mission.IndexOf('Waypoint *wp = new Waypoint();',$start)
if($start -lt 0 -or $end -le $start){throw 'Missing supply origin block.'}
$template=$template.Replace('// SUPPLY_ORIGIN',$mission.Substring($start,$end-$start))
$start=$mission.IndexOf('if (ufoRule == 0 || (wave.objective && !_base))')
$end=$mission.IndexOf('ufo->setMissionInfo(this, &trajectory);',$start)
if($start -lt 0 -or $end -le $start){throw 'Missing supply decision block.'}
$template=$template.Replace('// SUPPLY_DECISION',$mission.Substring($start,$end-$start))
$ufoHeader=Read-ReferenceFile 'src/Savegame/Ufo.h'
if(-not $ufoHeader.Contains('int hunterKillerPercentage = 0')){throw 'Unexpected default UFO hunter percentage.'}
Invoke-ReferenceCapture -Name 'strategic-mission-origin' -Source $template
