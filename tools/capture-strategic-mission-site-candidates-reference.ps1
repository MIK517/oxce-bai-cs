[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$geoscape=Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$template=[IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_mission_site_candidates_probe.cpp'))
$template=$template.Replace('// SITE_COMMAND',(Select-ReferenceBlock $geoscape 'if (command->getSiteType())'))
$siteStart=$geoscape.IndexOf('if (command->getSiteType())',[StringComparison]::Ordinal)
$summaryEnd=$geoscape.IndexOf('End of the summary',$siteStart,[StringComparison]::Ordinal)
$siteTail=$geoscape.Substring($summaryEnd)
$template=$template.Replace('// CANDIDATES',(Select-ReferenceBlock $siteTail 'for (auto regionNameIt = regions.begin();'))
Invoke-ReferenceCapture -Name 'strategic-mission-site-candidates' -Source $template
