// The reference's own Map::drawTerrain over a battle save (Phase 8 branch 3 S11, S13, S14), linked and run by tools/capture-battle-map-reference.ps1.
// The battle is loaded as the battle oracle's harness does, whose file is included with its main renamed. Then the probe draws the map at random places, sizes, levels, cursors, fogs and
// steps of the animation, and writes each draw's parameters with a hash (FNV-1a, 64 bits) of its indexed pixels; the port's test makes the same draws.
//
// In the 96 draws after the first 48 a unit that X-COM sees is between two tiles, in the middle of the map: BattleUnit::startWalking and keepWalking take it there, in a random direction and to a random phase, now and then to
// another level or straight up or down. No side of a save sees a large unit, so that in the plain games every third of these draws gives the unit a large armor first, where it has the room. Most are the tile engine's moving unit, as in a walk, and some are not, as in a fall. The units whose armor breathes bubbles are at a random frame of their breath in every draw.
//
// No save has an item on a floor that X-COM has not discovered. So up to 24 tiles with an item have their floor forgotten after that, and one more draw for each has it in its middle.
//
// Half of the units between two tiles are the selected one, whose arrow goes with it.
//
// Then come 160 draws of a player who plans (S15): one of X-COM's units is selected, the pointer is on a tile, and the action is of any item of the battle, with the cursors that aim, under random options of the accuracy; or a path is
// previewed with every setting of battleNewPreviewPath. Waypoints, Alt and Ctrl come at random, as do the places where the other sides' units were seen or scanned. The number under the crosshair and the arrows are off in the draws before.
//
// After the map come single sprites on a small patterned surface: UnitSprite::draw of every unit of the save, in random poses (so also those that no save has), and
// ItemSprite::draw and drawShadow of every item on a known floor or in a hand, all with the mod's scripts. A game without such scripts has all its armors drawn as well, on one unit with random weapons in its hands.
//
// Before all of it comes the panel (S16), with random numbers of its own, so that the rest does not depend on it: BattlescapeState::updateSoldierInfo of each of X-COM's units, kneeling or not and with random choices for
// reactions, everything of the state drawn but the map and the buttons of the units in sight, and these alone after a step of their blinking (S18); BattlescapeState::drawItem of each item that X-COM's units carry, primed or not; the warning at random steps of its fading; the
// colours of the palette; and where BattlescapeState::resize puts every surface.
//
// Usage: battle_map_probe -scenario <file> -output <file> -data <folder> -user <folder>, with ORACLE_MAP_DUMP=<folder> for the pixels of each draw.
#include <set>
#include <SDL.h>
#undef main
#define main oracleMain
#include "battle_oracle_probe.cpp"
#undef main
#define main SDL_main

#include "Battlescape/Camera.h"
#include "Battlescape/ItemSprite.h"
#include "Battlescape/Map.h"
#include "Battlescape/Pathfinding.h"
#include "Battlescape/UnitSprite.h"
#include "Battlescape/WarningMessage.h"
#include "Engine/GraphSubset.h"
#include "Engine/InteractiveSurface.h"
#include "Interface/Bar.h"
#include "Interface/NumberText.h"
#include "Interface/Text.h"
#include "Mod/Armor.h"
#include "Mod/RuleInventory.h"
#include "Mod/ModScript.h"
#include "Mod/RuleInterface.h"

struct MapDrawTag { friend auto Get(MapDrawTag); };
template struct StealAuto<&Map::drawTerrain, MapDrawTag>;
struct MapNightTag { friend auto Get(MapNightTag); };
template struct StealAuto<&Map::_nvColor, MapNightTag>;
struct MapFadeTag { friend auto Get(MapFadeTag); };
template struct StealAuto<&Map::_fadeShade, MapFadeTag>;
struct MapDebugTag { friend auto Get(MapDebugTag); };
template struct StealAuto<&Map::_debugVisionMode, MapDebugTag>;
struct TileCacheTag { friend auto Get(TileCacheTag); };
template struct StealAuto<&Tile::_objectsCache, TileCacheTag>;
struct TileAnimationTag { friend auto Get(TileAnimationTag); };
template struct StealAuto<&Tile::_animationOffset, TileAnimationTag>;

struct MapIndicatorTag { friend auto Get(MapIndicatorTag); };
template struct StealAuto<&Map::_anyIndicator, MapIndicatorTag>;
struct BattleFrameTag { friend auto Get(BattleFrameTag); };
template struct StealAuto<&SavedBattleGame::_animFrame, BattleFrameTag>;
#define STEAL_UNIT(Name, Field) struct Name { friend auto Get(Name); }; template struct StealAuto<&BattleUnit::Field, Name>;
struct MapInfoTag { friend auto Get(MapInfoTag); };
template struct StealAuto<&Map::_showInfoOnCursor, MapInfoTag>;
struct MapPathArrowsTag { friend auto Get(MapPathArrowsTag); };
template struct StealAuto<&Map::_previewSettingArrows, MapPathArrowsTag>;
struct MapPathTimeTag { friend auto Get(MapPathTimeTag); };
template struct StealAuto<&Map::_previewSettingTu, MapPathTimeTag>;
struct MapPathEnergyTag { friend auto Get(MapPathEnergyTag); };
template struct StealAuto<&Map::_previewSettingEnergy, MapPathEnergyTag>;
STEAL_UNIT(UnitSeenTag, _turnsSinceSeenByPlayer)
STEAL_UNIT(UnitSpottedTag, _tileLastSpottedByPlayer)
STEAL_UNIT(UnitScannedTag, _scannedTurn)
STEAL_UNIT(UnitDirectionTag, _direction)
STEAL_UNIT(UnitTurretTag, _directionTurret)
STEAL_UNIT(UnitKneeledTag, _kneeled)
STEAL_UNIT(UnitFloatingTag, _floating)
STEAL_UNIT(UnitStatusTag, _status)
STEAL_UNIT(UnitWalkTag, _walkPhase)
STEAL_UNIT(UnitFallTag, _fallPhase)
STEAL_UNIT(UnitFireTag, _fire)
STEAL_UNIT(UnitBreathesTag, _breathing)
STEAL_UNIT(UnitBreathTag, _breathFrame)
STEAL_UNIT(UnitAboveTag, _floorAbove)
STEAL_UNIT(UnitHealthTag, _health)
STEAL_UNIT(UnitArmorTag, _armor)
STEAL_UNIT(UnitGenderTag, _gender)
STEAL_UNIT(UnitStandTag, _standHeight)
STEAL_UNIT(UnitKneelTag, _kneelHeight)
STEAL_UNIT(UnitTurretTypeTag, _turretType)
STEAL_UNIT(UnitMovementTag, _movementType)
STEAL_UNIT(UnitFirstMovementTag, _originalMovementType)
STEAL_UNIT(UnitFirstFactionTag, _originalFaction)
STEAL_UNIT(UnitInventoryTag, _inventory)
STEAL_UNIT(UnitVerticalTag, _verticalDirection)
STEAL_UNIT(UnitPositionTag, _pos)
STEAL_UNIT(UnitLastPositionTag, _lastPos)
STEAL_UNIT(UnitDestinationTag, _destination)

