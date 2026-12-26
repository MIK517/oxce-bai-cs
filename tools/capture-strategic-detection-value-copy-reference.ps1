[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_detection_value_copy_probe.cpp'))
$methods = @(
 ('template<typename T>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Engine/ScriptBind.h' 'struct BindSet') + ';'),
 (Read-ReferenceBlock 'src/Mod/RuleSoldier.cpp' 'void getTypeScript('),
 ((Read-ReferenceBlock 'src/Engine/Script.cpp' 'struct Func_clear_text') + ';')
)
$template = $template.Replace('// METHODS', ($methods -join [Environment]::NewLine))
Invoke-ReferenceCapture -Name 'strategic-detection-value-copy' -Source $template
