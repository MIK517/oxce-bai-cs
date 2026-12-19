# ADR 0049: A presentation layer in the reference's logical coordinates

Status: accepted for Phase 8 (planning slice, 2026-12-13; maintainer's choice of reference layouts). Implemented by
Phase 8 branch 1 S4–S16 ([Phase 8 plan](../phase-8-plan.md)). Supersedes
[ADR 0032](0032-geoscape-ui-intentional-differences.md)'s "One 640×400 frame with popups" once branch 7 rebuilds the
geoscape.

## Context

Phase 8 ports the reference's screens (the [screen inventory](../phase-8-plan.md#screen-inventory) lists them). The
port has a screen stack (`ScreenNavigator`) but three drawing idioms (`PopupWidgets`, `BattleScreenBase`, the
logistics client's own), invented palettes, 640x400 layouts, one font, a fixed `en-US` language with its line breaks
flattened, and no screen tests ([audit](../project-audit-2026-12-13.md), UI1, UI3, TD4). The reference lays every
state out in 320x200 coordinates, and mods restyle states through the `interfaces` rules (`RuleInterface`: element
positions, sizes, colours, borders, backgrounds) that `State::add` applies, so a mod's screens look as designed only
if the port reads them the same way. Exact pixels stay a non-goal (the
[compatibility contract](../compatibility-contract.md)).

## Decision

**Coordinates and resolution.** Screens are built in the reference's logical coordinates. A 320x200 state is
centred in the base resolution (`State::centerAllSurfaces`); the geoscape and the battlescape fill it. The base
resolution follows the options as `Screen` does (`baseXResolution`, `baseYResolution`, `geoscapeScale`,
`battlescapeScale`, `Screen::updateScale` on a state change). The frame is scaled to the window as the reference's
options say: `keepAspectRatio` letterboxes, `nonSquarePixelRatio` stretches 320x200 to 4:3, nearest-neighbour by
default. The scalers and smoothing (`useScaleFilter`, `useHQXFilter`, `useXBRZFilter`, the OpenGL options) are
branch 12's.

**Widgets.** `Oxce.Engine` gets one widget layer ported from `src/Interface` (`Window` with its background and popup
animation, `Text`, `TextButton` and groups, `ToggleTextButton`, `ArrowButton`, `TextList`, `ScrollBar`, `TextEdit`,
`ComboBox`, `Slider`, `Frame`, `Bar`, `NumberText`, `ImageButton`, `ProgressBar`, `BattlescapeButton`, `Cursor`,
`FpsCounter`). They draw on `Oxce.Rendering`'s indexed surfaces and keep the reference's colour, shade and contrast
rules (`Text::setHighContrast`) where the player sees them. A screen's base class adds a widget with an interface ID
and category as `State::add` does, applying the rule's position, size, colours and border; `applyBattlescapeTheme`,
`setInterface`'s palette choice and the state palettes (`setStatePalette`, `setStandardPalette`, `setCustomPalette`)
are ported with it. The existing drawing idioms are removed as their screens move. `TouchState`'s nine subclasses
(the craft, purchase, sell, transfer, containment and new research and manufacture lists) are ported without its
touch buttons: their `touchComponentsAdd` elements are not read (ADR 0051).

**Content.** `RuntimePresentationContent` projects what the screens read: interfaces, palettes (the game's, custom
palettes, background palettes), fonts (big, small, the geoscape's; one `Font.dat` for every language, as in the reference), window backgrounds, the cursor, and
the `Mod.cpp` presentation keys the loaders now defer. Families are linked by per-family registration, not by growing
`RuntimeRuleLinker.Link` (ST8). A rule the reference cannot load as written is refused with an error diagnostic
(`OXCE-MOD-0032`) and skipped whole, which keeps the content from linking: a custom palette colour outside its palette
(the reference writes past the array, undefined behaviour), a JASC file on a palette of fewer than 256 colours (the
same) and a missing JASC file (the reference throws). A missing `GEODATA/PALETTES.DAT` or `BACKPALS.DAT`, which the
reference refuses while loading, does not stop the build, since rule-only builds and fixture mods carry no game data:
asking for one of those palettes throws the reference's file-map message instead. The same holds for the other game
files the reference's load needs, each with the reference's own message when the resource is asked for:
`FileRecord::at(<path>): requested file not found.` for those it opens by name (`Language/<fontName>`,
`GEODATA/INTERWIN.DAT`, `UFOGRAPH/TAC00.SCR` and `GEOGRAPH/TEXTURE.DAT`), and `Sprite <name> not found` for
`GEOBORD.SCR`, `BACK07.SCR` and `BACK06.SCR`, which it lists from the `GEOGRAPH` folder and then misses in `modResources`
(also when `ALTGEOBORD.SCR` or `ALTBACK07.SCR`, made from them, is asked for; `ALTBACK07.SCR` with a mod's `BACK07.SCR`
and no game file is opened by name again, so it gives the first message). A missing font image throws the file-map message
while the fonts load. A surface is built when it is first asked for, as the reference does with `lazyLoadResources` at its
default: a single-image `extraSprites` pack whose file is missing, cannot be decoded or is not named fails for that
surface only. The option's other value, every surface loaded at start, changes no result and is not read. Where the
reference crashes or reads undefined memory, the port throws instead: a font with no images (`getWidth` reads an empty
image list), a font image whose cell width is not positive or wider than the image (`init` divides by zero), a glyph
lookup with neither the character nor `?` mapped (`getChar` dereferences `end()`), a single-image `extraSprites`
pack with no files (`loadSurface` reads the first entry of an empty map), and a popup window without a state (the
port's `Window` constructor throws; the reference's `Window::think` dereferences the null state), and among the
buttons (Phase 8 branch 1 S10) a grouped image or battlescape button pressed while its group has no selection
(`(*_group)->invert` and `->toggle`), an inverted battlescape button without its pressed copy (`_altSurface->blit`), a
battlescape button added without a parent (`State::add`'s `copy(parent)`) and an arrow button's scroll timer firing
without a list (`_list->scrollUp`), and in the text list (S11a) a row with a cell past the columns where a column
width is read (`_columns[i]`), a row added before the fonts, and the visible rows counted with a positive height before
the fonts or with `setBig` and no big font (`_font->getHeight()` on a null font), and a selectable list without a
background under the cursor (`_selector->copy(_bg)`) or before the fonts give it a selector, arrows drawn without a font, a scroll bar drawn or handed the wheel without a list
(`_list->getRowsDoNotUse()`), Page Up or Down on an overflowing list not added to a screen
(`state->hasOnlyOneScrollableTextList()`), a scroll left past the rows by `removeLastRow` (`_rows[_scroll]`), and a row
added before `setArrowColumn` whose arrows are read (`_arrowLeft[i]`), and in the text edit (S12) a character measured
before the fonts (`_text->getFont()->getCharSize` on a null font), in the combo box and slider (S12b) a
combo box without a state (`_state->setModal`), a dropdown sized or options translated before the fonts and language
(`_button->getFont()`, `_lang->getString`), a dropdown starting past the screen's bottom (negative window and list
sizes) or of a font with no row height (an endless loop), and a slider drag on a track exactly as wide as its thumb
(`(int)Round` of 0/0), and in the compositor (S13) a state pushed while already on the stack (which
`popState` would delete twice) and a pop of an empty stack (`_states.back()`), and in the transition (S13b) a legacy
screen given a logical widget or blitted into a logical frame (the rule below, with no reference counterpart), and in
the input (S14) a `pauseMode` outside 0 to 3 (read past `kbFocusRun` and `stateRun`), `keyboardMode`'s
`KEYBOARD_VIRTUAL` (the reference's on-screen keyboard, not ported) and a screen's cursor read without a compositor's
cursor, and among the battle's small screens (S16) a state popping itself without a compositor (`_game->popState()`) and (S16b) a briefing without the screen
context's display (`_game->getScreen()->resetDisplay`), and in the screen base (S8) a standard palette of other than 256
colours and a background block past `BACKPALS.DAT`'s (`setStandardPalette` reads past both), and in the battle client's
route to the layer (S16c, port-only) a layer screen asked for without `BattleUiContext.Layer`, a battlescape interface
without the `icons` height (`Map::getMessageY`) and a briefing phase in which the battle answers no briefing;
the mouse refresh at a new top (Game::run's `SDL_MOUSEMOTION` built with `state`, `xrel` and `yrel` left
uninitialised, undefined behaviour) carries the held buttons and zero deltas, and when that refresh itself changes the
stack every event waits for the next cycle, where the reference hands one polled event to the new, uninitialised top
before its `!_init` break; Alt+Enter, Ctrl+G and Alt+F8 act on a repeated key alike, as SDL 1.2 sends repeats only
while a text edit enabled them; a combo box's hovered index with the list open and no row under the cursor is the selection,
where the reference widens `getSelectedRow`'s unsigned -1 to a 64-bit `size_t` and returns 4294967295; `FPSInactive` at 0
with `FPS` above it is no limit without the focus, where the reference divides by it and converts infinity to an integer;
the scroll bar of an overflowing list that was cleared (`clearList` leaves it visible) has a thumb as high as the bar,
where the reference divides by the 0 rows and converts infinity and NaN; a mouse event one pixel left of the frame is still
a mouse event, where `Action::isMouseAction` takes an x of -1 for none; a key action's character that is not a Unicode scalar
value, or a text edit's text with a lone surrogate, is refused, where the reference's 16-bit SDL 1.2 `unicode` could
carry a surrogate that `convUtf32ToUtf8` encodes. Until their branches port them, the surfaces
`Mod::loadBattlescapeResources` owns (except `TAC00.SCR`, loaded with the screens' surfaces since S16) and every surface set but the globe's
(`TEXTURE.DAT`, `GlobeMarkers`) are refused
when asked for with a `NotSupportedException` naming the owning branch: the geoscape's and basescape's sets
(`BASEBITS.PCK`, `INTICON.PCK`, `SCANG.DAT` and the empty sets mods fill) branches 7 and 8, the battlescape's surfaces,
sets and `modResources`' `UNIBORD.PCK` fix-up branch 3.

**Language.** A language service looks strings up with the reference's fallback, keeps `{NEWLINE}`, `{SMALLLINE}`
and `{ALT}` as `Language.cpp` turns them into tokens for `Text`, formats arguments and plurality per language
(`LanguagePlurality`), and takes the `language` option. English literals in `Oxce.Engine` become keys (port-only
strings get port-owned keys in an English table).

**Composition.** A root compositor draws the stack as `Game::run` does: from the last screen that fills the window
up to the top, with the top screen's palette for the whole frame. Screens own their modal state; nullable mode fields
in clients are replaced by screens (the geoscape's in branch 7).

**The transition.** Until branches 3, 7, 8 and 9 replace them, the 640x400 battlescape, geoscape and logistics screens
stay. Such a legacy screen counts as a full screen. While one is the bottom of the drawn stack, the compositor builds a
640x400 frame: logical screens above it are drawn at twice their size, centred. The frame still takes the top screen's
palette: the legacy screen's indices are remapped to it by a 256-entry nearest-colour table, built when either palette
changes. A legacy screen never draws a logical widget, and a logical screen never draws a legacy idiom. The host scales
the 640x400 frame into the window by the same `keepAspectRatio` rule as the base frame, with the bands of its own 16:10
aspect rather than the base resolution's, and maps the mouse back through those bands, the scale, and the logical
states' centring and doubling.

The inverse bridge, while the legacy `ScreenNavigator` is still the host's stack (the battle client, Phase 8 branch 1
S16c): a legacy client opens a layer screen through a `LayerScreenClient` on that navigator, which owns a compositor of
its own with the legacy client below as a `LegacyClientState`. A popup is drawn over it in the 640x400 legacy frame; a
full screen's base frame is drawn doubled and centred in the 640x400 frame, cut at its edges. Every such compositor
shares the one `ScreenContext` and rebinds its `Screens`, palette, cursor position and mod palette when it is built, so
only the newest open layer client may push or pop; an older one revealed again after a newer one closed is not supported.
The fatal wounds window opens once the run that asked for it has been shown rather than at once over the remaining
states (`requestEndTurn`), since the rules have already run; it is presentation only.

**Screen tests.** A harness in `tests/Shared` pushes a screen (one that needs a session port, ADR 0053, takes it in its
constructor; the harness holds none), scripts input (actions,
clicks at logical coordinates, text) and reads a structural dump: each widget's ID, type, rectangle, visibility, text
and colours, and the frame's palette. Optional indexed-frame snapshots (pixels and palette) are compared with an update
switch (`OXCE_UPDATE_SNAPSHOTS=1`). Public tests use a synthetic font and interface fixture mod, and their snapshots
are PNG files beside the test. A snapshot drawn from owned assets is derived from them, so it is never committed: such
tests compare a hash kept with the test, and their PNG files are written under the ignored `fixtures/private/`. Every
ported screen has a structural test; snapshots are for drawing code (widgets, the map renderer, the globe).

## Consequences

- One look and one input path for every screen, and a mod's interface changes reach the port's screens.
- Today's 640x400 screens are rebuilt: the battle's in branches 1, 3 and 4, the geoscape's in branch 7, the logistics
  client's in branches 8 and 9; until then the transition rule above composes them with the new screens.
- ADR 0032's "One 640×400 frame with popups" is superseded at branch 7, which reviews its other decisions (commands go
  through headless validation, chunked time, selection) and amends those the rebuilt screens change.
- Layout differences from the reference that a branch accepts are recorded in that branch's ADR, as ADR 0032 did.