STEAL_UNIT(UnitReactsTag, _preferredHandForReactions)
STEAL_UNIT(UnitNoLeftTag, _reactionsDisabledForLeftHand)
STEAL_UNIT(UnitNoRightTag, _reactionsDisabledForRightHand)
#define STEAL_STATE(Name, Field) struct Name { friend auto Get(Name); }; template struct StealAuto<&BattlescapeState::Field, Name>;
STEAL_STATE(StateMapTag, _map)
STEAL_STATE(StateRankTag, _rank)
STEAL_STATE(StateTinyTag, _rankTiny)
STEAL_STATE(StateNameTag, _txtName)
STEAL_STATE(StateSightTag, _btnVisibleUnit)
STEAL_STATE(StateSightNumberTag, _numVisibleUnit)
STEAL_STATE(StateBlinkTag, blinkVisibleUnitButtons)
STEAL_STATE(StateHealthTag, _barHealth)
STEAL_STATE(StateHealthColorTag, _barHealthColor)
STEAL_STATE(StateWarningTag, _warning)
STEAL_STATE(StateLeftTag, _btnLeftHandItem)
STEAL_STATE(StateRightTag, _btnRightHandItem)
STEAL_STATE(StateLeftAmmoTag, _numAmmoLeft)
STEAL_STATE(StateRightAmmoTag, _numAmmoRight)
STEAL_STATE(StateLeftMedikitTag, _numMedikitLeft)
STEAL_STATE(StateRightMedikitTag, _numMedikitRight)
STEAL_STATE(StateLeftTwoTag, _numTwoHandedIndicatorLeft)
STEAL_STATE(StateRightTwoTag, _numTwoHandedIndicatorRight)
STEAL_STATE(StateItemTag, drawItem)
STEAL_STATE(StateManaTag, _manaBarVisible)
struct StateSurfacesTag { friend auto Get(StateSurfacesTag); };
template struct StealAuto<&State::_surfaces, StateSurfacesTag>;
struct StatePaletteTag { friend auto Get(StatePaletteTag); };
template struct StealAuto<&State::_palette, StatePaletteTag>;

struct ScriptCurrentTag { friend auto Get(ScriptCurrentTag); };
template struct StealAuto<&ScriptContainerEventsBase::_current, ScriptCurrentTag>;
struct ScriptProgramTag { friend auto Get(ScriptProgramTag); };
template struct StealAuto<&ScriptContainerBase::_proc, ScriptProgramTag>;

