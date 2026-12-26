[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$mission=Read-ReferenceFile 'src/Savegame/AlienMission.cpp'
$rule=Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_alien_base_hunt_generation_probe.cpp'))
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
$start=$mission.IndexOf('_nextWave = 0;', $mission.IndexOf('void AlienMission::start('))
$end=$mission.IndexOf('// Earth-based alien operations', $start)
if($start -lt 0 -or $end -le $start){throw 'Missing start timer.'}
$template=$template.Replace('// START_TIMER',$mission.Substring($start,$end-$start))
$start=$mission.IndexOf('if (_nextWave >= _rule.getWaveCount())', $mission.IndexOf('void AlienMission::think('))
$end=$mission.IndexOf('const MissionWave &wave',$start)
if($start -lt 0 -or $end -le $start){throw 'Missing think countdown.'}
$template=$template.Replace('// THINK_COUNTDOWN',$mission.Substring($start,$end-$start))
$think=Select-ReferenceBlock $mission 'void AlienMission::think('
$counterStart=$think.IndexOf('++_nextUfoCounter;')
$counterEnd=$think.IndexOf('if (_rule.getObjective() == OBJECTIVE_INFILTRATION')
$timerStart=$think.LastIndexOf('if (_nextWave != _rule.getWaveCount())')
if($counterStart -lt 0 -or $counterEnd -le $counterStart -or $timerStart -lt 0){throw 'Missing no-object counters.'}
$template=$template.Replace('// THINK_COUNTERS',$think.Substring($counterStart,$counterEnd-$counterStart))
$template=$template.Replace('// THINK_NEXT_TIMER',$think.Substring($timerStart).TrimEnd().TrimEnd('}'))
Invoke-ReferenceCapture -Name 'strategic-alien-base-hunt-generation' -Source $template
