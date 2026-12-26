[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_script_rules_probe.cpp'))
$methods = @(
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::string WeightedOptions::choose()'),
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'void WeightedOptions::set('),
    (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::vector<std::string> WeightedOptions::getNames()'),
    (Read-ReferenceBlock 'src/Mod/RuleMissionScript.cpp' 'std::string RuleMissionScript::generate('),
    (Read-ReferenceBlock 'src/Mod/RuleMissionScript.cpp' 'int RuleMissionScript::getDelay() const'),
    (Read-ReferenceBlock 'src/Mod/RuleMissionScript.cpp' 'std::vector<std::string> RuleMissionScript::getMissionTypes('),
    (Read-ReferenceBlock 'src/Mod/RuleMissionScript.cpp' 'std::vector<std::string> RuleMissionScript::getRegions('),
    (Read-ReferenceBlock 'src/Mod/RuleMissionScript.cpp' 'std::set<std::string> RuleMissionScript::getAllMissionTypes()'),
    (Read-ReferenceBlock 'src/Mod/RuleEventScript.cpp' 'std::string RuleEventScript::generate(')
)
$template = $template.Replace('// METHODS', ($methods -join [Environment]::NewLine))
Invoke-ReferenceCapture -Name 'strategic-script-rules' -Source $template
