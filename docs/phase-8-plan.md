# Phase 8 — Feature breadth and user experience: implementation plan

Plan date: 2026-12-13. Baseline: `main` at `573f8594` (the audit's housekeeping and correctness branch, PR #86).
Reference: `../oxce-bai` (`4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15`).
Status: branch 1 is complete and audited: [presentation foundation status](presentation-foundation-status.md).
Branches 2 to 14 are planned.

## Goal and scope

Turn the headless-complete game into the playable application: every reference screen on a shared presentation layer
that honours the mods' interface rules, the battle drawn and animated from its events, sound and music, the menus,
options and save lists, the information screens, cutscenes, packaging, and the strategic and battle rules Phase 7
left to the screens that drive them. The roadmap's deliverables are in the
[implementation plan](implementation-plan.md#phase-8--feature-breadth-and-user-experience); what Phase 7 hands on is in
[Phase 7 status](phase-7-status.md#what-phase-8-inherits); the audit that prepared the phase is the
[2026-12-13 audit](project-audit-2026-12-13.md) (steps 1–3 done, this plan is its step 4).

Maintainer's choices for this plan (2026-12-13):

- **Forecasts:** an exhausted work budget becomes a mark now (branch 1); a later branch promotes every half-hour and
  longer tick and deletes the forecasts (branch 6; ADR 0048).
- **Screens follow the reference layouts:** a widget layer in 320x200 logical coordinates driven by the interface
  rules; today's 640x400 screens are rebuilt on it (ADR 0049; supersedes ADR 0032's "one 640x400 frame").
- **Optional scope in Phase 8:** original UFO and TFTD save import, the reference's scalers and shaders, and a Native
  AOT evaluation. **Not in Phase 8:** controller and touch input; Phase 9 decides them, and the input action map
  (ADR 0051) is their seam.
- **Order:** after the foundation, a playable game first (menus and saves, the battle drawn and animated, the battle
  screens and inventory, audio), then breadth.

Out of scope: multiplayer proper (wire protocol, remote clients); exact pixels (the compatibility contract's
non-goal: layouts follow the rules, drawing need not match bit for bit); Phase 9's corpus-wide hardening.

### Exit gate

- **Screens.** Every reference screen state is ported on the presentation layer or named in an ADR as not ported,
  with its reason. The states are those of `src/Menu`, `src/Geoscape`, `src/Basescape`, `src/Battlescape` and
  `src/Ufopaedia` (186 `*State.cpp` files and the 19 `ArticleState*` variants). The generated
  [screen inventory](#screen-inventory) lists each with its owner branch and state, and its `--check` passes. The
  battle's animation states (`BattleState` and its nine `*BState` subclasses) are the sequencer's steps (ADR 0050).
  `TouchState` (`src/Engine`) is a base class, not a screen: its nine subclasses are ported without its touch buttons.
  Each ported screen has a structural screen test (ADR 0049).
- **Refusals.** The refusal inventory has no "Phase 8 boundaries" class, and no client refusal code names Phase 8.
- **Matrices.** Every row a matrix gives to Phase 8 is compatible or out of scope by an ADR; only rows the matrices
  already gave to Phase 9 before this plan (malformed-input breadth, physical-device validation) and the controller
  and touch row stay with Phase 9.
- **Play-through.** Two kinds of evidence, recorded in `docs/phase-8-status.md`:
  - The full-flow acceptance through the screen harness, headless, for a vanilla UFO, a vanilla TFTD and a Rosigma
    campaign: main menu, new game or load, a battle to its debriefing, a save and a load, with scripted actions and
    the audio service's cue log checked.
  - A maintainer's play of the same three in the packaged Windows application, with sound, against a checklist kept
    in the status record. On Linux and macOS, the packaged smoke (`tools/run-sdl-smoke.ps1` extended) opens the main
    menu, loads a save and plays a sound and a music track on the dummy device.
- **Acceptance play.** The alien bases' and finals' ten-turn acceptance play passes (implementation plan, Phase 8).

## Design decisions

Each is an ADR written by this planning slice; the branch that implements it records what it changes.

| ID | Decision | ADR | Audit items |
|---|---|---|---|
| D1 | Forecast work budgets mark instead of refuse; later every half-hour and longer tick is promoted and the forecasts are deleted | [0048](decisions/0048-forecast-budgets-and-promotion.md) | ST1, ST3 |
| D2 | A presentation layer in 320x200 logical coordinates: widgets, interface rules, fonts, palettes, backgrounds, language, composition, screen tests | [0049](decisions/0049-presentation-layer.md) | UI1, UI3, TD4 |
| D3 | Battle presentation: map and item events, host-resolved presentation payloads, a client presentation model and sequencer, sprites, presentation scripts on the client | [0050](decisions/0050-battle-presentation.md) | BA2, UI2, BA8 |
| D4 | Input actions over the key options, the display's logical size, high DPI and window modes | [0051](decisions/0051-input-actions-and-display.md) | UI4 |
| D5 | Game audio: a client audio service, music sources and decoders, MIDI and AdLib synthesis | [0052](decisions/0052-game-audio.md) | UI5 |
| D6 | The client session port every Phase 8 screen uses | [0053](decisions/0053-client-session-port.md) | UI6 |

Later branches add their own ADRs at their S0: the scalers, shaders and display scaling, packaging and the updater
strategy, accessibility (branch 12), the original save import's differences (branch 13), and each area's intentional
UI differences.

### Screen inventory

`tools/generate-screen-inventory.py` (branch 1 S15) writes `docs/screen-inventory.md`: every reference state class
of the five folders and the article variants, with its owner branch and its state (not started, ported with its test,
or not ported with the ADR that says why). Owners come from a reviewed table in the script, as the refusal inventory's
overrides do; `--check` fails on a state with no owner, on an owner table entry with no state, and on a ported state
whose test is missing; CI runs it. The inventory is the screen count's one source.

## Delivery shape

Sequential feature branches, each from the previous merged `main`, each with a status record (Progress table, "Next"
as its last section) and slices sized for one worker (about 800 added source lines, testable alone, reference files
named). A branch's S0 writes its slices' scope into this plan; the status record keeps their state, audits and
evidence. Branch 1's slices are below. A screen is ported with its commands and queries; gameplay a screen needs that
is missing is ported in the same branch, headless first. An options page is ported in branch 2 and stores its values;
the branch that owns the behaviour applies them (audio in 5, display scaling and scalers in 12).

| Order | Branch | Acceptance boundary |
|---|---|---|
| 1 | `claude/presentation-foundation` | Forecast budgets mark; the client port; the presentation projection, language service, widgets, compositor, input action map and display; the screen harness and inventory; the battle's small screens rebuilt on it |
| 2 | `claude/menus-saves-options` | Main menu, new game, save and load lists, pause, every options page with the key bindings, the mod list, the battle's set-options command; a campaign starts and loads from the menu |
| 3 | `claude/battle-map` | The battle drawn from its map, units and items, and its events replayed as animation, with the presentation scripts; the battlescape screen in reference layout |
| 4 | `claude/battle-screens-inventory` | Every remaining battle screen: the inventory with its flows and templates, unit info, minimap, alien inventory, the item screens, briefings, the debriefing and the commendations; the battle options' rules and `autoCombat` |
| 5 | `claude/game-audio` | Sound and music in the game: the audio service, every music format of the corpus, MIDI and AdLib, the battle's and the geoscape's sounds |
| 6 | `claude/strategic-promotion` | Every half-hour and longer tick promoted, the forecasts deleted; the strategic rules left: the newborn wave case, manufacture shortcuts, the memorial's transformations |
| 7 | `claude/geoscape-screens` | The geoscape and its windows in reference layout, the dogfight window, base placement |
| 8 | `claude/base-personnel-craft-screens` | The basescape, facilities, soldiers (diaries, memorial, transformations, training), crafts and their equipment with loadouts, the craft deployment preview |
| 9 | `claude/economy-screens` | Purchase, sell (automatic sale, hidden items), transfers, stores, research, manufacture, containment, the debriefing's Sell and Transfer; the logistics client retired |
| 10 | `claude/ufopaedia-records` | Ufopaedia with Stats for Nerds, statistics, graphs, funding, notes, the tech tree viewer, Ufopaedia follow-ups |
| 11 | `claude/cutscenes-debug` | Intro, cutscenes, videos and slideshows with sound, the endings, quick battle, test states, debug facilities, screenshots |
| 12 | `claude/platform-packaging` | Packages per OS, the Native AOT evaluation, data discovery, portable mode, display scaling, scalers and shaders, high DPI on every OS, accessibility, languages, startup time, the updater strategy, migration documentation |
| 13 | `claude/original-save-import` | Original UFO and TFTD saves load as campaigns (`SaveConverter`) |
| 14 | `claude/phase-8-closure` | The alien bases' and finals' acceptance play, the scripting and YAML matrix rows, the remaining audit items, the full-flow acceptance, Phase 8 status |

Dependencies beyond the order: every screen branch needs branch 1. Branch 5 needs branch 1 (the projection and the
widgets' button sounds) and branch 3 (the battle's sound cues); moved before 3, it plays everything but the battle.
Branch 6 depends on no presentation branch and may move earlier. Branch 13's import is headless and may move earlier;
its load list (`ListLoadOriginalState`) needs branch 2's.

### Hand-off from Phase 7 and the audit

Each item has one owner; [Phase 7 status](phase-7-status.md#what-phase-8-inherits) and the audit describe them.

| Item | Owner |
|---|---|
| Refusals: `battle.fixed-option-unsupported` (three options), `battle.auto-combat-unsupported` | 4 |
| Refusals: the inventory's five flows (layouts, clear, auto-equip, templates, rename) | 4 |
| Refusals: the craft deployment preview | 8 |
| Refusals: the memorial soldier's transformation | 6 (rule), 8 (screen) |
| Refusals: the newborn wave born crashed, with a negative shield or speed | 6 |
| Client codes: options | 2 |
| Client codes: wounded indicators | 3 |
| Client codes: unit stats, minimap, briefing again, alien inventory (the reinforcement briefing came with branch 1's S16d) | 4 |
| Client codes: the debriefing's Sell and Transfer, global containment | 9 |
| Client codes: Ufopaedia (battle middle click, an event's Ufopaedia follow-up) | 10 |
| Client codes: an event's cutscene | 11 |
| `oxceAutoSell` and the `autoSales` save key (a preset of the sell screen opened from the debriefing, `SellState.cpp:281-286`, `:841-856`) | 9 |
| Save key `toggleNightVision`, `toggleBrightness` | 3 |
| Save keys `globalEquipmentLayout*` (inventory templates) | 4 |
| Save key `poppedResearch` | 7 |
| Save keys `globalCraftLoadout*` | 8 |
| Save key `hiddenPurchaseItems` | 9 |
| Save keys `graph*Toggles`, `userNotes`, `ufopediaRuleStatus` | 10 |
| Save key `geoscapeDebugLog` | 11 |
| Manufacture shortcuts (`RuleManufacture::breakDown`) | 6 |
| The pre-battle inventory's armor change and `initUnit` at its call site | 4 |
| `battleConfirmFireMode`, the inventory's ground-item drop target, the spray state passed to `QueryAim` | 4 |
| The reactor's free turn and the three events Phase 7 did not raise; BA2's map and item events | 3 |
| The realistic cursor's display cases (no text at the shooter's tile, the exposure with Ctrl, `Map.cpp:1691-1705`) | 3 |
| The player's run, strafe and sneak walk input (`WalkUnit.Move`) | 3 |
| The realistic accuracy's rolls in the shot's payload (ADR 0050) | 3 |
| The rolls' display (`battleRealisticDisplayRolls`, `battleRealisticDisplayOthersRolls`), the debug log | 11 |
| The reference's window art over the text panels | each screen's branch (ADR 0049's window backgrounds) |
| Stat strings (`Soldier::calcStatString`), computed where the reference computes them (monthly, debriefing) | 8 |
| The user folder's `mods` folder and log file | 2 |
| The extended links screens (`oxceLinks`): the battle's and the inventory's | 4 |
| The extended links screen of the geoscape | 7 |
| The minimap | 4 |
| The alien bases' and finals' acceptance play | 14 |
| BA1 `BattleState` split: map and sight | 3 |
| BA1 `BattleState` split: the inventory component; the campaign's battle forwards derived from the runtime registry | 4 |
| BA1 `BattleState` split: AI and turn flow | 14, unless an earlier branch touches them |
| BA4 one options factory and the set-options command | 2 |
| BA5 inventory open and close commands | 4 |
| BA6 a monotonic change counter | 3 |
| BA7 trial copies, TD8 test switches | 6 |
| BA8 per-host script tags | 3 |
| BA9, ST8 per-family linking of the presentation families | 1 |
| BA9, ST8 the runtime link, the remaining families' linking, ADR 0038's save parts | 14 |
| The Engine's layering exemption for `Campaigns.World` (`NamespaceLayeringTests`, `architecture.md`) | 7 |
| The Engine's layering exemption for `Campaigns` | 9 |
| ST5 deferred rule keys: the presentation keys of `Mod.cpp` | 1 |
| ST5 deferred rule keys: the rest (listed in the branch 1 status record's S5 section) | 14 |
| The geoscape's and basescape's surface sets (`BASEBITS.PCK`, `INTICON.PCK`, `SCANG.DAT`, the empty sets mods fill), refused by S5 | 7 and 8 |
| The battlescape's surfaces and surface sets and the `UNIBORD.PCK` fix-up, refused by S5 | 3 |
| ST9 warm start (runs in the cache) | 12 |
| ST9 a second large mod in the corpus | 14 |
| TD3 shared battle scenario builders | 3 |
| UI8 event delivery edge cases | 3 |
| Accessibility (implementation plan deliverable) | 12 |
| The log warnings for a missing language key and a plural key read as singular (`Language::getString`), left out by branch 1's S6 and S7 | 2 (the user folder's log) |
| `ScreenApp.KeyWarnings` written to the log; the window's icon and caption and `Options::save` at exit | 2 |
| The options screen's language list (`RuntimeLanguage.GetList`, which has no caller yet and expects the file map's lower-case names) | 2 |
| `BriefingState`'s music (`playMusic`), the interfaces' sound and music (`State::init`), the panic and berserk sounds | 5 |
| `BriefingState`'s cutscene (`playCutscene`) | 11 |
| `CampaignUiAssets`, the legacy screens' font and one-line strings, removed with the last of them (after branches 3, 7, 8 and 9) | 9 |
| `ScreenApp`: a late resize event handled after leaving fullscreen might overwrite the saved windowed size (read from the code, not reproduced): test it, and fix it if real | 2 |
| `LayerScreenClient` halves the motion's `DeltaX` and `DeltaY`, which `InterfaceAction` documents as window pixels (nothing reads them yet): settle the unit | 3 or 7, whichever first reads them on a layer screen |
| `LayerScreenClient` does not update `ScreenContext.CursorPosition`, which `TextList`'s Page Up and Down read on a screen with several scrollable lists | the first branch to host such a screen through it (4, 7, 8 or 9) |

## Branch 1 — Presentation foundation

Reference: `src/Engine/State.cpp` (`add`, `setInterface`, `centerAllSurfaces`, `applyBattlescapeTheme`,
`setStatePalette`, `setStandardPalette`, `setCustomPalette`), `Game.cpp` (`run`'s blit from the last screen state,
`pushState`, `popState`), `Screen.cpp` (base resolution, `updateScale`, the scale options), `Surface.cpp`,
`InteractiveSurface.cpp`, `Font.cpp`, `Language.cpp`, `LanguagePlurality.cpp`, `Unicode.cpp`, `Palette.cpp`,
`Action.cpp`, `Options.cpp` (the key and display options), `src/Interface/` (all 18 widgets; `FpsCounter` is
branch 11's), `src/Mod/RuleInterface.cpp`, `Mod.cpp` (fonts, palettes, interfaces, cursor), `src/Battlescape/`
`BriefingState`, `NextTurnState`, `AbortMissionState`, `ConfirmEndMissionState`, `InfoboxState`.

| Slice | Scope |
|---|---|
| S0 | This plan, ADRs 0048–0053, the status record |
| S1 | ADR 0048 part 1: an exhausted forecast work budget is a mark, also at a stage recheck; the promoted shadow runs exhausted forecasts without the budget; the work-limit return sites sorted into budgets and execution bounds, the inventory updated; `WorkBoundDivisor` as an `AsyncLocal`; the headroom measure as a private regression test |
| S2 | ADR 0053, the port: `ISessionPort` (execute, submit with a pending result, clock view, one event stream), `GetQuery` as an allow-list, the battle and logistics clients on it (no downcast to `SessionHandle`); the layering test extended to `Oxce.Mods` and `Oxce.Savegames` |
| S3 | ADR 0053, the geoscape: a session client polling the revision, reading the clock view, never building its own session; the app composes the session; the last downcast to `SessionHandle` (`CampaignUiSession.Handle`, which S2 left for the geoscape's notices, pump and clock) removed, the notices and the pump moved to the port or the app's composition |
| S4 | The presentation projection, part 1: interfaces (elements with position, size, colours, border) and palettes (game, custom, background), with per-family link registration (ST8) |
| S5 | The presentation projection, part 2: fonts (big, small, the geoscape's), window backgrounds, the cursor; the presentation keys of `Mod.cpp` read instead of deferred (ST5); `GeoscapeAssets` reading `PAL_GEOSCAPE` and its images from the projection, the layering test's `Oxce.Mods.Files` and `Oxce.Mods.Resources` entries dropped |
| S6 | The language service: string lookup with the reference's fallback, the `{NEWLINE}`, `{SMALLLINE}` and `{ALT}` tokens, arguments, plurality per language (`LanguagePlurality`), the Unicode helpers `Text` needs; the language option |
| S7 | The Engine's literal English strings (52 in nine files, `BattleReplay`'s 24 lines) moved to keys, port-only ones to a port-owned English table |
| S8 | The surface tree in logical coordinates (`Surface`, `InteractiveSurface`: what the widgets use) and the screen base: `add` applying interface rules, centring, the battlescape theme, the state palettes |
| S9 | Widgets 1: `Window` (background, popup animation), `Text`, `Frame`, `Bar`, `NumberText` |
| S10 | Widgets 2: `TextButton` with groups, `ToggleTextButton`, `ArrowButton`, `ImageButton`, `BattlescapeButton` |
| S11 | Widgets 3: `TextList` (columns, scroll, arrows, selection), `ScrollBar` |
| S12 | Widgets 4: `TextEdit`, `ComboBox`, `Slider`, `ProgressBar` (split for size: S12 `TextEdit`, `ProgressBar`; S12b `ComboBox`, `Slider`) |
| S13 | The compositor and the display (ADR 0049, ADR 0051): visible screens drawn from the last full screen up, the top screen's palette, legacy screens during the transition, the base resolution and the geoscape and battlescape scales, the scale to the window by `keepAspectRatio` and `nonSquarePixelRatio`, the host recreating its texture on a logical size change, the high-pixel-density flag, the window modes |
| S14 | ADR 0051, input: the action map from the key options (SDL 1.2 codes translated to SDL3), text input for `TextEdit`, the reference cursor, drag scrolling and wheel options, mouse capture; screens consume actions, not raw codes |
| S15 | The screen harness (`tests/Shared`): push a screen, script input, read the structural dump, optional indexed-frame snapshots with an update switch; public fixtures with synthetic fonts and interfaces; the [screen inventory](#screen-inventory) generator with `--check` in CI |
| S16 | Proof on the battle's small screens: `BriefingState`, `NextTurnState`, `AbortMissionState`, `ConfirmEndMissionState`, `InfoboxState` (and S16d's `InfoboxOKState`) rebuilt on the layer with structural tests; their `BattleScreenBase` drawing removed (split for size: S16 the infobox, end-mission and abort windows, S16b the briefing and next turn, S16c the battle client's route to the layer, S16d the wave's briefing, the deaths' infoboxes and what the next turn screen reads from the battle) |
| S17 | Branch audit |

Acceptance: the five screens open from a battle in the SDL app over the legacy battlescape with the mod's interface
rules (a public fixture mod moves and recolours one of them, the briefing, and the structural test sees it); every Engine screen
reaches the host through `ISessionPort`; a day whose forecast passes its budget, also at a month's stage recheck, is
played by promotion; the screen inventory's `--check` and the routine suite pass.

## Branches 2–14

Each branch's S0 fills its slices; the scope here is the boundary.

### Branch 2 — Menus, saves and options

Reference: `src/Menu/` `StartState`, `MainMenuState`, `NewGameState`, `ListGamesState`, `ListLoadState`,
`ListSaveState`, `ConfirmLoadState`, `DeleteGameState`, `LoadGameState`, `SaveGameState`, `AbandonGameState`,
`ErrorMessageState`, `PauseState`, `Options*State` (eleven), `SetWindowedRootState`, `ModListState`,
`ModConfirmExtendedState`; `Options.cpp` (save, defaults, the user `mods` folder, the log); `src/Engine/ModInfo.cpp`.
Includes the new campaign's flow from the menu to the first base on the existing geoscape placement (branch 7
rebuilds the placement screens, branch 8 the start facilities), the language choice, the key binding page, the
battle's set-options command with one options factory (BA4), and a restart when the mod list changes.

### Branch 3 — The battle map

Reference: `src/Battlescape/` `Map`, `Camera`, `UnitSprite`, `ItemSprite`, `Projectile`, `Explosion`, `Particle`,
`BattlescapeState` (the panel, the level and the camera keys, the wounded indicators, the walk modifiers), the
animation states (`UnitWalkBState`, `ProjectileFlyBState`, `ExplosionBState`, `MeleeAttackBState`, `PsiAttackBState`,
`UnitDieBState`, `UnitFallBState`, `UnitTurnBState`, `UnitPanicBState`; `InfoboxOKState` came with S16d); the presentation scripts
(`recolorUnitSprite`, `selectUnitSprite`, `recolorItemSprite`, `selectItemSprite`, `selectMoveSoundUnit`,
`vaporParticle*`), the transparency tables `Mod::loadExtraResources` builds from the battlescape palettes, the surfaces and sets
`Mod::loadBattlescapeResources` builds (except `TAC00.SCR`, loaded with the screens' surfaces since S16) and `modResources`' `UNIBORD.PCK` fix-up. ADR 0050: the map and item events, presentation payloads, the client presentation model and
sequencer, the battle sprite service; sound cues recorded for branch 5. Also the hand-off rows owned by 3.

### Branch 4 — Battle screens and inventory

Reference: `InventoryState` and `Inventory`, `InventoryLoadState`, `InventorySaveState`, `InventoryPersonalState`,
`AlienInventoryState`, `ExtendedInventoryLinksState`, `ExtendedBattlescapeLinksState`, `UnitInfoState`,
`MiniMapState`, `ActionMenuState`, `PrimeGrenadeState`, `MedikitState`, `ScannerState`, `SkillMenuState`,
`BriefingLightState`, `AliensCrashState`, `CannotReequipState`, `DebriefingState`, `PromotionsState`,
`CommendationState`, `CommendationLateState`, `NoExperienceState`, `ExperienceOverviewState`, `TurnDiaryState`,
`SoldierArmorState` (`SA_BATTLESCAPE`). Gameplay: the inventory's five flows and global layouts, the open and close
commands (BA5), the armor change with `initUnit`, `battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`,
`autoCombat`, `battleConfirmFireMode`; the hand-off rows owned by 4.

### Branch 5 — Game audio

Reference: `src/Engine/` `Sound`, `SoundSet`, `Music`, `AdlibMusic`, `Adlib/` (`fmopl`, `adlplayer`), `GMCat`,
`Game.cpp` (the audio set-up), `Mod.cpp` (sounds, music lookup), `src/Geoscape/SelectMusicTrackState`, the sound
calls of the screens and the battle. ADR 0052 and ADR 0007; package reviews in the slices that add them.

### Branch 6 — Strategic promotion

ADR 0048 part 2: every half-hour and longer tick runs on a shadow; the forecasts that only prove those ticks and
their work-limit sentences are deleted; ADR 0035 amended. Then the strategic rules left: the newborn wave case
(ADR 0045, S15f), manufacture shortcuts, the memorial soldier's transformation; BA7 and TD8.

### Branch 7 — Geoscape screens

Reference: `src/Geoscape/` (all states but `SelectMusicTrackState`, `GraphsState`, `FundingState` and the training
states, which are branch 8's), including the research, manufacture, craft, facility, purchase and arrival popups
(`NewPossible*State`, `ResearchCompleteState`, `ResearchRequiredState`, `ProductionCompleteState`,
`ItemsArrivingState`) whose buttons open branch 9's lists; `Globe`, `DogfightState`, `ExtendedGeoscapeLinksState`,
`BaseNameState`, `BuildNewBaseState`, `ConfirmNewBaseState`. The geoscape's modes become screens that own their state
(UI3); `GeoscapeClient`'s popups are retired; ADR 0032's 640x400 frame is superseded (ADR 0049) and its other
decisions are reviewed and amended where the rebuilt screens change them.

### Branch 8 — Bases, personnel and crafts

Reference: `src/Basescape/` `BasescapeState`, `BaseInfoState`, `MonthlyCostsState`, the facility states
(`BuildFacilitiesState`, `PlaceFacilityState`, `DismantleFacilityState`, and the first base's `PlaceLiftState`,
`SelectStartFacilityState`, `PlaceStartFacilityState`), `Craft*State` (with `CraftEquipmentLoadState`,
`CraftEquipmentSaveState`), `Soldier*State` (diaries, memorial, armor, avatar, bonus, rank, transformations),
`SackSoldierState`, `SoldiersAIState`, the training states of `src/Geoscape` (`AllocateTrainingState`,
`AllocatePsiTrainingState`, `TrainingState`, `PsiTrainingState`, `TrainingFinishedState`); `InventoryState` with a
base; the craft deployment preview's battle mode.

### Branch 9 — Economy screens

Reference: `PurchaseState`, `SellState` (with the automatic sale from the debriefing), `Transfer*State`,
`TransfersState`, `StoresState`, `ItemLocationsState`, the research and manufacture states of `src/Basescape`
(`GlobalResearchDiaryState`, `ManufactureDependenciesTreeState` included), `ManageAlienContainmentState`,
`GlobalAlienContainmentState`; the debriefing's Sell and Transfer windows. `CampaignLogisticsClient` is retired.

### Branch 10 — Ufopaedia and records

Reference: `src/Ufopaedia/` (articles of every type, `StatsForNerdsState` with its scripts), `StatisticsState`,
`GraphsState`, `FundingState`, `NotesState`, `TechTreeSelectState`, `TechTreeViewerState`; an event's Ufopaedia
follow-up and the battle's middle click.

### Branch 11 — Cutscenes and debug facilities

Reference: `CutsceneState`, `VideoState`, `SlideshowState`, `FlcPlayer` (playback with its sound), the intro, the
endings (which open branch 10's `StatisticsState` after them), an event's cutscene, `NewBattleState`, `TestState`,
`TestPaletteState`, the debug modes and their keys, screenshots, the FPS counter; the hand-off rows owned by 11.

### Branch 12 — Platform and packaging

Self-contained packages for Windows, Linux and macOS; the Native AOT evaluation (ADR 0003); data discovery and portable
mode (`CrossPlatform::findDataFolders`, `searchDataFolder`, ADR 0046); `src/Engine/Scalers` and the OpenGL shaders with
their options (`useScaleFilter`, `useHQXFilter`, `useXBRZFilter`, `useOpenGL`, `useOpenGLShader`,
`useOpenGLSmoothing`; an ADR on how SDL3 presents them); high DPI checked on each OS; accessibility (an ADR on what the
port offers: the scale and base resolution options, the key bindings, readable text at large scales, no information
carried by sound alone); the reference's languages; warm start against the 5 s target (ST9); the crash report's final
form; the updater strategy (an ADR); migration documentation for players coming from OXCE.

### Branch 13 — Original save import

Reference: `src/Savegame/SaveConverter.cpp`, `src/Mod/RuleConverter.cpp`, `src/Menu/ListLoadOriginalState`. Binary input
is untrusted (bounds and fixtures); the saves matrix's last "not started" row.

### Branch 14 — Phase 8 closure

The alien bases' and finals' ten-turn acceptance play (`PrivateBattleDeploymentSaveTests.StageStrategic`); the
scripting and YAML matrix rows that name Phase 8 (diagnostic parity, deterministic emission; the branch's S0 sizes them
and may split the branch); the hand-off rows owned by 14; the full-flow acceptance through the screen harness;
`docs/phase-8-status.md` written as [Phase 7 status](phase-7-status.md) was.
