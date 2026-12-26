[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_retaliation_cleanup_probe.cpp'))
$template = $template.Replace('// LOAD_LINK', (Read-ReferenceBlock 'src/Savegame/Base.cpp' 'if (const auto& missionIdReader = reader["retaliationMissionUniqueId"])'))
$template = $template.Replace('// CLEANUP_LINK', (Read-ReferenceBlock 'src/Geoscape/GeoscapeState.cpp' 'if (am->getRules().getObjective() == OBJECTIVE_RETALIATION && am->isOver())'))
Invoke-ReferenceCapture -Name 'strategic-retaliation-cleanup' -Source $template
