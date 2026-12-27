# Menus, saves and options status

Phase 8 branch 2 (`claude/menus-saves-options`), from `main` after PR #87 (the presentation foundation, `2afe0bf2`).
Plan: [Phase 8 branch 2](phase-8-plan.md#branch-2--menus-saves-and-options). Decisions: [ADR
0054](decisions/0054-menus-saves-and-options.md) (this branch's own), [ADR 0046](decisions/0046-user-options.md), [ADR
0049](decisions/0049-presentation-layer.md), [ADR 0051](decisions/0051-input-actions-and-display.md), [ADR
0053](decisions/0053-client-session-port.md); [ADR 0037](decisions/0037-host-authoritative-session.md) for the session
rules.

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-19): the slices, ADR 0054, this record |
| S1 the mod list and the user folder's `mods` | Ported (2026-12-19) |
| S2 the log and the command line | Ported (2026-12-19) |
| S3 the game on `ScreenApp` | Ported (2026-12-19): `--campaign-sdl` and its smoke run are on it |
| S4 `StartState`, `MainMenuState`, `ErrorMessageState` | Ported (2026-12-19): the launch without a command reaches the main menu |
| S5 the new campaign (`NewGameState`, `AbandonGameState`) | Ported (2026-12-19): a campaign is opened from the main menu and left for it |
| S6 the save catalogue, headless | Ported (2026-12-19): the menus' list, the files' names, write, rename and delete |
| S7 loading (`ListGamesState`, `ListLoadState`, `ConfirmLoadState`, `DeleteGameState`, `LoadGameState`) | Ported (2026-12-19): a save is loaded from the main menu, by `-continue` and by `-load` |
| S8 saving (`ListSaveState`, `SaveGameState`, `PauseState`) and its callers | Ported (2026-12-19): a campaign from the menus is saved by the player, the keys and the rules |
| S9 the options' frame (`OptionsBaseState`, `OptionsDefaultsState`, `OptionsConfirmState`) | Ported (2026-12-20): the draft, its OK, Cancel and defaults |
| S10 `OptionsVideoState`, `SetWindowedRootState` | Ported (2026-12-20): the main menu opens the options |
| S11 the audio, geoscape, battlescape and folder pages | Ported (2026-12-20): the pause menu opens the options over a campaign |
| S12 `OptionsControlsState`, `OptionsAdvancedState` | Ported (2026-12-20): every button of the options' frame opens its page |
| S13 options in the running game (BA4, the set-options action) | Ported (2026-12-21): S13a the factory and the host's action, S13b the options screens through it and the clients following |
| S14 `ModListState`, `ModConfirmExtendedState` | Ported (2026-12-21): the main menu's Mods button opens the list, whose OK restarts after a change |
| S15 the full flow | Ported (2026-12-21): the flow runs on the application's composition and in `--sdl-menu-smoke`; the old content is released after a restart |
| S16 branch audit | Done (2026-12-21): the branch against the reference, the plan and ADR 0054, every High and Medium finding closed |

## S0 — Planning (2026-12-19)

The scope of each slice is in the [plan](phase-8-plan.md#branch-2--menus-saves-and-options), the decisions in [ADR
0054](decisions/0054-menus-saves-and-options.md).

**Sizes.** In changed lines of source and tests together, from the reference's line counts (the 27 states are 7,062
lines) and from the size of branch 1's slices (630 to 1,540 lines in `src` and `tests`):

| Slice | Estimate | Slice | Estimate |
|---|---|---|---|
| S1 | 1,200 | S9 | 1,250 |
| S2 | 1,200 | S10 | 1,200 |
| S3 | 1,300 | S11 | 1,250 |
| S4 | 1,300 | S12 | 1,300 |
| S5 | 1,150 | S13 | 1,250 |
| S6 | 1,150 | S14 | 1,150 |
| S7 | 1,300 | S15 | 700 |
| S8 | 1,400 | S16 | by its findings |

**Order.** S1 and S2 are headless and give S4 the mods and the log. S3 moves the existing game to the new host before
any menu exists, so the smoke run shows a fault of the move alone. S6 comes before its screens. S9 is needed by S10 to
S12; S13 needs S9's apply step, and until it the legacy clients keep their old options and language; S14 needs S1, S4's restart and S9's draft.

**Found in the code while planning**, for the slices named:

- `CampaignState.Options` is init-only and the setter of `BattleState.Options` marks nothing changed; the session's
  revision counts only the players' commands (S13).
- `CampaignUiAssets.Localize` and the layer's `ScreenContext` hold a language of their own, so neither follows
  `ScreenApp` (S13).
- The geoscape's and the battle's clients compare their own key codes until branches 3 and 7 rebuild them, so a
  rebound key works on the layer's screens and for the save, load and options keys, not for the rest.
- `CampaignBattles.SetBattle` overlays the campaign's `AllowPsiStrengthImprovement` on the battle's options and
  `BattleStatePersistence` does not (BA4, S13).
- The `screen-harness` fixture has the menus' `mainMenu`, `errorMessages`, `newGameMenu` and `geoscape` categories; each screen's
  slice adds its own from `interfaces.rul`'s names, with the port's own colours and images.

**Not settled here**, for the slice to decide from measurement: whether the old content is released after a restart in
the same process (S15 measures it; a leak is fixed there). Settled by S15: it is released, with no fix needed.

## S1 — The mod list and the user folder's `mods` (2026-12-19)

The game's start (S4) calls it. The decisions are in [ADR
0054](decisions/0054-menus-saves-and-options.md), "The mod list is in `options.cfg`".

| Reference | Port |
|---|---|
| `Options::load`, `save` (the `mods` sequence) | `UserOptionsFile.Read`, `Emit`; `IUserOptionsStore.LoadMods`, `Save(options, mods)`; `Save(options)` keeps the list |
| `_gameIsInstalled`, `_setDefaultMods`, `searchDataFolder`'s minimum sizes | `GameFolders` |
| `refreshMods`, `getActiveMods`, the `mods` folder of `setFolders` | `InstalledMods.Refresh`, `ActiveMods`, `CreateModsFolder` (called by `GameStart.Begin`); the list's repair in `ModActivationReconciler` |
| `scanModDir`, `checkModsDependencies`, `mapExtResources` | `ModDiscovery.Scan` over `ModScanLocation`s; `ModDiscoveryOptions.ExternalResourceRoots` and `DataFolder` |
| `updateMods`' checks, `isModNotValid`, `userSplitMasters` | `ModLoadPlanner` in compatibility mode; `InstallationPlanBuilder` creates the folders after the checks |

