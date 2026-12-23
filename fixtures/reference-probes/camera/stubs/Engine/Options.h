#pragma once

namespace OpenXcom
{
enum ScrollType { SCROLL_NONE, SCROLL_TRIGGER, SCROLL_AUTO };
namespace Options
{
inline int battleEdgeScroll = SCROLL_AUTO, battleDragScrollButton = 0, battleScrollSpeed = 8;
inline int keyBattleLeft = 1, keyBattleRight = 2, keyBattleUp = 3, keyBattleDown = 4;
}
}
