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
| S2 the log and the command line | Not started |
| S3 the game on `ScreenApp` | Not started |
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
- `LegacyClientState`, the battle's bridge, takes no input and does not think; S3 needs an active one. The two are
  kept apart.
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
| `refreshMods`, `getActiveMods`, the `mods` folder of `setFolders` | `InstalledMods.Refresh`, `ActiveMods`; the list's repair in `ModActivationReconciler` |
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

## Left to build on

From branch 1 (its [status record](presentation-foundation-status.md#next) has the details):

- **Host and stack (S3, S4, S9, S10):** `ScreenApp` (`Options`, `ApplyOptions`, `WindowMode`, `WindowSized`,
  `KeyWarnings`, `FrameDue`), `SdlScreenHost`, `ScreenHostRequest`, `ScreenCompositor` (`SetState`, `Push`, `Pop`),
  `LegacyScreenState`, `Display` (`UpdateScale`, `ResetDisplay`, `Resize`), `CampaignComposition` (`AttachLocal`,
  `LoadAssets`, `CreateSetup`), `HostPumpedLoopClient`.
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
- **Saves (S6 to S8):** `OxceSaveAdapter`, `BattleSavePolicy`, `CampaignSaveRequested`, `HostSaveGuard`.
- **Tests:** `ScreenHarness`, the `screen-harness` fixture, the ported table of `tools/generate-screen-inventory.py`.

## Next

**S2, the log and the command line** (headless; the plan's S2 row has the reference functions).

- `openxcom.log` in the user folder, started anew at each launch: a provider of the app's own for
  `LoggingDiagnosticSink` (ADR 0009, no package), with the levels of `verboseLogging` (`Options::init`, `Logger.h`,
  `CrossPlatform::log`). A log that cannot be written does not stop the game.
- The start-up lines: the version, the platform, the folders, and after `InstalledMods.Refresh` the active mods with
  their versions (the end of `Options::updateMods`). `Refresh` reports what it leaves out or repairs to the sink it is
  given.
- `Language::getString`'s warnings, once for each key: a missing key, and a plural key read as singular.
  `ScreenApp.KeyWarnings` go to the log too.
- The command line: `Options::loadArgs`, `updateOptions` and `showHelp` (`-data`, `-user`, `-master`, `-continue`,
  `-load`, `-KEY VALUE`) beside the port's own commands. A `-KEY VALUE` goes over the loaded options, and
  `InstalledMods.Refresh` saves what its store's `Load` returns: give it a store that holds the values from the
  command line, so that they are written as in the reference.

Open decisions: none known; ADR 0054 has the log's name, place and levels, the `-data` folder and the command line's
values.

Refusals touched: none. Uses from "Left to build on": `ScreenApp.KeyWarnings`, `FileUserOptionsStore`,
`InstalledMods`.

After it: S3, the game on `ScreenApp`.
