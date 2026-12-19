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
| S1 the mod list and the user folder's `mods` | Ported (2026-12-19), headless; S4 starts the game with it |
| S2 the log and the command line | Ported (2026-12-19), headless; S4 opens the game with it |
| S3 the game on `ScreenApp` | Ported (2026-12-19): `--campaign-sdl` and its smoke run are on it; S4 opens it without a command |
| S4 `StartState`, `MainMenuState`, `ErrorMessageState` | Not started |
| S5 the new campaign (`NewGameState`, `AbandonGameState`) | Not started |
| S6 the save catalogue, headless | Not started |
| S7 loading (`ListGamesState`, `ListLoadState`, `ConfirmLoadState`, `DeleteGameState`, `LoadGameState`) | Not started |
| S8 saving (`ListSaveState`, `SaveGameState`, `PauseState`) and its callers | Not started |
| S9 the options' frame (`OptionsBaseState`, `OptionsDefaultsState`, `OptionsConfirmState`) | Not started |
| S10 `OptionsVideoState`, `SetWindowedRootState` | Not started |
| S11 the audio, geoscape, battlescape and folder pages | Not started |
| S12 `OptionsControlsState`, `OptionsAdvancedState` | Not started |
| S13 options in the running game (BA4, the set-options action) | Not started |
| S14 `ModListState`, `ModConfirmExtendedState` | Not started |
| S15 the full flow | Not started |
| S16 branch audit | Not started |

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

- `CampaignFactory` gives the starting base no name and no location, and `RuntimeStartingBaseTemplate` does not read
  them; `IsPlaced` is "has a name", so a base with a location and no name would be placed on the globe again (S5).
- `CampaignState.Options` is init-only and the setter of `BattleState.Options` marks nothing changed; the session's
  revision counts only the players' commands (S13).
- `CampaignUiAssets.Localize` and the layer's `ScreenContext` hold a language of their own, so neither follows
  `ScreenApp` (S13).
- `ScreenApp` takes its `RuntimePresentationContent` in the constructor and `ScreenContext.Content` cannot be set
  (S4).
- The geoscape's and the battle's clients compare their own key codes until branches 3 and 7 rebuild them, so a
  rebound key works on the layer's screens and for the save, load and options keys (S8), not for the rest.
- The daily autosave of `GeoscapeState::time1Day` is not in the port; the one after the monthly report
  (`CampaignMonthly`) and the one after a mission (`BattleFinish`, asked by `BattleAfterScreen`) are. S8 adds the daily
  one, with its event from the rules. The ironman saves at a campaign's end are in the port too (`CampaignEndings`,
  `CampaignMonthly`, `BattleFinish`); S8 moves all of them to its path without losing one.
- `CampaignBattles.SetBattle` overlays the campaign's `AllowPsiStrengthImprovement` on the battle's options and
  `BattleStatePersistence` does not (BA4, S13).
- The `screen-harness` fixture has none of the menus' interface categories (S4 adds them from `interfaces.rul`'s
  names, with the port's own colours and images).

**Not settled here**, for the slice to decide from measurement: whether the old content is released after a restart in
the same process (S15 measures it; a leak is fixed there).

## S1 — The mod list and the user folder's `mods` (2026-12-19)

Headless: the game's start (S4) calls it, nothing in the app does yet. The decisions are in [ADR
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

Tests: `InstalledModsTests`, `ModActivationReconcilerTests`, the mod list's tests in `UserOptionsTests`.

## S2 — The log and the command line (2026-12-19)

