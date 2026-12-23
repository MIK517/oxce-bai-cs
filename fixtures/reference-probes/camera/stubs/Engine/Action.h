#pragma once
#include <SDL.h>

// What Camera.cpp reads of an Action: the event and the pointer in the window's pixels.
namespace OpenXcom
{
class Action
{
public:
	SDL_Event ev{};
	double xScale = 1, yScale = 1;
	int xMouse = -1, yMouse = -1;
	SDL_Event* getDetails() { return &ev; }
	double getXScale() const { return xScale; }
	double getYScale() const { return yScale; }
	int getXMouse() const { return xMouse; }
	int getYMouse() const { return yMouse; }
};
}
