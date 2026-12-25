# ADR 0051: Input actions over the key options; the display's size, density and modes

Status: accepted for Phase 8 (planning slice, 2026-12-13). Implemented by Phase 8 branch 1 S13 and S14; the key
binding screen is branch 2's ([Phase 8 plan](../phase-8-plan.md)).

## Context

`Oxce.Engine` compares raw SDL3 key codes (about 80 comparisons), and the battlescape uses keys the port chose. The
user options hold the reference's 140 key bindings as SDL 1.2 key codes (`keyBattleEndTurn` is 8), with no
translation, and no Engine file reads `UserOptions` ([ADR 0046](0046-user-options.md);
[audit](../project-audit-2026-12-13.md), UI4). The window has no high-pixel-density flag, its frame size is fixed at
creation, and its scaling is a non-integer letterbox.

## Decision

**Actions.** Each key option is an input action. A fixed table translates the option's SDL 1.2 key code to the SDL3
key code and back, so `options.cfg` stays the reference's file; codes the table lacks are kept and reported once
(the game and its smoke run print them at start; branch 2 logs them).
Screens ask whether an input event is an action (`keyOk`, `keyCancel`, `keyBattleEndTurn` …), never for a raw code.
Modifier behaviour stays the reference's (Ctrl, Shift and Alt read where its states read them). Text entry uses
SDL3 text input events, separate from actions.

**Mouse.** The reference's cursor sprite (`Cursor`), the drag-scroll options (button, time and pixel tolerance), the
wheel's options and the mouse capture option are honoured.
A motion's distance (`InterfaceAction.DeltaX`, `DeltaY`) is in the window's pixels, as SDL gives it and as `dragScrollPixelTolerance`
counts it; who moves something by it adds the distances up and then divides by the display's scale, as the reference does (branch 3
S10). While the battle's map is dragged the system's pointer is put back to the middle after each motion. The reference keeps SDL 1.2
from reporting that; SDL3 reports it as a motion of no distance, which the drag passes over. SDL3's distances can have fractions, which
are added up and not cut.

**Display.** The window requests high pixel density; the logical size comes from the base resolution (ADR 0049) and
can change at a state change, so the host recreates its texture when it does. Window modes (fullscreen, borderless,
windowed with its saved position, resizable) follow the options and the options screen changes them live.
Fullscreen is SDL3's desktop fullscreen, not the reference's video mode switch (S13c, 2026-12-14): the display takes the
desktop's size while fullscreen, without writing it into `displayWidth`/`displayHeight` or resizing the states, and the
window comes back at its saved size. (What an OK of the options does with the base resolution and with a window that gets its size
late: [ADR 0054](0054-menus-saves-and-options.md), "The video page".) After opening the window and after each mode change the host reads the window's
actual size into the display, as `resetDisplay` takes the surface's; SDL3 sends no resize for the requested size, so
Game::run's `startupEvent` skip is not kept. The loop is the reference's: the top thinks on every pass, a frame is drawn
by the `FPS` and `FPSInactive` options, and a resizable window is never smaller than 320x200.

**Not in Phase 8: controller and touch** (maintainer, 2026-12-13). The reference has touch support (`TouchState`,
the `touchEnabled`, `oxceBattleTouchButtonsEnabled` and `oxceBaseTouchButtons` options) and no gamepad support, so a
controller would be a port-only feature. `TouchState` is not ported, `touchEnabled` and `oxceBaseTouchButtons` are kept unread (the battlescape's touch buttons are ported and read `oxceBattleTouchButtonsEnabled`, Phase 8 branch 3 S17b), and
`GameInputEventKind` gains no gamepad or touch kinds; Phase 9 decides them, and the action map is where they would
attach. The platforms matrix says so.

**Quitting.** The window's close and the system's quit shortcut (Alt+F4 on Windows, Cmd+Q on macOS) end the game before any
screen sees the event, as `CrossPlatform::isQuitShortcut` does.

## Consequences

- Key bindings changed in the reference work in the port and the other way round.
- Every screen ported in Phase 8 is driven by actions; the harness (ADR 0049) scripts actions, not codes.
- High DPI and window modes are checked on each operating system in branch 12.