- The two behaviours are the two input validation modes (ADR 0026). The game's start always uses compatibility; a
  developer command uses the one it is given, strict by default, and so follows the reference's checks under
  `--input-mode=compatibility`.
- `standard` accepts only the reference's 49 mod names at the game's start. The developer commands take any name, as
  the public fixtures need.
- The game's files are looked for in the user folder, the data folder, then the working directory (`Refresh`'s
  `workingFolder`, for tests).
- `mods.zip` in the user folder and `standard.zip` in the data folder are scanned before the folders.
- The compiled content cache of the game's start is in the user folder (`cache/compiled-content`).

The audit's 13 findings are closed: ZIPs of one mod, empty IDs, linked folders, ZIPs with another extension, an add-on below
a master, the working directory, a `metadata.yml` of several documents, the missing tests and the documents.
The branch audit (S16) added: a ZIP's entries that miniz cannot read (encrypted, or neither stored nor deflate) are left out of
the index (`ZipArchiveIndex.ReadCompressionMethods`), so such a `metadata.yml` leaves the mod out instead of stopping the start;
in compatibility mode a ZIP mod is counted only before names collide in case, as `mapZip` counts; tests of a `mods` map and of
dot names in a game folder; ADR 0054 records the dot names outside Windows and the three scan errors that are warnings.

Tests: `InstalledModsTests`, `ModActivationReconcilerTests`, the mod list's tests in `UserOptionsTests`.

## S2 — The log and the command line (2026-12-19)

`GameStart` does what `Options::init` does and S4 opens the first screen with it. The decisions are in [ADR
0054](decisions/0054-menus-saves-and-options.md), "The log" and "The command line".

| Reference | Port |
|---|---|
| `Logger.h`, `CrossPlatform::log`, `setLogFileName`, `logToFile` | `GameLog` (`Oxce.App`): `Write`, `Open`, `Diagnostics`, `MinimumLevel` |
| `Options::init` (the level, the start-up lines) | `GameStart.Begin`, `OpenLog` |
| `showHelp`, `loadArgs` | `GameCommandLine.ShowHelp`, `Parse` (`GameArguments`) |
| `updateOptions`, `OptionInfo::load` of a map | `GameStart.Begin`; `UserOptionArguments.Apply` |
| `Options`' values and `mods` in memory | `SessionUserOptionsStore` |
| `refreshMods`' `_masterMod` and `reload` | `GameStart.RefreshMods` |
| the end of `updateMods` ("Active mods:") | `InstalledMods.ReportActiveMods`, called by `InstallationPlanBuilder` after the checks |
| `Language::getString`'s warnings | `LanguageWarnings`, given to `RuntimeLanguage.Load` |
| `Options::load`'s warning | `UserOptionsFileContent.Problem` |

- A command line that does not begin with `--campaign-sdl` or `--sdl-` is the game's. A malformed one of those prints the
  usage.
- `--campaign-sdl` and its smoke run write the same log, with their warnings (an unreadable `options.cfg` too), a failed load
  and a crash; they still print them. `CampaignSdlCommand.LoadContent` is the load both share.
- `ModActivationReconciler` reports at the reference's levels: a missing mod only with `verboseLogging`, a misplaced master
  as an error, the master it switches on, no master at all as an error.

The audit's 12 findings are closed: the unreadable `options.cfg` of the developer commands, the `mods` folder without a data
folder, the missing tests, the level of "No X-COM installations found", the buffer's limit, the scan lines and the documents.
The branch audit (S16) added: the language's missing keys are one set for the process (`GameApplication` hands it to
`GameContent.Create`), so a restart does not log them again.

Tests: `GameLogTests`, `GameStartTests`, `CampaignSdlCommandTests`, `UserOptionArgumentsTests`, and tests in `RuntimeLanguageTests`, `ScreenInputTests`,
`CampaignCompositionTests`, `InstalledModsTests`, `ModActivationReconcilerTests` and `UserOptionsTests`.

## S3 — The game on `ScreenApp` (2026-12-19)

`--campaign-sdl` and its smoke run open the geoscape as one state of the application's stack in `SdlScreenHost`. The decisions
are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "The game on the application's stack".

| Reference | Port |
|---|---|
| `Game::run` (a fixed step for the 640x400 clients and the host session) | `ScreenApp.Think` (`HostStep`, `Steps`), called by `SdlScreenHost` |
| `GeoscapeState` on the game's stack (`init`, `handle`, `think`) | `LegacyLoopState`; `GeoscapeClient.Revealed` (`rotateStop`, the held Shift and Ctrl), `Cover` |
| `Game::_save`, `setSavedGame`; `setState(new GeoscapeState)` with the geoscape's base (`GoToMainMenuState::init`'s `updateScale`, `LoadGameState`'s `resetDisplay`) | `GameSession` (`Open`, `Load`, `Show`, `SaveAndClose`, `Dispose`) |
| `Game::_mod`, the language and the options beside it | `GameContent` (`CreateApp`) |
| `Game::Game`'s caption, `CrossPlatform::setWindowIcon` | `SdlWindowOptions.Title`, `Icon`; `GameVersion.Title`, `GameContent.ReadIcon` |
| the end of `Game::run` (`Options::save`) | `GameContent.SaveOptions`, called by `CampaignSdlCommand.Play` |
| `SDL_VIDEORESIZE` after fullscreen | `ScreenApp.WindowSize`, set by the host |

- While the legacy state is on top it gets the events as the host polled them (`InterfaceAction.Source`), the pointer in the
  640x400 frame. A key that opens another state does not type its character there.
- Under a state above, the client neither ticks nor gets input; the session is still pumped, with the cover reported first, so
  the clock stands. When it is back it is told which modifier keys are held (`IRevealedScreen.Revealed(held)`), as the state
  above took their events and the reference asks `SDL_GetModState`.
- The late resize was real: the event of the desktop's size, handled after leaving fullscreen, was saved as the window's
  size. An event whose size is not the window's is dropped.
- `SdlIndexedWindowHost`, `HostPumpedLoopClient` and `IMonotonicClock` are gone. `SdlIndexedFramePresenter` (`--sdl-smoke` and
  the resource browser) shows its frame on `SdlScreenHost` over `RuntimePresentationContent.Empty`.
