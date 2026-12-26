[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_ufo_shield_probe.cpp'))
$template = $template.Replace('// SET_SHIELD', (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'void Ufo::setShield(int shield)'))
$geoscape = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$start = $geoscape.IndexOf('// Init UFO shields', [StringComparison]::Ordinal)
$end = $geoscape.IndexOf('break;', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -lt 0) { throw 'Missing flying UFO shield block.' }
$template = $template.Replace('// RECHARGE_SHIELD', $geoscape.Substring($start, $end - $start))
Invoke-ReferenceCapture -Name 'strategic-ufo-shield' -Source $template
