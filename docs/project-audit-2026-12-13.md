# Project audit, 2026-12-13

Baseline: `main` at `074717c4` (Phase 7 closed, PR #85 merged). Scope: all production code under `src/`, the test
projects, `tools/`, CI and `docs/`, against what the ADRs, the [2026-10-18](project-audit-2026-10-18.md) and
[2026-11-14](project-audit-2026-11-14.md) audits and the [implementation plan](implementation-plan.md)'s Phase 8 and 9
ask of them. Focus: what Phase 8 (feature breadth and user experience) would build on, and whether the earlier audits'
findings are closed.

Four reviewers each covered one area (the battle; the session and presentation stack; the strategic layer, rules, saves
and scripting; tests, tooling and documentation). The findings below that drive the recommended order were checked again
against the code. Nothing was changed except this document; the build and the tests were not run. The measuring scripts
are in `.agent-tmp/audit-2026-12/` (`methods.py`, `bigmethods.py`, `dups.py`, `dup.py`, `inv_routes.py`, `keys.py`,
`d1.sh`; `oct/` is the October baseline's source for comparison). Inferences are marked as such.

## Outcome

- **The November findings are closed in substance.** A battle runtime owns the random source, rules, link, options,
  revision and its own command registry; an exception faults the battle; units and items hold their rule objects;
  combat raises ordered events stamped per viewer; every tactical script hook is called at its reference call site;
  the session fixes each player's viewer, filters events, takes clock requests as commands and pumps the clock and the
  dogfight timer. What is left is shape, not function: `BattleState` grew from 23 files and 8,746 lines to 60 files and
  21,851 lines (BA1), and the session is in-process only (UI6).
- **The presentation stack is not ready for Phase 8.** There is a screen stack, but no widget, layout or interface-rule
  layer, no animation model, no audio in the game, no key binding map and no high-DPI support (UI1–UI5). Phase 8 has
  over a hundred reference screens to port; each would hand-roll layout, text, palette and input as the existing ones
  do.
- **The strategic forecasts are still the main structural cost, and their work bounds are a cliff.** Shadow promotion
  (ADR 0035) was added beside the forecasts, not in place of them (D1 is about 15% smaller). A forecast that runs out
  of its work budget refuses the tick, which stops the campaign; Rosigma has hit the bounds twice (ST1), and Rosigma
  promotes nearly every half-hour tick at an unmeasured cost (ST2).
- **The release gate's evidence is weaker than it looks.** The refusal inventory files any unmatched sentence as
  "invalid input" (504 of 633 are there by fallback) and is not checked in CI (ST4); the compatibility matrices'
  strategic rows are stale (ST6); every private-corpus, oracle and staging test runs only on the maintainer's machine
  (TD1).
- **Three correctness risks:** a battle whose finish is refused cannot be saved or continued (BA3); a campaign command
  that throws after a partial change is reported and play goes on (ST7); an exception that escapes the host's run ends
  the process with no log and no crash report (UI7).
- **The documents are large and partly stale.** `docs/` is 3.4 MB with no index; the plan's next tasks, the Phase 7
  plan's status, the architecture table and the README describe an earlier state (see "Documentation drift").

## Part A — Earlier findings

| Finding | Status | Evidence |
|---|---|---|
| Oct D1 forecast and preflight layer | Open, smaller | Forecast-only files 5,089 → 3,878 lines (15.5% → 11.3% of `Campaigns`); forecast-named methods 2,109 → 2,186 lines; `ref long work` 111 → 110 (ST3) |
| Oct D2 parallel representations | Partly closed | One-call rule lookup (`GetRequiredValue`, 223 uses); the world's live state is still `List<*Snapshot>` (`CampaignWorld.cs:15-24`) |
| Oct D3 hand-maintained field lists | Closed | `CampaignOptions.Fields`; the user options are a data table |
| Oct D4 rule-loading scaffolding | Partly closed | Keyed YAML readers and one issue type done; `RuntimeRuleLinker.Link` grew to 1,090 lines; catalog scaffolding cloned five times (ST8) |
| Oct D5 small items, shared test builders | Partly closed | Test clones 12.4% → 8.1%; the shared scenario builders were never built (TD3) |
| Oct E1 one mutable graph | Closed for the battle | The battle has its own registry; `CampaignWorld` is 62 files and 15.0k lines, `CampaignState` 57 files and 10.6k lines |
| Oct E2 gameplay reads VM internals | Closed | `WorldDetectionScriptSafety` deleted; no `ScriptInstruction` use in `Oxce.Gameplay` |
| Oct E3 save adapter monolith | Partly closed | The battle save is its own module (3 files, 1,381 lines); `OxceSaveAdapter.cs` 1,319 → 1,401 lines; no save parts per capability |
| Oct E4 no screen framework | Partly closed | `ScreenNavigator` exists; no composition, no widgets, geoscape modes still nullable fields (UI1, UI3) |
| Oct E5 exceptions as invalid-input signal | Closed for the battle | Open for campaign commands (ST7) |
| Nov A1 no battle registry | Partly closed | `BattleRuntime` registers 24 commands; `CampaignBattles` forwards each by hand; `BattleState` grew (BA1); 55 `Battles` files import `Campaigns` (27 before) |
| Nov A2 context threaded by hand | Mostly closed | 0 `Revision++` (102 `MarkChanged`); `rules` parameters 49, mostly generation; research gate and content still threaded (BA9) |
| Nov A3 trial copy | Partly closed | The per-command copy is gone; `TrialRefusal` has two callers, the next stage is generated twice, the debriefing runs campaign shadows (BA7) |
| Nov A4 fault path | Closed for battle commands | `Guard` faults the battle (`BattleRuntime.cs:211-216`); next-stage exceptions become refusals (BA3); queries are outside it (BA10) |
| Nov A5 rule references | Closed for units and items | `BattleItem.Rule`, `BattleUnit.UnitRule`/`Armor`; 38 lookups by ID remain; per-family linking not built (BA9) |
| Nov B1 queries around the session | Closed | `SessionHandle.Battle` fixes the viewer (`CampaignSession.cs:162-171`); no `CampaignState` in `Oxce.Engine`; `RuntimeRuleCatalog` still in 7 Engine files |
| Nov B2 unfiltered events | Closed | `ViewFor` on every delivery (`CampaignSession.cs:528-546`); `BattleSessionFeed` is the listener; the geoscape is not one (UI6) |
| Nov B3 client-driven clock | Closed | `IClockCommand`; the host pumps the clock and dogfights once a frame; clients still read the live `SessionClock` (UI6) |
| Nov B4 ownership assumes the player | Closed | `BattleUnitControllers.ControllerOf` reads every faction's slots |
| Nov B5 no layering | Closed with an exemption | `NamespaceLayeringTests` (IL scan); Engine exempt for `Campaigns`; references into `Oxce.Mods` unchecked (UI6) |
| Nov C1 combat events | Closed in shape | 52 ordered raise sites with viewer stamps; map and item changes raise nothing (BA2) |
| Nov C2 script hooks | Closed | 22 hook methods; `VisibilityScriptRefusal` and `CombatScriptRefusal` gone; `InventoryState`'s `initUnit` is Phase 8's |

## Part B — The battle

### BA1. `BattleState` is still one growing partial class (Medium)

60 files declare `partial class BattleState`: 21,851 lines, about 800 methods, 86 private fields and 102 public
setters (119 on `BattleUnit`). `CampaignBattles.cs` (670 lines) implements 7 query interfaces and registers 30 campaign
commands, 24 of them hand-written forwards of the runtime's registrations (`BattleRuntime.cs:226-258`). The largest
methods mirror the reference (`BrutalThinkMove` 709 lines against `brutalThink`'s 1,410; `ProjectileFlyState` 559;
`RunWalk` 346); literal duplication is low (19 repeated 8-line windows in `Battles`). Phase 8's inventory, armor change,
options and renderer feeds each add partial files and campaign-side handlers, and nothing contains them.

Fix: split runtime-owned components (map and sight, inventory, AI, turn flow) out of `BattleState`; derive the campaign
forwards from the runtime registry.

### BA2. The event stream has no map or item changes (Medium; Phase 8 prerequisite)

Units are covered (`UnitStepped`, `UnitFired` with its voxel path masked per viewer, `UnitFell`, `UnitTurned`,
`UnitWalkOpenedDoor`), and `BattleEventFilterTests` checks every event type has an audience rule. The map changes raise
nothing: `SetPart` (5 sites), `SetDoorFrame` (2), `SetSmoke` (4) and `SetFire` outside ignition; nor do items dropped,
spawned or landing; `BattleExploded` carries only centre, power and radius. A renderer that replays a turn over the
final state would show a wall gone, smoke and dropped items before the shot that caused them. A whole AI turn (up to
86 s on Rosigma) arrives as one batch (ADR 0043).

Fix: before the renderer, raise tile-part, door, smoke and fire, and item placed and removed events at those sites,
stamped by tile knowledge as `TileIgnited` already is. See UI2 for what the renderer needs on top.

### BA3. A refused battle finish cannot be recovered from (Medium, correctness)

While an outcome is pending, saving is refused and every battle command except `FinishBattle` is refused
(`CampaignBattles.cs:126-138`). `BattleFinish.Refusal` runs the next stage on a trial copy and
`BattleDebriefing.Refusal`, which includes checks that depend only on content and options: `PromotionRulesReason`
(`BattleDebriefingStatistics.cs:36-42`) refuses when automatic promotions are on and a mod's `soldiersPerSergeant`
(captain, colonel) is zero. Scenario: the player wins a whole battle, `FinishBattle` is refused, and the only way on is
the last save. The reference divides by zero at the same point, so this is no worse than the reference, but the check
belongs at content linking. Separately, `BattleNextStage.cs:166` turns five exception types into
`battle.generation-failed` refusals, so a port defect in next-stage generation reads as invalid content instead of
faulting the battle (ADR 0038).

Fix: move the content-only checks to content linking or `StartBattle`; let unexpected next-stage exceptions fault.

### BA4. Battle options cannot change during a battle (Medium; Phase 8 prerequisite)

`BattleOptions` is an immutable record built in two places, `CampaignBattles.SetBattle` (`:57-66`, with the psi
overlay) and `BattleStatePersistence.cs:345` (without it). A running battle never sees a change of `UserOptions`. The
three options the battle fixes (`battleInstantGrenade`, `weaponSelfDestruction`, `instantPrime`) block every command
through a gate still named `ScriptRefusal` (`BattleCombatScripts.cs:18`), and an ordinary user `options.cfg` can set
`instantPrime`.

Fix: one options factory, a set-options battle command for the options screen, and the gate renamed.

### BA5. Every inventory move runs the close-of-screen step (Low–Medium)

`BattleRuntime.cs:334-345` runs `CloseInventory` (gravity, item lighting, a full field of view) and `ResolveFalls` after
each move; the reference runs it once, in `InventoryState::~InventoryState` (`InventoryState.cpp:357-378`). Dropping a
flare and picking it up within one visit discovers tiles the reference never discovers, and each drag costs a field of
view pass. The difference is recorded only in the movement status record.

Fix: inventory open and close commands, the close step on close (Phase 8's inventory screen needs them anyway).

### BA6–BA10. Low

- **BA6 change tracking.** `Revision` is the committed count plus a pending flag; the "refused after it changed the
  battle" guard (`BattleRuntime.cs:466-470`) and skill-script write detection (`BattleSkills.cs:263-266`) see only
  marked changes. No unmarked mutation was found (inferred risk). Fix: a monotonic change counter.
- **BA7 trial copies.** `TrialRefusal` has two callers (the follow-up row recorded one), the next stage is generated
  twice (41 ms on Cydonia, Release), the debriefing runs campaign shadows, and each new campaign write from the battle
  must respect `IsTrialCopy`. Fix: record them as accepted in ADR 0038 or replace them by direct checks.
- **BA8 process-wide script tags.** `ScriptTagTable.Shared` (`ScriptTagTable.cs:22`) is a static table keyed by content
  that takes battle scripts' rule `setTag` writes, unlocked. The persistence matches the reference's `Mod`; sharing
  across hosts or parallel tests does not (inferred). Fix: one table per host, recorded in an ADR.
- **BA9 context still passed by hand; ADR 0038 save parts and per-family linking not built.** 49 `RuntimeRuleCatalog`,
  23 `BattleResearchGate` and 24 `RuntimeContent` parameters; `BattleRestoreCampaign` duplicates `IBattleCampaignLink`
  (12 sites), which exposes the whole `CampaignState`. Fix: fold them into the runtime's link, then build or amend
  ADR 0038's save parts and linking.
- **BA10 queries run scripts outside the fault path.** `QueryAim` reaches the visibility hook
  (`BattleAimQueries.cs:347,406` → `BattleSight.cs:555`); a runner failure (`BattleScriptRunner.cs:161`) escapes to the
  client and does not fault the battle. Fix: catch at the query boundary.

## Part C — The session and the presentation stack

### UI1. No shared presentation layer (High)

Three drawing idioms coexist: `PopupWidgets` (geoscape, fixed `Left=36`, `Width=440`), `BattleScreenBase.DrawButton`
and `Text`, and `CampaignLogisticsClient`'s own. Battle and logistics screens build invented palettes
(`BattleUiContext.cs:116-140`, `CampaignLogisticsClient.cs:116-126`); only the globe uses a game palette. Screens draw
in 640x400 pixels where the reference's interface rules are 320x200. `InterfaceRule` is parsed
(`PresentationRules.cs:18`), but `RuntimePresentationContent` exposes only `FontName` and `Strings`
(`RuntimePresentationContent.cs:15-16`): interface colours and positions, window backgrounds and borders never reach a
client. Only `FONT_SMALL` is loaded (`CampaignUiAssets.cs:55`); the language is fixed to `en-US`; `{NEWLINE}` and
`{SMALLLINE}` are flattened to spaces at load (`CampaignUiAssets.cs:40-41`); plurals are a stub
(`BattleUiContext.cs:43-48`); 52 literal English UI strings are in 9 Engine files, and `BattleReplay.cs` has 24 English
format lines.

Fix: before porting screens, a widget layer in 320x200 logical coordinates (Window with background, Text, TextButton,
TextList, TextEdit, ComboBox, ArrowButton), driven by a runtime projection of interfaces, fonts (small and big),
palettes and backgrounds, and a language service that keeps line breaks and plurality.

### UI2. Battle presentation has no animation model (High; Phase 8 prerequisite)

The replay plays one event a tick as a text line (`BattlescapeClient.cs:266-297`, `BattleReplay.cs:24-104`); no sprite
set reaches the battle client (`GeoscapeClient.Battle.cs:55` passes none), so the map is placeholder rectangles. Events
name instances only (`BattleEventContracts.cs:9-38`), while the reference chooses fire and hit sounds and animations
from the item rules at that moment (`ProjectileFlyBState.cpp:529-578`, `ExplosionBState.cpp:223-312`); an expended item
may be gone when a client resolves its ID (inferred). `BattleTileView` (`BattleViewContracts.cs:99-107`) has no armor
sprite, facing, walk phase or recolour data for the presentation scripts.

Fix: presentation fields on the events (item, ammunition and armor types, or sound and animation IDs the host
resolves), a frame-timed animation sequencer in `Oxce.Engine` over the turn's steps, a battle sprite and sound service
in `Oxce.App`; with BA2's map events.

### UI3. The screen stack does not compose, and the two clients are monoliths (Medium)

`ScreenNavigator.Visible` (`ScreenNavigator.cs:38-45`) is never read outside the navigator; the host presents the top
frame only (`GeoscapeClient.cs:120`). Geoscape popups look translucent only because they share the geoscape's frame;
every battle popup is an opaque full frame. Geoscape modal state is still nullable fields (`_placing`, `_naming`,
`_selecting`, `_confirm`, `_intercept`, `_popups`) mirrored onto the stack by `SyncScreens` (`GeoscapeClient.cs:199-227`).
`GeoscapeClient` is 1,770 lines in 5 files with 44 fields; `BattlescapeClient` 1,011 lines with 49 key comparisons.

Fix: a root compositor that draws the visible screens bottom to top; the geoscape's modes and popups as screens that own
their state.

### UI4. Input is hard-coded raw key codes in another code space than the options (Medium)

Engine compares raw SDL3 key codes (38 hex literals, about 80 comparisons); the battlescape uses keys the port chose
(`BattlescapeClient.cs:33-63`). The user options hold SDL 1.2 key codes (`UserOptionInfo.cs:15`; `keyBattleEndTurn` is
8) with no translation anywhere, and no Engine or Platform file reads `UserOptions`. `GameInputEventKind` has no gamepad
or touch kinds. The window has no high-pixel-density flag (`SdlIndexedWindowHost.cs:267`), its frame size is fixed at
creation (`:225`), and scaling is non-integer letterbox.

Fix: an input action map (option ID to SDL3 key through a translation table) that screens consume instead of raw codes,
also the seam for controller and touch; a host that recreates its texture when the logical size changes.

### UI5. Audio is not wired into the game (Medium)

`ManagedAudioMixer`, `SdlAudioPlaybackDevice` and the CAT, GM and WAVE codecs are used only by `--sdl-audio-smoke`
(`Program.cs:50-87`); the campaign command opens no device. No OGG, MP3, MIDI or OPL player exists, there is no runtime
projection of `soundDefs` or `musics`, and the briefing lists its music without playing it.

Fix: a client audio service (the music source contract of ADR 0007, a sound bank keyed by rule IDs and depth) fed by the
presentation projection (UI1) and the event payloads (UI2); the AdLib and MIDI choice as an ADR.

### UI6. The client port is concrete and in-process (Medium)

Clients downcast to the sealed `SessionHandle` (`BattleViewModel.cs:520`, `CampaignLogisticsClient.cs:55`); `SessionRun`
has internal constructors; the geoscape reads the live `SessionClock` (`GeoscapeClient.cs:127,793-813`) and builds a
host session itself when it has none (`:136`). The geoscape is not an `ISessionClient` and polls no revision, so another
player's strategic command is not seen until a host notice (ADR 0037 rule 3). `SessionHandle.GetQuery` is a deny-list
(`CampaignSession.cs:633-637`). The layering test checks only references into `Oxce.Gameplay`. No contract type has a
wire form (there are 60 commands and 96 events).

Fix: an `ISessionPort` (execute, submit with an interface-typed pending result, a clock view, one event stream) that
Phase 8 screens use; `GetQuery` as an allow-list; the layering test extended to `Oxce.Mods` and `Oxce.Savegames`.

### UI7. Threading rests on per-call discipline, and there is no exception boundary (Medium)

The typed strategic queries a client caches at attach (`CampaignLogisticsClient.cs:60-69`) take the campaign's
transaction lock (`CampaignState.cs:243-246`), which the worker holds for a whole AI turn (ADR 0043); only `SessionBusy`
tests at the call sites protect them. A Phase 8 overlay that calls `QueryFunding` during the AI turn blocks the frame for
up to 11 s (86 s on Rosigma). No deadlock path exists today. An exception rethrown by `SessionRun.TryTake` inside
`BattlescapeClient.Tick` reaches `host.Run()`, which `CampaignSdlCommand.cs:115-126` wraps only in `try/finally`: the
process ends with no log and no crash report. On exit, `HostSaveGuard.Close` waits for a running AI turn after the window
loop stopped, so the window does not respond meanwhile.

Fix: session-owned query proxies that refuse while busy (as `QueryOverview` does); a frame-thread assertion in `Submit`
and `Pump`; a top-level boundary around `host.Run()` that logs, writes a crash report and skips the save.

### UI8. Event delivery edge cases (Low)

`BattleSessionFeed.OnEvents` drops every batch with a command (`BattleSessionFeed.cs:19`), so battle events of a host or
extension command are not replayed (the state is refreshed by revision); visibility stamps are cleared by the next battle
command (`BattleEvents.cs:129-132`), so deferred filtering (a recording, a late join) drops kinds; `ISessionClient`'s
thread contract (`SessionContracts.cs:58-60`) does not hold for background runs. Fix: document the stamp lifetime, keep
host batches' battle events, correct the contract.

## Part D — The strategic layer, rules, saves and scripting

### ST1. A forecast that exhausts its work budget stops the campaign (High)

59 "exceeds the supported work limit" sentences are refusals, not marks ("work limits stay refusals",
[battle scripts and corpus status](battle-scripts-corpus-status.md), S17a). Rosigma hit the bounds in Phase 6 (one base
objective charged about 650,000 checks against 1,000,000; a month tick of `Early.sav` 183,000,000 land work), and they
were raised a hundredfold ([campaign cycle status](strategic-campaign-cycle-status.md)); it hit `ForecastLimits.Work`
again in Phase 7 S19e2a (Rosigma `Middle.sav`'s debriefing, fixed by charging less). The fixture tests run with the
calibrated small bounds; no record shows the production bounds' headroom. The bounds cover a worst case (every land
selection retried 100 times), so longer campaigns and larger mods grow the charge multiplicatively, and a tick refused
by a bound can never pass.

Fix: an exhausted budget returns a mark (the tick is promoted) instead of a refusal; hard bounds only where execution
itself would fail; the peak charge per corpus save recorded as a regression metric.

### ST2. Rosigma promotes nearly every half-hour tick at an unmeasured cost (Medium–High)

Rosigma declares a global `detectUfoFromCraft` script; `DetectionScriptsMayRun` (`CampaignWorldDetectionScripts.cs:94-108`)
marks every half-hour tick with a base and a mission or UFO, about 48 a game day. A marked tick still runs the full
preflight, then the shadow repeats it. ADR 0035 records 1.4–2.0 ms copy and 0.6–0.8 ms adoption on Rosigma (Debug) and
about 1 MB a copy; the 2026-12-13 measurement artifact shows 3.4–4.7 ms and 1.3–1.5 ms. Inferred: 0.1–0.3 s and about
48 MB of allocation per game day, against a one-day-speed tick budget of 0.31–1.0 s per day
([performance baselines](performance-baselines.md)). Promoted ticks have never been profiled.

Fix: measure one-day speed of a Rosigma campaign with promotion (time, allocation, promoted ticks); skip the real
preflight when the mark is certain before it runs.

### ST3. Most of the forecast layer remains (Medium; decision for the Phase 8 plan)

Measured with the October scripts: 3,878 lines of forecast files, 2,186 lines of forecast-named methods (8% of
`Campaigns`' method lines), 110 `ref long work`, 188 `MaximumWorldWork` uses; `MissionScriptReason` and
`UfoHalfHourReason` are 325 and 323 lines. S14 kept the production, stock, craft and staffing forecasts so proven ticks
skip the copy (ADR 0035, "Forecasts kept"); S13 deleted the detection, price and country forecasts. Every strategic
feature Phase 8 adds (automatic sale, the remaining interception flows) is written twice while they stay. Inferred:
always promoting half-hour and longer ticks fits the time budget but not ADR 0035's allocation budget without a cheaper
copy.

Fix: decide before Phase 8's strategic work, after ST2's measurement: either promote every half-hour and longer tick
(with a cheaper copy) and delete the forecasts and their work-limit refusals, or keep them and apply ST1's fix.

### ST4. The refusal inventory's last class is a catch-all, and nothing checks it in CI (Medium–High)

`tools/generate-refusal-inventory.py:16-40` ends with the class `input` matched by `.`: of its 633 sentences, 504 are
there by fallback, 70 by override and 59 by the battle-save prefix. The 262 bounds are keyword matches, none reviewed.
`ROOTS` covers `Oxce.Gameplay`, `Oxce.Savegames` and `Oxce.Extensions`, not `Oxce.Mods` or `Oxce.Scripting`. CI runs
the code-map check but not `--check` (`.github/workflows/ci.yml:49`). Sampled misfilings: player refusals as invalid
input ("The craft is not ready to depart.", "A floating unit cannot kneel.", "Airborne craft cannot be sold."); player
refusals as bounds through "capacity" ("Craft vehicle capacity is full."); a port limitation as a bound ("Craft
inventory must be resolved before capacity-dependent logistics actions.", ST10); decided reference defects whose text
still reads as a port gap ("New base objective hunting requires creation-tick mission forecasts.", whose cause is a
mission with no waves, `CampaignWorldObjectiveBases.cs:255-257`). The file is still named `phase-6-refusal-inventory.md`.
The release gate ("no silent unsupported rules or script operations") cannot rest on it as it is.

Fix: an unmatched sentence fails `--check` until a pattern or override places it; `ROOTS` extended; `--check` in CI;
the misleading sentences reworded; the file renamed `refusal-inventory.md`.

### ST5. Unknown rule keys of ten families are hidden as deferred script values (Medium)

`reader.DeferRemaining("dynamic … script values require Phase 4 registration")` consumes every remaining key in the
country, craft, UFO, research, item, soldier bonus, armor, skill, soldier and deployment loaders (11 calls), so the
unconsumed-property diagnostic (`OXCE-MOD-0021`) never runs for them; Rosigma raises 8,613 such warnings of 8,818. A
typo or a key of a newer OXCE is lost among them. A scan found every key the reference reads for 28 families named in
the port; the 57 global `Mod.cpp` keys never named are sounds, cursors, palettes and Ufopaedia settings (Phase 8).

Fix: per-family lists of the keys consumed elsewhere (scripts, tags); anything else is 0021.

### ST6. The compatibility matrices' strategic rows are stale (Medium)

`gameplay.md:44` says "interception deferred"; `gameplay.md:42` says detection scripts "remain guarded";
`scripting.md:51` lists mission and arc scheduling scripts as "not started" while `gameplay.md` lists them compatible;
`saves.md` says the research row's monthly simulation "remains guarded". No row covers the 11 presentation parsers
compiled and never run (`recolorUnitSprite`, `selectUnitSprite`, `selectMoveSoundUnit`, `recolorItemSprite`,
`selectItemSprite`, `vaporParticleAmmo`, `vaporParticleWeapon`, `statsForNerds*`), and 15 top-level save keys are kept
opaque without a list (`autoSales`, `globalCraftLoadout` and `globalEquipmentLayout` among them). Open rows by matrix:

| Matrix | Compatible | Partial | Not started |
|---|---:|---:|---:|
| gameplay | 23 | 14 (12 strategic, Phase 6 wording) | 0 |
| saves | 12 | 6 | 1 (original UFO and TFTD import) |
| scripting | 22 | 8 | 1 (stale) |
| yaml-rulesets | 24 | 8 | 0 |
| assets | 16 | 2 (sound, music) | 0 |
| files | 10 | 0 | 0 |
| platforms | 4 | 7 | 1 (self-contained deployment) |

Phase 8's exit criterion is "close every remaining matrix entry", so the open list has to be right first.

Fix: re-baseline the partial rows against the code; add a presentation-parser row and the opaque save keys.

### ST7. Campaign commands have no fault model (Medium, correctness)

The dogfight pump catches four exception types, posts a notice and goes on (`CampaignSession.cs:428-442`); the dogfight
step throws `InvalidOperationException` inside its mutating loop when an outcome its forecast copy did not stop occurs
(`CampaignWorldInterceptionOutcomes.cs:126-129`, `CampaignWorldInterceptions.cs:189-198`). The geoscape catches the same
types around `Execute` (`GeoscapeClient.Screens.cs:252`, `GeoscapeClient.Interceptions.cs:71`). `_faulted` is set only
by a staged mismatch (`CampaignState.cs:653`). Scenario: a two-window step writes back window 1's damage, window 2
throws, the player sees a status line and saves the half-applied step.

Fix: the battle's fault model for campaign commands (an exception after the first change faults the campaign until a
load), with a test of the contract.

### ST8–ST10. Low

- **ST8 `RuntimeRuleLinker.Link`** grew from 907 to 1,090 lines; `Phase3ContentCatalog` names remain; Phase 8's
  presentation families would land in it. Fix: per-family link registration (October D4).
- **ST9 load and memory evidence is old.** The last startup measurement is 2026-09-05, before the battle families: warm
  start 5.4–6.9 s against a 5 s target, a fresh build 7.8 s and 1.9 GiB allocated, 30.2 MiB retained; Rosigma is the
  only large mod. Fix: re-measure at the start of Phase 8; add a second large mod before Phase 9.
- **ST10 a vestigial restriction.** `CampaignRestriction` (`CampaignContracts.cs:235`) has no producer but gates
  logistics, facilities and time; with the nullable `CraftState.Logistics` it blocks a base's logistics for a saved craft
  without `status`, `weapons` or `items`, which the reference loads with defaults (`OxceSaveAdapter.cs:1050`,
  `CampaignLogistics.cs:503-505`). Fix: delete both; load such a craft with defaults.

## Part E — Tests, tooling and documentation

### TD1. The compatibility evidence is verified only locally (High)

106 test methods in 32 compatibility files skip without the private corpus, and the 279 oracle rows report as skipped in
CI; nothing fails when the corpus is expected and missing, and no machine-readable record of the last private run
exists. `OXCE_VERIFY_STAGING=1` (`tests/Shared/GameplayVerification.cs:23`), which stages every tick on a shadow, is
documented only in ADR 0035 and the campaign cycle record; its last recorded run is Phase 6 (3,581 tests). A regression
in corpus, oracle or staging behaviour merges green unless the maintainer's run catches it.

Fix: a `tools/verify-local.ps1` that runs the private verify, can fail on any skip, and writes a dated summary; the
staging mode in it and in AGENTS.md, run once now.

### TD2. The default test command is the most expensive one (Medium)

The driver's verify takes 37 min in Release; the oracle 1 h 30 min in Debug (13 min in Release with server GC); single
private classes 9–25 min. AGENTS.md says "Verify with `dotnet test`" and the README `dotnet test Oxce.slnx` (Debug),
while the routine run needs a trait filter plus a class filter because `PrivateBattleDeploymentSaveTests` has no trait.
The timings are spread over several records.

Fix: one trait for every slow private class, the routine filter as the documented default, one timing table in
[testing strategy](testing-strategy.md).

### TD3. Shared test scenario builders were never built (Medium)

October D5's builders are "Not done here" with no owner. Instead 107 files `using static` 24 test classes, most often
`BattleSightTests` (75 files, its `Arena` and `Flat` builders, `BattleSightTests.cs:168-222`), `BattleDamageTests` (30)
and `BattleStartTests` (29); `tests/Shared` is 319 lines. Exact duplication is 3.3% of 88,037 significant lines. A change
to one test class's arena silently changes 75 files' setup, and Phase 8's screen tests would copy the pattern.

Fix: move the arena, start and damage builders into `tests/Shared` (a `BattleScenario` builder); give the rest an owner
in the Phase 8 plan.

### TD4. No screen or rendering test infrastructure (Medium; Phase 8 prerequisite)

Screens can be driven headless with synthetic input (`BattleScreensTests.cs:33-40`), and some expose `Lines`; pixel
checks are coarse ("some pixel in a colour range", `:182`); there are no golden frames, frame hashes or structural
dumps, although [testing strategy](testing-strategy.md) asks for "tolerant snapshots" of complete screens.

Fix: with the widget layer (UI1), a screen harness in `tests/Shared` that pushes a screen, scripts input and reads a
structural dump (widgets, text, palette indices), and optional indexed-frame snapshots with an update command.

### TD5. Status records and commit messages are too large to read (Medium)

| File | Size | Lines over 300 characters | Longest line |
|---|---:|---:|---:|
| `battle-scripts-corpus-status.md` | 338 KB | 292 | 2,868 |
| `phase-7-plan.md` | 299 KB | 134 | 3,028 |
| `battle-turns-ai-status.md` | 295 KB | 197 | — |
| `code-map.md` (generated) | 402 KB | — | 12,386 |

`docs/*.md` is 3.41 MB in 73 files with no index; single paragraphs run past 1,000 words. The last 200 commit messages
are 150 KB; `3ff84d10` is 3.9 KB in one paragraph. Finding one fact costs readers (and agents) context, and
contradictions such as the drift below go unnoticed.

Fix: `docs/README.md` as an index (one line a document, current or closed); closed-phase records moved to
`docs/archive/`; status entries as a short summary with links; commit messages as a subject and a short list, the
detail in the record.

### TD6–TD8. Low

- **TD6 capture tooling.** 38 of 102 manifests name no capture script; 15 capture scripts are referenced nowhere
  (`capture-wave-pcm-reference.ps1` and others); `convert-script-api-metadata.ps1` is referenced nowhere (inferred dead).
  Fix: a required capture field in `manifest.schema.json`; the dead script deleted or documented.
- **TD7 CI runs the suite four times** (three systems, then a coverage job that rebuilds and reruns on Ubuntu); no CI
  duration is recorded. Fix: coverage in the Ubuntu leg; a duration baseline.
- **TD8 process-wide test switches.** `GameplayVerification.Enable` sets static gameplay switches
  (`tests/Shared/GameplayVerification.cs:18-23`), against AGENTS.md's "no process-wide mutable state" rule. Fix: record
  the exception or move the defaults into options.

### Documentation drift

- `implementation-plan.md` "Immediate next tasks": still "Implement Phase 7 branch 8", followed by October 4c checkpoints.
  Should name the Phase 8 planning and this audit's follow-up; the 4c history belongs in the Phase 6 records.
- `implementation-plan.md` Phase 7: "its branch audit follows the closure"; the audit and re-audit are merged (PR #85).
- `phase-7-plan.md:13-15` status: "has its slices done … its branch audit follows"; should say complete and merged.
- `architecture.md`, `Oxce.Engine` row: "There is no screen stack yet" (`ScreenNavigator` exists) and "the geoscape time
  controller" (gone; the session clock); the battlescape screens are missing. "`Oxce.FixtureTool` will inspect" is in the
  future tense.
- `README.md`: the status paragraph predates Phases 5–7; the document list omits the Phase 5–7 records, the Phase 7 plan,
  `reference-map.md` and the ADRs; "Initial commands" runs the whole suite (TD2); "Campaign foundation view" describes the
  logistics keys only, while the command opens the geoscape and takes `--load` and `--user-folder`.
- `AGENTS.md`: "Verify with `dotnet test`" contradicts its routine filter; `OXCE_VERIFY_STAGING`,
  `OXCE_WRITE_DEPLOYMENT_SAVES` and the inventory `--check` are not among the verify commands; typo "wheter"; the
  documentation ownership has no Phase 8 entry yet.
- `phase-6-refusal-inventory.md`: the name no longer matches its scope (ST4).
- `strategic-campaign-cycle-status.md`: "1,000,000,000 land work"; the code bound is 10,000,000,000 (ST1).
- `performance-baselines.md`: sections out of order (branch 8 S19e2 at line 774 before branch 5 S11 at line 799).
- `testing-strategy.md:68-71`: "tolerant snapshots" for complete screens, none exist (TD4).
- Compatibility matrices: see ST6.

## Part F — Recommended order

1. **Housekeeping branch** (`claude/audit-housekeeping`; behaviour unchanged):
   - the documentation drift above, with `docs/README.md` as an index (TD5);
   - the matrices re-baselined, with a presentation-parser row and the opaque save keys (ST6);
   - the refusal inventory: fallback fails `--check`, `ROOTS` extended, misleading sentences reworded, renamed
     `refusal-inventory.md`, `--check` in CI (ST4);
   - test running: one trait for the slow private classes, the routine filter as the documented default, a timing table,
     `tools/verify-local.ps1` with a dated summary and the staging mode, run once (TD1, TD2);
   - the capture field in manifests and the dead script (TD6); coverage inside the Ubuntu leg (TD7);
   - the `ScriptRefusal` gate renamed (BA4) and the vestigial `CampaignRestriction` deleted with defaults for a craft
     without status (ST10; the one behaviour change, matching the reference's load).
2. **Correctness fixes**, small and before Phase 8 code:
   - content-only debriefing checks at content linking; next-stage exceptions fault (BA3);
   - the fault model for campaign commands (ST7) and queries (BA10);
   - a top-level exception boundary with a log and crash report; busy-refusing query proxies (UI7).
3. **Measurements** before deciding: Rosigma one-day speed with promotion (ST2); startup and memory at the Phase 8
   baseline (ST9); the forecasts' peak work per corpus save (ST1).
4. **Phase 8 planning slice** (`docs/phase-8-plan.md`), with these decisions as ADRs:
   - the forecasts: always promote, or keep them with budget exhaustion as a mark (ST1, ST3);
   - the presentation layer: widgets, interface rules, fonts, language, 320x200 logical coordinates, composition (UI1,
     UI3), with the screen test harness (TD4);
   - battle presentation: map and item events, presentation payloads, the animation sequencer, sprites and sounds (BA2,
     UI2);
   - input actions and key bindings over the options, high-DPI and window resizing (UI4);
   - audio: the music sources and the AdLib and MIDI choice (UI5);
   - the client port Phase 8 screens use (UI6).
5. **First Phase 8 branch prerequisites:** the widget layer and runtime presentation projection; the set-options battle
   command (BA4); inventory open and close commands (BA5); the map and item events (BA2).
6. **When touched:** the `BattleState` split and derived forwards (BA1), change tracking (BA6), the trial copies in
   ADR 0038 (BA7), per-host script tags (BA8), the runtime link and ADR 0038's save parts and linking (BA9, ST8), the
   deferred rule keys (ST5), shared test builders (TD3), event delivery (UI8), the test switches (TD8).

## Progress

2026-12-13: audit recorded.

### Housekeeping branch (`claude/audit-housekeeping`, step 1)

Done:

- **Documentation drift:** every item of the list above, except two closed records that still quote the old
  refusal sentences (`battle-scripts-corpus-status.md`, and this audit). The October 4c checkpoints moved from the
  implementation plan to the [4c plan](phase-6-world-integration-plan.md#checkpoints-formerly-in-the-implementation-plan-2026-10-03).
  [`docs/README.md`](README.md) indexes every document as current or closed (TD5). The closed records stay where
  they are rather than move to `docs/archive/`, so their many inbound links keep working.
- **ST6:** the matrices are re-baselined against the code (gameplay 34 compatible and 3 partial, was 23 and 14;
  saves 17, 1 and 1 not started; scripting 25 and 7, none not started). They gained a presentation-parser row and
  the list of opaque top-level save keys (16 key families, not 15). The re-baseline found a gap this audit missed:
  manufacture shortcuts (`RuleManufacture::breakDown`) are loaded but never expanded into projects (Phase 8).
- **ST4:** the inventory generator has no fallback class, so an unplaced sentence fails `--check`. An override for
  a sentence no longer in the code is listed for removal. `--check` runs in CI. The file is
  [`refusal-inventory.md`](refusal-inventory.md). After ST10's deletions the counts are 10 Phase 8, 17 holds,
  134 internal checks, 248 bounds, 183 player refusals, 20 marks and 494 invalid input: 1,106 in all, plus 4
  sentences that are not refusals. Nine decided-defect sentences now name their cause. `Oxce.Mods` and
  `Oxce.Scripting` stay out of scope: their sentences are coded diagnostics that stop the load (recorded in the
  inventory's header).
- **TD1, TD2:** `tools/verify-local.py` (adapted from the workflow's driver script) runs the build, the checks and
  the suites in Release. It has `--routine`, `--quick`, `--staging` and `--fail-on-skip`, and writes a dated JSON
  summary to `artifacts/verify/`. The 47 private corpus classes carry `Category=PrivateCorpus`. AGENTS.md, the README
  and [testing strategy](testing-strategy.md#running-the-suites) (with the timing table) name the routine filter.
- **TD6:** `buildOptions.capture` is required for reference manifests (schema and `FixtureManifestLoader`). The 37
  manifests without it name their script, or `none: <reason>` for the four that have none.
  `convert-script-api-metadata.ps1` is not dead: `capture-script-api-reference.ps1` calls it (the finding was wrong).
- **TD7:** the Linux CI leg runs the suites with coverage, and the separate coverage job is gone.
- **ST10:** `CampaignRestriction` and the nullable craft logistics are deleted. A saved craft without `status`,
  `weapons` or `items` loads over `Craft::Craft`'s defaults. Six refusal sentences that only that state reached are
  deleted.
- **BA4 (rename only):** the gate is `BattleState.UnplayedOptionRefusal`. The set-options command stays with
  Phase 8.

**Verify (2026-12-13, `4281a08e`, Release with the server GC):** `python tools/verify-local.py --fail-on-skip`
passed in 1,658 s. That covers the build, format, the code map, the inventory, 1,047 unit tests, 6,324
compatibility tests and 86 private corpus tests, none skipped. The staging mode (`OXCE_VERIFY_STAGING=1`, every
tick on a shadow) was run for the first time since Phase 6, over the routine set: 6,043 of 6,045 passed. The two
failures also fail on `main` (`074717c4`), so they predate this branch:

- `StrategicPromotionTests.AMarkedTickRunsOnAShadowAndIsAdoptedLikeAnUnmarkedControl` expects the unmarked
  control to restore once; under staging the control is staged too and restores twice. This is probably the
  test's assumption, not a defect.
- `StrategicWorldAlienBaseGenerationTests.AnImmediateWaveTheForecastCannotFollowIsLeftToAShadowThatStopsAtAWaveItCannotRun`
  expects "Alien mission wave changed after world preflight."; under staging the tick stops earlier, with "Alien
  mission wave spawning requires world simulation…". This needs a look: the staged and the promoted paths should
  refuse alike.

Both open the correctness step (step 2), and both are fixed on this branch:

- The promotion test was wrong: under staging the control's tick gets a stage point and `PreflightStages` builds a
  shadow, so it restores twice. The test now expects that count when `CampaignState.StageEveryTick` is on.
- The wave refusal was a misleading sentence, not a different outcome: either way the tick is refused with nothing
  changed. Unstaged, the promoted shadow created the mission at the day level and `ThinkMission` stopped at the
  wave with a sentence the inventory filed as an internal check; staged, the shadow's recheck after the day level
  saw the new mission and the forecast refused first. `ThinkMission` now refuses with the forecast's own reason
  (`OrdinaryWaveRefusal`, "Alien mission wave spawning requires world simulation." here), so both agree; the old
  sentence is gone from the inventory (invariant 133, 1,105 in all) and ADR 0045 notes the change.
  `StrategicRetaliationGenerationTests` reached the same sentence and expects the new one.

The rest of step 2, also on this branch:

- **BA3:** `BattleGenerator.Refusal` refuses the start with the debriefing's promotion check (a zero soldiers per
  sergeant, captain or colonel with automatic promotions), which depends only on the content and the options that
  cannot change during a battle (BA4). The debriefing's check stays for a battle loaded from a save. The next stage
  no longer turns `InvalidOperationException`, `ArgumentException`, `KeyNotFoundException`, `InvalidDataException`
  and `IndexOutOfRangeException` into `battle.generation-failed`: they fault the battle through the command guard;
  only `MapGenerationException` (where the reference throws) is still a refusal. The two tests of the old contract
  now expect the fault. Not moved: the deployment's event weight sum and the other debriefing checks that read the
  campaign at the finish.
- **BA10:** the battle's views go through `CampaignBattles.ReadBattle`, which (except for an `ArgumentException`, the caller's argument) faults the battle
  (`BattleRuntime.FaultWith`) and answers null when a view throws. Test: a visibility script past the step bound,
  reached through `QueryAim`'s no-line-of-sight penalty.
- **ST7:** `CampaignState.ExecuteCore` faults the campaign when a command throws anything but an
  `ArgumentException` (the caller's argument, refused before any change); the exception still reaches the caller.
  A faulted campaign refuses every command and the save (`SaveRefusal`), and `QueryFault` names why. The dogfight
  pump and the geoscape still catch and show the exception; the next step or action is then refused with the
  fault, and nothing can be saved. ADR 0038 records the campaign's model.
- **UI7:** a `SessionHandle`'s typed interface queries are `SessionQueryProxy` objects that refuse every call while
  the session is busy, so a cached query fails at once instead of stalling the frame during an AI turn;
  `CampaignSession.BindFrameThread` (bound by the SDL host) makes `Pump` and `Submit` throw from any other thread;
  `host.Run()` is wrapped so an escaped exception writes `crash-<UTC>.log` in the user folder
  (`HostCrashReport`), prints it and skips the save; the exit prints a line while it waits for a running AI turn.

Verify of the step 2 fixes (2026-12-13, Release with the server GC): `python tools/verify-local.py --fail-on-skip`
passed in 2,006 s: 1,051 unit tests, 6,327 compatibility tests and 86 private corpus tests, none skipped.

**Step 3, measurements (2026-12-13; details in
[performance baselines](performance-baselines.md#audit-measurements-before-phase-8-2026-12-13)).**
`PrivateStrategicOneDayTests` (private corpus) plays three game days of every staged campaign save at the one-day
speed and replays the first with the forecast work bounds divided (a test-only `ForecastLimits.WorkBoundDivisor`).

- **ST2:** Rosigma promotes 48 ticks a game day, as predicted, but a whole day costs 36–64 ms and 11–16 MB in Release,
  under the reference's 80 ms one-day frame. The inferred cost was too high; promotion is not a speed problem now,
  so the "skip the real preflight when the mark is certain" fix is not needed for speed.
- **ST1:** the vanilla saves stand 1,000–5,000 times below every bound, Rosigma's two early saves 500 times, but
  Rosigma `Middle.sav` and `_autogeo_.asav` only 5–10 times: the production population forecast that new
  hunter-killer UFOs charge (`CraftPopulationBound`, `ForecastLimits.Work`) peaks at 100,000–200,000 of 1,000,000
  in one day. A longer or larger campaign can reach it and stop for good. This supports the fix (an exhausted
  budget marks the tick instead of refusing it) as a Phase 8 decision, and the headroom table is now a regression
  measure.
- **ST9:** startup and memory regressed since September with the same content size: warm start 7.3 s (6.9 s) and
  1.79 GiB allocated (0.95 GiB), a fresh build 9.6–9.9 s and 2.52 GiB (7.0 s, 1.81 GiB), and the retained
  `RuntimeContent` 244.6 MiB (30.2 MiB); resource restoration and rule linking take five times as long.
  Attributed and fixed on this branch: a bisect put the growth in `45af5a80` (2026-10-11), which resolves every cell
  of a subdivided extra sprite as its own descriptor (Rosigma: 415,819 cells, 437,610 descriptors instead of
  24,623). `ResolvedResourceCatalog` now keeps runs of cells and index entries as blocks and builds a cell when it is
  read; the retained content is 81.7 MiB, the rest being the strategic world's and the battles' rules. Warm start is
  unchanged (7.5 s): the cache and the resolver still handle every cell, so storing runs in the cache is warm-start
  work for the Phase 8 plan.

**Step 4, the Phase 8 planning slice (2026-12-13):** done: the [Phase 8 plan](phase-8-plan.md) and its
[decisions](phase-8-plan.md#design-decisions) (ADRs 0048–0053). Steps 5 and 6 have owner branches in its
[hand-off table](phase-8-plan.md#hand-off-from-phase-7-and-the-audit). One correction to ST3: automatic sale is not a
tick rule (the reference reads `autoSales` only in `SellState` opened from the debriefing), so it is not written twice.
