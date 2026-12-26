[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$header = Read-ReferenceFile 'src/Savegame/ResearchDiary.h'
$save = Read-ReferenceFile 'src/Savegame/SavedGame.cpp'
$geo = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_research_diary_execution_probe.cpp'))
$enumStart = $header.IndexOf('enum DiscoverySourceType', [StringComparison]::Ordinal)
if ($enumStart -lt 0) { throw 'Missing source enum.' }
$enumEnd = $header.IndexOf(';', $enumStart) + 1
$template = $template.Replace('// DISCOVERY_SOURCE', $header.Substring($enumStart, $enumEnd - $enumStart) + "`n" + (Select-ReferenceBlock $header 'struct DiscoverySource') + ';')
$template = $template.Replace('// DIARY_ENTRY', (Select-ReferenceBlock $header 'struct ResearchDiaryEntry') + ';')
$template = $template.Replace('// AUTOMATIC_DIARY', (Select-ReferenceBlock $save 'if (currentQueueItem != research)'))
$template = $template.Replace('// BASE_HELPER', (Select-ReferenceBlock $geo 'auto addResearchDiaryEntryForBase =') + ';')
$template = $template.Replace('// DAILY_BONUS', (Select-ReferenceRange $geo 'addResearchDiaryEntryForBase(research, DiscoverySourceType::BASE' '// 3d. determine'))
$template = $template.Replace('// DAILY_CORE', (Select-ReferenceRange $geo 'saveGame->addFinishedResearch(research, mod, xbase);' '// 3e. handle cutscene'))
$template = $template.Replace('// MISSION_RESEARCH', (Select-ReferenceBlock $save 'bool SavedGame::handleResearchUnlockedByMissions'))
$template = $template.Replace('// SELECT_REWARD', (Select-ReferenceBlock $save 'const RuleResearch* SavedGame::selectGetOneFree'))
Invoke-ReferenceCapture -Name 'strategic-research-diary-execution' -Source $template
