[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_detection_scripts_probe.cpp'))
$methods = @(
    (Read-ReferenceBlock 'src/Savegame/Base.cpp' 'UfoDetection Base::detect('),
    (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'UfoDetection Craft::detect(')
)
$template = $template.Replace('// METHODS', ($methods -join [Environment]::NewLine))
$ufoRuleMethods = @(
    (Read-ReferenceBlock 'src/Mod/RuleUfo.cpp' 'int RuleUfo::getRadius()'),
    (Read-ReferenceBlock 'src/Mod/RuleUfo.cpp' 'int RuleUfo::getWeaponRange()'),
    (Read-ReferenceBlock 'src/Mod/RuleUfo.cpp' 'int RuleUfo::getWeaponPower()'),
    (Read-ReferenceBlock 'src/Mod/RuleUfo.cpp' 'int RuleUfo::getWeaponReload()')
)
$template = $template.Replace('// UFO_RULE_METHODS', ($ufoRuleMethods -join [Environment]::NewLine))
$template = $template.Replace('// MOD_SMOKE', (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getSmokeReduction('))
$modSettings = @(
    (Read-ReferenceBlock 'src/Mod/Mod.h' 'int getMaxViewDistance()'),
    (Read-ReferenceBlock 'src/Mod/Mod.h' 'int getMaxDarknessToSeeUnits()')
)
$template = $template.Replace('// MOD_SETTINGS', ($modSettings -join [Environment]::NewLine).Replace('int getMaxViewDistance()', 'int Mod::getMaxViewDistance()').Replace('int getMaxDarknessToSeeUnits()', 'int Mod::getMaxDarknessToSeeUnits()'))
$template = $template.Replace('// UNIT_METADATA', (Read-ReferenceBlock 'src/Mod/Unit.cpp' 'void getTypeScript(const Unit*'))
$unitLinks = Read-ReferenceBlock 'src/Mod/Unit.cpp' 'void Unit::afterLoad('
# Capture the linkage portion verbatim; subsequent soft diagnostic logging is excluded.
$unitLinks = $unitLinks.Substring(0, $unitLinks.IndexOf('mod->checkForSoftError', [StringComparison]::Ordinal)) + '}'
$unitGetters = @(
    (Read-ReferenceBlock 'src/Mod/Unit.cpp' 'const Unit *Unit::getSpawnUnit()'),
    ((Read-ReferenceBlock 'src/Mod/Unit.h' 'const RuleItem* getLiveAlienGeoscape()').Replace('const RuleItem* getLiveAlienGeoscape()', 'const RuleItem* Unit::getLiveAlienGeoscape()')),
    ((Read-ReferenceBlock 'src/Mod/Unit.h' 'const RuleItem* getCivilianRecoveryItemType()').Replace('const RuleItem* getCivilianRecoveryItemType()', 'const RuleItem* Unit::getCivilianRecoveryItemType()'))
)
$template = $template.Replace('// UNIT_LINKS', $unitLinks + [Environment]::NewLine + ($unitGetters -join [Environment]::NewLine))
$itemReaders = @(
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracyAimed()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracyAuto()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracySnap()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracyMelee()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracyUse()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracyMind()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracyPanic()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getAccuracyThrow()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getPower()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getMeleePower()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getArmor()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getWaypoints()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'bool RuleItem::isTwoHanded()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'bool RuleItem::isBlockingBothHands()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'bool RuleItem::isWaterOnly()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'const std::vector<std::string> &RuleItem::getCategories()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void RuleItem::updateCategories('),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void hasCategoryScript(')
)
$template = $template.Replace('// ITEM_READERS', ($itemReaders -join [Environment]::NewLine))
$inventoryMethods = @(
    (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'RuleInventory::RuleInventory('),
    (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'const std::string& RuleInventory::getId()'),
    (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'InventoryType RuleInventory::getType()'),
    (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'bool RuleInventory::isRightHand()'),
    (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'bool RuleInventory::isLeftHand()'),
    (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'void getIdScript('),
    (Read-ReferenceBlock 'src/Mod/RuleInventory.cpp' 'void getTypeScript(')
)
$template = $template.Replace('// INVENTORY_METHODS', ($inventoryMethods -join [Environment]::NewLine))
$inventoryLookup = @(
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'RuleInventory *Mod::getInventory('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getInventoryScript(')
)
foreach ($getter in @('getInventoryRightHand', 'getInventoryLeftHand', 'getInventoryBackpack', 'getInventoryBelt', 'getInventoryGround')) {
    $method = Read-ReferenceBlock 'src/Mod/Mod.h' ("RuleInventory *" + $getter + '()')
    $inventoryLookup += $method.Replace(("RuleInventory *" + $getter + '()'), ("RuleInventory *Mod::" + $getter + '()'))
}
$template = $template.Replace('// INVENTORY_LOOKUP', ($inventoryLookup -join [Environment]::NewLine))
$unitLookup = @(
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'Unit *Mod::getUnit('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getUnitScript(')
)
$template = $template.Replace('// UNIT_LOOKUP', ($unitLookup -join [Environment]::NewLine))
$ruleMetadata = @(
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'int RuleItem::getWeight()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'BattleType RuleItem::getBattleType()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getSize()'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getTypeScript(const RuleItem*'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'void getTypeScript(const Armor*'),
    (Read-ReferenceBlock 'src/Mod/RuleSkill.cpp' 'void getTypeScript(const RuleSkill*'),
    (Read-ReferenceBlock 'src/Mod/RuleCraft.cpp' 'void getTypeScript(const RuleCraft*'),
    (Read-ReferenceBlock 'src/Mod/RuleItem.cpp' 'void getBattleTypeScript(')
)
$template = $template.Replace('// RULE_METADATA', ($ruleMetadata -join [Environment]::NewLine))
$template = $template.Replace('// UNIT_STAT_GET', ('template<typename T, UnitStats T::*Stat, Ptr StatMax>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Mod/Unit.h' 'static void getMaxStatScript(')))
$template = $template.Replace('// UNIT_STAT_BIND', ('template<auto Stat, typename TBind>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Mod/Unit.h' 'static void addGetStatsScript(')))
$armorVision = @(
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getVisibilityAtDark()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getVisibilityAtDay()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getCamouflageAtDark()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getCamouflageAtDay()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getAntiCamouflageAtDark()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getAntiCamouflageAtDay()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getPersonalLightFriend()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getPersonalLightHostile()'),
    (Read-ReferenceBlock 'src/Mod/Armor.cpp' 'int Armor::getPersonalLightNeutral()'),
    ((Read-ReferenceBlock 'src/Mod/Armor.h' 'int getVisibilityThroughSmoke()').Replace('int getVisibilityThroughSmoke()', 'int Armor::getVisibilityThroughSmoke()')),
    ((Read-ReferenceBlock 'src/Mod/Armor.h' 'int getVisibilityThroughFire()').Replace('int getVisibilityThroughFire()', 'int Armor::getVisibilityThroughFire()'))
)
$template = $template.Replace('// ARMOR_VISION', ($armorVision -join [Environment]::NewLine))
$craftMethods = @(
    (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'int Craft::getDamage()'),
    (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'int Craft::getDamageMax()'),
    (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'int Craft::getDamagePercentage()'),
    (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'int Craft::getShield()'),
    (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'int Craft::getShieldCapacity()'),
    (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'int Craft::getShieldPercentage()')
)
$template = $template.Replace('// CRAFT_METHODS', ($craftMethods -join [Environment]::NewLine))
$ufoMethods = @(
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'int Ufo::getDamage()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'int Ufo::getDamagePercentage()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'int Ufo::getShield()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'int Ufo::getShieldPercentage()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'bool Ufo::getDetected()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'bool Ufo::getHyperDetected()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'bool Ufo::isHunterKiller()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'bool Ufo::isHunting()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'bool Ufo::isEscorting()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'int Ufo::getHuntMode()'),
    (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'int Ufo::getHuntBehavior()')
)
$template = $template.Replace('// UFO_METHODS', ($ufoMethods -join [Environment]::NewLine))
$template = $template.Replace('// DAMAGE_WRAPPER', (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'void getDamageMaxScript('))
$template = $template.Replace('// MOD_EMPTY', (Read-ReferenceBlock 'src/Mod/Mod.h' 'static bool isEmptyRuleName('))
$tagMethods = @(
    (Read-ReferenceBlock 'src/Engine/Script.cpp' 'void ScriptValuesBase::setBase('),
    (Read-ReferenceBlock 'src/Engine/Script.cpp' 'int ScriptValuesBase::getBase(')
)
$template = $template.Replace('// STATS_ADD', (Read-ReferenceBlock 'src/Mod/RuleCraft.h' 'RuleCraftStats& operator+=('))
$template = $template.Replace('// STATS_BIND', ('template<auto Stat, typename TBind>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Mod/RuleCraft.h' 'static void addGetStatsScript(')))
$template = $template.Replace('// TAG_METHODS', ($tagMethods -join [Environment]::NewLine))
$countryMethods = @(
    (Read-ReferenceBlock 'src/Savegame/Country.h' 'int getCurrentFunding()'),
    (Read-ReferenceBlock 'src/Savegame/Country.h' 'int getCurrentActivityAlien()'),
    (Read-ReferenceBlock 'src/Savegame/Country.h' 'int getCurrentActivityXcom()')
)
$countryRuleMethods = @(
    (Read-ReferenceBlock 'src/Savegame/Country.cpp' 'const RuleCountry* Country::getRules()'),
    (Read-ReferenceBlock 'src/Mod/RuleCountry.cpp' 'int RuleCountry::getFundingCap()')
)
$template = $template.Replace('// COUNTRY_RULE_METHODS', ($countryRuleMethods -join [Environment]::NewLine))
$template = $template.Replace('// COUNTRY_METHODS', (Read-ReferenceBlock 'src/Savegame/Country.cpp' 'bool Country::getPact()'))
foreach ($method in $countryMethods) {
    $signature = [regex]::Replace($method.Substring(0, $method.IndexOf('{')).Trim(), '\s+', ' ')
    $template = $template.Replace($signature + ';', $method)
}
$template = $template.Replace('// COUNTRY_FILTER', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool filterCountryConstScript('))
$countryList = @(
    ('template<typename T, typename V, typename... Args, auto... X, bool (*Func)(T*, V* v, Args...)>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Engine/ScriptBind.h' 'struct BindListInitImpl<bool (*)(T*, V* v, Args...), Func, X...>') + ';'),
    ('template<typename T, typename V, typename... Args, auto... X, bool (*Func)(T*, V* v, Args...)>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Engine/ScriptBind.h' 'struct BindListLoopImpl<bool (*)(T*, V* v, Args...), Func, X...>') + ';')
)
$template = $template.Replace('// COUNTRY_LIST', ($countryList -join [Environment]::NewLine))
$nullMembers = @(
    ('template<typename T, typename R, typename... Args, R(T::*X)(Args...) const>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Engine/ScriptBind.h' 'struct BindFuncImpl<R(T::*)(Args...) const, X>') + ';'),
    ('template<typename T, typename P, typename... Args, P*(T::*X)(Args...) const>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Engine/ScriptBind.h' 'struct BindFuncImpl<P*(T::*)(Args...) const, X>') + ';')
)
$template = $template.Replace('// NULL_MEMBER_BINDINGS', ($nullMembers -join [Environment]::NewLine))
$template = $template.Replace('// RESEARCH_FIND', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool haveReserchVector(const std::vector<const RuleResearch*> &vec, const RuleResearch *res)'))
$template = $template.Replace('// RESEARCH_METHOD', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'bool SavedGame::isResearched(const RuleResearch *research, bool considerDebugMode) const'))
$template = $template.Replace('// RESEARCH_WRAPPER', (Read-ReferenceBlock 'src/Savegame/SavedGame.cpp' 'void isResearchedScript('))
$template = $template.Replace('// MOD_METHODS', ('template<typename T>' + [Environment]::NewLine + (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'T *Mod::getRule(') + [Environment]::NewLine + (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'RuleResearch *Mod::getResearch(const std::string &id, bool error) const')))
$lookupMethods = @(
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'RuleItem *Mod::getItem('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'Armor *Mod::getArmor('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'RuleSoldier *Mod::getSoldier('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'RuleSkill *Mod::getSkill('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getItemScript('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getArmorScript('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getSoldierScript('),
    (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getSkillScript(')
)
$template = $template.Replace('// RULE_LOOKUPS', ($lookupMethods -join [Environment]::NewLine))
$template = $template.Replace('// RESEARCH_LOOKUP', (Read-ReferenceBlock 'src/Mod/Mod.cpp' 'void getRuleResearch('))
Invoke-ReferenceCapture -Name 'strategic-detection-scripts' -Source $template
