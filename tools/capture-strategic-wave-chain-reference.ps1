[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_wave_chain_probe.cpp'))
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
foreach($entry in @(@('// INFILTRATION_CONDITION','if (_rule.getObjective() == OBJECTIVE_INFILTRATION'), @('// BASE_CONDITION','if (_rule.getObjective() == OBJECTIVE_BASE'))) {
    $start=$think.IndexOf($entry[1], [StringComparison]::Ordinal)
    $end=$think.IndexOf('{',$start)
    if($start -lt 0 -or $end -le $start){throw 'Missing completion condition.'}
    $template=$template.Replace($entry[0],$think.Substring($start,$end-$start)+'return true;')
}
$start=$think.IndexOf('else if ((mod.getDeployment(wave.ufoType)')
$end=$think.IndexOf('{',$start)
if($start -lt 0 -or $end -le $start){throw 'Missing direct site condition.'}
$condition=$think.Substring($start,$end-$start).Replace('else if','if')
$template=$template.Replace('// DIRECT_SITE_CONDITION',$condition+'return true;')
Invoke-ReferenceCapture -Name 'strategic-wave-chain' -Source $template
