# ADR 0054: The menus, the save list and the options screens

Status: accepted for Phase 8 (branch 2 planning slice, 2026-12-19). Implemented by Phase 8 branch 2 ([Phase 8
plan](../phase-8-plan.md#branch-2--menus-saves-and-options)), which records what it changes. Builds on [ADR
0037](0037-host-authoritative-session.md), [ADR 0046](0046-user-options.md), [ADR 0049](0049-presentation-layer.md),
[ADR 0051](0051-input-actions-and-display.md) and [ADR 0053](0053-client-session-port.md).

## Context

The game has no menu. `Oxce.App` starts from a command line that names the installation, the master, an add-on and one
save path, and runs the 640x400 geoscape in `SdlIndexedWindowHost`; `ScreenApp` and `SdlScreenHost` are tested but
unused. The save adapter has no list, no header-only read and no slot names. `options.cfg` has no `mods` list, the
installation's add-ons are scanned in `<root>/user/mods`, and nothing is logged to a file.

The reference's menu states do the work themselves: they read and write global options, scan folders, build and
replace the `SavedGame`, and restart by going back to `StartState`. The port cannot copy that: screens may not
reference `Oxce.Savegames`, mod discovery or the campaign session (ADR 0053), options are an immutable value (ADR
0046), and a saved game belongs to the host (ADR 0037).

## Decision

**One application, one stack.** The game runs on `ScreenApp` in `SdlScreenHost`. Started without a command it opens
`StartState`, then `MainMenuState`. The geoscape, with its own navigator and the logistics client on it (the
battle's screens left it in branch 3, [ADR 0055](0055-battle-map.md)), runs as one state on the application's stack until branches 7, 8 and 9 replace it: an active form of
`LegacyScreenState` that receives the frame's events, ticks on the fixed step while it is on top, and leaves the stack
when its client exits. A menu state above it covers it, and the cover is reported to the host clock as the geoscape's
own windows are, so time stands still behind the pause menu. The host session is pumped by the application's loop, not
by the geoscape. `--campaign-sdl` and its smoke run stay as developer commands on the same composition, and
`SdlIndexedWindowHost` goes when nothing uses it.

**The game on the application's stack** (settled by S3).

- *Events, not actions.* The legacy clients read the host's events, so the application hands them on as they came, with the
  pointer in the 640x400 frame. SDL3 sends a key and its text as two events where SDL 1.2 has one: the text of a key that
  changed the top state is dropped, so it is not typed into the state the key opened.
  When the geoscape is the top again it takes the Shift and Ctrl held then, whose events the other state had.
- *One fixed step.* The application runs the sixtieth-of-a-second step the old host ran, at most eight in a pass. Each step
  pumps the host session and then ticks the legacy client, so the client sees every step of the session before the next.
  `Timer::gameSlowSpeed` (Alt+F8 in debug mode) slows it, as it slows the reference's timers.
- *The palette.* The legacy client's palette is the screen's while its state is on top. The game's cursor takes the four
  shades of that palette nearest to the geoscape cursor's.
- *A late resize.* A resize event whose size is no longer the window's is dropped. SDL3 changes the window before its events are
  read, so the desktop's size would be saved as the window's after leaving fullscreen.
- *`Options::save` at the exit* follows a normal end only, not a crash. It writes the loaded options with the changes made in the
  game, the mods' recommended and fixed values among them, as in the reference.
- *The window.* The icon is the layered files' `openxcom.png` on every system, where the reference uses its executable's own icon
  on Windows; the port's executable has none. The game's own launch opens the window before the content is loaded, so it takes
  the data folder's `common/openxcom.png` and no mod's. Without the file the system's icon stays. The caption is the port's name and
  version.

**The start screen needs no content.** `StartState` draws with a font and a palette of its own, loads the content on a
worker thread and shows the loader's stages and, after a failure, its diagnostics; a key then quits, as in the
reference. Until the content is published the application has no rules, interface or language, so the context's
content is set once, by the start screen, on the loop's thread. A restart (the mod list or an option that needs one)
ends the session, drops the content and opens `StartState` again, in the same process. After a failure the reference's
lines follow (`StartState::think`): `ERROR:` with the message, the log's path and the advice to check the
installation. The reference's text (a DOS imitation) is ported with its terminal font (`Font::loadTerminal`,
`DosFont.h`): it is part of the reference's GPL source, not a game asset, so the port embeds it and names it in
`NOTICE.md`.

**The start screen and the main menu** (settled by S4).

- *As the reference.* The lines, their order and their times (a tick of 150 ms), `oxceStartUpTextMode`, the terminal at the
  window's size, the failure's text, the flash of the window (on Windows only), the main menu's check of the data folders with
  its hardcoded colour, `-load` and `-continue` once. A content that fails to load leaves the player with the message and a key
  that quits, with exit code 0. The resources the main menu draws with are read on the worker, as the reference loads all of
  them there, so a missing one is a failure of the load and not of the menu.
- *The loader's stage.* Below "Loading ..." one line names what the worker does and is replaced by the next. The reference
  shows nothing there. `oxceStartUpTextMode` 2 hides it with the rest.
- *The message of a rules error* is the first error's own with its file and line; the log has all of them.
- *The program's name* is the port's, on the terminal and in the title. "SoundBlaster" is not printed
  when no sound device opened (`Options::mute`, the audio branch's S2).
- *The data folders' check* covers a `dont-touch.me` that is no YAML too, with the message of a missing one; nothing in the
  reference's menu catches the parser's own exception.
- *A window closed during the load* ends the game at once: the worker is cancelled and waited for, where the reference kills
  its thread. The options are saved as at any other exit.
- *The intro* after a change of master is logged as not supported and not shown as a message, since the menu is what follows
  it.

**The new campaign** (settled by S5).

- *The seed.* The reference seeds its one random source at the start of the process from the clock and an address
  (`RandomState::RandomState`), and a new game goes on from there. The port's source belongs to the campaign, so each new
  campaign gets a seed of its own from the system's random generator. A test gives the seed; the developer commands keep their
  constants, so that their runs repeat.
- *The name* is empty until the first save gives it one, as `SavedGame::_name` is.
- *The first base's site.* `btnOkClick`'s cases follow from the rules' starting base. Without a `lon` and `lat` (both 0 is
  none, as in `Base::getMarker`) the player chooses the site, then the name. With them the base is on the globe at once,
  whatever is there, the globe is centred 35 degrees below it, and only a missing name is asked for.
- *Differences.* A starting base with a name and no site loses the name, since the player gives it one; the reference starts the
  world with it before the base has a site. A longitude is brought into one turn (a whole turn on the equator becomes the last
  value below it, since 0, 0 is no site), and a latitude beyond the poles or a value that is not finite starts no campaign. A
  starting base's `globalTemplates` (since branch 4 S5 only its craft loadouts), `ufopediaRuleStatus`, `transfers`, `research`, `productions`, `inBattlescape` and
  `retaliationTarget` are left out with a warning until the branches that own them. Since branch 6 S17 a new
  campaign takes `inBattlescape` and `retaliationTarget`. A
  campaign that cannot be opened shows its reason over the difficulties and is logged; the reference has no such
  case.
- *Leaving.* The geoscape's cancel key asks the application what to open (`PauseState`, with `AbandonGameState` behind it). Yes closes the
  session and keeps the content and the extensions. While the first base's site is chosen the key does nothing, as there.
- *Extensions* are loaded with the content from the data folder's `extensions`, once for the process.

**Menu screens ask services, not files.** The Engine defines the interfaces the menu screens use and the records they
show; the app implements them: the saves (list, load, save, rename, delete), the new campaign, the options, the mods,
and the application itself (quit, restart, open a folder, the language list). This amends ADR 0053's rule that
`ISessionPort` is a screen's only way to the host: what opens, saves, replaces or ends the session, or sets the host's
options, goes through these services; play (commands, queries, events, the clock) goes through the port only. The
records are the port's own view types, immutable, with no path the screen could use directly. A failure is a result
with a message for `ErrorMessageState`, not an exception.

**Saves are the host's.** Loading, saving and the choice of the file are the host's actions. `_quick_.asav`,
`_autogeo_.asav`, `_autobattle_.asav`, their numbered slots and the instant save's name are the reference's. A save is
written to a temporary file and replaces the old one in one step, where the reference writes a `.bak` and moves it:
the player sees the same, and a failed write leaves the old save. A save is taken between commands and ticks; the host
refuses one while a run is going, and an ironman campaign offers only its own save, whose name is asked when the new
campaign opens. Every save the rules ask for (`CampaignSaveRequested`, the debriefing report's) takes the same path as
the player's. The list reads each save's header document only, within a size bound; a file that cannot be read is
logged and left out, as in the reference. A save is deleted or overwritten only after the player confirms where the
reference asks.

**The save catalogue** (settled by S6).

- *As the reference.* A save without mods is the first game's. A file without a second document has an empty header, so it is
  listed under its file name with the first moment of a new game. The automatic saves come first in every order. A save under a new
  name renames the file it replaces, and a name that is taken gets an underscore, also for a change of case on Windows.
- *The header* is looked for in the first megabyte; a file without an end of the header there is left out and logged. The reference
  reads the whole file.
- *The `.bak`.* The finished temporary file takes the save's name in one move. When only that move fails (another program holds the
  old save, or it is read-only), the new save is kept as `<name>.bak` and the message names it, as in the reference; if that name is
  not free either, it stays under its temporary one. After a save that succeeds there is none from it, as in the reference; one that
  an earlier failure left stays, where the reference's next save takes it away. The earlier port kept the replaced save as `.bak`, in
  two steps that could leave only the `.bak`. At the exit, where nothing can be tried again, a failure is printed and logged.
- *The natural order of names* is that of Windows' `StrCmpLogicalW`, which the reference calls, written out so that it is the same on
  every system (the reference has the locale's order elsewhere): punctuation in Windows' order, the symbols of the game's font
  (`¡` to `¿`, the fractions aside) among it, then numbers by value, then letters;
  hyphens, apostrophes, accents and case decide only between names otherwise the same. Compared with the real function over random
  names it differs in about one pair in a thousand with hyphens, apostrophes or leading zeros, where several of them compete, and
  where fractions and digits of other scripts stand against numbers: Windows takes their value, the port sorts them as letters, and in about three pairs in a thousand of other letters of the font, which the invariant culture and Windows place
  differently (`þ` against `z`).
- *Saves equal in the order* follow by file name; the reference's sort leaves them in any order.
- *Differences.* A month outside 1 to 12, which the reference looks up past its table, leaves the save out with a line in the log. An
  `autosaveFrequency` of 0 with several slots, a division by zero there, gives the one-file name. On Linux and macOS a save whose name
  begins with a dot is listed, and a missing folder is an empty list. Only whole extensions count, where Windows' search also finds
  `.save` by its short name. A failed rename is logged; the reference says nothing.
- *A master whose ID names no folder* (a separator, a colon, only dots) has no saves, and writing one is refused with the reason.

**Loading** (settled by S7).

- *As the reference.* The list is read again whenever it is the top screen; a click on a header's arrow sorts it and keeps
  `saveOrder`. A save is asked about when one of its mods is not switched on in the whole mod list, also one that the active master
  does not allow. `-continue` loads the latest save with that question, `-load` its file without it; both hide the list, which shows
  itself after a failure or a No. A quick load without a quick save does nothing.
- *The file of `-load`* is joined to the master's folder as it is, so folders in it work as in the reference; a whole path works too,
  where the reference's does not. The file is only read. The screens know it as "the command line's file" and never get its path, every
  other service of the catalogue takes a file name alone, and the campaign opened from it has no file of its own, so nothing is
  written or deleted outside the saves' folder because of it.
- *A failure changes nothing.* The save is read and its session opened before the open campaign is closed. After any error the message
  is shown, the log has the details, and the campaign, the stack and the file are as they were. A load while the AI's turn runs is
  refused the same way (ADR 0043). A campaign that has ended is refused by name until branch 10 and replaces nothing.
- *Mods that are not active.* From the menus such a save is loaded with a warning in the log, and the campaign has the active mods from
  then on, as the reference writes them at the next save. The developer commands still refuse the save.
- *Rules that are gone.* What a save names and the active mods do not have is left out, and the rest is the campaign, as in the
  reference's load functions: countries, regions, facilities, crafts, vehicles, soldiers, items, transfers, projects (their staff
  returns), discovered research, missions, UFOs, events, sites, alien bases, a region's missions in the alien strategy, equipment layout entries
  and script tags. A craft weapon leaves its slot empty, and a soldier's armor becomes the first soldier type's. A mission whose region or
  race is gone stays, interrupted, with the first one. Each is a warning in the log (`OXCE-SAVE-RULE`), also when the save's mods are all
  active, and the next save no longer has it. An equipment layout entry that cannot be read (a value of the wrong type, no item or section)
  is left out with the same warning, as the reference catches the error of each entry alone. The links to what is left out are dropped in silence, as are commendations and research
  diary entries, which the reference does not log either.
- *Rules that changed.* What the rules still have but no longer allow follows the reference too: a craft has the weapon slots of its rule
  (more weapons are left out, missing ones are empty slots), items that a craft's inventory does not take are left out with a warning
  (a new campaign's starting crafts never have them, as `Mod::newSave` loads that base the same way, but without a line in the log),
  and a soldier without mana whose type has some gets it at random. Facilities that overlap stay, with a warning; staff assigned beyond
  the laboratories and workshops that are left stays assigned, and no more can be; a mission past its rule's last wave sends nothing more
  (its UFO without a saved wave number stops the time at its next waypoint, where the reference reads past the waves).
- *What is still refused.* What the reference does not survive stays an error that loads nothing: a UFO without its mission or trajectory
  or past its trajectory's last point, a mission without its alien base, a running battle whose soldier is gone, and a facility outside
  the base's grid, where the reference's base screen writes past its array. A craft whose rule has more than 4 weapon slots, or fewer
  than none, is refused too, as at a purchase and for a new campaign.
- *A crew in transit* keeps the craft that travels with it, where the reference forgets it at the load. A soldier whose craft is not in
  the base, or not in the same transport, has none, as in the reference.
- *The random source* takes the save's state, except with `newSeedOnLoad` outside ironman or when the save has none: then it has a new
  seed, where the reference's one source runs on.
- *Differences.* `-load` of another master's save is refused with a message; the reference loads it over the wrong rules. `-load` of a
  quick save that is not there is told. What the player pressed during the load is dropped, but releases, motions and the window's
  events are kept, where the reference empties the whole queue, a request to quit included.

**Saving** (settled by S8).

- *One path.* The pause menu's list, the quick and the instant key, the daily and the monthly save, the one after a mission, the
  battle's at its turns and an ironman campaign's all open `SaveGameState`, which asks the application to write. The campaign takes the
  name that kind of save gives it (a quick or automatic save the file's name), as in the reference; an ironman campaign keeps its own.
- *A save that is refused* (the AI's turn runs, or a window with effects is open) is told with its reason and changes nothing, the
  name included; the file of a save chosen in the list is renamed with the write, not at the click as in the reference, so it keeps its
  name too. After a failed write the campaign keeps the new name, as in the reference, and the old file stays.
- *A campaign that has ended* is saved only as an ironman campaign's own save, as in the reference, which leaves every other one for its
  statistics at once. Until branch 10 does that, the port stays on the geoscape, and a save there would replace a good one by a
  campaign that cannot be loaded: the named, the quick and the instant save are refused by name. An autosave that waited behind the
  window that ended the campaign is dropped, as in the reference, which goes on to the cutscene and never opens it. The quick load
  still works.
- *An ironman campaign's file* is settled by its first save, or by the file it was loaded from, and kept. The reference makes the name from
  the campaign's name at each save, so a renamed file gets a second one beside it. The name is asked for until there is one: an empty
  name is asked for again.
- *The campaign of `-load`* from outside the master's folder is saved in that folder; an ironman one gets a name there that no other
  save has.
- *The daily save* is the rules' event with the days passed, which pick its slot; `autosave` and the frequency are read there. The
  host that plays a campaign without user options gets none. On a month's first day the report's own save is made first and
  the daily one after it, as in the reference, where the daily save is a popup queued behind the report. Both wait until every window
  is answered; the reference opens the report's save at its OK, above the medals' and the psi training's windows.
- *Keys.* The quick save, the instant save, the quick load and the options key are the bound ones on the geoscape and the battlescape.
  The options key is a button's there (`InteractiveSurface::keyboardPress`), so it does nothing with Ctrl, Alt or Shift held; the save and
  load keys take any modifiers, as the states' `handle`. In a battle the options key opens the pause menu over an aim, which stays after
  the menu; only the right click cancels an aim, as `BattlescapeState::mapClick` (the port's earlier Esc cancel is gone). While the AI's
  turn runs the pause menu opens without its save and options, as in the reference; a quick save, an instant save or a quick load is
  refused with the reason (ADR 0043's guard), where the reference, whose cursor stays visible in the aliens' turn, opens them between the
  AI's steps and writes the save. In X-COM's own turn a save or a load that meets a step of the AI that plays X-COM's units
  (`autoCombat`, any player's) waits for its end instead (Phase 8 branch 4 S21); a battle that is over after the step is not
  saved, and that is told. A player's end of the turn is no such step: a save during it is refused as above.
- *Developer commands* have no menus: `--campaign-sdl` keeps its one file, its keys save to it and load from it at once, and the options key ends it.
- *Differences.* A right click in the list of saves ends the choice of a row; the reference keeps the row, and its Save then gives that
  save an empty name. Saving in the aliens' turn under the reference's debug mode waits for that mode. Closing the window saves nothing,
  as in the reference, where the ironman save at the exit is compiled out.

**Options are edited as a draft.** An options screen changes a draft `UserOptions` held by the app. OK asks the host
first, when a campaign is open: after its refusal nothing is stored or applied, and the screen stays with the reason.
After its yes the draft is applied, then stored, so the language's ID is written once it has loaded. The reference saves
first, but it has no refusal; a set stored before the host's answer would block the same battle at the next start when refused. Cancel drops the draft. Two kinds of option act before OK,
as in the reference: the mouse capture at the click and the volumes while a slider moves. The app previews them from
the draft, and Cancel puts the stored values back. The display options have their second set (the reference's `new*`
variables, `backupDisplay` and `switchDisplay`) in the draft, so the fifteen-second confirmation can restore the old
display. What an option changes is applied by its owner: the display, the mouse capture, the language and the keys by
`ScreenApp`; the campaign and the battle by the host. An option whose behaviour a later branch ports is shown and
stored, and has no effect until then. An option the active mods fix is shown and cannot be changed on the advanced
page, as in the reference. The other pages need no such rule: a mod fixes only options with a category
(`Mod::loadAll`), and theirs have none.

A value given on the command line (`-KEY VALUE`) replaces the option's loaded value, so the next save of the options
writes it to `options.cfg`, as in the reference, whose start saves them (`refreshMods`).

**The options' frame** (settled by S9).

- *The service.* The options screens ask `IGameApplication.Options`, one class of the Engine (`GameOptions`) and not a second interface:
  it needs only `ScreenApp` and two functions that read and save the options, so the pages' tests run the class the game runs. The app
  gives it the store. `IGameApplication` has what is the application's own: `Restart`, and `ShowCampaign`, which opens the geoscape
  (and its battle) again. The pages (S10 to S12) read `Draft` and write with `Set`; the menu that opens them calls `Begin`
  (`backupDisplay`). S13 asks the host in `Apply`, where S11 refuses a campaign's options, before anything is saved; the mod list
  (S14) sets `RestartNeeded` (`Options::reload`) as the pages do.
- *The draft has the reference's two sets.* A display option is set in the second one; OK swaps them, and the first is what No or fifteen
  seconds bring back. What a key or the window changes meanwhile (Ctrl+G, Ctrl+U, Alt+Enter, a resize) is in the draft too, since both are
  one variable there. So OK after Alt+Enter gives the window the mode the options show, as in the reference.
- *The question* comes after a change of the size, OpenGL, its shader, the scale filter or the HQX filter only. The size compared is the
  one chosen. Restoring the defaults sets both sets, so a changed size is not asked about. A window the player resizes while it is
  asked keeps that size also after No, which brings back the other display options only, as in the reference.
- *Restore defaults* also resets what the active mods recommend or fix, and drops the entries of another fork from `options.cfg`; the
  mods' values come back at the next load, as in the reference. With Ctrl held it sets the reference developer's own values.
- *`RestartNeeded`* acts at the OK in the main menu only. Set over a campaign it stays until then, or until a Cancel.
- *Cancel* takes the saved options, so a mouse capture, a list's order or a `debugUi` changed since the last save goes back too, as there
  (over a campaign too since S13b, see its *Cancel* bullet).
  The display options stay as the window has them, where the reference reads the saved ones and leaves the window.
- *A window closed while the options are open* drops the draft, except a mouse capture already in force; the reference saves what the
  pages changed so far. Closed on the display's question, it leaves the new display in `options.cfg`, as does a crash: OK saved it before
  the question, as in the reference, and only No or the fifteen seconds save the old one again.
- *The window* is given a new mode only when its mode changed; the reference sets the video mode at every OK. A window that stays
  fullscreen keeps the desktop's size (ADR 0051), and the size chosen is the one it has when it leaves fullscreen.

**The video page** (settled by S10).

- *The display modes* are a service of the application, `IGameApplication.GetDisplayModes`. `SdlScreenHost` gives `ScreenApp` the modes of
  the display the window is on, as it gives the window's size, so the Engine knows no SDL and the tests give their own. The page asks
  each time it opens. The list has each size once, the largest first, as `SDL_ListModes` has it. Without modes the arrows are hidden and
  the log says so, as in the reference; the two edits still work.
- *An OK that switches to fullscreen* takes the base resolution from the desktop's size at once. The reference's window has the size chosen,
  so there a scale that divides the screen divides the window's real size; here the window gets the desktop's (ADR 0051), and the next OK
  or start would divide that. With the size chosen, the same options would give two pictures. `ScreenApp.DesktopSize`, which the host
  sets, tells the size before the window changes, so the open screens are centred once. The size chosen stays the window's for later.
  Alt+Enter still leaves the base as it is, as in the reference.
- *A window that gets its size late.* Where the system changes windows in its own time, `SDL_SyncWindow` can give up first. The host tells
  the application so (`ScreenApp.WindowSized`). The options keep the size asked for, and the resize events until that size has come are
  the change's and not the player's. So No brings the old size back, the desktop's size is not saved after fullscreen, and a window that
  cannot be resized is drawn at its real size. The system may also refuse the size or give another one, and need not send an event, so the
  wait ends after two seconds: the window's real size is then written to the options, as `resetDisplay` does. A size that changed during the
  wait in a window the player can resize counts as a drag: the screens are resized then, and No keeps it. So does the size asked for when it
  comes after the wait, which cannot be told from a drag; a window the player cannot resize takes it as the change's.
- *The page shows the draft.* Opened again from another page, it shows what was chosen, where the reference shows the display in use while
  its OK applies the choice.
- *An empty or zero size* is the window's present one, as in SDL 1.2, and is saved as that.
- *The filters* are listed and stored only, with the shaders of every layer. The option's default shader matches no entry of the list, as in
  the reference, where the files' names are in lower case.
- *A campaign opened after the language changed* is in the new language on the 640x400 screens too. A running one follows since S13b.
- *The unattended runs* (`--sdl-menu-smoke`, `--campaign-sdl-smoke`) save options, so they refuse to start without a user folder of their
  own on the command line.

**The short pages** (settled by S11).

- *An OK over a campaign, until S13.* The host takes no options yet, so its answer to a change of an option the campaign, the battle or
  their clients play with is a refusal, `menu.campaign-options-unsupported`, which names the option. As above, nothing is then stored or
  applied, not even the display's part of the draft, and the page stays with the draft. Saving the change for the next load was the other
  choice: a loaded save keeps its recorded options (ADR 0046), and the menus would have the new language and keys over a game with the old.
- *What could change, until S13b* (which removed it; see *The options over a running campaign*), was a list (`ApplicationOptions`): the display, the window and the mouse capture, the audio, the saves' order,
  and those options of the geoscape's and the battlescape's pages that nothing in a campaign read. An option not in it
  was refused, so a new reader in a later branch takes its option out of the list, or applies it itself. `debugUi` was not in it: the
  battle's windows had a copy from when the campaign was opened. Of these pages only `battleNotifyDeath` was refused, as was the video
  page's language. S13b replaced the list with the host's answer, and keys, `debugUi` and the language are taken over a campaign.
- *Restore defaults* sets every option, the language included, so over a campaign it was refused in practice until S13b; now the host
  takes them when the battle can play them. The page under the message has
  not changed, so the draft from before the defaults comes back.
- *Cancel over a campaign* (replaced by S13b's *Cancel*: the host gets the saved options whole) took the saved options except those
  outside the list, which kept their values in force. They differ from the file when it could not be written, was edited outside the
  game, or Ctrl+U changed `debugUi`, and then the menus alone would follow it.
- *The volumes.* `ScreenApp.Volumes` has those in force and `VolumesChanged` tells them when it is set, then at each change: at a slider's
  step (from the draft), at OK and at Cancel. The audio branch's S2 set it, with the two sample sounds at a slider's release.
- *The formats in use* are what the reference shows before any music or sound set is loaded, `Adlib` and `?`; the sounds' is
  the loaded one since branch 5's S2, and the music's since its S6 (`AudioService.MusicFormat`). `IGameApplication.Mute` opens `OptionsNoAudioState`.
- *The folders* come from `IGameApplication.GetFolders`: text to show, which the page only gives back to `OpenFolder`. The game data's
  folder is the one that holds `GEODATA/BACKPALS.DAT`, the engine's the one that holds `openxcom.png`, as in the reference; where a file
  is missing, the line is empty in place of `<error1>` and `<error2>`. The config folder is the user folder (ADR 0046).
- *A folder is opened* by the system's shell, only when it exists as a folder, so that no file is run; a failure is logged. The
  unattended runs get no opener and log the folder.
- *The pause menu* opens the geoscape's or the battlescape's page by the section it was opened from.

**The lists** (settled by S12). The advanced options have a fourth list, for the port's own ([ADR 0046](0046-user-options.md), "The port's own list").

- *A key waited for is not taken from anyone*, as in the reference, where the application reacts to a key first, then the list, then the
  page's buttons. So Enter is bound and presses OK, which saves it; Escape is bound and presses Cancel, which drops it; Page Up and Page
  Down are bound and scroll the list. With Shift, Alt or Ctrl held the buttons do not react, so Alt+Enter is bound as Enter and changes
  the window's mode, and Ctrl+G is bound as G and changes the mouse capture. A modifier pressed after the click ends the choice unbound,
  so it has to be held before.
- *OK and Cancel keep the keys in force until an OK*, also in a page opened after they were changed. This differs: the reference writes
  a key to `Options` at once and each page reads it when it is made, so there the open page keeps the old key and the next one has the
  new one before any OK. The port's draft is not in force, and Cancel drops it.
- *A key SDL 1.2 has no code for* ends the choice unbound, as its `SDLK_UNKNOWN` does there. The list shows SDL 1.2's English names
  (`LegacyKeyCodes.GetName`), with each word's first letter raised.
- *Another list ends the choice*, and so does the page shown again after a question. The reference keeps the old row's number, and the next
  key then goes to the old option and is written into the new list's row, or past its end.
- *The fixed options* come from `IGameApplication.FixedOptions`, without the six a mod cannot fix. They are greyed and a click does nothing.
- *Over a campaign, until S13b* (which removed the list), the advanced page changed `playIntro`, `FPS` and `FPSInactive`, which the application reads, and the options no code
  reads yet, also where the game plays one value (`customInitialBase`, `battleConfirmFireMode`). `ApplicationOptions` leaves out what the
  campaign, a battle or a load reads (`newSeedOnLoad`, the slots of the automatic saves), `oxceShowETAMode`, which the geoscape's
  client reads, and, though no code reads them either, `oxceSmartCtrlEquip`, `autoCombatEachCombat`, `autoCombatEachTurn`, `autoCombatControlPerUnit`,
  `autoCombatDefaultHWP`, `autoCombatDefaultMindControl` and `autoCombatDefaultRemain`, until S13 decided on them. Every key was refused,
  since the campaign's clients had a copy of them. Since S13b the host is asked with every option, keys included.

**One options factory and the set-options action.** `BattleOptions` is built in one place from the user options, the
mods' fixed options and the campaign's psi strength option (BA4). When the options change, the host gives the campaign
its new `UserOptions` and a running battle its new `BattleOptions`, between commands. While the session runs a command
it is refused at once, before any change (`session.command-running`, Phase 8 branch 4 S17): the campaign would make the
frame wait for the rest of the command. After a refused OK the page keeps its draft; a refused Cancel drops it and leaves
the options in force. A battle refuses no options: until branch 4 S18 it refused `autoCombat`, which its rules did not
play, and now the action leaves each player's `autoCombat` switch as it is ([ADR 0056](0056-battle-screens-and-inventory.md)).
It is an action of the host, not a command of a player: a remote client will not set the host's rules options. This replaces the set-options battle command that the
audit (BA4) and the phase plan named. The change is observable (ADR 0037, rule 3): the action moves the session's
revision once, and the battle's once when one is running, so every attached client refreshes from its queries.

**The legacy clients get the new options and language.** The geoscape's and the battle's clients hold their own
strings and a second `ScreenContext`. After the set-options action the app gives them new ones from the same
composition (`CampaignComposition`), where the reference loads the languages again and rebuilds `GeoscapeState` and
`BattlescapeState`.

**The options over a running campaign** (settled by S13b).

- *OK* asks the host with the draft and the mods' fixed options over it (the defaults may have taken them). A refusal is shown by its
  reason's code; the draft from before the defaults comes back, as for the short pages, since the page under the message has not changed.
  The list of S11 (`ApplicationOptions`) is gone, so the eight options the lists left out are stored as the others; `oxceShowETAMode`
  reaches the geoscape's client with the rest. The campaign's content (what its clients and the quick load read) has the same fixed
  options over the application's: the reference's globals lose them to the defaults until the next load of the mods.
- *Cancel* gives the campaign the saved options through the host when they differ from those in force, and its clients then take them
  as after an OK, without showing the campaign again (the pause menu stays). After a refusal every option stays in force, the mouse
  capture as clicked included (it is in force from the click), and the volumes a slider previewed give way to those in force. This
  differs: the reference's Cancel always takes the file's capture and volumes. Either way
  the menus and the campaign keep one language and one set of keys.
- *The clients* are given the options when the campaign is shown again (`OptionsBaseState::restart`): the geoscape's client and an open
  battle's context take the new strings and options in place, and the layer's `ScreenContext` its language, keys and interface options,
  so the windows already open read them. The reference makes its states anew; the port keeps its clients, whose screens hold the
  battle's view. The font is the content's. No base screen can be open under the options: they take the geoscape's input.

**Campaign options of a loaded save.** The reference plays every campaign with the user's current options. ADR 0046
keeps the options a save records, with the mods' fixed ones over them. The options screens change the running
campaign's options, as the reference does, because the player has just asked for it; loading alone still changes
nothing.

**The mod list is in `options.cfg`.** The file gains the reference's `mods` sequence (`active`, `id`), read and
written with the options, in the reference's order and with its repairs (`Options::refreshMods`). The game scans the
`mods` folder of the user folder, which it creates, and the data folder's `standard`. The developer commands keep
`<root>/user/mods`, the same folder for an installation whose user folder is its `user` subfolder. The reference's
refusal to start with an active add-on that needs another or a newer engine is kept; as there, a master is not checked
at the start (only when it is chosen in the mod list), and an add-on that needs a newer master is logged and loaded.
The game's own files (`UFO`, `TFTD`, as folders or ZIPs) are looked for in the user folder, then in the data folder, then
in the working directory, where the reference's searches end with the bare name. In the data folder a game counts with
nine entries; in the working directory any folder is mapped, and the first start's list asks for eight.

S1 settled the rest of it:

- *Two behaviours, by the input validation mode (ADR 0026).* The game starts in compatibility mode, with the
  reference's checks. Strict mode, the default of the developer commands and CI, keeps failing on any mod that is left
  out and on any engine or master version that does not fit.
- *A broken mod at the game's start.* A bad ZIP, a missing `metadata.yml` or one that is no mapping, a mod of one
  file, an ID already taken, a missing master or game folder, an unreadable folder: the mod is logged and left out. A
  `metadata.yml` that is not YAML, or has a value of the wrong type, stops the start and is named: the reference's
  `FileRecord::getYAML` and `ModInfo::load` throw there and nothing catches it before `StartState::load`.
- *Differences.* After a `metadata.yml` that is no mapping the reference leaves the rest of the folder unscanned (a
  `return` beside the message "skipping"); the port skips that mod only. An ID named twice in the saved list counts at
  its first place, where the reference keeps both entries. A mod whose `id` is empty or blank is left out and logged,
  where the reference loads it under that name: the list, the saves and the folders name a mod by its ID. Folders and
  files are scanned in ordinal order, so which of two mods with one ID is kept does not depend on the file system,
  whose order the reference takes. A link inside a mod to a folder above it is not followed, where the reference goes
  round until the path is too long. A master's ID that is no plain folder name gets no folder in the user folder,
  where the reference would create one outside it.
- *Kept as it is.* Linked folders are followed, and every file in `mods` is opened as a ZIP whatever its name; one
  that is no ZIP is logged. (Strict mode opens only files named `.zip`.) `-master` with a master that is not in the
  saved list yet does not choose it: the listed masters are switched off and the default is chosen, as in the
  reference.
- *Names with a leading dot.* Outside Windows the reference skips them in every folder it lists (`getFolderContents`); the port
  skips them only where it counts a game folder's entries, so on Linux and macOS a `.git` folder or a `.DS_Store` in `mods` is
  logged as a broken mod and a dot file counts towards a mod folder's two files. Windows, where the reference skips nothing,
  is the same.

**The log.** `openxcom.log` in the user folder is the reference's name and place, started anew at each launch, with
the levels of `verboseLogging`. It receives the structured diagnostics through ADR 0009's `LoggingDiagnosticSink`, a
provider of the app's own (no package), the language's missing keys once each, and the keys with no SDL3 equivalent.
The wording of a line is not a contract.

- *As the reference.* Lines before the file has its name wait (the last 1,025) and are then filtered by the level. A debug
  build also writes debug lines. Before the file is named, in a debug build and with `verboseLogging`, the lines go to the
  console's error stream too. A line that cannot be written waits for the next that can, and nothing stops. The level is read
  once, at the start.
- *Differences.* The failure to write is logged once for a run of failures, not at every try, so the waiting lines stay
  bounded. A diagnostic of a file names the file and the line. The config folder and the search list are not listed, as the
  port has neither. `FileMap`'s verbose lines (each folder and ZIP it looks at, each file it maps) are not written; a mod that
  is left out is. The keys of `PortStrings` are no missing strings. Three of the mod scan's errors that do not stop the
  reference's start are warnings, since an error stops the port's: an invalid standard mod, a second mod with an ID already
  mapped, and an add-on asking for another version of its master.

**The command line.** Options start with `-`, `--` or `/`, in any case, and take the next argument as their value, whatever it
looks like (`-continue`, `-help`, `-?` and `-version` take none); `--` ends them. An option without a value is logged and
ignored, an argument that belongs to no option ends the program with exit code 0, and a `-KEY` that is no option does nothing:
all as in the reference. The port's own commands are recognised first, and its prefixes `--user-folder=` and `--input-mode=` only
before every other argument; the game's start takes the first as `-user` and has no use for the second, as it always runs in
compatibility mode.

- *A value is read as the reference's stream reads it*, not as `options.cfg` is: only `true` is true (`1` and `True` are
  false), a number ends at the first other character, and an unreadable one is 0. An empty value, which leaves the reference's
  variable unset, is false or 0.
- *A first start saves the defaults* before the command line's values are applied; the refresh of the mod list saves them
  with the values. The running game keeps its options in memory, so a file that cannot be written changes nothing in the game.
- *Differences.* `-cfg` is refused, since ignoring it would write the options to a folder the player did not name.
  `-data` is the data folder as given, with no search of other folders behind it, and a relative or one-letter path works (the
  reference appends no separator to one character). An `options.cfg` that cannot be opened ends the start with a message,
  where the reference ends with an unhandled exception.

**The data folder.** Until branch 12 finds the data folder by itself, it is `-data <folder>`, else the application
folder when it holds `standard` and `common`. Without one the start screen fails with the reference's message for a
start without any master, `No X-COM installations found` (`Options::refreshMods`).

## Not ported, or left to another branch

- The reference's own updater (`MainMenuState::btnUpdateClick`, the update check and its downloads) is for its
  executable. The button stays hidden and nothing connects to a network; branch 12 decides the port's updater
  strategy. The local check beside it, that the `standard` and `common` folders are not too old, is ported.
- "New Battle" needs `NewBattleState` (branch 11); the original saves' button needs `ListLoadOriginalState` (branch
  13); a loaded campaign that has ended opens `StatisticsState` (branch 10); the intro after a change of master is
  branch 11's. Each has a named refusal until then.
- `customInitialBase`, a first base built from its lift on, is branch 8's, with `PlaceLiftState` (ADR 0032 records it
  as not supported); until then the option is stored and has no effect.
- `-cfg`, the separate configuration folder, stays unported (ADR 0046). The options for touch are shown only where the
  reference shows them on a desktop and stay unread (ADR 0051).
- The embedded archives of the reference's executable (`standard.zip`, `common.zip`, `oxceEmbeddedOnly`) have no
  counterpart: the option is stored and unread.

## Consequences

- The menu screens are tested with the screen harness and in-memory services; the files, folders and the session with
  the app's tests.
- A player's `options.cfg` from the reference can be copied over with its mod list.
- Branches 3, 4, 7 to 11 and 13 open their screens on the application's stack and reach the pause menu and the options
  from there.
- The content is reloaded in the same process, so a restart must release the old content; the branch's last part
  measured it (S15: the old content is released, no fix needed).
