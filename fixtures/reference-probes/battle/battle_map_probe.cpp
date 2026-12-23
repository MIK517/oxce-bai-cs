// The reference's own Map::drawTerrain over a battle save (Phase 8 branch 3 S11, S13), linked and run by tools/capture-battle-map-reference.ps1.
// The battle is loaded as the battle oracle's harness does, whose file is included with its main renamed. Then the probe draws the map at random places, sizes, levels, cursors, fogs and
// steps of the animation, and writes each draw's parameters with a hash (FNV-1a, 64 bits) of its indexed pixels; the port's test makes the same draws.
//
// No save has an item on a floor that X-COM has not discovered. So up to 24 tiles with an item have their floor forgotten after the 48th draw, and one more draw for each has it in its middle.
//
// What the port draws in a later slice is taken out first: a unit of a drawing routine that is not ported stands on no tile, no unit is selected, breathes or has an arrow, and the body of an unconscious unit that would have a mark lies on none.
//
// After the map come single sprites on a small patterned surface: UnitSprite::draw of every unit of the save with a ported routine, in random poses (so also those that no save has), and
// ItemSprite::draw and drawShadow of every item on a known floor or in a hand, all with the mod's scripts. A game without such scripts has all its armors drawn as well, on one unit with random weapons in its hands.
//
// Usage: battle_map_probe -scenario <file> -output <file> -data <folder> -user <folder>, with ORACLE_MAP_DUMP=<folder> for the pixels of each draw.
#include <SDL.h>
#undef main
#define main oracleMain
#include "battle_oracle_probe.cpp"
#undef main
#define main SDL_main

#include "Battlescape/Camera.h"
#include "Battlescape/ItemSprite.h"
#include "Battlescape/Map.h"
#include "Battlescape/UnitSprite.h"
#include "Engine/GraphSubset.h"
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

// The drawing routines of the port so far (S13); the others come with S14.
bool isPorted(const Armor *armor)
{
	const int routine = armor->getDrawingRoutine();
	return routine <= 3 || routine == 10 || (routine >= 13 && routine <= 15) || routine == 22;
}

const char *flag(bool value) { return value ? "true" : "false"; }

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
	int units = 0, others = 0, armors = 0;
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
		if (!isPorted(unit->getArmor())) { ++others; continue; }
		++units;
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
			if (!isPorted(armor)) continue;
			++armors;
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
	std::cout << "compared: " << units << " units (" << others << " of other drawing routines left out), " << onFloors << " items on floors, " << shown.size() - onFloors << " in hands, " << armors << " armors" << std::endl;
	return out.str();
}

std::string drawings(Game &game, SavedBattleGame *battle)
{
	step("drawings");
	Mod *mod = game.getMod();
	const Position size(battle->getMapSizeX(), battle->getMapSizeY(), battle->getMapSizeZ());
	// The number under the crosshair (S15) needs the selected unit.
	Options::oxceShowAccuracyOnCrosshair = 0;
	battle->setSelectedUnit(nullptr);
	std::string removed, shades;
	std::vector<Position> dark;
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
		if (tile->getUnit() && !isPorted(tile->getUnit()->getArmor())) tile->setUnit(nullptr);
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
		if (top && marks && top->getUnit() && top->getUnit()->getStatus() == STATUS_UNCONSCIOUS && top->getUnit()->indicatorsAreEnabled())
		{
			tile->getInventory()->clear();
			removed += (removed.empty() ? "" : ",") + std::to_string(index);
		}
		else if (top && !own && tile->isDiscovered(O_FLOOR) && dark.size() < 24) dark.push_back(tile->getPosition());
	}
	// The arrows that Alt shows over the units that were seen or scanned come with S15.
	for (BattleUnit *unit : *battle->getUnits())
	{
		(unit->*Get(UnitSpottedTag())) = 0;
		(unit->*Get(UnitScannedTag())) = -1;
	}
	std::ostringstream out;
	out << "{\"animationFrame\":" << battle->getAnimFrame() << ",\"removed\":[" << removed << "],\"shades\":\"" << shades << "\",\"draws\":[";
	const char *dump = std::getenv("ORACLE_MAP_DUMP");
	const int draws = 48 + static_cast<int>(dark.size());
	for (int draw = 0; draw < draws; ++draw)
	{
		const int which = next(4);
		step(("draw " + std::to_string(draw)).c_str());
		const int width = sizes[which][0], height = sizes[which][1];
		if (!maps[which]) maps[which] = newMap(which);
		Map *map = maps[which];
		Camera *camera = map->getCamera();
		Position middleOfDraw;
		middleOfDraw.x = next(size.x);
		middleOfDraw.y = next(size.y);
		middleOfDraw.z = next(size.z);
		if (draw == 48)
			for (const Position &at : dark) battle->getTile(at)->setDiscovered(false, O_FLOOR);
		if (draw >= 48) middleOfDraw = dark[draw - 48];
		camera->centerOnPosition(middleOfDraw, false);
		const bool all = next(6) == 0, single = next(8) == 0;
		if (camera->getShowAllLayers() != all) camera->toggleShowAllLayers();
		if (camera->getShowSingleLayer() != single) camera->toggleShowSingleLayer();
		const int steps = 1 + next(5);
		for (int step = 0; step < steps; ++step) map->animate(false);
		// Under the fog a forgotten floor that a unit still sees would be lit, which no battle has.
		Options::oxceFOW = draw < 48 ? draw % 3 : 0;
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
		// The breath is drawn at random (Map::animate); it comes with S14.
		for (BattleUnit *unit : *battle->getUnits()) (unit->*Get(UnitBreathesTag())) = false;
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
		out << "],\"obstaclesShown\":" << flag(shown) << ",\"alt\":" << flag(alt) << ",\"ctrl\":" << flag(ctrl) << ",\"hash\":\"" << hashOf(hash) << "\"}";
	}
	SDL_SetModState(KMOD_NONE);
	for (const Position &at : dark) battle->getTile(at)->setDiscovered(true, O_FLOOR);
	out << "],\"forgotten\":[";
	for (size_t index = 0; index < dark.size(); ++index) out << (index ? "," : "") << battle->getTileIndex(dark[index]);
	out << "]" << sprites(mod, battle, scripted) << "}";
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
		out << drawings(*game, battle) << "\n";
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