Headless: `GameStart` does what `Options::init` does and S4 opens the first screen with it. The decisions are in [ADR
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
  usage, and so does an empty command line until S4 opens the game with it. Until S4, `Oxce.App` runs the start up to the
  mod list and then says that the start screen is missing (exit code 1).
- `--campaign-sdl` and its smoke run write the same log, with their warnings (an unreadable `options.cfg` too), a failed load
  and a crash; they still print them. `CampaignSdlCommand.LoadContent` is the load both share.
- `ModActivationReconciler` reports at the reference's levels: a missing mod only with `verboseLogging`, a misplaced master
  as an error, the master it switches on, no master at all as an error.

The audit's 12 findings are closed: the unreadable `options.cfg` of the developer commands, the `mods` folder without a data
folder, the missing tests, the level of "No X-COM installations found", the buffer's limit, the scan lines and the documents.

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

## Left to build on

From branch 1 (its [status record](presentation-foundation-status.md#next) has the details):

- **Host and stack (S4, S9, S10):** `ScreenApp` (`Options`, `ApplyOptions`, `WindowMode`, `WindowSized`, `KeyWarnings`,
  `HostStep`), `SdlScreenHost` (`ExitRequested`: the stack is empty), `ScreenHostRequest`, `ScreenCompositor` (`SetState`,
  `Push`, `Pop`), `Display` (`UpdateScale`, `ResetDisplay`, `Resize`), `CampaignComposition` (`AttachLocal`, `LoadAssets`,
  `CreateSetup`).
- **The game, from S3 (S4 to S8, S13):** `GameContent`, what a restart drops; `CampaignSdlCommand.LoadContent` builds it.
  `GameSession.Open`, `Load` and `Show` for the menus, `Dispose` to leave without a save; it has one save path, which S6 to S8
  replace. The geoscape still ends its state at Esc, so the app quits: S8 opens `PauseState` there.
  `GameContent.SaveOptions` runs at a normal exit only, not after a crash. `RuntimePresentationContent.Empty` is a content for
  the time before the load (S4).
- **The geoscape under a menu, from S3 (S8, S13):** `LegacyLoopState` (`Covered`, `Client`), one state of the stack.
  `GameSession` reports its cover (`GeoscapeClient.Cover`) before each pump; `Revealed` runs when the menu is gone.
- **Screens (S4 on):** `ScreenState`, the widgets, `ScreenState.SetWindowBackground`, `PortStrings`,
  `InstallationContentLoadResult.MasterVersionDisplay` (the main menu's title), `ScreenContext.KeyRepeat`.
- **Options (S9 to S13):** `UserOptions`, `UserOptionCatalog`, `FileUserOptionsStore`, `ModUserOptions.Apply`,
  `LegacyKeyCodes.ToLegacy`, `KeyBindings`, `RuntimeLanguage.GetList`, `BattleOptions.FromUserOptions` and
  `WithFixedUserOptions`, `BattleState.UnplayedOptionRefusal`.
- **Mods (S4, S14), from S1:** `InstalledMods.Refresh` (throws `InvalidDataException` with the text the start screen shows;
  `-master` only at the first start, null after a restart), `CreateLoadRequest` for `InstallationContentLoader.Load`,
  `Catalog` and `Activation` for the mod list screen, `IUserOptionsStore.Save(options, mods)` for its OK. A master's ID
  comes from a mod's file: `InstalledMods` refuses one that is no plain folder name, and `UserFolderChoice.MasterFolder`
  does not (S6).
- **The start, from S2 (S4, S7):** `GameStart.Begin` (null with an exit code after the help or a refusal), `RefreshMods`
  for the start and each restart, `GameStart.Options` as the store of every later save of the options, `GameLog.Path` for the
  failure's text. `RefreshMods` has logged what it throws; S4 does not log it again. The loader's diagnostics are not written
  to the log by themselves: S4 reports `InstallationContentLoadResult.Diagnostics` and the loader's failure to
  `GameLog.Diagnostics`, also after a failed load, or the active mods are missing there. `GameArguments.LoadLastSave` and `LoadThisSave` are for the main menu (S7), once
  (`expendLoadLastSave`).
- **Saves (S6 to S8):** `OxceSaveAdapter`, `BattleSavePolicy`, `CampaignSaveRequested`, `HostSaveGuard`.
- **Tests:** `ScreenHarness`, the `screen-harness` fixture, the ported table of `tools/generate-screen-inventory.py`.

## Next

**S4, the start and the main menu** (the plan's S4 row has the scope and the reference functions).

- `StartState`: the content loaded on a worker thread with its stages shown, a failure's text (`ERROR:`, the message, the log's
  path, the advice) and a key that quits; its terminal font embedded (`Font::loadTerminal`, `DosFont.h`) and named in
  `NOTICE.md`. The launch without a command opens it through `GameStart.Begin`.
- The context's content, rules and language set once on the loop's thread after the load: `ScreenApp` takes its
  `RuntimePresentationContent` in the constructor today and `ScreenContext.Content` cannot be set. Start with
  `RuntimePresentationContent.Empty`, or make the content settable; the slice decides.
- The window is open before any state takes a base resolution. `GameSession.Show` computes the geoscape's base from the display's
  size, and `--campaign-sdl` calls it before the window exists, so with `fullscreen` and a `geoscapeScale` that divides the
  screen the base comes from `displayWidth`, not the desktop (audit S3 L3; not visible while the frame is 640x400).
  `GoToMainMenuState::init` and `Show` run after `ScreenApp.WindowSized`.
- A restart drops the session and the `GameContent` and opens `StartState` again, in the same process.
- `GoToMainMenuState`, `MainMenuState` (title, `resize`, the age check of `standard` and `common`, Quit, a named refusal for
  each button whose screen comes later) and `ErrorMessageState`.
- The menus' interface categories and images in the `screen-harness` fixture, which has none of them.

Open decisions: none known; ADR 0054's "The start screen needs no content" and "Menu screens ask services" have them.

Refusals touched: new ones for the main menu's buttons. Uses from "Left to build on": "Host and stack", "The game", "Screens",
"Mods", "The start".

After it: S5, the new campaign.
