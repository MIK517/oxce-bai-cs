[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_detection_damage_probe.cpp'))
$header = Read-ReferenceFile 'src/Mod/RuleDamageType.h'
$headerStart = $header.IndexOf('enum ItemDamageType', [StringComparison]::Ordinal)
$headerEnd = $header.IndexOf('/// Default constructor.', $headerStart, [StringComparison]::Ordinal)
$template = $template.Replace('// TYPES', $header.Substring($headerStart, $headerEnd - $headerStart))
$mod = Read-ReferenceFile 'src/Mod/Mod.cpp'
$modStart = $mod.IndexOf('_damageTypes.resize(DAMAGE_TYPES)', [StringComparison]::Ordinal)
$modEnd = $mod.IndexOf('_converter = new RuleConverter()', $modStart, [StringComparison]::Ordinal)
$template = $template.Replace('// BUILTINS', $mod.Substring($modStart, $modEnd - $modStart))
$methods = @(
 ('template<typename T>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Engine/ScriptBind.h' 'struct BindSet') + ';'),
 (Read-ReferenceBlock 'src/Mod/RuleDamageType.cpp' 'RuleDamageType::RuleDamageType()'),
 (Read-ReferenceBlock 'src/Mod/RuleDamageType.cpp' 'bool RuleDamageType::isDirect()'),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'const RuleDamageType *RuleItem::getDamageType()'),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'const RuleDamageType *RuleItem::getMeleeType()'),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void isSingleTargetScript('),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getResistTypeScript('),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getAoeScript('),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getRandomTypeScript('),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getArmorEffectivenessScript('),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getArmorIgnoreScript('),
 (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getRandomDamageScript('),
 ('template<float RuleDamageType::* Ptr>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getDamageToScript('))
)
$template = $template.Replace('// METHODS', ($methods -join [Environment]::NewLine))
Invoke-ReferenceCapture -Name 'strategic-detection-damage' -Source $template