- Seen by a player: the window opens at the options' size (640x400 at first, 1280x800 before), the game's cursor replaces the
  system's, and Alt+Enter and Ctrl+G work.

Tests: `LegacyLoopStateTests`, `GameSessionTests`, and tests in `CampaignSdlCommandTests`, `ScreenAppTests`,
`SdlScreenHostTests`, `GeoscapeClientTests` and `ScriptedLoopClientTests`. Only the smoke runs reach `SdlScreenHost.Run` and
`CampaignSdlCommand.Run` past the load; no test sees the icon on a real window.

## S4 — The start and the main menu (2026-12-19)

`Oxce.App` without a developer command opens the terminal, loads the content behind it and shows the main menu. The
decisions are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "The start screen and the main menu".

| Reference | Port |
|---|---|
| `StartState` (the constructor, `init`, `think`, `handle`, `animate`, `addLine`) | `StartState` over `IGameLoad` (`Oxce.Engine/Menus`) |
| `StartState::load` | `GameApplication.ContentLoad` (`Oxce.App`): `RefreshMods`, `InstallationContentLoader.Load`, `GameContent.Create` |
| `Font::loadTerminal`, `DosFont.h` | `RuntimeFont.Terminal`, the embedded `DosFont.bmp` |
| `GoToMainMenuState`, `MainMenuState` | the same names; the title and the data folders' check through `IGameApplication.OpenMainMenu` |
| `getXcomRulesetInfo`, `dont-touch.me`, `isLowerThanRequiredVersion` | `GameApplication.FindDataProblem`, `ModEngineIdentity.IsLower`, `GameVersion.RequiredData` |
| `ErrorMessageState` | the same name; `ForMenu` takes the `errorMessages` category's geoscape colours |
| `CrossPlatform::getDosPath`, `flashWindow` | `GameApplication.DosPath`; `ScreenContext.FlashWindow`, set by `SdlScreenHost` |
| `Options::getLoadLastSave`, `expendLoadLastSave` | `IGameApplication.TakeLoadRequest` |
| `Options::reload` with a new `StartState` | `GameApplication.Restart` |

- The application exists before its content: `ScreenApp(options, ticks)` has no rules and no language, `SetContent` gives
  it both on the loop's thread, `DropContent` takes them back for a restart.
- `SdlScreenHost.WindowOpened` runs once the window has its size and before the first cycle. The start screen and the
  geoscape of `--campaign-sdl` open there, so both take their base from the real size (audit S3 L3).
- What the player does to the window during the load (size, Alt+Enter, Ctrl+G) stays over what the load saved in the
  options.
- The loader's diagnostics go to `openxcom.log`, also after a failed load. On the terminal a rules error is named with its
  file and line.
- `--sdl-menu-smoke [game options]` runs the same launch unattended (S5 goes on into a new campaign): exit code 0, or 1 after a
  failed load or 150 seconds.
- Refusals: `menu.new-battle-unsupported` (branch 11), `menu.options-unsupported` (S10, retired),
  `menu.mods-unsupported` (S14, retired), each shown in `ErrorMessageState`; `menu.intro-unsupported` (branch 11) is only logged, as
  the menu behind the intro is there, and so is `menu.fps-counter-unsupported` (branch 11) when `fpsCounter` is on (S16).

Checked with the owned installation (`--sdl-menu-smoke`, the dummy video driver): xcom1, xcom2 and 40k with Rosigma reach the
main menu. No test sees the flash on a real window.

The branch audit (S16) added: `-continue` without a save stays armed until a save is there (only the list expends it, as
`ListLoadState::init`); the intro's old master is `-master`'s, as `StartState`'s `_oldMaster`; `GameCommand.Play` (the frame loop,
then `Close` or the crash report) and `GameCommand.ReadIcon` are tested.

Tests: `StartStateTests`, `MainMenuStateTests`, `ErrorMessageStateTests`, `GameApplicationTests`.

## S5 — The new campaign (2026-12-19)

The main menu's New Game opens the difficulties, OK the geoscape of a new campaign, and Esc there asks whether to leave it for
the main menu. The decisions are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "The new campaign".

| Reference | Port |
|---|---|
| `NewGameState` | the same name; `btnOkClick` through `IGameApplication.StartCampaign` (`GameApplication`) |
| `btnOkClick`'s first base, `BaseNameState` with a fixed location | `GameSession.StartView` (the globe), `GeoscapeClient.EnterWorld` (what is asked), `PlaceStartingBase` (a fixed site is kept) |
| `Target::load`, `Base::load` of the starting base (`lon`, `lat`, `name`, `fakeUnderwater`) | `RuntimeStartingBaseTemplate`, `CampaignFactory.StartingSite` |
| `Base::getMarker` | `IsLocated` (`CampaignBaseOverview`, the campaign's base); an unnamed base with a site is on the globe |
| `AbandonGameState` from both origins | the same name; `IGameApplication.CloseCampaign` |
| `RandomState::RandomState` | `GameApplication`'s seed |

- Not here: `resetTouchButtonFlags` (the touch buttons are unported, ADR 0051), the battle's ambient sound that Yes stops (branch
  5), `customInitialBase` with `PlaceLiftState` (branch 8), the offered names of `baseNamesFirst` in the name window (as before,
  with `BaseNameState`).
- The starting base's `globalTemplates` and `ufopediaRuleStatus`, which `Mod::newSave` gives to the new campaign, are named by a
  warning when the rules are linked (`OXCE-MOD-0022`) and left out until branches 4 and 8 (the templates) and 10 (the status); the
  phase plan's hand-off has their rows. So are, since the branch audit (S16), the keys `Base::load` reads of it beside them:
  `transfers`, `research` and `productions` (branch 9), `inBattlescape` and `retaliationTarget` (branch 6). The audit also tested
  the globe's centre for a starting base with a site and a name, and with a name only.
- No mod of the private corpus gives its starting base a site; the public tests build one from the logistics fixture.
- `--sdl-menu-smoke` goes on from the main menu: it clicks New Game and OK and ends a second after the geoscape opened. Checked
  with the owned installation for xcom1, xcom2 and 40k with Rosigma. It places no base and does not leave the campaign;
  `GameApplicationTests` does.

Tests: `NewGameStateTests`, `AbandonGameStateTests`, and tests in `GameApplicationTests`, `GameSessionTests`, `GeoscapeClientTests`,
`MainMenuStateTests`, `RuntimeRuleLinkerTests` and `OxceSaveAdapterTests`.

