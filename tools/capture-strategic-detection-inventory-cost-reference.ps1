[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_detection_inventory_cost_probe.cpp'))
$template = $template.Replace('// METHODS', (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'int RuleInventory::getCost('))
$binding = 'template<typename T, typename R, typename... Args, R(T::*X)(Args...) const>' + [Environment]::NewLine +
    (Read-ReferenceBlock 'src/Engine/ScriptBind.h' 'struct BindFuncImpl<R(T::*)(Args...) const, X>') + ';'
$template = $template.Replace('// BINDING', $binding)
Invoke-ReferenceCapture -Name 'strategic-detection-inventory-cost' -Source $template
