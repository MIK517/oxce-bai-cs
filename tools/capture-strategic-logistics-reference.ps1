[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures\reference-probes\savegames\strategic_logistics_probe.cpp'))
$template = $template.Replace('// WEIGHTED_CHOOSE', (Read-ReferenceBlock 'src\Savegame\WeightedOptions.cpp' 'std::string WeightedOptions::choose()'))
$template = $template.Replace('// WEIGHTED_SET', (Read-ReferenceBlock 'src\Savegame\WeightedOptions.cpp' 'void WeightedOptions::set('))
$template = $template.Replace('// SOLDIER_BONUS_BLOCK', (Read-ReferenceBlock 'src\Savegame\Soldier.cpp' 'if (const auto& spawnInfo = reader["randomTransformationBonuses"])'))
$template = $template.Replace('// BUY_COST', (Read-ReferenceBlock 'src\Mod\RuleItem.cpp' 'int RuleItem::getBuyCostAdjusted('))
$template = $template.Replace('// SELL_COST', (Read-ReferenceBlock 'src\Mod\RuleItem.cpp' 'int RuleItem::getSellCostAdjusted('))
$template = $template.Replace('// STORES_OVERFULL', (Read-ReferenceBlock 'src\Savegame\Base.cpp' 'bool Base::storesOverfull('))
$template = $template.Replace('// TRANSFER_DISTANCE', (Read-ReferenceBlock 'src\Basescape\TransferItemsState.cpp' 'double TransferItemsState::getDistance('))
Invoke-ReferenceCapture -Name 'strategic-logistics' -Source $template