## S6 — The save catalogue (2026-12-19)

Headless: no screen shows it yet. The decisions are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "The save catalogue".

| Reference | Port |
|---|---|
| `SavedGame::getList`, `getSaveInfo`, `timeToString` | `SaveCatalogue.List` (`Oxce.App`), `SaveEntry` (`Oxce.Engine/Menus`) |
| `getYamlSaveHeader`, the header's reads, `sanitizeModName`, `_isCurrentGameType` | `OxceSaveHeader` (`Read`, `ModId`, `IsOf`) |
| `SaveGameState`'s constructors, `sanitizeFilename` | `OxceSaveFiles`; `ForRequest` is the former `BattleSavePolicy` |
| `SaveGameState::think`'s write and move | `SaveCatalogue.Write` over `OxceSaveAdapter` |
| `ListSaveState::saveGame`'s file name and rename | `SaveCatalogue.TakeFile` |
| `DeleteGameState::btnYesClick`'s `deleteFile` | `SaveCatalogue.Delete` |
| `compareSaveName`, `compareSaveTimestamp`, `ListLoadState::init`'s search | `SaveList.Sort`, `Newest` |
| `Unicode::naturalCompare` | `NaturalOrder` (`Oxce.Core/Text`) |
| `Options::getMasterUserFolder` | `UserFolderChoice.MasterFolder`, which refuses an ID that is no folder name (`IsFolderName`) |

