// Drives the reference's Camera.cpp (Phase 8 branch 3 S10) through random sequences of its calls and prints, as JSON, a hash of all that
// they give for each, which BattleMapTests compares with the port's. tools/capture-camera-reference.ps1 compiles it with the reference's own Camera.cpp and
// the stubs beside this file. BattleMapTests.Drive makes the same calls in the same order.
#include <cstdint>
#include <cstdio>
#include "Battlescape/Camera.h"
#include "Battlescape/Map.h"
#include "Engine/Action.h"
#include "Engine/Options.h"
#include "Engine/Timer.h"

using namespace OpenXcom;

static Uint8 held;
extern "C" Uint8 SDLCALL SDL_GetMouseState(int*, int*) { return held; }

static uint32_t state;
static int next(int bound)
{
	state = state * 1103515245u + 12345u;
	return (int)((state >> 8) % (uint32_t)bound);
}
static int between(int low, int high) { return low + next(high - low + 1); }

static uint64_t hash;
static void add(int value)
{
	for (int byte = 0; byte < 4; ++byte)
	{
		hash ^= (uint8_t)((uint32_t)value >> (8 * byte));
		hash *= 1099511628211ull;
	}
}
static void add(const Position& at) { add(at.x); add(at.y); add(at.z); }

// A place in the window: near its start, near its end or a little after it, about its start on both sides, or any.
static int place(int size)
{
	switch (next(4))
	{
	case 0: return next(70);
	case 1: return size - 70 + next(75);
	case 2: return between(-10, 10);
	default: return next(size);
	}
}

static uint64_t drive(uint32_t seed, int width, int height, double scale, int sizeX, int sizeY, int sizeZ, int edge, int drag, int speed, int spriteWidth, int spriteHeight)
{
	state = seed;
	hash = 14695981039346656037ull;
	held = 0;
	Options::battleEdgeScroll = edge;
	Options::battleDragScrollButton = drag;
	Options::battleScrollSpeed = speed;
	Map map;
	map.width = width; map.height = height; map.iconWidth = 320; map.iconHeight = 56; map.spriteHeight = spriteHeight;
	Timer mouse, key;
	Camera camera(spriteWidth, spriteHeight, sizeX, sizeY, sizeZ, &map, height - 56);
	camera.setScrollTimer(&mouse, &key);
	map.camera = &camera;
	for (int step = 0; step < 20000; ++step)
	{
		Action action;
		action.xScale = action.yScale = scale;
		action.xMouse = place((int)(width * scale));
		action.yMouse = place((int)(height * scale));
		switch (next(16))
		{
		case 0: held = (Uint8)next(8); break;
		case 1: action.ev.button.button = (Uint8)between(1, 5); camera.mousePress(&action, 0); add(action.ev.button.button); break;
		case 2: action.ev.button.button = (Uint8)between(1, 3); camera.mouseRelease(&action, 0); add(action.ev.button.button); break;
		case 3: case 4: case 5: camera.mouseOver(&action, 0); break;
		case 6: action.ev.key.keysym.sym = (SDLKey)between(1, 5); camera.keyboardPress(&action, 0); break;
		case 7: action.ev.key.keysym.sym = (SDLKey)between(1, 5); camera.keyboardRelease(&action, 0); break;
		case 8: if (mouse.isRunning()) for (int i = 0; i < 3; ++i) camera.scrollMouse(); break;
		case 9: if (key.isRunning()) for (int i = 0; i < 3; ++i) camera.scrollKey(); break;
		case 10:
			switch (next(3)) { case 0: camera.up(); break; case 1: camera.down(); break; default: camera.setViewLevel(between(-2, sizeZ + 1)); break; }
			break;
		case 11:
		{
			int x = between(-5, sizeX + 5), y = between(-5, sizeY + 5), z = next(sizeZ);
			camera.centerOnPosition(Position(x, y, z), next(2) != 0);
			break;
		}
		case 12: { int x = between(-40, 40), y = between(-40, 40); camera.jumpXY(x, y); break; }
		case 13: { int x = between(-90, 90), y = between(-90, 90); camera.scrollXY(x, y, next(2) != 0); break; }
		case 14: map.cursor = next(4) == 0 ? CT_NONE : CT_NORMAL; break;
		default:
			switch (next(6))
			{
			case 0: camera.stopKeyScrolling(); break;
			case 1: camera.stopMouseScrolling(); break;
			case 2: map.draw(); break;
			case 3: add(camera.toggleShowAllLayers()); break;
			case 4: camera.toggleShowSingleLayer(); break;
			default: { int x = between(-900, 900), y = between(-900, 900); camera.setMapOffset(Position(x, y, camera.getViewLevel())); break; }
			}
			break;
		}
		add(camera.getMapOffset());
		add(camera.getCenterPosition());
		add((mouse.isRunning() ? 1 : 0) + (key.isRunning() ? 2 : 0) + (map.redraw ? 4 : 0) + (camera.getShowAllLayers() ? 8 : 0) + (camera.getShowSingleLayer() ? 16 : 0));
		add(map.selectorX); add(map.selectorY);
		int screenX = between(-50, width + 50), screenY = between(-50, height + 50), x, y;
		camera.convertScreenToMap(screenX, screenY, &x, &y);
		add(x); add(y);
		int voxelX = between(-40, sizeX * 16), voxelY = between(-40, sizeY * 16), voxelZ = between(-60, sizeZ * 24);
		Position screen;
		camera.convertVoxelToScreen(Position(voxelX, voxelY, voxelZ), &screen);
		add(screen.x); add(screen.y);
		int tileX = between(-3, sizeX + 2), tileY = between(-3, sizeY + 2), tileZ = between(-1, sizeZ), flags = next(4), unitSize = next(4);
		add(camera.isOnScreen(Position(tileX, tileY, tileZ), (flags & 1) != 0, unitSize, (flags & 2) != 0) ? 1 : 0);
	}
	return hash;
}

