// The reference battle oracle's harness (Phase 7 branch 8 S19a). It replaces main.cpp of the pinned reference: the reference's other sources are
// compiled out of tree and linked with this file by tools/capture-battle-oracle-reference.ps1, so no reference file is changed.
//
// Usage: battle_oracle_probe -scenario <file> -output <file> -data <folder> -user <folder>
// (named, because CrossPlatform::processArgs reads the process's own command line on Windows and Options::init refuses a bare word)
// The scenario is a text file of lines "<word> <rest of the line>": master and mod (the mods, in order), save (a
// file name under <user>/<master>/), option and override (a line "key: value" of the options.cfg the harness writes before Options::init
// reads it; an override is a presentation option the port does not read, and the output lists it apart).
#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <fstream>
#include <iostream>
#include <list>
#include <map>
#include <sstream>
#include <string>
#include <typeinfo>
#include <vector>

#include "Battlescape/ActionMenuItem.h"
#include "Battlescape/ActionMenuState.h"
#include "Battlescape/BattlescapeGame.h"
#include "Battlescape/BattlescapeState.h"
#include "Battlescape/NextTurnState.h"
#include "Battlescape/Pathfinding.h"
#include "Battlescape/Projectile.h"
#include "Battlescape/TileEngine.h"
#include "Battlescape/SkillMenuState.h"
#include "Engine/CrossPlatform.h"
#include "Engine/Exception.h"
#include "Engine/Game.h"
#include "Engine/Options.h"
#include "Engine/Screen.h"
#include "Engine/State.h"
#include "Engine/Yaml.h"
#include "Geoscape/GeoscapeState.h"
#include "Mod/Armor.h"
#include "Mod/Mod.h"
#include "Mod/RuleInventory.h"
#include "Mod/RuleItem.h"
#include "Mod/RuleSkill.h"
#include "Savegame/Soldier.h"
#include "Savegame/BattleItem.h"
#include "Savegame/BattleUnit.h"
#include "Savegame/SavedBattleGame.h"
#include "Savegame/SavedGame.h"
#include "Savegame/Tile.h"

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

namespace
{
struct Scenario
{
	std::string data, user, master, save;
	std::vector<std::string> mods, options, overrides;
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
			<< (tile ? tile->getPosition().x : -1) << "," << (tile ? tile->getPosition().y : -1) << "," << (tile ? tile->getPosition().z : -1) << "]}";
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

		step("settled", saved->getSavedBattle());
		std::ofstream out(named["-output"], std::ios::binary);
		out << "{\"scenario\":{\"master\":" << quote(scenario.master) << ",\"mods\":" << quoteAll(scenario.mods) << ",\"options\":" << quoteAll(scenario.options)
			<< ",\"overrides\":" << quoteAll(scenario.overrides) << "},\"options\":" << optionsAfterLoad << ",\"battle\":" << battleRecord(saved->getSavedBattle()) << ",\"legal\":" << legalRecord(saved->getSavedBattle()) << "}\n";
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