- `GameSession` has a `SaveSlot` (the catalogue and the campaign's file) where it had a path. The developer commands make one of the
  path they are given; a campaign from the menus still has none until S8.
- The battle's autosave now takes the slot of its turn (`autosaveSlots`), also under `--campaign-sdl`.
- A save no longer leaves the old one beside it as `.bak`. A finished save that cannot take its name is kept as `<name>.bak`, and the
  message says so (`OxceSaveAdapter.TakeName`); at the exit it is printed and logged, where an `IOException` ended the program before.
- `YamlCompatibilityReader` turns the YAML library's own exceptions on damaged text into `YamlFormatException`, for every file it reads.
- `--campaign-sdl` refuses a save path that names a folder before the window opens.
- `-continue` counts the saves of the list, so an unreadable file or another master's is none.
- The branch audit (S16): the symbols of the game's font (`¡` to `¿`) are punctuation in Windows' order in `NaturalOrder`, and
  another master's save is skipped before it is described, so its month is not logged as an error.

Tests: `SaveCatalogueTests`, `OxceSaveHeaderTests`, `OxceSaveFilesTests`, `SaveListTests`, and tests in `GameApplicationTests`,
`GameSessionTests`, `UserFolderResolverTests`, `OxceSaveAdapterTests`, `YamlCompatibilityReaderTests`, `HostSaveGuardTests` and `PrivateCampaignSaveTests` (the headers of the corpus). All
of them write to temporary folders. A save whose name is taken by a folder tests the kept `.bak` on every system; that a file another
program holds survives is tested on Windows only.

## S7 — Loading (2026-12-19)

The main menu's Load opens the list of saves; a left click loads one, a right click asks whether to delete it. The decisions are in
[ADR 0054](decisions/0054-menus-saves-and-options.md), "Loading".

| Reference | Port |
|---|---|
| `ListGamesState`, `ListLoadState`, `ConfirmLoadState`, `DeleteGameState`, `LoadGameState` | the same names (`Oxce.Engine/Menus`) |
| `Options::saveOrder` | `UiOptions.SaveOrder`, `SetSaveOrder`, written back to the application's options |
| `Options::mods` in `ListLoadState::loadSave` | `IGameApplication.IsModActive` |
| `LoadGameState::think`, `error` | `IGameApplication.LoadCampaign` (`GameApplication`) over `GameSession.Read` and `Open`; `LoadFailure` |
| `ListLoadState::init`'s `getLoadLastSave`, `getLoadThisSave` | `LoadRequest`, taken by the main menu and given to the list; the path stays in `GameApplication` |
| `SavedGame::load`'s `rng` with `newSeedOnLoad` | `OxceSaveAdapter`, from `OxceSaveLoadOptions.UserOptions` |
| the load functions' "Failed to load ..." and what they make fit a changed rule (`Craft::load`, `Soldier::load`, `isOverlappingOrOverflowing`) | `OxceSaveMissingRules.cs`, warnings `OXCE-SAVE-RULE`; `CampaignState` accepts staff beyond the capacity, overlapping facilities and a mission past its last wave |
| the emptied event queue | `ScreenContext.DiscardInput` (`ScreenApp`) |

- Refusals: `menu.original-saves-unsupported` (branch 13), `campaign.load-ended-unsupported` (branch 10).
- Not here: the touch layout (ADR 0051), the battle's ambient sound that stops with the load (branch 5), `resetTouchButtonFlags`.
- A loaded campaign has no `SaveSlot`, like a new one, so F5, F9 and the autosaves wait for S8 and nothing writes to a save yet.
- `--sdl-menu-smoke` goes on after the new campaign: when the master has a save it loads the first one of the list. With `-load` or
  `-continue` it checks that save alone. Checked with the owned installation for xcom1: a geoscape save from the list, and a battle's
  save by `-load` from outside the folder. It exits with 1 when a save it was to load was not loaded in time. It does not reach the deletion, the sorting or a failure; the unit tests do.
  A UFO save with an inactive mod and a country, facility, craft weapon, soldier, armor and item that the rules do not have loads through
  the question with a warning for each.

The branch audit (S16) added: a soldier saved without an armor takes the first soldier type's default silently, as `Soldier::load`;
tests that the tags of a gone country and UFO are not read, and that a crew travelling an hour after its craft loses it.

Tests: `ListLoadStateTests`, `ConfirmLoadStateTests`, `DeleteGameStateTests`, `LoadGameStateTests`, `SaveMissingRulesTests`
and `BattleCampaignSaveTests` (compatibility), and tests in `MainMenuStateTests`, `GameApplicationTests`, `GameSessionTests`, `SaveCatalogueTests` and
`OxceSaveAdapterTests`.

## S8 — Saving (2026-12-19)

The decisions and differences are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "Saving".

| Reference | Port |
|---|---|
| `ListSaveState`, `SaveGameState`, `PauseState` | the same names (`Oxce.Engine/Menus`) |
| `SaveType` | `SaveKind` in a `SaveRequest`; `IGameApplication.SaveCampaign` over `GameSession.Save` and `SaveCatalogue.Write` |
| `SavedGame::setName` | `CampaignState.Rename`, by the host with each save, which moves the session's revision (`CampaignSession.NoteHostChange`) |
| `GeoscapeState::handle`, `BattlescapeState::handle`, `btnOptionsClick` (`keyQuickSave`, `keyInstaSave`, `keyQuickLoad`, `keyGeoOptions`, `keyBattleOptions`) | `GeoscapeClient.MenuFor`, then `GeoscapeClientSetup.Menu` with a `CampaignMenu` and, over a battle, a `BattleMenuState` |
| `GeoscapeState::time1Day`'s autosave | `CampaignState.RequestDailySave`, the capability "daily autosave" |
| `GeoscapeState::init`'s `ListSaveState` for a new ironman campaign | `GameSession.Step` through `SessionMenus.NameCampaign` |
| the saves the port's rules already asked for | `GeoscapeClientSetup.SaveRequested` (with whether it is over a battle) to `GameApplication.RequestSave` |

- Retired: the geoscape's own F9 question and Esc popup, `NewGameState.IronmanCode`, `AbandonGameState.IronmanCode`.
- Refusals: `menu.pause-options-unsupported` (S11); `campaign.save-ended-unsupported` (branch 10), a save of an ended campaign
  that is not ironman. `battle.options-unsupported` is now only a developer command's message.
- Not here: the touch buttons (ADR 0051), the base screens' quick save (the reference has none).
- The smoke runs open a campaign and write no save. `GameApplicationTests` runs each kind of save over the application's real
  composition. The saves a battle asks for are tested from its client (`BattleEndScreenTests`, then `BattleEndClientTests`, `BattleAfterScreenTests`,
  `GeoscapeBattleHostTests`) and from the request to the file (`GameApplicationTests`), not in one run; S15 plays the whole way.

The branch audit (S16) changed the keys: the options key does nothing with Ctrl, Alt or Shift held (a button's key,
`InteractiveSurface::keyboardPress`), and in a battle it opens the pause menu over an aim, which stays; only the right click cancels an
aim now, as in the reference (the Esc cancel from Phase 7 was the port's). ADR 0054's *Keys.* also says now that the reference writes a
quick save in the aliens' turn, which the port refuses.

Tests: `SaveGameStateTests`, `ListSaveStateTests`, `PauseStateTests`, and tests in `GameApplicationTests`, `GeoscapeClientTests`,
`CampaignFoundationTests`, `SaveCatalogueTests`, `OxceSaveFilesTests`, `GeoscapeBattleHostTests`, `StrategicPromotionTests` and `StrategicWorldGeoscapeScenarioTests`.

## S9 — The options' frame (2026-12-20)

The decisions and differences are in
[ADR 0054](decisions/0054-menus-saves-and-options.md), "The options' frame".

| Reference | Port |
|---|---|
| `OptionsBaseState`, `OptionsDefaultsState`, `OptionsConfirmState` | the same names (`Oxce.Engine/Menus`) |
| `Options::backupDisplay`, the `new*` variables, `switchDisplay` | `GameOptions.Begin`, `Set`, `Draft`, `Apply`, `RevertDisplay`; the fifteen names in `DisplayOptions` (`Oxce.Core/Options`) |
| `btnOkClick`'s and `btnNoClick`'s `updateScale`, `resetDisplay`, `loadLanguages`, `SDL_WM_GrabInput` | `ScreenApp.ChangeOptions` |
| `btnCancelClick`'s `Options::load` | `GameOptions.Cancel` |
| `Options::resetDefault(false)`, `save(true)`, the values with Ctrl | `GameOptions.RestoreDefaults` |
| `Options::reload` | `GameOptions.RestartNeeded` |
| `restart` by its origin | `OptionsBaseState.Reopen`: the main menu, or `IGameApplication.ShowCampaign` over `GameSession.Show` |

- A state can ask the host for a new window mode or the mouse capture from a click, a key or its `Think`: `ScreenApp.BeginCycle`,
  `HandleInput`, `FlushInput` and `Think` each return what their step asked for, and `SdlScreenHost` applies it at once. An input from outside the host's poll goes through `ScreenApp.SendInput`, whose request the
  next step returns; the smoke runs use it.
- Not here: `setVolume` (branch 5), `resetTouchButtonFlags` and `toggleTouchButtons` (ADR 0051). `ShowCampaign` keeps the geoscape's
  client, so it has its old options and language until S13.
- The branch audit (S16) corrected ADR 0054: the draft is applied, then stored; `Cancel` over a campaign takes `debugUi` back too
  since S13b; and `GameOptions`' summary names the volumes beside the mouse capture.

Tests: `OptionsStateTests`, and tests in `GameApplicationTests`.

## S10 — The video page (2026-12-20)

The main menu's Options button opens it. The decisions and differences are in
[ADR 0054](decisions/0054-menus-saves-and-options.md), "The video page".

| Reference | Port |
|---|---|
| `OptionsVideoState`, `SetWindowedRootState` | the same names (`Oxce.Engine/Menus`) |
| `SDL_ListModes` | `SdlScreenHost` through `ScreenApp.DisplayModes` and `IGameApplication.GetDisplayModes` |
| `Language::getList`, the list of `Shaders/` | `RuntimePresentationContent.ListLanguages`, `ListFiles` |
| `MainMenuState::btnOptionsClick` | `GameOptions.Begin`, then the page |
| `OptionsBaseState::btnGroupPress` | `OptionsBaseState.SetPage` with the page to open |

- Retired: `MainMenuState.OptionsCode`, `OptionsBaseState.VideoCode`.
- Fixed on the way: a late resize event after an OK passed for the player's, so No kept the new size (and after fullscreen the desktop's
  size could be saved); a campaign opened after a change of the language was in the old one.
- `--sdl-menu-smoke` opens the options first: it types another width, presses OK, checks the window and the options, answers No and checks
  them again. Both smoke runs need a user folder on the command line.
- Not seen by a run: the arrows over real modes, since the dummy driver has none (SDL's list was read once on Windows with the same structure:
  14 sizes, largest first), real fullscreen, and a window system that changes its windows late or not at all. The last two are tested without
  a window.

Tests: `OptionsVideoStateTests`, and tests in `OptionsStateTests`, `MainMenuStateTests`, `ScreenAppTests` and `GameApplicationTests`.

The branch audit (S16) fixed: a resize under the display's question after an OK (the player's, or a size the system altered late)
crashed in the page below, which read a draft no longer edited; the page now shows the window's size, as `Options::displayWidth`
(`OptionsVideoStateTests.AResizeUnderTheDisplaysQuestionShowsTheWindowsSizeOnThePageBelow`). `SdlScreenHost.SyncWindowSize`'s comment
describes the timeout as `ScreenApp.WindowSized` takes it.

