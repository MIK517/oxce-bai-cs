# Presentation foundation status

Phase 8 branch 1 (`claude/presentation-foundation`), from `main` after PR #86 (the audit's housekeeping and
correctness branch, `573f8594`). Plan: [Phase 8 branch 1](phase-8-plan.md#branch-1--presentation-foundation).
Decisions: [ADR 0048](decisions/0048-forecast-budgets-and-promotion.md) (part 1),
[ADR 0049](decisions/0049-presentation-layer.md), [ADR 0051](decisions/0051-input-actions-and-display.md),
[ADR 0053](decisions/0053-client-session-port.md); [ADR 0037](decisions/0037-host-authoritative-session.md) for the
session rules.

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-13): the Phase 8 plan, ADRs 0048–0053, this record; audited, findings closed |
| S1 forecast budgets as marks | Implemented (2026-12-13), audited, findings closed |
| S2 the session port | Implemented (2026-12-14), audited, findings closed |
| S3 the geoscape as a session client | Implemented (2026-12-14), audited, findings closed |
| S4 the presentation projection: interfaces and palettes | Implemented (2026-12-14), audited, findings closed |
| S5 the presentation projection: fonts, backgrounds, cursor | Implemented (2026-12-14), audited, findings closed |
| S6 the language service | Implemented (2026-12-14), audited, findings closed |
| S7 the Engine's strings to keys | Implemented (2026-12-14), audited, findings closed |
| S8 the surface tree and the screen base | Implemented (2026-12-14), audited, findings closed |
| S9 widgets 1 | Implemented (2026-12-14), audited, findings closed |
| S10 widgets 2 | Implemented (2026-12-14), audited, findings closed |
| S11a widgets 3a (`TextList` layout and drawing) | Implemented (2026-12-14), audited, findings closed |
| S11b widgets 3b (`TextList` scrolling, arrows and selection, `ScrollBar`) | Implemented (2026-12-14), audited, findings closed |
| S12 widgets 4 (`TextEdit`, `ProgressBar`, `redrawText`) | Implemented (2026-12-14), audited, findings closed |
| S12b widgets 4b (`ComboBox`, `Slider`) | Implemented (2026-12-14), audited, findings closed |
| S13 the compositor and the display (`Display`, `SlowTickClock`, `ScreenCompositor`) | Implemented (2026-12-14), audited, findings closed |
| S13b the legacy transition, the live debug option and a state's route to the display | Implemented (2026-12-14), audited, findings closed |
| S13c the display in the host (the SDL window and texture, the app's composition) | Implemented (2026-12-14), audited, findings closed |
| S14 the input action map (`LegacyKeyCodes`, `KeyBindings`, Game::run's input, `Cursor`) | Implemented (2026-12-14), audited, findings closed |
| S15 the screen harness and the screen inventory | Implemented (2026-12-15), audited, findings closed |
| S16 the battle's small screens on the layer, part 1 (`InfoboxState`, `ConfirmEndMissionState`, `AbortMissionState`) | Implemented (2026-12-15), audited, findings closed |
| S16b `BriefingState` and `NextTurnState` on the layer | Implemented (2026-12-15), audited, findings closed |
| S16c the battle client opening the layer's screens, their `BattleScreenBase` drawing removed | Implemented (2026-12-16), audited, findings closed |
| S16d the wave's briefing, the deaths' infoboxes and the next turn screen's battle values | Implemented and audited (2026-12-18), findings closed |
| S17 branch audit | Done (2026-12-19): audited in four parts (S0 to S7, widgets, display with input and battle screens, cross-cutting), findings closed |

## S0 — Planning (2026-12-13)

The maintainer's choices are in the plan's [goal and scope](phase-8-plan.md#goal-and-scope); the
[hand-off table](phase-8-plan.md#hand-off-from-phase-7-and-the-audit) gives every inherited item and audit finding one
owner branch.

**Audit.** An independent audit of the slice (`.agent-tmp/audit/phase-8-plan-S0.md`) found 3 High, 16 Medium and 12
Low; all are closed in the plan and the ADRs. The Highs: accessibility had no owner (now branch 12, with an ADR);
ADR 0048 part 1 still refused a budget mark found at a stage recheck (now it promotes the tick); automatic sale was
planned as a tick rule in branch 6, but the reference reads `autoSales` only in `SellState` opened from the debriefing
(now wholly branch 9). The Mediums changed: the exhausted forecast's pass on the shadow (ADR 0048), the counts (17,280
five-second ticks a day, 59 work-limit sentences sorted by return site), a generated screen inventory for the exit
gate, a testable play-through, the matrix closure, the ownership of the training, popup and first-base states, two
stale matrix rows, the layering exemptions' owners, the dependencies of branches 5 and 13, branch 1 split from 11 to
17 slices to fit the slice size, the transition between legacy and logical screens (ADR 0049), the walk sound's
inputs and the views' script fields and random source (ADR 0050), owned-asset snapshots kept out of the repository,
and the reference's display scaling options.

Not yet decided, for the slices to settle: the exact allow-list of client queries (S2). A reference layout probe (a
headless reference state dumping its widgets) was not built in S15: the structural tests pin the rectangles and
colours read from the reference's constructors and rulesets; it is reconsidered if a screen's layout disagrees in
manual comparison.

## S1 — Forecast budgets as marks (2026-12-13)

*Phase 8 branch 6 ([record](strategic-promotion-status.md)) deleted all that this section describes: the forecasts, their budgets, the marks, the stage points and the tests' switches.*

[ADR 0048](decisions/0048-forecast-budgets-and-promotion.md) part 1. No reference code: the budgets are the port's own
(the reference has no forecasts).

**Sorted by return site.** Of the 59 work-limit sentences, 58 are budgets: every return site compares a forecast's charge
with a budget built on `ForecastLimits.Budget` (`ForecastLimits.Work`, `ForecastLimits.ScriptCountBudget` and the world's
`MaximumWorldWork`, `MaximumMissionScriptChecks`, `MaximumSpawnLandWork`). The month's arc, mission and event script
counts, once a literal 4,096 in the scheduling preflight and its seams, are now `ScriptCountBudget` (the reference caps
none of them, audit M1). Their sentences are constants in `ForecastLimits` (the 28 that were
literals or local constants moved there by `.agent-tmp/s1/move.py`) and listed in `ForecastLimits.BudgetMarkReasons`,
which `tools/generate-refusal-inventory.py` reads into the mark class as it reads `CampaignWorld.WorldMarkReasons` (bound
248 to 191, mark 20 to 78). Two sites that shared a budget sentence with a bound were sorted: the craft populations of
`CraftPopulationBound` and `CraftTargetRemoval` only size forecast work, so their literal 1,000,000 became the budget; the
alien base and site populations over 100,000 in the monthly base processing are an identity bound and got their own
sentence ("Alien bases or mission sites exceed the supported population limit."). The one work-limit sentence left a
refusal is `CampaignWorld.WaveWorkReason`: an endless infiltration whose waves all spawn at once never ends in the
reference, and its 4,096-step bound is unscaled.

**Mark, stop, promote.** `CampaignHandlerTable.Preflight` takes a budget reason from any check as a mark and stops: the
checks after it would read a pass the exhausted forecast left incomplete. The promoted shadow runs with
`ForecastLimits.Unbudgeted` (an `AsyncLocal`, for the whole promoted tick, restages included): each budget is lifted to
1,000 times its bound (`ForecastLimits.UnbudgetedCeiling`), so its preflight builds the complete pass execution reads. A
refusal its preflight finds past a budget the real first preflight met refuses the tick with nothing changed; a budget
past its lifted ceiling, at the shadow's first preflight or a restage, refuses the tick too (audit H1: a product-shaped
charge such as the craft population reaches 2^62; audit M3: the region proof, the spawn land search and the research
branch enumeration do more work than the execution they prove). A stage recheck (`PreflightStages`) that meets a budget
drops the stage shadow and leaves the mark, and the dispatcher promotes the tick from its start; an unproven mark found
at a stage point, also before a budget mark there, stays a refusal (audit L3). The battle debriefing's research check and
the grant it guards run with the lifted budgets (`ForecastLimits.RunUnbudgeted`): past their ceiling, 1,000 times the bound,
the debriefing refuses as a promoted tick does (audit M2).

**Test switches.** `ForecastLimits.WorkBoundDivisor` is an `AsyncLocal`; `ForecastLimits.BudgetMarks` counts the
preflights that stopped at a budget in the flow. `PrivateStrategicOneDayTests` now divides the budgets by 2, 5, 10 … until
a preflight meets one and requires the divided day to stop where, and in the state in which, the undivided day stops; it
records the headroom (with the upper bound on the campaign budget's peak charge it gives, not the peak itself) and the
budget marks per save (2026-12-13: vanilla 1,000–5,000, Rosigma `Begining`
and `Early` 500, `Middle` and `_autogeo_` 5; every save meets a budget by 10,000 and completes its day).

**Tests.** `StrategicForecastBudgetTests`: the 58 budgets and the excluded bound; a month tick past a budget at its first
preflight and at its stage recheck is promoted, matches an unmarked control (events, state, random state), ran its check
unbudgeted on the shadow, and saves, reloads and continues like the control (`AssertContinuesLike`); a refusal behind an
exhausted budget refuses the tick on the shadow with nothing changed; a world campaign (the lifecycle fixture's landed UFO)
with every budget divided to nothing plays two hours by promotion like the control and reloads like it; the divisor
belongs to its async flow. Removing the budget mark (`IsBudgetMark` false) fails four of them. Added for the audit: a
shadow past its lifted ceiling (ceiling zero, `UnbudgetedCeilingOverride`) refuses the tick cleanly at its first
preflight and at a restage, and the campaign goes on (H1); an unproven mark before a budget at a stage recheck refuses
(L3); a month-end world with three mission scripts, an alien base and the lifecycle UFO, its budget classes divided down
to every small budget, marks the script count and world budgets, promotes each month and plays the next week like the
control (M1, M4); `BattleDebriefingFinishTests` finishes a battle and grants its research with every budget divided to
nothing (M2). In that world the month's first preflight already charges each forecast at least what the recheck after the
month level does, so no real forecast marks at the stage recheck there; the stage promotion is pinned by the synthetic
month test. The generator fails on a work-limit sentence that is neither a listed budget nor a named execution bound (L2).
`StrategicWorldTestSupport.AssertTimeBlocked` given a budget sentence now asserts the budget mark
(`AssertBudgetMarked`: the real preflight stopped at exactly that budget, then the tick was promoted and adopted; a caller
expecting a refusal on the shadow names it, audit L1), so the 44 fixture tests that pinned where a forecast charges keep pinning it; three that
asserted a repeated refusal or the base-population sentence were adapted. Command refusals with a budget sentence (the internal
fixture seams `AdvanceMonthlyWorldAlienBases` and `ScheduleMonthlyWorldMissions`/`Arcs`/`Events`) stay refusals: only a
tick preflight promotes, and the debriefing lifts its budgets.

## S2 — The session port (2026-12-14)

[ADR 0053](decisions/0053-client-session-port.md). No reference code: the reference's screens call the game directly; the
port is the host boundary of [ADR 0037](decisions/0037-host-authoritative-session.md).

**The port.** `ISessionPort` (`Oxce.Gameplay.Contracts`) is a command target and query provider with the player, `Busy`,
`ClockView`, `Battle`, `Submit` and `TakeEvents`. `Submit` returns an `IPendingCommand` (`IsOpen`, `TryTake`), which
`SessionRun` implements; `PendingCommands.Answered` is a result already answered, for a client over a bare command target.
`SessionClockView` is a value per call: the campaign's time (null while a command runs), speed, running, the halt reason,
whether the host lets time run (`TimeCanRun`) and busy; `Paused` is "halted or not allowed to run". `TakeEvents` is the
player's stream as an `ISessionClient` hears it (the player's view, another player's command left out, refusals never in
it), kept only after the first call asks for it, as `TakeHostNotices` does. `SessionHandle` implements the port.

**Queries by allow-list.** `SessionHandle.GetQuery` answers only the exact types of `SessionClientQueries.Types` (the
campaign overview, readiness, research and production, funding, the monthly report, event windows, containment, the
world, landings, base defense and interceptions), each behind the busy-refusing proxy; a busy session still refuses the
call first whatever the type. Left off: the battle's host queries (the player's own are `Battle`), `IBattleAiProgressQuery`
(the player reads `Battle.QueryRunProgress`), `IBattleOutcomeQuery` (the host's save guard), command targets, classes, and
an interface that merely derives from a registered one.

**The clients.** `BattleViewModel` submits its end of turn through `ISessionPort` (an interface test, no `SessionHandle`);
`CampaignUiSession` carries `Port`, which the logistics client's manual advance and the battle queries use. `Handle`
stays for the geoscape alone (its clock, notices and pump), which S3 moves to the port; `ForSession` still takes a handle
for the same reason. The battle client's `BattleSessionFeed` is built over the port in the app and reads
`ISessionPort.TakeEvents` at each `Take` (asked for at construction), so other players' turns reach the battlescape through
the one event stream; the feed attached as a session's `ISessionClient` stays for the tests that hand it events directly.
The geoscape's own session over a bare campaign sets `Port` with `Handle`, so the two cannot disagree.

**Layering.** `NamespaceLayeringTests` checks `Oxce.Engine` against `Oxce.Mods` by an allow-list (at S2 34 types: the linked
runtime rules, the mission zones, and the resolved resources the geoscape's images loaded from until S5)
and forbids `Oxce.Savegames`; a listed type no Engine type names fails `TheEngineModsListIsStillUsed`. The contracts' allowed
campaign types gain `ICampaignQueryProvider` and `CampaignTime` (the port's). `SessionDataContractTests` walks every
command and event type of `Oxce.Gameplay` through its records, value types and read-only lists and finds no delegate,
`object`, interface value, non-record class or foreign type; a planted pair proves it finds them. It walks the views a
screen reads through the port the same way: what the registered client queries and `IBattlePlayerQueries` return, and
`SessionClockView`, `SessionEvents` and `HostNotice`.

Tests: `SessionPortTests` (the allow-list, the pending result, the clock view, the event stream),
`SessionDataContractTests`, `NamespaceLayeringTests`; the halted clock view and the battle feed over a port are in
`SessionPortTests`. The battle client's tests (`BattleClientTurnTests`,
`BattleEndClientTests`) run their end of turn through the port.

## S3 — The geoscape as a session client (2026-12-14)

[ADR 0053](decisions/0053-client-session-port.md). No reference code (the reference's geoscape calls the game directly).

**The port gains the geoscape's host access.** `ISessionPort` adds `Revision` (the players' commands the host committed,
any player's; a refusal, an event-less clock request such as a cover report and the host's own commands do not count: the
clock's chunks, dogfight steps and extension commands reach the client as notices once a step ends, so a one-day step split
across frames is not drawn half done, as `GeoscapeState::timeAdvance` draws once per step; the revision moves even when the
player's view keeps nothing of a batch, and per-viewer revisions wait for multiplayer), `TakeHostNotices` (the host's clock and dogfight
steps, asked for by the first call) and `PumpWithoutHostLoop` (a client's frame for a host no host loop pumps; nothing
while one runs). `SessionHandle` implements them over `CampaignSession.Revision` (counted in `Broadcast`).

**The geoscape.** `GeoscapeClient` reaches the host through `CampaignUiSession.Port` only: clock requests by
`Port.Execute`, `Busy`, `TimeCanRun` from `ClockView`, the pump and the notices; `Time` is the `SessionClockView` of the
frame. A session with no port is refused with an `ArgumentException` (at construction and at a load): it never builds
a host; a refused load leaves the running session, its cover and its clock as they were. After its pump and notices each globe tick it compares `Port.Revision` with the revision its last refresh read
and refreshes from its queries when a player's command moved it (the event stream stays the battle feed's, one
reader). `GeoscapeClientSetup.Stopwatch` goes with the session it built; the composer's session takes the stopwatch.

**Composition.** `CampaignSession.HostLocal(commands, queries, stopwatch, player)` composes a single-player session over a
campaign or any command target (one that does not take the actor gets the command without it) and attaches its player;
the app's SDL command already composes its session and now passes `ForCampaign(local, local, local)`. `CampaignUiSession`
loses `Handle`, `Clock` and `ForSession`. The tests compose through `GeoscapeTestSessions.Hosted` (compatibility) and
`GeoscapeClientTests.Hosted(campaign)`, both `ForCampaign(port, port, port)` over `HostLocal`, so commands and queries go
through the port as the app's do.

**Layering.** `NamespaceLayeringTests` forbids `Oxce.Engine` the types `SessionHandle`, `SessionRun` and `SessionClock`.
S17 adds `CampaignSession`: `HostPumpedLoopClient` (the host loop wrapper) is the app's and the geoscape's `DogfightClock` constant is gone.

Tests: `GeoscapeClientTests.AnotherPlayersCommandMovesTheRevisionAndTheGeoscapeRefreshesFromItsQueries` (fails without
the revision poll), `TheHostsClockStepsDoNotMoveTheRevisionSoAStepSplitAcrossFramesIsNotDrawnHalfDone`,
`ALoadWithoutASessionPortIsRefusedAndTheRunningSessionKeepsItsCover`, `HostLocalAttachesTheGivenPlayer` and
`AGeoscapeWithoutASessionPortIsRefused`; the geoscape's compatibility classes run over composed sessions.

## S4 — The presentation projection: interfaces and palettes (2026-12-14)

Reference: `src/Mod/RuleInterface.cpp` (`getElementOptional`, `getElement`, `getBackgroundImage`), `Mod.cpp`
(`loadVanillaResources`' palettes, `loadBattlescapeResources`' TFTD palettes, `loadExtraResources`' custom palettes and
backups, `getRule`'s missing-rule message), `Palette.cpp` (`loadDat`, `initBlack`, `setColors`, `setColor`, `copyFrom`).

**Per-family registration (ST8).** `RuntimePresentationContent` is built from the presentation catalog and the virtual
files at both of its construction sites (a content build and a cache restore). Each family links through an
`IPresentationFamilyLink` listed in `PresentationFamilyLinks.Registered` and writes its own slot of a link target;
`RuntimeRuleLinker.Link` is not touched. A family S5 adds (fonts, backgrounds, the cursor) is one more registration.

**Interfaces.** `RuntimePresentationContent.Interfaces` holds each `interfaces` rule as a `RuntimeInterface`: palette,
parent, background, the battlescape theme's alternative, the research upgrades, music, the unresolved `GEO.CAT` sound
reference, and `RuntimeInterfaceElement`s whose unset values are `null` where the reference keeps `INT_MAX`.
`GetElement` throws the reference's missing-element message, `GetInterface` its missing-rule message (also for an empty
ID or `STR_NULL`, for which the reference returns null to callers that dereference it), and
`GetBackgroundImage` takes the first researched upgrade only with a saved game (a research predicate).

**Palettes.** `RuntimePalettes.Load` builds `Mod::_palettes`: the five game palettes from `GEODATA/PALETTES.DAT`,
`PAL_BATTLESCAPE` from palette 4 with its 16-colour grey gradient, `BACKPALS.DAT` (128 colours), TFTD's
`UFOGRAPH/D0-D3.LBM` replacing and adding the battlescape palettes with their back colour at 255, the `customPalettes`
rules in rule-ID order (a new target black; inline colours or a JASC file read as the reference's stream reads it), and
a `BACKUP_` copy of every `PAL_` palette. `setColor`'s black disambiguation (a colour past 15 equal to colour 0 raised by
one) is kept, since the palette values are what the indexed frames show; `setColors` leaves colour 0 transparent. A
JASC line is read as the reference's `ss >> r >> g >> b` with the variables kept across lines (a read at the line's end
or after a failure keeps the previous value, so a short file repeats its last colour).

Refusals (ADR 0049): a custom colour outside its palette, a JASC file on a palette of fewer than 256 colours and a
missing JASC file are error diagnostics `OXCE-MOD-0032` (`ModDiagnosticCodes.RefusedPresentationRule`); the rule is
skipped whole and the content does not reach `RuntimeLinked`. A cache restore, whose content linked cleanly, throws on
one. A missing `PALETTES.DAT` or `BACKPALS.DAT` leaves its palettes out, and `GetPalette` for one of them throws the
reference's file-map message.

Left out: the transparency lookup tables `loadExtraResources` builds from the battlescape palettes (the battle
renderer's, branch 3), the sound offset of an interface's `sound` (applied where sounds play) and the Engine's use of
the projection (S8 reads interfaces and palettes; S5, by the plan's row, moves `GeoscapeAssets`' palette and drops the
layering test's `Oxce.Mods.Files` and `Oxce.Mods.Resources` entries; branch 3 owns the transparency tables).

Tests: `RuntimePresentationContentTests` (interface projection and messages, background upgrades, the game palettes
and gradient, `BACKPALS.DAT`, the TFTD images, custom palettes with the disambiguation, the refusals, JASC parsing,
backups, the refusal diagnostics, the rule-ID order, the missing game files, and the projection through a content build
from a mod's files); `InstallationContentLoaderTests.PresentationInterfacesAndPalettesSurviveCompiledCache` (the cache
restore). Audit findings H1, H2, M3, M5 and L3 were each checked to fail on their pinned line before the fix.

## S5 — The presentation projection: fonts, surfaces, the cursor and the constants (2026-12-14)

Reference: `src/Engine/Font.cpp` (`load`, `init`, `getChar`, `getCharSize`), `Unicode.h` (`isPrintable`), `Mod.cpp`
(`loadConstants`' presentation keys, `resetGlobalStatics`' defaults, `loadExtraResources`' fonts, `loadVanillaResources`'
surfaces and `TEXTURE.DAT`, `loadExtraSprite`, `modResources`, `getFont`, `getSurface`), `ExtraSprites.cpp`
(`loadSurface`), `Surface.cpp` (`loadScr`, `loadSpk`, `loadBdy`, `loadImage`, `getPixel`, `setPixel`).

Three more registrations in `PresentationFamilyLinks.Registered`; the fonts, each surface and the globe's sets load on
first use, since the font images are large and most content builds never draw.

**Constants (ST5's presentation keys).** `PresentationSpecialRulesComposer` reads the `constants` section (a mapping or
a sequence of mappings, as `Mod::loadFile` takes it) into `PresentationConstants`: the five cursor colours
(`geoscapeCursor` and the others, defaults 252 and the battlescape's 144), `buttonPress`, the three `windowPopup`
sounds (a shorter sequence leaves the rest; an unset sound is `null`, the reference's default `GEO.CAT` index) as
`RuleIndexReference`s before the mod offset, and `extendedCurrencySymbol`. They reach the cache through
`PresentationSpecialRules.Constants`. ST5's rest, branch 14's by the plan's hand-off table, is every other
screen-facing global key of `Mod::loadFile` and `loadConstants`, none read yet: the Ufopaedia's `hidePediaInfoButton`,
`extraNerdyPediaInfoType` and `pediaReplaceCraftFuelWithRangeType`; the displays' `displayCustomCategories`,
`enableNewResearchSorting`, `showUfoPreviewInBaseDefense` and `flagByKills`; the geoscape's `selectBaseSound` (read since Phase 8 branch 5
S14) and `startDogfightSound` (since its S13); the constants' dogfight sounds `ufoFire`, `ufoHit`, `ufoCrash`, `ufoExplode`, `interceptorHit` and
`interceptorExplode`; and the battle's sounds, the inventory settings and `hiddenMovementBackgrounds`.

**Fonts.** `RuntimeFonts.Load` reads `Language/<fontName>`'s `fonts` list as `Font::load` does (the font's width,
height and spacing default each image's; images from `Language/` at their own size; a later font of an ID replaces the
earlier one) and `Font::init`'s glyphs: cells row by row, a monospace glyph its whole cell, otherwise the first to last
column holding a non-zero pixel (an empty cell keeps the reference's left -1, width 1). `RuntimeFont.GetChar` falls back
to `?`; `GetCharSize` keeps the reference's blank widths (a quarter for the non-breaking space, three quarters for a
tab, half otherwise, the whole cell when monospace). `GetFont` throws the missing-rule message. A missing font file
leaves no fonts (rule-only builds have none) and `GetFont` then throws the file map's message
(`FileRecord::at(Language/<fontName>): requested file not found.`), which the reference throws while loading; a missing
font image throws that message while the fonts load, as the reference's `loadImage` does. A font with no images, a
non-positive or too wide cell and a lookup with neither the character nor `?` (crashes in the reference) throw (ADR 0049).

**Surfaces (window backgrounds).** `RuntimeSurfaceCatalog` (S17; one `Lazy` per name) finds the geoscape's part of `Mod::_surfaces`:
`GEODATA/INTERWIN.DAT` (160x600), every `GEOGRAPH` SCR (raw, a short file leaving zeros), BDY and SPK at 320x200 under
its upper-case name, every single-image `extraSprites` pack (its first file at the file's own size, packs in type
order), then `modResources`: `ALTGEOBORD.SCR` mirrored ninefold from `GEOBORD.SCR` unless a mod supplies it,
`ALTBACK07.SCR` from the game file `GEOGRAPH/BACK07.SCR` with its rows moved down, and `BACK06.SCR`'s stat rows redrawn
for the `mana` setting (the projection takes `CampaignStart.Settings.Combat.ManaEnabled` at both construction sites).
A missing game file throws the reference's message when its surface is asked for: `FileRecord::at(...)` for
`INTERWIN.DAT` and `TAC00.SCR`, `Sprite <name> not found` for the three listed from the folder (ADR 0049). A surface is
built when it is first asked for, as `lazyLoadSurface` does by default, so a single-image pack whose file is missing,
undecodable or not named fails only that surface and no window decodes another mod's images. `GetSurface` otherwise
throws the missing-rule message (`Sprite <name> not found`).

**Globe sets and the geoscape.** `GetSurfaceSet` builds `TEXTURE.DAT` (32x32 frames of `GEOGRAPH/TEXTURE.DAT`) and
`GlobeMarkers` with their resolved `extraSprites` frames (the projection now takes the resolved resource catalog); a
subdivided cell is drawn into a frame of the set's size, `TEXTURE.DAT`'s 32x32 or the first `GlobeMarkers` pack's (S17).
A missing `GEOGRAPH/TEXTURE.DAT` throws the file map's message when the set is asked for.
`GeoscapeAssets.Load(presentation, globe)` reads `PAL_GEOSCAPE`, the textures and the markers from the projection
(`GetPalette` throws without `PALETTES.DAT`, where the old loader fell back to grey); `ReadDatFrames` and `Copy` moved to
`RuntimeImage`. The layering test's `Oxce.Mods.Files` and `Oxce.Mods.Resources` entries are gone; the Engine's
allow-list gains `RuntimePresentationContent`, `RuntimePalette`, `RuntimeSurfaceSet` and `RuntimeImage`.

Refusals: `GetSurface` for a surface `Mod::loadBattlescapeResources` owns (`TAC01.SCR`, and until S16 `TAC00.SCR`, the seven
battle `.PCK` borders, any `UFOGRAPH` SPK's name and BDY's derived name) throws `NotSupportedException` naming branch
3; `GetSurfaceSet` for any set but the globe's names branches 7 and 8 for the geoscape's and basescape's sets
(`BASEBITS.PCK`, `INTICON.PCK`, `SCANG.DAT`, the empty sets mods fill) and branch 3 for the rest. ADR 0049 and the
plan's hand-off table record them.

Tests: `RuntimePresentationResourcesTests` (glyph scanning, monospace cells, `?` fallback, character sizes, the font
replacement, a missing font file and image, the constants over the defaults, the GEOGRAPH formats and the single
image, the battlescape refusals, `modResources` with and without mana, the globe sets and the refused set, and the
moved frame helpers, after the audit: the missing game files' messages, a mod's `ALT` surfaces kept, the lowest-keyed
and later single image, an empty single image, the BDY name derivation, a whole-image globe frame, a fourth
`windowPopup` sound, an unmapped character's size); `GeoscapeAssetsTests` (`Load` from a public fixture, and its
throw without `PALETTES.DAT`); `InstallationContentLoaderTests.PresentationInterfacesAndPalettesSurviveCompiledCache` extended
with the constants, the mana-dependent `BACK06.SCR` and `TEXTURE.DAT` through the cache restore;
`NamespaceLayeringTests`.

## S6 — The language service (2026-12-14)

Reference: `src/Engine/Language.cpp` (the constructor's names, CJK and direction tables and the `wordwrap` option,
`fileNameToId`, `getList`, `loadFile`, `loadRule`, `loadString`, the three `getString`s), `Game.cpp` (`loadLanguages`),
`LanguagePlurality.cpp`, `LocalizedText.h` (`arg`), `Unicode.h` and `Unicode.cpp` (the tokens, `isLinebreak`, `isSpace`,
`isSeparator`, `isPrintable`, `convUtf8ToUtf32`, `replace`, `formatNumber`, `formatFunding`, `formatPercentage`).

**`Oxce.Core.Text`.** `UnicodeText` holds the tokens (`ColorFlip`, `SmallLine`, `CustomFormat`, the non-breaking space),
the code point checks `Text` uses, `ConvUtf8ToUtf32` decoding as the reference does without validation (`ToCodePoints`
for a string), `Replace` (the search resuming after each replacement) and the number formats: thousands split by
non-breaking spaces, a one-byte currency symbol leading and a longer one (in UTF-8 bytes) trailing, the minus first;
`FormatFunding` takes the symbol; the geoscape's windows call it with `PresentationConstants.CurrencySymbol`
(`GeoscapeClientSetup.CurrencySymbol`, S17).
`LanguagePlurality.GetSuffix` is the reference's table (English's rules for any other language). `LocalizedText.Arg`
replaces `{0}`, then `{1}`, ..., moving on also when a marker is absent (the non-const `arg` every call site takes).

**`RuntimeLanguage`** (`Oxce.Mods.Rulesets.Runtime`). `Resolve` is `loadLanguages`' choice: the option when its file
exists, else en-US; an empty option tries the system locale, then its language part, each only when supported and
present. `Load` reads the five folders' en-US and chosen-language files in lockstep per mod layer
(`VirtualFileCatalog.GetSlice`), each file's first entry's map when it is one, an empty value skipped, a map's entries
the `_<form>` keys, the tokens replaced; then the `extraStrings` rules, en-US's and the chosen language's, an empty value
kept. `GetString` returns the ID when it is empty or missing, a key known only in plural form as the language's form of
`uint.MaxValue` (`_many` in ru, uk and pl, `_other` elsewhere) with `{N}` left in place; the quantity lookup tries `_zero` for 0, the language's suffix, then `_other`, and puts the number
for `{N}`; the gender lookup appends `_MALE` or `_FEMALE`. `Wrapping` follows `wordwrap` (auto: letters for the CJK
languages; another value is kept as the reference keeps it, and S9's `Text` wraps by neither rule for it), `Direction` is always left to right (the reference's RTL list is empty). `GetList` is the language list of
the options screen; its caller passes the first layer's `Language` listing (`getVFolderContents("Language", 0)`).
A `language` option the catalog cannot look up (a `:` or a `..` segment) is a missing file, so en-US loads. `RuntimePresentationContent.LoadLanguage(UserOptions, systemLocale)` composes it from the content's
files and `Strings`; the caller writes `Id` back to the `language` option, as the reference does.

Left out: the reference's once-per-ID log warnings for a missing key and for a plural key read as singular (no
behaviour; branch 2's, with the log), `toHtml` (a debug export), `LocalizedText`'s const `arg`
(no call site takes it), `Unicode::convUtf32ToUtf8` (S12's `TextEdit` keeps UTF-32 code points and converts with `char.ConvertFromUtf32`, so no helper was needed), and the reference's raw-byte strings:
language files are decoded to UTF-16 first, so invalid UTF-8 becomes U+FFFD rather than the reference's
`convUtf8ToUtf32` reading (as `RuntimeFonts` does). `FormatNumber(long.MinValue)`, undefined in the reference, prints
its own minus sign after the leading one; `GetString` with an empty ID and a quantity looks the suffixed keys up as the
reference's release build does. Tests: `RuntimeLanguageTests` (lockstep order, fallbacks, plural forms per
language, wrapping, the list, arguments, the Unicode helpers, the projection's `LoadLanguage`).

## S7 — The Engine's strings to keys (2026-12-14)

Reference: ADR 0049's language paragraph (no reference code: the strings are the port's interim screens'; `LocalizedText::arg`
for the arguments).

**`PortStrings`** (`Oxce.Engine`) holds a `PORT_` key and its English for every line the port's interim screens show that
the reference has no string for: the battle screens' labels and key help (briefing, debriefing's cutscene line, ending,
inventory, medikit, the battlescape's panel, menu and aim lines), `BattleReplay`'s lines and impact names, the geoscape's
status lines and port windows (save and load, world entry, base placement, the battle start, the blocked clock, the
Ufopaedia and cutscene stand-ins, the intercept list's page action, a disabled dogfight weapon), and the logistics
client's messages, reports, headers and key help (`CampaignLogisticsScreen`'s messages are keys its client resolves).
`PortStrings.Get(localize, key, args)` answers the language's string when it defines the key (a language file or an
`extraStrings` rule may), else the English, else the key, with `{0}`, `{1}`, ... replaced (numbers invariant). Each
screen resolves through the localizer it already has (`BattleUiContext.Localize`, `GeoscapeClientSetup.Localize`, the
logistics client's, `GeoscapeNotifications`' `tr`); the battlescape now passes its localizer to `BattleReplay.From`.
Strings the reference has stay on their `STR_` keys: the end-turn and abort buttons draw `STR_END_TURN` and
`STR_ABORT_MISSION` (the reference's tooltips for them), the inventory's ground `STR_GROUND` and a wounded soldier
`STR_WOUNDED`. The layout's spacing stays in the call sites, not in the English. Data the screens show (rule IDs, names, codes) is not translated
here, and the refusal codes (`*Code` constants) stay diagnostics, not text. The logistics client's two default base
names (`PORT_FIRST_BASE_NAME`, `PORT_NEW_BASE_NAME`) are keys too, so a base's saved name follows the language at
creation; the reference's prefill from the mod's `baseNames*` lists is not followed by this interim client. The
plan's count (52 literals in nine files) was low: the move touched 16 Engine files and the table had 173 entries at S7. The
logistics client's drawn dates, funds, build days and item sizes are formatted in the invariant culture.

Left out: the reference's missing-key warnings (S6's open item, branch 2's) stay unreported. Tests: `PortStringsTests` (the
fallback order and arguments, the replay in a language, every `PORT_` key the Engine's sources use has English and every
English entry is used), `GeoscapeNotificationsTests.ThePortsOwnWindowsTakeALanguagesPortKeysBeforeTheirEnglish`; 
`BattleClientCombatTests.TheBattlescapeReplaysInItsLanguage` (the battlescape passes its localizer to the replay),
`CampaignLogisticsClientTests.TheClientsMessagesAndBaseNameAreLookedUpInItsLanguage` (the screen's message keys drawn as
their English, the first base's name in a language) and `GeoscapeClientTests.ThePortsLinesAreLookedUpInTheGeoscapesLanguage`.
Existing screen tests assert the English of the replay lines, the geoscape's status lines and windows and the
notifications; the key help, the panel and column headers and most logistics reports are checked only by being in the
table (a later edit of their English fails no test). The edits were made by `.agent-tmp/s7/edit.py` (exact-count
replacements).

**Audit.** `.agent-tmp/audit/presentation-foundation-S7.md`: 1 High, 3 Medium, 4 Low, all closed. H1: the literals left in
the inventory's feature labels, the medikit's, scanner's and mind probe's lines, the skill menu's costs, the dogfight's
minimise and self-destruct buttons, the wing help, the logistics client's assigned staff and the after-battle stand-ins
moved to keys. M1: the four strings above on their `STR_` keys. M2: the three tests above, each checked to fail with its
line reverted. M3: this section. L1: invariant formatting; L2: no English entry carries layout spaces; L3:
`CampaignLogisticsScreen.Message` documents that it holds a key or a reason. Moved by `.agent-tmp/s7fix.py`.

## S8 — The surface tree and the screen base (2026-12-14)

Reference: `src/Engine/Surface.cpp` (the constructor, `draw`, `blit`, `copy`, `invalidate`, `resize`, `setWidth`,
`setHeight`, the visibility flags and the virtual colour setters), `InteractiveSurface.cpp` (all of it), `State.cpp`
(`add` in both forms, `setInterface`, `centerAllSurfaces`, `lowerAllSurfaces`, `applyBattlescapeTheme`, `handle`, `think`,
`blit`, `hideAll`, `showAll`, `resetAll`, `setModal`, `setStatePalette`, `setStandardPalette`, `setCustomPalette`,
`resize`, `recenter`), `Mod::getRule`'s empty-name rule, `SavedBattleGame::setPaletteByDepth`, `Screen::getDX` and
`getDY`, `Palette::blockOffset`.

**`Oxce.Engine.Widgets`** (the reference's `Interface` is a reserved word for the analyzers) holds the layer.
`Surface` is a position and an 8-bit buffer (`Oxce.Rendering.IndexedSurface`; `null` while the surface has no area, which
the reference allocates empty), redrawn by `Draw` when invalidated (a size change invalidates and keeps the overlap) and
blitted with colour 0 transparent unless invisible or hidden; `Copy` takes the overlap of another surface by position. The
virtual `SetColor`, `SetSecondaryColor`, `SetBorderColor`, `SetHighContrast` and `InitText` do nothing until a widget
overrides them, and `ApplyBattlescapeTheme(element, background)` stands for the reference's `dynamic_cast`s in
`applyBattlescapeTheme` (a window's background, a list's and a combo box's arrow colour), with the background asked for
only by a widget that takes it. `InterfaceAction` is `Action` in logical coordinates: the pointer comes in already mapped
(S13 and S14 map the window), the relative position subtracts the handling surface's, and the held buttons stand for
`SDL_GetMouseState`. `InteractiveSurface` ports `handle` whole (hover in and out, a list button's presses and releases as
the pointer moves, press, release and click per button with the any-button handler first, keys only while focused with
a key's own handler skipped under Ctrl, Alt or Shift, `SDLK_UNKNOWN` never hooked), `unpress` (a left release with no
pointer, also when hidden by `SetVisible(false)`) and the hooks; a handler is a delegate bound to its screen. The
reference's `unpress(0)` calls the release handler through a null state (a crash if the handler touches it); the port
runs it on the handler's own screen. The relative pointer position is logical: a widget port drops the reference's
`/ getXScale()` and `/ getYScale()` divisions of it (`TextList`, `ScrollBar`, `Slider`) and must not scale it again.

`ScreenState` is `State` for the layer's screens over a `ScreenContext` (the presentation projection, the language, the
base resolution whose `DX` and `DY` centre a 320x200 layout). `Add` gives a surface the state's palette and, with a
language, `FONT_BIG`, `FONT_SMALL` and the language; with an element ID and category it applies the element as `add`
does (size and position only with a parent and both values set, TFTD mode, colours truncated to a byte). `SetInterface`
picks the palette (the rule's, the parent's, `PAL_GEOSCAPE`; a battle's depth palette with `battleDepth`) and the
`palette` element's background block, which `SetStandardPalette` copies from `BACKPALS.DAT` to colours 224–239 after
`blockOffset`'s byte truncation; it sets the cursor colour of the palette's kind from the constants. Where the reference
reads undefined memory the port throws: a background block past the file's 128 colours, a custom palette of other than
256 colours, a standard palette of other than 256 colours (`BACKPALS.DAT` named as an interface palette). A missing
category, parent or `mainMenu` rule is the reference's `Interface <id> not found`; an empty name and `STR_NULL` are no
rule. A new state starts with the cursor's current colour (`ScreenContext.CursorColor`, 0 at start) and `Init` gives the
cursor the state's, as `State`'s constructor and `init` do. `Tr` (with a quantity or a gender) and `TrAlt` (`_<n>` for an
alternative above 0) read the context's language, refused while none is loaded.

Left out, for the slices that own them: the rest of `State::init` (the screen's and cursor's palette are S13's
compositor, the interface's sound and music the audio branch's, the windows' invalidation S9's `Window`),
`setWindowBackground` and `setWindowBackgroundImage` (S9's `Window`), `redrawText` (done in S12, once `Text`, `TextButton`,
`TextList` and `TextEdit` of S9 to S12 exist), `hasOnlyOneScrollableTextList` (S11), `getCursorX` and `getCursorY`
(S14's cursor), `setModPalette` (S13), `BattlescapeButton`'s `copy` and `initSurfaces` in `add` (S10), `SurfaceCrop`
(S9's `Window`, S11's `TextList`), the shade blits (S9's `NumberText`, S10's `BattlescapeButton`; `IndexedSurface` has
`Crop` and `BlitShaded`) and the drawing primitives (the widgets add what they use, over `IndexedSurface`'s). Nothing calls the layer yet, so nothing is refused at run time.

Tests: `ScreenStateTests` (the surface's resize, blit, visibility, empty area and copy; clicks, hovers, the any-button
order, unpress on hiding, keys and modifiers, list buttons; `add` with and without a parent and an unknown category;
`setInterface`'s palette, parent, background block and its byte truncation, `alterPal`, the battle depth, the cursor
colours and the missing rules; the custom palette, centring, lowering and resizing; the top-first and modal action
order; the battlescape theme and its `TAC00.SCR` default; `MouseOver`, `IsButtonHandled`, `STR_NULL`, the starting
cursor colour and `Init`, `InitText`'s fonts and language, `Tr` and `TrAlt`, `Think`, `Blit` and `ToggleScreen`). `NamespaceLayeringTests`' Engine Mods list gains `RuntimeFont`, `RuntimeInterface`,
`RuntimeInterfaceElement`, `RuntimeLanguage` and `PresentationConstants`.

## S9 — Widgets 1 (2026-12-14)

Reference: `src/Interface/Window.cpp`, `Text.cpp`, `Frame.cpp`, `Bar.cpp`, `NumberText.cpp` (all of each), `State.cpp`
(`setWindowBackground`, `setWindowBackgroundImage`, `init`'s window loop), `Timer.cpp` (`start`, `stop`, `think` with a
surface handler), `Surface.cpp` (`drawRect`, `setPixel`'s bounds, `offset`, `blitNShade`), `SurfaceCrop::blit` and
`ShaderCrop`.

`Window` draws the five shaded rectangles (the thin border's own pattern and its two corner pixels, high contrast doubling
the steps), the inner colour, and the background cropped to the inside at the window's first screen position (`SetDX`,
`SetDY`); `SurfaceCrop`'s whole-image case (both sizes 0) is kept. A popup (`WindowPopup`) hides the window, takes the
state's full-screen flag until it ends, hides the state's surfaces on the first `Think` and grows by `PopupSpeed` per
10 ms step of a `WidgetTimer` (`Timer::think` with a surface handler: once per think, then restarted now) on
`ScreenContext.Clock`; the last step shows the surfaces and gives the flag back. A popup without a state, which the
reference dereferences, throws (ADR 0049 records it). The popup sound is `ScreenContext.WindowPopupSound`, called on the first step unless the
window is muted (`Mute`); the audio branch (5) sets it and picks one of the three sounds with its own random source, as
`RNG::seedless` does. `ScreenState.Init` invalidates every window, `SetWindowBackground` takes the interface's background
(the caller passes `isResearched`) and `SetWindowBackgroundImage` the named surface; the battlescape theme gives a window
its background.

`Text` (an `InteractiveSurface`) keeps the big and small fonts and the language from `InitText`, draws small by default,
falls back from big to small when the text does not fit unless it ends in a full stop, and processes the text as the
reference does: line widths and heights, word wrapping at the last space or separator (`ignoreSeparators`), letter
wrapping for a language that wraps letters, the first line's indentation and the wrap indent as tabs, `{SMALLLINE}`
switching to the small font, a custom-format token padded with zeros at the end, and the reference's quirks kept (the
indent's width counted on the line it ends, the letter after a wrap measured twice). `Draw` shifts each glyph's pixels to
the colour (`PaletteShift`: times three in high contrast, mirrored around 3 when inverted), with the colour flip and the
custom-format colours, horizontal and vertical alignment and the right-to-left branch (unreachable: `Language::_rtl` is
empty in the reference); `DebugUi` stands for `Options::debugUi` (now read from `Text.Ui`, the context's `ScreenContext.Ui`,
which S13c's composition sets from the options). The wheel scrolls a
scrollable text taller than the widget (`Text.WheelUp` and `WheelDown`, the SDL 1.2 codes). `Frame` draws its thickness
with the block's darkest shade around a thick border (a 0-wide square is skipped as SDL skips it), `Bar` its border,
values and stacking with SDL's `Uint16` sizes, and `NumberText` its 3x5 digits (bordered with shades 11 and 8) offset to
the colour. `Surface` gains `DrawRect` and a bounds-checked `SetPixel`.

Left out: the window's popup sound itself and `State::init`'s muting of windows under the interface's own sound (the
audio branch); nothing calls the widgets yet, so nothing is refused at run time.

Tests: `WidgetsTests` (big-to-small fallback and the full stop, word and letter wrapping, indentation, separators, the
custom-format padding, colour shift, contrast, inversion, colour tokens, alignment, the debug bounds, wheel scrolling; the
window's border, thin border, contrast, inner colour and background crop, the popup's hiding, steps, sound, muting and
end, the state's window backgrounds, `Init` and the theme; the frame's shading and thick outline, the bar's fill order
and border, the number text's digits, border and offset). `NamespaceLayeringTests`' Engine Mods list gains
`RuntimeFontGlyph`, `RuntimeFontImage`, `TextDirection` and `TextWrapping`.

Audit fixes: a custom-format token followed by one code point zeroes it as the reference's resize does; `DrawRect` and
the thin border's sizes wrap as SDL_Rect's `Uint16` (a negative size fills to the edge); tests for `{SMALLLINE}`, the
timer's restart without catch-up, vertical and both-way popups, the whole-image crop and the thin border's wrap.

## S10 — Widgets 2 (2026-12-14)

Reference: `src/Interface/TextButton.cpp`, `ToggleTextButton.cpp`, `ImageButton.cpp`, `ArrowButton.cpp`,
`BattlescapeButton.cpp` (all of each but `TextButton`'s combo box), `State.cpp` (`add`'s battlescape button),
`Surface.cpp` (`invert`).

`TextButton` draws the five bevel rectangles with their two corner pixels (high contrast doubling the steps, a geoscape
button's clipped corners), inverts around the colour plus 3 (plus 2 for a geoscape button) while pressed or, in a group,
while it is the group's selected button, and blits its centred, word-wrapped small `Text` (`Label`) inverted with it; an
element's `color2` is the text's colour (`setSecondaryColor`). A left press in a group selects the button and redraws
the old selection and it before the handlers run. A group is a `WidgetGroup<T>` (the reference's `TextButton **`): the
screen sets the first `Selected`, and a left press on a grouped text, image or battlescape button moves it there. `PressSound` stands for `TextButton::soundPress`: `ScreenState.Add` points
every text button at `ScreenContext.ButtonPressSound`, which the audio branch (5) sets; it plays for a handled press
outside a group other than the wheel. `ToggleTextButton` toggles on a left or right press through a group of its own,
skipping `TextButton`'s press, with the invert colour drawn and inverted around it plus 4; a colour never set is the
reference's -1 as a byte (255). `ImageButton` inverts its image around the colour plus 3 while a handled press holds it,
in a group on a left press (the old selection back, this one selected and inverted), and on `Toggle`. `ArrowButton` draws the bevel
and the six arrow shapes, and with a list (`IArrowScrollList`, which S11's `TextList` implements) handles only the left
and right buttons, scrolls a step every 50 ms of a `WidgetTimer` while the left button holds it (the clock is the
constructor's until `ScreenState.Add` gives it `ScreenContext.Clock`), a step with the wheel and to the end on a right click.
`BattlescapeButton` keeps a pressed copy (`InitSurfaces`: a custom surface's shade-0 blit, TFTD's colour table, or the
inversion around the colour plus 3) blitted while inverted, by the copy's own visibility as in the reference; it inverts
on a press in TFTD mode or click inversion, in a group, and on `Toggle` in TFTD mode, toggle inversion or while inverted.
`ScreenState.Add` with an element cuts a battlescape button from its parent (`Copy`) and makes its copy. `Surface` gains
`Invert`; `InteractiveSurface` gains `LeftButton` and `RightButton`.

Refused where the reference dereferences unchecked: a grouped image or battlescape button pressed while the group has no
selection, an inverted battlescape button without its copy, a battlescape button added without a parent, an arrow
button's timer firing without a list (ADR 0049 records them). Left out: `TextButton::setComboBox` and its `isButtonHandled` (S12b's `ComboBox`),
the press sound itself (the audio branch). Nothing calls the buttons yet.

Tests: `WidgetButtonsTests` (the text button's bevel, press, contrast, geoscape look, group, sound and resizing; the toggle
button's presses, invert colour and unset colour; the image button's press, release, toggle, group and empty group; every
arrow shape, the arrow's timer, wheel, right click and handled buttons; the battlescape button's cut from its parent with
TFTD's table, the inversion and custom copies, the blit while inverted and hidden, the inversion modes, the group and the
refusals). `ScreenStateTests.Context` and `WidgetsTests`' fonts are internal for them.

Audit fixes: a left press on a grouped text, image or battlescape button selects it (`*_group = this`); a text button
takes `SetSecondaryColor` as its text colour; `ScreenState.Add` gives an arrow button the screen's clock; the crash
refusals are in ADR 0049; tests for the selection, the label drawn and inverted, `SetTextColor`, the wheel-down sound,
`SetShape` and `ArrowShape.None`, the scroll without a list and `SetY` moving the copy.

## S11a — Widgets 3a: `TextList` layout and drawing (2026-12-14)

S11 is split for size (`TextList.cpp` 1405 lines, `ScrollBar.cpp` 327). Done: `Oxce.Engine.Widgets.TextList` as
TextList.cpp lays rows out — `addRow` (flooding's 340-pixel cells, margin, the alignment map, high contrast, big or small,
the vertical margin, word wrapping into one physical row per line, dots with `.` between columns and spaces at the ends
by the unsigned width loop, condensed columns, the row height applied only to given cells), `removeLastRow`,
`setColumns`, `setAlign`, the colour, contrast, palette and font setters, `initText`, `setHeight` and `updateVisible`, the
cell accessors, `clearList` and `draw`. Tests: `WidgetTextListTests`. The rest is S11b's, below.

## S11b — Widgets 3b: `TextList`'s scrolling, arrows and selection, and `ScrollBar` (2026-12-14)

Done: `TextList` implements `IArrowScrollList` with `scrollUp`, `scrollDown` (one row, `howMany`, the wheel's
`MousewheelSpeed` for `Options::mousewheelSpeed`, or to the end), `scrollTo` (clamped to the last full page, drawn at
once), `setScrolling`'s flag as `Scrolling`, `getScroll` and `clearList`'s scroll to the top. Tests:
`WidgetTextListTests` (`ScrollingMovesByRowsWheelOrToTheEndsAndClamps`, `AListThatFitsDoesNotScroll`). Then the big up
and down `ArrowButton`s (`Up`, `Down`; 13 by 14, `scrollPos` right of the list, the down one 14 above the bottom, the
list their `IArrowScrollList`), `updateArrows` (shown while the physical rows outnumber the visible ones; after
`addRow`, `removeLastRow`, `updateVisible` and `scrollTo`), `setScrolling` with the position, `setX`, `setY` and
`setHeight` moving them, `setColor` and `setPalette` reaching them, `think` and `blit` passing to them. Tests:
`TheArrowButtonsSitBesideTheListAndFollowIt`, `TheArrowButtonsShowWhileTheRowsOutnumberTheVisibleOnesAndScrollTheList`.
`ScreenState.HasOnlyOneScrollableTextList` as `State::hasOnlyOneScrollableTextList` (test
`AScreenHasOnlyOneScrollableTextListWhenExactlyOneOverflows`). Then `ScreenState.Add` giving a list's `Up` and `Down`
the screen's clock (the reference's `slowTick` is global; the arrow columns' buttons follow `Up`'s), `handle` passing
to the list, its buttons and the arrow buttons of the rows on screen (a partly visible first row's left out),
`mousePress`'s wheel (`MousewheelSpeed`, `ChangeValueByMouseWheel` keeping it off the arrow columns' edges,
`setNoScrollArea`), and the arrow columns (`setArrowColumn` with `ArrowOrientation` and the edges, a small left and
right `ArrowButton` per row in `addRow` with the stored click, press and release handlers, `removeLastRow` dropping
them, the `onLeft`/`onRightArrow` setters reaching existing rows, `setArrowColor`, `unpress`, `think`, `setPalette`, and
`blit` placing them at their rows and drawing those whose first line is on screen). As in the reference, `clearList`
keeps the arrow buttons. Tests: `TheWheelScrollsByItsSpeedOutsideTheNoScrollAreaAndTheArrowsEdges`,
`AnAddedListsButtonsTakeTheScreensClock`, `HandlePassesTheActionToTheDownButton`,
`TheArrowColumnGivesEachRowALeftAndRightArrowWithTheHandlers`, `TheArrowRowsShownGetTheActionsAndUnpressReachesThem`,
`TheWheelDoesNotScrollOverTheArrowColumnWhenItChangesValues`. Then selection: `setSelectable` as `Selectable`,
`setBackground`, the selector made with the fonts, `mouseOver` picking the physical row under the cursor (logical
coordinates, no y scale) and showing the selector over a copy of the background darkened by `offsetBlock` (-10, or -5
with high contrast), half height where the list's edge cuts the row, `mouseOut` hiding it, `mousePress`, `mouseRelease`
and `mouseClick` only on a row, `getSelectedRow` (-1 for the reference's unsigned -1), and `blit`, `setX`, `setY` and
`setPalette` reaching the selector. A selectable list without a background throws `InvalidOperationException` where the
reference copies a null surface. Also `setBorderColor` and the battlescape theme's border colouring the up and down
buttons. Tests: `ASelectableListHighlightsTheRowUnderTheCursorOverItsBackground`,
`ARowCutByTheListsEdgeGetsAHalfHeightSelectorAndNoBackgroundIsRefused`,
`TheBorderAndTheBattlescapeThemesBorderColourTheArrows`. Then `Oxce.Engine.Widgets.ScrollBar` as ScrollBar.cpp keeps it
(the track one pixel in and two narrower, copying the list's background darkened by `offsetBlock(-5)`; the thumb's
bevelled hollow square with its corner pixels, sized `ceil(visible * height / rows)` at `floor(scroll * height / rows)`
with SDL_Rect's Uint16 sizes, not hollowed under 7 pixels (a 1-pixel thumb wraps and is); redrawn at every blit; the left press grabbing the thumb at
the cursor or centred on it off the thumb, the drag scrolling by fmath's `Round` and `Clamp` while pressed, the release,
the wheel scrolling the list) and the list's `ScrollBar` between its buttons (`max(down.y - up.y - up.height, 1)` high;
`setX`, `setY`, `setHeight`, `setScrolling`, `setColor`, `setHighContrast`, `setArrowColor`, `setBorderColor`,
`setPalette`, `setBackground`, `updateArrows` (shown with the buttons, and blitted onto the list's own buffer as the
reference does), `think`, `handle`, `blit`, `ScrollbarColor`, `IsScrollbarVisible`; `Surface.DrawRect` and `SetPixel`
are now `protected internal` for its thumb). A scroll bar drawn or given the wheel without a list throws
`InvalidOperationException`. Then Page Up and Down in `handle`, scrolling by the visible rows when the rows overflow and
the screen has only one scrollable list (`HasOnlyOneScrollableTextList`, which `ScreenState.Add` sets) or the game
cursor is over the list (`IsMouseCursorOverMe`, edges included, over `CursorPosition`); the key is tested first, both
tests being side-effect free. Page Up or Down on an overflowing list not added to a screen throws
`InvalidOperationException`; with several scrollable lists and no `CursorPosition` (S14's cursor) it throws
`NotSupportedException`. Also refused with `NotSupportedException` where the reference reads past its vectors: a scroll
left past the rows by `RemoveLastRow`, and a row added before `SetArrowColumn` whose arrows are read. `ScrollTo` of a
negative goes to the last page, as the reference's `size_t` does. The key codes are SDL3's (`TextList.KeyPageUp`, `KeyPageDown`) as the actions carry them.
Tests: `TheScrollBarSitsBetweenTheButtonsFollowsTheListAndTakesItsColours`,
`TheScrollBarShowsWithTheButtonsAndDrawsAHollowThumbAtTheScroll`, `AShortThumbIsNotHollowedAndTheTrackDarkensTheBackground`,
`DraggingTheThumbScrollsTheListAndTheWheelOverTheBarScrollsIt`, `AScrollBarWithoutAListIsRefused`,
`PageUpAndDownScrollByTheVisibleRowsOnTheOnlyScrollableList`, `WithSeveralScrollableListsPageDownScrollsTheListUnderTheCursor`, and after the audit `AScrollLeftPastTheRowsIsRefused`,
`RowsAddedBeforeTheArrowColumnAreRefusedWhereTheirArrowsAreRead`, `ThinkRunsTheHeldButtonsScrollTimers`,
`HandlePassesTheActionToTheUpButton`, `TheDragRoundsHalfAwayFromZero`, `TheTrackAndThumbFollowTheBarAndTheTrackIsBlitted`,
`TheThumbIsHollowedFromSevenPixels`, `ScrollToAndScrollUpStopWhenScrollingIsOff`, `TheSelectorDarkensByTenOrFiveWithHighContrast`,
`AWrappedRowCutAtTheTopGetsAHalfHeightSelectorAtTheListsTop`, `ScrolledArrowsSkipAPartlyShownFirstRowAndStartAtTheScroll`,
`TheArrowColumnsHandlersPaletteAndUnpressReachEveryRow`, `SetBigAndSetSmallRebuildTheSelectorAtTheFontsHeight`,
`ASelectableListReleasesAndClicksOnlyOnARow`, `AddingWithAnElementGivesTheListTheScreensClockAndTest`,
`ALeftPressOnAScrollBarWithoutAListIsRefused`.
Left out: the combo box's parts (`setComboBox`, the selector's and track's palette offset, `mouseClick`'s selection;
S12b), the options behind `MousewheelSpeed` and `ChangeValueByMouseWheel` and the cursor behind `CursorPosition` (S14).

## S12 — Widgets 4: `TextEdit`, `ProgressBar` and `redrawText` (2026-12-14)

Split for size: `ComboBox` and `Slider` (766 reference lines with their hand-offs) are S12b's.
Done: `Oxce.Engine.Widgets.TextEdit` as TextEdit.cpp keeps it, over its `ScreenState` (the reference's `_state`):
unfocused at start; `setFocus` putting the caret at the end, starting the 100 ms blink on `ScreenContext.Clock`, the key
repeat (`ScreenContext.KeyRepeat`, a hook S14 sets for `SDL_EnableKeyRepeat`) and, modal by default, the screen's modal
surface, undone on losing it; `handle` dropping a modal focus on a mouse press outside; `Release` for the destructor
(key repeat off, modal cleared); the text and caret setters (`setBig`, `setSmall`, `initText`, `setWordWrap`,
`setInvert`, `setHighContrast`, the alignments, `setColor` for both and `setSecondaryColor` for the text, `setPalette`);
`setText`/`Content` over UTF-32; `draw` (the picked character appended while blinking under `KEYBOARD_OFF`, the colour's
fill when an enter handler is set and `DrawBackground`, the caret after the characters before it by the alignment,
right-aligned one pixel right of where Text.cpp draws the line, as in the reference); `mousePress` (focus, or the caret
by the characters' halves in logical coordinates); `keyboardPress` with `ScreenContext.KeyboardOn` for
`Options::keyboardMode` (S14 sets it): the picker's Up, Down, Left and Right, or the caret keys, Backspace, Delete,
Escape clearing then entering, Enter leaving when there is a value or an enter handler, and a typed character
(`InterfaceAction.Unicode`, new, which S14 fills from text input) inserted when `TextEditConstraint` allows it and it
fits the width; the change handler after every key, the enter handler after an enter. Audit fixes: the font is read per measured character, so an empty focused edit draws and takes a press before `InitText` as in the reference; non-scalar characters refused (below). Key codes are SDL3's
(`TextEdit.KeyLeft` and the rest). A character measured before `InitText` throws `InvalidOperationException` (ADR 0049).
`ProgressBar` as ProgressBar.cpp draws it (border or colour plus 4, transparent inside, fill by value percent with
SDL_Rect's Uint16 sizes; `setBorderColor` not redrawing). `ScreenState.RedrawText` as `State::redrawText` (the app's
caller is S13's). Tests: `WidgetTextEditTests`.
Left out: nothing of these three; `ComboBox` and `Slider` are S12b's.

## S12b — Widgets 4b: `ComboBox` and `Slider` (2026-12-14)

Done: `Oxce.Engine.Widgets.ComboBox` as ComboBox.cpp keeps it, over its `ScreenState`: the button (hooked by
`TextButton.SetComboBox`: label 6 pixels left, the left button only, a press toggling the list), the 11x8 arrow of two
nested triangles (`color + 1`, skipping 256, and `+ 2` truncated to a byte), the thin-bordered window and the selectable,
centred, one-column list below or above the button; `SetX`, `SetY`, `SetPalette`, `InitText`, `SetBackground`,
`SetColor`, `SetHighContrast`, `SetArrowColor` and the battlescape theme's border; `Selected` and `SetSelected` (the
reference's unsigned -1 kept as -1; a selection past the rows leaves the button's text), `HoveredListIndex` (the selection when the open list has no row under the cursor, ADR 0049), `SetText`,
`SetDropdown` (at most 10 rows of the button's font, fewer past the bottom of the 200-pixel screen centred in
`ScreenContext.BaseHeight`), `SetOptions` (translated or raw); `Blit`, `Handle` (button, list, box; a press outside the
box and its open dropdown closing it; the change handler after a list click closed it), `Think`, `Toggle` (the screen's
modal while open; the selection scrolled mid-list with the unsigned comparison) and the list's mouse handlers.
`TextList.SetComboBox`/`ComboBox` (the selector shifted `+1` from `Palette::backPos` instead of darkened, unless high
contrast; a left click on a row selecting the physical row and closing the box) and `ScrollBar`'s track likewise.
`Slider` as Slider.cpp keeps it: "-" and "+" texts, the frame track, the 10-pixel thumb button (never handled, as the
reference's call is commented out), the range either way round, `SetValue` clamping, `SetPosition` flooring, `SetX`
passing the double position to `setValue(int)` as the reference does, the left press grabbing at the thumb or by its
middle, the drag by fmath's `Round` and `Clamp` with the change handler per step. `ScreenState.Add` gives a combo box's
button and a slider's thumb the screen's press sound, and the combo box's list's buttons the screen's clock and its
`HasOnlyOneScrollableTextList`. Refused (ADR 0049): `SetDropdown` before `InitText` and translated options before it
throw `InvalidOperationException`; a dropdown starting past the screen's bottom or of a font with no row height, and a
slider drag on a track exactly as wide as its thumb, `NotSupportedException`; a null state `ArgumentNullException`.
Tests: `WidgetComboBoxTests`.
Left out: nothing of the two; the hovered index's 64-bit quirk is replaced as ADR 0049 records.

## S13 — The compositor and the display (2026-12-14)

Done: `Oxce.Engine.Widgets.Display` as Screen.cpp keeps the display without its SDL surfaces: `DisplaySettings` from the
user options (`displayWidth`, `displayHeight`, `fullscreen`, `borderless`, `allowResize`, `keepAspectRatio`,
`nonSquarePixelRatio`, the three `cursorInBlackBands*` options, `geoscapeScale`, `battlescapeScale`), the base resolution
starting at the display's size (main.cpp), `UpdateScale` with its eleven `ScaleType`s (the doubles truncated, the 1.2
pixel ratio, never under 320x200, the base resolution changed only when asked) into `GeoscapeBase` and `BattlescapeBase`,
`ResetDisplay` (the frame taking the base resolution, `ScreenContext.BaseWidth` and `BaseHeight` with it, the scales,
the black bands of `keepAspectRatio` with the pixel ratio unless resizable, and the cursor's bands and scale by the window
mode's option), `ToLogical` (Action's band and scale), and `Resize` (Game::run's `SDL_VIDEORESIZE` with `allowResize`:
the display size, both scales unchanged in the base, each state's `Resize` from the bottom, the reset). `SlowTickClock`
as Timer.cpp's `slowTick` with its four fractional bits and first-reading quirk, and `GameSlowSpeed` cycled 1, 5, 15 by
`CycleSlowSpeed` (Screen::handle's Alt+F8). `ScreenCompositor` as Game.cpp's stack and drawing: `Push`, `Pop` (released
at the next cycle, each text edit's `Release` newest surface first, as `State::~State` deletes them), `SetState`,
`BeginCycle` (the top's `Init`, `ResetAll`), `Handle` (`ScreenActionResult`: `Refused` without handing the action out
until the changed stack's top is initialised, the host keeping it queued; `StackChanged` after the top changed the
stack), `Think`, `RedrawText` (the top's), `SetPalette`, and `Draw` (nothing new while uninitialised; else the
base-resolution frame kept until that changes, cleared, drawn from the topmost full screen up, the bottom state when none
is). `ScreenState.Init` pushes the state's palette to the screen first, as `State::init` does, through the new
`ScreenContext.ScreenPalette`, which the compositor sets to its `SetPalette` (so a direct `Init` call and a state's own
palette change reach it). Refused (ADR 0049): `Push` of a state already on the stack and `Pop` of an empty stack throw
`InvalidOperationException`. Tests: `ScreenCompositorTests`.
Left out, for S13b: the legacy transition (a 640x400 legacy screen at the bottom of the drawn stack, logical screens
doubled and centred over it, its indices remapped by a 256-entry nearest-colour table to the top's palette); the SDL
host drawing a `Display` (the high-pixel-density window flag, the texture recreated on a frame size change, the frame
drawn into the bands by `ScaleX`/`ScaleY` instead of SDL's letterbox, the mouse mapped by `ToLogical`, window modes and the saved window position live from the options, Alt+Enter's fullscreen toggle); the
app's composition (`ScreenContext.Clock` from a `SlowTickClock` on SDL's ticks; `Text.DebugUi` from `debugUi` and
Ctrl+U's toggle with `ScreenCompositor.RedrawText`: the plan leaves the design open, and the audit's advice is a shared
live option read at draw time and handed down `InitText`, which every inner text already receives, not a copy at
`Add`; the language loaded at start and on an options change). A state's route to the `Display`: the reference's
states set the base resolution (`updateScale(..., true)`, `Options::baseXResolution`) and call `resetDisplay(false)`
themselves, as S16's `BriefingState` does at construction and on OK, and the geoscape's and battlescape's `resize`
change it; S13b gives `ScreenContext` the `Display`. Carried to S14: the cursor (`Cursor` with the state's palette and
`ScreenContext.CursorColor` at init, `setModPalette` redrawing it after a state palette call, its blit over the frame)
and the mouse position refreshed after `BeginCycle`'s init (Game.cpp's synthetic motion). Carried to branch 11: the FPS
counter's palette, colour and blit.

## S13b — The legacy transition, the live debug option and a state's route to the display (2026-12-14)

Done: ADR 0049's transition. `LegacyScreenState` (a 640x400 screen with its own `LegacyPalette` and `DrawLegacy`,
always a full screen, its `Init` pushing its legacy palette so a legacy top keeps its colours, and its `Blit` into a
logical frame or given a widget (`ScreenState.Add`) refused with `InvalidOperationException`, as ADR 0049 now records
from its rule that a legacy screen never draws a logical widget; its `Init` pushes only the legacy palette and the
cursor colour). `ScreenCompositor.Draw` with a legacy screen as the first drawn state builds a 640x400 frame
(`LegacyFrame`): the legacy indices remapped to `Palette` by `NearestColorTable` (the first index of least squared RGB
distance; rebuilt when either palette changes), then the logical states above it drawn at the base resolution and
doubled, centred at `LegacyOffset`, their index 0 transparent; a logical full screen above it gives the base-resolution
frame again. `Options::debugUi` as a live option: `UiOptions` (`DebugUi`, `Apply` from the user options' `debugUi`),
one per `ScreenContext` (`ScreenContext.Ui`), handed down `Surface.InitText`'s new fourth parameter to every inner text
(buttons, edits, lists' rows, combo boxes, sliders) and read by `Text.Draw`; `Text.Ui` (options of its own before
`InitText`); `ScreenCompositor.ToggleDebugUi` (Game::run's Ctrl+U: the option flipped, written back through
`UiOptions.OptionWritten` so the options the app saves and a later `Apply` keep it, and the top's texts redrawn; S14
binds the key, only in debug mode). A state's route to the display: `ScreenContext.Display`, which a `Display` sets at
construction (Game::getScreen). The frame's rectangle between the bands (Screen::flip) is S13c's
`DisplayFit.Destination`. Tests: `ScreenCompositorTests` (the legacy frame, the colour table and its rebuild on either
palette, the clipping of a base past 320x200, the refused blit and widget, the single palette at init, Ctrl+U and its
write-back, every inner text's options, the route and destination), `WidgetsTests`' debug test through `Text.Ui`. Left
out, for S13c (size): the SDL host drawing a `Display` (the high-pixel-density window flag, the texture recreated on a
frame size change including the legacy frame's 640x400, the frame drawn between the display's bands instead of SDL's
letterbox (a legacy frame scaled by its own 16:10 bands, as ADR 0049's transition now says), the mouse mapped by
`ToLogical` (with the legacy frame's bands, `LegacyOffset` and halving while `LegacyFrame` holds), window modes and the
saved window position from the options, Alt+Enter's fullscreen toggle) and the app's composition (`ScreenContext.Clock`
from a `SlowTickClock` on SDL's ticks, `ScreenContext.Ui.Apply` at start and on an options change with `OptionWritten`
writing into the saved options, the language loaded at start and on an options change). S14 turns the host's logical
positions into actions.

## S13c — The display in the host and the app's composition (2026-12-14)

Done: `ScreenApp` (Engine.Widgets), Game.cpp's constructor and run loop without SDL: the screen context with
`ScreenContext.Clock` reading a `SlowTickClock` on the host's ticks (`SdlScreenHost.Ticks`, SDL_GetTicks), the
`Display` from the user options and the `ScreenCompositor`; `ApplyOptions` at start and after an options change
(OptionsBaseState's OK) applying `ScreenContext.Ui` and loading the language again (Game::loadLanguages, the detected
id written back to `language`); `UiOptions.OptionWritten` writing into `ScreenApp.Options`, the options the app saves;
`WindowSized`, the window's actual size read by the host after opening it and after each mode change, becoming the
display's (resetDisplay's `Options::displayWidth = getWidth()`), written back in a window only; `HandleInput` with
Game::run's resize (ignored in a window without `allowResize` as in the reference; with it, a new size goes through
`Display.Resize` and is written back; no startup event is skipped, as SDL3 sends none), the fullscreen window's resize
taking the desktop size without saving it or resizing the states (ADR 0051's desktop fullscreen, a deviation from the
reference's video mode switch), Screen::handle's Alt+Enter (not on a repeat; `fullscreen` toggled and written back, the
windowed size coming back with the window, the display reset, `ScreenHostRequest.WindowModeChanged`), the focus and the
pointer's logical position (`PointerPosition`); `FrameDue`, Game::run's frame limit by `FPS` and `FPSInactive` (none
with `FPS` at 0, whatever the focus; the rest of a frame's time truncated to whole milliseconds); `WindowMode` as
Screen::makeVideoFlags (the saved `windowedModePositionX`/`Y` with `rootWindowedMode` outside fullscreen, else centred
when borderless); `Placement`, the base frame at the display's bands or the 640x400 legacy frame by `Display.Fit` with
its own 16:10 bands (ADR 0049), and `ToLogical` through the legacy bands, `LegacyOffset` and halving. `Display.Fit` and
`DisplayFit` are resetDisplay's scale and bands for any frame size (`ResetDisplay` uses it). `SdlScreenHost`
(Platform.Sdl): the window with the high-pixel-density flag, the mode's flags, a 320x200 minimum when resizable and the
position (`CreationSteps`), its size synced into the app; the loop thinking on every pass with 1 ms between passes and
drawing when `FrameDue`; events into the app and to `Input` with logical pointer positions; the streaming texture
recreated on a frame size change (`NeedsTexture`), the frame drawn at `Placement` in the renderer's pixels (`ToPixels`)
instead of SDL's letterbox; the window mode applied after Alt+Enter (`ModeSteps`) and its size synced. Tests:
`ScreenAppTests`, `SdlScreenHostTests` (the native loop itself is not run by tests). Left out: for S14, Game::run's
input parts: leaving the event loop once the stack changed so the new top is initialised first (the host hands no
action to `ScreenCompositor.Handle` yet), `pauseMode`'s slowed and paused states when minimised or unfocused with the
100 ms delay and no think while paused, `backgroundMute` (with the sound volume), and `oxceThrottleMouseMoveEvent`'s
merged motion. For the first app command (branch 2, whose main menu is the first state): opening a `ScreenApp` with its
first state (`Program` keeps its existing commands), the window icon (`CrossPlatform::setWindowIcon`) and the
reference's caption, and `Options::save` at exit. With the options screens: saving `ScreenApp.Options` and the
display's reset after an options change.

## S14 — Input: the action map, Game::run's input and the cursor (2026-12-14)

Done (ADR 0051): `LegacyKeyCodes` (Engine.Input), the fixed table between the reference's SDL 1.2 key codes and SDL3's
(0, Backspace, Tab, Return, Escape, printable ASCII and Delete shared; the keypad, arrows, Insert to Page Down, F1 to
F15, the locks, the modifiers, Clear, Pause, Mode, Compose, Help, Print, SysReq, Menu, Power and Undo moved to SDL3's
scancode codes; the world keys, Break and Euro have none; `ToLegacy` writes a GUI key back as LSUPER), and
`KeyBindings` (Engine.Widgets), every key option of the catalog as its SDL3 code (`Keys["keyOk"]`, `Is(action, id)`), a
code the table lacks unbound and listed in `Untranslated` while the option keeps it. `ScreenApp` takes Game::run's
input: `ApplyOptions` sets `ScreenContext.Keys`, notes each untranslated key option once in `KeyWarnings` and sets
`ScreenContext.KeyboardOn` from `keyboardMode`; `BeginCycle` begins the compositor's and, after a new top was
initialised, refreshes the mouse to it alone as a motion at the host's `SDL_GetMouseState` position, then hands out the
events kept since the last stack change; `HandleInput` keeps every event after a stack change (the reference's break
from its poll), and turns the rest into actions for `ScreenCompositor.Handle`: a key press held until the next event,
SDL3's text event after it giving its `Unicode` (further code points, and a text without a key, as presses of
`SDLK_UNKNOWN`), `FlushInput` at the end of the poll handing out a press with no text; a repeated press dropped with
its text unless a focused text edit set `ScreenContext.KeyRepeat`; mouse events dropped while
`ScreenCompositor.MouseActive` is off (Game::setMouseActive, a flag apart from the cursor's visibility), setting the
running state back, moving the `Cursor`, with SDL 1.2's button numbers (SDL3's X1 and X2 are 6 and 7; `LegacyButton`,
`LegacyButtons`) and held mask (`ScreenContext.HeldButtons`, SDL_GetMouseState), each wheel notch a press and release
of 4 or 5 (fractional steps added up); `oxceThrottleMouseMoveEvent`'s skipped motions with their delta added to the
next (`InterfaceAction.DeltaX`/`DeltaY`); `pauseMode`'s `RunningState` (Game::run's `kbFocusRun` and `stateRun`) on
focus and minimise events, `backgroundMute` through `BackgroundMute` for the audio branch; Ctrl+G toggling
`captureMouse` (written back, `ScreenHostRequest.MouseCaptureChanged`, `MouseCaptured`), and in debug mode Alt+F8
(`SlowTickClock.CycleSlowSpeed`) and Ctrl+U (`ToggleDebugUi`), the keys still reaching the screens;
`ScreenContext.Modifiers` (SDL_GetModState). `ScreenHostRequest` is a flags enum. `Cursor` (Cursor.cpp): the 9x13
pointer in four shades and the tip pixel, moved by motions to the floor of the logical pointer; the compositor gives it
the top's palette and cursor colour at its init (State::init), draws it over the frame (over the logical states of a
legacy frame before the doubling) and exposes it as `ScreenContext.CursorPosition`; `ScreenState.CursorPosition`
(getCursorX/Y) reads it and `ScreenState.Add` hooks every text list's, a combo box's included. `UiOptions` takes
`mousewheelSpeed`, `changeValueByMouseWheel`, the drag scroll's time and pixel tolerances and the geoscape's and
battlescape's drag-scroll buttons; `TextList.MousewheelSpeed` and `ChangeValueByMouseWheel` read them live.
`SdlScreenHost` starts SDL3's text input always, hides the system cursor, grabs the mouse by `captureMouse` at start,
on Ctrl+G and after a mode change, runs `ScreenApp.BeginCycle` with the mouse position while the stack is
uninitialised, calls `FlushInput` after the poll, skips think and draw while paused, and waits 100 ms while slowed or
paused. Tests: `ScreenInputTests`, `ScreenAppTests`, `ScreenCompositorTests` (the cursor over a legacy frame),
`SdlEventTranslatorTests` (SDL3's maximise as a restore). Refusals (ADR 0049): `keyboardMode` 2 (`KEYBOARD_VIRTUAL`)
and a `pauseMode` outside 0 to 3 throw `NotSupportedException` when the options are applied; a screen's
`CursorPosition` without a compositor's cursor `NotSupportedException` (the S11b text list refusal now comes from
there). `State::setModPalette` is `ScreenContext.ModPalette`: a state's standard or custom palette goes to the cursor
at once. Left out: the screenshot key (Screen::handle's `keyScreenshot`, a PNG in the user folder) for branch 11 with
the screenshots; Ctrl+N's notes for branch 10 (`NotesState`) and Ctrl+T's test screen for branch 11 (`TestState`); the
drag scrolling itself, which the geoscape and battlescape states do with `UiOptions` and `ScreenContext.HeldButtons`
(branches 3 and 7); the Engine's existing raw key comparisons, which each screen drops when it is rebuilt on the layer;
the FPS counter (branch 11); the key binding screen (branch 2, `LegacyKeyCodes.ToLegacy`).

## S15 — The screen harness, its fixture and the screen inventory (2026-12-15)

Done (ADR 0049's screen tests): `ScreenHarness` (`tests/Shared`, linked into both test projects) drives a `ScreenApp`
as `SdlScreenHost` does, without a window: `Push` a screen built on the harness's `ScreenContext` (a cycle initialises
it), `Cycle` (`FlushInput`, `BeginCycle` with the pointer, `Think` unless paused), `Advance` the SDL_GetTicks clock,
`Move`, `Click`/`Press`/`Release` at logical coordinates or on a surface's middle (mapped to window coordinates through
the display's scale and cursor band, and checked back through `ScreenApp.ToLogical`), `Key` by key option
(`ScreenContext.Keys`), `KeyCode`, `Type` (SDL3's text input), `Frame`; `Dump`, the structural dump (the stack's state
types, the screen palette's hash, the top's modal, and per surface of the top its index, interface id, type, rectangle,
visibility and popup flag, `Color`/`SecondaryColor`/`BorderColor`/`TextColor`/`ArrowColor`/`InnerColor`, and the text
of a `Text`, `TextButton`, `TextEdit`, `NumberText` or `TextList`); `MatchSnapshot`, an indexed PNG beside the test
compared pixel by pixel with the palette's RGB and written under `OXCE_UPDATE_SNAPSHOTS=1`; `MatchSnapshotHash` for
frames drawn from owned assets (a SHA-256 kept in the test, the PNG written under the ignored
`fixtures/private/snapshots/`). The language is `en-US` from the strings the test gives. The public fixture mod
`fixtures/public/mods/screen-harness` (`ScreenHarness.PublicContent`): `FONT_BIG` 8x9 and `FONT_SMALL` 4x5 with block
glyphs one to three columns wide (A-Z, 0-9, `.:-?|`), five synthetic palettes and `BACKPALS.DAT`, the 320x200
`BACK_HARNESS` and the interface category `harness`; its binary files were written by a one-off script (each glyph's
first `1 + index % 3` columns of colour 1; palette p's colour c is `(c % 64, c / 64 * 16 + p, c * 7 % 64)`). Engine
additions for the dump: `Surface.InterfaceId` (set by `ScreenState.Add` with an id; the reference keeps none) and
`TextList.CellCount`. The screen inventory: `tools/update-reference-inventory.ps1` adds `screenStateFiles` to
`docs/compatibility/reference-inventory.json` (the 186 `*State.cpp` and the 19 article variants, 205 states), and
`tools/generate-screen-inventory.py` writes `docs/screen-inventory.md` from it and its reviewed tables (`OWNERS` by
branch from the plan's branch sections, `PORTED` with the screen class and its structural test class, and `NOT_PORTED`
with the ADR: `BattleState` and the nine `*BState`, ADR 0050); `--check` fails on a state without an owner, an owner
entry without a state, a ported state whose class (in `src`) or test class (in `tests`, naming the class) is missing,
or a stale file. CI and `tools/verify-local.py` run it. A harness pass is the host's: `BeginCycle`, the pass's events,
`FlushInput`, and the top's think unless paused, so a screen pushed by an event thinks once before its init. Engine
getters for the dump: `TextButton.TextColor`, `TextList.ArrowColor`, `ComboBox.ArrowColor`, `Window.InnerColor`. Tests:
`ScreenHarnessTests` (the dump of a screen of the `harness` category with the fixture's `color2` and `border`, clicks,
a key by option and typed text through the app, a pushed screen's refreshed pointer and a pop, the pre-init think, the
clock and a paused app, a 640x400 and a 1280x800 base with a refused position, the snapshot
`Engine/Snapshots/ScreenHarness.png` and a changed pixel or colour failing it, a missing snapshot and a hash mismatch
writing its PNG). No new refusals. Left out: the full-flow acceptance through the harness (branch 14); a session port
in the harness (a screen takes its `ISessionPort` in its constructor, ADR 0053).

## S16 — The battle's small screens on the layer, part 1 (2026-12-15)

The item is several parts' size (`NextTurnState.cpp` alone is 1,143 lines, and the battle client runs on the old
`ScreenNavigator`, which has no route to a `ScreenState` yet), so it is split for size: S16 the three message windows,
S16b `BriefingState` and `NextTurnState`, S16c the battle client opening them and the `BattleScreenBase` drawing
removed.

Done (reference: `InfoboxState.cpp`, `ConfirmEndMissionState.cpp`, `AbortMissionState.cpp`,
`SavedBattleGame::setPaletteByDepth`, `Mod::loadBattlescapeResources`' `TAC00.SCR`): `InfoboxState` (the
`infoBox`/`infoBoxText` frame and big centred word-wrapped text, high contrast, thickness 9, closed by a key or button
press or after 2,000 ms, an empty message hidden and closed after 500 ms, the timer on the context's clock),
`ConfirmEndMissionState` (title, the fatal wounds count by `tr(id, n)`, the question, OK by click or `keyOk` popping
and then calling the battlescape's end of the turn, Cancel by click, `keyCancel` or `keyBattleAbort`) and
`AbortMissionState` (the craft or entrance, exit and outside lines from the rules' `BattleAbortView`, the exit line
hidden and the others at 26 and 54 without an exit, all hidden for a base defense; OK sends `AbortMission`, pops and
hands the `BattleOutcomePending` to the battlescape, a refusal keeping the window with its code in `Refusal`), in
`src/Oxce.Engine/Battlescape/BattleMessageStates.cs`, each a popup (`_screen = false`) with `PAL_BATTLESCAPE` or
`PAL_BATTLESCAPE_<depth>` and the `battlescape` category's elements. `ScreenContext.Screens` (the compositor, set by
its constructor) and `ScreenState.PopState` are the reference's `_game->popState()`. `TAC00.SCR` is no longer refused
as a battle renderer resource: it is read raw from `UFOGRAPH/TAC00.SCR` with the screens' surfaces (an `extraSprites`
single image replaces it) and its absence is the file map's message when asked for (ADR 0049 updated). The fixture
`screen-harness` gains the `battlescape` category and `TAC00.SCR`; its new add-on `restyle`
(`ScreenHarness.RestyledContent`) recolours `messageWindows` and `messageWindowButtons`. Tests:
`BattleMessageStateTests` (the three dumps, the infobox's delays and closing presses, OK and the three cancels, the
abort's command, outcome and refusal, the line layouts, the restyle, the depth palette and a pop without a compositor),
`RuntimePresentationResourcesTests` (`TAC00.SCR` loaded raw and its missing file). The screen inventory's `PORTED`
lists the three.

Not as the plan's acceptance says: none of the five screens adds a surface with a parent, and `State::add` moves a
surface by an element's `x` and `y` only with one, so no interface element moves them; the restyle add-on's `pos` is
read and left unused, as in the reference, and its test checks that nothing moved. A mod can still move
`BriefingState`'s craft and briefing lines, by its deployment's `briefing: textOffset` (BriefingState.cpp:114-115),
which S16b uses for the acceptance's move. The craft deployment preview's variant of `AbortMissionState` (`isPreview`)
belongs to the craft equipment screen, which opens no battle in the port: branch 8 builds it with the craft deployment
preview. `BattleMessageStateTests` also snapshots the three windows (`tests/Oxce.UnitTests/Engine/Snapshots`) and
centres them on a wider base. New refusal (ADR 0049): a state's `PopState` without a compositor throws
`InvalidOperationException`.

## S16b — The briefing and the next turn screen on the layer (2026-12-15)

Done (reference: `BriefingState.cpp`, `NextTurnState.cpp`'s constructor, `handle`, `think`, `close`'s pop, `resize` and
`btnBriefingReinforcementsClick`): `BriefingState` (the geoscape's base resolution through `ScreenContext.Display` at
construction and the battlescape's on OK, `PAL_GEOSCAPE` with the briefing's background block, its background, the
craft and briefing lines moved by `textOffset`, the target and craft lines shown or hidden, the `briefing` category,
the target line as `STR_OPERATION_UC` with the name when the rules have operation names, the word-wrapped description;
OK by click, `keyOk` or `keyCancel` popping and, unless information only, calling the battlescape's start; `Init`
handing the cutscene once, else the music, to the client, neither for a reopened briefing without a custom one) and
`NextTurnState` (the screen-wide `_bg` of the map's background colour, the colour -1 high-contrast window on the hidden
movement background, everything lined up at `Map::getMessageY`, the reinforcement alert in the inventory's `weight`
`color2`, the "tell me more" button shown for a wave with a briefing, the title with the version, the turn from 1 with
its limit and the warning colour within 3 turns, the side, the prompt, the environmental lines in their colours (the
neutrals' in the third line); a key or button press closes it except a press on the visible button, whose click asks
for the wave's briefing; `skipNextTurnScreen` with nothing to read closes it after 500 ms), in
`src/Oxce.Engine/Battlescape/BattleTurnStates.cs`. What the reference computes there from the battle (the operation
name, the deployment lookup, the environmental conditions, reinforcements, the hit log, bug hunt mode) is the rules'
already (`BattleBriefing`, `BattleTurnNotice`); `close`'s end check, centring and autosave stay the battlescape's,
passed in as `closed`. The fixture `screen-harness` gains the `briefing` and `inventory` categories and the deployment
`STR_HARNESS_MISSION`, whose `briefing: textOffset: 20` is the plan's acceptance: `BattleTurnStateTests` reads it from
the fixture's rules and sees the craft line at 76 and the briefing at 92. Tests: `BattleTurnStateTests` (both dumps,
the palette and background, the base resolution switch, OK and the keys, information only and a wave's briefing, the
cutscene once then the music, the turn and its warning, the button's press and click, the skip timer, a briefing
without a display). The screen inventory's `PORTED` lists both.

Left out: the preview's description suffixes (`_DUMMY`, `_PREVIEW`) and `NextTurnState`'s preview branch belong to
the craft deployment preview (branch 8); `setRandomHiddenMovementBackground`, the alien speed reset and
`clearMouseScrollingState` are the battlescape's, which S16c's client calls when it opens the screen. The skip
check is the reference's: any hostile or neutral line keeps the screen (the reference appends their texts to the turn
line's reused stream, so its message is never empty), the player's only with a text. The rules now raise
`ReinforcementsArrived` with `Alert: false` for X-COM's turn 0 when a wave with a briefing deployed
(`NextTurnState.cpp:295-308` gates only the alert by the turn), and `BattleTurnPlan` shows the alert only for
`Alert`, so the first screen can show the "tell me more" button (`BattleReinforcementTests`, `BattleClientTurnTests`).
The base fixture leaves the inventory's `weight` `color2` unset (the warning colour is then 255, `Element`'s
`INT_MAX` as a byte) and the `restyle` add-on sets it to 27; `BattleTurnStateTests` also snapshots both screens and
centres the next turn screen on a wider base. New refusal (ADR 0049): a `BriefingState` without
`ScreenContext.Display` throws `InvalidOperationException`.

## S16c — The battle client on the layer (2026-12-16)

Done (reference: `BriefingState::btnOkClick`, `NextTurnState`'s construction from `BattlescapeGame::endTurn` and
`BriefingState`, `BattlescapeState::btnAbortClick`, `BattlescapeGame::requestEndTurn`'s `ConfirmEndMissionState`,
`handlePanickingUnit`'s `InfoboxState`, `Map::getMessageY`, ADR 0049's transition): `LayerScreenClient` in
`src/Oxce.Engine/Widgets/LayerScreenClient.cs`, an `IIndexedLoopClient` on the legacy `ScreenNavigator` that hosts a
`ScreenCompositor` of its own for the context, with the legacy client below it (when given) as the compositor's bottom
(`LegacyClientState`), so a popup is drawn over it in the compositor's legacy frame and a full screen's base frame is
drawn doubled and centred in the 640x400 frame, cut at its edges; the pointer is mapped back by the same centring and
halving, SDL3's buttons become SDL 1.2's with the wheel as presses of 4 and 5, key repeats and text are dropped, the
game cursor is off (the legacy host shows the system pointer), `Handled` lets the opener read the states after each
input, and the client asks to exit once no layer state is left. `LayerScreenClient.CreateContext` is the app's
composition of the context: the content, the language (`RuntimePresentationContent.LoadLanguage` for the system
locale), the options' key map and interface options, and a display of the default settings at the original 320x200
base. `CampaignSdlCommand` builds it into `GeoscapeClientSetup.Layer` with `SkipNextTurnScreen`, which `GeoscapeClient`
hands to `BattleUiContext.Layer` and `SkipNextTurnScreen`. The battle client then opens: the briefing as
`BriefingState` (`BattleUiContext.CreateBriefing`, for a battle's briefing phase and a next stage), whose OK sends
`ConfirmBriefing` and opens the pre-battle inventory or the crash window, a refusal (the reference has none) bringing
the briefing back with the code in an `InfoboxState`; the first turn's `NextTurnState`, built from `ConfirmBriefing`'s
events (`BattleUiContext.FirstTurnNotice`, the reinforcements' alert and briefing button, the environmental lines) and
shown over the battlescape once the inventory closes (the reference pushes it under the inventory); each side change's
`NextTurnState` (`BattlescapeClient.OpenNextTurn`) with the turn limit, `MessageY` for the layer's base height and the
battlescape interface's `icons` element's height (`Map::_iconHeight`), and `skipNextTurnScreen`; `AbortMissionState`,
whose refusal the battlescape below shows as its message while the window stays; `ConfirmEndMissionState` for the
rules' `EndMissionConfirmationAsked` once the command's replay or the turn's run that asked for it (a death at X-COM's
turn start under `battleAutoEnd`) has been shown, its OK ending the turn when the battlescape shows again (ADR 0049
records the timing); and the panic's `InfoboxState` (`BattleReplayFrame.Infobox`, its message with the language's line
break in `InfoboxText`), which holds the replay and the turn's run until it closes; a press during a replay plays up to
the next panic and opens its infobox, as `handlePanickingUnit` always pushes it. A next stage whose briefing another
player already confirmed and whose first turn began opens in its current phase (`CreateBriefing` falls back to
`CreateScreen`). `BattleBriefingScreen`, `BattleNextTurnScreen` and `BattleAbortScreen` are removed, with the port
strings only the briefing used. The fixture `screen-harness` gains `BACK16.SCR`, the default briefing's background.
Tests: `LayerScreenClientTests` (the doubled full screen and the pointer, the popup over the remapped legacy client, a
wider base centred and cut, keys and repeats, the exit and the navigator's pop), `BattleClientTurnTests`,
`BattleEndClientTests`, `BattleScreensTests`, `GeoscapeBattleHostTests` and `PrivateBattleGenerationTests` driven
through the layer (the screens' texts and colours, the "tell me more" refusal, the abort window's buttons in the
640x400 frame, the briefing's refusal, the first turn's screen, the panic infobox), `BattleClientCombatTests` (the
fatal wounds window, its OK sending `EndTurn` and its Cancel none). The fixture's `battlescape` category gains the
`icons` element. After the audit: the fatal wounds window of a turn's run, the next stage already begun, the icons'
height on a taller base, the first turn's notice from `ConfirmBriefing`'s events, the `skipNextTurnScreen` wiring, the
refusal without a layer, the two-line panic infobox, a press during a replay with panics, and `LayerScreenClient`'s
retry after a stack change and its blit of a legacy frame of another size.

Left out, for S16d: the wave's custom briefing (the rules project only `HasBriefing`; "tell me more" opens the refusal
`BattlescapeClient.ReinforcementBriefingCode` in an `InfoboxState`); the deaths' infoboxes of `UnitDieBState`
(`STR_HAS_DIED_FROM_A_FATAL_WOUND`, `STR_HAS_BECOME_UNCONSCIOUS`), whose events do not say which; and what
`NextTurnState` reads from the battle that no query gives yet: the random hidden movement background
(`oxceHiddenMovementBackgroundChangeFrequency`), the enviro effects' map background colour, the depth's palette and
the master's version (the defaults `TAC00.SCR`, 15, 0 and "" stand). The briefing's cutscene and music hooks are not
connected (the audio branch's and branch 11's). The panic infobox shows only for a unit the viewer sees: the rules'
audience (`BattleEventAudience`) sends `UnitPanicked` only to its viewers, where the reference shows it for any unit
with `noAlienPanicMessages` off and an empty `InfoboxState` pause for an unseen one with it on (`noAlienPanicMessages`
is read nowhere); that is the audience's rule to change, not the client's. The layer's language is loaded apart from the
battle client's `Localize`, so the panic line localized by the client sits in the layer's infobox.
New refusals (ADR 0049): a layer screen opened without `BattleUiContext.Layer` throws `InvalidOperationException`; so
does a briefing phase that answers no briefing, and a battlescape interface without an `icons` height.

## S16d — The wave's briefing, the deaths' infoboxes and the next turn screen's battle values (2026-12-18)

Done (reference: `NextTurnState`'s constructor, `checkReinforcements` and `btnBriefingReinforcementsClick`,
`UnitDieBState::think`, `BattlescapeGame::convertInfected`, `BattlescapeGame::handlePanickingUnit`, `InfoboxOKState`,
`SavedBattleGame::setRandomHiddenMovementBackground`): the wave's `briefing` is projected
(`RuntimeReinforcementWave.Briefing`, null for an empty title) and `ReinforcementsArrived.Briefing` carries the last
deployed wave's as the `BattleBriefing` that `QueryBriefing` builds too (`BattleState.BriefingOf`); "tell me more"
opens it as a custom `BriefingState` for information only. `UnitCasualtyNoticed` (`BattleCasualtyNotice`) says that a
unit of X-COM's died of a fatal wound, fell unconscious, or was killed, the last under the option `battleNotifyDeath`
(`BattleOptions.NotifyDeath`, for geoscape soldiers and for infected units that turn); the replay shows the first two
in the new `InfoboxOKState` (closed by its button, `keyOk` or `keyCancel`) and the last in `InfoboxState`, as the
reference does, and waits under them. `BattleOverview` gives the depth, which every layer window of the battle takes
its palette from, and the enviro effects' `mapBackgroundColor` (`RuntimeBattleRules.EnviroMapBackgroundColors`, else
15). The root key `hiddenMovementBackgrounds` is read (`RuntimePresentationContent.HiddenMovementBackgrounds`, compiled
cache revision 78); the client draws one when the battle is first shown and again at X-COM's turns that are multiples
of `oxceHiddenMovementBackgroundChangeFrequency`, from its own random source (`BattleUiContext.Seedless`). The title
takes the active master's (not a parent master's) `versionDisplay`
(`InstallationContentLoadResult.MasterVersionDisplay`). The panic of an unseen unit is decided as the reference shows
it, and recorded in ADR 0042 ("The panic message"): X-COM's viewers get every panic, an unseen unit's without its ID
and its flight, and `noAlienPanicMessages` is the client's. The camera centres where the unit was when it panicked, and
a soldier is named by its campaign name. `CampaignSdlCommand` wires the two options and the version through
`GeoscapeClientSetup`. The fixture `screen-harness` gains the `infoBoxOK` and `infoBoxOKButton` elements, two hidden
movement backgrounds and `PAL_BATTLESCAPE_1` to `_3`.

Tests: `BattleMessageStateTests` (the OK infobox's layout, snapshot, keys and cursor; each window's palette by depth),
`BattleReinforcementTests` (the briefing's fields and defaults, the last deployed wave's), `BattleCasualtyTests` (each
notice by its conditions, the option off and on, infected units and their order), `BattlePanicTests` (the sound by
unit, gender and kind; the name, the race's included, and place), `BattleEventFilterTests` (who gets a panic and a
notice, and what is blanked), `BattleClientTurnTests` (the option, in a run and in a command's replay; the replay under
the OK infobox, the briefing opened and closed, the background's changes and fallback, the map colour, the version, the
depth of every window the battlescape opens), `BattleScreensTests` (the refusal's depth), `BattleEndTurnTests` (the
overview's values), `GeoscapeBattleHostTests` (the setup's options), `PresentationRuleCatalogTests` and
`InstallationContentLoaderTests`.

Left out: the panic and berserk sounds (the audio branch; the rules keep only whether the lists are empty); the stat
string in a soldier's name (no port of `calcStatString` yet); the player's own `battleNotifyDeath`, which like every
battle option is the default with the mod's `fixedUserOptions` over it until the battle's set-options command (branch
2, BA4); the briefing's cutscene and music hooks, as S16c left them. No new refusals;
`battle.reinforcement-briefing-unsupported` is retired.

## S17 — Branch audit (2026-12-18 and 2026-12-19)

Four parts under `.agent-tmp/audit/`: `presentation-foundation-S17-A.md` (S0 to S7), `-B.md` (widgets), `-C.md`
(display, input, battle screens) and `-X.md` (cross-cutting). All findings are closed: A (2 High, 5 Medium, 9 Low), B
(12 Medium, 12 Low), C (2 High, 7 Medium, 5 Low) and X (1 High, 11 Medium, 7 Low).

**One language (X-H1, X-M3, X-M4, A-H2).** `CampaignUiAssets` holds the one `RuntimeLanguage` of the options, read from
the five folders with the mods' strings; its `Localize` flattens a string to one line for the 640x400 screens
(`UnicodeText.Flatten`), and the layer, the infoboxes of the replay and the battle's counted strings
(`BattleUiContext.Count`) take the language itself. The fixed `en-US` loader is gone, and the app writes the language's
ID to the `language` option. A language file that is not UTF-8 is still reported (`OXCE` legacy encoding diagnostic).

**Surfaces on demand (A-H1, A-M5, A-L9)**, as S5's section now says.

**Money (A-M4).** The funds, base costs, funding and monthly report use `FormatFunding` with the rules' currency symbol.

**The session (X-M1, X-M2, X-M10, X-L5).** The geoscape drops the player's kept event stream while there is no battle.
`HostPumpedLoopClient` is the app's, `GeoscapeClient.DogfightClock` is gone and the layering test forbids the Engine
`CampaignSession`. `CampaignComposition` composes the game and its smoke run alike, every query through the handle.
`BattleSessionFeed` is built on a port only.

**Smaller changes.** `LayerScreenClient` moves its revision only with the frame or the palette (X-L2, C-M2); one hook
method for `ScreenState.Add`'s overloads (X-L4, B-L3, C-L3); the sidebar reads the clock view once (X-L1); one `{0}`
formatter for the legacy screens (X-L3); sides are drawn by `STR_FRIENDLY`, `STR_HOSTILE` and `STR_NEUTRAL` (A-L4); the
unused `PromotionGuard` is removed (A-L1, ADR 0035); the craft population sum is compared per material (A-L2); the
`restyle` add-on recolours the briefing, whose lines the fixture's deployment moves, so one screen is moved and
recoloured as the plan's acceptance asks (X-M9).

**The frame limit and the mouse (C-H1, C-H2).** `ScreenApp.FrameDue` reads `FPS` first, so 0 is no limit without the
focus too, and truncates the rest of a frame's time as the reference's `int` does (16 ms at 60 frames a second, not
17). `ScreenCompositor.MouseActive` is a flag of its own: a cursor hidden alone still lets clicks through.

**The stack and the cursor (C-M3, B-L1).** `ScreenCompositor.LegacyFrame` is read from the stack, so the first pointer
position after a stack change is mapped by the new top's kind of frame. `ScreenState.Init` itself gives the cursor its
palette and colour (`ScreenContext.InitCursor`), also when a screen calls its own `Init`.

**Keys (C-M1, C-M7).** The game and its smoke run tell each key option whose key SDL3 lacks (`KeyBindings.Warning`), and
`SdlScreenHost.EndsGame` ends the game on the system's quit shortcut (`DesktopQuitShortcut.CurrentPlatform`).

**The widgets in detail (B-L5 to B-L10, C-L4).** `TextButton`'s bevel wraps as `Uint16`; the scroll bar over no rows
has a full thumb; a selectable list under the cursor, or a list's arrows, without a font throw; the test-only setters
of `TextList` and the three-argument `InitText` are gone; a window's timer reads the context's clock live; the layer
client cuts the pointer to whole pixels. `SetPaletteByDepth` is one method of `ScreenState` (B-L4), and the unused
`Display.Destination` is removed (C-L1). ADR 0049 lists the new refusals and choices. The right-to-left branches stay
ported and untested, since nothing can reach them in the reference either (B-L11).

Tests: `CampaignCompositionTests` (through `CampaignUiAssets.Load`: the folders, the line breaks, the plural-only key,
the options' and the system's language in both kinds of screen, the language written back, the key warning, the
infobox, the currency, the handle's queries), `RuntimePresentationResourcesTests` (a bad pack fails alone, no other
image is read, the messages, the four font refusals of A-M1, the monospace blank's spacing of A-M3, the globe frames'
size), `RuntimeLanguageTests` (the five folders' order, A-M2; the encoding report), `GeoscapeNotificationsTests` (a
trailing currency), `LayerScreenClientTests` (a still window), `WidgetsTests` (`Window.SetDX` and `SetDY`, X-L6 and
B-M12), `BattleTurnStateTests` (the moved and recoloured briefing), `GeoscapeBattleHostTests` (the stream),
`BattleClientTurnTests` (the infobox's string from the layer) and `BattleEndClientTests` (Czech's few form). For B and
C: `WidgetsTests` (every digit plain and bordered, B-M5; the colour flip after each custom-format token, B-M9; the odd
remainder, `Bar.SetValue2` and the upgraded background, B-L12), `WidgetButtonsTests` (all eleven TFTD pairs, B-M6;
another button in a group, B-M11; the 2-pixel-wide bevel, the two fonts), `WidgetComboBoxTests` (the slider's signs,
B-M7), `ScreenStateTests` (each palette's cursor colour, B-M8; a state's own `Init`), `WidgetTextListTests` (the arrows
kept by `ClearList`, B-M10; the cleared list's bar, the missing font), `ScreenAppTests` (C-H1, C-M3),
`ScreenInputTests` (C-H2), `SdlScreenHostTests` (C-M7), `LayerScreenClientTests` (the cut pointer),
`BattleClientTurnTests` (another player's fatal wounds question opens no window here, C-M4) and
`StrategicMonthlyCycleTests` (the monthly report's currency through the client, A-M4). Each test for a High or Medium
was checked to fail with its fix, or the code it pins, undone.

The records (X-M5 to X-M8, X-M11, A-L3, A-L5 to A-L8, X-L7, B-M1 to B-M4, B-L2, C-M5, C-M6, C-L2, C-L5): the
architecture's Engine row, the plan's status and hand-off rows (the missing-key warnings, `KeyWarnings`, the window's
icon and caption, the language list, the briefing's and interfaces' sounds, the cutscene, the branch that retires
`CampaignUiAssets`), ADR 0049's refusals and messages, ADR 0044's plural rule and this record's stale lines.

### Second audit (2026-12-19)

A second audit of the branch against `main`, at `7d2d0283`, confirmed no defect. The full verify passed there: 1,474 unit
tests, 6,367 compatibility tests and 87 private corpus tests, none failed or skipped
(`artifacts/verify/2026-12-19T014821Z-7d2d0283.json`, local). It left three minor points to later branches, in the
[plan's hand-off table](phase-8-plan.md#hand-off-from-phase-7-and-the-audit): `ScreenApp`'s saved window size after
fullscreen (not reproduced), the unit of `LayerScreenClient`'s `DeltaX` and `DeltaY`, and its cursor position for a screen
with several scrollable lists. The game was not launched, and the new tests were only skimmed.

## Next

Branch 1 is complete: S0 to S17 are done and audited. The order of the later branches and what each takes over are in
the [Phase 8 plan](phase-8-plan.md) (its hand-off table names the owner of everything this branch left out). What they
build on:

- **Every screen branch:** `ScreenState` and the widgets of `Oxce.Engine.Widgets`, `ScreenContext`, `ScreenCompositor`,
  `KeyBindings`, `RuntimePresentationContent`, `ISessionPort`, `ScreenHarness` with the `screen-harness` fixture, and
  `docs/screen-inventory.md` (a ported state goes to its ported table).
- **Branch 2** (the main menu and the options): `ScreenApp` and `SdlScreenHost` with the first state, `KeyWarnings`,
  `LegacyKeyCodes.ToLegacy`, `RuntimeLanguage.GetList`, `MasterVersionDisplay`.
- **Branches 3, 7, 8 and 9** (the battlescape, the geoscape, the basescape and the economy screens):
  `LegacyScreenState` and `LayerScreenClient` until their 640x400 screens are gone. (The surface sets that S5
  refused are loaded since branch 3's S7.)
- **Branch 5** (audio): `ButtonPressSound`, `WindowPopupSound`, `Window.Mute`, `ScreenApp.BackgroundMute`.
- **Branch 6** (forecasts): nothing; it deleted the forecasts and their budgets (`StrategicLimitReasons` keeps the sentences).

By slice, newest first:

Left to build on from S17: `ScreenContext.InitCursor`, `ScreenState.SetPaletteByDepth`, `KeyBindings.Warning`,
`DesktopQuitShortcut.CurrentPlatform`, `CampaignComposition` (`AttachLocal`, `LoadAssets`,
`CreateSetup`: what the game and the smoke run share; its tests in `tests/Oxce.UnitTests/App`),
`RuntimeSurfaceCatalog`, `UnicodeText.Flatten`, `BattleUiContext.LayerText`,
`GeoscapeClientSetup.CurrencySymbol`, and `ScreenHarness.BattleLayer`'s `language`. Open refusal (ADR 0049): a
selectable `TextList` under the cursor, or its arrows drawn, without a font throws `InvalidOperationException`.

Left to build on from S16d: `InfoboxOKState`, `UnitCasualtyNoticed`, `BattleReplayFrame.CenterOn` and `NeedsOk`,
`BattleTurnNotice.From`, `BattleOverview.Depth` and `MapBackgroundColor`, `BattleUiContext.HiddenMovementBackground`
(branch 3's hidden movement message shows the same one), `HideUnseenPanics` and `VersionDisplay`, and
`InstallationContentLoadResult.MasterVersionDisplay` (branch 2's main menu shows it too). Open refusals: none of its
own.

Left to build on from S16c: `LayerScreenClient` (`CreateContext`, `Compositor`, `States`, `Handled`, `ToLogical`),
`LegacyClientState`, `BattleUiContext` (`Layer`, `RequireLayer`, `SkipNextTurnScreen`, `FirstTurnNotice`, `MessageY`),
`BattlescapeClient.OpenNextTurn`, `BattleReplayFrame.Infobox` and `InfoboxText`, `GeoscapeClientSetup.Layer` and
`SkipNextTurnScreen`, and the test helpers `ScreenHarness.BattleLayer`, `LayerTop`, `IsLayerTop`, `LayerClick`,
`NextTurnLines` and `AbortLines`. Open refusals: a layer screen without `BattleUiContext.Layer` throws
`InvalidOperationException`.

Left to build on from S16b: `BriefingState` (`confirmed`, `infoOnly`, `customBriefing`, `playCutscene`, `playMusic`)
and `NextTurnState` (`closed`, `showBriefing`, `Delay`), the fixture's `briefing` and `inventory` categories and its
deployment `STR_HARNESS_MISSION`. Open refusal (ADR 0049): a `BriefingState` without `ScreenContext.Display` throws
`InvalidOperationException`.

Left to build on from S16: `InfoboxState`, `ConfirmEndMissionState`, `AbortMissionState`, `ScreenContext.Screens`,
`ScreenState.PopState`, `TAC00.SCR` in the presentation's surfaces, `ScreenHarness.RestyledContent` and the fixture's
`battlescape` category. Open refusal (ADR 0049): `PopState` without a compositor throws `InvalidOperationException`.
The plan's acceptance asks for a mod that moves one of the five screens: no interface element can (they add no surface
with a parent), so S16 recolours and S16b moves `BriefingState`'s lines through `briefing: textOffset`.

Left to build on from S15: `ScreenHarness` (`Push`, `Cycle`, `Advance`, `Move`, `Click`, `Key`, `Type`, `Dump`,
`MatchSnapshot`, `MatchSnapshotHash`, `PublicContent`), `Surface.InterfaceId`, `TextList.CellCount`, and the screen
inventory's tables. No new refusals.

Left to build on from S14: `LegacyKeyCodes` (`ToSdl3`, `ToLegacy` for branch 2's key binding screen), `KeyBindings`
(`ScreenContext.Keys`, `this[id]`, `Is`, `Untranslated`), `ScreenApp` (`BeginCycle`, `HandleInput`, `FlushInput`,
`RunningState`, `BackgroundMute` for the audio branch, `MouseCaptured`, `KeyWarnings` for branch 2's app command to
log), `ScreenCompositor` (`Cursor`, `MouseActive` for Game::setMouseActive), `ScreenContext` (`CursorPosition`,
`HeldButtons`, `Modifiers`), `ScreenState.CursorPosition`, `InterfaceAction.DeltaX`/`DeltaY`, and `UiOptions`' wheel
and drag-scroll options for branches 3 and 7. Open refusals (ADR 0049): `keyboardMode` 2 and a `pauseMode` outside 0 to
3 throw `NotSupportedException` when applied; a screen's `CursorPosition` without a compositor,
`NotSupportedException`.

Left to build on from S13c: `ScreenApp` (`Options`, `ApplyOptions`, `HandleInput`, `WindowSized`, `FrameDue`,
`Focused`, `WindowMode`, `Placement`, `ToLogical`, `PointerPosition`), `SdlScreenHost` (`Input`, `ExitRequested`,
`Ticks`) for branch 2's first app command, and `Display.Fit`. No new refusals.

Left to build on from S13b: `LegacyScreenState` for the battlescape's, geoscape's and logistics' 640x400 screens,
`ScreenCompositor.LegacyFrame` and `LegacyOffset` (S13c's texture size, S14's mouse), `ScreenContext.Ui` with
`UiOptions.Apply`, `OptionWritten` and `ScreenCompositor.ToggleDebugUi` (S13c's options, S14's Ctrl+U),
`ScreenContext.Display` (S16's `BriefingState`). Open refusals (ADR 0049): a `LegacyScreenState` blitted into a logical
frame or given a widget throws `InvalidOperationException`.

Left to build on from S13: `Display` (`Settings`, `BaseWidth`/`BaseHeight`, `UpdateScale`, `UpdateGeoscapeScale`,
`UpdateBattlescapeScale`, `ResetDisplay`, which keeps `ScreenContext.BaseWidth` and `BaseHeight` equal to the base
resolution, the bands and scales, `ToLogical` for S14's mouse, `Resize`), `SlowTickClock` (`Now` for
`ScreenContext.Clock`, `CycleSlowSpeed` for S14's Alt+F8 in debug mode) and `ScreenCompositor` (`Push`, `Pop`,
`SetState`, `BeginCycle`, `Handle` with S14's actions and its `ScreenActionResult`, `Think`, `Draw`, `Palette`,
`SetPalette`, `RedrawText`), and `ScreenContext.ScreenPalette` for a state that sets the screen's palette outside its
init. S13b did the `Text.DebugUi` wiring and the route to the `Display`, S13c the clock and the language, S14 the
cursor and the mouse refresh; branch 11 owns the FPS counter (the S13 section's "Left out"). Open refusals (ADR 0049):
`ScreenCompositor.Push` of a state already on the stack and `Pop` of an empty stack throw `InvalidOperationException`.

Left to build on from S12b: `ComboBox` (`SetOptions`, `SetSelected`, `Selected`, `HoveredListIndex`, `OnChange`, the
list mouse handlers, `SetBackground`) and `Slider` (`SetRange`, `SetValue`, `Value`, `OnChange`) for the options and
other screens; `TextList.ComboBox`. Open refusals (ADR 0049): a combo box's dropdown sized or its options translated
before `InitText` throws `InvalidOperationException`; a dropdown starting past the screen's bottom or of a font with
no row height, and a slider drag on a track exactly as wide as its thumb, `NotSupportedException`. S13 keeps
`ScreenContext.BaseHeight` equal to `Options::baseYResolution` on every display reset: `ComboBox.SetDropdown` reads it.

Left to build on from S12: `TextEdit` (`SetFocus` with the modal, `OnChange`, `OnEnter`, `Constraint`, `Release` for a
closing screen, which S13's state stack calls for every text edit of a screen it pops or deletes, as the reference's
destructor runs with the state's surfaces; `Label`, `Caret`), `ProgressBar`, `ScreenState.RedrawText` (S13 calls it
where `Game::run` does), and `ScreenContext.KeyboardOn`, `ScreenContext.KeyRepeat` and `InterfaceAction.Unicode` for
S14's options, key repeat and text input. SDL3 sends the key and its text as two events where SDL 1.2 gave the
character on the key-down: S14 sends one `KeyboardKey` per typed key with its `Unicode` (a text event of several code
points as one action each, the key-down of a printable key not sent on its own), so `OnChange` runs once per character
as in the reference; and since SDL3 always repeats keys, `KeyRepeat(false)` means dropping repeated key-downs. Open
refusals (ADR 0049): a text edit measuring a character before `InitText` (drawing a caret after characters, a press on
a focused edit with characters, typing) throws `InvalidOperationException`; a key action whose `Unicode` is a surrogate
or past U+10FFFF throws `ArgumentOutOfRangeException`, and `TextEdit.SetText` of a string with a lone surrogate
`ArgumentException`.

Left to build on from S11b: `TextList` (`ScrollUp`, `ScrollDown`, `ScrollTo`, `Scrolling`, `SetScrolling`, `Up`,
`Down`, `ScrollBar`, `SetArrowColumn` with the `OnLeft`/`OnRightArrow` handlers, `LeftArrow`, `RightArrow`,
`Selectable`, `SetBackground`, `SelectedRow`, `SetNoScrollArea`, Page Up and Down) and `ScrollBar`. Open refusals (ADR
0049): a selectable list without a background, a scroll bar without a list, and Page Up or Down on an overflowing list
off a screen throw `InvalidOperationException`; with several scrollable lists on a screen without a compositor's cursor
(S14), a scroll left past the rows, and a row added before the arrow column, `NotSupportedException`.

Left to build on from S11a: `TextList` (`SetColumns`, `AddRow` with a cell per column, `SetAlign`, `WordWrap`, `Dot`,
`DotFirstColumn`, `Condensed`, `Flooding`, `IgnoreSeparators`, `Margin`, the cell and row setters, `RemoveLastRow`,
`ClearList`, `VisibleRows`, `PhysicalRowCount`, and `Draw` from `Scroll`). Open refusals
(ADR 0049's crash list): `AddRow` reading a column past `SetColumns`'s throws `NotSupportedException`; `AddRow` before
`InitText`, and the visible rows counted with a positive height before `InitText` (as `ScreenState.Add` with a parent
does) or after `SetBig` without a big font, throw `InvalidOperationException`, where the reference dereferences a null
font.

Left to build on from S10: `TextButton` (`SetText`, `SetBig`, `Label`, `SetGroup` with a `WidgetGroup<TextButton>`,
`PressSound`), `ToggleTextButton`, `ImageButton`, `ArrowButton` (`SetTextList` with an `IArrowScrollList`, which S11's
`TextList` implements with `ScrollUp` and `ScrollDown`; give it `ScreenContext.Clock`), `BattlescapeButton` (branch 3's
battlescape calls `InitSurfaces` with a custom surface), `Surface.Invert`. `TextButton::setComboBox` and its
`isButtonHandled` are done (S12b); `redrawText` drawing text buttons among the text widgets is done (S12). The press
sound reaches a text button through `ScreenState.Add`, and the inner buttons of `ComboBox` and `Slider` through it too
(S12b).

Left to build on from S9: `Window` (`SetBackground`, `WindowPopup`, `Mute`, `PopupStep`), `Text` (`SetText`, `SetBig`,
`SetWordWrap`, the alignments, `Color` and `SecondaryColor`, `GetTextWidth` and `GetTextHeight` for `TextButton`'s and
`TextList`'s layout), `Frame`, `Bar`, `NumberText`, `WidgetTimer` on `ScreenContext.Clock` for the buttons' and lists'
timers, `Surface.DrawRect` and `SetPixel`, and `ScreenState.SetWindowBackground` and `SetWindowBackgroundImage`. The
audio branch sets `ScreenContext.WindowPopupSound` and mutes windows under an interface's sound. `Text.DebugUi` reads
the live `UiOptions` that `InitText` handed down, and `ScreenApp` gives `ScreenContext.Clock` its `SlowTickClock`
(elapsed time divided by `Timer::gameSlowSpeed`, which `Screen`'s key cycles through 1, 5 and 15).
`ScreenState.RedrawText` (S12) redraws `Text` among the text widgets.

Left to build on from S8: `Oxce.Engine.Widgets` — `Surface` (a widget overrides `Draw`, the colour setters, `InitText`
for the fonts and language, and `ApplyBattlescapeTheme`: `Window` takes the background there, `TextList` and `ComboBox`
the border as their arrow colour), `InteractiveSurface` (the hooks take delegates; `MousePress` and the others are
virtual for the buttons), `InterfaceAction` (S14 builds it from the action map, in logical coordinates after S13's
mapping) and `ScreenState` over `ScreenContext` (`Add` with an element, `SetInterface`, the palette calls,
`CursorColor` and `Palette` for S13's compositor, `IsScreen` and `ToggleScreen` for S9's popup). Still to port: the
interface's sound and music in `State::init` (the audio branch). The caller of `SetWindowBackground` passes a predicate
that answers false for a research the rules do not define. Widget ports use `InterfaceAction`'s logical relative
position without the reference's `getXScale()` division. The battlescape theme's default `TAC00.SCR` is read since S16.

Left to build on from S7: `PortStrings` (a new port-only line gets a `PORT_` key and its English there;
`PortStringsTests` fails on a key without English or an unused entry) and `PortStrings.Get` with a screen's localizer.
A screen rebuilt on the layer uses the reference's `STR_` keys and drops the port keys it no longer shows.

Left to build on from S6: `RuntimePresentationContent.LoadLanguage` and `RuntimeLanguage` (`GetString` with its
quantity and gender forms, `Wrapping`, `Direction`, `GetList`), `LocalizedText.Arg`, and `Oxce.Core.Text.UnicodeText`
(the tokens and checks for S9's `Text`, `FormatFunding` with `PresentationConstants.CurrencySymbol`).
`CampaignUiAssets.Load` loads it once at start for the layer and the legacy screens, and the app writes its `Id` to the
`language` option; branch 2 loads it again when the options change. Open from S6: the reference's missing-key warnings
are not reported (branch 2).

Left to build on from S5: `RuntimePresentationContent.Constants` (`PresentationConstants`: the cursor colours for S14's
cursor, `ButtonPress` and `WindowPopup` for S9 and S10, `CurrencySymbol` for S6's `FormatFunding`), `GetFont`
(`RuntimeFont` with `GetChar` and `GetCharSize` for S9's `Text`), `GetSurface` (`RuntimeImage`, the window backgrounds
S8 and S9 draw) and `GetSurfaceSet` for the globe's sets. A sound's `RuleIndexReference` still needs the mod offset
where sounds play. Open refusals from S5: the battlescape surfaces and sets (branch 3), the geoscape's and basescape's
sets (branches 7 and 8).

Left to build on from S4: `RuntimePresentationContent.Interfaces` and `GetInterface` (`RuntimeInterface`,
`RuntimeInterfaceElement`), `Palettes` and `GetPalette` (`RuntimePalette`, `RuntimePalettes` with the game palette
names), and `PresentationFamilyLinks` for a new presentation family (a refusal goes through the link context's
`Refuse`). S8's caller of `GetBackgroundImage` passes a predicate that answers false for a research the rules do not
define.

Nothing is left to build on from S1: branch 6 (ADR 0048 part 2) deleted the forecasts, their budgets and marks.
Left to build on from S2 and S3: `ISessionPort` (with `Revision`, `TakeHostNotices` and
`PumpWithoutHostLoop`), `IPendingCommand`, `SessionClockView`, `SessionClientQueries` (a query a screen needs is
registered there), `BattleSessionFeed(ISessionPort)` (the geoscape drains it while there is no battle),
`CampaignSession.HostLocal` for composing a screen test's session, and the Engine's Mods allow-list in
`NamespaceLayeringTests`. A port's event stream, once asked for, is kept until taken: a reader drains it every frame; a
second reader polls `Revision` instead. Open refusals: the execution bounds in the inventory's bound class
(`WaveWorkReason` among them) stay refusals by design; a promoted tick is still not profiled per handler (part 2); S4's
refused custom palettes (`OXCE-MOD-0032`) stay refusals by design (ADR 0049), and the transparency tables wait for
branch 3.