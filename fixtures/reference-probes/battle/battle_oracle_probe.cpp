// The reference battle oracle's harness (Phase 7 branch 8 S19a). It replaces main.cpp of the pinned reference: the reference's other sources are
// compiled out of tree and linked with this file by tools/capture-battle-oracle-reference.ps1, so no reference file is changed.
//
// Usage: battle_oracle_probe -scenario <file> -output <file> -data <folder> -user <folder>
// (named, because CrossPlatform::processArgs reads the process's own command line on Windows and Options::init refuses a bare word)
// The scenario is a text file of lines "<word> <rest of the line>": master and mod (the mods, in order), save (a
// file name under <user>/<master>/), option and override (a line "key: value" of the options.cfg the harness writes before Options::init
// reads it; an override is an option the harness fixes (a presentation option the port does not read, or battleAutoEnd, whose true the port refuses), and the output lists it apart),
// and step (a command of the player's turn the transitions record plays: kneel, turn, walk, updown, endturn).
#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <fstream>
#include <iostream>
#include <list>
#include <map>
#include <sstream>
#include <set>
#include <string>
#include <typeinfo>
#include <vector>

#include "Battlescape/ActionMenuItem.h"
#include "Battlescape/ActionMenuState.h"
#include "Battlescape/BattleState.h"
#include "Battlescape/BattlescapeGenerator.h"
#include "Battlescape/BattlescapeGame.h"
#include "Battlescape/BattlescapeState.h"
#include "Battlescape/BriefingState.h"
#include "Battlescape/InventoryState.h"
#include "Battlescape/ConfirmEndMissionState.h"
#include "Battlescape/InfoboxState.h"
#include "Battlescape/InfoboxOKState.h"
#include "Battlescape/DebriefingState.h"
#include "Battlescape/NextTurnState.h"
#include "Battlescape/Pathfinding.h"
#include "Battlescape/Projectile.h"
#include "Battlescape/TileEngine.h"
#include "Battlescape/SkillMenuState.h"
#include "Engine/CrossPlatform.h"
#include "Engine/Exception.h"
#include "Engine/Game.h"
#include "Engine/Options.h"
#include "Engine/RNG.h"
#include "Engine/Screen.h"
#include "Engine/State.h"
#include "Engine/Yaml.h"
#include "Geoscape/GeoscapeState.h"
#include "Menu/CutsceneState.h"
#include "Menu/SaveGameState.h"
#include "Mod/AlienDeployment.h"
#include "Mod/AlienRace.h"
#include "Mod/Armor.h"
#include "Mod/Mod.h"
#include "Mod/RuleCountry.h"
#include "Mod/RuleGlobe.h"
#include "Mod/RuleInventory.h"
#include "Mod/RuleRegion.h"
#include "Mod/RuleItem.h"
#include "Mod/RuleSkill.h"
#include "Mod/RuleUfo.h"
#include "Mod/Texture.h"
#include "Savegame/AlienBase.h"
#include "Savegame/Base.h"
#include "Savegame/Country.h"
#include "Savegame/Craft.h"
#include "Savegame/ItemContainer.h"
#include "Savegame/MissionSite.h"
#include "Savegame/MissionStatistics.h"
#include "Savegame/Region.h"
#include "Savegame/Soldier.h"
#include "Savegame/BattleItem.h"
#include "Savegame/BattleUnit.h"
#include "Savegame/SavedBattleGame.h"
#include "Savegame/SavedGame.h"
#include "Savegame/Tile.h"
#include "Savegame/Ufo.h"

using namespace OpenXcom;

namespace OpenXcom
{
	// main.cpp defines it.
	Exception::Exception(const std::string &msg) : runtime_error(msg) {}
}

// Game::_states is private and has no accessor (Game.h:46-51). A pointer to the member is taken in an explicit instantiation, where access is not
// checked ([temp.spec]), so neither the reference's tree nor the class layout changes.
template <typename Tag, typename Tag::type Member> struct Steal { friend typename Tag::type Get(Tag) { return Member; } };
struct GameStates { typedef std::list<State*> Game::*type; friend type Get(GameStates); };
template struct Steal<GameStates, &Game::_states>;
// The same for the action menu's six lines (protected) and the skill menu's weapon choice (private), which the legal-actions record reads from the reference's own menus.
struct MenuLines { typedef ActionMenuItem *Lines[6]; typedef Lines ActionMenuState::*type; friend type Get(MenuLines); };
template struct Steal<MenuLines, &ActionMenuState::_actionMenu>;
struct SkillWeapon { typedef void (SkillMenuState::*type)(BattleAction*, const RuleSkill*); friend type Get(SkillWeapon); };
template struct Steal<SkillWeapon, &SkillMenuState::chooseWeaponForSkill>;
// The tile engine's visibility blockage cache (private, of a private type): the member pointer is deduced, so the type is never named.
template <auto Member, typename Tag> struct StealAuto { friend auto Get(Tag) { return Member; } };
struct BlockCacheTag { friend auto Get(BlockCacheTag); };
template struct StealAuto<&TileEngine::_blockVisibility, BlockCacheTag>;
// The battle game's own state queue (private), named by the failure of drive.
struct GameBattleStates { typedef std::list<BattleState*> BattlescapeGame::*type; friend type Get(GameBattleStates); };
template struct Steal<GameBattleStates, &BattlescapeGame::_states>;
// The debriefing state's own lists (private, S19d): the rows, the soldiers' growth, the recovered items, the missing ones, the containment states, the commended soldiers and two flags.
struct DebriefStatsTag { friend auto Get(DebriefStatsTag); };
template struct StealAuto<&DebriefingState::_stats, DebriefStatsTag>;
struct DebriefSoldierStatsTag { friend auto Get(DebriefSoldierStatsTag); };
template struct StealAuto<&DebriefingState::_soldierStats, DebriefSoldierStatsTag>;
struct DebriefRecoveredTag { friend auto Get(DebriefRecoveredTag); };
template struct StealAuto<&DebriefingState::_recoveredItems, DebriefRecoveredTag>;
struct DebriefMissingTag { friend auto Get(DebriefMissingTag); };
template struct StealAuto<&DebriefingState::_missingItems, DebriefMissingTag>;
struct DebriefContainmentTag { friend auto Get(DebriefContainmentTag); };
template struct StealAuto<&DebriefingState::_containmentStateInfo, DebriefContainmentTag>;
struct DebriefCommendedTag { friend auto Get(DebriefCommendedTag); };
template struct StealAuto<&DebriefingState::_soldiersCommended, DebriefCommendedTag>;
struct DebriefDeadCommendedTag { friend auto Get(DebriefDeadCommendedTag); };
template struct StealAuto<&DebriefingState::_deadSoldiersCommended, DebriefDeadCommendedTag>;
struct DebriefDestroyBaseTag { friend auto Get(DebriefDestroyBaseTag); };
template struct StealAuto<&DebriefingState::_destroyBase, DebriefDestroyBaseTag>;
struct DebriefPromotionsTag { friend auto Get(DebriefPromotionsTag); };
template struct StealAuto<&DebriefingState::_promotions, DebriefPromotionsTag>;