## S11 — The short pages (2026-12-20)

The main menu and the pause menu reach them. The decisions, with what an OK over a campaign does before S13, are in
[ADR 0054](decisions/0054-menus-saves-and-options.md), "The short pages".

| Reference | Port |
|---|---|
| `OptionsAudioState`, `OptionsNoAudioState`, `OptionsGeoscapeState`, `OptionsBattlescapeState`, `OptionsFoldersState` | the same names (`Oxce.Engine/Menus`) |
| `Game::setVolume` | `ScreenApp.SetVolumes`, `Volumes`, `VolumesChanged` |
| `Options::mute` | `IGameApplication.Mute` |
| `CrossPlatform::openExplorer` | `IGameApplication.OpenFolder`, the shell's call in `GameCommand.ShowFolder` |
| `PauseState::btnOptionsClick` | `GameOptions.Begin`, then the section's page |

- Retired: `OptionsBaseState.AudioCode`, `GeoscapeCode`, `BattlescapeCode`, `FoldersCode` and `PauseState.OptionsCode`.
- New: `menu.campaign-options-unsupported`, an OK over a campaign with a change of an option outside `ApplicationOptions` (retired by S13b).
- Stored only: the geoscape's options (branch 7), the battlescape's but `battleNotifyDeath` (branch 3), the audio (branch 5).
- `--sdl-menu-smoke` opens the five pages before it changes the display.
- Not seen by a run: a real file manager, since the unattended runs and the tests open none.

Tests: `OptionsPageTests`, and tests in `OptionsStateTests`, `PauseStateTests` and `GameApplicationTests` (an OK, a refused OK, a Cancel
and a No over a running geoscape and a running battle).

The branch audit (S16) marked ADR 0054's S11 bullets on the list, the defaults and Cancel over a campaign as replaced by S13b.

## S12 — The lists (2026-12-20)

The decisions, with what a key waited for does besides, are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "The lists".

| Reference | Port |
|---|---|
| `OptionsControlsState`, `OptionsAdvancedState` | the same names (`Oxce.Engine/Menus`) over `OptionsListState`, the list and the owners' buttons |
| `lstOptionsClick`'s steps and ranges | `OptionsAdvancedState.Step` |
| `Mod::getFixedUserOptions` | `IGameApplication.FixedOptions` |
| `SDL_GetKeyName` | `LegacyKeyCodes.GetName` |

- Retired: `OptionsBaseState.ControlsCode` and `AdvancedCode`, the frame's last refusals.
- `ApplicationOptions` has the advanced options that nothing in a campaign reads.
- `--sdl-menu-smoke` opens both pages. It changes nothing in them.

Tests: `OptionsListStateTests`, and tests in `OptionsStateTests`, `ScreenInputTests` and `GameApplicationTests`.

## S13a — The options factory and the host's set-options action (2026-12-21)

The decisions are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "One options factory and the set-options action".

| Reference | Port |
|---|---|
| `Options::*` read by the battle | `BattleOptions.For(RuntimeRuleCatalog, UserOptions?, CampaignOptions?)`, the one factory of `CampaignBattles.SetBattle`, `BattleGenerator` and `BattleStatePersistence` (`BattleRestoreCampaign.Options`) |
| the options screens writing `Options` | `CampaignState.SetOptions` (the campaign's `UserOptions`, `Options` by `CampaignOptions.WithUserOptions`, a running battle's options through `ICampaignBattleOptions`), `GameSession.SetOptions` (and `CampaignSession.NoteHostChange`) |

- Refused before any change when a running battle cannot play the options (`BattleState.UnplayedOptionRefusal`: `autoCombat` on, a
  value the rules model at one setting only), with the reason of its start. Without a battle nothing is refused; the next start refuses.
- Under a mod that fixes such a value, its battle refuses every options change with that reason, as it refuses every command.
- A change moves the battle's revision once and the session's once. `CampaignState.Options` has an internal setter now.
- S13b calls `GameSession.SetOptions` from the options' OK and Cancel. While the session runs a command it is refused with `session.command-running` (Phase 8 branch 4 S17): the page keeps the draft and OK is pressed again.

Tests: `CampaignSetOptionsTests`, and a test in `GameSessionTests`.

## S13b — The options screens over a running campaign and its clients (2026-12-21)

The decisions are in [ADR 0054](decisions/0054-menus-saves-and-options.md), "The legacy clients get the new options and language".

| Reference | Port |
|---|---|
| `OptionsBaseState::btnOkClick` over a campaign | `GameOptions.Apply` asks the host (the constructor's `setCampaign`, `GameApplication.SetCampaignOptions` to `GameSession.SetOptions` with `ModUserOptions.WithFixed`) before anything is applied or saved; `Refusal` is the reason's code, shown by `PORT_CAMPAIGN_OPTIONS_REFUSED` |
| `OptionsBaseState::btnCancelClick` (`Options::load`) | `GameOptions.Cancel` gives the campaign the saved options through the host when they differ from those in force, and its clients then (the constructor's `campaignChanged`, `GameApplication.UseCampaignContent`); after a refusal every option stays in force |
| `OptionsBaseState::restart` (a new `GeoscapeState` and `BattlescapeState`) | `GameApplication.ShowCampaign`: the campaign's content anew from the options and language in force, `GameSession.UseContent`, `CampaignComposition.UseOptions` (`GeoscapeClient.UseOptions`, which gives an open battle's `BattleUiContext` its strings and options) |

- `ApplicationOptions` and `GameOptions.CampaignCode` are gone: the host's answer replaces the list, so the eight options ADR 0054 left
  out are stored as the others; `oxceShowETAMode` is the geoscape's `ShowEtaMode` (`CampaignComposition`).
- Retired: `menu.campaign-options-unsupported`.
- The campaign's content has the mods' fixed options over the application's (`ModUserOptions.WithFixed`, with `Apply`'s check of
  `oxceMaxEquipmentLayoutTemplates`), as the host has, so a quick load after the defaults keeps them.
