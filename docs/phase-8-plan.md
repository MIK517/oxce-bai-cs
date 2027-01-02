# Phase 8 — Feature breadth and user experience: implementation plan

Plan date: 2026-12-13. Baseline: `main` at `573f8594` (the audit's housekeeping and correctness branch, PR #86).
Reference: `../oxce-bai` (`4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15`).
Status: branch 1 is complete and audited: [presentation foundation status](presentation-foundation-status.md).
Branch 2 is complete and audited: [menus, saves and options status](menus-saves-options-status.md). Branch 3 is complete and
audited: [battle map status](battle-map-status.md). Branch 4 is complete and audited: [battle screens and inventory
status](battle-screens-inventory-status.md). Branch 5 is complete and audited: [game audio status](game-audio-status.md). Branch 6 is built
and waits for its audit: [strategic promotion status](strategic-promotion-status.md). Branches 7 to 14 are planned.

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
  longer tick and deletes the forecasts (branch 6; ADR 0048). *2026-12-31:* the level is left to the branch, which takes ten
  minutes, and a five-second tick by a test of its events (ADR 0058).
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
| D1 | Forecast work budgets mark instead of refuse; later every longer tick is promoted and the forecasts are deleted (from ten minutes on, D11) | [0048](decisions/0048-forecast-budgets-and-promotion.md) | ST1, ST3 |
| D2 | A presentation layer in 320x200 logical coordinates: widgets, interface rules, fonts, palettes, backgrounds, language, composition, screen tests | [0049](decisions/0049-presentation-layer.md) | UI1, UI3, TD4 |
| D3 | Battle presentation: map and item events, host-resolved presentation payloads, a client presentation model and sequencer, sprites, presentation scripts on the client | [0050](decisions/0050-battle-presentation.md) | BA2, UI2, BA8 |
| D4 | Input actions over the key options, the display's logical size, high DPI and window modes | [0051](decisions/0051-input-actions-and-display.md) | UI4 |
| D5 | Game audio: a client audio service, music sources and decoders, MIDI and AdLib synthesis | [0052](decisions/0052-game-audio.md) | UI5 |
| D6 | The client session port every Phase 8 screen uses | [0053](decisions/0053-client-session-port.md) | UI6 |
| D7 | The game on one application stack with a start screen; menu services; saves as the host's action; options edited as a draft; the mod list and the log (branch 2) | [0054](decisions/0054-menus-saves-and-options.md) | BA4 |
| D8 | The battle's screens on the application's stack; the event list, payload fields and views that drawing needs; the scripts' runner; the map and sight component (branch 3) | [0055](decisions/0055-battle-map.md) | BA1, BA2, BA8 |
| D9 | The inventory open on the host while its screen is; layouts as data and as campaign state; the hit log on the client; auto combat as a switch of each player's slot; the inventory component (branch 4) | [0056](decisions/0056-battle-screens-and-inventory.md) | BA1, BA5 |
| D10 | One audio service with a cue log; sounds decoded on demand, music streamed; a lookup that goes on until a track opens; MIDI by the system's instruments or a sound font of the player's own, none shipped; who chooses a sound (branch 5) | [0057](decisions/0057-game-audio-playback.md) | UI5 |
| D11 | How D1's promotion is built: ticks of ten minutes and longer on a shadow, a five-second one by a cheap test of its events and with no other proof, no marks and no budgets, a reason for each deleted sentence, the entry into the world on a shadow; the newborn UFO's 64-bit speed; manufacture shortcuts made at the load (branch 6) | [0058](decisions/0058-longer-ticks-on-a-shadow.md) | ST1, ST3, BA7, TD8 |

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

Sequential feature branches, each from the previous merged `main`, each with a status record (Progress table, "Left to
build on", and "Next" as its last section) and slices sized for one worker (about 1,200 changed lines of source and
tests together, working and testable alone, reference files named). A branch's S0 writes its slices' scope into this
plan; the status record keeps their state, audits and evidence. The slices of branches 1 to 6 are below. A screen is
ported with its commands and queries; gameplay a screen needs that is missing is ported in the same branch, headless
first. An options page is ported in branch 2 and stores its values; the branch that owns the behaviour applies them
(audio in 5, display scaling and scalers in 12).

| Order | Branch | Acceptance boundary |
|---|---|---|
| 1 | `claude/presentation-foundation` | Forecast budgets mark; the client port; the presentation projection, language service, widgets, compositor, input action map and display; the screen harness and inventory; the battle's small screens rebuilt on it |
| 2 | `claude/menus-saves-options` | Main menu, new game, save and load lists, pause, every options page with the key bindings, the mod list, the set-options action for the running campaign and battle; a campaign starts and loads from the menu |
| 3 | `claude/battle-map` | The battle drawn from its map, units and items, and its events replayed as animation, with the presentation scripts; the battlescape screen in reference layout |
| 4 | `claude/battle-screens-inventory` | Every remaining battle screen: the inventory with its flows and templates, unit info, minimap, alien inventory, the item screens, briefings, the debriefing and the commendations; the battle options' rules and `autoCombat` |
| 5 | `claude/game-audio` | Sound and music in the game: the audio service, every music format of the corpus, MIDI and AdLib, the battle's and the geoscape's sounds |
| 6 | `claude/strategic-promotion` | Every ten-minute and longer tick promoted, and the five-second ones with an event; the forecasts deleted; the strategic rules left: the newborn wave case, manufacture shortcuts, the memorial's transformations |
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
| Refusals: `battle.fixed-option-unsupported` (three options; retired by S3), `battle.auto-combat-unsupported` (retired by S18) | 4 |
| Refusals: the inventory's five flows (layouts, clear, auto-equip, templates, rename) | 4 |
| Refusals: the craft deployment preview | 8 |
| Refusals: the memorial soldier's transformation | 6 (rule; done, S17), 8 (screen) |
| Refusals: the newborn wave born crashed, with a negative shield or speed | 6 (done, S15) |
| Client codes: options | 2 |
| Client codes: wounded indicators | 3 |
| Client codes: unit stats, minimap, briefing again, alien inventory (the reinforcement briefing came with branch 1's S16d) | 4 |
| Client codes: the debriefing's Sell and Transfer, global containment | 9 |
| Client codes: Ufopaedia (battle middle click, an event's Ufopaedia follow-up) | 10 |
| Client codes: an event's cutscene | 11 |
| `oxceAutoSell` and the `autoSales` save key (a preset of the sell screen opened from the debriefing, `SellState.cpp:281-286`, `:841-856`) | 9 |
| Save key `toggleNightVision`, `toggleBrightness` | 3 |
| Save keys `globalEquipmentLayout*` (inventory templates) | 4 (done, S5) |
| Save key `poppedResearch` | 7 |
| The hour's `STR_STORAGE_EXCEEDED` with the sell screen and the speed set back (`GeoscapeState.cpp:2361-2402`), `STR_CONTAINMENT_EXCEEDED` once after a load, and `STR_ECONOMY_WARNING` on a month's last day (`:2973-2997`) | 7 |
| Windows that the reference opens once: one `ItemsArrivingState` for the arrivals of all bases (`:2325-2343`), one for the trainings finished in a base (`:2802-2805`), finished facilities of a kind as `(x2)` (`:2564-2576`) | 7 |
| The screen of the finances (the graphs' income, expenditure, maintenance, balance and score), with what `SavedGame::setFunds` counts | 8 |
| Save keys `globalCraftLoadout*` | 8 |
| Save key `hiddenPurchaseItems` | 9 |
| Save keys `graph*Toggles`, `userNotes`, `ufopediaRuleStatus` | 10 |
| The starting base's `globalTemplates` (`Mod::newSave`, `SavedGame::loadTemplates`), named by a warning until then: the equipment layouts | 4 (done, S5) |
| The default starting base's `globalTemplates` and `ufopediaRuleStatus` for a quick battle's campaign (`NewBattleState.cpp:463-471`); the equipment layouts by `GlobalEquipmentLayout.Read` | 11 |
| The starting base's `globalTemplates`: the craft loadouts | 8 |
| The starting base's `ufopediaRuleStatus` (`Mod::newSave`), named by a warning until then | 10 |
| The starting base's `transfers`, `research` and `productions` (`Base::load` from `Mod::newSave`), named by a warning until then | 9 |
| The starting base's `inBattlescape` and `retaliationTarget` (`Base::load` from `Mod::newSave`) | 6 (done, S17) |
| Save key `geoscapeDebugLog` | 11 |
| Manufacture shortcuts (`RuleManufacture::breakDown`) | 6 (done, S16) |
| The inventory's armor change and `initUnit` at its call site (`InventoryState.cpp:496`, `tryArmorChange`): the reference has it only for the inventory with a base (ADR 0056) | 8 |
| The inventory's ground-item drop target | 4 |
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
| The openers of screens ported in branch 4 (ADR 0056): `BriefingLightState` (`TargetInfoState`), `CommendationState` from the monthly report (`MonthlyReportState.cpp:365`) | 7 |
| What is left of the 640x400 `BattleAfterScreen` after branch 4 (ADR 0056): the event window | 7 |
| What is left of the 640x400 `BattleAfterScreen`: the stores and containment windows. The later of 7 and 9 deletes the screen; `BattleScreenBase` goes with the last of 7, 9 and 11, as `BattleEndingScreen` derives from it too (branch 11 replaces that one); the chain that opens it is `BattleUiContext.ShowAfterDebriefing` | 9 |
| The openers of screens ported in branch 4: `CannotReequipState` from the craft's equipment, `SoldiersAIState` for soldiers and crafts; the links of the inventory that need a base (armor, avatar) | 8 |
| `SoldierDiaryLightState` from the inventory, with or without a base (`keyInventoryDiaryLight`, `InventoryState.cpp:871`) | 8 |
| The Manufacture and Purchase buttons of `CannotReequipState` (`CannotReequipState.cpp:140-151`) | 9 |
| `NotesState` from both extended links screens of the battle (`ExtendedInventoryLinksState.cpp:178`, `ExtendedBattlescapeLinksState.cpp:198`) | 10 |
| The Ufopaedia from branch 4's screens: the inventory (`keyGeoUfopedia`, the middle click on an item and on the armor, the links button with an item held), `AlienInventoryState` and `AlienInventory` (`AlienInventoryState.cpp:476`, `AlienInventory.cpp:261`), the armor list of `BriefingLightState` (`BriefingLightState.cpp:203`), the lists of `CommendationState` and `CommendationLateState` | 10 |
| The hand weapons' numbers of `AlienInventoryState` under `debug`, the debug button of `ExtendedBattlescapeLinksState` | 11 |
| In the battle's debug mode: the mind probe by Ctrl and the middle click (`BattlescapeState.cpp:1127-1131`), the time units given back by Shift at the inventory's opening (`InventoryState.cpp:330`), all units on the minimap (`MiniMapView.cpp:120`), the unit's ID after its name on its page (`UnitInfoState.cpp:505`), and `_debugPlay` (`BattlescapeGame.cpp:234-281`: when `autoCombat` finds no unit left, the turn goes on instead of ending) | 11 |
| The minimap | 4 |
| The alien bases' and finals' acceptance play | 14 |
| BA1 `BattleState` split: map and sight | 3 |
| BA1 `BattleState` split: the inventory component; the campaign's battle forwards derived from the runtime registry | 4 |
| BA1 `BattleState` split: AI and turn flow | 14, unless an earlier branch touches them |
| BA4 one options factory and the set-options command (an action of the host: [ADR 0054](decisions/0054-menus-saves-and-options.md)) | 2 |
| BA5 inventory open and close commands | 4 |
| BA6 a monotonic change counter | 3 |
| BA7 trial copies, TD8 test switches | 6 (done, S18) |
| BA8 per-host script tags | 3 |
| BA9, ST8 per-family linking of the presentation families | 1 |
| BA9, ST8 the runtime link, the remaining families' linking, ADR 0038's save parts | 14 |
| The Engine's layering exemption for `Campaigns.World` (`NamespaceLayeringTests`, `architecture.md`) | 7 |
| The Engine's layering exemption for `Campaigns` | 9 |
| ST5 deferred rule keys: the presentation keys of `Mod.cpp` | 1 |
| ST5 deferred rule keys: the rest (listed in the branch 1 status record's S5 section) | 14 |
| The geoscape's and basescape's surface sets (`BASEBITS.PCK`, `INTICON.PCK`, `SCANG.DAT`, the empty sets mods fill), refused by S5 | Lifted by branch 3 S7, which loads every set; their drawing is 7's and 8's |
| The battlescape's surfaces and surface sets and the `UNIBORD.PCK` fix-up, refused by S5 | Lifted by branch 3 S7; their drawing is S11 to S22's |
| ST9 warm start (runs in the cache) | 12 |
| ST9 a second large mod in the corpus | 14 |
| TD3 shared battle scenario builders | 3 |
| UI8 event delivery edge cases | 3 |
| The battlescape's options that branch 2 stores only (scrolling, speeds, previews, tooltips, night vision, fog of war, the accuracy display, `battleHairBleach`, `battleSmoothCamera`) | 3 |
| `traceAI`'s markers on the map, the debug keys of `BattlescapeState::handle` with its voxel and AI dumps, the warp (`Ctrl` + `W`) in debug mode | 11 |
| `BattlescapeState`'s keys for branch 4's windows: the briefing, the turn diary and hit log (`appendToHitLog`, not recorded by the port yet), the experience list, the melee damage preview, the soldiers' AI list (`SoldiersAIState`) | 4 |
| The sounds of the inventory: an item put down (`Mod::ITEM_DROP`, `Inventory.cpp`, `InventoryState.cpp`), a reload there (`Inventory.cpp:1084`) and by `btnReloadClick` (`BattlescapeState.cpp:1946`; `ItemReloadSound`, `BattleUnit.cpp:4139-4149`), priming there | 4 |
| `BattlescapeState`'s keys that move or load items (`btnReloadClick`, `ready*Grenade`, `readyFlare`, `readyScanner`, `readyMedikit`, `clearLeftHand`), which have no command yet | 4 |
| `BattlescapeState`'s personal light and custom marker keys, which have rules but no command | 3 |
| `BattlescapeState`'s unit response sounds and `btnSelectMusicTrackClick`; the battle's sound cues played, its looped ambient sound (`BattlescapeState.cpp:795-799`) and its random ones | 5 |
| The craft deployment preview's arrows and cells on the battle map (`Map::drawTerrain`), and its warp key (`Ctrl` + `W`, `BattlescapeState.cpp:3005`) | 8 |
| Accessibility (implementation plan deliverable) | 12 |
| The log warnings for a missing language key and a plural key read as singular (`Language::getString`), left out by branch 1's S6 and S7 | 2 (the user folder's log) |
| `ScreenApp.KeyWarnings` written to the log; the window's icon and caption and `Options::save` at exit | 2 (done in S2 and S3) |
| The options screen's language list (`RuntimeLanguage.GetList`, which has no caller yet and expects the file map's lower-case names) | 2 |
| `BriefingState`'s and `DebriefingState`'s music (`playMusic`), the interfaces' sound and music (`State::init`), the panic and berserk sounds | 5 |
| `BriefingState`'s cutscene (`playCutscene`), the deployment's over `DebriefingState`, the ending's in place of `BattleEndingScreen`; the main menu after the debriefing of a quick battle (`monthsPassed` -1), where none of the windows, the event and the save after the debriefing comes (`DebriefingState.cpp:877-880`; `BattleUiContext.ShowAfterDebriefing` does not ask) | 11 |
| The main menu's New Battle button and the intro after a change of master (`StartState`, `playIntro`) | 11 |
| A loaded campaign that has ended (`LoadGameState` opens `StatisticsState`) | 10 |
| The load list's original saves button (`ListLoadState`) | 13 |
| The main menu's update check and button (`MainMenuState`, `oxceUpdateCheck`), part of the updater strategy; the local check of the `standard` and `common` folders' versions beside it is branch 2's (S4) | 12 |
| `customInitialBase`: the first base without its template's facilities, built from `PlaceLiftState` on (`Base::load`, `NewGameState`, `BaseNameState`); branch 2 shows and stores the option | 8 |
| The audio page's values heard: volumes, formats, the sample played at a change (`OptionsAudioState`) | 5 |
| The button and popup sounds and the interfaces' sound and music on the screens that replace the 640x400 ones (they come with the widgets); the sounds of branch 5's S13 and S14 moved to the new windows | 7, 8, 9 |
| A UFO that was found without an alert (`noAlert`), clicked on the globe or in the list of several (`UfoDetectedState.cpp:50-66`, `MultipleTargetsState.cpp:133`): it gets its number (`STR_UFO`) and the window its `alertSound`, and a landed UFO without one its landing number (`STR_LANDING_SITE`). Both are changes of the campaign, so a command or another act of the host, not of the window (ADR 0057, "As built in S14") | 7 |
| The button of `SelectMusicTrackState` in `ExtendedGeoscapeLinksState`; until then only its key opens the window on the geoscape | 7 |
| A facility's `placeSound`: placed (`PlaceFacilityState.cpp:371`, `PlaceLiftState.cpp:154`, `PlaceStartFacilityState.cpp:74`) and left behind by a dismantled one (`DismantleFacilityState.cpp:164-171`); the craft deployment preview's and the memorial's `GMGEO` (`BattlescapeState.cpp:3647`, `SoldierMemorialState.cpp:146`) | 8 |
| Removing a base with its last access lift (`DismantleFacilityState.cpp:235-247`), a rule of the campaign as well as a window: a campaign command `RemoveCampaignBase` that takes the base out with what it holds (facilities, stores, staff, soldiers, crafts, transfers, projects) and settles whatever else names it or its crafts (`CampaignWorldBaseAttacks.RemoveBaseAndCrafts` does so for a base that is lost), beside `DismantleCampaignFacility`, which refuses the last lift until then ("Removing a base with its last access lift is not ported yet (Phase 8).") | 8 |
| A soldier who is not in full health is not put on a craft by the crew screen (`CraftSoldiersState::lstSoldiersClick`, `Soldier::hasFullHealth`), which `AssignSoldierToCraft` does not ask yet; and the equipment that he wears goes with him in every way on and off a craft (`MoveLayout`, [branch 6 S17](strategic-promotion-status.md)) | 8 |
| The base defense preview: clicking an access lift while other facilities stand opens the briefing and the map of a base defense, if a soldier is available (`BasescapeState.cpp:416-438`, `Base::getAvailableSoldiers(true, true)`, `SavedBattleGame` with its preview flag, `BriefingState(0, _base)`); no vehicles are deployed in it. The craft deployment preview has a row of its own, above | 8 |
| Moving a facility by Ctrl and a click with the debug password (`BasescapeState.cpp:408-412`, `PlaceFacilityState.cpp:156-192`), without a cost and with its own recalculation of the queue; it has no command yet | 11 |
| The sound of a sale (`SellState.cpp:1071`) | 9 |
| The articles' return to `GMGEO` (`ArticleState.cpp:235-264`) | 10 |
| The sound of videos and the music of slideshows through branch 5's service (`VideoState`, `SlideshowState.cpp:74`); the fades of the channels and of the music at a video's end (`VideoState.cpp:486-506`, AdLib's `func_fade`), which the service gets then; the quick battle's start, whose `GMGEO1` (`GeoscapeState.cpp:733`) S6 of branch 5 has with a new campaign's | 11 |
| The video page's filters and shaders applied (`OptionsVideoState`, stored from branch 2) | 12 |
| The licence texts go with everything that is published (`LICENSE.txt`, `LICENSE-LGPL-2.1.txt`, `NOTICE.md`), as NLayer, MeltySynth and the AdLib sources of branch 5 ask; no project, script or workflow copies them yet | 12 |
| `CampaignUiAssets`, the legacy screens' font and one-line strings, removed with the last of them (after branches 3, 7, 8 and 9) | 9 |
| `ScreenApp`: a late resize event handled after leaving fullscreen might overwrite the saved windowed size (read from the code, not reproduced): test it, and fix it if real | 2 (real, fixed in S3) |
| `LayerScreenClient` halves the motion's `DeltaX` and `DeltaY`, which `InterfaceAction` documents as window pixels (nothing reads them yet): settle the unit | 3 (the class went with S9; S10 settles the unit) |
| `LayerScreenClient` does not update `ScreenContext.CursorPosition`, which `TextList`'s Page Up and Down read on a screen with several scrollable lists | 3 (gone with S9: `ScreenApp` updates it) |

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

Each branch's S0 fills its slices; until then the scope here is the boundary.

### Branch 2 — Menus, saves and options

Reference: `src/Menu/` `StartState`, `MainMenuState`, `NewGameState`, `ListGamesState`, `ListLoadState`,
`ListSaveState`, `ConfirmLoadState`, `DeleteGameState`, `LoadGameState`, `SaveGameState`, `AbandonGameState`,
`ErrorMessageState`, `PauseState`, `Options*State` (eleven), `SetWindowedRootState`, `ModListState`,
`ModConfirmExtendedState`; `Options.cpp` (save, defaults, the user `mods` folder, the log); `src/Engine/ModInfo.cpp`.
Includes the new campaign's flow from the menu to the first base on the existing geoscape placement (branch 7
rebuilds the placement screens, branch 8 the start facilities), the language choice, the key binding page, the
host's set-options action with one options factory (BA4), and a restart when the mod list changes.

| Slice | Scope |
|---|---|
| S0 | This section, [ADR 0054](decisions/0054-menus-saves-and-options.md), the status record |
| S1 | The mod list and the user folder's `mods`: the `mods` sequence of `options.cfg` (`Options::load`, `save`), `ModActivationReconciler` brought to `Options::refreshMods` (masters after add-ons moved to the front, new masters inserted there, one active master in id order, the default master's choice, `_masterMod` from `-master`), `_setDefaultMods`, `updateMods`' checks (`ModConfirmExtendedState::isModNotValid`, which skips masters; "Incompatible mods are active") in place of `ModLoadPlanner`'s stricter ones, `getActiveMods`, the folders `setFolders` and `userSplitMasters` create; `InstallationPlanBuilder` given the user folder's mods and the saved activations, and the user folder before the data folder for the game's own files (`UFO`, `TFTD`, `common`; `mapExtResources`, `_gameIsInstalled`) (`Options.cpp`, `ModInfo.cpp`, `FileMap.cpp` `scanModDir` and `checkModsDependencies`) |
| S2 | The log and the command line: `openxcom.log` (`Options::init`, `Logger.h`, `CrossPlatform::log`) as a provider for `LoggingDiagnosticSink`, the levels of `verboseLogging`, the start-up lines, `Language::getString`'s warnings for a missing key and a plural key read as singular, `ScreenApp.KeyWarnings`; `Options::loadArgs`, `updateOptions` and `showHelp` (`-data`, `-user`, `-master`, `-continue`, `-load`, `-KEY VALUE` over the loaded options, written to `options.cfg` by the next save as in the reference) beside the port's own commands |
| S3 | The game on `ScreenApp`: the active legacy state (the geoscape's client on the application's stack: input, fixed step, cover, exit), the campaign's composition taken out of `CampaignSdlCommand` into a session the app can open and close, the host pumped by the loop, `--campaign-sdl` and the smoke run on `SdlScreenHost`, `SdlIndexedWindowHost` removed if unused; the window's icon and caption (`CrossPlatform::setWindowIcon`, `Game::Game`), `Options::save` at exit (the end of `Game::run`), the late resize after fullscreen tested and fixed if real |
| S4 | The start and the main menu: `StartState` (the content loaded on a worker, its stages, a failure's text, restart), the context's content set after it, the launch without a command and its data folder; `GoToMainMenuState`, `MainMenuState` (its title, `resize`, the check that `standard` and `common` are not older than 8.6.0 with its three messages (`getXcomRulesetInfo`, `dont-touch.me`, `isLowerThanRequiredVersion`), refusals for the buttons whose screens come later, Quit), `ErrorMessageState`; the menus' categories and images in the `screen-harness` fixture |
| S5 | The new campaign: `NewGameState` (difficulties, `startingDifficulty`; the ironman button refused until S8, which asks for the campaign's name), the service that creates and opens a campaign, `btnOkClick`'s cases for the first base: without a location on the existing placement, with one that the rules' starting base gives (`startingBase`'s `lon`, `lat` and `name`, which `RuntimeStartingBaseTemplate` and `CampaignFactory` drop today) only named when it has no name, or placed and named already, the globe centred on it; `AbandonGameState` and the return to the main menu (the session closed, the content kept); Esc in the geoscape opens `AbandonGameState` until S8's pause, and leaving a loaded ironman campaign, which saves it, is refused until S8 |
| S6 | The save catalogue, headless: `SavedGame::getList`, `getSaveInfo`, `sanitizeModName`, `_isCurrentGameType`, `CrossPlatform::getYamlSaveHeader` (the header only, bounded), `timeToString`, `sanitizeFilename`, the natural order of names; the file names by `SaveType` with the geoscape's and the battle's slots (`SaveGameState`'s constructors), rename and delete, the last save (`-continue`); `BattleSavePolicy` folded in |
| S7 | Loading: `ListGamesState` (sorting by `saveOrder`, the details, the right-click delete), `ListLoadState` with its mod check, `ConfirmLoadState`, `DeleteGameState`, `LoadGameState` (quick load, the errors, a battle's save), `-continue` and `-load` at start; the original saves' button and an ended campaign refused by name |
| S8 | Saving: `ListSaveState` (the name edited in the list, overwrite, rename), `SaveGameState` (every `SaveType`), `PauseState` from its two origins (the geoscape and the battle); the new callers: a new ironman campaign's name (`GeoscapeState::init` opens `ListSaveState`, without Cancel; `NewGameState`'s ironman button works from here), `GeoscapeState`'s quick, instant and load keys, the daily autosave of `time1Day` (`oxceGeoAutosaveFrequency`, `oxceGeoAutosaveSlots`, the ironman save in its place), leaving an ironman campaign (`SAVE_IRONMAN_END`), `BattlescapeState`'s keys and Esc, the battle's slots (`autosaveSlots`); the callers the port has, moved to the same path with a test each: the save after the monthly report, after a mission (`DebriefingState::btnOkClick`), at a battle's turn, and at an ironman campaign's end (by the geoscape's tick, the monthly report and a battle's video); the port's F5, F9 and Esc popups retired |
| S9 | The options' frame: the draft and the display's second set (`Options::backupDisplay`, `switchDisplay`), `OptionsBaseState` (tabs, tooltips, OK, Cancel, `restart` by origin), `OptionsDefaultsState` (`Options::resetDefault`), `OptionsConfirmState` (the 15 seconds), applying to `ScreenApp` live (window mode, scale, mouse capture, keys, language; the legacy clients follow in S13), the restart through `StartState`; tested in the harness only, as no menu opens it before its pages: the Options button stays refused in the main menu until S10 and in the pause menu until S11 |
| S10 | `OptionsVideoState` (resolutions, window modes, language list, the filters stored only, the geoscape's and the battlescape's scales, letterbox, the mouse capture acting at the click, the root position), `SetWindowedRootState`; the display modes from SDL (`Screen`'s `SDL_ListModes` counterpart), `RuntimeLanguage.GetList` with its first caller |
| S11 | The short pages: `OptionsAudioState` (stored; the volumes told to the app as the sliders move, heard from branch 5), `OptionsNoAudioState`, `OptionsGeoscapeState`, `OptionsBattlescapeState`, `OptionsFoldersState` (`CrossPlatform::openExplorer` on the port's folders) |
| S12 | The lists: `OptionsControlsState` (the key captured through `LegacyKeyCodes.ToLegacy`, the categories by owner, unbinding) and `OptionsAdvancedState` (flags and numbers with their ranges, the fixed options greyed, `lazyLoadResources`) |
| S13 | Options in the running game: one `BattleOptions` factory (BA4: `CampaignBattles.SetBattle`, `BattleStatePersistence`, `BattleGenerator`), the host's set-options action for the campaign (`CampaignState.Options`, init-only today, and `UserOptions`) and the battle, with its refusal before `options.cfg` is written and the session's and the battle's revisions moved by it, each tested; the geoscape's and the battle client's options, keys and language given anew after it: their strings (`CampaignUiAssets`) and their own `ScreenContext` (`LayerScreenClient.CreateContext`), which do not follow `ScreenApp`'s, with a test that changes the language from the pause menu in each |
| S14 | The mods: `ModListState` (master choice, activation, the arrows and the wheel moving rows, the `mods` folder, the restart), `ModConfirmExtendedState` |
| S15 | The full flow: menu, new campaign, save, options, abandon, load (a geoscape and a battle save), a mod switched and the restart, through the harness on the app's real composition with a public fixture, and the same in the smoke run over the private installation; the memory after a restart measured; the matrices' rows |
| S16 | Branch audit |

Each slice is about 1,200 changed lines of source and tests together, S15 about 700 (the estimates are in the [status
record](menus-saves-options-status.md#s0--planning-2026-12-19)). The main menu's and the pause menu's buttons exist
from the slice that ports their screen; a button whose target comes in a later slice is refused by the code
`menu.<target>-unsupported` with its owner, as the battle client's buttons are.

Acceptance: the app started without a command reaches the main menu on a UFO, a TFTD and a Rosigma installation; a
campaign starts from the menu, places its first base, is saved from the pause menu and by the quick and automatic
saves, abandoned, and loaded again from the list, from the geoscape and in a battle; an option changed in each page is
in `options.cfg`, applies at once where the reference applies it and survives a restart; a rebound key works on the
layer's screens and for the save and load keys; a mod switched on loads after the restart; a battle plays on with
changed options, or refuses them by name and leaves `options.cfg` as it was; a language chosen from the pause menu is
the geoscape's and the battle's at once; the screen inventory has branch 2's 27 states as ported; no client code names
the options, pause or save screens; the routine suite passes.

### Branch 3 — The battle map

Reference: `src/Battlescape/` `Map`, `Camera`, `UnitSprite`, `ItemSprite`, `Projectile`, `Explosion`, `Particle`,
`BattlescapeState` (the panel, the level and the camera keys, the wounded indicators, the walk modifiers), the
animation states (`UnitWalkBState`, `ProjectileFlyBState`, `ExplosionBState`, `MeleeAttackBState`, `PsiAttackBState`,
`UnitDieBState`, `UnitFallBState`, `UnitTurnBState`, `UnitPanicBState`; `InfoboxOKState` came with S16d); the presentation scripts
(`recolorUnitSprite`, `selectUnitSprite`, `recolorItemSprite`, `selectItemSprite`, `selectMoveSoundUnit`,
`vaporParticle*`), the transparency tables `Mod::loadExtraResources` builds from the battlescape palettes, the surfaces and sets
`Mod::loadBattlescapeResources` builds (except `TAC00.SCR`, loaded with the screens' surfaces since S16) and `modResources`' `UNIBORD.PCK` fix-up. ADR 0050: the map and item events, presentation payloads, the client presentation model and
sequencer, the battle sprite service; sound cues recorded for branch 5. [ADR 0055](decisions/0055-battle-map.md): what the
events and views carry, and the battle on the application's stack. Also the hand-off rows owned by 3.

| Slice | Scope |
|---|---|
| S0 | This section, [ADR 0055](decisions/0055-battle-map.md), the status record |
| S1 | Ground work: the shared battle builders as `BattleScenario` in `tests/Oxce.CompatibilityTests`, not `tests/Shared`, which `Oxce.UnitTests` compiles too (TD3: the arena and flat map of `BattleSightTests`, the builders of `BattleDamageTests` and `BattleStartTests` and those of `BattleMovementGroundworkTests` they call, their `using static` users moved); the battle's monotonic change counter in place of `Revision`'s pending flag for the "refused after it changed" guard and the skill scripts' write check (BA6); `ScriptTagTable` made by the application with the content and given to each campaign instead of `Shared` (BA8, ADR 0055: a write still survives a load) |
| S2 | The map and sight component (BA1): the map, its doors, `BattleFieldOfView`, `BattleLighting`, `BattleSight` and the tile bookkeeping moved out of `BattleState` into a runtime-owned class with a stated input and output; no behaviour change |
| S3 | The map's events: a part changed, a door opened or closed, smoke and fire changed, at `BattleDoors`, `BattleFire`, `BattleExplosions` and the turn's end (`TileEngine` `explode`, `detonate`, `unitOpensDoor`, `closeUfoDoors`; `Tile` `destroy`, `ignite`, `addSmoke`); what a side sees changed after a sight or light pass (`calculateFOV`, `calculateLighting`), with the audience rules (the view's own test of a discovered floor or part, for `TileIgnited` too) and `BattleEventFilterTests` |
| S3b | A battle that goes on while X-COM holds a mind-controlled alien: the aliens' turn is the AI's to play unless a unit that is on that side now has a human's controller (`BattlescapeGame::think`, `BattlescapeGame.cpp:230-268`; `BattleState.IsHumanSide`, `RunSideChanges`, `EndTurnRefusal`), the second player whose only alien is held, and ADR 0042's words on when a held unit comes back (`SavedBattleGame::endTurn`, `SavedBattleGame.cpp:1591-1620`; `BattleUnit::prepareNewTurn`); small, so with S4 |
| S4 | The items' events: an item placed, removed or landed (`dropItem`, `spawnNewItem`, corpses, spent clips, pick-up, throw, the body of a unit that wakes up), its shown values changed (ammunition, fuse); the delivery edge cases (UI8: battle events in a host's batch kept by `BattleSessionFeed`, the stamps' lifetime, `ISessionClient`'s thread contract) |
| S4b | The units' events: a unit spawned (`spawnNewUnit`, `convertUnit`, summoned units), an unconscious unit back on its feet (`reviveUnconsciousUnits` after a blast or hit, at a new turn and after a medikit), its shown values changed (ADR 0055: at each step, shot, hit and medikit, and at a new turn's recovery), the free turn of a reacting or panicking unit; the batch's cost measured on the private battles |
| S5 | Shot and throw payloads: the item rules' presentation fields in the runtime projection (`bulletSprite`, `bulletSpeed`, `vapor*`, `fireSound`, `explosionSpeed`, `hit*`, `melee*`, `psi*`), `UnitFired` and the throw with the projectile's look, each voxel's shadow height and the two flags of what an object covers (`Map::drawTerrain`'s `castedShade` and `isVoxelVisible`), `followProjectiles`, the fire sound (`ProjectileFlyBState.cpp:529-578`), the shotgun's other pellets (`:772-850`) and the realistic rolls (`Projectile.cpp:785`, `:990`); the obstacles of a shot or throw without a line of fire, in `UnitAttackStopped` and `BattleAimView` (`Tile::setObstacle` in `canTargetUnit`, `canTargetTile` and `validateThrow`; `BattleObstacle`) |
| S6 | The other payloads: explosions and hits (`ExplosionBState::init`, `explode`, `optValue`'s chain), melee and psi (`MeleeAttackBState`, `PsiAttackBState`), deaths (`UnitDieBState::playDeathSound`), falls, the walk's sound inputs (`UnitWalkBState::playMovementSound`), door and item-drop sounds; the armor rules' presentation fields (`spriteSheet`, faces and recolour, `moveSound`, `drawingRoutine`) |
| S7 | The battlescape's resources: `Mod::loadBattlescapeResources` (the sets of `UNITS` and `UFOGRAPH`, `SPICONS.DAT`, `CURSOR.PCK`, `SMOKE.PCK`, `HIT.PCK`, `X1.PCK`, `MEDIBITS.DAT`, `DETBLOB.DAT`, the projectile sets, `BLANKS.PCK`, the panel's surfaces; the stop for version 1.0 data, a `CHRYS.PCK` without frame 225, `Mod.cpp:5835-5840`) with the mods' `extraSprites`, `modResources`' `UNIBORD.PCK` fix-up, `battleHairBleach`, `createTransparencyLUT` and the `transparencyLUTs` rule; the battle sprite service in `Oxce.App` with the terrains' sprites |
| S8 | The presentation views and the client model: the tile (with an open UFO door's frame, which `TileDoorChanged` changes), unit and item views of ADR 0055, their queries, one test of a seen unit for views and events (`IsVisibleToPlayer`), the client's model set from a view and advanced by the events of S3 to S6, and the test that compares it with the next view over the arenas and the private battles |
| S9 | The battle on the application's stack: `BattleUiContext`'s screens on `ScreenApp`'s compositor over the geoscape's `LegacyLoopState`, the layer screens without `LayerScreenClient`, the 640x400 battle screens each in a `LegacyLoopState`, the battlescape's base resolution (`Display.UpdateBattlescapeScale`, `Screen::updateScale`), the end of the battle back to the geoscape; the smoke runs |
| S10 | `Camera` (`Camera.cpp` whole: the conversions, centring, the levels, `isOnScreen`, scrolling by edge, drag and keys with `battleScrollSpeed`, `battleEdgeScroll`, `battleDragScrollButton`, `battleDragScrollInvert`, `dragScrollTimeTolerance`, `dragScrollPixelTolerance`), the map widget's frame (`Map`'s constructor, `init`, `think`, `setSelectorPosition`, `mouseOver`), and the unit of `InterfaceAction`'s `DeltaX` and `DeltaY` |
| S11 | The terrain drawn (`Map::drawTerrain`): floors, walls, objects and top items in order, `getWallShade`, `reShade`, the tile animation, the obstacles' pulse and timer (`enableObstacles`, `resetObstacles`; S5's data), smoke and fire, the cursor's boxes, `showAllLayers`, the fog of war (`oxceFOW`, `oxceFOWColor`); its first measurement on Rosigma's 60x60x8 maps |
| S12 | The presentation scripts' runner (ADR 0055): the bindings scan at linking, the fields in S8's views, the seven kinds of program (`selectUnitSprite`, `recolorUnitSprite`, `selectItemSprite`, `recolorItemSprite`, `selectMoveSoundUnit`, `vaporParticleAmmo` and `vaporParticleWeapon`) with their defaults, the values the client answers (the held keys, night vision, brightness, the selected unit), the recolour tables; the corpus' programs all bound |
| S13 | `UnitSprite`, first part: `draw`, `selectUnit`, `selectItem`, `blitBody`, `blitItem`, the drawing routines 0 to 3, 10, 13 to 15 and 22, `sortRifles`; `ItemSprite` whole; `Map::drawUnit` of a unit that stands |
| S14 | `UnitSprite`, the other routines (4 to 9, 11, 12, 16 to 21), and moving units on the map: `Map::drawUnit`'s masks by direction, `calculateWalkingOffset`, `getTerrainLevel`; the wound, stun, burn and shock indicators, breathing |
| S15 | The cursor and the previews: `Map`'s cursor types, the accuracy text (classic, realistic with its display cases, `Map.cpp:1691-1705`, Alt's damage and psi), `oxceShowAccuracyOnCrosshair`, `oxceDisableInfoOnThrowCursor`, the path preview (`battleNewPreviewPath`), waypoints, the selection arrow, the motion-scanner arrows with their query and the turn a scanner showed a unit (`setScannedTurn`, `ScannerView.cpp:69`, not recorded by the port yet; ADR 0055) |
| S16 | `BattlescapeState`'s panel: its interface elements, buttons and images, `updateSoldierInfo` (bars, ranks, avatar, hands, `drawHandsItems`), the reserve buttons (`TFTDReserve`), the special, psi, launch and skills buttons, tooltips (`battleTooltips`), `WarningMessage`, the enviro effects' palettes, `resize`; in the harness only (the AI's progress bar went to S22) |
| S17 | `BattlescapeState` takes the game over: `mapOver`, `mapPress`, `mapClick`, `BattlescapeGame::primaryAction` and `secondaryAction` as commands, the buttons (`oxceSwapDontReselectActions`) and the bound keys (`BattlescapeState::handle`), the mouse's thumb buttons for the next and previous soldier (`oxceThumbButtons`), the next unit selected and the autosave at the screen's start (`init`), the aiming menus, the screens it opens, the turn's flow of `BattlescapeClient`; the batch's events applied to the model one a tick; the legacy client left to its tests |
| S17b | The rest of `BattlescapeState`'s play: run, strafe and sneak (`WalkUnit.Move`) and the turret's turn, the path's preview by click (`battleNewPreviewPath`), the names or callsigns by a right click on the unit's numbers (`btnStatsClick`, `setNameDisplay`: a new command and its event), the fatal wounds infobox (`Ctrl` + `F`), `battleConfirmFireMode`, the touch buttons' toggling (`oxceBattleTouchButtonsEnabled`) |
| S18 | The rest of the screen: visible, wounded and passing-out unit buttons (`oxceShowBurningAsWounded`), night vision and brightness with the saved `toggleNightVision` and `toggleBrightness` (`Map::persistToggles`), `oxceAutoNightVisionThreshold`, `oxceNightVisionColor`, the personal light's toggle as a command, the custom marker (`Alt` + `C`), the zero time units, single-layer and quick-speed keys, the debug vision mode (`Ctrl` + `End`, `toggleDebugVisionMode`), the palettes' reset (`Ctrl` + `Home`) |
| S18b | The walk step by step (ADR 0055, "A walk is cancelled between its steps"): the walk command with a planned route and a step limit (`Pathfinding`'s path, `UnitWalkBState::think`, `cancel`), the route told to its player, falls and reactions resolved in their step, and the test that a walk in steps equals the whole walk (state, events, random draws) over the arenas; the rules only |
| S19 | The sequencer and the units' steps: a batch played in frame time over the client's model, `UnitWalkBState`, `UnitTurnBState`, `UnitFallBState`, kneeling and doors, `battleXcomSpeed`, `battleAlienSpeed`, off-screen steps at once, skipping; a player's walk sent a step at a time with the next one asked for when the last one's animation ends, and the right click that cancels it (`BattlescapeState::mapClick`, `BattlescapeGame::cancelCurrentAction`, `UnitWalkBState::cancel`; S18b); what a turn, kneel, door or step showed follows its event and is drawn with its animation (ADR 0055) |
| S20 | Projectiles: `ProjectileFlyBState` as steps, `Projectile::move`, `getPosition`, `skipTrajectory`, thrown items and their shadow, `battleFireSpeed`, `battleThrownSpeed`, `Map::drawTerrain`'s bullet drawing and camera (`battleSmoothCamera`, which only projectiles read, `Map.cpp:136`, `:2600`; not followed with Alt held or `followProjectiles: false`, `ProjectileFlyBState.cpp:412-417`, `:617`), `addVaporCloud` and `Particle` |
| S21 | Explosions and attacks: `Explosion`, `ExplosionBState`, `MeleeAttackBState`, `PsiAttackBState`, `UnitDieBState`, `UnitPanicBState`, the flash of a big blast, the camera on an explosion only when it follows the shot (`ExplosionBState.cpp:261`, `:354`) and restored after a shot, sound cues recorded with every step (the reference turns the flash off, so there is none) |
| S21b | The sounds that no event has yet: a medikit's, a mind probe's, priming's and unpriming's, `aggroSound` |
| S22 | The other side's turn: the hidden movement message (`Map::draw`'s conditions, `BattlescapeMessage`, `refreshAIProgress`, `oxceDisableThinkingProgressBar`), the camera on what the player sees, a whole AI turn played, ended or skipped by input, the infoboxes of a turn at their step |
| S23 | The end of the old client: `BattlescapeClient`, `BattleReplay` and their drawing removed with their tests moved, every battlescape option of branch 2's hand-over applied or given an owner, `--sdl-menu-smoke` through a battle's turn, the frame's cost on Rosigma measured and brought into budget, the acceptance below, the matrices' rows; `battle.cancel-walk-unsupported` removed, with a note in the records that list it as permanent (`phase-7-status.md`, `phase-7-plan.md`, `battle-turns-ai-status.md`, ADR 0042) that S18b and S19 ported it |
| S24 | Branch audit, in twelve parts (A to L) over the slices and the branch as a whole, and the reviews of its fixes |

Each slice is about 1,200 changed lines of source and tests together (the estimates are in the [status
record](battle-map-status.md#s0--planning-2026-12-22)). S2 and S23 move or delete more lines than they write. The game
keeps `BattlescapeClient` until S17; from S17 the events move the drawn battle one a tick, and S19 to S21 give each its
animation. The 640x400 item, inventory and debriefing screens stay until branch 4, opened over the new screen.

Acceptance: a UFO, a TFTD and a Rosigma battle is drawn from the installation's own sprites, played for two turns with
walking, shooting, throwing, a blast that opens a wall, a death and an aliens' turn, and saved; after every batch of the
private battles the client's model equals the next view; the presentation scripts of the corpus run without an unbound
name; no event or view names a tile, unit or item its viewer does not know, but for the motion-scanner marks, which have
no unit ID (ADR 0055); the battlescape's options from branch 2 act
at once; the frame at the battlescape's scale stays within a sixtieth of a second on Rosigma's 60x60x8 maps (Release)
or the difference is recorded with its reason; the screen inventory has branch 3's states as ported; a right
click stops a walking unit at the next tile and keeps its time units, and an X-COM turn that ends with a mind-controlled
alien held is followed by the aliens' and X-COM's next; no client code refuses
the wounded indicators or a cancelled walk; the routine suite passes.

### Branch 4 — Battle screens and inventory

Reference: `InventoryState` and `Inventory`, `InventoryLoadState`, `InventorySaveState`, `InventoryPersonalState`,
`AlienInventoryState`, `ExtendedInventoryLinksState`, `ExtendedBattlescapeLinksState`, `UnitInfoState`,
`MiniMapState`, `ActionMenuState`, `PrimeGrenadeState`, `MedikitState`, `ScannerState`, `SkillMenuState`,
`BriefingLightState`, `AliensCrashState`, `CannotReequipState`, `DebriefingState`, `PromotionsState`,
`CommendationState`, `CommendationLateState`, `NoExperienceState`, `ExperienceOverviewState`, `TurnDiaryState`,
`SoldiersAIState` for the battle's units. Gameplay: the inventory's five flows and global layouts, the open and close
commands (BA5), `battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`, `autoCombat`; the hand-off rows owned by 4.
The decisions are in [ADR 0056](decisions/0056-battle-screens-and-inventory.md).

| Slice | Scope |
|---|---|
| S0 | This section, [ADR 0056](decisions/0056-battle-screens-and-inventory.md), the status record |
| S1 | Ground work: the inventory component (BA1): the moves, the ammunition, the layout's save and the close's settling (`BattleInventory.cs`, `BattleInventoryAmmo.cs`, `CloseInventory` in `BattleFirstTurn.cs`) moved out of `BattleState` into a class of the runtime, as S2 of branch 3 did with the map; the campaign's battle forwards (`CampaignBattles`: 29 of its 35 commands) made from the runtime's registry, while the queries stay typed methods, those that run rules over one forward (`ReadBattle`); `StartBattle`, `BeginBriefing`, `ConfirmBriefing`, `StartFirstTurn`, `FinishBattle` and `EndTurn` keep the campaign's handlers; no behaviour change, except that a failure in `CheckInventoryMove` faults the battle |
| S2 | The open and close commands (BA5, ADR 0056; `InventoryState`'s constructor and destructor, `btnInventoryClick`'s `cancelAllActions`), with the commands that keep it open (ADR 0056), used by the present 640x400 screen until S7b; the battle keys that move or load items as commands with their keys bound: `btnReloadClick` with `BattleUnit::reloadAmmo` and the reload's sound (`ItemReloadSound`, `BattlescapeState.cpp:1946`), `readyItem` with `takeItem`, `putItem` and `primeItem` (`keyReady*`), `clearLeftHand` (`keyClearLeftHand`). The ready keys and `clearLeftHand` make no sound and never drop: `putItem`'s last try, the ground, always fails (`fitItemToInventory`, `BattleUnit.cpp:3246`), so without room or time units the hand stays full with `STR_NOT_ENOUGH_TIME_UNITS` |
| S3 | The three options' rules: `battleInstantGrenade` (`BattleItem::fuseThrowEvent`), `weaponSelfDestruction` (`UnitDieBState::convertUnitToCorpse`), `instantPrime` (`RuleItem::getFuseTimerType` with every reader, the client's prime menu too); `BattleOptions.UnportedFixed` and `battle.fixed-option-unsupported` removed. The hit log's event: each hit's size (`TileEngine::hitUnit`; null for a hit without an attacker) and the reaction fire's begin (`TileEngine.cpp:3330`), each with its audience (ADR 0056) and `BattleEventFilterTests`: an unseen attacker, no attacker, an unseen reactor, a unit hit that its attacker's side does not see (its ID, health and burn blanked, the size told), a side that is not part of the fight |
| S4 | The inventory's flows, headless, first part: `onClearInventory` (`TileEngine::itemDropInventory`), `onAutoequip` (`BattlescapeGenerator::autoEquip` for one unit with `overrideEquipmentLayout`, out of `XcomCargo`), `_createInventoryTemplate` and `_applyInventoryTemplate` with a layout that travels in the command and its checks (ADR 0056: the count, the names, the ground as a section, whether an item is a fixed one, no fuse below -1), each with a test that nothing changed, while an item where it may not be and ammunition for another slot are left on the ground and told, and a copied layout with a pre-primed grenade of a fixed fuse that is taken; `edtSoldierChange` (the rename); all but the rename refused in a running battle; their refusals removed |
| S5 | The flows, second part: the campaign's global layouts (save, load, name, armor; `saveGlobalLayout`, `loadGlobalLayout`), in a running battle only the save of a global layout; the save keys `globalEquipmentLayout*`, all fifty whatever `oxceMaxEquipmentLayoutTemplates` says, `SavedGame::loadTemplates` from the starting base's `globalTemplates` (the craft loadouts in it keep their warning), the personal layout (`btnCreatePersonalTemplateClick`, `btnApplyPersonalTemplateClick`, `includePrimeStateInSavedLayout`, `oxcePersonalLayoutIncludingArmor` for the saved armor); `UseInventoryFeature`'s refused values gone; the saves matrix' row |
| S6 | The `Inventory` widget drawn: the query's fields it needs (costs from section to section, weight, names, quantities), `drawGrid`, `drawGridLabels` (`oxceDisableInventoryTuCost`), `drawItems` with the item scripts, stack numbers, the fuse, corpse and wound indicators, `drawSelectedItem`; the ground: `arrangeGround`, `canBeStacked`, the pages, `isInSearchString`; `BIGOBS.PCK` by `BattleSprites` |
| S7 | The widget played: `Inventory::mouseClick` (pick up, drop, loading, the quick swap, Ctrl with `oxceSmartCtrlEquip`, Shift, the right click's priming with `PrimeGrenadeState` in its inventory form, `Inventory.cpp:1161`), `quickDrop`, `unload` (`oxceInventoryUnloadFixedWeapons`), its warnings and sounds |
| S7b | `InventoryState`, first part: the state with its paperdoll (the unit's look from `BattleUnitInfo.Soldier`, for a unit that is no soldier `BattleUnitView.Look`), the previous and next unit, `updateStats`, OK, unload, ground and rank buttons (the rank button names `UnitStatsCode` until S10), before the mission and in the battle; it replaces `BattleInventoryScreen`, which goes with its tests moved |
| S8 | `InventoryState`, second part: the copied template's buttons and keys (`keyInvCreateTemplate`, `keyInvApplyTemplate`, `keyInvClear`, `keyInvAutoEquip`), the name's edit, the quick search, `invMouseOver` with the item's name, ammunition and medikit texts, `calculateCurrentDamageTooltip`, `showMoreStatsInInventoryView`, the button tooltips, `oxceInventoryShowUnitSlot`, `oxceInventorySplitScrollButton`, `oxceInventoryDropItemOverPaperdoll` |
| S9 | `InventoryLoadState`, `InventorySaveState`, `InventoryPersonalState`, the number keys of the global layouts (`btnGlobalEquipmentLayoutClick`, `handle`), all by `oxceMaxEquipmentLayoutTemplates` with its fallback (`Mod.cpp:2483`; the option is not in branch 3's table), `keyInventorySave`, `keyInventoryLoad`, `keyInv*PersonalEquipment`; `ExtendedInventoryLinksState` without a base (`oxceLinks`, `oxceFatFingerLinks`, `oxceLinksDisableTextEdit`); what needs a base stays hidden (branch 8), Ufopaedia, diary and notes answer with their owner's code |
| S10 | `UnitInfoState`: a unit's own stats from the panel (`btnStatsClick`, `keyBattleStats`) and from the inventory with the previous and next unit, and a mind probe's from `MindProbed`; the query's fields it needs (`BattleUnitInfo` has the panel's), the bars and armor values; `maximizeInfoScreens`; `BattleMindProbeScreen` goes |
| S11 | `AlienInventoryState` and `AlienInventory` (the middle click on a unit, `BattlescapeState.cpp:1125-1137`; `oxceDisableAlienInventory`) with their query, for a unit the side sees now; the hand weapons' numbers under `debug` are branch 11's |
| S12 | `MedikitState` with `MedikitView`, `ScannerState` with `ScannerView`, in place of the 640x400 ones: the body parts, the wound list, the three buttons and their messages, the end of an empty kit; the scanner's animated blobs and arrows |
| S13 | `MiniMapState` and `MiniMapView` (`keyBattleMap`, the panel's button): the tiles, units and items from the client's model (the units' `getMiniMapSpriteIndex`, `hiddenOnMinimap`, primed items in red, the bug hunt), the levels, the wheel, the click and drag that move the map's camera, `maximizeInfoScreens` |
| S14 | The windows of the battlescape's keys: the client's hit log (`HitLog`, its lines from the client's own events and S3's by ADR 0056's rules, the weapon's line again when X-COM shoots on after another faction's line included), its infobox (`Ctrl` + `H`) and `TurnDiaryState` (`Ctrl` + `Alt` + `H`; `oxceDisableHitLog`), the experience infobox (`Ctrl` + `E`), `NoExperienceState` (`Ctrl` + `Alt` + `E`) and `ExperienceOverviewState` (`Ctrl` + `Shift` + `E`) with their query, the melee damage preview (`Ctrl` + `M`, `getMeleeDamagePreview`) with its query |
| S15 | `ExtendedBattlescapeLinksState` (its buttons act through the screen's own; notes, music and the debug button by their owners' codes, `oxceReplaceNotesLink`), the briefing again (`Ctrl` + `B`, `BattlescapeState.cpp:2752`: `BriefingState` with `infoOnly`); `AliensCrashState` in place of the present screen; `BriefingLightState`, in the harness only (its opener is branch 7's) |
| S16 | `DebriefingState` over `MissionDebriefReport`: the pages and `applyVisibility`, the score and recovery lists, the soldiers' stats, the tooltips, the rating, the end's keys; Sell and Transfer by branch 9's codes; `BattleDebriefingScreen` goes, with `BattleEndingScreen` where it only stood before it |
| S17 | What follows the debriefing's OK (`btnOkClick`): `PromotionsState`, `CommendationState` (the monthly report opens it in branch 7), `CommendationLateState` with what its report needs beside the soldiers' IDs, `CannotReequipState`, in the reference's order; `BattleAfterScreen` keeps the stores, containment and event windows (9, 7) |
| S18 | `autoCombat`'s rules (ADR 0056): the slot's switch, its command with the value, the event that tells the slot of its changes, the host's option change that leaves the switches alone, and its options (`autoCombatEachCombat`, `autoCombatEachTurn`, `autoCombatControlPerUnit`, `autoCombatDefaultHWP`, `autoCombatDefaultMindControl`, `autoCombatDefaultRemain`), the units' flags, one think and action a command for the client's selected unit or none (`BattlescapeGame::think`, `handleAI`), the next selection in its answer, a refusal for a unit the AI does not play, the turn's end only when no unit at all can be selected, `aiCheatMode` 0 for X-COM's side, the AI for units of X-COM's side (`AIModule.cpp:3225` and the other readers of `isAIControlled`); `battle.auto-combat-unsupported` removed; headless, over the arenas, with tests of a mixed squad (flags on and off) and of the switch at a new turn, a battle's start and a load |
| S19 | `autoCombat` played: the client's loop between the animations, which waits at a unit the AI does not play and goes on when one it plays is selected; its option written at every change of the switch, by the key or by the rules, with a test over a new turn and a load; the option changed in the options screen during a battle, which sends the switch's command; the toggle key (`Ctrl` + `keyToggleAutoPlay`), `SoldiersAIState` for the battle's units (`keyAIList`; branch 8 adds the soldiers' and craft's lists), the cursor and buttons meanwhile, whole turns on the private battles |
| S20 | The end of the 640x400 battle screens but `BattleAfterScreen` (`BattleUiContext`'s use of them, `BattleScreens`' info screens); `BattleScreenBase` stays for `BattleAfterScreen` until branches 7 and 9, and for `BattleEndingScreen` until branch 11; every option of [branch 3's table](battle-map-status.md#s23--the-end-of-the-old-client-2026-12-25) for branch 4 applied, and `oxceMaxEquipmentLayoutTemplates`, which it lacks; the acceptance below; the matrices, the screen inventory, the smoke run |
| S21 | Branch audit: every slice and the branch as a whole, and the reviews of its fixes |

Each slice is about 1,200 changed lines of source and tests together (the estimates are in the [status
record](battle-screens-inventory-status.md#s0--planning-2026-12-26)). `ActionMenuState`, `PrimeGrenadeState` and `SkillMenuState` came
with branches 1 and 3, `battleConfirmFireMode` with branch 3's S17b.

Acceptance: a soldier of a UFO, a TFTD and a Rosigma battle is equipped before the mission by hand, by a copied template, a
global and a personal layout and the automatic equipment, and the layouts are the same after a save and a load; in the
battle the inventory costs what its labels say and the item light and the falls come at its close; every key and button of
the battlescape opens its window or names its later branch; a private battle is won, and debriefed on the reference's
screens to the geoscape; the same battles are played for two turns by `autoCombat`, stopped and taken over between
two actions; no view or event of this branch tells of a unit or item its viewer's side does not know; a layout from a client
that is too long, names unknown things or the ground, says wrongly whether an item is a fixed one, or has a fuse below -1 is refused
before any change, and what may not be where it says is left on the ground and told; the screen inventory has branch 4's states as ported; no client code refuses what the hand-off table gives branch 4; the routine suite passes.

### Branch 5 — Game audio

Reference: `src/Engine/` `Sound`, `SoundSet`, `Music`, `AdlibMusic`, `Adlib/` (`fmopl`, `adlplayer`), `GMCat`,
`Game.cpp` (the audio set-up), `Mod.cpp` (sounds, music lookup), `src/Geoscape/SelectMusicTrackState`, the sound
calls of the screens and the battle. The hand-off rows owned by 5. The decisions are in [ADR 0052](decisions/0052-game-audio.md),
[ADR 0007](decisions/0007-music-decoding-and-synthesis.md) and, for this branch's own, [ADR
0057](decisions/0057-game-audio-playback.md); packages are reviewed in the slices that add them.

| Slice | Scope |
|---|---|
| S0 | This section, [ADR 0057](decisions/0057-game-audio-playback.md), the status record |
| S1 | The sound sets, headless: `Mod::loadVanillaResources`' sounds (`Mod.cpp:5620-5715`: `GEO.CAT`, `BATTLE.CAT`, `BATTLE2.CAT`, `SAMPLE3.CAT`, `INTRO.CAT`; `preferredSound` first, then the Windows and the DOS files; `soundDefs` by `SoundSet::loadCatByIndex` with their consecutive indices) with the format found (`Options::currentSound`), `extraSounds` over them (`ExtraSounds::loadSoundSet`, `loadSound`), `Mod::getSound`, `getSoundByDepth` with the rule `disableUnderwaterSounds`, the sound constants (`Mod.cpp:2701-2711`: `BUTTON_PRESS`, `WINDOW_POPUP`, `ufoFire`, `ufoHit`, `ufoCrash`, `ufoExplode`, `interceptorHit`, `interceptorExplode`) and the interfaces' `sound` resolved; a sound decoded when first asked for, in a cache bounded by bytes, from CAT and WAV; another format is a diagnostic until S4, S4b and S5 |
| S2 | The service in the app (ADR 0057): the device (`Game::initAudio`) or `NullAudioOutput` with `Mute` and `OptionsNoAudioState`, the reopening at a restart (`StartState::init`, its sound lines), `Game::setVolume` from `ScreenApp.VolumesChanged`, `backgroundMute`, `StereoSound`, the buses by the reference's channels (`Sound::play`, `loop`, `stopLoop`, `stop`; the third interface sound), the cue log; the button press (`TextButton::soundPress`), the popup (`Window::popup`) and the sound of `State::init` (`State.cpp:285-329`, once per state, the windows muted); the audio page's samples at a slider's release (`UFO_FIRE` for the sound volume) and its current sound format |
| S3 | Streamed voices in the mixer: the source contract, the worker that decodes ahead, loops without a gap, pause and stop, silence at an empty buffer; streamed WAV as the first source; limits and damaged files |
| S4 | The reviews of NVorbis, which does not pass, and of NLayer, whose decoder of frames does (ADR 0057); MP3 for streams and for sounds, with `NOTICE.md`; limits and damaged files |
| S4b | The owned OGG Vorbis decoder, for streams and for sounds: the pages with their checksums and the packets of one stream; the three headers with bounds on every size before anything is allocated; codebooks, floors 0 and 1, residues 0 to 2, the coupling of channels, the inverse MDCT with its windows; the length by the last page's position; a loop without a gap; limits, cut, damaged and hostile files (a header that ends early above all); the corpus' 1,947 files. |
| S5 | The owned FLAC decoder, for streams and for sounds; limits and damaged files |
| S6 | The music: the lookup (`Mod.cpp:6101-6160`, `loadMusic` `:6429-6493`, ADR 0057) over the files, `preferredMusic`, the way on after a failure, `playMusic` with `getRandomMusic`, `musicAlwaysLoop` and the tracks that play once (`:930-1013`); the callers outside the battle: the interfaces' `music` (`State::init`), the geoscape's `GMGEO` and `GMINTER` (`GeoscapeState.cpp:737-742`, `:1043`, `:1360`; `GMGEO1` before the first base, `:733`) and `GMLOSE` on the present client, the event's music, `BriefingState::init`, `DebriefingState.cpp:807-814` (`goodDebriefingMusic`, `badDebriefingMusic`); the page's current music format |
| S7 | The battle heard: `BattleUiContext.PlaySound`'s cues by depth and angle (`Map::getSoundAngle`); its music (`BattlescapeState.cpp:702-718`, `:822-835`, `oxcePlayBriefingMusicDuringEquipment`, `SavedBattleGame::getMusic`); the terrain's ambience looped with its volume (`:793-797`), started only when nothing plays on its channel, and stopped at the battle's end, a load and an abandon (`:3546`, `LoadGameState.cpp:110`, `AbandonGameState.cpp:110`); the random one (`Map.cpp:2310-2320`, `SavedBattleGame.cpp:3117-3134`), which replaces what plays there, the loop included, until the next `BattlescapeState::init` starts the loop again (ADR 0057; no corpus rule has one, so a made-up terrain tests it); these facts told by the host's view |
| S8 | AdLib, the chip's state: `fmopl.cpp` as the YM3812 (tables, registers, key on and off, envelopes and phases, timers, reset; not the Y8950 parts), with a reference capture of the slots' state after register writes |
| S9 | AdLib, the chip's output: the channels, the rhythm and `YM3812UpdateOne`, with a reference capture of the output's envelope; `AdlibMusic.cpp` as a source (two chips, left and right, the tick of 629 frames), driven by a test's register writes until S10; it stands still while the music volume is 0 and goes on from the same place (`AdlibMusic::player`, ADR 0057) |
| S10 | AdLib, the player: `adlplayer.cpp` on S9's source; the track's `normalization` as the player's master volume (`func_set_music_volume(127 * _volume)`, which goes into the attenuation of each note and is no gain on the samples); the track's own loop opcode and end (`:597-600`, `:681-685`, `func_play_tick`), the loop count ignored, also for `GMSTORY`, `GMWIN` and `GMLOSE`, and the restart by `musicAlwaysLoop` (ADR 0057); `ADLIB.CAT` and `AINTRO.CAT` in the lookup with `audioBitDepth`; a capture of the events |
| S11 | MIDI: the review of MeltySynth, a source over it, the review of the sound fonts (ADR 0057; the port ships none, decided 2026-12-29), the player's own file in the settings (`portSoundFont`), `.mid` files and `GM.CAT` by `GmCatMusicCodec` in the lookup; tests with a tiny font made in the test |
| S11b | The operating system's instruments as the default of `portSoundFont` (ADR 0057, decided 2026-12-29): an installed SF2 on Linux; the DLS file of Windows and macOS converted in memory, never shipped or copied; what S11 built for a shipped font removed (`assets/SoundFonts`, `OxceSoundFont`, the entry "Standard" and its texts); the instructions for players, which recommend GeneralUser GS. After S12, together with S12b if the size allows |
| S12 | The unit responses: the rules (`enableUnitResponseSounds`, `unitResponseSounds`, `unitResponseSoundsFrequency`, the units', soldiers' and armors' lists), the lists resolved by the host for own units (`BattleUnit::prepareUnitResponseSounds`, `BattleUnit.cpp:313-390`: a soldier's name first, with its stat string, which ends the search for all four lists; a unit that is no soldier has no name there), `BattlescapeGame::playUnitResponseSound` (`:3384-3428`) at its four callers, Ctrl and X (`BattlescapeState.cpp:2885-2891`); the panic and berserk sounds chosen by the host on `UnitPanicked` (`BattlescapeGame.cpp:1577-1615`; ADR 0057 amends ADR 0042 here, whose entry is then brought up to date) |
| S12b | The volume of the battle's ambience as an option of the port's own on the audio page, moved by S17 (decided by the maintainer on 2026-12-29): a factor on the reference's level, for the looped and the random ambience, heard at once; the default changes nothing, and no mod can set it |
| S13 | The geoscape's fights heard on the present client: the rules' sounds (`startDogfightSound`; the raw ones of UFOs, craft weapons and facilities resolved), the dogfight's facts at the places of `DogfightState.cpp` (`:765`, `:1204`, `:1306`, `:1378`, `:1595`, `:1705`, `:1714`, `:1876`, `:1915-1919`) and the base defence's (`BaseDefenseState.cpp:310`, `:375`, `:398`) |
| S14 | The geoscape's windows heard on the present client: a deployment's `alertSound`, `selectBaseSound` and the crafts' `selectSound` and `takeoffSound`, the last three chosen by the client (ADR 0057); the alerts (`UfoDetectedState`, `MissionDetectedState`, `BaseDestroyedState`, `GeoscapeState.cpp:1678`), `GeoscapeCraftState` and `InterceptState`, whose `selectSound` and `selectBaseSound` are heard only after a click on the globe (`useCustomSound`, `MultipleTargetsState.cpp:125-129`; every other caller passes false), `ConfirmDestinationState.cpp:386-388`; `SelectMusicTrackState` from the battlescape (`keySelectMusicTrack`, the extended links' button) and the geoscape, where a chosen track always loops and leaves `_playingMusic` (ADR 0057), `BattlescapeState.MusicTrackCode` gone |
| S15 | The acceptance below: every sound and music rule of the private corpus looked up and opened, the unattended runs with the cue log, a sound and a track on the dummy device in the packaged smoke, the callback's cost and allocations measured, the matrices, the options' table, the screen inventory |
| S16 | Branch audit: every slice and the branch as a whole, and the reviews of its fixes |
| S17 | Asked for by the maintainer on 2026-12-31, after the audit: an option, off by default and no mod's to set, by which files play at the speed that SDL 1.2 gives them (`portOriginalSampleSpeed`, ADR 0057), with a capture of the reference's DLL; a fourth list of the advanced options for the port's own options, to which all of them move (ADR 0046), so that the audio page is the reference's again |

Each slice is planned at no more than about 1,200 changed lines of source and tests together; the estimates, and where the fullest slices may be
cut, are in the [status record](game-audio-status.md#s0--planning-2026-12-28).

Acceptance: a UFO, a TFTD and a Rosigma campaign played from the main menu through a dogfight and a battle to the debriefing leave in the cue log the
sounds and the tracks that the reference plays at the same places; UFO's music plays from `ADLIB.CAT` and, with the system's instruments or a sound font, from `GM.CAT`, TFTD's with
one of these, 40k's and Rosigma's from their files; every sound and music rule of the private corpus opens or is a named diagnostic; the volumes, `backgroundMute` and
the chosen track act at once; a cut or damaged file of each format is a diagnostic and never stops the game; without a device the game plays on muted, with the same cue log; the device's
callback neither allocates nor waits for a decoder; no view or event of this branch tells of a unit its viewer's side does not know, but for the panic message with its sound (ADRs 0042 and 0057); `SelectMusicTrackState` is ported in the screen
inventory; no client code refuses what the hand-off table gives branch 5; the routine suite passes.

### Branch 6 — Strategic promotion

Reference: `src/Geoscape/GeoscapeState.cpp` (`time5Seconds` to `time1Month`, `ufoHuntingAndEscorting`, `baseHunting`,
`processMissionSite`, `ufoDetection`, `determineAlienMissions`), `src/Savegame/` `AlienMission`, `Ufo`, `MovingTarget`,
`Target`, `Production`, `ResearchProject`, `Soldier`, `Base`, `src/Mod/` `RuleManufacture`, `RuleManufactureShortcut`,
`UfoTrajectory`, `src/Basescape/SoldierTransformationState`. ADR 0048 part 2, at a lower level: every tick of ten minutes and
longer runs on a shadow, and a five-second tick when a test finds an event due in it; the forecasts are deleted with their
work-limit sentences; ADR 0035 amended. Then the
hand-off rows owned by 6. The decisions are in [ADR 0048](decisions/0048-forecast-budgets-and-promotion.md) and, for
this branch's own, [ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md). S0 to S3 were built for the half hour as the
level; the maintainer left the level to the branch, and S3b planned the rest anew from S4 on (the old numbers are in the
[status record](strategic-promotion-status.md#s3b--replanning-2026-12-31)).

| Slice | Scope |
|---|---|
| S0 | This section, [ADR 0058](decisions/0058-longer-ticks-on-a-shadow.md), the status record |
| S1 | The measurement ADR 0048 asks for: a test switch for the level from which ticks are promoted (half hour, ten minutes, five seconds), the staged saves' days measured as today and from the half hour, and from ten minutes for the proposal alone (`PrivateStrategicOneDayTests`); a promoted tick's copy, handlers and adoption in `CampaignTimeProfile`; the copy made cheaper as far as ADR 0058's goal needs (`CampaignState.CreateShadow`, `AdoptFrom`), first by an operation with which each capability takes its state over from the shadow's in place of `Restore` and `Transient`, which changes the count of restores that `StrategicPromotionTests` asserts; the goal in `docs/performance-targets.md`, the numbers in `docs/performance-baselines.md` |
| S2 | Every half-hour and longer tick promoted, the level one constant (`CampaignTimeDispatcher.Advance`, `CampaignState.TimeEffects`): the real campaign checks only what holds the clock; the shadow runs the longer levels, then the short check once on the state they leave, then the short levels; the old preflight and its rechecks after the month and an event's payload still run on the shadow, budgets lifted; a mark from the real campaign's orders 110 to 125 ignored; the snapshot comparison of a new shadow moved into the promotion (`Promote`), for the first shadows of a campaign in ordinary runs and for all in the staged mode; the switch's level "none", which runs the same steps on the real campaign with marks ignored and budgets lifted; `AssertTimePromoted` and the promotion tests; `PrivateStrategicOneDayTests` no longer asks that every save meets a budget, as only a direct short tick can: the headroom is recorded where one is met, and a fixture's marked ten-minute tick holds the mark and its promotion; the order of the levels checked against `GeoscapeState::timeAdvance` (`:852-950`) and the fall through of its triggers |
| S3 | The staged mode's new meaning (`OXCE_VERIFY_STAGING=1` promotes ten-minute and five-second ticks too), and the discarded shadow gone with its old one (`PreflightStages`); the private saves' days compared with the level "none", final snapshots and events included; ADR 0035's staged mode, `AGENTS.md` on `--staging` and the help of `tools/verify-local.py` brought up to date |
| S3b | The level decided anew: ADR 0058, this section, the goal and the status record; documents only |
| S4 | The defects of today that a five-second tick can meet, each played as in the reference and with a test that fails before; the level stays as it is (ADR 0058, "Why a direct five-second tick needs no proof"): a craft that comes home with a fuel capacity past 32 bits (`CraftLogistics.Arrive`); the interception windows of a craft that is sold, transferred from its hangar or used up by a production closed with its removal, by which the query of the windows, the commands on them and `CheckInterceptionWaits` no longer fail; a step near a pole and an arrival at any finite position without `WorldPosition.CoordinateLimit`, for UFOs and crafts (`WorldGeometry.Move`), single steps compared with the reference's formulas; a hunter's attack that ends other windows writes back their crafts' order alone, and neither the UFO nor the craft as they were at the last command (`ClearInterceptionsForHunterKiller`); the pilots awarded for a UFO that is shot down are those of the windows that are open or waiting at that moment, also of one that opened in play, in place of a copied list, and a window that ends leaves the list within its step, so that it draws for none (`GeoscapeState::handleDogfightExperience`, `handleDogfights`). With it the first piece of S5, the test of the events, which the game does not ask yet, held against today's preflight on the private saves' days. Reference `time5Seconds` (`GeoscapeState.cpp:951-1534`), `Craft::think`, `checkup` (`Craft.cpp:1107-1180`), `DogfightState::update`, `Production::startItem`, `MovingTarget::move`, `Target::setLongitude`, `setLatitude` |
| S5 | Ten-minute ticks promoted (`CampaignState.PromotionLevel`), and five-second ones by the test of their events (`TimeEffects.Preflight`, a new file in `World/`; ADR 0058 has its clauses): the UFO side with the projections of `RetargetUfos` and the arrivals of `MoveUfos`, the craft side with `MoveCrafts` and `ArriveAtFlyingUfo`, each clause by the function that execution uses and in its order, with a test, and tests that a waiting, escorting or fighting craft and a waiting hunter, also of a craft without a damage capacity, promote nothing; the test held against today's preflight on the private saves' days before that goes; a direct five-second tick runs no forecast and charges no budget (`ProjectHunting`, `CraftRemoval.PlanReason`); the promotion by a mark, the counting of marks, the clock's checks passing over one and their tests gone (`AssertBudgetMarked`, the ten-minute cases of `StrategicWorldShortTickBudgetTests.cs`, the headroom in `PrivateStrategicOneDayTests`); promoted five-second ticks a day counted on the private saves, and the days with them measured against the goal of ADR 0058 (100 ms, 48 MB), by which the test is narrowed or not; the texts of the level and the staged mode in the code, `AGENTS.md` and the help of `tools/verify-local.py`. Reference `time5Seconds` (`GeoscapeState.cpp:951-1534`), `time10Minutes` (`:1535-1623`), `MovingTarget::move` |
| S6 | Mission sites: `CampaignWorldSiteResearch`, `CampaignWorldUfoSiteFollowers` and the forecasts of `CampaignWorldSites`, `CampaignWorldSiteSpawning` and `CampaignWorldUfoSites` (`UfoSiteConversionsReason`) whole; `MissionResearchForecast` reduced to the proof of a grant, with a literal bound for all that add to its count (`ICampaignMissionResearchInterruption.ValidationReason` in `CampaignWorldMissionInterruption` too), and `ForecastLimits.RunUnbudgeted` gone (ADR 0058); a grant with between 1,000,000 and 1,000,000,000 steps still taken by the debriefing; weights past the range in a mission site's texture or despawn events refused with a sentence of their own, not that of alien base missions (`WorldAlienMissionGeneration.Total`); the number of a craft of the same type name refused where a marker's number is drawn, for sites and alien bases alike (`AllocateMarkerId`, in place of `CraftIdCollision`); `SiteResearchItemForecast` kept for the fuel's refunds until S10. Reference `processMissionSite` (`:1805-1886`), `AlienMission::spawnMissionSite` (`:1450-1515`) |
| S7 | Newborn ships and the waves of a base's hunting: `CampaignWorldNewborn*`, `CampaignWorldNewLeader*`, `CampaignWorldConditionalLeaderFlight`, `CampaignWorldGeneratedWaves`, the forecasts of `CampaignWorldAlienBaseHunting` and `CampaignWorldRetaliationSpawning`, and what `CampaignWorldMissions` asks of them. Reference `baseHunting` (`:1722-1804`), `AlienMission::spawnUfo` (`:468-718`) |
| S8 | Waves of saved missions and alien bases: the forecasts of `CampaignWorldMissions`, `CampaignWorldAlienBases`, `CampaignWorldAlienBaseCleanup`, `CampaignWorldAlienBaseGeneration`, `CampaignWorldObjectiveBases` (`LandingObjectiveBaseReason`, `ReserveObjectiveBase`), `CampaignWorldInfiltration`, `CampaignWorldMissionInterruption` and `CampaignWorldIdentityNamespaces`; `ReserveOperationBaseCreation` stays for the interception and the debriefing's events (ADR 0058), with the helpers that it and `MissionScriptReason` share with what goes; the marks that are left then move with their list (`WorldMarkReasons`), which `tools/generate-refusal-inventory.py` reads. Reference `AlienMission::think` (`:170-413`), `start` (`:719-842`), `ufoReachedWaypoint` (`:843-1027`), `spawnAlienBase` (`:1176-1210`), the bases' part of `time1Day` |
| S9 | The UFOs' half hour, movement and events: the forecasts of `CampaignWorldDetection`, `CampaignWorldActivityAlternatives`, `CampaignWorldUfos` (movement, landing, lift, contacts), `CampaignWorldCrashedUfos`, `CampaignWorldBaseDetection`, `CampaignWorldDetectionScripts` and `WorldDetectionArmorLinks`; `CampaignWorldEvents`' scheduling reason; the script providers' guards made refusals. Reference `time30Minutes` (`:1887-2212`), `ufoDetection` (`:2213-2276`) |
| S10 | Hunting, crafts and fuel: `CampaignWorldHuntingInputs`, the forecasts of `CampaignWorldHuntingCrafts`, `CampaignWorldHunting` with the shared flights (ADR 0033), `CampaignWorldFlightFuel`, `CampaignWorldPursuit`, `CampaignWorldCrafts`, `CampaignWorldCraftLosses` with the check of destroyed crafts (order 125) and `CampaignWorldCraftRemoval`, of which `PlanReason` stays for the start of a production and the answer to a base defense (ADR 0058), with their tests, and `ForecastFollowers` until S12, whose forecast reads it; a craft told to escort itself and automatic patrols whose saved point is off the globe's range played as in the reference; no handler reads `WorldPreflightPass`. Reference `time10Minutes` (`:1535-1623`), `ufoHuntingAndEscorting` (`:1624-1721`) |
| S11 | The month and the entry into the world: `EnterCampaignWorld` and the internal scheduling commands on a shadow that is adopted (ADR 0058); `WorldSchedulingReason` with the reasons of arc, mission and event scripts, `CampaignWorldAlienBaseMonthly`'s; `ScriptCountBudget` and `EvolvedRace`'s budget gone from execution. Stays, without the month's parts and with literal bounds: `MissionScriptReason` with `SiteScriptReason` for the ad hoc scripts of a debriefing's event, asked by `InstantEventReason` alone, and `ReserveOperationBaseCreation` for it and for the interception command (`CampaignWorldInterceptionOutcomes`); a test with an event whose drawn choice runs and whose other choice cannot, refused before the debriefing changes anything. Reference `time1Month` (`:3004-3054`), `determineAlienMissions` (`:3722`), `GeoscapeState::init` |
| S12 | Production, transfers and servicing: `CampaignProductionStockForecast`, the other `CampaignProduction*Forecast` and `*Preflight` files (of `CampaignProductionCraftPreflight` the preflight parts only: `ProducedCraftLogistics` is execution's), `ProductionOutputEnvelope`, `ProductionAccountingCapacity`, `PreflightTransfers`, `CraftServicing.TryForecastRearm*`, `CampaignWorldProductionCounters`, `ICampaignCraftRemoval.ForecastFollowers`; `PreflightServicing` stays as far as `CampaignReadinessQueries` asks it. Reference `Production::step` (`Production.cpp:134`), `time1Hour` (`:2277-2520`) |
| S13 | Research: `CampaignResearchStockForecast`, `CampaignResearchStockAlternatives`, `CampaignResearchCounterPreflight`, `CampaignResearchScorePreflight`, `ResearchScoreCapacity`, the preflight parts of `CampaignResearchDiary`, `CampaignResearchRecovery` and `CampaignResearchProduction`, and `CampaignCustomCounters`' (`CapacityReason` stays for the debriefing). Reference `ResearchProject::step`, `time1Day` (`:2521-3003`) |
| S14 | What is left made plain: the preflight on the shadow, stage points and `Restage`, `ForecastLimits` but for the sentences still said, `CampaignCapabilityRegistry.Restriction`, the work bounds and their switches gone, with what reads them: the class of marks in `tools/generate-refusal-inventory.py` (`BudgetMarkReasons` is gone since S13), and `CampaignState.FiveSecondShare`, which gets a switch of its own; `CampaignPreflightOrder` with the clock's orders alone; the scan for preflight-only code run again, so that nothing but the test of the events, the three kept proofs and the check before a craft's removal is left; ADR 0033's shared flights, ADR 0035's stage points and "Forecasts kept" rewritten; the days measured again |
| S14b | Dismantling and building over facilities as in the reference, which the review of S14's fixes led to: the order and the reasons of `BaseView::getPlacementError`, `Base::isAreaInUse`, `BasescapeState` and `DismantleFacilityState` |
| S15 | The newborn UFO of the reference (ADR 0045, S15f; ADR 0058): born crashed, a negative shield capacity, a negative speed with the 64-bit build's value, from `AlienMission::spawnUfo` through `Ufo::setAltitude`, `isCrashed`, `isDestroyed` (`Ufo.cpp:572-616`), `setShield` (`:1104-1107`), `UfoTrajectory::applySpeedPercentage` (`UfoTrajectory.h:81`) with its five callers, `MovingTarget::move`, and `ufoReachedWaypoint` (`AlienMission.cpp:843-1027`): in the spawn, the half-hour handler (score, detection, the crashed ship's end; with 0 seconds in the tick of its birth), hunting and interception; the test of the events without its clauses on a negative speed and shield and on a craft's position, so that no such state promotes every tick; the raw point of a ship off the globe, for which no region or country is found, beside its folded position, saved and loaded as the reference writes it (`Target::setLatitude`, `RuleRegion::insideRegion`); a craft whose saved position is outside the globe's range (a longitude of 7.0) flown as in the reference, whose first step normalizes it (`Target::load`, `setLongitude`), where the port refuses the tick that launches it ("Airborne craft coordinates are invalid."); a craft that is not out and has a destination, which only a save holds, flown with the status it has (`Craft::think`, `setDestination`, `Craft.cpp:523-534`, `:1107-1130`), and the destination that a load gives each craft anew (`Craft::load`, `finishLoading`, `:118-303`) |
| S16 | Manufacture shortcuts: `Mod::afterLoad` (`Mod.cpp:2419-2443`) and `RuleManufacture::breakDown` (`RuleManufacture.cpp:150-210`) while the content is linked: `startFrom` and `breakDownItems` that name an earlier shortcut, 32-bit numbers that wrap, the breakdown without an end as a load error (ADR 0058), equal list orders by name, the compiled cache; a project of one started, saved and finished |
| S17 | The memorial soldier's transformation, the rule and its command without a screen (branch 8's): `SoldierTransformationState::performTransformation` and `retire` (`:433-584`), `Soldier::isEligibleForTransformation` (`Soldier.cpp:1658-1750`), `Soldier::transform` (`:1755-1963`): the soldier brought back by a transfer, the clone whose source stays in the memorial, the item made of the dead; the rank only when the type changes. The starting base's `inBattlescape` and `retaliationTarget` (`Base::load`, `Base.cpp:174`, `:216`) without their warnings |
| S18 | BA7: the next stage's and the briefing's trial copies, the debriefing's shadows of the campaign and the rule on `IsTrialCopy` recorded in ADR 0038, a test that a trial changes nothing of the campaign; TD8: the exception in `AGENTS.md` (both ADR 0058). The acceptance below: the private saves' days and horizons, the staged mode over the whole suite and the private saves, the oracles, the matrices, the refusal inventory |
| S19 | Branch audit: every slice and the branch as a whole, and the reviews of its fixes, in two parts: S19a what a copy refuses, S19b the other findings |
| S20 | The findings of two independent reviews of the whole branch and of the review of S19b; S20b those of the review of S20 |

Each slice is planned at no more than about 1,200 lines of source and tests added or edited; what S5 to S14 delete with
whole methods and files comes on top. The estimates of both, and where the fullest slices may be cut, are in the
[status record](strategic-promotion-status.md#s3b--replanning-2026-12-31).

Acceptance: every tick of ten minutes and longer runs on a shadow, and so does every five-second tick in which one of the
events of ADR 0058's test is due; a refused one leaves the campaign as it was, random source included, and no direct tick
can refuse; no forecast of a tick is left but the test itself, no campaign can be stopped by a work budget of one,
and every sentence that went has its reason in the record; a new strategic rule is written on the
execution path alone; the private UFO, TFTD and Rosigma saves reach at least the days they reached before, with the same
states up to there; a day meets the goal of ADR 0058, measured in Release, or the record says by how much it does not
and why; the staged mode and the oracles pass; the hand-off rows owned by 6 are played as in the reference, but for the
differences that ADR 0058 names, the memorial's transformation by command; no sentence of the refusal inventory's Phase 8
class is this branch's; the routine suite passes.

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
`SackSoldierState`, `SoldiersAIState` (the soldiers' and crafts' lists), the training states of `src/Geoscape` (`AllocateTrainingState`,
`AllocatePsiTrainingState`, `TrainingState`, `PsiTrainingState`, `TrainingFinishedState`); `InventoryState` with a
base: its battle (`BattlescapeGenerator::runInventory`), the armor change (`SoldierArmorState` with `SA_BATTLESCAPE`,
`initUnit`), the armor of a loaded layout, the avatar and the ground to the base (`onMoveGroundInventoryToBase`), a right click that sets or
clears a fuse only with `includePrimeStateInSavedLayout` (`Inventory.cpp:1135`), and `oxceAlternateCraftEquipmentManagement`
(`InventoryState.cpp:83-95`, `:1152-1172`: without a craft all soldiers leave their crafts at the opening and return at OK,
and with the option OK keeps the layouts only with a base); the craft deployment preview's battle mode.

### Branch 9 — Economy screens

Reference: `PurchaseState`, `SellState` (with the automatic sale from the debriefing), `Transfer*State`,
`TransfersState`, `StoresState`, `ItemLocationsState`, the research and manufacture states of `src/Basescape`
(`GlobalResearchDiaryState`, `ManufactureDependenciesTreeState` included), `ManageAlienContainmentState`,
`GlobalAlienContainmentState`; the debriefing's Sell and Transfer windows. `CampaignLogisticsClient` is retired.

### Branch 10 — Ufopaedia and records

Reference: `src/Ufopaedia/` (articles of every type, `StatsForNerdsState` with its scripts), `StatisticsState`,
`GraphsState`, `FundingState`, `NotesState`, `TechTreeSelectState`, `TechTreeViewerState`; an event's Ufopaedia
follow-up and the battle's middle click. Stats for Nerds shows an item's fuse type after the option `instantPrime`
(`StatsForNerdsState.cpp:2396`, `RuleItem::getFuseTimerType`): `BattleOptions.FuseTypeOf`, internal to gameplay, has to reach it.

### Branch 11 — Cutscenes and debug facilities

Reference: `CutsceneState`, `VideoState`, `SlideshowState`, `FlcPlayer` (playback with its sound), the intro, the
endings (which open branch 10's `StatisticsState` after them), an event's cutscene, `NewBattleState` (with its starting base's templates), `TestState`,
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