// SDL renames it for its own entry point.
#undef main
int main()
{
	struct { uint32_t seed; int width, height; double scale; int x, y, z, edge, drag, speed, spriteWidth, spriteHeight; } runs[] =
	{
		{ 1, 320, 200, 2.0, 50, 50, 4, SCROLL_AUTO, 0, 8, 32, 40 },
		{ 2, 640, 400, 1.0, 60, 60, 8, SCROLL_AUTO, 2, 9, 32, 40 },
		{ 3, 427, 267, 3.0, 20, 40, 3, SCROLL_TRIGGER, 0, 12, 32, 40 },
		{ 4, 512, 320, 2.5, 10, 10, 1, SCROLL_TRIGGER, 2, 7, 32, 40 },
		{ 5, 320, 200, 1.2, 40, 20, 5, SCROLL_TRIGGER, 1, 40, 32, 40 },
		{ 6, 960, 540, 2.0, 70, 30, 6, SCROLL_NONE, 3, 5, 32, 40 },
		// A mod's BLANKS.PCK of another size.
		{ 7, 640, 360, 1.5, 30, 45, 4, SCROLL_AUTO, 0, 11, 50, 62 },
	};
	printf("{\"runs\": [");
	const char* separator = "";
	for (const auto& run : runs)
	{
		printf("%s\n{\"seed\": %u, \"width\": %d, \"height\": %d, \"scale\": %.1f, \"sizeX\": %d, \"sizeY\": %d, \"sizeZ\": %d, \"edgeScroll\": %d, \"dragButton\": %d, \"speed\": %d, "
			"\"spriteWidth\": %d, \"spriteHeight\": %d, \"hash\": \"%016llX\"}",
			separator, run.seed, run.width, run.height, run.scale, run.x, run.y, run.z, run.edge, run.drag, run.speed, run.spriteWidth, run.spriteHeight,
			(unsigned long long)drive(run.seed, run.width, run.height, run.scale, run.x, run.y, run.z, run.edge, run.drag, run.speed, run.spriteWidth, run.spriteHeight));
		separator = ",";
	}
	printf("\n]}\n");
	return 0;
}
