[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_event_probe.cpp'))
$template = $template.Replace('// ADD_GENERATED_EVENT', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'void SavedGame::addGeneratedEvent(const RuleEvent* event)'))
$template = $template.Replace('// SPAWN_EVENT', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool SavedGame::spawnEvent(const RuleEvent* eventRules)'))
$template = $template.Replace('// THINK_EVENT', (Read-ReferenceBlock 'src/Savegame/GeoscapeEvent.cpp' 'void GeoscapeEvent::think()'))
$template = $template.Replace('// INSTANT_EVENT', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool SavedGame::canSpawnInstantEvent(const RuleEvent* eventRules)'))
$template = $template.Replace('// WEIGHTED_CHOICE', (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::string WeightedOptions::choose() const'))
Invoke-ReferenceCapture -Name 'strategic-event' -Source $template
