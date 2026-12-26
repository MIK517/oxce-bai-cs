[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
$source = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$loop = Select-ReferenceRange $source 'for (int i = 0; i < timeSpan && !_pause; ++i)' '_pause = !_dogfightsToBeStarted.empty()'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_time_probe.cpp'))
Invoke-ReferenceCapture -Name 'strategic-time' -Source $template.Replace('// DISPATCH_LOOP', $loop)
Write-Output ('Reference source SHA256: ' + (Get-FileHash -LiteralPath (Join-Path $reference 'src/Geoscape/GeoscapeState.cpp') -Algorithm SHA256).Hash)