namespace
{
const std::vector<Uint8> &programOf(const ScriptContainerEventsBase &script)
{
	return (script.*Get(ScriptCurrentTag())).*Get(ScriptProgramTag());
}

// Whether a mod gave the item a program of its own for the hook. A script with events always counts as there, and an item without one has the parser's default, which is the program that most items have.
template<typename Script>
bool hasOwnScript(const Mod *mod, const RuleItem *item)
{
	static const std::vector<Uint8> usual = [&]
	{
		std::map<std::vector<Uint8>, int> counts;
		for (const std::string &type : mod->getItemsList()) ++counts[programOf(mod->getItem(type)->getScript<Script>())];
		return std::max_element(counts.begin(), counts.end(), [](const auto &a, const auto &b) { return a.second < b.second; })->first;
	}();
	const auto &script = item->getScript<Script>();
	// The programs of a mod for all items, those before and those after the item's own.
	const auto *events = script.dataEvents();
	return programOf(script) != usual || (events && (events[0] || events[1]));
}

uint32_t state = 11;
int next(int limit)
{
	state ^= state << 13; state ^= state >> 17; state ^= state << 5;
	return static_cast<int>(state % static_cast<uint32_t>(limit));
}

// BattleTileView.AnimationOffset: the port's own, as the reference draws it at random (ADR 0055).
int animationOffset(Position at, int smoke, int fire)
{
	const uint32_t mixed = static_cast<uint32_t>(at.x) * 73856093u ^ static_cast<uint32_t>(at.y) * 19349663u ^ static_cast<uint32_t>(at.z) * 83492791u ^ static_cast<uint32_t>(smoke << 8 | fire) * 2654435u;
	return static_cast<int>((mixed ^ mixed >> 15) * 0x9E3779B1u >> 30);
}

const char *flag(bool value) { return value ? "true" : "false"; }

std::string listOf(const std::set<int> &numbers)
{
	std::string text;
	for (int number : numbers) text += (text.empty() ? "" : " ") + std::to_string(number);
	return text;
}

std::string hashOf(uint64_t hash)
{
	char text[17];
	snprintf(text, sizeof text, "%016llX", static_cast<unsigned long long>(hash));
	return text;
}

const int patchWidth = 96, patchHeight = 112;

// A surface whose every pixel is known, so that a colour that depends on what is below it is seen.
void fillPatch(Surface &patch, int seed)
{
	for (int y = 0; y < patchHeight; ++y)
		for (int x = 0; x < patchWidth; ++x) patch.setPixel(x, y, static_cast<Uint8>(x * 7 + y * 13 + seed));
}

std::string patchHash(Surface &patch)
{
	uint64_t hash = 14695981039346656037ull;
	for (int y = 0; y < patchHeight; ++y)
		for (int x = 0; x < patchWidth; ++x) hash = (hash ^ patch.getPixel(x, y)) * 1099511628211ull;
	return hashOf(hash);
}

// A unit in one random pose, all its tiles one after the other on the patch.
void drawPose(std::ostream &out, Mod *mod, SavedBattleGame *battle, BattleUnit *unit, bool tftd)
{
	const Armor *armor = unit->getArmor();
	const bool collapses = next(8) == 0;
	const UnitStatus statuses[] = {STATUS_STANDING, STATUS_WALKING, STATUS_FLYING, STATUS_TURNING, STATUS_AIMING};
	const UnitStatus status = collapses ? STATUS_COLLAPSING : statuses[next(5)];
	const int walk = status == STATUS_WALKING || status == STATUS_FLYING ? next(8) : 0;
	const int fall = collapses ? next(armor->getDeathFrames()) : 0;
	const int breath = next(3) == 0 ? next(16) : -1;
	const int frame = next(64), shade = next(17), seed = next(256);
	const bool helmet = next(2) != 0, facing = next(3) == 0;
	(unit->*Get(UnitDirectionTag())) = next(8);
	(unit->*Get(UnitTurretTag())) = next(8);
	(unit->*Get(UnitKneeledTag())) = next(4) == 0;
	(unit->*Get(UnitFloatingTag())) = next(3) == 0;
	(unit->*Get(UnitStatusTag())) = status;
	(unit->*Get(UnitWalkTag())) = walk;
	(unit->*Get(UnitFallTag())) = fall;
	(unit->*Get(UnitFireTag())) = next(4) == 0 ? 2 : 0;
	(unit->*Get(UnitBreathesTag())) = breath >= 0;
	(unit->*Get(UnitBreathTag())) = breath + 3;
	(unit->*Get(UnitAboveTag())) = next(3) == 0;
	(battle->*Get(BattleFrameTag())) = frame;
	int left = 0, top = 0, width = patchWidth, height = patchHeight;
	if (next(3) == 0) { left = next(60); top = next(60); width = 10 + next(40); height = 10 + next(50); }
	Surface patch(patchWidth, patchHeight);
	fillPatch(patch, seed);
	std::string hash;
	try
	{
		UnitSprite sprite(&patch, mod, battle, frame, helmet, tftd ? 11 : 3, tftd ? 16 : 14);
		for (int part = 0; part < armor->getSize() * armor->getSize(); ++part) sprite.draw(unit, part, 32, 40, shade, GraphSubset(width, height).offset(left, top), facing);
		hash = patchHash(patch);
	}
	catch (const std::exception &) { hash = "error"; }
	out << "\"dir\":" << unit->getDirection() << ",\"turret\":" << unit->getTurretDirection() << ",\"kneeled\":" << flag(unit->isKneeled()) << ",\"floating\":" << flag(unit->isFloating())
		<< ",\"status\":" << static_cast<int>(status) << ",\"walk\":" << walk << ",\"fall\":" << fall << ",\"fire\":" << unit->getFire() << ",\"breath\":" << breath << ",\"above\":" << flag(unit->getFloorAbove())
		<< ",\"frame\":" << frame << ",\"shade\":" << shade << ",\"seed\":" << seed << ",\"helmet\":" << flag(helmet) << ",\"facing\":" << flag(facing)
		<< ",\"mask\":[" << left << "," << top << "," << left + width << "," << top + height << "],\"hash\":\"" << hash << "\"}";
}

std::string sprites(Mod *mod, SavedBattleGame *battle, bool scripted)
{
	step("sprites");
	std::ostringstream out;
	bool tftd = false;
	for (const auto &pair : Options::mods) tftd = tftd || (pair.second && pair.first == "xcom2");
	out << ",\"tftd\":" << flag(tftd) << ",\"items\":[";
	int units = 0, armors = 0;
	std::set<int> routines, armorRoutines;
	// The items on the known floors, and those in the units' hands, which would lie on one if they were dropped.
	std::vector<std::pair<const BattleItem*, int>> shown;
	for (int index = 0; index < battle->getMapSizeXYZ(); ++index)
	{
		Tile *tile = battle->getTile(index);
		BattleItem *top = tile->getTopItem();
		if (top && tile->isDiscovered(O_FLOOR)) shown.push_back({top, -1});
	}
	const size_t onFloors = shown.size();
	for (BattleUnit *unit : *battle->getUnits())
	{
		if (unit->isOut()) continue;
		if (unit->getRightHandWeapon()) shown.push_back({unit->getRightHandWeapon(), unit->getId()});
		if (unit->getLeftHandWeapon()) shown.push_back({unit->getLeftHandWeapon(), unit->getId()});
	}
	for (size_t index = 0; index < shown.size(); ++index)
	{
		const BattleItem *item = shown[index].first;
		const int frame = next(64), shade = next(17), seed = next(256);
		(battle->*Get(BattleFrameTag())) = frame;
		Surface patch(patchWidth, patchHeight);
		fillPatch(patch, seed);
		ItemSprite sprite(&patch, mod, battle, frame);
		std::string hash;
		try
		{
			sprite.draw(item, 0, 0, shade);
			sprite.drawShadow(item, 48, 50);
			hash = patchHash(patch);
		}
		catch (const std::exception &) { hash = "error"; }
		out << (index ? "," : "") << "{\"item\":" << item->getId() << ",\"type\":\"" << item->getRules()->getType() << "\",\"unit\":" << shown[index].second << ",\"frame\":" << frame << ",\"shade\":" << shade << ",\"seed\":" << seed << ",\"hash\":\"" << hash << "\"}";
	}
	out << "],\"units\":[";
	bool first = true;
	BattleUnit *carrier = nullptr;
	for (BattleUnit *unit : *battle->getUnits())
	{
		if (unit->isOut()) continue;
		++units;
		routines.insert(unit->getArmor()->getDrawingRoutine());
		carrier = unit;
		for (int pose = 0; pose < 16; ++pose)
		{
			out << (first ? "" : ",") << "{\"unit\":" << unit->getId() << ",";
			first = false;
			drawPose(out, mod, battle, unit, tftd);
		}
	}
	out << "],\"armors\":[";
	first = true;
	if (!scripted && carrier)
	{
		// The weapons are held by items of their own, whose numbers no unit has.
		std::vector<const RuleItem*> held;
		for (const std::string &type : mod->getItemsList())
			if (mod->getItem(type)->getBattleType() != BT_NONE && mod->getItem(type)->getBattleType() != BT_CORPSE) held.push_back(mod->getItem(type));
		auto &inventory = carrier->*Get(UnitInventoryTag());
		int number = 1000000;
		for (const std::string &type : mod->getArmorsList())
		{
			const Armor *armor = mod->getArmor(type);
			++armors;
			armorRoutines.insert(armor->getDrawingRoutine());
			for (int pose = 0; pose < 40; ++pose)
			{
				inventory.clear();
				std::string hands[2];
				for (int hand = 0; hand < 2; ++hand)
				{
					if (next(5) < 2) continue;
					const RuleItem *rule = held[next(static_cast<int>(held.size()))];
					BattleItem *item = new BattleItem(rule, &number);
					item->setSlot(hand ? mod->getInventoryLeftHand() : mod->getInventoryRightHand());
					inventory.push_back(item);
					hands[hand] = rule->getType();
				}
				const bool leftActive = next(2) != 0, flies = next(2) != 0, fliesFirst = next(2) != 0;
				if (leftActive) carrier->setActiveLeftHand(); else carrier->setActiveRightHand();
				(carrier->*Get(UnitArmorTag())) = armor;
				(carrier->*Get(UnitGenderTag())) = next(2) ? GENDER_FEMALE : GENDER_MALE;
				(carrier->*Get(UnitStandTag())) = 14 + next(10);
				(carrier->*Get(UnitKneelTag())) = 10 + next(8);
				(carrier->*Get(UnitTurretTypeTag())) = armor->getSize() > 1 ? next(6) - 1 : -1;
				(carrier->*Get(UnitMovementTag())) = flies ? MT_FLY : MT_WALK;
				(carrier->*Get(UnitFirstMovementTag())) = fliesFirst ? MT_FLY : MT_WALK;
				(carrier->*Get(UnitFirstFactionTag())) = static_cast<UnitFaction>(next(3));
				const int health = carrier->getBaseStats()->health;
				(carrier->*Get(UnitHealthTag())) = next(3) == 0 ? -next(health * 3) : health;
				out << (first ? "" : ",") << "{\"armor\":\"" << type << "\",\"right\":\"" << hands[0] << "\",\"left\":\"" << hands[1] << "\",\"leftActive\":" << flag(leftActive)
					<< ",\"female\":" << flag(carrier->getGender() == GENDER_FEMALE) << ",\"stand\":" << carrier->getStandHeight() << ",\"kneel\":" << carrier->getKneelHeight() << ",\"turretType\":" << carrier->getTurretType()
					<< ",\"flies\":" << flag(flies) << ",\"fliesFirst\":" << flag(fliesFirst) << ",\"faction\":" << static_cast<int>(carrier->getOriginalFaction()) << ",\"overkill\":" << carrier->getOverKillDamage() << ",\"health\":" << health << ",";
				first = false;
				drawPose(out, mod, battle, carrier, tftd);
			}
		}
	}
	out << "],\"carrier\":" << (carrier ? carrier->getId() : -1);
	std::cout << "compared: " << units << " units in 16 poses each (drawing routines " << listOf(routines) << "), " << onFloors << " items on floors, " << shown.size() - onFloors << " in hands, " << armors << " armors in 40 poses each (drawing routines " << listOf(armorRoutines) << ")" << std::endl;
	return out.str();
}

// The planning player's draws, on the maps of the draws before.
std::string plans(Game &game, SavedBattleGame *battle, std::map<int, Map*> &maps, const int (*sizes)[2], const std::vector<const Armor*> &largeArmors, bool scripted)
{
	step("plans");
	Pathfinding *pathfinding = battle->getPathfinding();
	BattleAction *action = battle->getBattleGame()->getCurrentAction();
	std::vector<BattleUnit*> own, seen, strangers;
	for (BattleUnit *unit : *battle->getUnits())
	{
		if (unit->isOut() || !unit->getTile()) continue;
		if (unit->getFaction() == FACTION_PLAYER) own.push_back(unit);
		else strangers.push_back(unit);
		if (unit->getFaction() != FACTION_PLAYER && unit->getVisible()) seen.push_back(unit);
	}
	std::vector<BattleItem*> weapons, amps, launchers;
	for (BattleItem *item : *battle->getItems())
	{
		const BattleType type = item->getRules()->getBattleType();
		if (type == BT_FIREARM || type == BT_GRENADE || type == BT_PROXIMITYGRENADE || type == BT_PSIAMP || type == BT_MELEE) weapons.push_back(item);
		if (type == BT_PSIAMP) amps.push_back(item);
		if (type == BT_FIREARM && item->getRules()->getWaypoints() != 0) launchers.push_back(item);
	}
	if (own.empty() || weapons.empty()) throw std::runtime_error("no unit to plan with, or no weapon");
	std::ostringstream out;
	std::map<int, int> types;
	int paths = 0, large = 0, falls = 0, marks = 0, texts = 0, enlarged = 0;
	const char *dump = std::getenv("ORACLE_MAP_DUMP");
	const int draws = 160;
	const int frames[] = {0, 2};
	for (int draw = 0; draw < draws; ++draw)
	{
		step(("plan " + std::to_string(draw)).c_str());
		const int which = frames[next(2)];
		const int width = sizes[which][0], height = sizes[which][1];
		Map *map = maps.at(which);
		Camera *camera = map->getCamera();
		BattleUnit *unit = own[next(static_cast<int>(own.size()))];
		const bool walks = draw % 4 == 3;
		// The port refuses the path of an armor that does not move, as its walk is none (docs/battle-movement-status.md).
		for (int tries = 0; walks && !unit->getArmor()->allowsMoving() && tries < 200; ++tries) unit = own[next(static_cast<int>(own.size()))];
		battle->setSelectedUnit(unit);
		// No side of a save has a large unit of its own: in the plain games some have a large armor where it has the room.
		const Armor *worn = unit->getArmor();
		if (!scripted && next(walks ? 4 : 3) < (walks ? 3 : 1) && worn->getSize() == 1)
		{
			bool fits = true;
			for (int x = 0; x < 2; ++x)
				for (int y = 0; y < 2; ++y)
				{
					const Tile *tile = battle->getTile(unit->getPosition() + Position(x, y, 0));
					fits = fits && tile && (!tile->getUnit() || tile->getUnit() == unit);
				}
			if (fits)
			{
				unit->setTile(nullptr, battle);
				(unit->*Get(UnitArmorTag())) = largeArmors[next(static_cast<int>(largeArmors.size()))];
				unit->setTile(battle->getTile(unit->getPosition()), battle);
				++enlarged;
			}
		}
		const Position from = unit->getPosition();
		Position target;
		const int choice = next(20);
		if (choice == 0) target = from;
		else if (choice < 7 && !seen.empty() && !walks) target = seen[next(static_cast<int>(seen.size()))]->getPosition();
		// Few saves see a stranger, so that X-COM's own are aimed at too.
		else if (choice < 12 && !walks) target = own[next(static_cast<int>(own.size()))]->getPosition();
		else
		{
			const int reach = choice < 16 ? 7 : 25;
			do
			{
				target = from + Position(next(2 * reach + 1) - reach, next(2 * reach + 1) - reach, 0);
				target.z = next(3) == 0 ? next(battle->getMapSizeZ()) : from.z;
				// Somewhere to go, as a rule.
				if (walks && battle->getTile(target)) pathfinding->calculate(unit, target, BAM_NORMAL);
			} while (!battle->getTile(target) || (walks && pathfinding->getPath().empty() && next(200)));
		}
		camera->centerOnPosition(target, false);
		if (camera->getShowAllLayers()) camera->toggleShowAllLayers();
		if (camera->getShowSingleLayer()) camera->toggleShowSingleLayer();
		const int steps = 1 + next(5);
		for (int step = 0; step < steps; ++step) map->animate(false);
		Options::oxceFOW = 0;
		(map->*Get(MapNightTag())) = 0;
		map->resetObstacles();
		(map->*Get(MapInfoTag())) = next(5) != 0;
		Options::oxceDisableInfoOnThrowCursor = next(3) == 0;
		Options::battleRealisticAccuracy = next(2) != 0;
		Options::battleRealisticImprovedAimed = next(2) != 0;
		Options::battleRealisticCoverEfficiency = next(4);
		Options::battleUFOExtenderAccuracy = next(2) != 0;
		Options::useChanceToHit = next(2) != 0;
		Options::forceFire = next(3) != 0;
		Options::strafe = true;
		const bool alt = next(2) != 0, ctrl = next(3) == 0;
		SDL_SetModState(static_cast<SDLMod>((alt ? KMOD_LALT : 0) | (ctrl ? KMOD_LCTRL : 0)));
		// The action, for any item, and the cursor that BattlescapeGame::setupCursor gives it.
		*action = BattleAction();
		action->actor = unit;
		action->targeting = true;
		const int pick = next(6);
		action->weapon = pick == 0 && !amps.empty() ? amps[next(static_cast<int>(amps.size()))] : pick == 1 && !launchers.empty() ? launchers[next(static_cast<int>(launchers.size()))] : weapons[next(static_cast<int>(weapons.size()))];
		const RuleItem *rule = action->weapon->getRules();
		const BattleActionType shots[] = {BA_SNAPSHOT, BA_AUTOSHOT, BA_AIMEDSHOT, BA_THROW}, psi[] = {BA_MINDCONTROL, BA_PANIC, BA_USE};
		action->type = next(5) == 0 ? BA_THROW : rule->getBattleType() == BT_PSIAMP || next(10) == 0 ? psi[next(3)] : rule->getWaypoints() != 0 || next(8) == 0 ? BA_LAUNCH : shots[next(rule->getBattleType() == BT_FIREARM ? 3 : 4)];
		action->sprayTargeting = action->type == BA_AUTOSHOT && next(4) == 0;
		int cursor = action->type == BA_THROW ? CT_THROW : action->type == BA_MINDCONTROL || action->type == BA_PANIC || action->type == BA_USE ? CT_PSI : action->type == BA_LAUNCH ? CT_WAYPOINT : CT_AIM;
		if (walks && next(4) != 0) cursor = next(6) == 0 ? CT_NONE : CT_NORMAL;
		map->setCursorType(static_cast<CursorType>(cursor), 1);
		++types[action->type];
		texts += cursor >= CT_AIM;
		Position place;
		camera->convertMapToScreen(target, &place);
		place += camera->getMapOffset();
		const int mouseX = place.x + 16, mouseY = place.y + 22;
		map->setSelectorPosition(mouseX, mouseY);
		out << (draw ? "," : "") << "{\"width\":" << width << ",\"height\":" << height << ",\"x\":" << camera->getMapOffset().x << ",\"y\":" << camera->getMapOffset().y << ",\"z\":" << camera->getMapOffset().z
			<< ",\"steps\":" << steps << ",\"cursor\":" << cursor << ",\"mouseX\":" << mouseX << ",\"mouseY\":" << mouseY << ",\"alt\":" << flag(alt) << ",\"ctrl\":" << flag(ctrl) << ",\"selected\":" << unit->getId() << ",\"armor\":\"" << unit->getArmor()->getType() << "\""
			<< ",\"item\":" << action->weapon->getId() << ",\"type\":" << static_cast<int>(action->type) << ",\"spray\":" << flag(action->sprayTargeting) << ",\"info\":" << flag(map->*Get(MapInfoTag())) << ",\"throwPlain\":" << flag(Options::oxceDisableInfoOnThrowCursor)
			<< ",\"realistic\":" << flag(Options::battleRealisticAccuracy) << ",\"improvedAimed\":" << flag(Options::battleRealisticImprovedAimed) << ",\"cover\":" << Options::battleRealisticCoverEfficiency << ",\"extender\":" << flag(Options::battleUFOExtenderAccuracy)
			<< ",\"chanceToHit\":" << flag(Options::useChanceToHit) << ",\"forceFire\":" << flag(Options::forceFire) << ",\"breaths\":[";
		bool first = true;
		for (BattleUnit *breather : *battle->getUnits())
		{
			if (breather->isOut() || !breather->getArmor()->drawBubbles()) continue;
			(breather->*Get(UnitBreathesTag())) = false;
			(breather->*Get(UnitBreathTag())) = 0;
			out << (first ? "" : ",") << "[" << breather->getId() << ",0]";
			first = false;
		}
		// Where the others were seen last: often in the level shown, seldom longer ago than the last turn.
		out << "],\"contacts\":[";
		first = true;
		for (BattleUnit *stranger : strangers)
		{
			Position last = stranger->getPosition();
			if (next(2)) last.z = camera->getViewLevel();
			const int spotted = next(4) == 0 ? 0 : battle->getTileIndex(last), turns = next(4), scanned = next(3) == 0 ? battle->getTurn() - next(2) : -1;
			(stranger->*Get(UnitSpottedTag())) = spotted;
			(stranger->*Get(UnitSeenTag())) = static_cast<Uint8>(turns);
			(stranger->*Get(UnitScannedTag())) = scanned;
			marks += alt && cursor != CT_NONE && ((spotted && turns <= 1 && last.z == camera->getViewLevel()) || scanned == battle->getTurn());
			out << (first ? "" : ",") << "[" << stranger->getId() << "," << spotted << "," << turns << "," << scanned << "]";
			first = false;
		}
		out << "],\"waypoints\":[";
		std::vector<Position> *waypoints = map->getWaypoints();
		waypoints->clear();
		if (next(3) == 0)
			for (int count = 1 + next(16); count > 0; --count)
			{
				const Position at = next(3) ? target : target + Position(next(5) - 2, next(5) - 2, 0);
				if (!battle->getTile(at)) continue;
				out << (waypoints->empty() ? "" : ",") << battle->getTileIndex(at);
				waypoints->push_back(at);
			}
		const int preview = next(8);
		(map->*Get(MapPathArrowsTag())) = (preview & 1) != 0;
		(map->*Get(MapPathTimeTag())) = (preview & 2) != 0;
		(map->*Get(MapPathEnergyTag())) = (preview & 4) != 0;
		out << "],\"preview\":" << preview;
		bool previewed = false;
		if (walks)
		{
			// BattlescapeGame::primaryAction's way to a move.
			pathfinding->calculate(unit, target, BAM_NORMAL);
			const Armor *armor = unit->getArmor();
			const bool longer = pathfinding->getPath().size() > 1 || alt;
			const BattleActionMove move = ctrl ? longer ? armor->allowsRunning(unit->isSmallUnit()) ? BAM_RUN : BAM_NORMAL : armor->allowsStrafing(unit->isSmallUnit()) ? BAM_STRAFE : BAM_NORMAL
				: alt && armor->allowsSneaking(unit->isSmallUnit()) ? BAM_SNEAK : BAM_NORMAL;
			if (move != BAM_NORMAL) pathfinding->calculate(unit, target, move);
			// The preview takes the move from the keys anew, by the length of this other path.
			const bool runs = ctrl && armor->allowsRunning(unit->isSmallUnit()) && (pathfinding->getPath().size() > 1 || alt);
			const bool strafes = !runs && ctrl && armor->allowsStrafing(unit->isSmallUnit()) && pathfinding->getPath().size() == 1;
			const bool sneaks = !runs && alt && armor->allowsSneaking(unit->isSmallUnit());
			if (move == (strafes ? BAM_STRAFE : runs ? BAM_RUN : sneaks ? BAM_SNEAK : BAM_NORMAL)) previewed = pathfinding->previewPath();
			if (previewed)
			{
				++paths;
				large += unit->isBigUnit();
				for (int index = 0; index < battle->getMapSizeXYZ(); ++index) falls += battle->getTile(index)->getPreview() == Pathfinding::DIR_DOWN;
				out << ",\"path\":{\"target\":" << battle->getTileIndex(target) << ",\"move\":" << static_cast<int>(move) << "}";
			}
		}
		map->drawRect(0, 0, width, height, 15);
		(map->*Get(MapDrawTag()))(map);
		SDL_Surface *surface = map->getSurface();
		uint64_t hash = 14695981039346656037ull;
		std::ofstream pixels;
		if (dump) pixels.open(std::string(dump) + "/plan-" + std::to_string(draw) + ".bin", std::ios::binary);
		for (int y = 0; y < height; ++y)
		{
			const Uint8 *row = static_cast<const Uint8*>(surface->pixels) + y * surface->pitch;
			for (int x = 0; x < width; ++x) hash = (hash ^ row[x]) * 1099511628211ull;
			if (dump) pixels.write(reinterpret_cast<const char*>(row), width);
		}
		out << ",\"hash\":\"" << hashOf(hash) << "\"}";
		if (previewed) pathfinding->removePreview();
		if (unit->getArmor() != worn)
		{
			unit->setTile(nullptr, battle);
			(unit->*Get(UnitArmorTag())) = worn;
			unit->setTile(battle->getTile(unit->getPosition()), battle);
		}
		waypoints->clear();
	}
	SDL_SetModState(KMOD_NONE);
	*action = BattleAction();
	battle->setSelectedUnit(nullptr);
	std::cout << "planning: " << texts << " draws with a cursor that aims, actions";
	for (const auto &pair : types) std::cout << " " << pair.first << " (" << pair.second << ")";
	std::cout << ", " << weapons.size() << " weapons, " << amps.size() << " psi amps, " << launchers.size() << " launchers, " << paths << " paths, " << large << " of large units (" << enlarged << " draws with one), " << falls << " tiles to fall from, " << marks << " contacts" << std::endl;
	return out.str();
}

std::string quoted(const std::string &text)
{
	std::string result = "\"";
	for (char c : text)
	{
		if (c == '"' || c == '\\') result += '\\';
		result += c;
	}
	return result + '"';
}

std::string surfaceHash(Surface &surface)
{
	uint64_t hash = 14695981039346656037ull;
	for (int y = 0; y < surface.getHeight(); ++y)
		for (int x = 0; x < surface.getWidth(); ++x) hash = (hash ^ surface.getPixel(x, y)) * 1099511628211ull;
	return hashOf(hash);
}

// With ORACLE_MAP_DUMP, the picture's pixels as panel-<number>.bin.
std::string panelHash(Surface &target)
{
	static int pictures = 0;
	const std::string number = std::to_string(pictures++);
	if (const char *dump = std::getenv("ORACLE_MAP_DUMP"))
	{
		std::ofstream pixels(std::string(dump) + "/panel-" + number + ".bin", std::ios::binary);
		for (int y = 0; y < target.getHeight(); ++y)
			for (int x = 0; x < target.getWidth(); ++x) pixels.put(static_cast<char>(target.getPixel(x, y)));
	}
	return surfaceHash(target);
}

std::string places(BattlescapeState &screen)
{
	std::ostringstream out;
	for (Surface *surface : screen.*Get(StateSurfacesTag()))
		out << (out.tellp() ? " " : "") << surface->getX() << "," << surface->getY() << "," << surface->getWidth() << "," << surface->getHeight();
	return out.str();
}

std::string panels(Game &game, BattlescapeState &screen, SavedBattleGame *battle)
{
	step("panels");
	const uint32_t before = state;
	state = 16;
	const int frame = battle->getAnimFrame();
	int shownFrame = frame;
	BattleUnit *selected = battle->getSelectedUnit();
	const bool names = battle->isNameDisplay();
	auto &surfaces = screen.*Get(StateSurfacesTag());
	std::ostringstream out;
	out << "{\"width\":" << Options::baseXResolution << ",\"height\":" << Options::baseYResolution << ",\"selected\":" << (selected ? selected->getId() : -1)
		<< ",\"mana\":" << flag(screen.*Get(StateManaTag())) << ",\"tooltips\":" << flag(Options::battleTooltips) << ",\"links\":" << flag(Options::oxceLinks) << ",\"strings\":[";
	std::set<std::string> types;
	for (BattleUnit *unit : *battle->getUnits())
		if (!unit->getGeoscapeSoldier()) { types.insert(unit->getType()); types.insert(unit->getUnitRules()->getRace()); }
	bool first = true;
	for (const std::string &type : types)
	{
		out << (first ? "" : ",") << "[" << quoted(type) << "," << quoted(game.getLanguage()->getString(type)) << "]";
		first = false;
	}
	SDL_Color *colors = screen.*Get(StatePaletteTag());
	uint64_t palette = 14695981039346656037ull;
	for (int i = 0; i < 256; ++i)
		for (Uint8 part : {colors[i].r, colors[i].g, colors[i].b}) palette = (palette ^ part) * 1099511628211ull;
	out << "],\"palette\":\"" << hashOf(palette) << "\",\"places\":\"" << places(screen) << "\",\"units\":[";
	(screen.*Get(StateRankTag()))->clear();
	(screen.*Get(StateTinyTag()))->clear();
	(screen.*Get(StateHealthTag()))->setColor(screen.*Get(StateHealthColorTag()));
	const auto draw = [&]
	{
		Surface target(Options::baseXResolution, Options::baseYResolution);
		target.setPalette(colors);
		for (Surface *surface : surfaces)
			if (surface != screen.*Get(StateMapTag())) surface->blit(target.getSurface());
		return panelHash(target);
	};
	std::vector<BattleUnit*> shown = {nullptr};
	for (BattleUnit *unit : *battle->getUnits())
		if (unit->getFaction() == FACTION_PLAYER && !unit->isOut()) for (int round = 0; round < 3; ++round) shown.push_back(unit);
	first = true;
	for (BattleUnit *unit : shown)
	{
		const char *hands[] = {"", "STR_LEFT_HAND", "STR_RIGHT_HAND"};
		const int at = shownFrame += next(24), kneeled = next(2), hand = next(3), noLeft = next(2), noRight = next(2), display = next(2);
		(battle->*Get(BattleFrameTag())) = at;
		battle->setNameDisplay(display);
		battle->setSelectedUnit(unit);
		bool wasKneeled = false, wasNoLeft = false, wasNoRight = false;
		std::string wasHand;
		if (unit)
		{
			wasKneeled = std::exchange(unit->*Get(UnitKneeledTag()), kneeled != 0);
			wasHand = std::exchange(unit->*Get(UnitReactsTag()), hands[hand]);
			wasNoLeft = std::exchange(unit->*Get(UnitNoLeftTag()), noLeft != 0);
			wasNoRight = std::exchange(unit->*Get(UnitNoRightTag()), noRight != 0);
		}
		screen.updateSoldierInfo(false);
		// The count of the buttons, the colour of the first and the hash of all of them.
		(screen.*Get(StateBlinkTag()))();
		std::ostringstream sight;
		{
			Surface target(Options::baseXResolution, Options::baseYResolution);
			target.setPalette(colors);
			auto &buttons = screen.*Get(StateSightTag());
			auto &numbers = screen.*Get(StateSightNumberTag());
			int count = 0;
			for (auto *button : buttons) { count += button->getVisible(); button->blit(target.getSurface()); }
			for (auto *number : numbers) number->blit(target.getSurface());
			sight << "[" << count << "," << (count ? static_cast<int>(target.getPixel(buttons[0]->getX() + 1, buttons[0]->getY() + 1)) : 0) << ",\"" << surfaceHash(target) << "\"]";
		}
		for (auto *button : screen.*Get(StateSightTag())) button->setVisible(false);
		for (auto *number : screen.*Get(StateSightNumberTag())) number->setVisible(false);
		out << (first ? "" : ",") << "{\"unit\":" << (unit ? unit->getId() : -1) << ",\"frame\":" << at << ",\"kneeled\":" << flag(kneeled) << ",\"hand\":\"" << hands[hand] << "\",\"noLeft\":" << flag(noLeft)
			<< ",\"noRight\":" << flag(noRight) << ",\"nameDisplay\":" << flag(display) << ",\"name\":" << quoted((screen.*Get(StateNameTag()))->getText()) << ",\"sight\":" << sight.str() << ",\"hash\":\"" << draw() << "\"}";
		first = false;
		if (unit)
		{
			(unit->*Get(UnitKneeledTag())) = wasKneeled;
			(unit->*Get(UnitReactsTag())) = wasHand;
			(unit->*Get(UnitNoLeftTag())) = wasNoLeft;
			(unit->*Get(UnitNoRightTag())) = wasNoRight;
		}
	}
	out << "],\"items\":[";
	first = true;
	for (BattleItem *item : *battle->getItems())
	{
		if (!item->getOwner() || item->getOwner()->getFaction() != FACTION_PLAYER || item->getOwner()->isOut()) continue;
		const int at = shownFrame += next(24), left = next(2), reacts = next(4) == 0, never = next(4) == 0, fuse = next(3) - 1, enabled = next(2);
		(battle->*Get(BattleFrameTag())) = at;
		const int wasFuse = item->getFuseTimer();
		const bool wasEnabled = item->isFuseEnabled();
		item->setFuseTimer(fuse);
		item->setFuseEnabled(enabled != 0);
		std::vector<Surface*> parts;
		const auto drawIn = [&](InteractiveSurface *hand, std::vector<NumberText*> &ammo, std::vector<NumberText*> &medikit, NumberText *two)
		{
			(screen.*Get(StateItemTag()))(item, hand, ammo, medikit, two, reacts != 0, never != 0);
			hand->setVisible(true);
			parts.push_back(hand);
			for (auto *number : ammo) parts.push_back(number);
			for (auto *number : medikit) parts.push_back(number);
			parts.push_back(two);
		};
		if (left) drawIn(screen.*Get(StateLeftTag()), screen.*Get(StateLeftAmmoTag()), screen.*Get(StateLeftMedikitTag()), screen.*Get(StateLeftTwoTag()));
		else drawIn(screen.*Get(StateRightTag()), screen.*Get(StateRightAmmoTag()), screen.*Get(StateRightMedikitTag()), screen.*Get(StateRightTwoTag()));
		Surface target(Options::baseXResolution, Options::baseYResolution);
		target.setPalette(colors);
		for (Surface *part : parts) part->blit(target.getSurface());
		out << (first ? "" : ",") << "{\"item\":" << item->getId() << ",\"type\":" << quoted(item->getRules()->getType()) << ",\"frame\":" << at << ",\"left\":" << flag(left) << ",\"reacts\":" << flag(reacts)
			<< ",\"never\":" << flag(never) << ",\"fuse\":" << fuse << ",\"enabled\":" << flag(enabled) << ",\"hash\":\"" << panelHash(target) << "\"}";
		first = false;
		item->setFuseTimer(wasFuse);
		item->setFuseEnabled(wasEnabled);
	}
	out << "],\"warnings\":[";
	WarningMessage *warning = screen.*Get(StateWarningTag());
	for (int i = 0; i < 12; ++i)
	{
		const int steps = i == 0 ? 0 : i == 1 ? 24 : next(24);
		screen.warningRaw("Not enough Time Units! 12");
		for (int at = 0; at < steps; ++at) warning->fade();
		Surface target(Options::baseXResolution, Options::baseYResolution);
		target.setPalette(colors);
		warning->blit(target.getSurface());
		out << (i ? "," : "") << "{\"steps\":" << steps << ",\"hash\":\"" << panelHash(target) << "\"}";
	}
	warning->setVisible(false);
	const int options[] = {Options::displayWidth, Options::displayHeight, Options::battlescapeScale, Options::baseXResolution, Options::baseYResolution};
	Options::displayWidth = 1366;
	Options::displayHeight = 1001;
	Options::battlescapeScale = SCALE_SCREEN_DIV_2;
	int dX = 0, dY = 0;
	screen.resize(dX, dY);
	out << "],\"resized\":{\"dX\":" << dX << ",\"dY\":" << dY << ",\"places\":\"" << places(screen) << "\"}}";
	Options::displayWidth = options[3];
	Options::displayHeight = options[4];
	Options::battlescapeScale = SCALE_SCREEN;
	screen.resize(dX, dY);
	Options::displayWidth = options[0];
	Options::displayHeight = options[1];
	Options::battlescapeScale = options[2];
	(battle->*Get(BattleFrameTag())) = frame;
	battle->setNameDisplay(names);
	battle->setSelectedUnit(selected);
	state = before;
	return out.str();
}

std::string drawings(Game &game, SavedBattleGame *battle)
{
	step("drawings");
	Mod *mod = game.getMod();
	const Position size(battle->getMapSizeX(), battle->getMapSizeY(), battle->getMapSizeZ());
	// The number under the crosshair needs an action: plans() has it.
	Options::oxceShowAccuracyOnCrosshair = 0;
	battle->setSelectedUnit(nullptr);
	std::string shades;
	std::vector<Position> dark, marked;
	std::vector<BattleUnit*> walkers;
	const int sizes[][2] = {{320, 200}, {640, 400}, {427, 240}, {1280, 720}};
	std::map<int, Map*> maps;
	const auto newMap = [&](int which)
	{
		Map *map = new Map(&game, sizes[which][0], sizes[which][1], 0, 0, sizes[which][1] - mod->getInterface("battlescape")->getElement("icons")->h);
		map->init();
		return map;
	};
	maps[0] = newMap(0);
	const bool marks = maps[0]->*Get(MapIndicatorTag());
	bool scripted = false;
	for (const std::string &type : mod->getArmorsList())
	{
		const auto *select = mod->getArmor(type)->getScript<ModScript::SelectUnitSprite>().dataEvents();
		const auto *recolor = mod->getArmor(type)->getScript<ModScript::RecolorUnitSprite>().dataEvents();
		scripted = scripted || (select && (select[0] || select[1])) || (recolor && (recolor[0] || recolor[1]));
	}
	for (int index = 0; index < battle->getMapSizeXYZ(); ++index)
	{
		Tile *tile = battle->getTile(index);
		shades += "0123456789ABCDEF"[tile->getShade()];
		(tile->*Get(TileAnimationTag())) = static_cast<Uint8>(animationOffset(tile->getPosition(), tile->getSmoke(), tile->getFire()));
		for (int part = O_FLOOR; part < O_MAX; ++part)
		{
			auto &cache = (tile->*Get(TileCacheTag()))[part];
			if (!cache.isUfoDoor) cache.currentFrame = 0; // the steps since the load
		}
		auto *top = tile->getTopItem();
		const bool own = top && (hasOwnScript<ModScript::SelectItemSprite>(mod, top->getRules()) || hasOwnScript<ModScript::RecolorItemSprite>(mod, top->getRules()));
		scripted = scripted || own;
		if (top && marks && top->getUnit() && top->getUnit()->getStatus() == STATUS_UNCONSCIOUS && top->getUnit()->indicatorsAreEnabled() && tile->isDiscovered(O_FLOOR)) marked.push_back(tile->getPosition());
		if (top && !own && tile->isDiscovered(O_FLOOR) && dark.size() < 24) dark.push_back(tile->getPosition());
	}
	// The arrows that Alt shows over the units that were seen or scanned come in plans() too.
	for (BattleUnit *unit : *battle->getUnits())
	{
		(unit->*Get(UnitSpottedTag())) = 0;
		(unit->*Get(UnitScannedTag())) = -1;
		if (!unit->isOut() && unit->getTile() && (unit->getFaction() == FACTION_PLAYER || unit->getVisible())) walkers.push_back(unit);
	}
	int moves = 0, upright = 0, levels = 0, breaths = 0, enlarged = 0;
	std::vector<const Armor*> large;
	for (const std::string &type : mod->getArmorsList())
		if (mod->getArmor(type)->getSize() > 1) large.push_back(mod->getArmor(type));
	std::set<int> moved, movedRoutines;
	std::ostringstream out;
	out << "{\"animationFrame\":" << battle->getAnimFrame() << ",\"shades\":\"" << shades << "\",\"draws\":[";
	const char *dump = std::getenv("ORACLE_MAP_DUMP");
	const int still = 48, forgets = still + 96;
	const int draws = forgets + static_cast<int>(dark.size());
	for (int draw = 0; draw < draws; ++draw)
	{
		const bool moving = draw >= still && draw < forgets && !walkers.empty();
		// Small ones, with the unit in the middle.
		const int which = moving ? next(2) * 2 : next(4);
		step(("draw " + std::to_string(draw)).c_str());
		const int width = sizes[which][0], height = sizes[which][1];
		if (!maps[which]) maps[which] = newMap(which);
		Map *map = maps[which];
		Camera *camera = map->getCamera();
		Position middleOfDraw;
		middleOfDraw.x = next(size.x);
		middleOfDraw.y = next(size.y);
		middleOfDraw.z = next(size.z);
		if (draw < still && draw % 6 == 5 && !marked.empty()) middleOfDraw = marked[draw / 6 % marked.size()];
		if (draw == forgets)
			for (const Position &at : dark) battle->getTile(at)->setDiscovered(false, O_FLOOR);
		if (draw >= forgets) middleOfDraw = dark[draw - forgets];
		BattleUnit *walker = moving ? walkers[next(static_cast<int>(walkers.size()))] : nullptr;
		if (walker) middleOfDraw = walker->getPosition();
		camera->centerOnPosition(middleOfDraw, false);
		const bool all = next(6) == 0, single = next(8) == 0;
		if (camera->getShowAllLayers() != all) camera->toggleShowAllLayers();
		if (camera->getShowSingleLayer() != single) camera->toggleShowSingleLayer();
		const int steps = 1 + next(5);
		for (int step = 0; step < steps; ++step) map->animate(false);
		// Under the fog a forgotten floor that a unit still sees would be lit, which no battle has.
		Options::oxceFOW = draw < forgets ? draw % 3 : 0;
		Options::oxceFOWColor = next(17);
		const int night = next(4) == 0 ? 1 + next(16) : 0;
		const int fade = 4 + next(13);
		(map->*Get(MapNightTag())) = night;
		(map->*Get(MapFadeTag())) = fade;
		(map->*Get(MapDebugTag())) = 0;
		const int cursor = next(3) == 0 ? CT_AIM : next(4) == 0 ? CT_NONE : CT_NORMAL;
		const int cursorSize = cursor == CT_NORMAL ? 1 + next(2) : 1;
		map->setCursorType(static_cast<CursorType>(cursor), cursorSize);
		const int mouseX = next(width), mouseY = next(height);
		map->setSelectorPosition(mouseX, mouseY);
		map->resetObstacles();
		out << (draw ? "," : "") << "{\"width\":" << width << ",\"height\":" << height << ",\"x\":" << camera->getMapOffset().x << ",\"y\":" << camera->getMapOffset().y << ",\"z\":" << camera->getMapOffset().z
			<< ",\"all\":" << (all ? "true" : "false") << ",\"single\":" << (single ? "true" : "false") << ",\"steps\":" << steps << ",\"fog\":" << Options::oxceFOW << ",\"fogColor\":" << Options::oxceFOWColor
			<< ",\"night\":" << night << ",\"fade\":" << fade << ",\"cursor\":" << cursor << ",\"cursorSize\":" << cursorSize << ",\"mouseX\":" << mouseX << ",\"mouseY\":" << mouseY << ",\"obstacles\":[";
		const int obstacles = next(3) == 0 ? 400 : 0;
		// The marks lie around the middle, in four parts and for a unit.
		const Position middle = camera->getCenterPosition();
		bool firstMark = true;
		for (int mark = 0; mark < obstacles; ++mark)
		{
			const Position at(middle.x + next(21) - 10, middle.y + next(21) - 10, next(size.z));
			const int part = next(5);
			Tile *tile = battle->getTile(at);
			if (!tile) continue;
			tile->setObstacle(part);
			out << (firstMark ? "" : ",") << battle->getTileIndex(at) * 5 + part;
			firstMark = false;
		}
		const bool shown = obstacles && next(4) != 0;
		if (shown) map->enableObstacles();
		// Alt shows where the units face, unless Ctrl is held.
		const int keys = next(3);
		SDL_SetModState(static_cast<SDLMod>(keys == 0 ? KMOD_LALT : keys == 1 && next(3) == 0 ? KMOD_LALT | KMOD_LCTRL : KMOD_NONE));
		const bool alt = (SDL_GetModState() & KMOD_ALT) != 0, ctrl = (SDL_GetModState() & KMOD_CTRL) != 0;
		out << "],\"breaths\":[";
		// Map::animate starts the breaths at random, so each has its frame here: 0 for none, and the last is never drawn.
		bool firstBreath = true;
		for (BattleUnit *unit : *battle->getUnits())
		{
			if (unit->isOut() || !unit->getArmor()->drawBubbles()) continue;
			const int frame = next(3) == 0 ? 0 : 1 + next(18);
			(unit->*Get(UnitBreathesTag())) = frame != 0;
			(unit->*Get(UnitBreathTag())) = frame;
			breaths += frame != 0;
			out << (firstBreath ? "" : ",") << "[" << unit->getId() << "," << frame << "]";
			firstBreath = false;
		}
		out << "]";
		Position start;
		const UnitStatus stood = walker ? walker->getStatus() : STATUS_STANDING;
		const int faced = walker ? walker->getDirection() : 0;
		const bool kneeled = walker && walker->isKneeled(), floating = walker && walker->isFloating();
		const Armor *worn = walker ? walker->getArmor() : nullptr;
		bool registered = false;
		if (walker)
		{
			start = walker->getPosition();
			if (!scripted && draw % 3 == 0)
			{
				bool fits = true;
				for (int x = 0; x < 2; ++x)
					for (int y = 0; y < 2; ++y)
					{
						const Tile *tile = battle->getTile(start + Position(x, y, 0));
						fits = fits && tile && (!tile->getUnit() || tile->getUnit() == walker);
					}
				if (fits)
				{
					walker->setTile(nullptr, battle);
					(walker->*Get(UnitArmorTag())) = large[next(static_cast<int>(large.size()))];
					walker->setTile(battle->getTile(start), battle);
					++enlarged;
				}
			}
			const int bulk = walker->getArmor()->getSize();
			static const int alongX[] = {0, 1, 1, 1, 0, -1, -1, -1}, alongY[] = {-1, -1, 0, 1, 1, 1, 0, -1};
			Position to;
			int direction;
			for (int tries = 0; ; ++tries)
			{
				direction = next(10);
				to = start;
				if (direction < 8) { to.x += alongX[direction]; to.y += alongY[direction]; if (next(3) == 0) to.z += next(2) ? 1 : -1; }
				else to.z += direction == 8 ? 1 : -1;
				bool fits = true;
				for (int x = 0; x < bulk; ++x)
					for (int y = 0; y < bulk; ++y)
					{
						const Tile *tile = battle->getTile(to + Position(x, y, 0));
						fits = fits && tile && (!tile->getUnit() || tile->getUnit() == walker);
					}
				if (fits) break;
				if (tries == 200) throw std::runtime_error("a unit has no tile to go to");
			}
			registered = next(5) != 0;
			walker->startWalking(direction, to, battle);
			const int phases = direction >= 8 || direction % 2 == 0 ? 8 : 16;
			const int phase = next(phases);
			for (int step = 0; step < phase; ++step) walker->keepWalking(battle, true);
			if (registered) battle->getTileEngine()->addMovingUnit(walker);
			const auto index = [&](const Position &at) { return battle->getTileIndex(at); };
			out << ",\"mover\":{\"unit\":" << walker->getId() << ",\"armor\":\"" << walker->getArmor()->getType() << "\"" << ",\"registered\":" << flag(registered) << ",\"dir\":" << walker->getDirection() << ",\"vertical\":" << walker->*Get(UnitVerticalTag())
				<< ",\"status\":" << static_cast<int>(walker->getStatus()) << ",\"phase\":" << phase << ",\"at\":" << index(walker->getPosition()) << ",\"to\":" << index(walker->getDestination()) << ",\"from\":" << index(walker->getLastPosition())
				<< ",\"floating\":" << flag(walker->isFloating()) << "}";
			++moves;
			upright += direction >= 8;
			levels += direction < 8 && to.z != start.z;
			moved.insert(walker->getId());
			movedRoutines.insert(walker->getArmor()->getDrawingRoutine());
		}
		BattleUnit *selected = walker && next(2) ? walker : nullptr;
		battle->setSelectedUnit(selected);
		out << ",\"selected\":" << (selected ? selected->getId() : -1);
		step("terrain");
		map->drawRect(0, 0, width, height, 15);
		(map->*Get(MapDrawTag()))(map);
		SDL_Surface *surface = map->getSurface();
		uint64_t hash = 14695981039346656037ull;
		std::ofstream pixels;
		if (dump) pixels.open(std::string(dump) + "/draw-" + std::to_string(draw) + ".bin", std::ios::binary);
		for (int y = 0; y < height; ++y)
		{
			const Uint8 *row = static_cast<const Uint8*>(surface->pixels) + y * surface->pitch;
			for (int x = 0; x < width; ++x) hash = (hash ^ row[x]) * 1099511628211ull;
			if (dump) pixels.write(reinterpret_cast<const char*>(row), width);
		}
		if (walker)
		{
			if (registered) battle->getTileEngine()->removeMovingUnit(walker);
			walker->setTile(nullptr, battle);
			(walker->*Get(UnitArmorTag())) = worn;
			walker->setTile(battle->getTile(start), battle);
			(walker->*Get(UnitPositionTag())) = start;
			(walker->*Get(UnitLastPositionTag())) = start;
			(walker->*Get(UnitDestinationTag())) = start;
			(walker->*Get(UnitDirectionTag())) = faced;
			(walker->*Get(UnitVerticalTag())) = 0;
			(walker->*Get(UnitWalkTag())) = 0;
			(walker->*Get(UnitStatusTag())) = stood;
			(walker->*Get(UnitKneeledTag())) = kneeled;
			(walker->*Get(UnitFloatingTag())) = floating;
		}
		out << ",\"obstaclesShown\":" << flag(shown) << ",\"alt\":" << flag(alt) << ",\"ctrl\":" << flag(ctrl) << ",\"hash\":\"" << hashOf(hash) << "\"}";
	}
	SDL_SetModState(KMOD_NONE);
	for (const Position &at : dark) battle->getTile(at)->setDiscovered(true, O_FLOOR);
	out << "],\"forgotten\":[";
	for (size_t index = 0; index < dark.size(); ++index) out << (index ? "," : "") << battle->getTileIndex(dark[index]);
	std::cout << "on the map: " << moves << " moving poses of " << moved.size() << " units (drawing routines " << listOf(movedRoutines) << "; " << upright << " straight up or down, " << levels << " to another level, " << enlarged << " in a large armor), " << marked.size()
		<< " marked bodies, " << breaths << " breaths, " << dark.size() << " items on forgotten floors" << std::endl;
	out << "],\"plans\":[" << plans(game, battle, maps, sizes, large, scripted) << "]" << sprites(mod, battle, scripted) << "}";
	return out.str();
}
}