namespace
{
struct Scenario
{
	std::string data, user, master, save;
	std::vector<std::string> mods, options, overrides, steps;
	std::string outcome, generate;
};

Scenario readScenario(const std::string &path)
{
	Scenario scenario;
	std::ifstream in(path);
	if (!in) throw std::runtime_error("scenario not found: " + path);
	std::string line;
	while (std::getline(in, line))
	{
		if (!line.empty() && line.back() == '\r') line.pop_back();
		auto space = line.find(' ');
		if (space == std::string::npos) continue;
		std::string word = line.substr(0, space), rest = line.substr(space + 1);
		if (word == "master") scenario.master = rest;
		else if (word == "save") scenario.save = rest;
		else if (word == "mod") scenario.mods.push_back(rest);
		else if (word == "option") scenario.options.push_back(rest);
		else if (word == "override") scenario.overrides.push_back(rest);
		else if (word == "step") scenario.steps.push_back(rest);
		else if (word == "outcome") scenario.outcome = rest;
		else if (word == "generate") scenario.generate = rest;
		else throw std::runtime_error("unknown scenario word: " + word);
	}
	return scenario;
}

// The options.cfg the reference's Options::load reads: the options, and the active mods in load order (the master first).
void writeOptions(const Scenario &scenario)
{
	std::ofstream out(scenario.user + "/options.cfg", std::ios::binary);
	out << "options:\n";
	for (const auto &line : scenario.options) out << "  " << line << "\n";
	for (const auto &line : scenario.overrides) out << "  " << line << "\n";
	out << "mods:\n  - id: " << scenario.master << "\n    active: true\n";
	for (const auto &mod : scenario.mods) out << "  - id: " << mod << "\n    active: true\n";
}

std::string quote(const std::string &text)
{
	std::string result = "\"";
	for (char c : text)
	{
		if (c == '"' || c == '\\') { result += '\\'; result += c; }
		else if (static_cast<unsigned char>(c) < 0x20) { char buffer[8]; snprintf(buffer, sizeof buffer, "\\u%04x", c); result += buffer; }
		else result += c;
	}
	return result + "\"";
}

std::list<State*> &states(Game &game) { return game.*Get(GameStates()); }

// The loop over Game::run's initialisation step, without event polling or a timer: a NextTurnState on top is closed through its public close
// whatever its message (NextTurnState.cpp:310-316 closes it by itself only with skipNextTurnScreen and no message), a state that is not the
// battlescape stops the capture with its type.
void settle(Game &game, State *&initialised)
{
	for (int guard = 0; guard < 100; ++guard)
	{
		State *top = states(game).back();
		if (top != initialised) { initialised = top; top->init(); top->resetAll(); }
		if (dynamic_cast<NextTurnState*>(top)) { static_cast<NextTurnState*>(top)->close(); continue; }
		if (dynamic_cast<BattlescapeState*>(top)) return;
		throw std::runtime_error(std::string("unexpected state on top: ") + typeid(*top).name());
	}
	throw std::runtime_error("the state stack does not settle");
}

// The battle record: what the port's record (tests/Oxce.CompatibilityTests/BattleOracleRecord.cs) builds from its own battle.
std::string battleRecord(SavedBattleGame *battle)
{
	std::ostringstream out;
	out << "{\"turn\":" << battle->getTurn() << ",\"side\":" << battle->getSide()
		<< ",\"selected\":" << (battle->getSelectedUnit() ? battle->getSelectedUnit()->getId() : -1) << ",\"units\":[";
	bool first = true;
	// Units and items by ID, the order both sides can build.
	std::vector<BattleUnit*> sortedUnits = *battle->getUnits();
	std::sort(sortedUnits.begin(), sortedUnits.end(), [](BattleUnit *a, BattleUnit *b) { return a->getId() < b->getId(); });
	for (auto *unit : sortedUnits)
	{
		out << (first ? "" : ",") << "{\"id\":" << unit->getId() << ",\"type\":" << quote(unit->getType()) << ",\"faction\":" << unit->getFaction()
			<< ",\"originalFaction\":" << unit->getOriginalFaction() << ",\"status\":" << unit->getStatus()
			<< ",\"position\":[" << unit->getPosition().x << "," << unit->getPosition().y << "," << unit->getPosition().z << "]"
			<< ",\"direction\":" << unit->getDirection() << ",\"timeUnits\":" << unit->getTimeUnits() << ",\"energy\":" << unit->getEnergy()
			<< ",\"health\":" << unit->getHealth() << ",\"stun\":" << unit->getStunlevel() << ",\"morale\":" << unit->getMorale()
			<< ",\"kneeled\":" << (unit->isKneeled() ? "true" : "false") << ",\"armor\":[";
		for (int side = 0; side < 5; ++side) out << (side ? "," : "") << unit->getArmor(static_cast<UnitSide>(side));
		std::vector<int> seen;
		for (auto *other : *unit->getVisibleUnits()) seen.push_back(other->getId());
		std::sort(seen.begin(), seen.end());
		out << "],\"sees\":[";
		for (size_t i = 0; i < seen.size(); ++i) out << (i ? "," : "") << seen[i];
		out << "]}";
		first = false;
	}
	out << "],\"items\":[";
	first = true;
	std::vector<BattleItem*> sortedItems = *battle->getItems();
	std::sort(sortedItems.begin(), sortedItems.end(), [](BattleItem *a, BattleItem *b) { return a->getId() < b->getId(); });
	for (auto *item : sortedItems)
	{
		auto *owner = item->getOwner();
		auto *tile = item->getTile();
		out << (first ? "" : ",") << "{\"id\":" << item->getId() << ",\"type\":" << quote(item->getRules()->getType()) << ",\"owner\":" << (owner ? owner->getId() : -1)
			<< ",\"slot\":" << quote(item->getSlot() ? item->getSlot()->getId() : "") << ",\"tile\":["
			<< (tile ? tile->getPosition().x : -1) << "," << (tile ? tile->getPosition().y : -1) << "," << (tile ? tile->getPosition().z : -1) << "],\"fuse\":" << item->getFuseTimer() << "}";
		first = false;
	}
	// The discovered tile parts of the player's faction: floor 1, west wall 2, north wall 4, for the tiles that have any, as [index, bits].
	out << "],\"discovered\":[";
	first = true;
	for (int index = 0; index < battle->getMapSizeXYZ(); ++index)
	{
		Tile *tile = battle->getTile(index);
		int bits = (tile->isDiscovered(O_FLOOR) ? 1 : 0) | (tile->isDiscovered(O_WESTWALL) ? 2 : 0) | (tile->isDiscovered(O_NORTHWALL) ? 4 : 0);
		if (bits == 0) continue;
		out << (first ? "" : ",") << "[" << index << "," << bits << "]";
		first = false;
	}
	out << "]}";
	return out.str();
}

// The legal actions (S19b) of each unit of the player's faction that is in play, by ID: the buttons of the selected unit's panel (walk, kneel, up and down), the reachable
// tiles with their costs, the paths the preview shows to three tiles of the unit's own reach and to the first hostile unit's tile, and the action menu of each hand and
// the skill menu, read from the reference's own ActionMenuState and SkillMenuState constructors. A line's accuracy is the one addItem computes.
Game *oracleGame = nullptr;

bool shownAccuracy(BattleActionType ba)
{
	return ba == BA_THROW || ba == BA_AIMEDSHOT || ba == BA_SNAPSHOT || ba == BA_AUTOSHOT || ba == BA_LAUNCH || ba == BA_HIT;
}

std::string menuRecord(BattleAction &action, std::vector<BattleActionType> *aimed = nullptr)
{
	std::ostringstream out;
	out << "[";
	ActionMenuState *menu = new ActionMenuState(&action, 0, 0);
	bool first = true;
	for (ActionMenuItem *line : menu->*Get(MenuLines()))
	{
		if (!line->getVisible()) continue;
		BattleActionType ba = line->getAction();
		if (aimed && (ba == BA_THROW || ba == BA_AUTOSHOT || ba == BA_SNAPSHOT || ba == BA_AIMEDSHOT)) aimed->push_back(ba);
		int accuracy = shownAccuracy(ba) ? BattleUnit::getFiringAccuracy(BattleActionAttack::GetBeforeShoot(ba, action.actor, action.weapon), oracleGame->getMod()) : 0;
		out << (first ? "" : ",") << "[" << static_cast<int>(ba) << "," << line->getTUs() << "," << accuracy << "]";
		first = false;
	}
	delete menu;
	out << "]";
	return out.str();
}

// The aim at a tile (S19b2, S19b3): the number the cursor of Map::drawTerrain shows for the weapon's action at the tile: the classic cursor (Map.cpp:1409-1504,
// battleRealisticAccuracy off) or the realistic one (Map.cpp:1506-1683, on; the record's "cursor" says which one the options select). The cursor's own
// code reads the draw state, so its arithmetic is repeated here from the reference's own functions, step by step. Left out, as no part of the number: the debug mode
// (Map.cpp:1414 also takes a unit that is not visible in it; the harness's battle is never in it), the Ctrl key (never pressed headless), the cursor's caches, and the
// conditions that only decide whether the number is drawn (_showInfoOnCursor, oxceDisableInfoOnThrowCursor) and its colour.
int classicCursor(SavedBattleGame *battle, BattleAction &action, Tile *tile)
{
	const RuleItem *weapon = action.weapon->getRules();
	Mod *mod = oracleGame->getMod();
	BattleUnit *unit = tile->getUnit();
	int targetSize = 1;
	if (unit && unit->getVisible()) targetSize = unit->getArmor()->getSize();
	auto attack = BattleActionAttack::GetBeforeShoot(action);
	int distanceSq = action.actor->distance3dToPositionSq(tile->getPosition());
	int distance = (int)std::ceil(sqrt(float(distanceSq)));
	int accuracy = BattleUnit::getFiringAccuracy(attack, mod);
	int upperLimit, lowerLimit;
	int dropoff = weapon->calculateLimits(upperLimit, lowerLimit, battle->getDepth(), action.type);
	if (distance > upperLimit) accuracy -= (distance - upperLimit) * dropoff;
	else if (distance < lowerLimit) accuracy -= (lowerLimit - distance) * dropoff;
	int noLOSAccuracyPenalty = weapon->getNoLOSAccuracyPenalty(mod);
	if (noLOSAccuracyPenalty != -1)
	{
		bool hasLOS = (unit && unit->getVisible()) ? battle->getTileEngine()->visible(action.actor, tile) : battle->getTileEngine()->isTileInLOS(&action, tile, true);
		if (!hasLOS) accuracy = accuracy * noLOSAccuracyPenalty / 100;
	}
	bool outOfRange = (action.type == BA_THROW) ? weapon->isOutOfThrowRange(distanceSq, battle->getDepth()) : weapon->isOutOfRange(distanceSq);
	if (accuracy <= 0 || outOfRange) accuracy = 0;
	if (Options::useChanceToHit) accuracy = Projectile::getHitChance(distance, accuracy, mod->getHitChancesTable(targetSize));
	return accuracy;
}

// The realistic cursor's number (Map.cpp:1506-1683): 0 for the shooter's own tile, where the cursor shows nothing.
int realisticCursor(SavedBattleGame *battle, BattleAction &action, Tile *tile)
{
	const RuleItem *weapon = action.weapon->getRules();
	Mod *mod = oracleGame->getMod();
	BattleUnit *unit = tile->getUnit();
	BattleUnit *shooterUnit = action.actor;
	if (unit && unit == shooterUnit) return 0;
	int targetSize = 1;
	if (unit && unit->getVisible()) targetSize = unit->getArmor()->getSize();
	auto attack = BattleActionAttack::GetBeforeShoot(action);
	const Mod::AccuracyModConfig *AccuracyMod = mod->getAccuracyModConfig();
	auto *ammo = attack.damage_item;
	const RuleItem *ammoRule = (ammo != nullptr) ? ammo->getRules() : nullptr;
	bool isShotgun = ammoRule && ammoRule->getShotgunPellets() != 0 && ammoRule->getDamageType()->isDirect();
	bool isArcingShot = action.weapon->getArcingShot(action.type);
	bool isSpray = action.sprayTargeting;
	bool disableRA = isShotgun || isArcingShot || isSpray;
	double maxExposure = 0.0;
	int maxVoxels = 0;
	int distanceVoxels = 0;
	Tile *targetTile = nullptr;
	std::vector<Position> exposedVoxels;
	if (unit && unit->getVisible())
	{
		targetSize = unit->getArmor()->getSize();
		targetTile = unit->getTile();
		action.target = unit->getPosition();
		Position selectedOrigin = TileEngine::invalid;
		std::vector<BattleActionOrigin> originTypes;
		originTypes.push_back(BattleActionOrigin::CENTRE);
		if (Options::oxceEnableOffCentreShooting)
		{
			originTypes.push_back(BattleActionOrigin::LEFT);
			originTypes.push_back(BattleActionOrigin::RIGHT);
		}
		for (const auto &relPos : originTypes)
		{
			exposedVoxels.clear();
			action.relativeOrigin = relPos;
			Position origin = battle->getTileEngine()->getOriginVoxel(action, shooterUnit->getTile());
			double exposure = battle->getTileEngine()->checkVoxelExposure(&origin, targetTile, shooterUnit, false, &exposedVoxels, nullptr, false);
			if (relPos == BattleActionOrigin::CENTRE || (int)exposedVoxels.size() > maxVoxels)
			{
				selectedOrigin = origin;
				maxVoxels = exposedVoxels.size();
				maxExposure = exposure;
			}
		}
		action.relativeOrigin = BattleActionOrigin::CENTRE;
		distanceVoxels = unit->distance3dToPositionPrecise(selectedOrigin) - shooterUnit->getRadiusVoxels();
	}
	else
	{
		action.relativeOrigin = BattleActionOrigin::CENTRE;
		action.target = tile->getPosition();
		Position targetPos = action.target.toVoxel();
		Position origin = battle->getTileEngine()->getOriginVoxel(action, shooterUnit->getTile());
		targetTile = battle->getTile(action.target);
		bool isPlayer = (shooterUnit->getFaction() == FACTION_PLAYER);
		targetPos = battle->getTileEngine()->adjustTargetVoxelFromTileType(&origin, targetTile, shooterUnit, isPlayer);
		distanceVoxels = Position::distance(origin, targetPos) - shooterUnit->getRadiusVoxels();
	}
	double accuracy = static_cast<double>(BattleUnit::getFiringAccuracy(attack, mod));
	double distanceFloat = (double)distanceVoxels / Position::TileXY;
	int upperLimit, lowerLimit;
	int dropoff = weapon->calculateLimits(upperLimit, lowerLimit, battle->getDepth(), action.type);
	if (distanceFloat > upperLimit) accuracy -= (distanceFloat - upperLimit) * dropoff;
	else if (distanceFloat < lowerLimit) accuracy -= (lowerLimit - distanceFloat) * dropoff;
	int noLOSAccuracyPenalty = weapon->getNoLOSAccuracyPenalty(mod);
	if (noLOSAccuracyPenalty != -1)
	{
		bool hasLOS = (unit && unit->getVisible()) ? battle->getTileEngine()->visible(action.actor, tile) : battle->getTileEngine()->isTileInLOS(&action, tile, false);
		if (!hasLOS) accuracy *= (double)noLOSAccuracyPenalty / 100.0;
	}
	int snipingBonus = (round(accuracy) > 100 ? round((accuracy - 100) / 2) : 0);
	bool isSniperShot = (snipingBonus > 0 && !disableRA);
	bool coverHasEffect = AccuracyMod->coverEfficiency[(int)Options::battleRealisticCoverEfficiency];
	if (unit && maxVoxels > 0 && coverHasEffect && !disableRA)
	{
		double coverEfficiencyCoeff = AccuracyMod->coverEfficiency[(int)Options::battleRealisticCoverEfficiency] / 100.0;
		accuracy = accuracy * coverEfficiencyCoeff * maxExposure + accuracy * (1.0 - coverEfficiencyCoeff);
	}
	int accuracyInteger = round(accuracy);
	int distance = round(distanceFloat);
	if (distance < 1) distance = 1;
	accuracyInteger = Projectile::getHitChance(distance, accuracyInteger, mod->getHitChancesTable(targetSize));
	if (Options::battleRealisticImprovedAimed && isSniperShot) accuracyInteger += snipingBonus;
	int distanceSq = action.actor->distance3dToPositionSq(tile->getPosition());
	if (weapon->isOutOfRange(distanceSq)) accuracyInteger = 0;
	return accuracyInteger;
}

std::string aimRecord(SavedBattleGame *battle, BattleUnit *unit, BattleItem *weapon, const std::vector<BattleActionType> &types, const std::vector<Position> &targets)
{
	std::ostringstream out;
	out << "[";
	bool first = true;
	for (BattleActionType type : types)
	{
		for (const Position &position : targets)
		{
			Tile *tile = battle->getTile(position);
			if (!tile) continue;
			BattleAction action;
			action.actor = unit;
			action.weapon = weapon;
			action.type = type;
			action.target = position;
			out << (first ? "" : ",") << "[" << static_cast<int>(type) << "," << battle->getTileIndex(position) << "," << (Options::battleRealisticAccuracy ? realisticCursor(battle, action, tile) : classicCursor(battle, action, tile)) << "]";
			first = false;
		}
	}
	out << "]";
	return out.str();
}

std::string skillRecord(BattleUnit *unit)
{
	std::ostringstream out;
	out << "[";
	BattleAction action;
	action.actor = unit;
	action.weapon = nullptr;
	action.type = BA_NONE;
	SkillMenuState *menu = new SkillMenuState(&action, 0, 0);
	bool first = true;
	for (ActionMenuItem *line : menu->*Get(MenuLines()))
	{
		if (!line->getVisible()) continue;
		const RuleSkill *skill = line->getSkill();
		BattleActionType ba = line->getAction();
		BattleAction probe;
		probe.actor = unit;
		probe.skillRules = skill;
		probe.type = ba;
		(menu->*Get(SkillWeapon()))(&probe, skill);
		bool shows = probe.weapon && shownAccuracy(ba);
		int accuracy = shows ? BattleUnit::getFiringAccuracy(BattleActionAttack::GetBeforeShoot(ba, unit, probe.weapon, skill), oracleGame->getMod()) : 0;
		// The port names a skill's action only for the target modes its skill menu knows; the others have none.
		bool known = ba == BA_TURN || ba == BA_WALK || ba == BA_KNEEL || ba == BA_RETHINK || ba == BA_CQB || ba == BA_PRIME || ba == BA_UNPRIME || ba == BA_THROW || ba == BA_AUTOSHOT
			|| ba == BA_SNAPSHOT || ba == BA_AIMEDSHOT || ba == BA_LAUNCH || ba == BA_HIT || ba == BA_USE || ba == BA_MINDCONTROL || ba == BA_PANIC;
		out << (first ? "" : ",") << "[" << quote(skill->getType()) << "," << (known ? static_cast<int>(ba) : -1) << "," << (probe.weapon ? probe.weapon->getId() : -1) << ","
			<< (shows ? "true" : "false") << "," << accuracy << "," << line->getTUs() << "," << unit->getActionTUs(ba, skill).Mana << "]";
		first = false;
	}
	delete menu;
	out << "]";
	return out.str();
}

std::string pathRecord(SavedBattleGame *battle, BattleUnit *unit, Position target)
{
	Pathfinding *pathfinding = battle->getPathfinding();
	pathfinding->calculate(unit, target, BAM_NORMAL);
	std::vector<int> directions(pathfinding->getPath().rbegin(), pathfinding->getPath().rend());
	std::ostringstream out;
	out << "{\"target\":[" << target.x << "," << target.y << "," << target.z << "],\"directions\":[";
	for (size_t i = 0; i < directions.size(); ++i) out << (i ? "," : "") << directions[i];
	// The markers the preview leaves on the tiles: the time units and energy left after each step (refreshPath).
	std::ostringstream left;
	std::ostringstream colors;
	pathfinding->previewPath();
	int size = unit->getArmor()->getSize() - 1;
	Position position = unit->getPosition();
	for (size_t i = 0; i < directions.size(); ++i)
	{
		position = pathfinding->getTUCost(position, directions[i], unit, nullptr, BAM_NORMAL).pos;
		Tile *tile = battle->getTile(position + Position(size, size, 0));
		left << (i ? "," : "") << "[" << tile->getTUMarker() << "," << tile->getEnergyMarker() << "]";
		// The marker's colour as the port's BattlePathMarker numbers it: green 0, yellow 1, red 2.
		colors << (i ? "," : "") << (tile->getMarkerColor() == Pathfinding::green ? 0 : tile->getMarkerColor() == Pathfinding::yellow ? 1 : 2);
	}
	pathfinding->removePreview();
	out << "],\"left\":[" << left.str() << "],\"markers\":[" << colors.str() << "]}";
	return out.str();
}

// The field of view (S19c): every unit in play by ID gets a full calculateFOV (the tiles and the units it sees), and the tile indexes it ends up seeing are listed ascending.
// A save's discovered tiles hold whatever the game saw, so a difference between the two engines' lines of sight only shows once a unit's view is recalculated.
std::string fovRecord(SavedBattleGame *battle)
{
	std::vector<BattleUnit*> sortedUnits = *battle->getUnits();
	std::sort(sortedUnits.begin(), sortedUnits.end(), [](BattleUnit *a, BattleUnit *b) { return a->getId() < b->getId(); });
	std::ostringstream out;
	// The tiles a unit stands on: a sampled view lists no unit's tile, since the tile of a unit that spots another (getSightOriginVoxel reads the unit's own tile, not its position) is the unit's real one.
	std::set<int> occupied;
	for (auto *other : sortedUnits)
		if (!other->isOut() && other->getPosition().x >= 0)
			for (int x = 0; x < other->getArmor()->getSize(); ++x)
				for (int y = 0; y < other->getArmor()->getSize(); ++y)
					occupied.insert(battle->getTileIndex(other->getPosition() + Position(x, y, 0)));
	// The visibility blockage cache the lines of sight are tested against (blockDir, bigWall, height by tile), after the load's lighting.
	const auto &blocks = (*battle->getTileEngine()).*Get(BlockCacheTag());
	out << "{\"cache\":[";
	for (size_t i = 0; i < blocks.size(); ++i) out << (i ? "," : "") << "[" << blocks[i].blockDir << "," << (int)blocks[i].bigWall << "," << (int)blocks[i].height << "]";
	out << "],\"units\":[";
	bool first = true;
	for (auto *unit : sortedUnits)
	{
		if (unit->isOut() || unit->getPosition().x < 0) continue;
		battle->getTileEngine()->calculateFOV(unit);
		std::vector<int> tiles;
		for (auto *tile : *unit->getVisibleTiles()) tiles.push_back(battle->getTileIndex(tile->getPosition()));
		std::sort(tiles.begin(), tiles.end());
		out << (first ? "" : ",") << "{\"unit\":" << unit->getId() << ",\"tiles\":[";
		for (size_t i = 0; i < tiles.size(); ++i) out << (i ? "," : "") << tiles[i];
		out << "]";
		// The same view from three tiles of the unit's reach (the quarter, the middle and the three quarters of the reachable tiles by cost) at the unit's own facing: the discovered tiles of a
		// walk are the views from the tiles it passes, which the unit's own tile does not show.
		out << ",\"from\":[";
		if (unit->getFaction() == FACTION_PLAYER && unit->getArmor()->allowsMoving())
		{
			bool ranOut = false;
			std::vector<std::vector<int>> byCost;
			for (auto *node : battle->getPathfinding()->findReachablePathFindingNodes(unit, BattleActionCost(), ranOut))
				byCost.push_back({node->getTUCost(false).time, node->getTUCost(false).energy, battle->getTileIndex(node->getPosition())});
			std::sort(byCost.begin(), byCost.end());
			const Position origin = unit->getPosition();
			bool firstFrom = true;
			if (byCost.size() >= 4)
				for (size_t quarter = 1; quarter <= 3; ++quarter)
				{
					int index = byCost[byCost.size() * quarter / 4][2];
					Position at(index % battle->getMapSizeX(), (index / battle->getMapSizeX()) % battle->getMapSizeY(), index / (battle->getMapSizeX() * battle->getMapSizeY()));
					unit->setPosition(at);
					// The tiles only: a view of the units from a tile the unit is not on would spot from the wrong tile (getSightOriginVoxel reads getTile()) and leave spotted lists no game reaches.
					battle->getTileEngine()->calculateFOV(unit, true, false);
					std::vector<int> seen;
					for (auto *tile : *unit->getVisibleTiles()) if (!occupied.count(battle->getTileIndex(tile->getPosition()))) seen.push_back(battle->getTileIndex(tile->getPosition()));
					std::sort(seen.begin(), seen.end());
					out << (firstFrom ? "" : ",") << "{\"tile\":" << index << ",\"tiles\":[";
					for (size_t i = 0; i < seen.size(); ++i) out << (i ? "," : "") << seen[i];
					out << "]}";
					firstFrom = false;
				}
			unit->setPosition(origin);
			battle->getTileEngine()->calculateFOV(unit);
		}
		out << "]}";
		first = false;
	}
	out << "]}";
	return out.str();
}

std::string legalRecord(SavedBattleGame *battle)
{
	std::vector<BattleUnit*> sortedUnits = *battle->getUnits();
	std::sort(sortedUnits.begin(), sortedUnits.end(), [](BattleUnit *a, BattleUnit *b) { return a->getId() < b->getId(); });
	Pathfinding *pathfinding = battle->getPathfinding();
	BattleUnit *hostile = nullptr, *seen = nullptr;
	for (auto *unit : sortedUnits)
	{
		if (!hostile && unit->getFaction() == FACTION_HOSTILE && !unit->isOut() && unit->getPosition().x >= 0) hostile = unit;
		if (!seen && unit->getFaction() == FACTION_HOSTILE && !unit->isOut() && unit->getPosition().x >= 0 && unit->getVisible()) seen = unit;
	}
	std::ostringstream out;
	out << "[";
	bool first = true;
	for (auto *unit : sortedUnits)
	{
		if (unit->getFaction() != FACTION_PLAYER || unit->isOut() || unit->getPosition().x < 0) continue;
		bool walks = unit->getArmor()->allowsMoving();
		out << (first ? "" : ",") << "{\"unit\":" << unit->getId() << ",\"walk\":" << (walks ? "true" : "false") << ",\"kneel\":"
			<< ((unit->getArmor()->allowsKneeling(unit->getType() == "SOLDIER") && !unit->isFloating()) ? "true" : "false")
			// The up and down buttons enable on validateUpDown alone (btnUnitUpClick).
			<< ",\"up\":" << (pathfinding->validateUpDown(unit, unit->getPosition(), Pathfinding::DIR_UP) ? "true" : "false")
			<< ",\"down\":" << (pathfinding->validateUpDown(unit, unit->getPosition(), Pathfinding::DIR_DOWN) ? "true" : "false") << ",\"reachable\":[";
		first = false;
		// The nodes by tile index (the reference's own order of equal costs is undefined, Pathfinding.cpp's MinNodeCosts), and the targets from them by cost, then index.
		std::vector<std::vector<int>> nodes;
		if (walks)
		{
			bool ranOut = false;
			for (auto *node : pathfinding->findReachablePathFindingNodes(unit, BattleActionCost(), ranOut))
				nodes.push_back({battle->getTileIndex(node->getPosition()), node->getTUCost(false).time, node->getTUCost(false).energy});
		}
		std::sort(nodes.begin(), nodes.end());
		for (size_t i = 0; i < nodes.size(); ++i) out << (i ? "," : "") << "[" << nodes[i][0] << "," << nodes[i][1] << "," << nodes[i][2] << "]";
		std::vector<std::vector<int>> byCost;
		for (const auto &node : nodes) byCost.push_back({node[1], node[2], node[0]});
		std::sort(byCost.begin(), byCost.end());
		std::vector<Position> targets;
		auto positionOf = [&](int index) { return Position(index % battle->getMapSizeX(), (index / battle->getMapSizeX()) % battle->getMapSizeY(), index / (battle->getMapSizeX() * battle->getMapSizeY())); };
		if (byCost.size() > 1) { targets.push_back(positionOf(byCost.back()[2])); targets.push_back(positionOf(byCost[byCost.size() / 2][2])); targets.push_back(positionOf(byCost[1][2])); }
		if (walks && hostile) targets.push_back(hostile->getPosition());
		out << "],\"paths\":[";
		for (size_t i = 0; i < targets.size(); ++i) out << (i ? "," : "") << pathRecord(battle, unit, targets[i]);
		// The targets of the aims: the first hostile unit's tile, the first visible hostile unit's (the cursor's visible-unit branch, its size and its line of sight), two
		// tiles of the unit's reach (the middle and the farthest by cost) and the map corner farthest from the unit on its level (out of range, then the first by index).
		std::vector<Position> aimTargets;
		if (hostile) aimTargets.push_back(hostile->getPosition());
		if (seen) aimTargets.push_back(seen->getPosition());
		if (byCost.size() > 1) { aimTargets.push_back(positionOf(byCost[byCost.size() / 2][2])); aimTargets.push_back(positionOf(byCost.back()[2])); }
		{
			Position farthest;
			int farthestDistance = -1;
			for (int y : {0, battle->getMapSizeY() - 1})
				for (int x : {0, battle->getMapSizeX() - 1})
				{
					Position corner(x, y, unit->getPosition().z);
					int distance = unit->distance3dToPositionSq(corner);
					if (distance > farthestDistance) { farthestDistance = distance; farthest = corner; }
				}
			if (farthestDistance >= 0) aimTargets.push_back(farthest);
		}
		out << "],\"hands\":[";
		bool firstHand = true;
		for (int hand = 0; hand < 2; ++hand)
		{
			BattleItem *weapon = hand == 0 ? unit->getRightHandWeapon() : unit->getLeftHandWeapon();
			if (!weapon) continue;
			BattleAction action;
			action.actor = unit;
			action.weapon = weapon;
			std::vector<BattleActionType> aimed;
			std::string menu = menuRecord(action, &aimed);
			out << (firstHand ? "" : ",") << "{\"hand\":" << (hand == 0 ? "\"right\"" : "\"left\"") << ",\"item\":" << weapon->getId() << ",\"menu\":" << menu
				<< ",\"cursor\":" << (Options::battleRealisticAccuracy ? "\"realistic\"" : "\"classic\"") << ",\"aims\":"
				<< aimRecord(battle, unit, weapon, aimed, aimTargets) << "}";
			firstHand = false;
		}
		out << "],\"skills\":" << (unit->getGeoscapeSoldier() ? skillRecord(unit) : "[]") << "}";
	}
	out << "]";
	return out.str();
}

// The transitions (S19c): the scenario's "step" lines, each a deterministic command of the player's turn, then the state loop run until the battle is idle on the player's side.
// A step chooses its unit and target by a rule the port repeats from its own state (BattleOracleRecord.BuildTransitions): the first unit of the player's faction in play by ID that
// can do it, and for the turn and the walk the first hostile unit's tile and the middle tile of the unit's reach by cost.
//   kneel   the first unit whose armor allows kneeling and that does not float (BattlescapeGame::kneel, btnKneelClick)
//   turn    the first unit, towards the first hostile unit in play (secondaryAction: UnitTurnBState)
//   walk    the first unit with more than one reachable tile, to the middle tile of its reach by cost (primaryAction: UnitWalkBState)
//   door    the first unit with a reachable tile (by cost, as the walk's) whose path enters or starts on a tile with a closed door part (a swinging door, or a UFO door without its frame set), walked to that tile as the walk step does; the record's doors count the closed door parts of the map
//   updown  the first unit whose up button is enabled, else its down button (cancelAllActions and moveUpDown, as btnUnitUpClick does)
//   reserve the aimed shot reserve and kneelreserve the kneel reserve, as the buttons set them (setTUReserved, setKneelReserved), for the first unit (the reference needs none)
//   prime   the first hand (right, then left) of the first unit whose action menu offers the priming, primed as the menu and handleNonTargetAction do
//   endturn requestEndTurn(false), then the hostile turn and the next turn's start, with NextTurnState closed through close
// The loop is BattlescapeState::think and handleState without the timers: a busy battle runs handleState (and every eighth time the animation tick), an idle one on another side than the player's runs
// BattlescapeGame::think (the AI, and the player's panicking units), a NextTurnState on top is closed, and any other state stops the capture with its type. The
// panic of the player's units is the reference's own at the first step of a save loaded after turn 1 (BattlescapeGame::init arms it): the port's load runs it too (CampaignBattles.RunLoadedPanics),
// and the record masks what a draw decides.
// It returns true when the battle ended instead (a DebriefingState on top: the outcome is S19d's, so the step records "ended" and nothing else).
int confirmations = 0; // S19j: the fatal wounds windows (ConfirmEndMissionState) the drive confirmed with their OK button
std::string endState; // S19d: what the battle ended on: "DebriefingState", or "BriefingState" (a next stage) or "CutsceneState" (an ending cutscene), which are not run
bool drive(Game &game, State *&initialised)
{
	for (long guard = 0; guard < 300000; ++guard)
	{
		State *top = states(game).back();
		if (dynamic_cast<BriefingState*>(top)) { endState = "BriefingState"; return true; }
		if (dynamic_cast<CutsceneState*>(top)) { endState = "CutsceneState"; return true; }
		// S19f: an ironman game's ending (BattlescapeState.cpp:3683-3686) pushes its autosave over the cutscene: the save is not written, the cutscene is the end state.
		if (dynamic_cast<SaveGameState*>(top)) { game.popState(); continue; }
		if (top != initialised) { initialised = top; top->init(); top->resetAll(); }
		if (dynamic_cast<NextTurnState*>(top)) { static_cast<NextTurnState*>(top)->close(); continue; }
		// S19f2b: the pre-battle inventory of a next stage (BriefingState::btnOkClick pushes it over the first NextTurnState): its OK button starts the first turn (SavedBattleGame::startFirstTurn).
		if (dynamic_cast<InventoryState*>(top)) { static_cast<InventoryState*>(top)->btnOkClick(nullptr); continue; }
		// A message box (a panic, a reinforcement, a bonus, a notice that a unit died or fell unconscious) is dismissed.
		if (dynamic_cast<InfoboxState*>(top) || dynamic_cast<InfoboxOKState*>(top)) { game.popState(); continue; }
		if (dynamic_cast<DebriefingState*>(top)) { endState = "DebriefingState"; return true; }
		// The fatal wounds window of an auto-ended mission (battleAutoEnd): its OK button, which requests the end of the turn again.
		if (dynamic_cast<ConfirmEndMissionState*>(top)) { ++confirmations; static_cast<ConfirmEndMissionState*>(top)->btnOkClick(nullptr); continue; }
		BattlescapeState *state = dynamic_cast<BattlescapeState*>(top);
		if (!state) throw std::runtime_error(std::string("unexpected state on top: ") + typeid(*top).name());
		BattlescapeGame *bg = state->getBattleGame();
		SavedBattleGame *battle = bg->getSave();
		if (guard % 20000 == 19999 && std::getenv("ORACLE_TRACE"))
		{
			std::list<BattleState*> &queue = bg->*Get(GameBattleStates());
			std::cerr << "oracle: drive " << guard << " turn " << battle->getTurn() << " side " << battle->getSide() << " states " << queue.size()
				<< (queue.empty() || !queue.front() ? std::string(" front none") : std::string(" front ") + typeid(*queue.front()).name()) << std::endl;
		}
		if (bg->isBusy()) { if (guard % 8 == 0) state->animate(); /* the animation timer's tick: a UFO door opens by the tiles' animation, which a walk waits for */ bg->handleState(); continue; }
		// The player's side idles once its panicking units are handled (BattlescapeGame::think's own, which UnitTurnBState and UnitWalkBState wait for).
		if (battle->getSide() != FACTION_PLAYER || battle->getUnitsFalling() || !bg->getPanicHandled()) { bg->think(); continue; }
		return false;
	}
	{
		BattlescapeGame *bg = static_cast<BattlescapeState*>(states(game).back())->getBattleGame();
		std::list<BattleState*> &queue = bg->*Get(GameBattleStates());
		throw std::runtime_error("the battle does not settle: turn " + std::to_string(bg->getSave()->getTurn()) + " side " + std::to_string(bg->getSave()->getSide()) + " states " + std::to_string(queue.size())
			+ (queue.empty() || !queue.front() ? std::string(" front none") : std::string(" front ") + typeid(*queue.front()).name()));
	}
}

// A closed door part: a swinging door part (the tile's isDoor) or a UFO door part whose frame is not set (Tile::openDoor's two cases).
int closedDoorParts(Tile *tile)
{
	int count = 0;
	if (!tile) return 0;
	for (int part = 0; part < 4; ++part)
		if (tile->isDoor(static_cast<TilePart>(part)) || (tile->isUfoDoor(static_cast<TilePart>(part)) && !tile->isUfoDoorOpen(static_cast<TilePart>(part)))) count++;
	return count;
}

bool hasClosedDoor(Tile *tile)
{
	return closedDoorParts(tile) > 0;
}

int closedDoors(SavedBattleGame *battle)
{
	int count = 0;
	for (int index = 0; index < battle->getMapSizeXYZ(); ++index)
		count += closedDoorParts(battle->getTile(index));
	return count;
}

// The reference's own save of the game as it stands (SavedGame::save, the body after the header), as the text the port's writer is compared with after masks (S19i): a battle in play holds
// the whole campaign and the battleGame node, a finished one the campaign alone.
std::string saveText(Game &game)
{
	const std::string name = "oracle-save.tmp";
	game.getSavedGame()->save(name, game.getMod());
	std::ifstream in(Options::getMasterUserFolder() + name, std::ios::binary);
	std::ostringstream text;
	text << in.rdbuf();
	in.close();
	std::remove((Options::getMasterUserFolder() + name).c_str());
	const std::string all = text.str();
	const size_t body = all.find("\n---\n");
	return quote(body == std::string::npos ? all : all.substr(body + 5));
}

std::string transitionsRecord(SavedBattleGame *battle, const std::vector<std::string> &steps, State *&initialised)
{
	std::ostringstream out;
	out << "[";
	BattlescapeGame *bg = battle->getBattleGame();
	Pathfinding *pathfinding = battle->getPathfinding();
	for (size_t number = 0; number < steps.size(); ++number)
	{
		const std::string &name = steps[number];
		std::vector<BattleUnit*> players;
		BattleUnit *hostile = nullptr;
		std::vector<BattleUnit*> sortedUnits = *battle->getUnits();
		std::sort(sortedUnits.begin(), sortedUnits.end(), [](BattleUnit *a, BattleUnit *b) { return a->getId() < b->getId(); });
		for (auto *unit : sortedUnits)
		{
			if (unit->isOut() || unit->getPosition().x < 0) continue;
			if (unit->getFaction() == FACTION_PLAYER) players.push_back(unit);
			else if (unit->getFaction() == FACTION_HOSTILE && !hostile) hostile = unit;
		}
		BattleUnit *actor = nullptr;
		Position target(-1, -1, -1);
		int direction = 0;
		BattleItem *weapon = nullptr;
		BattleItem *primedItem = nullptr;
		for (auto *unit : players)
		{
			if (name == "kneel") { if (unit->getArmor()->allowsKneeling(unit->getType() == "SOLDIER") && !unit->isFloating()) { actor = unit; break; } }
			else if (name == "turn") { if (hostile) { actor = unit; target = hostile->getPosition(); } break; }
			else if (name == "walk")
			{
				if (!unit->getArmor()->allowsMoving()) continue;
				bool ranOut = false;
				std::vector<std::vector<int>> byCost;
				for (auto *node : pathfinding->findReachablePathFindingNodes(unit, BattleActionCost(), ranOut))
					byCost.push_back({node->getTUCost(false).time, node->getTUCost(false).energy, battle->getTileIndex(node->getPosition())});
				std::sort(byCost.begin(), byCost.end());
				if (byCost.size() < 2) continue;
				int index = byCost[byCost.size() / 2][2];
				target = Position(index % battle->getMapSizeX(), (index / battle->getMapSizeX()) % battle->getMapSizeY(), index / (battle->getMapSizeX() * battle->getMapSizeY()));
				actor = unit;
				break;
			}
			else if (name == "door")
			{
				if (!unit->getArmor()->allowsMoving()) continue;
				bool ranOut = false;
				std::vector<std::vector<int>> byCost;
				for (auto *node : pathfinding->findReachablePathFindingNodes(unit, BattleActionCost(), ranOut))
					byCost.push_back({node->getTUCost(false).time, node->getTUCost(false).energy, battle->getTileIndex(node->getPosition())});
				std::sort(byCost.begin(), byCost.end());
				for (const auto &node : byCost)
				{
					int index = node[2];
					Position candidate(index % battle->getMapSizeX(), (index / battle->getMapSizeX()) % battle->getMapSizeY(), index / (battle->getMapSizeX() * battle->getMapSizeY()));
					if (candidate == unit->getPosition()) continue;
					pathfinding->calculate(unit, candidate, BAM_NORMAL);
					std::vector<int> directions(pathfinding->getPath().rbegin(), pathfinding->getPath().rend());
					if (directions.empty()) continue;
					Position position = unit->getPosition();
					bool crosses = hasClosedDoor(battle->getTile(position));
					for (size_t i = 0; i < directions.size() && !crosses; ++i)
					{
						position = pathfinding->getTUCost(position, directions[i], unit, nullptr, BAM_NORMAL).pos;
						crosses = hasClosedDoor(battle->getTile(position));
					}
					if (crosses) { target = candidate; actor = unit; break; }
				}
				if (actor) break;
			}
			else if (name == "updown")
			{
				if (pathfinding->validateUpDown(unit, unit->getPosition(), Pathfinding::DIR_UP)) { actor = unit; direction = Pathfinding::DIR_UP; break; }
				if (pathfinding->validateUpDown(unit, unit->getPosition(), Pathfinding::DIR_DOWN)) { actor = unit; direction = Pathfinding::DIR_DOWN; break; }
			}
			else if (name == "reserve" || name == "kneelreserve") { actor = unit; break; }
			else if (name == "prime")
			{
				// The first hand (right, then left) whose action menu offers the priming (ActionMenuState's own lines).
				for (int hand = 0; hand < 2 && !weapon; ++hand)
				{
					BattleItem *held = hand == 0 ? unit->getRightHandWeapon() : unit->getLeftHandWeapon();
					if (!held) continue;
					BattleAction probe;
					probe.actor = unit;
					probe.weapon = held;
					ActionMenuState *menu = new ActionMenuState(&probe, 0, 0);
					bool offered = false;
					for (ActionMenuItem *line : menu->*Get(MenuLines())) if (line->getVisible() && line->getAction() == BA_PRIME) offered = true;
					delete menu;
					if (offered) weapon = held;
				}
				if (weapon) { actor = unit; break; }
			}
			else if (name == "endturn") { actor = unit; break; }
			else throw std::runtime_error("unknown step: " + name);
		}
		out << (number ? "," : "") << "{\"step\":" << quote(name) << ",\"unit\":" << (actor ? actor->getId() : -1) << ",\"target\":[" << target.x << "," << target.y << "," << target.z << "]";
		if (actor)
		{
			battle->setSelectedUnit(actor);
			if (std::getenv("ORACLE_TRACE")) std::cerr << "oracle: step " << name << " unit " << actor->getId() << std::endl;
			if (name == "kneel") bg->kneel(actor);
			else if (name == "turn") bg->secondaryAction(target);
			else if (name == "walk" || name == "door") { for (int click = 0; click < 2 && !bg->isBusy(); ++click) bg->primaryAction(target); }
			else if (name == "updown") { bg->cancelAllActions(); bg->moveUpDown(actor, direction); }
			else if (name == "reserve") bg->setTUReserved(BA_AIMEDSHOT); // btnReserveClick's aimed button
			else if (name == "kneelreserve") bg->setKneelReserved(!bg->getKneelReserved()); // btnReserveKneelClick
			else if (name == "prime")
			{
				// ActionMenuState::btnActionMenuItemClick and handleAction for BA_PRIME, then the state's pop: a settable fuse is the two turns the port's step sets (PrimeGrenadeState's choice), any other the item's default.
				BattleAction *current = bg->getCurrentAction();
				current->actor = actor;
				current->weapon = weapon;
				current->skillRules = nullptr;
				current->type = BA_PRIME;
				current->updateTU();
				current->result = "";
				std::string message = "STR_UNKNOWN";
				if (actor->getOriginalFaction() == FACTION_PLAYER && !oracleGame->getSavedGame()->isResearched(weapon->getRules()->getRequirements())) current->result = "STR_UNABLE_TO_USE_ALIEN_ARTIFACT_UNTIL_RESEARCHED";
				else if (!battle->canUseWeapon(weapon, actor, false, BA_PRIME, &message)) current->result = message;
				else current->value = weapon->getRules()->getFuseTimerType() == BFT_SET ? 2 : weapon->getRules()->getFuseTimerDefault();
				current->targeting = false;
				bg->handleNonTargetAction();
				primedItem = weapon;
			}
			else bg->requestEndTurn(false);
			if (drive(*oracleGame, initialised)) { out << ",\"ended\":true}"; break; }
		}
		// What the step set: the reserve (the saved time unit reserve and the kneel reserve) and the primed item's fuse.
		out << ",\"reserve\":[" << static_cast<int>(battle->getTUReserved()) << "," << (battle->getKneelReserved() ? 1 : 0) << "],\"item\":" << (primedItem ? primedItem->getId() : -1)
			<< ",\"fuse\":" << (primedItem ? primedItem->getFuseTimer() : -1) << ",\"doors\":" << closedDoors(battle);
		out << ",\"battle\":" << battleRecord(battle) << ",\"save\":" << saveText(*oracleGame) << "}";
	}
	out << "]";
	return out.str();
}

// The outcome (S19d): from the loaded battle (after the first think), either the abort (the abort button's AbortMissionState::btnOkClick: the battle aborted and finishBattle(true, the units in the
// exit)) or the forced win (every primed item defused, every hostile unit still in play killed by the player, BattleUnit::instaKill and killedBy(FACTION_PLAYER), then the player's end of the turn, which records the win,
// NextTurnState.cpp:549-552), through finishBattle and DebriefingState::init (prepareDebriefing). The record is the debriefing's report (the rows, the mission statistics entry, the soldiers' growth (the
// names only: the growth is a draw), the recovered items, the missing items, the containment states, the commended soldiers) and, after btnOkClick, what the campaign holds (the funds, the states the
// click pushed, the stores and the soldiers of each base, the memorial, the activity score of each region and country, the soldiers' missions and kills).
std::string shortName(State *state)
{
	std::string name = typeid(*state).name();
	auto colon = name.rfind("::");
	return colon == std::string::npos ? name.substr(name.find(' ') + 1) : name.substr(colon + 2);
}

std::string itemsRecord(const std::map<const RuleItem*, int> &items)
{
	std::vector<std::pair<std::string, int>> sorted;
	for (const auto &pair : items) if (pair.second != 0) sorted.push_back({pair.first->getType(), pair.second});
	std::sort(sorted.begin(), sorted.end());
	std::string text = "[";
	for (size_t i = 0; i < sorted.size(); ++i) text += (i ? "," : "") + std::string("[") + quote(sorted[i].first) + "," + std::to_string(sorted[i].second) + "]";
	return text + "]";
}

std::string debriefingRecord(Game &game, DebriefingState *debriefing)
{
	std::ostringstream out;
	out << "{\"rows\":[";
	bool first = true;
	for (auto *row : debriefing->*Get(DebriefStatsTag()))
	{
		if (row->qty == 0) continue;
		out << (first ? "" : ",") << "[" << quote(row->item) << "," << row->qty << "," << row->score << "," << (row->recovery ? 1 : 0) << "]";
		first = false;
	}
	MissionStatistics *mission = game.getSavedGame()->getMissionStatistics()->back();
	out << "],\"mission\":{\"markerName\":" << quote(mission->markerName) << ",\"region\":" << quote(mission->region) << ",\"country\":" << quote(mission->country) << ",\"type\":" << quote(mission->type)
		<< ",\"ufo\":" << quote(mission->ufo) << ",\"success\":" << (mission->success ? "true" : "false") << ",\"score\":" << mission->score << ",\"rating\":" << quote(mission->rating)
		<< ",\"alienRace\":" << quote(mission->alienRace) << ",\"daylight\":" << mission->daylight << ",\"valiantCrux\":" << (mission->valiantCrux ? "true" : "false") << ",\"lootValue\":" << mission->lootValue << "}";
	out << ",\"growth\":[";
	first = true;
	for (const auto &entry : debriefing->*Get(DebriefSoldierStatsTag())) { out << (first ? "" : ",") << quote(entry.first); first = false; }
	out << "],\"recovered\":" << itemsRecord(debriefing->*Get(DebriefRecoveredTag())) << ",\"missing\":[";
	first = true;
	for (const auto &entry : debriefing->*Get(DebriefMissingTag())) { out << (first ? "" : ",") << "[" << quote(entry.item) << "," << entry.qty << "," << quote(entry.craft) << "]"; first = false; }
	out << "],\"containment\":[";
	first = true;
	for (const auto &pair : debriefing->*Get(DebriefContainmentTag())) { out << (first ? "" : ",") << "[" << pair.first << "," << pair.second << "]"; first = false; }
	out << "],\"commended\":[";
	first = true;
	for (auto *soldier : debriefing->*Get(DebriefCommendedTag())) { out << (first ? "" : ",") << soldier->getId(); first = false; }
	out << "],\"deadCommended\":[";
	first = true;
	for (auto *soldier : debriefing->*Get(DebriefDeadCommendedTag())) { out << (first ? "" : ",") << soldier->getId(); first = false; }
	out << "],\"destroyBase\":" << (debriefing->*Get(DebriefDestroyBaseTag()) ? "true" : "false") << ",\"promotions\":" << (debriefing->*Get(DebriefPromotionsTag()) ? "true" : "false") << "}";
	return out.str();
}

std::string campaignRecord(Game &game)
{
	SavedGame *saved = game.getSavedGame();
	std::ostringstream out;
	out << "{\"funds\":" << saved->getFunds() << ",\"states\":[";
	bool first = true;
	for (auto *state : states(game)) { out << (first ? "" : ",") << quote(shortName(state)); first = false; }
	out << "],\"bases\":[";
	first = true;
	for (auto *base : *saved->getBases())
	{
		out << (first ? "" : ",") << "{\"items\":" << itemsRecord(*base->getStorageItems()->getContents()) << ",\"soldiers\":[";
		first = false;
		bool firstSoldier = true;
		for (auto *soldier : *base->getSoldiers()) { out << (firstSoldier ? "" : ",") << "[" << soldier->getId() << "," << soldier->getMissions() << "," << soldier->getKills() << "]"; firstSoldier = false; }
		out << "]}";
	}
	out << "],\"dead\":[";
	first = true;
	for (auto *soldier : *saved->getDeadSoldiers()) { out << (first ? "" : ",") << soldier->getId(); first = false; }
	out << "],\"statistics\":" << saved->getMissionStatistics()->size() << ",\"regions\":[";
	first = true;
	for (auto *region : *saved->getRegions()) { out << (first ? "" : ",") << "[" << quote(region->getRules()->getType()) << "," << region->getActivityXcom().back() << "]"; first = false; }
	out << "],\"countries\":[";
	first = true;
	for (auto *country : *saved->getCountries()) { out << (first ? "" : ",") << "[" << quote(country->getRules()->getType()) << "," << country->getActivityXcom().back() << "]"; first = false; }
	out << "]}";
	return out.str();
}

std::string outcomeRecord(Game &game, SavedBattleGame *battle, const std::string &kind, State *&initialised)
{
	BattlescapeGame *bg = battle->getBattleGame();
	BattlescapeState *state = static_cast<BattlescapeState*>(states(game).back());
	std::ostringstream out;
	out << "{\"kind\":" << quote(kind);
	endState = "";
	bool ended = true;
	if (kind == "abort")
	{
		auto tally = bg->tallyUnits();
		out << ",\"inExit\":" << tally.inExit;
		battle->setAborted(true);
		state->finishBattle(true, tally.inExit);
		drive(game, initialised);
	}
	else if (kind == "win")
	{
		// The primed items are defused first: a grenade that goes off at the end of the turn destroys the items around it by a draw, which the end of the turn's recovery would then show.
		for (auto *item : *battle->getItems()) if (item->getFuseTimer() >= 0) item->setFuseTimer(-1);
		BattleUnit *actor = nullptr;
		std::vector<BattleUnit*> sortedUnits = *battle->getUnits();
		std::sort(sortedUnits.begin(), sortedUnits.end(), [](BattleUnit *a, BattleUnit *b) { return a->getId() < b->getId(); });
		for (auto *unit : sortedUnits)
		{
			if (unit->isOut() || unit->getPosition().x < 0) continue;
			if (unit->getFaction() == FACTION_HOSTILE) { unit->instaKill(); unit->killedBy(FACTION_PLAYER); }
			else if (unit->getFaction() == FACTION_PLAYER && !actor) actor = unit;
		}
		if (!actor) throw std::runtime_error("no unit of the player's faction in play");
		battle->setSelectedUnit(actor);
		bg->requestEndTurn(false);
		ended = drive(game, initialised);
	}
	else if (kind == "autowin" || kind == "autoloss")
	{
		// S19j, battleAutoEnd on: the units of one side lose all their health on the player's turn (BattleUnit::kill, not instaKill, whose dead status checkForCasualties skips) and the casualties are checked, so each UnitDieBState's last frame calls autoEndBattle, which ends the turn (the win:
		// every hostile unit in play, as the forced win; the loss: every unit of the player's faction in play, killed by the hostile faction). The turn is not ended by hand.
		if (!Options::battleAutoEnd) throw std::runtime_error("the auto-end outcomes need the override battleAutoEnd: true");
		for (auto *item : *battle->getItems()) if (item->getFuseTimer() >= 0) item->setFuseTimer(-1);
		BattleUnit *actor = nullptr;
		std::vector<BattleUnit*> sortedUnits = *battle->getUnits();
		std::sort(sortedUnits.begin(), sortedUnits.end(), [](BattleUnit *a, BattleUnit *b) { return a->getId() < b->getId(); });
		const bool win = kind == "autowin";
		for (auto *unit : sortedUnits)
		{
			if (unit->isOut() || unit->getPosition().x < 0) continue;
			if (win && unit->getFaction() == FACTION_HOSTILE) { unit->kill(); unit->killedBy(FACTION_PLAYER); }
			else if (!win && unit->getFaction() == FACTION_PLAYER) { unit->kill(); unit->killedBy(FACTION_HOSTILE); }
			else if (win && unit->getFaction() == FACTION_PLAYER && !actor) actor = unit;
		}
		battle->setSelectedUnit(actor);
		bg->checkForCasualties(nullptr, BattleActionAttack{ }, false, false);
		ended = drive(game, initialised);
		out << ",\"confirmations\":" << confirmations;
	}
	else throw std::runtime_error("unknown outcome: " + kind);
	out << ",\"ended\":" << (ended ? "true" : "false");
	if (ended)
	{
		out << ",\"state\":" << quote(endState);
		if (endState == "DebriefingState")
		{
			DebriefingState *debriefing = static_cast<DebriefingState*>(states(game).back());
			out << ",\"debriefing\":" << debriefingRecord(game, debriefing);
			debriefing->btnOkClick(nullptr);
			out << ",\"campaign\":" << campaignRecord(game) << ",\"save\":" << saveText(game);
		}
		else if (endState == "BriefingState" && kind == "win")
		{
			// S19f2b: the win went on to the next stage, which BattlescapeState::finishBattle has generated (`bgen.nextStage()`, BattlescapeState.cpp:3607-3615): its save at the briefing (`next`), then each stage's first turn (the briefing's
			// and the inventory's OK buttons) and the same forced win, with the stage's objectives destroyed when it is a destroy mission (a destroy mission ends only so: NextTurnState.cpp:549, BattlescapeGame.cpp:709), until a stage does not
			// go on to another (T'leth has three): the saves of the later stages at their briefings are `later`, and `final` is how the last ended, which a win cutscene ends on the campaign's ending (BattlescapeState.cpp:3672-3677).
			out << ",\"next\":{\"save\":" << saveText(game) << "}";
			std::ostringstream later;
			bool stageEnded = true;
			for (int stages = 0; stages < 6; ++stages)
			{
				static_cast<BriefingState*>(states(game).back())->btnOkClick(nullptr);
				endState = "";
				if (drive(game, initialised)) throw std::runtime_error("the next stage ended before its first turn: " + endState);
				SavedBattleGame *stage = game.getSavedGame()->getSavedBattle();
				for (auto *item : *stage->getItems()) if (item->getFuseTimer() >= 0) item->setFuseTimer(-1);
				BattleUnit *actor = nullptr;
				std::vector<BattleUnit*> staged = *stage->getUnits();
				std::sort(staged.begin(), staged.end(), [](BattleUnit *a, BattleUnit *b) { return a->getId() < b->getId(); });
				for (auto *unit : staged)
				{
					if (unit->isOut() || unit->getPosition().x < 0) continue;
					if (unit->getFaction() == FACTION_HOSTILE) { unit->instaKill(); unit->killedBy(FACTION_PLAYER); }
					else if (unit->getFaction() == FACTION_PLAYER && !actor) actor = unit;
				}
				if (!actor) throw std::runtime_error("no unit of the player's faction in play in the next stage");
				if (stage->getObjectiveType() == MUST_DESTROY)
				{
					for (int count = 0; !stage->allObjectivesDestroyed(); ++count)
					{
						if (count > 1000) throw std::runtime_error("the next stage has no objectives to destroy");
						stage->addDestroyedObjective();
					}
				}
				stage->setSelectedUnit(actor);
				stage->getBattleGame()->requestEndTurn(false);
				endState = "";
				stageEnded = drive(game, initialised);
				if (!stageEnded || endState != "BriefingState") break;
				later << (later.tellp() > 0 ? "," : "") << "{\"save\":" << saveText(game) << "}";
			}
			out << ",\"later\":[" << later.str() << "]";
			out << ",\"final\":{\"ended\":" << (stageEnded ? "true" : "false") << ",\"state\":" << quote(endState) << ",\"ending\":" << (int)game.getSavedGame()->getEnding() << "}";
		}
	}
	out << "}";
	return out.str();
}

// The harness's progress, so a failure names the step.
int countDiscovered(SavedBattleGame *battle)
{
	int count = 0;
	for (int index = 0; index < battle->getMapSizeXYZ(); ++index)
		if (battle->getTile(index)->isDiscovered(O_FLOOR) || battle->getTile(index)->isDiscovered(O_WESTWALL) || battle->getTile(index)->isDiscovered(O_NORTHWALL)) ++count;
	return count;
}
void step(const char *what, SavedBattleGame *battle = nullptr) { if (std::getenv("ORACLE_TRACE")) std::cerr << "oracle: " << what << (battle ? " discovered " + std::to_string(countDiscovered(battle)) : "") << std::endl; }

// The options the reference holds once Mod::loadAll has applied the mods' recommended and fixed options (Mod.cpp:2443-2479): every option with a category that
// is not a key binding, by ID in registration order, as the text the port's user options hold (a flag true or false, a number, a string).
std::string optionsRecord()
{
	std::ostringstream out;
	out << "{";
	bool first = true;
	for (const auto &info : Options::getOptionInfo())
	{
		if (info.category().empty() || info.type() == OPTION_KEY) continue;
		std::string text;
		switch (info.type())
		{
		case OPTION_BOOL: text = *info.asBool() ? "true" : "false"; break;
		case OPTION_INT: text = std::to_string(*info.asInt()); break;
		default: text = *info.asString(); break;
		}
		out << (first ? "" : ",") << quote(info.id()) << ":" << quote(text);
		first = false;
	}
	out << "}";
	return out.str();
}

// S19e2: the generation entry. The campaign save holds no battle and the request is the scenario's `generate` line (key=value words): `kind` final (ConfirmCydoniaState::btnYesClick, ConfirmCydoniaState.cpp:88-102), landing (ConfirmLandingState::btnYesClick,
// ConfirmLandingState.cpp:243-305, the craft's destination being the UFO, mission site or alien base) or basedefense (GeoscapeState::handleBaseDefense, GeoscapeState.cpp:3696-3708),
// `base` (the index in the save's bases), `craftType` and `craft` (the landing craft), `mission` and `globe` (the textures the geoscape looked up,
// -1 for none), `shade`, `damage` (the UFO's damage percentage), `race` and `custom` (a base defense's race and custom deployment: the attacking UFO is gone from the save by then, the port having consumed it) and `seed` (RNG::setSeed before the generator runs). The record is the generated battle before the briefing.
std::map<std::string, std::string> words(const std::string &text)
{
	std::map<std::string, std::string> result;
	std::istringstream in(text);
	std::string word;
	while (in >> word)
	{
		auto equals = word.find('=');
		if (equals == std::string::npos) throw std::runtime_error("bad generate word: " + word);
		result[word.substr(0, equals)] = word.substr(equals + 1);
	}
	return result;
}

std::string generatedRecord(Game &game, const std::string &line)
{
	auto request = words(line);
	auto need = [&](const char *key) -> std::string { if (!request.count(key)) throw std::runtime_error(std::string("generate lacks ") + key); return request[key]; };
	SavedGame *saved = game.getSavedGame();
	Base *base = saved->getBases()->at(std::stoi(need("base")));
	Texture *missionTexture = game.getMod()->getGlobe()->getTexture(std::stoi(need("mission")));
	Texture *globeTexture = game.getMod()->getGlobe()->getTexture(std::stoi(need("globe")));
	RNG::setSeed(std::stoull(need("seed")));
	SavedBattleGame *bgame = new SavedBattleGame(game.getMod(), game.getLanguage());
	saved->setBattleGame(bgame);
	BattlescapeGenerator bgen(&game);
	if (need("kind") == "basedefense")
	{
		// GeoscapeState.cpp:1079 sets the defenses up when the UFO arrives (the base's vehicles come out of its stores): the save was written after it in the port, so the harness repeats it with the mission the save holds last.
		if (saved->getAlienMissions().empty()) throw std::runtime_error("the base defense needs an alien mission to set the defenses up with");
		base->setupDefenses(saved->getAlienMissions().back());
		bgame->setMissionType("STR_BASE_DEFENSE");
		bgen.setBase(base);
		bgen.setAlienCustomDeploy(game.getMod()->getDeployment(need("custom")));
		bgen.setAlienRace(need("race"));
		bgen.setWorldShade(std::stoi(need("shade")));
		bgen.setWorldTexture(globeTexture, globeTexture);
		bgen.setUfoDamagePercentage(std::stoi(need("damage")));
	}
	else if (need("kind") == "final")
	{
		// S19f: ConfirmCydoniaState::btnYesClick (ConfirmCydoniaState.cpp:88-102): the first final-destination deployment is the mission type and its race the aliens', the craft is set and nothing else (no textures, no shade).
		Craft *craft = nullptr;
		for (auto *candidate : *base->getCrafts()) if (candidate->getRules()->getType() == need("craftType") && candidate->getId() == std::stoi(need("craft"))) craft = candidate;
		if (craft == nullptr) throw std::runtime_error("the final mission's craft is not in the save");
		for (auto &ad : game.getMod()->getDeploymentsList())
		{
			AlienDeployment *deployment = game.getMod()->getDeployment(ad);
			if (deployment->isFinalDestination())
			{
				bgame->setMissionType(ad);
				bgen.setAlienRace(deployment->getRace());
				break;
			}
		}
		bgen.setCraft(craft);
	}
	else
	{
		Craft *craft = nullptr;
		for (auto *candidate : *base->getCrafts()) if (candidate->getRules()->getType() == need("craftType") && candidate->getId() == std::stoi(need("craft"))) craft = candidate;
		if (craft == nullptr) throw std::runtime_error("the landing craft is not in the save");
		Ufo *u = dynamic_cast<Ufo*>(craft->getDestination());
		MissionSite *m = dynamic_cast<MissionSite*>(craft->getDestination());
		AlienBase *b = dynamic_cast<AlienBase*>(craft->getDestination());
		// ConfirmLandingState::checkStartingCondition (ConfirmLandingState.cpp:170-235) can send the craft home or destroy its required items before the generator runs: the harness does not play it, so a deployment with a starting condition is refused.
		const AlienDeployment *conditioned = nullptr;
		if (u != 0) conditioned = game.getMod()->getDeployment(u->getRules()->getType() + ((missionTexture && missionTexture->isFakeUnderwater()) ? "_UNDERWATER" : ""));
		else if (m != 0) conditioned = game.getMod()->getDeployment(m->getDeployment()->getType());
		else if (b != 0)
		{
			conditioned = game.getMod()->getDeployment(game.getMod()->getAlienRace(b->getAlienRace())->getBaseCustomMission());
			if (!conditioned) conditioned = game.getMod()->getDeployment(b->getDeployment()->getType());
		}
		if ((conditioned && !conditioned->getStartingCondition().empty()) || (missionTexture && !missionTexture->getStartingCondition().empty()))
			throw std::runtime_error("the landing has a starting condition, which the harness does not play");
		bgen.setWorldTexture(missionTexture, globeTexture);
		bgen.setWorldShade(std::stoi(need("shade")));
		bgen.setCraft(craft);
		if (u != 0)
		{
			bgame->setMissionType(u->getStatus() == Ufo::CRASHED ? "STR_UFO_CRASH_RECOVERY" : "STR_UFO_GROUND_ASSAULT");
			bgen.setUfo(u);
			const AlienDeployment *customWeaponDeploy = game.getMod()->getDeployment(u->getCraftStats().craftCustomDeploy);
			if (missionTexture && missionTexture->isFakeUnderwater())
				bgen.setAlienCustomDeploy(customWeaponDeploy, game.getMod()->getDeployment(u->getRules()->getType() + "_UNDERWATER", true));
			else
				bgen.setAlienCustomDeploy(customWeaponDeploy);
			bgen.setAlienRace(u->getAlienRace());
		}
		else if (m != 0)
		{
			bgame->setMissionType(m->getDeployment()->getType());
			bgen.setMissionSite(m);
			bgen.setAlienCustomDeploy(m->getMissionCustomDeploy());
			bgen.setAlienRace(m->getAlienRace());
		}
		else if (b != 0)
		{
			AlienRace *race = game.getMod()->getAlienRace(b->getAlienRace());
			bgame->setMissionType(b->getDeployment()->getType());
			bgen.setAlienBase(b);
			bgen.setAlienRace(b->getAlienRace());
			bgen.setAlienCustomDeploy(game.getMod()->getDeployment(race->getBaseCustomDeploy()), game.getMod()->getDeployment(race->getBaseCustomMission()));
			bgen.setWorldTexture(0, globeTexture);
		}
		else throw std::runtime_error("the craft has no destination to land on");
	}
	bgen.run();
	return "{\"battle\":" + battleRecord(bgame) + ",\"save\":" + saveText(game) + "}";
}

std::string quoteAll(const std::vector<std::string> &lines)
{
	std::string result = "[";
	for (size_t i = 0; i < lines.size(); ++i) result += (i ? "," : "") + quote(lines[i]);
	return result + "]";
}
}

