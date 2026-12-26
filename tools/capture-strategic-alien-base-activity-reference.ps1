[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$source = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_alien_base_activity_probe.cpp'))
$start = $source.IndexOf('// handle regional and country points for alien bases', [StringComparison]::Ordinal)
$end = $source.IndexOf('// Handle resupply of alien bases.', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Missing base activity block.' }
$template = $template.Replace('// BASE_ACTIVITY', $source.Substring($start,$end-$start))
$start = $source.IndexOf('// Handle alien base detection (by xcom base facilities).', [StringComparison]::Ordinal)
$end = $source.IndexOf('// clear the daily dogfight experience cache', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Missing facility detection block.' }
$template = $template.Replace('// FACILITY_DETECTION', $source.Substring($start,$end-$start))
$template=$template.Replace('// CRAFT_DISCOVERY',(Select-ReferenceBlock $source 'if (xcraft->getDestination() == 0 && xcraft->getCraftStats().sightRange > 0)'))
$math=Read-ReferenceFile 'src/fmath.h'
$template=$template.Replace('// XCOM_DISTANCE',(Select-ReferenceBlock $math 'inline int XcomDistance(double nautical)'))
$weighted=Read-ReferenceFile 'src/Savegame/WeightedOptions.cpp'
$template=$template.Replace('// WEIGHT_SET',(Select-ReferenceBlock $weighted 'void WeightedOptions::set('))
$template=$template.Replace('// WEIGHT_LOAD',(Select-ReferenceBlock $weighted 'void WeightedOptions::load('))
Invoke-ReferenceCapture -Name 'strategic-alien-base-activity' -Source $template
