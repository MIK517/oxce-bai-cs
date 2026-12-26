#pragma once
#include "Camera.h"

// What Camera.cpp calls of Map. Drawing and the selector are as in Map.cpp.
namespace OpenXcom
{
enum CursorType { CT_NONE, CT_NORMAL };
class Map
{
public:
	int width, height, iconWidth, iconHeight, spriteHeight;
	int selectorX = 0, selectorY = 0;
	bool redraw = false;
	CursorType cursor = CT_NORMAL;
	Camera* camera = nullptr;
	int getWidth() const { return width; }
	int getHeight() const { return height; }
	int getIconWidth() const { return iconWidth; }
	int getIconHeight() const { return iconHeight; }
	CursorType getCursorType() const { return cursor; }
	void invalidate() { redraw = true; }
	void draw() { redraw = false; }
	void refreshSelectorPosition()
	{
		int oldX = selectorX, oldY = selectorY;
		camera->convertScreenToMap(0, 0 + spriteHeight / 4, &selectorX, &selectorY);
		if (oldX != selectorX || oldY != selectorY) redraw = true;
	}
};
}
