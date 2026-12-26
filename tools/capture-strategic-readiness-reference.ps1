[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures\reference-probes\savegames\strategic_readiness_probe.cpp'))
$template = $template.Replace('// UNIT_STATS_COMBINE', (Read-ReferenceBlock 'src\Mod\Unit.h' 'static UnitStats combine('))
$template = $template.Replace('// WEAPON_REARM', (Read-ReferenceBlock 'src\Savegame\CraftWeapon.cpp' 'int CraftWeapon::rearm('))
$template = $template.Replace('// HEAL_WOUND', (Read-ReferenceBlock 'src\Savegame\Soldier.cpp' 'void Soldier::healWound('))
$template = $template.Replace('// REPLENISH_MANA', (Read-ReferenceBlock 'src\Savegame\Soldier.cpp' 'void Soldier::replenishMana('))
$template = $template.Replace('// REPLENISH_HEALTH', (Read-ReferenceBlock 'src\Savegame\Soldier.cpp' 'void Soldier::replenishHealth('))
$template = $template.Replace('// REPLENISH_STATS', (Read-ReferenceBlock 'src\Savegame\Soldier.cpp' 'void Soldier::replenishStats('))
$template = $template.Replace('// IS_FULLY_TRAINED', (Read-ReferenceBlock 'src\Savegame\Soldier.cpp' 'bool Soldier::isFullyTrained() const'))
Assert-ReferenceContains 'src\Basescape\PlaceFacilityState.cpp' 'refundValueTemp = checkFacilityTemp->getRules()->getRefundValue();'
Assert-ReferenceContains 'src\Basescape\PlaceFacilityState.cpp' '_game->getSavedGame()->getFunds() < (_rule->getBuildCost() - refundValueTemp)'
Invoke-ReferenceCapture -Name 'strategic-readiness' -Source $template
