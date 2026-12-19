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
| S1 the mod list and the user folder's `mods` | Not started |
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
0054](decisions/0054-menus-saves-and-options.md). Nothing is ported yet.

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

- `ModActivationReconciler` differs from `Options::refreshMods` (S1). With several enabled masters the reference keeps
  the first by id, the port the first in the saved list. With none enabled the reference takes the last of `xcom1` and
  `xcom2` that the list holds (so `xcom2` when both are there), the port `xcom1`; a first start has `_setDefaultMods`'
  choice by the installed games. New masters go to the front of the list, new add-ons to its end.
- `InstallationPlanBuilder` fails the whole load at any discovery diagnostic of error level (S1). The reference drops
  the mod and starts; with a player's own `mods` folder one broken add-on would stop the game.
- `ModLoadPlanner` makes an engine or a master version that does not fit an error for every mod, masters included (S1).
  The reference skips masters, stops only for an add-on's engine, and logs a master version that is too low.
- The game's own files are looked for in the installation root only (`ExternalResourceRoots = [root]`, S1); the
  reference looks in the user folder first.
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
- **Saves (S6 to S8):** `OxceSaveAdapter`, `BattleSavePolicy`, `CampaignSaveRequested`, `HostSaveGuard`.
- **Tests:** `ScreenHarness`, the `screen-harness` fixture, the ported table of `tools/generate-screen-inventory.py`.

## Next

**S1, the mod list and the user folder's `mods`** (headless; the plan's S1 row has the reference functions).

- `options.cfg` gains the reference's `mods` sequence (`active`, `id`) beside `options`, read and written together; an
  old or unreadable file gives no list. Keep `UserOptions` the options' value: the list is a second value of the same
  file, not an option.
- `ModActivationReconciler` follows `Options::refreshMods`; the differences found are in "S0" above.
  `ModActivationReconcilerTests` pins today's order, so change those tests with the reference's lines beside them.
- `_setDefaultMods` for a first start: the master by the installed games (`_gameIsInstalled`: a `UFO` or `TFTD` folder
  of at least 8 files, or the ZIP, in the data folder or the user folder).
- `ModDiscoveryOptions.ExternalResourceRoots` gets the user folder, then the data folder: `ExternalResourceMapper`
  takes the first root that has the folder, and the first that has the ZIP, as `mapExtResources` does.
- The discovery takes the data folder's `standard` and the user folder's `mods` as two roots. The developer commands
  keep `<root>/user/mods`.
- `updateMods`' checks on the active mods, masters skipped (`isModNotValid`): an add-on that needs another engine stops
  the start with the reference's message; one that needs a newer master is logged and loaded. `ModLoadPlanner.Create`
  makes both an error today, for masters too; `ModEngineIdentity.Supports` has the engine's part.
- The folders: `mods` in the user folder and one folder for each master (`userSplitMasters`).

Open decisions: what a broken mod in the user's `mods` folder does (recommended: as the reference, it is logged and
left out, and the game starts; strict mode keeps the failure for the developer commands and CI). The same split is
recommended for `ModLoadPlanner`'s errors: the reference's checks in the game, today's in strict mode.

Refusals touched: none. Uses from "Left to build on": `FileUserOptionsStore`, `ModUserOptions.Apply`.

After it: S2, the log and the command line.
