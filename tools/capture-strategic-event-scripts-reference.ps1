[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_event_scripts_probe.cpp'))
$methods = @(
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::string WeightedOptions::choose()'),
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'void WeightedOptions::set('),
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::vector<std::string> WeightedOptions::getNames()'),
    (Read-ReferenceBlock 'src/Mod/RuleEventScript.cpp' 'std::string RuleEventScript::generate('),
    (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool SavedGame::wasEventGenerated(')
)
$template = $template.Replace('// METHODS', ($methods -join [Environment]::NewLine))
$template = $template.Replace('// EVENT_LOOP', (Read-ReferenceBlock 'src/Geoscape/GeoscapeState.cpp' 'for (auto& eventCommand : relevantEventScripts)'))
Invoke-ReferenceCapture -Name 'strategic-event-scripts' -Source $template
