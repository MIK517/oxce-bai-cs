[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_world_composition_probe.cpp'))
$weights = @(
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::string WeightedOptions::choose()'),
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'void WeightedOptions::set('),
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::vector<std::string> WeightedOptions::getNames()')
)
$template = $template.Replace('// WEIGHT_METHODS', ($weights -join [Environment]::NewLine))
$methods = @(
    (Read-ReferenceBlock 'src/Mod/RuleEventScript.cpp' 'std::string RuleEventScript::generate('),
    (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool SavedGame::wasEventGenerated(')
)
$template = $template.Replace('// METHODS', ($methods -join [Environment]::NewLine))
$caller = Read-ReferenceBlock 'src/Geoscape/GeoscapeState.cpp' 'void GeoscapeState::determineAlienMissions('
$caller = $caller.Substring(0, $caller.IndexOf('// Alien base upgrades happen', [StringComparison]::Ordinal)) + '}'
$template = $template.Replace('// SCHEDULING_CALLER', $caller)
$initial = Read-ReferenceBlock 'src/Geoscape/GeoscapeState.cpp' 'void GeoscapeState::init()'
$initial = $initial.Substring($initial.IndexOf('if (_game->getSavedGame()->getMonthsPassed() == -1 &&', [StringComparison]::Ordinal)).Trim()
$initial = $initial.Substring(0, $initial.LastIndexOf('}')).Trim()
$template = $template.Replace('// INITIAL_CALLER', $initial)
$monthly = Read-ReferenceBlock 'src/Geoscape/GeoscapeState.cpp' 'void GeoscapeState::time1Month()'
$monthly = $monthly.Substring($monthly.IndexOf('{') + 1)
$monthly = $monthly.Substring(0, $monthly.IndexOf('// Handle Psi-Training', [StringComparison]::Ordinal))
$template = $template.Replace('// MONTH_TICK_CALLER', $monthly)
Invoke-ReferenceCapture -Name 'strategic-world-composition' -Source $template
