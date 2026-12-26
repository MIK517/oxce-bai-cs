[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$country=Read-ReferenceFile 'src/Savegame/Country.cpp'
$mod=Read-ReferenceFile 'src/Mod/Mod.cpp'
if(-not $mod.Contains('_buildInfiltrationBaseCloseToTheCountry(false), _infiltrateRandomCountryInTheRegion(false)')) { throw 'Infiltration defaults changed.' }
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_infiltration_probe.cpp'))
$template=$template.Replace('// ELIGIBILITY',(Select-ReferenceBlock $country 'bool Country::canBeInfiltrated()'))
$rng=Read-ReferenceFile 'src/Engine/RNG.h'
$template=$template.Replace('// SHUFFLE',(Select-ReferenceBlock $rng 'void shuffle(std::vector<T> &list)'))
$template=$template.Replace('// PACT',(Select-ReferenceBlock $country 'void Country::setNewPact()'))
Invoke-ReferenceCapture -Name 'strategic-infiltration' -Source $template
