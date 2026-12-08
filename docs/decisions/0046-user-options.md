# ADR 0046: User options

Status: accepted for Phase 7 branch 8 (created by S18a1, 2026-12-08). S18a2 adds its first-load section and S18b the airborne
transfer option's; the [plan's branch decision](../phase-7-plan.md#branch-8--battle-scripts-and-the-corpus) says which slice owns which.

## Context

The reference keeps its user options in global variables (`Options.inc.h`), each registered by an `OptionInfo` (`Options::create`,
`Options.cpp:64-91`, and the nine functions it calls) and persisted in `options.cfg` (`Options::load`, `Options::save`,
`:1317-1406`). The port had none: a battle read `BattleOptions` defaults with the mods' fixed options over them, and a new
campaign read the request's options. Two things need real user options: the mods' `recommendedUserOptions` applied once at the
first load (S18a2) and `canTransferCraftsWhileAirborne` (S18b), a user option that Final Mod Pack Extended recommends.

## The user options are host state, not campaign state

A save does not hold them (the reference's save writes a debugging snapshot of every registered option, `SavedGame.cpp:895-899`, which the port reads as `ReadReferenceOptions` and never applies as the user's options), a campaign
is not reproducible from them, and the options screen of Phase 8 edits them with no campaign loaded. So they live outside
`Oxce.Gameplay`:

- `Oxce.Core.Options` holds the values: `UserOptionCatalog` (the catalog), `UserOptions` (an immutable value) and
  `IUserOptionsStore` with `InMemoryUserOptionsStore` (tests, counts its saves). Gameplay and the engine read a `UserOptions` value
  and never a path or a file.
- `Oxce.Formats.Yaml` holds the saved form: `UserOptionsFile` (the YAML text) and `FileUserOptionsStore` (a file written
  atomically through a temporary file, as the save adapter writes saves). The app composes it with `options.cfg` in the user's local application data folder (S18a2).

## The catalog

The catalog holds every option the reference registers on desktop Windows: 382 (`Options::create`), 300 with a category (140 key
bindings, 115 flags, 45 integers) and 82 without (44 flags, 35 integers, 3 strings). The whole registration order is held because
the reference's load stops at the first entry that is no value of its type (see "The file"), and the stop depends on the order of
every option, categorized or not. The reference's recommended and fixed passes load only options that have a category and are not
key bindings (`Mod.cpp:2443-2479`, tested as `!category().empty()`, so the category `HIDDEN` counts): S18a2 filters on
`UserOptionInfo.Category` and `Type`, so an option without a category is held but never changed by a mod. Each value is kept as its
text in a canonical form (`true` or `false`, a decimal integer, a key code, a string), so Phase 8 reads the presentation options
without the port interpreting them. The flag `oxceRecommendedOptionsWereSet` is an option without a category; `UserOptions` offers
it as a property.

Holding an option is not honouring it. Gameplay reads only the options a slice wires to a reader (S18a2, S18b); an uncategorized
option that the reference's gameplay reads stays at its default effect: `soldierDiaries` (whether `Soldier::save` writes the diary and
`SavedGame::save` the mission statistics, `Soldier.cpp:336`, `SavedGame.cpp:878`) and `debug`, among others, are held, loaded and
saved, but a non-default value is unsupported until a reader exists, and the port behaves as the default. This is decided, not a gap
to close in S18a1: no reader of any option exists yet.

The defaults are desktop Windows': the `#else` branches of `__MOBILE__`, `__MORPHOS__` and `DINGOO`, `_WIN32` defined. The catalog is
the table of `UserOptionCatalog.Entries.cs`, in registration order, with each option's owner and the language ids of its category and
description. It is a table, not generated at build time or by a committed generator: the oracle checks it. The `user-options` oracle (`fixtures/expected/platform/user-options.expected.json`,
`tools/capture-user-options-reference.ps1`, `fixtures/reference-probes/platform/user_options_probe.cpp`) holds all 382 options and
`UserOptionCatalogTests` compares the table with it row by row, so a recapture shows a drift of the reference or of the table. The
probe inserts the nine registration functions, `Options.inc.h` and the enums of `Options.h` verbatim over a recording `OptionInfo`;
only the values of the SDL 1.2 key codes (`SDL_keysym.h`), `MIX_MAX_VOLUME`, `SDL_BUTTON_LEFT` and `SDL_BUTTON_MIDDLE`, the
`SDL_GrabMode` enum, the `LOG_*` levels and `Screen::ORIGINAL_WIDTH` and `ORIGINAL_HEIGHT` are copied, each with its source line.

The plan's first count (268 of 416) was a text count of `OptionInfo(` lines in `Options.cpp`: it included the lines of every
platform branch and the commented-out ones. The probe's 382 are the registered options.

## The file

