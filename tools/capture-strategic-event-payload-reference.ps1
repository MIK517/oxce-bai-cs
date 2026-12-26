[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$saved = Read-ReferenceFile 'src/Savegame/SavedGame.cpp'
$weighted = Read-ReferenceFile 'src/Savegame/WeightedOptions.cpp'
$event = Read-ReferenceFile 'src/Geoscape/GeoscapeEventState.cpp'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_event_payload_probe.cpp'))
$template = $template.Replace('// METHODS', (@(
    (Select-ReferenceBlock $weighted 'std::string WeightedOptions::choose() const'),
    (Select-ReferenceBlock $saved 'bool SavedGame::canSpawnInstantEvent(const RuleEvent* eventRules)'),
    (Select-ReferenceBlock $saved 'int SavedGame::selectSoldierNationalityByLocation(const Mod* mod, const RuleSoldier* rule, const Target* target) const'),
    (Select-ReferenceBlock $event 'void GeoscapeEventState::eventLogic()'),
    (Select-ReferenceBlock $event 'void GeoscapeEventState::btnOkClick(Action *)')) -join "`n"))
if ($template -match '// METHODS') { throw 'Unreplaced probe marker.' }
Invoke-ReferenceCapture -Name 'strategic-event-payload' -Source $template -Options '/W3'
