// The reference's own Map::drawTerrain over a battle save (Phase 8 branch 3 S11), linked and run by tools/capture-battle-map-reference.ps1.
// The battle is loaded as the battle oracle's harness does, whose file is included with its main renamed. Then the probe draws the map at random places, sizes, levels, cursors, fogs and
// steps of the animation, and writes each draw's parameters with a hash (FNV-1a, 64 bits) of its indexed pixels; the port's test makes the same draws.
//
// No save has an item on a floor that X-COM has not discovered. So up to 24 tiles with an item have their floor forgotten after the 48th draw, and one more draw for each has it in its middle.
//
// What the port draws in a later slice is taken out first: the units stand on no tile, none is selected, and an item with a sprite script or the body of an unconscious unit (which may have a mark) lies on none.
//
// Usage: battle_map_probe -scenario <file> -output <file> -data <folder> -user <folder>, with ORACLE_MAP_DUMP=<folder> for the pixels of each draw.
#include <SDL.h>
#undef main
#define main oracleMain
#include "battle_oracle_probe.cpp"
#undef main
#define main SDL_main

#include "Battlescape/Camera.h"
#include "Battlescape/Map.h"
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
	for (int index = 0; index < battle->getMapSizeXYZ(); ++index)
	{
		Tile *tile = battle->getTile(index);
		tile->setUnit(nullptr);
		shades += "0123456789ABCDEF"[tile->getShade()];
		(tile->*Get(TileAnimationTag())) = static_cast<Uint8>(animationOffset(tile->getPosition(), tile->getSmoke(), tile->getFire()));
		for (int part = O_FLOOR; part < O_MAX; ++part)
		{
			auto &cache = (tile->*Get(TileCacheTag()))[part];
			if (!cache.isUfoDoor) cache.currentFrame = 0; // the steps since the load
		}
		auto *top = tile->getTopItem();
		if (top && (hasOwnScript<ModScript::SelectItemSprite>(mod, top->getRules()) || hasOwnScript<ModScript::RecolorItemSprite>(mod, top->getRules()) || (top->getUnit() && top->getUnit()->getStatus() == STATUS_UNCONSCIOUS)))
		{
			tile->getInventory()->clear();
			removed += (removed.empty() ? "" : ",") + std::to_string(index);
		}
		else if (top && tile->isDiscovered(O_FLOOR) && dark.size() < 24) dark.push_back(tile->getPosition());
	}
	std::ostringstream out;
	out << "{\"animationFrame\":" << battle->getAnimFrame() << ",\"removed\":[" << removed << "],\"shades\":\"" << shades << "\",\"draws\":[";
	const int sizes[][2] = {{320, 200}, {640, 400}, {427, 240}, {1280, 720}};
	const char *dump = std::getenv("ORACLE_MAP_DUMP");
	std::map<int, Map*> maps;
	const int draws = 48 + static_cast<int>(dark.size());
	for (int draw = 0; draw < draws; ++draw)
	{
		const int which = next(4);
		step(("draw " + std::to_string(draw)).c_str());
		const int width = sizes[which][0], height = sizes[which][1];
		if (!maps[which])
		{
			maps[which] = new Map(&game, width, height, 0, 0, height - mod->getInterface("battlescape")->getElement("icons")->h);
			maps[which]->init();
		}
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
		const int marks = next(3) == 0 ? 400 : 0;
		// The marks lie around the middle, in four parts and for a unit.
		const Position middle = camera->getCenterPosition();
		bool firstMark = true;
		for (int mark = 0; mark < marks; ++mark)
		{
			const Position at(middle.x + next(21) - 10, middle.y + next(21) - 10, next(size.z));
			const int part = next(5);
			Tile *tile = battle->getTile(at);
			if (!tile) continue;
			tile->setObstacle(part);
			out << (firstMark ? "" : ",") << battle->getTileIndex(at) * 5 + part;
			firstMark = false;
		}
		const bool shown = marks && next(4) != 0;
		if (shown) map->enableObstacles();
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
		char text[17];
		snprintf(text, sizeof text, "%016llX", static_cast<unsigned long long>(hash));
		out << "],\"obstaclesShown\":" << (shown ? "true" : "false") << ",\"hash\":\"" << text << "\"}";
	}
	out << "],\"forgotten\":[";
	for (size_t index = 0; index < dark.size(); ++index) out << (index ? "," : "") << battle->getTileIndex(dark[index]);
	out << "]}";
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