`options.cfg` of the port is YAML with an `options` map. It is the port's own file, not the reference's: the reference's `mods`
list (the active mods) is Phase 8's and is not written. The rules follow `Options::load` and `Options::save`, with the deviations named below:

- a value is read as rapidyaml reads a scalar (`readVal(default)`, `node.hpp:1610-1650`, `charconv.hpp:1454-1497, 2446-2483`): one
  leading `+` is skipped; a flag is `true`, `True`, `TRUE`, `false`, `False` or `FALSE` (no other casing) or any integer, non-zero
  being true; an integer or a key code is decimal or has a `0x`, `0b` or `0o` prefix in either case, with an optional `-`, and
  wraps at 32 bits instead of overflowing; a string is any scalar, the empty one included. `UserOptions.With` reads its text the
  same way. The command-line and mod map load (`OptionInfo::load(map)`, stream reads) is a different reader and is S18a2's;
- an option whose entry is missing keeps its default (`readVal(default)` returns it only for a missing node). An entry that exists
  and is no value of the option's type stops the load: a word, `~`, an empty value, a map or a sequence for a flag or an integer
  makes the reference throw (`Yaml.h:474-485`) and `Options::load` returns false, with the options before it in registration order
  holding their file values and that option and every later one their defaults. The port stops the same way (`UserOptionsFile.Parse`);
- a key bound to a modifier key (`SDLK_LSHIFT`, `LCTRL`, `LALT`, `RSHIFT`, `RCTRL`, `RALT`: 304, 306, 308, 303, 305, 307) becomes
  unknown, 0 (`OptionInfo::load`);
- a file whose `options` map has `NewBattleMission` is an old file and is ignored (`Options::load` returns false), and so is text
  that is not YAML: both read as the defaults;
- `Options::save` sorts every option (all 382, by key, bytewise) and writes them, then appends the old file's entries the catalog
  does not know, "because they could be from a different fork". The port does the same with the entries its value holds
  (`UserOptions.Unrecognized`), with three decided differences: the value is read at load and does not re-read the file at save, so the
  unknown entries are written sorted by key rather than in file order; a key that repeats keeps its first value, as the reference
  does; and an unknown entry that is a map or a sequence is held and written with an empty value, as the reference writes
  `oldOption.val()`. A key of the catalog cannot be an unknown entry;
- **Decided deviation: an old or unreadable file is replaced by the next save.** The reference's save re-reads the existing file
  and, if it is not YAML, fails and leaves the file alone; if it is an old file, it keeps all its entries (`NewBattleMission`
  included) as unknown ones, so the rewritten file is still an old file and every later load ignores it, a reference defect. The
  port loads such a file as the defaults with no unknown entries, so its save writes a file that loads. It keeps no backup;
- `FileUserOptionsStore.Load` returns the defaults for a missing file or text that is no options file; a file it cannot open
  (`IOException`, `UnauthorizedAccessException`) is an error for the host;
- a missing file reads as the defaults; the first save creates the folder and the file (the reference saves defaults at startup:
  the host decides when the port does).

## S18a2: the first load and the readers

- `Oxce.Core.Options.ModUserOptions.Apply(store, recommended, fixed)` is `Mod::loadAll`'s three steps (`Mod.cpp:2443-2490`): the
  recommended options under `oxceRecommendedOptionsWereSet` (erasing `maximizeInfoScreens` and `oxceModValidationLevel`; the flag
  set; the store saved), the fixed options at every load (erasing those two and `oxceLinks`, `oxceUpdateCheck`,
  `oxceAutoNightVisionThreshold` and `oxceAlternateCraftEquipmentManagement`; the store saved again, so a fixed value outlives its
  mod), then the validation of `oxceMaxEquipmentLayoutTemplates`, which the reference does not save and the port returns in the value
  only. Each pass loads options with a category that are not key bindings, from the mods' text as `OptionInfo::load` reads it;
- the content carries `recommendedUserOptions` (merged across mods as `fixedUserOptions` is; compiled cache format 5);
- a new campaign's options (`CampaignOptions.FromUserOptions`) and a battle's (`BattleOptions.FromUserOptions`, `CampaignState.UserOptions`)
  are read from the applied user options; a loaded save keeps its recorded campaign options with the fixed ones over them; a battle
  option the rules model at one value only, and `autoCombat`, set in the applied options refuse the battle as a fixed one does;
- the oracle `user-options-first-load` captures the reference's block for eight scenarios. The app calls `Apply` after the content loads over
  `options.cfg` in the user's local application data folder (`oxce-bai-cs`), starts a new campaign with the applied options and gives them to a loaded
  save (`OxceSaveLoadOptions.UserOptions`, set before a saved battle is restored); a host that gives none leaves `CampaignState.UserOptions` null and
  the battle reads the defaults with the mods' fixed options. Phase 8 owns the options screen and where the folder is chosen.

## Left to S18b

`canTransferCraftsWhileAirborne` as a campaign option, with the transfer rules it gates.