- The draft from before the defaults still comes back after a refusal, as ADR 0054 says (the page under the message has not changed).
- The geoscape and the battle keep their client and screens: they take the new strings and options in place, where the reference makes
  its states anew. The font is the content's and does not change.
- The defaults leave `language` empty, which the host then gets; the application writes the loaded language's ID only after it.
- The quick load reads the session's content, so a campaign loaded after a change has the new options.

Tests: `OptionsStateTests`, `OptionsPageTests`, `OptionsListStateTests` (a fake host), `GameApplicationTests` (the language, a key,
the ETA mode and a battle's refusal from the pause menu, the geoscape's and an open battle's strings and the layer's context, after an
OK and after a Cancel the host took; the defaults under a mod's fixed options), `GeoscapeBattleHostTests` (an open
battle's strings, options and keys). The smoke run plays the geoscape on fixed input and opens no options over a campaign.

The branch audit (S16) fixed: a Cancel the host refuses put back the volumes in force over those a slider previewed (the capture as
clicked stays, being in force; ADR 0054 states the difference) (`OptionsStateTests.ARefusedCancelPutsBackTheVolumesInForceAndKeepsTheCaptureInForce`);
the composed test checks the layer's interface options (`mousewheelSpeed`) after an OK and a Cancel; ADR 0054's S9 and S12 bullets no
longer state S11's refusals of keys and `debugUi` as the rule.

## S14 — The mods (2026-12-21)

| Reference | Port |
|---|---|
| `ModListState`, `ModConfirmExtendedState` | the same names (`Oxce.Engine/Menus`), opened by the main menu's Mods button |
| `Options::getModInfos`, `Options::mods` | `IGameApplication.GetMods` (`ModList`, `ModEntry`): the catalogue of the last refresh (`InstalledMods`) and the list as last stored (`SessionUserOptionsStore.LoadMods`) |
| `ModInfo::isEngineOk`, `isParentMasterOk`, `canActivate` | `ModEntry.EngineOk` (`ModEngineIdentity.Supports`), `IsParentMasterOk` (`UnfitMasters`, from `ModVersion.Satisfies`), `CanActivate` |
| `btnOkClick`'s `Options::save` and `StartState` | `IGameApplication.SaveMods` (`IUserOptionsStore.Save(options, mods)` with the options in force), then `Restart` when `GameOptions.RestartNeeded` |
| `SDL_WarpMouse` | `ScreenContext.WarpMouse`, in the window's pixels; `SdlScreenHost` sets it to `SDL_WarpMouseInWindow` |

- The screen edits a copy of the list; Cancel drops it and forgets `RestartNeeded`, and takes the saved options again as the reference's
  `Options::load` does (`GameOptions.Reload`), with the display options as the window has them, as the options' Cancel (ADR 0054). A change of the master, a switch or a move sets it, as
  `Options::reload`. The list is not scanned again when the screen opens, as in the reference (its `refreshMods` there is commented out).
- The restart repairs the list as the start does (`ModActivationReconciler`): the masters first again.
- The tooltip of the box and the list: neither has one of its own, so entering and leaving clears it; hovering a mod shows `STR_MODS_TOOLTIP`.
- The pointer follows a moved row as in the reference (the band, the scale and the cut to whole pixels).
- Retired: `menu.mods-unsupported`.
- `--sdl-menu-smoke` opens the mod list after the options: it switches the first add-on on and off and presses OK, so the game restarts
  with the list as it was (a list without add-ons is cancelled). The run fails when no restarting start screen came before the main
  menu again. Checked with xcom1: the second load, then the new campaign.

Tests: `ModListStateTests`, and tests in `MainMenuStateTests` and `GameApplicationTests` (the catalogue's checks, the stored list
loaded by the restart). The wheel, the scroll and the pointer's warp are tested on the harness only.

## S15 — The full flow (2026-12-21)

- `GameApplicationTests.TheFullFlowRunsFromTheMenuThroughTheRestartTheCampaignItsSaveAndItsLoads`, on `GameApplication`'s own
  composition over the screen-harness fixture with the logistics world: an add-on switched on in the mod list and the restart (the
  content from before it is collected), a new campaign and its base, its save from the pause menu (`flow.sav`), a geoscape option
  changed over it through the pause menu's options (the campaign takes it), the abandon, the save loaded from the main menu's list (its
  name, base, header and the option as it is now), then a battle save written from the loaded campaign with a battle, the abandon again
  and that save loaded from the list (the campaign holds the battle at its turn). The battle save needs a `GEODATA/LOFTEMPS.DAT`; the
  test writes an empty template.
- `--sdl-menu-smoke` runs the same flow over the private installation after the options' pages: the restart from the mod list, then the
  new campaign, its base placed (`BuildNewBaseState` by the globe's middle and the name), the save named `smoke` from the pause menu,
  `showFundsOnGeoscape` switched over the campaign, the abandon (which checks the campaign took the option), the save loaded from the
  main menu's list by its row, then, when the list has a battle save (its details begin with `STR_BATTLESCAPE`), the abandon again and
  that save, whose campaign must hold a battle. It fails when the old content is still held at the first main menu after the restart,
  and prints the managed memory before and after it.
- Measured (2026-12-21, xcom1 of the private installation with `battlescape.sav` of the vanilla UFO corpus in the user folder's
  `xcom1`): 27.6 MB before the restart, 28.4 MB after it, the old content released; the run took 45 s and exited 0.
  `--campaign-sdl-smoke` exits 0 as before. Since the branch audit (S16) the test and the smoke watch the content's `RuntimeContent`,
  which every copy of `GameContent` shares, not one copy of the record, so a held loader or campaign copy fails them. The audit
  measured 40k with Rosigma too: flat when both loads read the compiled cache (209.6 to 209.4 MB), but 95 MB higher after the
  restart when the first load compiled the rules and the second read the cache (119.9 to 215.2 MB), so the cache's content is larger
  in memory than the compiled one.
- The smoke does not open the battle's screens of a loaded battle save beyond what the session shows, nor change an option a battle
  plays with; `GameApplicationTests.TheOptionsOverARunningCampaignReachItWholeOrNotAtAll` covers that.
- Matrices: the saves matrix's "List of saves and file names" names the flow's evidence. No row of the matrices was left to this
  slice otherwise.

## Left to build on

From branch 1 (its [status record](presentation-foundation-status.md#next) has the details):

- **Host and stack (S15):** `ScreenApp` (`Options`, `ChangeOptions`, `WindowMode`, `WindowSized`, `DesktopSize`, `DisplayModes`,
  `KeyWarnings`, `HostStep`), `SdlScreenHost` (`ExitRequested`, `WindowOpened`), `ScreenHostRequest`, `ScreenCompositor` (`SetState`,
  `Push`, `Pop`), `Display` (`UpdateScale`, `ResetDisplay`, `Resize`), `CampaignComposition` (`AttachLocal`, `LoadAssets`,
  `CreateSetup`).
- **The application, from S4 (S5 to S14):** `GameApplication` (`App`, `Content`, `QuitRequested`, `Close`) implements
  `IGameApplication`, which the menus ask; the other services of ADR 0054 go beside it. `Restart` saves the application's
  options (the mod list stores its list first); its callers are the options' OK and the mod list's, with `GameOptions.RestartNeeded`. `ErrorMessageState.ForMenu` is the message of every menu outside a battle; `ForMenu` and
  `ForUnsupported` take the origin.
- **The game, from S3:** `GameContent`, what a restart drops; `GameContent.Create` builds it.
  `GameSession.Open`, `Load` and `Show` for the menus, `Dispose` to leave without a save; a `SaveSlot` is a
  developer command's only. Under `--campaign-sdl` the geoscape still ends its state at Esc, so the stack is empty and it quits.
  `GameContent.SaveOptions` runs at a normal exit only, not after a crash.
- **The campaign from the menus, from S5 and S8:** `GameApplication.StartCampaign`, `LoadCampaign`, `SaveCampaign`, `Session`,
  `CloseCampaign` (also by `Restart`, `Close`, `Dispose`); `SessionMenus` is what it gives `GameSession`. `GameApplication.OpenMenu`
  opens `PauseState` over the geoscape or a battle, whose options button opens the options in that section.
  `ErrorMessageState.ForUnsupported` shows a refusal.
- **The geoscape under a menu, from S3:** `LegacyLoopState` (`Covered`, `Client`), one state of the stack.
  `GameSession` reports its cover (`GeoscapeClient.Cover`) before each pump; `Revealed` runs when the menu is gone.
- **Screens (S5 on):** `ScreenState`, the widgets, `ScreenState.SetWindowBackground`, `PortStrings`, `ScreenContext.KeyRepeat`;
  `MainMenuState`'s buttons, each with its refusal until the screen's slice replaces it.
- **The options' frame, from S9 to S12 (S14):** a page derives from `OptionsBaseState`, calls `SetCategory` with its button, adds its
  surfaces, then `CenterAllSurfaces`, and `AddTooltip` for each; it reads `Application.Options.Draft` and writes with `Set`. `SetPage` puts a page in the open one's place. The frame has
  `SetToggle`, `SetList` and `SetSlider` for an option's control; `OptionsGeoscapeState` is the simplest model. The opener
  calls `GameOptions.Begin` first.
- **Options over a campaign, from S13b:** `GameOptions.Apply`/`Cancel` ask the host; `GameApplication.ShowCampaign` gives the
  clients the options and language in force (`CampaignComposition.UseOptions`). A new reader of an option reads the campaign's
  `UserOptions` or the client's setup, which follow.
- **Options:** `UserOptions`, `UserOptionCatalog`, `FileUserOptionsStore`, `ModUserOptions.Apply`, `KeyBindings`, `BattleOptions.For`
  (the one factory; `FromUserOptions` is only the first-load tests'), `BattleState.UnplayedOptionRefusal`.
- **Mods, from S1 and S14:** `IGameApplication.GetMods` and `SaveMods`, `ModListState.Mods` and `Shown`; the restart from the list
  goes through `GameApplication.Restart`. A master's ID comes from a mod's file: `UserFolderChoice.IsFolderName` says whether it can
  name a folder. `ScreenContext.WarpMouse` for a later screen that moves the pointer.
- **The host's set-options action, from S13a:** `BattleOptions.For(rules, user, campaign)` is the one factory.
- **Saves, from S6 to S8 (S15):** `SaveCatalogue`, `SaveRequest`, `LoadGameState` and `SaveGameState` (ten passes before they act),
  `HostSaveGuard`.
- **Full flow, from S15:** `GameApplicationTests.TheFullFlowRuns…` and `--sdl-menu-smoke` drive the whole branch; `GameCommand.Run`'s
  smoke states are where a later screen of the flow is added.
- **Tests:** `ScreenHarness`, the `screen-harness` fixture, the ported table of `tools/generate-screen-inventory.py`.

## Next

The branch is complete (S0 to S16). What the next branches take over from it:

- Refusals left in the menus: `menu.new-battle-unsupported` (branch 11), `menu.intro-unsupported` (branch 11),
  `menu.fps-counter-unsupported` (branch 11, logged when `fpsCounter` is on), `menu.original-saves-unsupported` (branch 13, the list's
  Original X-Com button), `campaign.load-ended-unsupported` and `campaign.save-ended-unsupported` (branch 10, `StatisticsState`).
- Stored only, for their branches: the geoscape's options (branch 7), the battlescape's but `battleNotifyDeath` (branch 3, done: its S23 names who has the rest), the audio
  and `ScreenApp.VolumesChanged` (branch 5).
- Low audit findings left open, cheap for whoever touches the code next:
  - S13b L1: after Restore defaults the host gets `language` empty, where the reference holds the loaded ID; nothing in the campaign
    reads it yet, so a first reader of the campaign's `language` must resolve it.
  - S14 L3: `GameApplication.GetMods`' fallback to the installation's activation is unreachable after a start, and `SaveMods`' I/O
    failure path (the log line) is untested.
  - S14 L4: no test opens `ModListState` over `GameApplication` with the public fixture; `ModListStateTests` use a fake application.
- `--sdl-menu-smoke` loads a battle save only when the user folder's master has one, aborts its battle and closes the windows after it (branch 3 S9): put one of the private corpus's (for example
  `fixtures/private/saves/vanilla-ufo/battlescape/battlescape.sav`) in `<user>/xcom1` to cover it.

Open: none known.

Uses from "Left to build on": every entry, for the branches that add screens to the flow ("Full flow").
