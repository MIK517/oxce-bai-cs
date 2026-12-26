[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_alien_base_generation_probe.cpp'))
$template=$template.Replace('// GENERATE_SUPPLY',(Select-ReferenceBlock $geoscape 'void GenerateSupplyMission::operator()'))
$template=$template.Replace('// GENERATE_RACE',(Select-ReferenceBlock $rule 'std::string RuleAlienMission::generateRace('))
$template=$template.Replace('// GENERATE_REGION',(Select-ReferenceBlock $rule 'std::string RuleAlienMission::generateRegion('))
$template=$template.Replace('// SET_REGION',(Select-ReferenceBlock $mission 'void AlienMission::setRegion('))
$template=$template.Replace('// IS_OVER',(Select-ReferenceBlock $mission 'bool AlienMission::isOver() const'))
$start=$geoscape.IndexOf('// check and interrupt alien missions if necessary (based on discovered research)')
$end=$geoscape.IndexOf('// check and self-destruct alien bases if necessary', $start)
if($start -lt 0 -or $end -le $start){throw 'Missing daily mission interruption block.'}
$template=$template.Replace('// INTERRUPT_DAILY',$geoscape.Substring($start,$end-$start))
$start=$mission.IndexOf('_nextWave = 0;', $mission.IndexOf('void AlienMission::start('))
$end=$mission.IndexOf('// Earth-based alien operations', $start)
if($start -lt 0 -or $end -le $start){throw 'Missing initialization block.'}
$template=$template.Replace('// START_TIMER',$mission.Substring($start,$end-$start))
Invoke-ReferenceCapture -Name 'strategic-alien-base-generation' -Source $template
