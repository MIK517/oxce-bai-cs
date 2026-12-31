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
  atomically through a temporary file, as the save adapter writes saves). The app composes it with `options.cfg` in the user folder, which is resolved at launch (S18a3, "The user folder" below).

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

The options that only the port has (since 2026-12-25; `portOthersPlayPress`, ADR 0055, and `portSoundFont`, `portAmbienceVolume` and `portOriginalSampleSpeed`, ADR 0057) are a list of their own,
`UserOptionCatalog.PortOnly`, after the reference's 382 in `UserOptionCatalog.All`. So the table stays equal to the oracle, and an
entry that stops the load stops it for the reference's options where it does there. Their keys begin with `port`, their texts are in
`PortStrings`, and the reference keeps them in a shared file as entries of another fork. Their owner is `UserOptionOwner.Port`.

**The port's own list** (2026-12-31, the maintainer's decision). The advanced options have a fourth button, "C# PORT", behind the three owners of the reference, and all options of the port are there and nowhere else. The four buttons take the room of the reference's three. The controls' page keeps its three, as the port has no key of its own. The list is the reference's own: groups by category, a click to change a value.

- The three of ADR 0057 have a category, for their group ("Audio", a text of the port's, as `STR_AUDIO` is the capitals of the page's button), and are marked as the player's alone (`UserOptionInfo.PlayerOnly`): no mod recommends or fixes them, and one that tries does not grey them. A mod can still set `portOthersPlayPress`, as before.
- `portAmbienceVolume` goes in steps of 5 from 0 to 100, and past an end at the other, as the reference's numbers do.
- `portSoundFont` is a text, which no list of the reference shows. A click takes the next font and a right click the one before: the system's instruments, the files of `SoundFonts`, and the chosen one if it is not among them. It is listed in the main menu only. The values' column is wider for its names there, up to half of the list, and a longer name loses its middle.
- The names and the values in `options.cfg` are the same as before.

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

