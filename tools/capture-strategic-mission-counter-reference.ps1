[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_mission_counter_probe.cpp'))
$start=$mission.IndexOf('int waveNumber = ufo.getMissionWaveNumber()', [StringComparison]::Ordinal)
$end=$mission.IndexOf('const MissionWave &wave', $start, [StringComparison]::Ordinal)
if($start -lt 0 -or $end -le $start){throw 'Missing legacy wave inference.'}
$template=$template.Replace('// INFER',$mission.Substring($start,$end-$start))
Invoke-ReferenceCapture -Name 'strategic-mission-counter' -Source $template
