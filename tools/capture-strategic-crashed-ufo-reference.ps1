[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_crashed_ufo_probe.cpp'))
$template = $template.Replace('// THINK', (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'void Ufo::think()'))
$source = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$start = $source.IndexOf('// Handle crashed UFOs expiration')
$end = $source.IndexOf('// Handle craft maintenance and alien base detection', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Missing crashed UFO expiry block.' }
$template = $template.Replace('// EXPIRY', $source.Substring($start, $end - $start))
$start = $source.IndexOf('case Ufo::CRASHED:', $source.IndexOf('void GeoscapeState::time5Seconds()'))
$end = $source.IndexOf('case Ufo::DESTROYED:', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Missing crashed UFO five-second block.' }
$template = $template.Replace('// CRASHED_CASE', $source.Substring($start, $end - $start))
Invoke-ReferenceCapture -Name 'strategic-crashed-ufo' -Source $template
