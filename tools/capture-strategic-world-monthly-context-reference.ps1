[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_world_monthly_context_probe.cpp'))
$methods = @(
    (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'int SavedGame::getCurrentScore('),
    (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'int SavedGame::getCountryFunding()'),
    (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'int SavedGame::getBaseMaintenance()')
)
$template = $template.Replace('// METHODS', ($methods -join [Environment]::NewLine))
$modHeader = Read-ReferenceFile 'src/Mod/Mod.h'
$bonus = [regex]::Match($modHeader, 'int getPerformanceBonus\(int score\) const \{ return \(int\)\(score \* _performanceBonusFactor\); \}')
if (-not $bonus.Success) { throw 'Missing reference performance bonus method.' }
$template = $template.Replace('// BONUS_METHOD', $bonus.Value)
$geoscape = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$method = $geoscape.IndexOf('void GeoscapeState::determineAlienMissions(', [StringComparison]::Ordinal)
if ($method -lt 0) { throw 'Missing reference mission scheduler.' }
$start = $geoscape.IndexOf('int currentScore = save->getCurrentScore(month);', $method, [StringComparison]::Ordinal)
$end = $geoscape.IndexOf('std::vector<RuleMissionScript*> availableMissions;', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -lt 0) { throw 'Missing reference scheduling context.' }
$template = $template.Replace('// CONTEXT', $geoscape.Substring($start, $end - $start))
Invoke-ReferenceCapture -Name 'strategic-world-monthly-context' -Source $template
