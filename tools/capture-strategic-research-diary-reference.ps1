[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$header = Read-ReferenceFile 'src/Savegame/ResearchDiary.h'
$save = Read-ReferenceFile 'src/Savegame/SavedGame.cpp'
if (-not $save.Contains('ResearchDiaryEntry* entry = new ResearchDiaryEntry(research);')) { throw 'Missing outer research filter.' }
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_research_diary_probe.cpp'))
$enumStart = $header.IndexOf('enum DiscoverySourceType', [StringComparison]::Ordinal)
if ($enumStart -lt 0) { throw 'Missing source enum.' }
$enumEnd = $header.IndexOf(';', $enumStart) + 1
$template = $template.Replace('// DISCOVERY_SOURCE', $header.Substring($enumStart, $enumEnd - $enumStart) + "`n" + (Select-ReferenceBlock $header 'struct DiscoverySource') + ';')
$template = $template.Replace('// DIARY_ENTRY', (Select-ReferenceBlock $header 'struct ResearchDiaryEntry') + ';')
Invoke-ReferenceCapture -Name 'strategic-research-diary' -Source $template
