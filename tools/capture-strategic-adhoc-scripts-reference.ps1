[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$source = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$method = $source.IndexOf('void GeoscapeState::determineAlienMissions(', [StringComparison]::Ordinal)
$marker = $source.IndexOf('// level zero condition check: filter adhoc mission scripts by tags', $method, [StringComparison]::Ordinal)
$start = $source.IndexOf('if (!isNewMonth && eventRules)', $marker, [StringComparison]::Ordinal)
if ($method -lt 0 -or $marker -lt 0 -or $start -lt 0) { throw 'Missing reference tag filter.' }
$opening = $source.IndexOf('{', $start)
$depth = 1; $end = $opening + 1
while ($depth -gt 0 -and $end -lt $source.Length) {
    if ($source[$end] -eq '{') { $depth++ }
    if ($source[$end] -eq '}') { $depth-- }
    $end++
}
if ($depth -ne 0) { throw 'Unbalanced reference tag filter.' }
$filter = $source.Substring($start, $end - $start)
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_adhoc_scripts_probe.cpp'))
$template = $template.Replace('// TAG_FILTER', $filter)
Invoke-ReferenceCapture -Name 'strategic-adhoc-scripts' -Source $template