int main(int argc, char *argv[])
{
	std::map<std::string, std::string> named;
	for (int i = 1; i + 1 < argc; i += 2) named[argv[i]] = argv[i + 1];
	if (argc != 9 || !named.count("-scenario") || !named.count("-output") || !named.count("-data") || !named.count("-user"))
	{
		std::cerr << "usage: battle_oracle_probe -scenario <file> -output <file> -data <folder> -user <folder>" << std::endl;
		return 2;
	}
	try
	{
		_putenv("SDL_VIDEODRIVER=dummy");
		_putenv("SDL_AUDIODRIVER=dummy");
		Scenario scenario = readScenario(named["-scenario"]);
		scenario.data = named["-data"];
		scenario.user = named["-user"];
		writeOptions(scenario);
		std::vector<std::string> arguments = {"battle_oracle_probe", "-data", scenario.data, "-user", scenario.user};
		std::vector<char*> pointers;
		for (auto &argument : arguments) pointers.push_back(argument.data());
		YAML::setGlobalErrorHandler();
		CrossPlatform::processArgs(static_cast<int>(pointers.size()), pointers.data());
		if (!Options::init()) throw std::runtime_error("Options::init refused the arguments");
		Options::baseXResolution = Options::displayWidth;
		Options::baseYResolution = Options::displayHeight;
		// The base resolutions of the two scapes, which the menus set before a game is loaded (MainMenuState.cpp:54, OptionsBaseState.cpp:210).
		Screen::updateScale(Options::battlescapeScale, Options::baseXBattlescape, Options::baseYBattlescape, false);
		Screen::updateScale(Options::geoscapeScale, Options::baseXGeoscape, Options::baseYGeoscape, false);

		Game *game = new Game("battle oracle");
		State::setGamePtr(game);
		oracleGame = game;
		// StartState::load: the mods and the languages.
		Options::updateMods();
		game->loadMods();
		const std::string optionsAfterLoad = optionsRecord();
		step("languages");
		game->loadLanguages();
		step("languages loaded");

		// LoadGameState::think: the save, the geoscape under it and the battlescape on top.
		SavedGame *saved = new SavedGame();
		step("save");
		saved->load(scenario.save, game->getMod(), game->getLanguage());
		if (!scenario.generate.empty())
		{
			// S19e2: a campaign save and a request, no battle to load.
			game->setSavedGame(saved);
			if (saved->getSavedBattle() != nullptr) throw std::runtime_error("a generation save holds a battle");
			const std::string generated = generatedRecord(*game, scenario.generate);
			std::ofstream out(named["-output"], std::ios::binary);
			out << "{\"scenario\":{\"master\":" << quote(scenario.master) << ",\"mods\":" << quoteAll(scenario.mods) << ",\"generate\":" << quote(scenario.generate) << "},\"generated\":" << generated << "}\n";
			out.close();
			std::fflush(nullptr);
			std::_Exit(0);
		}
		game->setSavedGame(saved);
		if (saved->getSavedBattle() == nullptr) throw std::runtime_error("the save holds no battle");
		Options::baseXResolution = Options::baseXGeoscape;
		Options::baseYResolution = Options::baseYGeoscape;
		game->getScreen()->resetDisplay(false);
		step("geoscape", saved->getSavedBattle());
		game->setState(new GeoscapeState);
		saved->getSavedBattle()->loadMapResources(game->getMod());
		Options::baseXResolution = Options::baseXBattlescape;
		Options::baseYResolution = Options::baseYBattlescape;
		game->getScreen()->resetDisplay(false);
		step("battlescape");
		BattlescapeState *battlescape = new BattlescapeState;
		game->pushState(battlescape);
		saved->getSavedBattle()->setBattleState(battlescape);
		step("settle", saved->getSavedBattle());
		State *initialised = nullptr;
		settle(*game, initialised);
		// BattlescapeGame::think's first run handles the panics a save holds (BattlescapeGame::init arms them past turn 1), as the game does before the first command and as the
		// port's load does (CampaignBattles.RunLoadedPanics): the records below are of that state. The units that were panicking or berserk are listed (loadPanics): what a panic
		// decides (a flight, the weapon dropped, a berserk shot) is a draw, and the comparison masks it.
		std::string loadPanics = "[";
		for (auto *unit : *saved->getSavedBattle()->getUnits())
			if (unit->getFaction() == FACTION_PLAYER && (unit->getStatus() == STATUS_PANICKING || unit->getStatus() == STATUS_BERSERK)) loadPanics += (loadPanics.size() > 1 ? "," : "") + std::to_string(unit->getId());
		loadPanics += "]";
		if (drive(*game, initialised)) throw std::runtime_error("the battle ended in the first think");

		step("settled", saved->getSavedBattle());
		std::ofstream out(named["-output"], std::ios::binary);
		out << "{\"scenario\":{\"master\":" << quote(scenario.master) << ",\"mods\":" << quoteAll(scenario.mods) << ",\"options\":" << quoteAll(scenario.options)
			<< ",\"overrides\":" << quoteAll(scenario.overrides) << "},\"options\":" << optionsAfterLoad << ",\"battle\":" << battleRecord(saved->getSavedBattle()) << ",\"loadPanics\":" << loadPanics << ",\"save\":" << saveText(*game);
			if (!scenario.outcome.empty())
			{
				// S19d: an outcome scenario records the debriefing after the battle record (the outcome destroys the battle, and each outcome is a process of its own).
				out << ",\"outcome\":" << outcomeRecord(*game, saved->getSavedBattle(), scenario.outcome, initialised) << "}\n";
				out.close();
				std::fflush(nullptr);
				std::_Exit(0);
			}
			out << ",\"legal\":" << legalRecord(saved->getSavedBattle());
			out << ",\"fov\":" << fovRecord(saved->getSavedBattle());
			if (!scenario.steps.empty()) out << ",\"transitions\":" << transitionsRecord(saved->getSavedBattle(), scenario.steps, initialised);
			out << "}\n";
		out.close();
		// The reference's own teardown is not needed: the harness only reads.
		std::fflush(nullptr);
		std::_Exit(0);
	}
	catch (const std::exception &error)
	{
		std::cerr << "battle oracle failed: " << error.what() << std::endl;
		return 1;
	}
}
