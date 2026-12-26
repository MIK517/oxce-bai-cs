[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_infiltration_repeat_probe.cpp'))
$think = Read-ReferenceBlock 'src/Savegame/AlienMission.cpp' 'void AlienMission::think('
$start = $think.IndexOf('if (_nextWave >= _rule.getWaveCount())', [StringComparison]::Ordinal)
$end = $think.IndexOf('const MissionWave &wave', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -lt 0) { throw 'Missing countdown block.' }
$template = $template.Replace('// COUNTDOWN', $think.Substring($start, $end - $start))
$start = $think.IndexOf('++_nextUfoCounter;', [StringComparison]::Ordinal)
$end = $think.IndexOf('if (_rule.getObjective() == OBJECTIVE_INFILTRATION', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -lt 0) { throw 'Missing wave counter block.' }
$template = $template.Replace('// COUNTERS', $think.Substring($start, $end - $start))
$start = $think.IndexOf('if (_nextWave != _rule.getWaveCount())', [StringComparison]::Ordinal)
$end = $think.LastIndexOf('}')
if ($start -lt 0 -or $end -lt 0) { throw 'Missing recursive scheduling block.' }
$template = $template.Replace('// FOLLOWUP', $think.Substring($start, $end - $start))
$start=$think.IndexOf('if (_rule.isEndlessInfiltration())', [StringComparison]::Ordinal)
$open=$think.IndexOf('{',$start);$depth=1;$end=$open+1
while($depth -gt 0){if($think[$end] -eq '{'){$depth++};if($think[$end] -eq '}'){$depth--};$end++}
$template=$template.Replace('// RESTART',$think.Substring($start,$end-$start))
Invoke-ReferenceCapture -Name 'strategic-infiltration-repeat' -Source $template