`options.cfg` of the port is YAML with an `options` map. It is the port's own file, not the reference's; the reference's `mods`
list (the active mods) is in it since Phase 8 branch 2 ([ADR 0054](0054-menus-saves-and-options.md)). The rules follow `Options::load` and `Options::save`, with the deviations named below:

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
- `Options::save` sorts every option (all 382, by key, bytewise; the port's own among them) and writes them, then appends the old file's entries the catalog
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
  only. Each pass loads options with a category that are not key bindings and not the player's alone (`PlayerOnly`, "The port's own list" above), from the mods' text as `OptionInfo::load` reads it;
- the content carries `recommendedUserOptions` (merged across mods as `fixedUserOptions` is; compiled cache format 5);
- a new campaign's options (`CampaignOptions.FromUserOptions`) and a battle's (`BattleOptions.FromUserOptions`, `CampaignState.UserOptions`)
  are read from the applied user options; a loaded save keeps its recorded campaign options with the fixed ones over them; every
  battle option among them is played (`autoCombat`, the last that refused the battle, since Phase 8 branch 4 S18);
- the oracle `user-options-first-load` captures the reference's block for eight scenarios. The app calls `Apply` after the content loads over
  `options.cfg` in the user folder ("The user folder" below), starts a new campaign with the applied options and gives them to a loaded
  save (`OxceSaveLoadOptions.UserOptions`, set before a saved battle is restored); a host that gives none leaves `CampaignState.UserOptions` null and
  the battle reads the defaults with the mods' fixed options. Phase 8 owns the options screen.

## The user folder (S18a3)

S18a2 fixed `options.cfg` at `%LOCALAPPDATA%/oxce-bai-cs`. The maintainer replaced that on 2026-12-08: the folder of `options.cfg` and of the other
dynamic user files (the saves) is chosen at launch by `Oxce.Core.Options.UserFolderResolver`, over `IUserFolderFileSystem` (a real
implementation, `PhysicalUserFolderFileSystem`, in `Oxce.Formats.Yaml`, and a fake in the tests). The candidates, in priority order:

1. the `user` subfolder of the application folder (portable mode, the reference's `user/` next to the binary, `CrossPlatform.cpp:372` and `:383-391`, on Windows);
2. the platform's per-user data folder in an app-specific subfolder: `%LOCALAPPDATA%\oxce-bai-cs`, `$XDG_DATA_HOME/oxce-bai-cs` or
   `~/.local/share/oxce-bai-cs`, `~/Library/Application Support/oxce-bai-cs`;
3. an app-specific subfolder of the home folder, `~/.oxce-bai-cs` (`%USERPROFILE%\.oxce-bai-cs`), never the home folder itself.

A candidate counts only when it can be created and a file written and read in it. The first candidate that already exists wins: for the
candidates their folder (`CrossPlatform::folderExists`, as `Options::setFolders` tests it, so a player who deletes `options.cfg`
to reset the options keeps the saves in that folder; creating the `user` folder next to the binary therefore switches to portable mode). An existing candidate whose
folder cannot be written, or whose `options.cfg` cannot be opened for reading and writing, is skipped. With no existing candidate, the first usable one
wins. A launch argument, `--user-folder=<path>`, forces its folder, created when missing, and is refused
(`UserFolderUnavailableException`) when it cannot be written, instead of falling back. A base the system does not report (no `LOCALAPPDATA`,
no home) gives no candidate; the environment is asked first and the runtime's own folder (`Environment.GetFolderPath`, the shell's answer as the
reference asks it, `getpwuid` for a missing `HOME`) when a variable is unset. With no usable candidate, or a forced path that is invalid or unwritable,
the app prints the reason (the candidates it tried) and exits with code 2. The saves of a bare file name
(`--campaign-sdl ... <name>`, not `.` or `..`) go to `<user folder>/<master id>/`, as `Options::getMasterUserFolder` places them (the writer creates
the folder at the first save; the reference creates it at start-up, `Options.cpp:868-871`, so a `--load` of a bare name before any save is a file-not-found);
a destination with a directory part is used as given.

Followed from the reference (`Options::setFolders`, `CrossPlatform::findUserFolders`, `Options::loadArgs`): a list of candidates, an existing folder wins
over a creatable empty one, otherwise the first that can be created (`createFolder`), the old-style home subfolder (`~/.openxcom`), `XDG_DATA_HOME`
(tested before the macOS fallback, as `CrossPlatform.cpp:412-423` does) with the `~/.local/share` and `~/Library/Application Support` fallbacks, and a
command-line folder used as given (`-user`). Where the list decides otherwise:

- the reference prefers the last existing candidate (its working directory's `./user/` and the binary's `user/`, the portable mode) and the port the first,
  the list being in priority order;
- the portable candidate is the `user` subfolder of the application folder, as the reference's `user/` next to the binary. S18a3 first read the decision
  as the application folder itself (existence test `options.cfg`); the maintainer settled it on 2026-12-08 (S18a4): the subfolder, named `user` as in the
  reference, whose existence, like every other candidate's, makes it the portable folder. The application folder is never written unless `user` exists
  or is the first writable candidate, which creates it. The reference has the binary's `user/` on Windows only (`CrossPlatform.cpp:383-391`); on
  Linux and macOS its only portable candidate is the working directory's `./user/`, so `<application folder>/user` there comes from the maintainer's
  decision. Files an S18a3 build wrote into the application folder itself are no longer read;
- the reference's other candidates are not ported: the Documents folder (`Documents/OpenXcom/`), the working directory's `./user/`, the separate config folder (`findConfigFolder`, `-cfg`), with `options.cfg` living in the user folder;
- an existing candidate that cannot be written is skipped (the reference would fail at the save), and a forced folder that cannot be written is refused
  where the reference would use it.

The `mods` folder the reference creates and scans in the user folder (`Options.cpp:1264-1268`, `:956-957`), the `openxcom.log` it writes there
(`:905`) and `-user` itself came with Phase 8 branch 2 ([ADR 0054](0054-menus-saves-and-options.md)).

## S18b

`canTransferCraftsWhileAirborne` is a campaign option (`CampaignOptions.CanTransferCraftsWhileAirborne`, a user option field), read from the applied user
options for a new campaign, recorded in a save and fixable by a mod. The transfer rules it gates are in the status record's "S18b" and in ADR 0045's
"Airborne craft transfers (S18b)".