int main(int argc, char *argv[])
{
	std::map<std::string, std::string> named;
	for (int i = 1; i + 1 < argc; i += 2) named[argv[i]] = argv[i + 1];
	if (argc != 9 || !named.count("-scenario") || !named.count("-output") || !named.count("-data") || !named.count("-user"))
	{
		std::cerr << "usage: battle_map_probe -scenario <file> -output <file> -data <folder> -user <folder>" << std::endl;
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
		std::vector<std::string> arguments = {"battle_map_probe", "-data", scenario.data, "-user", scenario.user};
		std::vector<char*> pointers;
		for (auto &argument : arguments) pointers.push_back(argument.data());
		YAML::setGlobalErrorHandler();
		CrossPlatform::processArgs(static_cast<int>(pointers.size()), pointers.data());
		if (!Options::init()) throw std::runtime_error("Options::init refused the arguments");
		Options::baseXResolution = Options::displayWidth;
		Options::baseYResolution = Options::displayHeight;
		Screen::updateScale(Options::battlescapeScale, Options::baseXBattlescape, Options::baseYBattlescape, false);
		Screen::updateScale(Options::geoscapeScale, Options::baseXGeoscape, Options::baseYGeoscape, false);
		Game *game = new Game("battle map");
		State::setGamePtr(game);
		oracleGame = game;
		Options::updateMods();
		game->loadMods();
		game->loadLanguages();
		SavedGame *saved = new SavedGame();
		saved->load(scenario.save, game->getMod(), game->getLanguage());
		game->setSavedGame(saved);
		SavedBattleGame *battle = saved->getSavedBattle();
		if (battle == nullptr) throw std::runtime_error("the save holds no battle");
		Options::baseXResolution = Options::baseXGeoscape;
		Options::baseYResolution = Options::baseYGeoscape;
		game->getScreen()->resetDisplay(false);
		game->setState(new GeoscapeState);
		battle->loadMapResources(game->getMod());
		Options::baseXResolution = Options::baseXBattlescape;
		Options::baseYResolution = Options::baseYBattlescape;
		game->getScreen()->resetDisplay(false);
		BattlescapeState *battlescape = new BattlescapeState;
		game->pushState(battlescape);
		battle->setBattleState(battlescape);
		State *initialised = nullptr;
		settle(*game, initialised);
		if (drive(*game, initialised)) throw std::runtime_error("the battle ended in the first think");
		std::ofstream out(named["-output"], std::ios::binary);
		const std::string panel = panels(*game, *battlescape, battle);
		out << "{\"panel\":" << panel << "," << drawings(*game, battle).substr(1) << "\n";
		out.close();
		std::fflush(nullptr);
		std::_Exit(0);
	}
	catch (const std::exception &error)
	{
		std::cerr << "battle map failed: " << error.what() << std::endl;
		return 1;
	}
}
