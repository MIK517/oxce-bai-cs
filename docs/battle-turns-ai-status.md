# Battle turns and AI status

Phase 7 branch 6 (`claude/battle-turns-ai`), from `main` after PR #82 (branch 5 merged, `f3e49f73`). Plan:
[Phase 7 branch 6](phase-7-plan.md#branch-6--battle-turns-and-ai); decisions:
[ADR 0037](decisions/0037-host-authoritative-session.md), [ADR 0038](decisions/0038-battle-aggregate.md),
[ADR 0039](decisions/0039-battle-save-intentional-differences.md),
[ADR 0040](decisions/0040-battle-movement-intentional-differences.md),
[ADR 0041](decisions/0041-battle-combat-intentional-differences.md), [ADR 0042](decisions/0042-battle-turns-intentional-differences.md)
(battle turns and AI intentional differences; created by S11) and the plan's branch decisions. What branch 5 leaves to build
on (the failure model, `MarkChanged`, `RequiredRules`, the event sink, `RunStates` before `ResolveFalls`, the test
helpers) is in [its "Next"](battle-combat-status.md#next).

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-11-21) |
| S1 session queries and unit ownership (B1, B4) | Done (committed; the branch audit of S0-S19b fixed) |
| S2 per-viewer events (B2) | Done (committed; the branch audit of S0-S19b fixed) |
| S3 host clock (B3) | Done (committed, audit findings closed) |
| S4 contracts and layering (B5) | Done (committed; the branch audit of S0-S19b fixed) |
| S5 one projection per rule family (A5, first part) | Done (committed; the branch audit of S0-S19b fixed) |
| S6 rule references on units and items (A5, second part) | Done (committed, audit findings closed) |
| S7 battle script object model (C2, first part) | Done (committed, audit findings closed; its 20 left-out declarations are S8's: 11 bound, 9 refused at the gate) |
| S8 the visibility script family end to end (C2, second part) | Done (committed, audit findings closed) |
| S9 the end of a side's turn | Done (committed; the branch audit of S0-S19b fixed) |
| S10 the start of a unit's turn, environmental conditions | Done (committed; the branch audit of S0-S19b fixed) |
| S11 morale, panic and the `EndTurn` command | Done (committed, audit findings closed except the ones named in its section) |
| S12 reinforcements | Done (committed; the branch audit of S0-S19b fixed) |
| S13 psi | Done (committed; the branch audit of S0-S19b fixed) |
| S14 item uses: medikit, scanner, mind probe | Done (committed; the branch audit of S0-S19b fixed) |
| S15 skills | Done (committed; the branch audit of S0-S19b fixed) |
| S16 the AI turn driver | Done (both parts committed, audit findings closed: the pick-up, the tile sight cache, the AI side's panic flag and the part-1 tests the audit listed) |
| S17 classic AI, the decision | Done (committed, audited and fixed) |
| S18 classic AI, the moves | Done (committed, audit findings closed) |
| S19a classic AI, the attacks but the blaster's waypoints | Done (committed, audit findings closed) |
| S19b classic AI, the blaster's waypoints and the pathfinder's missile move | Done (committed; the branch audit of S0-S19b fixed) |
| Audit fixes (the branch audit of S0-S19b) | Done: every High and Medium finding closed, and the Lows ([Branch audit fixes](#branch-audit-fixes-the-audit-of-s0-s19b)) |
| S20 classic AI, psi, healing and charging | Done (committed, audit findings closed; [S20](#s20--the-classic-ais-psi-healing-and-charging)) |
| S21 brutal AI, reach and cover | Done (committed, audit findings closed; [S21](#s21--the-brutal-ais-reach-and-cover)) |
| S22 brutal AI, turn order and attacks in place | Done (committed, audit findings closed; [S22](#s22--the-brutal-ais-turn-order-and-attacks-in-place)) |
| S23 brutal AI weapons and the first phase | Done, committed (`8d2c81e1`; [S23](#s23--the-brutal-ais-weapons-and-first-phase)) |
| S24 brutal AI movement | Done, committed (`b36942d5`; audit findings closed bar the ones the section lists; [S24](#s24--the-brutal-ais-movement)) |
| S25 brutal AI as the decider | Done, audited, findings closed, not yet committed: the brutal think runs in a running game, the interim refusals are retired ([S25](#s25--the-brutal-ai-as-the-decider)) |
| S26 battlescape client, the turn | Audited, findings closed, not committed: the end turn and zero time units buttons, the next-turn screens, the turn replay and the session feed ([S26](#s26--the-battlescape-client-the-turn)) |
| S27 battlescape client, item uses, psi and skills | Not started |
| S28 acceptance | Not started |
| Branch audit (after S25) | Not started |

## S0 — Planning (2026-11-21)

Reference studied:
- `BattlescapeGame`: `think`, `init`, `handleAI`, `endTurn`, `handlePanickingPlayer`, `handlePanickingUnit`,
  `primaryAction`'s mind probe branch, the function list of `findItem` to `takeItem`.
- `SavedBattleGame`: `endTurn`, `prepareNewTurn`'s unit part, the function list.
- `NextTurnState`: the constructor's rule part, `applyEnvironmentalConditionToFaction`, `close`, the reinforcement
  functions' extent.
- `BattleUnit`: `prepareNewTurn`, `updateUnitStats`, `prepareHealth`, `prepareMana`, `prepareStun`, `prepareMorale`,
  `calculateEnviDamage`, `isBrutal`, `isAIControlled`, the script parsers (`VisibilityUnitParser` and the others).
- `AIModule`: the function list and the entry of `think`, an outline of `brutalThink` and the helpers it calls.
- `ActionMenuState::handleAction` (medikit, scanner), `TileEngine::skillUse`, `psiAttack`'s entry, the option defaults
  (`Options.cpp`) and the `ai` constants (`Mod.cpp`).
- In the port: the session (`CampaignSession`, `SessionClock`, `BattleUnitControllers`, `SessionContracts`), the event
  sink and event types, `IBattleHooks`, the script API catalog, the strategic script families (detection, prices) and
  every remaining battle refusal and "branch 6" note in `src/`.

- The [plan](phase-7-plan.md#branch-6--battle-turns-and-ai) splits the branch into S1–S28 and a branch audit:
  - the session boundary, rule references and the visibility script family (S1–S8), the audit rows branch 6 must
    schedule before its first rule slice;
  - turn processing (S9–S12);
  - psi, item uses and skills (S13–S15);
  - the AI (S16 the driver, S17–S20 the classic AI, S21–S25 the brutal AI);
  - the client (S26, S27) and acceptance (S28).
- Reference facts that shape the plan:
  - **Nothing waits for the player between two player turns.** `BattlescapeGame::think` runs `handleAI` for each AI
    unit until `selectNextPlayerUnit(true)` finds none, then pushes the end of the turn. `endTurn` runs the side change
    and pushes `NextTurnState` when a turn end was requested and the side is not neutral, or the battle is complete. So one `EndTurn` command can resolve everything up to the
    next human side.
  - **Both AIs are live with default options.** `BattleUnit::isBrutal` makes hostile units brutal (`brutalAI` 1) and
    civilians classic (`brutalCivilians` 0), and the unit rule overrides both. `AIModule::think` hands over to
    `brutalThink` at its line 528. The classic AI is about 2,700 reference lines (`think` to `visibleToAnyFriend`), the
    brutal one about 4,000 (`brutalThink` is 1,400 by itself). Branch 5 already ported `brutalScoreFiringMode`'s
    reaction form, `brutalExplosiveEfficacy`, `explosiveEfficacy`, `getTargetAttackWeight`, `validateArcingShot`,
    `getSideFacingToPosition` and `shouldAvoidMeleeRange`.
  - **The battle's end leaves the battlescape at once, from two places.** `endTurn` calls `finishBattle` only for a
    destroyed `MUST_DESTROY` objective and the turn limit (S9). No live aliens or soldiers is decided in
    `NextTurnState::close`, after the new side's environmental conditions and reinforcements (S11, with S12's wave), on
    a fresh `tallyUnits` that skips psi-captured and surrendering units (S9). With `battleAutoEnd` off, a battle with
    no live aliens continues until the player ends the turn. The plan records a pending outcome that branch 7 consumes.
  - **Panic.** `prepareMorale` rolls `100 - 2 * morale`, then berserk at one in three or `berserkChance`. Half of the
    panicking units flee: they drop both hands' weapons, and up to 20 targets within 5 tiles are tried, going down a
    level after 10 and 15 tries. `UnitPanicBState` clears the time units last. The player's panics run before any
    player action, also after a load (`init`).
  - **Timed grenades.** `endTurn` builds a timed grenade's blast as `GetBeforeShoot(BA_TRIGGER_TIMED_GRENADE, owner,
    item)`, with the owner null for an item on the ground. `UpdateAttacker` then gives the previous owner, as
    branch 5's `ProximityAttack` does.
  - **Environmental conditions** come from the `RuleEnviroEffects` of the battle. They spare the player at turns 0
    and 1, and hit the hostile and neutral sides only while a hostile unit stands. They deal direct damage with no
    power bonus, range reduction, area or terrain damage, then run `checkForCasualties` (`hiddenExplosion` true).
  - **Recovery bonuses are stat bonuses.** `updateUnitStats` adds `RuleSoldierBonus` recovery and the armor's
    `get*Recovery` (`RuleStatBonus`), so branch 5's coefficient form covers them, and only a scripted form needs
    branch 8.
  - **Item uses.** `MedikitState` is a screen of three buttons over `TileEngine::medikitUse`, and the auto medikit
    types skip it. The scanner shows `getMotionPoints`. The mind probe opens `UnitInfoState`, a Phase 8 screen, so
    both are hidden information that the port answers through viewer-scoped queries.
  - **Skills are scripts.** `TileEngine::skillUse` asks the `skillUseUnit` script whether to continue and spend time
    units; with no script the skill continues into its action.
  - **The visibility parser is read-only.** `VisibilityUnitParser` takes const units, a const tile and the rules, plus
    a `BattleUnitVisibility` tag. The new-turn parsers take writable units and items.
- Not yet checked against the reference, left to the owning slice: the phases of `brutalThink` after phase 1, `RuleSkill`'s fields and
  `SkillMenuState`'s checks, the scanner's range (`ScannerView`), and the set of const bindings the visibility
  parser reaches (S7 lists them from the script API catalog).

### Refusals this branch inherits, and the slice that retires each

| Refusal | From | Retired by |
|---|---|---|
| Branch 3's named gap "queries carry no player yet" | branch 3 | S1 |
| `battle.visibility-script-unsupported` (owner was branch 8) | branch 4 S4 | S8 (plan change, audit C2): retired, replaced by the narrower `battle.visibility-script-binding-unsupported` |
| `battle.turn-recovery-script-unsupported` (branch 8) | branch 3 S3 | S10 narrowed it to the scripted form (a recovery bonus written as code, or a global event of its parser; still branch 8) |
| `battle.walk-unit-busy-unsupported` | branch 4 S8 | S11: retired; a walk or up-and-down move of a unit that is not standing is input validation, `battle.walk-unit-not-standing` (not an unsupported rule: a panic runs before any command) |
| `battle.reinforcements-unsupported` | branch 3 S3 | S12: retired; the waves deploy. What the reference would throw on a wave that could deploy is the new `battle.reinforcements-invalid` (input validation) |
| `battle.psi-unsupported` (the gate's psi ammunition case, `ExplosionState.Init`'s exception, the action menu, the psi button) | branches 3 and 5 | S13 retired it in the rules (the gate's case, the exception and the menu's `Unsupported`); what is left is the client's own: the psi button and the psi lines refuse with it until S27 |
| `battle.item-use-unsupported` (the medikit, scanner and mind probe lines) | branch 5 S10 | S14 retired it in the rules (the menu lists the use lines, `Attack` with `Use` and `UseMedikit` run them); the client's lines still refuse with `battle.item-use-unsupported (Phase 7 branch 6 S27)` until S27 |
| `battle.skills-unsupported` | branch 3 | S15 retired it in the rules (`skillMenuCheck`, the menu, `UseSkill` and `Attack.Skill` run skills); the client's skills button still refuses with `battle.skills-unsupported (Phase 7 branch 6)` until S27 |
| `battle.skill-action-unsupported` | branch 6 S15 | S15 names it (a skill that primes, unprimes, turns, walks, kneels, rethinks or fights at close quarters); the plan's S27 row owns the targeting click and the skill's aim cursor |
| `battle.hostile-reserve-unsupported` | branch 4 S1 | S16 part 1: retired (the hostile `checkReservedTU` is ported; `HostilePanicRefusal`, the door's refusal and `ReservedTimeUnitsResult.Unsupported` are gone) |
| The client's `battle.end-turn-unsupported`, `battle.zero-time-units-unsupported`, `battle.deselect-unsupported` | branch 3 | S26: retired (the end turn button and key send `EndTurn`, the zero time units button and key send `ClearTimeUnits`, the deselect key is "next and stop"; Esc is the options menu's, `BattlescapeClient.OptionsCode`) |

Kept by their owners: `battle.no-live-aliens`, `battle.no-live-soldiers`, `battle.abort-unsupported` (branch 7);
`battle.new-turn-script-unsupported`, `battle.combat-script-unsupported`, `battle.stat-bonus-script-unsupported`,
`battle.minimap-unsupported` (branch 8, or Phase 8 for the minimap); `battle.unit-stats-unsupported`,
`battle.options-unsupported`, `battle.preview-unsupported`, `battle.briefing-info-unsupported`,
`battle.alien-inventory-unsupported`, `battle.wounded-indicators-unsupported` (the client), `battle.ufopaedia-unsupported`
(`BattleViewModel`) (Phase 8); `battle.cancel-walk-unsupported` (the client; permanent, ADR 0037: the host's walk
finishes within the command). The inventory screen's `battle.inventory-layout-screens-unsupported`,
`-clear-unsupported`, `-autoequip-unsupported`, `-template-unsupported`, `-rename-unsupported` and
`-section-unsupported` name no owner; they are not this branch's.

Refusals this branch adds:
- `battle.outcome-unsupported` (branch 7): commands and saving after the battle's outcome is pending (S9 records the
  `MUST_DESTROY` and turn-limit outcomes, S11 the live-unit one; S11 is the first command that can reach them, and
  tests the refusal of a later command and of a save).
- The interim `battle.ai-turn-unsupported` (S11 until S25, narrowed by S20; retired by S25): `EndTurn` refused before any change while
  a side it would run (an AI-controlled one) had a live unit, an unconscious unit that can wake, a unit that a death
  or blast could convert or spawn, or (from S12) a wave that brings one, whose AI was not ported yet.
- The interim `battle.human-side-ai-units-unsupported` (the branch audit fixes until S25; retired by S25): `EndTurn` refused before any change when the side it would stop at was a human-played hostile or neutral side holding an
  AI-controlled unit (by its own or its home controller: a mind-controlled alien counted), a unit whose death would spawn one, a primed spawning item or a wave that brings one; S25 runs those units' turn after the side's panics.
- The interim `battle.reinforcements-unsupported` in `EndTurn` and the briefing (S11 until S12) is retired by S12.
- `battle.save-after-start-waves-unsupported` (S12): no save in the inventory phase once a turn-0 wave came to its odds (the reference cannot save before turn 1; a reload would run the wave again). It ends when the first turn starts.
- The interim `battle.unit-new-turn-unsupported` (S9) is retired by S10: the units' own turns are ported.

## S1 — Session queries and unit ownership (B1, B4)

Port structure, no reference function. Plan row: [S1](phase-7-plan.md#branch-6--battle-turns-and-ai).

- The battle's host-side queries are one interface, `IBattleHostQueries` (the four viewer-taking query interfaces plus
  `IBattleControllerQuery`, the controller table of every unit with its faction and slot, not viewer-scoped).
  `CampaignBattles` registers it.
- `CampaignSession.UseCampaign(provider, slotPlayer)` wires the session to the campaign through the new
  `ICampaignQueryProvider` (`CampaignState` implements it) and sets `Controllers` to a `BattleUnitControllers` over the
  controller table. A provider with no battle capability leaves a `Controllers` the caller set. A second call rewires
  the session and the handles already attached (the per-player queries are cached per session and cleared on rewiring).
- `BattleUnitControllers.ControllerOf` reads that table for every faction, so a human slot owns hostile units. An AI
  unit and an unknown unit belong to nobody, and a command for either is refused as `session.unit-unknown` ("No unit N is
  available to command"): on purpose, so the refusal does not say whether a hidden unit exists. `ViewerOf(player)` is
  decided in ADR 0038 ("Controllers, factions, viewers").
- `SessionHandle.Battle` is that player's `IBattlePlayerQueries`: the same queries without a viewer parameter, the
  viewer read from the session on every call. A player with no slot gets null and empty answers, `CheckInventoryMove`
  answers `battle.inventory-unit-unavailable`, and `Refusal` is `session.player-has-no-slot` while a battle exists. A
  session that was not wired gives null. `BattlePlayerQueries.ForViewer(host, viewer)` is for hosts with no session (a
  bare campaign in the geoscape and screen tests).
- `SessionHandle.GetQuery` hands out the strategic queries only: it returns null for the campaign, any command target
  and the battle's host queries (the viewer-taking ones and the controller table), so a client cannot choose a viewer
  or command around the session. `CampaignState` publishes its readiness and research queries through an adapter that
  holds no command surface.
- What still chooses a viewer: `ForCampaign` for a host with no session (commands not a `SessionHandle`) builds
  `BattlePlayerQueries.ForViewer(host, BattleViewer.LocalPlayer)`, and `BattleViewModel.Viewer` falls back to
  `LocalPlayer` while the player's viewer is null (a player with no slot). A client built on a handle whose session
  was not wired gets no battle at all. `Oxce.Engine` holds no `CampaignState` (a test walks member types, generic
  arguments and arrays) and none through the handle at run time (a test reads the handle's queries).
- Tests (`BattleSessionQueryTests`): a query answers for the player's faction only; a player with no slot (its
  refusal, the briefing); a hostile unit owned by a second slot; an AI unit refused; the viewer's majority, tie, lowest
  slot, slot map and change of ownership; the session's rewiring; the handle's nulls; no `CampaignState` in
  `Oxce.Engine`. The existing geoscape, screen and battle loop tests changed only in how they build the context.

Open: `BattleInventoryScreen`'s default unit is the viewer's lowest slot's first unit, so a player holding two slots in
its faction never defaults to the higher slot's units (Low; the engine has no player-to-slot map, so it stays open). `IBattlePlayerQueries.Refusal` is read by the geoscape client since S26 (the status while no battle screen opens for a player with no unit). The viewer is recomputed from the controller table on every query, with allocations (cache it by
battle revision if S16's AI turns make it a cost).

## S2 — Per-viewer events (B2)

Port structure, no reference function. Plan row: [S2](phase-7-plan.md#branch-6--battle-turns-and-ai).

- **Stamp when raised.** `BattleEventSink` stamps every event with the factions that see each unit it names (a bit per
  `BattleFaction`, `BattleState.FactionsSeeing`: the unit's own faction, the player also through an always visible armor,
  others once spotted), the faction each unit belongs to, and for a blast or a fire the factions that know its tile
  (`BattleState.FactionsKnowing`: the side on turn, the player through a visible tile, the others through a discovered or
  explored one). A command's own result events (`UnitSelected`, the inventory and reserve events and the like) are
  stamped in `BattleRuntime.Guard` when the result is assembled. The stamps live until the next command empties the sink.
- **One table, `BattleEventAudience`.** Per event type: the unit IDs it names, whether only the unit's own faction hears it,
  and what a viewer who does not see them gets. A test requires every battle `ICampaignEvent` (in `Oxce.Gameplay.Contracts` since S4) to be in
  the table, the place table or `UnitLess`, so a branch 6 event cannot be added unfiltered. A battle event with a rule and no
  stamp is dropped (the filter fails closed), and with no battle in play the battle's events are dropped.
  - Dropped when the unit it is about is unseen: `UnitHit`, `UnitDied`, `UnitKnockedOut`, `UnitIgnited`,
    `UnitCloseQuartersFailed`, the walk and turn events, `UnitFell`, `UnitKneeled`, `UnitConverted` (both units unseen).
  - Blanked to -1 when only mentioned: the attacker of a hit, the killer of a death or knock-out, the defender of a failed
    close quarters check, and the unseen unit of a conversion. `UnitFired` by an unseen shooter keeps trajectory, kind and
    impact and loses the unit, weapon and ammunition IDs. `UnitMeleeAttacked` shows the seen side and is dropped when neither is seen.
  - Hidden state of a seen unit of another side (the reference shows health, time units and energy for the selected own unit
    only): `UnitHit` shows -1 for the health lost and left, `UnitStepped`, `UnitWalkTurned`, `UnitWalkOpenedDoor`, `UnitTurned`,
    `UnitWalkEnded`, `UnitKneeled` show 0 time units and energy spent, `UnitTurned.Stop` and `UnitWalkEnded.Stop` show
    `Arrived`, and a failed close quarters check shows its defender's spend as 0 when the viewer's side does not own the defender.
  - Own faction only (even when spotted): `UnitSelected`, `UnitSkipped`, `TimeUnitReserveChanged`, `ActiveHandChanged`,
    `HandForReactionsChanged`, the inventory events, `ItemPrimed`/`ItemUnprimed`, `UnitsSpotted`, `UnitAttackStopped` (popState warns
    the player's side only). `BattleFirstTurnStarted` reaches everyone; its selected unit shows to its own side only (-1 is no unit).
  - By tile: `BattleExploded` (its voxel's tile) and `TileIgnited` reach the side on turn and the factions that know the tile.
  - Everyone: the briefing events, `BattleStarted`, and every event that is not the battle's.
- **The session applies it.** `IBattleEventAudience.FilterEvents(events, viewer)` is part of `IBattleHostQueries` (so
  `SessionHandle.GetQuery` hands it out to nobody). `CampaignSession` filters each attached client's batch for its player's
  viewer (`BattleUnitControllers.ViewerOf`, read once and only when a stamped event is in the batch) and the sender's returned
  result. A client with nothing left to hear is not called. A player with no viewer sees no unit and gets the rest.
- **The sender's command stays with the sender.** `SessionEvents.Command` is nullable: the sender, and every client for a host
  command (clock, extensions), get it; other players get null. `CampaignSessionTests` changed for it.
- Tests (`BattleEventFilterTests`): dropping and the stamp of the moment of raising, blanked killers and attackers, a shot by an
  unseen shooter, melee and close quarters, health, spend and stop reasons, blasts and fires by tile and turn, the first turn,
  conversions, an audience check for every other unit event type, an always visible armor and a neutral viewer, the fail-closed
  cases, the table's coverage, the session's batches (sender, a player of the same side, the hostile side), one hidden shot to two
  clients of different factions, an unseen walker's real `WalkUnit` reaching neither the other client nor its overview, and the sender's own answer.

Moved to S26 (plan row and B2 decision updated): the battle client's replay of the session's batches (an `ISessionClient` in
`src/`), with the AI turns' replay; no client in `src/` implements `ISessionClient` yet. Not a refusal: no player can reach it.
Left as is: a blast shows its power and radius to every faction that knows its tile (the reference draws a big blast on any turn
and does not hide the numbers; a client may use them). A unit that is only mentioned (an attacker, a killer) and seen keeps its ID.

## S3 — Host clock (B3, A4's `GeoscapeClient` part)

Port structure; the reference timers are `GeoscapeState::think` (the dogfight timer, then the geoscape timer) and `timeAdvance`.
Plan row: [S3](phase-7-plan.md#branch-6--battle-turns-and-ai).

- **Clock requests are commands** (`ClockCommands.cs`, `IClockCommand`): `SelectClockSpeed`, `ResetClockSpeed`, `InterruptClock`,
  `ReportClockCover(bool)` and `AdvanceClock(ticks)`. `CampaignSession.Execute` runs them itself under its lock after the attachment
  check, so a detached sender is refused (`session.player-not-attached`). A speed or reset raises `ClockChanged` (broadcast like any
  event; other players get no sender command). A cover and an interrupt raise nothing (a cover is sent every frame). An undefined
  speed is refused (`session.clock-speed-invalid`) before any change; `ExecuteAsHost` refuses a clock command
  (`session.clock-command-from-host`). `AdvanceClock` is `SessionClock.Advance` (refused while any player covers, or halted). An `IClockCommand` the session does not know is
  refused `session.clock-request-unknown`.
  `SessionClock`'s mutators are internal (visible to the test assemblies): only the session calls them; clients read `Speed`, `Running`, `HaltReason`, `Owed`, `Covered`.
  A cover or an interrupt raises no event (a cover is observable through `Clock.Covered`, but no client shows another player's yet).
- **The host pumps.** `CampaignSession.Pump(elapsed)` is one host frame: the dogfight timer (`DogfightClock`, 30 ms, one
  `AdvanceInterceptions` per step, at most one extra step banked, nothing while a player covers; a step the client answers with a popup
  (a refusal) or that fails stops the timer and leaves the clock no time that frame; an ended interception does not stop it, as
  `Timer::think` breaks only when the state is no longer on top; `InterruptClock` drops the remainder) and then the clock.
  A session nobody wired (`UseCampaign`/`UseQueries`) reads the interceptions from its own queries when they are a provider. The clock runs only when the host's own decision allows it
  (`TimeCanRun`: no player covers, the world was entered, every interception window minimized). "World entered" latches once the
  starting base was seen placed, so a lost base does not stop the tick that finds no base (the campaign's end).
  An internal error after the transaction gate halts the clock (the old client message) or is a notice for the dogfight step; the
  session no longer needs a client to decide what a failure means.
- **Notices.** A client reads what the pump left through `SessionHandle.TakeHostNotices()` (`HostNotice`: the command that ran, its
  events filtered for the player's viewer, the fault; the command is `AdvanceInterceptions` or the clock's `AdvanceCampaignTime`). The first call asks for notices and
  returns none; a client that never asked keeps none. This is the pull side of the delivery the session already gives
  `ISessionClient.OnEvents` (the broadcast still reaches every attached client); S26's battle client may use either.
- **Host loop.** `Oxce.App` wraps the geoscape client in `HostPumpedLoopClient` (`Oxce.Engine`), which pumps the current session once
  per frame and then ticks the client. It sets `HostLoopRunning`; while that is true `SessionHandle.PumpWithoutHostLoop` (what
  `GeoscapeClient` calls from its tick) does nothing, so no client ticks the clock on top of the host. Without a host loop (tests, a client over
  a bare campaign) the client's tick is the frame, so the existing geoscape tests run unchanged; two clients ticking without a host loop pump twice.
- **`GeoscapeClient`.** It sends every clock request as a command through its handle, reports `Covered || entry blocked` (the
  window and world checks are the host's now; `TimeCanRun` reports the cover and returns `SessionHandle.TimeCanRun`; a popup, choice or name
  box that opens sends the interrupt and the cover together so the host does not step beneath it), applies notices (refresh, popups for the events, a refused dogfight step as a popup, a fault
  as status) and no longer holds a clock, a dogfight timer or the interpretation of a host failure. A client over a bare campaign
  (`CampaignUiSession.ForCampaign(campaign, campaign, campaign)`) runs a private session over it for the clock only (`CampaignSession.UseQueries`
  wires the typed queries without battle ownership); its other commands still go straight to the campaign. `CampaignUiSession.Handle`
  carries the handle (`Clock` is derived from it), and the logistics client's manual advance is `AdvanceClock`.
- Tests: `HostClockTests` (compat: the dogfight timer with no client and time waiting for the open window, another player's cover pausing both
  timers and a leaving player releasing it, two clients ticking once, a speed request with a sender and the refusals, the manual advance's
  policy, a failing clock and a failing dogfight step, notices, an unwired session, an interrupt dropping the remainder, a refused step
  skipping the clock, an ended interception leaving the timer, the world latch, the unknown request, the client's status and popup for a
  failed or refused step); `GeoscapeClientTests` (a client behind a host loop leaves the clock to the host and
  its speed key is a command others hear); `HostPumpedLoopClientTests`. The existing geoscape, interception, landing, base attack and
  hunting tests are unchanged.

Open: `SessionClock.Tick` still blocks a frame's remaining chunks only by its own budget.

## S4 — Contracts and layering (B5)

Port structure, no reference function. Plan row: [S4](phase-7-plan.md#branch-6--battle-turns-and-ai).

- **`Oxce.Gameplay.Contracts`** (`src/Oxce.Gameplay/Contracts/`) holds what the session, the battle and the clients share, moved with
  no change of content (types keep their names; only namespaces and `using` lines changed):
  - session: `PlayerId`, `IActorCommandTarget`, `IHostRoutedCommands`, `IUnitCommand`, `IUnitControllers`, `ISessionClient`,
    `SessionEvents`, `SessionReasons`, and the clock's commands, `ClockChanged` and `HostNotice` (`ClockCommands.cs`);
  - battle: the commands, events, views and queries (`BattleContracts`, `BattleHostContracts`, `BattleViewContracts`,
    `BattleAimContracts`, `BattleInventoryContracts`, `BattleMovementContracts`, `BattleReserveContracts`, `BattleEventContracts`),
    the per-player `IBattlePlayerQueries`, the data enums the views carry (`BattleDoorResult`, `BattleTilePart`) and every
    reason class: flow, attack, shot, prime, selection, inventory, movement, the aim menu's (`BattleAimReasons`) and the host
    layer's (`BattleHostReasons`: faulted battle, unknown command, battle in progress, no deployment, no terrain files, the
    generation failure code, the interim hostile reserve), in `BattleReasons.cs` or the contract file of their command.
  - Left where it is: `CampaignSession`, `SessionHandle`, `SessionClock`, `BattlePlayerQueries`, `BattleUnitControllers`
    (`Sessions`); `BattleState`, `BattleEventSink`, `BattleEventAudience`, `CampaignBattles` and the rules (`Battles`).
- **Layering** (`NamespaceLayeringTests`, namespace level, over the compiled assemblies: base types, interfaces, member
  signatures, locals and every type a method body names, closures and state machines included):
  - `Contracts` is an allow-list: its own namespace and six `Campaigns` base types (`ICampaignCommand`, `ICampaignEvent`,
    `ICampaignCommandTarget`, `CampaignCommandResult`, `CampaignReason`, `CampaignTimeSpeed`); nothing else, so no `Battles`,
    `Sessions`, `Campaigns.World` or `CampaignState`;
  - `Sessions` names no `Battles` type; `Battles` names no `Sessions` type;
  - `Oxce.Engine` is an allow-list of `Contracts`, `Sessions` and the two exempt campaign namespaces (so a new `Oxce.Gameplay`
    namespace, or the root namespace, is refused until listed), and names no `Battles` type and not `CampaignState` (which a
    branch 6 S1 test already held).
  - Not seen by the scan: custom attributes, generic constraints and inlined constants (an enum literal or `const` of an internal
    `Battles` type used from `Sessions` leaves no token). None exists today.
  - `Sessions` still names `Campaigns.World` (`ICampaignInterceptionQuery`, `AdvanceInterceptions`, from S3): the plan lists
    no rule against it, so it is allowed; it goes when the interception queries get a contracts home.
  - Exemption, as the plan says: the geoscape screens use `Oxce.Gameplay.Campaigns` and `Campaigns.World` (campaign commands,
    events and views); not moved. A test requires the engine to still use both, so the exemption cannot outlive the use.
    Phase 8's client work finishes the geoscape contracts.
- Tests: `NamespaceLayeringTests` (the production rules; the contracts' content and that the implementations stay out; a
  planted reference in each of eleven forms (field, property, parameter, generic argument, local, interface implemented, interface
  signature, construction, static call, lambda, type test; a base type is not planted because no `Battles` class is unsealed), a
  forbidden type name, the allow-list (a root-namespace type and a `Campaigns` implementation type found, a listed type and a
  `Contracts` type not), with a clean type that must not be found; the exemptions still in use). Mutation-checked by hand: a `Battles` call
  planted in `Sessions`, in `Oxce.Engine`, and a `Sessions` call planted in `Contracts` each fail the production test.
  `BattleEventFilterTests` (every battle event has an audience rule) now looks for the events in `Contracts` as well as `Battles`.
  Every other test changed only in `using` lines and namespace-qualified names (`BattleLineOfFireTests`, `BattleRuntimeTests`,
  `CampaignLogisticsClientTests`, `CampaignCapabilityRegistryTests`, and the host reasons' new home in a few others). Mechanical
  scripts: moved the declarations, added the `using` lines, rewrote qualified names (`Sessions.X`, `Battles.X`,
  `Battles.Terrain.X` to `Contracts.X`) and removed the `using` lines of `Sessions`, `Battles`, `Battles.Terrain` and
  `Battles.Generation` that no file text names any more (32 source files, the build is the check); no other edit.
- `docs/architecture.md` records the layering in "Dependency direction".

Open: the architecture test does not look at `Oxce.Savegames` or `Oxce.Extensions`, which also use contract types.

## S5 — One projection per rule family (A5, first part)

Port structure, no reference function. Plan row: [S5](phase-7-plan.md). Mechanical, like S5c: no rule outcome, refusal or save output changes.

- **One projection per family.** The catalog's `Items`, `Armors` and `Units` families (`RuntimeItemRule`, `RuntimeArmorRule`,
  `RuntimeUnitRule`) now carry the battle's fields as `Battle` (`RuntimeBattleItem`, `RuntimeBattleArmor`, `RuntimeBattleUnitRule`),
  built once inside the family's own registration in `RuntimeRuleLinker` (the existing `BuildFamily` lambdas of the one `Link` method; the audit's
  split of that method is still not done) (`RuntimeBattleEquipment.ItemOf`, `ArmorOf`, `UnitOf`; the
  field mapping is the old `Link` code moved, not changed). The battle types stay separate records, so the strategic projection and
  every battle read keep their shape; `Battle` throws `InvalidOperationException` on a projection built by hand without it (their
  `ToString` prints the type only, so describing one in a failed assertion does not throw). Residual duplication inside one projection: an item's
  replaced categories (`Categories` and `Battle.Categories`) and `fixedWeapon` (`VehicleArmor` and `Battle.Fixed`) are computed twice from the same input.
- **`RuntimeBattleEquipment`** lost its `Items`, `Armors` and `Units` dictionaries and no longer takes `Phase3ContentCatalog`:
  `Link(personnel, equipmentProduction)` builds what is left (inventories, the soldiers' special weapons, heights and morale, category
  inventory orders, weapon sets).
- **Lookups.** `RuntimeRuleCatalog.BattleItem`, `BattleArmor`, `BattleUnit` (throw `KeyNotFoundException` like `GetRequiredValue`) and
  `TryGetBattleItem`, `TryGetBattleArmor`, `TryGetBattleUnit` replace the dictionary reads (S6 replaces the string lookups with handles
  held by units and items). The three families come from the same typed sections the dictionaries did, so every old `ContainsKey`
  next to a family `TryGet` was redundant and is gone; a missing reference still fails at link with the same error (none of the
  linking changed).
- **The compiled content cache** needed no change: it restores the typed content and links again, so the restored catalog carries the
  projections; `StrategicReadinessTestContent` (fresh versus restored, `ContentStateDump`) now compares them as part of the families.
- Mechanical script (a local temporary one, not in the repository): rewrote `X.Battle.Equipment.Items[e]` to `X.BattleItem(e)`, and the `Armors`, `Units`
  forms, and `.TryGetValue(` to `.TryGetBattleItem(` (the files that held the lookups in `src` and `tests`); the build and the tests of the changed classes pass.
  Hand edits: the `GetValueOrDefault`, `ContainsKey` and local-`equipment` sites (`BattleCasualties`, `BattleMovement`,
  `BattleStateItems`, `BattleStateUnits`, `UnitEquipment`, `OxceBattleSave.Units`).
- Tests: `BattleCombatGroundworkTests.TheBattleFieldsAreTheCatalogsOwnFamilyProjectionsLookedUpByType` (the lookup is the family's
  projection by handle; missing types; a hand-built projection has no battle fields and still prints) and
  `EveryFamilyProjectionsBattleFieldsAgreeWithItsStrategicFieldsFromTheSameRule` (corpus: item categories, armor sides, unit lookups). The plan's
  "fields equal the old projection" test is covered by the existing groundwork and oracle classes, which read every moved field on the corpus
  and passed unchanged apart from the lookup call, and by the mapping being the old code moved; "a missing reference fails at link" is covered by
  the existing link-failure tests, since no linking changed. Every other changed test differs only in the
  lookup call. Run: the eleven changed compatibility classes (353 tests), `BattleStartTests`, `BattleEntryPointTests` (fresh versus
  restored content), `BattleStateTests`.

## S6 — Rule references on units and items (A5, second part)

Port structure, no reference function (`BattleItem::_rules`, `BattleUnit::_unitRules` and `_armor` are the reference's own pointers). Plan row:
[S6](phase-7-plan.md). Mechanical, like S5: no rule outcome, refusal or save output changes.

- **`BattleItem.Rule`** (`RuntimeItemRule`, with `BattleRule` for its `Battle` projection and `HasRule`) and **`BattleUnit.UnitRule`**
  (`RuntimeBattleUnitRule?`, null for a soldier, as the reference sets `_unitRules` only in the unit constructor, and for a type the catalog lacks; the guards `SoldierId is null` stay where the old lookups had them, now redundant) and
  **`BattleUnit.Armor`** (`RuntimeArmorRule?`). `ItemType`, `UnitType` and `ArmorId` stay for saves and queries.
- **Where they are resolved.** `ConstructItem` (every generated and restored item) and `ConvertItemToCorpse` (`ItemType` is the only
  setter and clears the rule, so it must `BindRule` again) bind items; `NewUnit` and `SoldierUnit` (every generated and restored unit: the
  load goes through `NewUnit`) bind units; `AddItem` and `AddUnit` bind what is still unbound when the battle has rules (items and units
  built by hand in tests). An armor transformation chooses the armor before the unit is created (`TempUnitArmor`), so the handle needs no later update: `ArmorId` is init-only.
- **Reads.** `RequiredRules.BattleItem(x.ItemType)`, `ItemRuleOf(x.ItemType)`, `UnitEquipment.BattleItemRule(x.ItemType)`, `TryGetBattleUnit(x.UnitType, ...)`,
  `TryGetBattleArmor(x.ArmorId, ...)` and the `Items`/`Armors` `TryGet` forms keyed by an item's or a unit's own type became `x.BattleRule`,
  `x.Rule`, `x.UnitRule` and `x.Armor` (about 130 sites in `Oxce.Gameplay.Battles`). The catalog's string lookups stay for the sites that hold only a
  string (a type read from a rule, a save, a deployment or a test), which `Oxce.Savegames` and the generator still use.
- **Statics.** Nineteen helpers that read only the rule now are `static` (the analyzer requires it: `IsSniper`, `IntelligenceOf`, `ArcingShot`,
  `IsOutOfRange`, `CalculateLimits`, `ActionConfig`, `AmmoQuantityOf` and others); the callers in `src` and three test classes name `BattleState`.
- **Unbound units and items.** A unit built by hand and never added to a battle with rules is unbound. The unit methods that take a catalog
  (`ArmorOf(catalog, unit)`, `UsesBrutalAi`, `AvoidsFire`, `SpotterDuration`, `HeightsOf`) call `EnsureBound(catalog)` first, so they bind to the
  catalog they are asked with (one contract, no `RulesBound` special case in `ArmorOf`); the battle's own readers see only units that `AddUnit`
  bound. An unbound item's `Rule` throws `InvalidOperationException` (as `ItemRuleOf` did, which `BattleState.Restore` and `CampaignSession` catch).
  The generator's item reads (`UnitEquipment`, `XcomCargo`) use `item.Rule`. The binds in `NewUnit` and `SoldierUnit` matter for code that reads a
  unit between construction and `AddUnit` (the equipment). The refusal inventory classes "Item {ItemType} has no bound rule." as an invariant (override in the generator).
- Mechanical scripts (local, not in the repository): a regex rewrite of the lookups above, a loop that qualified the instance calls of the new statics with the build's CS0176 errors; the build is the check. Hand edits: `BattleInventory` (`RuleBattleType`, `ItemRule`), `BattleLighting`, `BattleFirstTurn`, `BattleStateItems.CaptureItem`, `BattleCasualties.CorpseItems`.
- Tests: `BattleSaveItemTests.UnitsAndItemsHoldTheCatalogsRuleObjectsWhenGeneratedAndWhenRestored` (generated and restored items, armors and non-soldier unit rules are the catalog's own
  objects, including the conditionally recovered items, and the restored unit's rules equal the generated unit's), `AnItemWhoseTypeChangesDropsItsRuleUntilItIsBoundAgain` (the type setter and the unknown-type case),
  `ASoldiersUnitRuleIsNullAndAnUnboundUnitBindsToTheCatalogItIsAskedWith`, `BattleCasualtyTests.ACarriedUnitsBodyItemTakesTheCorpseRuleOfItsArmorAndIsBoundToIt`
  (the corpse conversion rebinds; mutation-checked) and `BattleStartTests` (`TheEnvironmentOrTheStartingConditionChangesTheSoldiersBattleArmor` and the
  depth case assert `soldier.Armor` is the transformed armor's rule object). The existing battle classes are the "no outcome changes" check.
- Verified: the full suites passed (5117/5117) before the audit's fixes; after them `BattleSaveItemTests`, `BattleCasualtyTests` and `BattleStartTests` pass and `verify.py --quick` ran (below).

## S7 — Battle script object model (C2, first part)

Reference: `Savegame/BattleUnit.cpp` (`ScriptRegister`, the `*Script` wrappers above it), `Savegame/BattleItem.cpp`, `Savegame/Tile.cpp` (`Position` and `Tile`),
`Engine/Script.cpp` (the host-call and register layout), `Battlescape/Position.h` (`Sint16` components).

- **Scope: the const closure.** `BattleScriptBindings.Reachable(catalog, "visibilityUnit")` is the catalog's bindings of the parser's group that a const
  parser can call: every binding with no `ptre` parameter (a script may declare `var ptr X x;` of any type, so the reach from the parser's inputs is not a limit),
  but the four `ByFaction` forms (below). It is 382 bindings (an editable receiver, such as `getMoraleMax`, `getSpawnUnit*` and `getVisibleUnitsCount`, which the
  reference registers non-const, is not in it). The write side (setters, `makeDiscovered`, `disableIndicators`) is branch 8's, with the writable families. The
  const getters of `BattleGame`, `GeoscapeGame`, `Time`, `Country` and `RuleCountry` (37 declarations) are in the closure but are not the write side: no input of
  `visibilityUnit` is such an object, so a script holds only a null of them, and `RegisterNullOnly` answers each result's default (0, null, empty text) as the
  reference's null receiver does. The real values come with the parsers that hand those objects over (branch 8); `phase-7-plan.md`'s S7 row says so.
- **Bound now (140 declarations, 12 binding families; the whole closure is 140 + 185 + 37 null-only + 20 left).** `BattleScriptBindings` (`Oxce.Gameplay.Battles`, internal) holds one handler per catalog name;
  `BattleScriptHost(battle).Providers(program)` builds the VM's `ScriptHostBindings` for a compiled program (unbound names are left out, so the VM reports
  a missing provider). `Position` (`set`, `add`, `sub`, `mul` by int and by `Position`, `muldiv`, `getX`..`addZ`; components wrap to `Sint16` and a zero
  `muldiv` divisor clears the position), `Tile` (position, fire, smoke, shade, discovery bits, unit, tile and voxel distances, special tile types; `BattleScriptTile`
  is the receiver), `BattleItem` (id, rule, corpse unit, owner, previous owner, slot, glow, total weight, ammunition and fuse values, heal items, move cost
  percent) and `BattleUnit` (identity and rank, status flags, stats and current values with their maxima, armor by side, wounds, `Stats.*`, `Exp.*`, move
  costs, view distances, hands, position, spotted counters, `reduceBy*`, rule references, tile shade).
- **VM change.** A `Position` is three registers; a host call now sees it as one value (`ScriptRuntimeValue.FromPosition`, `Y`, `Z`) and writes it back to the
  three registers (`ScriptVmCore.InvokeHost`, only for context providers). Before, no binding could read or write a `Position`. The compiler follows (audit
  closure): `var Position q p;`, `set q p` (the compiler's own two-parameter `set`, which the battle host answers with a whole-value copy, as it does for pointers
  and `null`; the four-parameter `set` stays the three-int constructor), `clear p` and `swap p q` act on all three registers, a declaration with no value clears all
  three, and `if eq p q` (the reference's `test_eq` on Positions) is refused at compile time with a message naming Position (no clause form for a three-register
  compare; scripts compare the components). The VM's per-call loop over a declaration's parameters is an indexed loop: a `foreach` allocated an enumerator per host
  call, which broke `StrategicWorldEnduranceTests`' per-UFO allocation bound (the full verify's one failure).
- **The `ByFaction` getters are not callable.** `getTurnsSinceSpottedByFaction` and `getTurnsLeftSpottedForSnipersByFaction` (and the two setters) take a
  `UnitFaction` the script metadata leaves out, so the reference's `overloadCustomProc` never matches them and no script compiles a call. `ScriptCompiler.ReferenceUncallableBindings`
  makes them an unknown operation here too, and `Reachable` leaves them out (the catalog lists them with a parameter fewer than the native function has).
- **Decisions.** `getPosition` of a unit off the map is where it lies (`RestingPosition`, the reference's `_pos`), (-1, -1, -1) only for a carried body (branch audit A1); `getWalkingPhase` is 0 (the walking
  animation phase is client state in this port); `getReactionScore` truncates with the x64 conversion (NaN and out of range become `int.MinValue`).
  `RuleUnit` is the family value (`rules.Units[...]`), not its battle projection, and a soldier has none. Made internal for the bindings:
  `BattleState.IsFearable`, `IsWoundable`, `ReduceByBravery`, `ReduceByResistance`, `IntelligenceOf`, `GlowRange`, `Glows`, `HandItem`.
- **Second portion (the remaining 205 declarations: 185 bound, 20 deferred).**
  - *Rule getters* (`BattleScriptRuleBindings.cs`): each reachable `RuleArmor`, `RuleDamageType`, `RuleInventory`, `RuleItem`, `RuleMod`, `RuleResearch`,
    `RuleSkill`, `RuleSoldier` and `RuleUnit` name is registered by the catalog and answered by the strategic scripts' own readers
    (`WorldDetectionRuleQueries`, `WorldDetectionTextQueries`, `WorldDetectionDamageQueries`, `WorldDetectionItemQueries`, `WorldDetectionArmorLinks`), so the
    battle and the strategic scripts see one object per rule (`RuntimeItemRule`, `RuntimeArmorRule`, `RuntimeSoldierRule`, `RuntimeUnitRule`,
    `RuntimeInventoryRule`, `RuntimeItemDamageRule`, the topic's id string for `RuleResearch`, the catalog for `RuleMod`) and the rule getters have one implementation.
    The `getDamageTo*` results truncate with the x64 conversion. `RuleInventory.getMoveToCost` answers 0 for a null slot or a missing cost entry (the reference
    reads through a null pointer or past the table there). `RuleMod.getSmokeReduction` leaves its value for a null mod.
  - *Soldier resolver (the open design).* The battle holds only `SoldierId`, so `IBattleCampaignLink` gained `SoldierOf(int)` (a default member answering null; `BattleLink`
    answers `CampaignState.BattleSoldier`, `TrialLink` delegates), the link `Battles` already had for the kill statistics and the memorial. `BattleScriptHost.Soldier(unit)`
    turns it into `BattleScriptSoldier` (id, `BattleSoldier`, the type's `RuntimeSoldierRule`), one object per soldier for the host's life (so `eq` on two reads is true, as for the
    reference's `Soldier*`; `Tile(index)` likewise): null for a non-soldier, a battle with no link, an unknown ID and a soldier with no personal state (the reference still has a `Soldier*` there; the case is unreachable for a campaign soldier). Nothing in
    `Battles` names `Sessions`; `Battles` names `Campaigns` already (`CampaignBattles`, `IBattleCampaignLink`), and `NamespaceLayeringTests` still passes. A dead soldier resolves (as `getSoldier`
    in the reference finds the memorial). `GeoscapeSoldier` binds id, rank, gender, look, look variant, health and mana missing, wound recovery (`ceil` of the recovery), the
    `Stats.*` current stats and `getRuleSoldier`; `BattleUnit` binds `getGeoscapeSoldier`, `getRuleSoldier`, `getLook` and `getLookVariant` (0 for a non-soldier).
  - *Items and inventory* (`BattleScriptInventoryBindings.cs`): `getAmmoItem` and `getAmmoForSlot` (the raw loaded item, slot checked), `getAmmoForAction` (the const form,
    `AmmoForActionType`), `getMoveToCost` (`MoveToCost`, 0 without slot or target), `getActionCost.getTimeUnits` (`BattleUnit.ActionCost`, -1 without the unit),
    `getFuseTimerDefault` (`FuseTimerDefault`, -1 for null); `BattleUnit.getInventoryItem` (index, rule, section, section and rule) and `getSpecialItem` (index) with
    `.size` and the loop (`.init` and `.list`, the compiler's hidden pair, registered under their names). Made internal: `Section`, `MoveToCost`, `SpecialWeapons`.
- **Left (20 declarations, named in the pin).** The `getTag` getters (`BattleItem`, `BattleUnit`, `GeoscapeSoldier`, `RuleArmor`, `RuleItem`, `RuleMod`,
  `RuleResearch`, `RuleSkill`, `RuleSoldier`: 9 names, 12 declarations with the three that have two overloads): they read the content's tag tables, owner-by-owner initial values and the
  mod's globals, which `RuntimeContent.Tags` and `InitialValues` hold and `RuntimeRuleCatalog` does not, and the unit's and item's own script values (state the
  port does not keep on `BattleUnit` and `BattleItem` yet). `RuleMod`'s eight `getSoundOffset*` and `getSpriteOffset*` (the loader's runtime sound and sprite
  sets, which the port does not build). Each stays unbound, so the VM reports a missing provider. The last test of `BattleScriptBindingTests` pins these names and the
  count, so a new binding or a deferral has to change it.
- Tests (`BattleScriptBindingTests`, compiled `visibilityUnit` scripts run with the parser's inputs on the sight tests' arena): unit getters against the
  unit's own values (out-of-range side and body part answer 0), statuses, the view-distance rule, null receivers, `Position` operations and wrapping, tile
  getters and distances, the tile's unit, items through the hands, and the reachable/bound/deferred partition. Mutation-checked: `SideMax` 6 and a dropped `Position.Z` write each fail a test.
- Second-portion tests (`BattleScriptRuleBindingTests`, a partial of the same class): rule getters against the unit's armor, its item's rule and damage, the inventories and the mod
  (including a rule found by type being the item's own object), the soldier through a fake link (every getter, ceil, the missing-stat zero, the non-soldier, an unknown ID and no
  link), the real campaign link resolving the arena's soldier, and the ammunition, fuse, action cost, loop, size, index, rule and section lookups. The pin lists the 17 names left.
  Mutation-checked: `Floor` for the wound recovery's `Ceiling` fails a test.
- Audit closure (`BattleScriptBindingCoverageTests.cs`, a third partial of the class, 12 tests): every unit getter against a distinctive field value (rank, gender,
  mana, energy, floating, kneeled, aggression, the move costs, the spotted counters, `Exp.*`, recolor, `reduceBy*` with the out-of-range type, the rule unit, the
  camouflage branch), every item getter (weight with ammunition, ammo, special, heal, painkiller, stimulant, move cost percent, fuse, owners, slot), a clipless item
  reading 255 rounds (`BattleState.AmmoQuantityOf`), `getGlow` as the flare predicate alone (`BattleState.Glows`: no `StatBonus` call, a counting hook proves it), the
  integer `RuleItem` getters of a null rule answering 0, the rule lookups with a target that is not the first item and the exact move-to-cost, pointer and `Position`
  assignment, the `Position` clear, swap and refused compare, the refused `ByFaction` forms, one object per soldier and per tile, and the 37 null-only getters. Mutation-checked
  (each fails a test): `AmmoQuantity` for `AmmoQuantityOf`, `GlowRange` for `Glows`, the null item rule, the soldier and tile caches, the two-parameter `set`, one register
  for a Position declaration's clear and initialiser, the clear and swap expansion, the uncallable set, the Position condition refusal, the VM's `foreach` (the endurance test).
- Verified: `BattleScriptBindingTests` passes (25) and `NamespaceLayeringTests` (4); `StrategicWorldEnduranceTests` passes (6); `verify.py --quick` passed (format, code map, refusal inventory); the driver runs the full suites.

## S8 — The visibility script family end to end (C2, second part)

Reference: `Battlescape/TileEngine.cpp` (`visible`, `isTileInLOS`, `getVisibleDistanceMaxHelper`, `getTrajectoryDataHelper`), `Savegame/BattleUnit.cpp`
(`VisibilityUnitParser`: the registers), `Mod/ModScript.h`, `Mod/Mod.cpp` (`offset`, the `RuleMod` registrations), `Engine/Script.h` (`ScriptValues::getTag`).

- **The hook.** `IBattleHooks.VisibilityUnit(in BattleVisibilityInputs, int quality)` replaces the old four-argument form. `BattleVisibilityInputs` (a struct, no allocation)
  carries the parser's inputs: the battle, the observer, the target unit (null for `isTileInLOS`, as the reference passes `nullptr`), the target tile, `distance`,
  `distance_max`, `distance_target_max`, the smoke and fire densities and the two near the observer. `BattleSight.VisibleDistanceMax` (was `...MaxVoxel`) now also returns the
  unit's own largest distance in tiles (`visibleDistanceUnitMaxTile`: the better of its dark and day distances, camouflage applied, under the global maximum); both call
  sites build the inputs from what they had worked out.
- **The runner.** `BattleVisibilityScripts` (`Oxce.Gameplay.Battles`, internal) is the content's hooks: `For(content)` is null when no armor script and no global event of
  `visibilityUnit` exists (the battle keeps `DefaultBattleHooks`, so a battle with no script costs nothing and sees as before). It runs the events before, the armor's script (the
  identity `return current_visibility visibility_mode;` for an armor without one) and the events after, through `ScriptEventRunner` (one program: `ScriptVm.ExecuteWithInputs`), on the
  viewer's armor, with the outputs `current_visibility` (the quality) and `visibility_mode` (the tag, null; the engine reads only the first). Per armor type the invocation (programs,
  input order, buffers, frame) is built on first use and reused; the VM's providers are built once per host (`BattleScriptHost.ProvidersFor`). A run allocates nothing (an endurance
  test asserts zero bytes; a closure in the cache lookup allocated 24 bytes per call until the lookup and the build were split). A script that fails at run time (it runs out of steps) is a
  defect, as an exception in a command always is: it faults the battle. The hooks are installed where the battle is made: `BattleState.Restore` installs them for the load's `recalculateFOV` and leaves them,
  and `CampaignBattles.SetBattle` (the runtime) keeps those or, for a generated battle, installs the content's (`VisibilityHooksOf`), so one instance and one set of providers serve a battle. A battle whose
  scripts the gate refuses never gets them (it keeps `DefaultBattleHooks`: a refused battle can only come from a load, and its sight, in the load, in a fall, a casualty or an aim query, must not run a script
  that lacks a binding). A trial copy (`BattleRuntime.Adopt`) takes the live hooks and drops the host its own restore made, so it gets its own host and tag table from the live hooks.
- **The tag getters** (11 of S7's 20 left-out declarations). `ScriptTagTable` (`Oxce.Gameplay.Campaigns`, internal) is the strategic detection scripts' tag reader lifted out of `CampaignWorld`
  (the tag index to name table, the rules' initial values by owner, the mod's globals), which both now use (the price scripts keep their own copy, untouched). One difference: a research
  topic's tags were keyed by reference and are keyed by its ID's value (`OwnerComparer`); an ID names one topic, so a lookup finds the same tags as before. `BattleScriptTagBindings`:
  `BattleUnit.getTag` and `BattleItem.getTag` read the object's own values (`ScriptValues`; null reads 0: the generator leaves them null until a script or a save gives one, and Rosigma's
  stealth tag is such a value) or, for the `RuleArmor` and `RuleItem` tag overloads, the unit's armor's and the item's rule's initial value; `RuleArmor`, `RuleItem`, `RuleSoldier`, `RuleSkill`
  and `RuleResearch` read their rule's initial value, `RuleMod` the global, and `GeoscapeSoldier.getTag` with a `RuleSoldier` tag the soldier rule's. A null receiver or an index with no tag reads 0.
- **Left out, and refused at the gate (9 declarations).** `GeoscapeSoldier.getTag` with a `GeoscapeSoldier` tag (no soldier state in the port keeps tag values: a campaign soldier has none)
  and the eight `RuleMod.getSoundOffset*` and `getSpriteOffset*` (`offset()` compares with the vanilla resource sets' `getMaxSharedFrames` and `getMaxSharedSounds`, which the loader builds from
  the game's own files and the port does not). `BattleScriptBindings.IsBound(declaration)` says which declaration is provided (the name has a handler, and the soldier's own tag is not).
- **The gate and the refusal.** `battle.visibility-script-unsupported` is retired. `BattleState.VisibilityScriptRefusal` still runs at the briefing, the first turn and every command, but now looks
  at every program that can run (the global events' and the scripts of the reachable armors, `ReachableRules`) and refuses with `battle.visibility-script-binding-unsupported` when one
  declares a binding that `IsBound` denies: a script never fails after a command's first change. A load keeps its saved spotting for such a battle (and its default hooks), and otherwise runs `recalculateFOV` with the script.
  `RequireLaterBranch` in the acceptance driver accepts the new code (`battle.*-unsupported`).
- Tests (`BattleVisibilityScriptTests`, 48 cases, `BattleVisibilityScriptAllocationTests` for the zero-byte run alone in the shared `AllocationMeasurement` collection (now in `tests/Shared`), and the three existing classes that named the old refusal, now with a script that calls an offset): every scalar input of the parser reaches the script,
  and the observer, target, tile and `rules`; the null target of a tile-only sight; the values a real sight call passes (a recording hook: the quality equals the engine's formula over the passed inputs,
  `distance_target_max` 20, `distance_max` 324); no script keeps `DefaultBattleHooks` and an identity script sees alike; a unit hidden past a distance for the viewer's armor only; a unit in smoke hidden
  by the script that the engine alone sees, and one raised by a script; the events' order (before, armor, after: `(3 + 100) * 2`) and the identity between events for an armor with no script; 15 tag reads
  (own and rule values of the unit, item, armor, mod, skill, research and soldier, null receivers); the eight offset refusals, and the soldier's own tag refused where its rule tag passes; a scripted battle
  saved and loaded with equal spotting and the load running the script; a load of a refused battle keeping its saved spotting, its default hooks and a sight that does not throw; a load that runs the script (a unit the script hides is not added to the saved spotting,
  the same battle with no script adds it); `distance_target_max` as the better of the dark and day distances, camouflaged, under the global maximum; a getter on a host with no tables reading 0 and the table's
  missing index, rule and mod values; a trial copy running the live hooks on its own units and host; the zero-allocation run. The private `PrivateBattleSaveTests` now also checks that every corpus battle
  holds the content's visibility hooks exactly when it binds scripts and none is refused, and that the three Rosigma saves do (they pass the gate: no offset, no soldier own tag). `BattleScriptBindingTests`' pin lists the nine left names.
  Mutation-checked (each fails a test): the `distance_target_max` input reduced by one, the item's own tag value replaced by 0, the hooks installed for a refused battle, the load not installing them.
- **Sight timings with a script.** A one-off probe (not kept in the tree, so the figures cannot be re-run; the probe was a stopwatch around `RecalculateFov` and the hook) on the 30x30 flat arena (Debug): the whole `RecalculateFov` takes 3.0 ms with no script, with an identity script and with a distance script alike (two
  units, one cross-faction look), and one hook call takes about 2 us. A script that calls `getInventoryItem` or `getSpecialItem` in a loop pays the list rebuild noted below (not measured; none of the
  corpus's visibility scripts that were read does). The private acceptance numbers in `docs/performance-baselines.md` (Rosigma's whole field of view) are the driver's full run to refresh: those battles
  now run the script on a load.
- Verified: `BattleVisibilityScriptTests` (48) and `BattleVisibilityScriptAllocationTests` (1), `BattleScriptBindingTests` (25), `BattleSightTests`, `BattleSightCoverageTests`, `BattleCombatGroundworkTests`, `BattleRuntimeTests`, the four strategic detection
  tag classes (the lifted reader), `NamespaceLayeringTests` (4) and the private `PrivateBattleSaveTests` pass; `verify.py --quick` passed after the code map and the refusal inventory were regenerated; the
  driver runs the full suites.

## S9 — The end of a side's turn

Reference: `BattlescapeGame::endTurn`, `SavedBattleGame::endTurn` and `prepareNewTurn`, `BattleItem::fuseTimeEvent`, `fuseEndTurnUpdate`, `isOwnerIgnored`,
`BattleUnit::updateTurnsSince`, `calculateEnviDamage`, `Tile::prepareNewTurn`'s `applyEnvi`, `BattlescapeGame::tallyUnits` and `isSurrendering`, `newTurnUpdateScripts`.
Port: `BattleTurns.cs` (`BattleState.EndTurn`, `TurnEndRefusal`), `BattleFirstTurn.cs` (`Tally`), `BattleProximity.cs` (`ProximityAttack` with an owner).

- **The entry.** `BattleState.EndTurn()` runs the end of the side on turn to its end and returns a `BattleTurnEnd` (the next side and turn, the casualties, the tally, `BattleComplete`, the outcome).
  The reference runs the parts as states with `_triggerProcessed` and `_endTurnProcessed` re-entering `endTurn` after each push; with the states run to their end the order is linear:
  `closeUfoDoors`; the timed items (not the neutral side's end); every terrain explosion; `fuseEndTurnUpdate` (not neutral); `SavedBattleGame::endTurn`; every terrain explosion again; `checkForCasualties`;
  lighting (`LL_FIRE`, whole map) and `recalculateFOV`; the end check. The caller refuses with `TurnEndRefusal(content, link)` first, runs what the reference thinks after `endTurn` (a state the environment's damage queued, which
  needs a mod's damage type that does not ignore self-destruct, by `RunStates`, then the falls the turn queued by `ResolveFalls`), and does what `NextTurnState` and `think` do next (S10-S12, S16). S11 registers the command.
- **The timed items.** Every item whose owner is not out of the game: on a tile, or carried with `explodeInventory` 2 (anywhere) or 1 (not in a hand), a lit fuse at 0 of a default-behavior, non-instant item
  rolls its `specialChance` (`RNG::percent`, one draw; `BattleState.FuseTimeEvent`) and goes off. A grenade explodes as `GetBeforeShoot(BA_TRIGGER_TIMED_GRENADE, carrier, item)` at the tile's centre
  (plus half the carrier's height, minus the terrain level), the carrier the attacker or, for an item on the ground, the previous owner (`ProximityAttack` takes the owner; with none it is the
  previous owner as before); other items are removed, a special weapon only loses its fuse. A fuse that fails its chance goes back to 1 (`BFT_SET`) or off, and the end-of-turn update then burns a set fuse
  down to 0 in the same turn, as the reference does. The explosions are pushed with `statePushNext`: the first starts at once and each later one goes right behind the running state, so with several the run order is the 1st, the Nth, ..., the 2nd
  (as in the reference's list). `fuseEndTurnUpdate`
  burns a lit fuse over 0 of a default-behavior, non-instant item down a turn.
- **`SavedBattleGame::endTurn`.** The turret reset (`SetDirection(Direction)` for every unit that began on another side); the side order Player, Hostile, Neutral, Player (the turn counts at the last change);
  X-COM's selection kept in `LastSelectedUnitId` (new, unsaved) and returned at its next turn when it is still selectable, else `selectNextPlayerUnit`; `IsCheating` (new, unsaved, as `_cheating`: a turn
  past half the cheat turn with at most two aliens left, or past the cheat turn, from the fresh tally); at X-COM's turn `updateTurnsSince` for every unit that is in the game (with the cheat zeroing the
  units' hostile entry); the new side's `turnsSinceSeen` up by one; every unit that X-COM does not control hidden (`SetSpotted(unit, Player, false)`: the port's per-faction form of `setVisible(false)`, which
  the closing field of view undoes where X-COM sees); the danger flags cleared; `newTurnUpdateScripts`' port part (`ReviveUnconsciousUnits(false)`, `ConvertInfected`; the scripts are refused); at the aliens'
  and the neutral turn `selectNextPlayerUnit` selects a unit of that side. `AIModule::reset` clears two unsaved counters (`_escapeTUs`, `_ambushTUs`) that `BattleAiState` does not have yet: S17 adds them.
- **`SavedBattleGame::prepareNewTurn`** at the change from the neutral side: `SpreadFireAndSmoke` with its `environment` callback now doing `Tile::applyEnvi` (a fire gives the unit on the tile, and the unconscious
  bodies lying there, `setEnviFire(smoke)` unless it burns floors; smoke without fire `setEnviSmoke(smoke / 4 + 1)`, above water only), then every unit's `calculateEnviDamage`: fire damage (`DT_IN`, from below,
  no attacker, `HitByFire`) and a roll to set the unit alight (`40 * modifier` percent, `generate(0, 5 * modifier)` turns, raising `UnitIgnited`), then smoke damage (`DT_SMOKE`, new `BattleDamageTypes.Smoke`).
  Each hurt raises `UnitHit` with no attacker. `FireMaxHit`, `SmokeMaxHit` and `HitByFire` are new runtime state on the unit (`HitByFire` is cleared by S10's `prepareNewTurn`).
- **`tallyUnits`** (`BattleState.Tally`, which the briefing and the first turn already used) is now the reference's: a hostile unit that X-COM controls under the new option
  `BattleOptions.AllowPsionicCapture` (off) is not counted when capturable, nor is a capturable one that `isSurrendering`: the mod's new `surrenderMode` (`CampaignCombatSettings.SurrenderMode`) 1 for
  `canSurrender` and panic or berserk, 2 for `canSurrender` and `wantsToSurrender`, 3 for empty hands and `wantsToSurrender`, and `autoSurrender` under any mode above 0 (the unit rule's new
  `CanSurrender` and `AutoSurrender`). The decision is kept on the unit (`IsSurrendering`, cleared by the unit's own new turn: S10), which the first tally under mode 1 and an `autoSurrender` alien already uses
  (the briefing then finds no live aliens). `BattleTally.InExit` counts X-COM's units on an end-point tile (special type 13) that are not banned from the next stage, which `FORCE_ABORT` reports; the entrance, field and VIP
  counts only feed the abort screen (branch 7).
- **The end check.** After the lighting and sight: a destroyed objective with `MUST_DESTROY` (type 14) records `BattleOutcome(saveAborted, finishAbort, count)` as `(false, false, liveSoldiers)`, else a turn limit passed records by the chrono trigger
  `FORCE_ABORT` (true, true, `inExit`), `FORCE_WIN` and `FORCE_WIN_SURRENDER` (false, false, live soldiers), `FORCE_LOSE` and anything else (true, false, 0): the reference sets the save's aborted flag
  for both aborts but passes `finishBattle` the abort argument for `FORCE_ABORT` only (a lose is `finishBattle(false, 0)`, which picks the lose cutscene). `PendingOutcome` holds it and `BattleOutcomePending` announces it; `EndTurn` then returns
  before the next turn screen. `BattleTurnEnd.BattleComplete` is `endTurn`'s `battleComplete` (no live aliens unless the VIP rules say killing them is not enough, or no live soldiers) for S11's `NextTurnState` decision.
  `battle.outcome-unsupported` (refusing later commands and saving) is S11's, the first command that can reach a pending outcome.
- **New contracts.** `BattleSideChanged(turn, side)` and `BattleOutcomePending(saveAborted, abort, count)` (unit-less rows in `BattleEventAudience`); the reason `battle.unit-new-turn-unsupported`.
- **Left out, with its refusal.** The start of a unit's turn (`prepareNewTurn`, `updateUnitStats(false, true)`): `TurnEndRefusal` returns `battle.unit-new-turn-unsupported` before any change when a unit in the game
  would run one for the next side (a unit of the next side or that began on it; a hostile unit turned neutral). S10 replaced the refusal with the port (see S10). The new-turn scripts: `battle.new-turn-script-unsupported`
  (`NewTurnScriptRefusal`, now shared with the first turn's refusal), and the visibility and combat script gates as at the first turn. The recovery scripts of a unit that wakes up at a side change
  (`reviveUnconsciousUnits(false)` runs the armor's and soldier bonuses' time and energy recovery scripts): `battle.turn-recovery-script-unsupported`, from `RecoveryScriptRefusal`, shared with
  the first turn's refusal; S10 adds the units that start a turn to its predicate. `TurnEndRefusal` takes the campaign link for the soldier bonuses.
- **Reference effects kept.** `Tally` records a surrender decision on the unit and marks the state changed, also when the command that tallied then refuses (`ConfirmBriefing`'s no-live-aliens refusal):
  the reference's `isSurrendering` does the same and the decision holds for the turn (idempotent).
- Not ported because the option is off: `_allEnemiesNeutralized` (`battleAutoEnd`, the preview), debug play, `isPreview`. The reference's UI part of `endTurn` (cursor, info boxes, camera, `updateSoldierInfo`) is Phase 8.
- Closed after the audit: the lose outcome's two bits, the waking unit's recovery-script refusal, the status record, and tests for the UFO doors, the waking and infected units, an ignored owner's burning
  fuse, the original-faction selection, the casualty path clearing the last selection, the armor's fire resistance, the fire light, the hostile-turned-neutral unit, the three gates, the order of
  several grenades (a first, last, ..., second order), the surrender decision's revision, and a unit killed by fire leaving no state (the base fire and smoke types ignore self-destruct). `Depth` has an internal setter.
- Tests (`BattleTurnEndTests`, 41 cases, on the throwing tests' arena): a grenade on the ground with its previous owner as the attacker; `explodeInventory` 0, 1 (hand and backpack) and 2 with the carrier as
  the attacker at half its height; the neutral side's end leaving fuses; the fuse burning down a turn and going off at the next side's end; which fuses burn down (instant, throw trigger); an expiring item
  removed and a special weapon only unfused; a failed special chance for a set and a fixed fuse; an ignored owner's item; a terrain explosion before the change and one the change starts (a burnt-out barrel); the
  three-step side order with the selection and the turn count; a last selected unit that cannot be selected; the turret reset; the turns-since counters at X-COM's turn only; the turns-since-seen of the new
  side; the cheat conditions (turn, half turn with at most two aliens); the hiding and its undoing by sight; the refusals (units, scripts); smoke stunning a unit, none underwater; fire hurting, igniting and
  sparing a floor burner; an unconscious body in smoke; the surrender modes and their keys (12 cases), a decision that holds, the auto-surrender briefing; psi capture (option, capturable); the exit count
  (banned, summoned); the `MUST_DESTROY` outcome and a non-matching objective; each chrono trigger with the exit count; `BattleComplete` with the VIP rule; casualties of the explosions. Mutation-checked
  (each fails a test): the neutral side's grenades, the cheat count condition, smoke under water, the exit ban, the hiding, the second terrain explosion pass.
- Verified: `BattleTurnEndTests` (41), `BattleFirstTurnTests`, `BattleEventFilterTests`, `BattleFireTests`, `BattleExplosionTests`, `BattleRuntimeTests`, `BattleSaveUnitTests`, `BattleMovementGroundworkTests`,
  `BattleThrowingTests` pass; `verify.py --quick` passed after the code map and the refusal inventory were regenerated; the driver runs the full suites.

## S10 — The start of a unit's turn, environmental conditions

Reference: `BattleUnit::prepareNewTurn`, `updateUnitStats`, `prepareTimeUnits`, `prepareEnergy`, `prepareHealth`, `prepareMana`, `prepareStun`, `prepareMorale`, `SavedBattleGame::endTurn`'s unit loop and
`reviveUnconsciousUnits`' recovery, `NextTurnState::applyEnvironmentalConditionToFaction`, `Armor` and `RuleSoldierBonus`' six recovery fields, `RuleStatBonus::setTimeRecovery`, `setEnergyRecovery`, `setStunRecovery`.
Port: `BattleUnitTurn.cs` (new: `PrepareNewTurn`, `UpdateUnitStats`, the six `Prepare*`, `ApplyEnvironmentalConditions`), `BattleTurns.cs` (`ChangeSide`'s unit loop, the selection), `BattleFirstTurn.cs`
(the stage form is now `PrepareNewTurn(..., fullProcess: false)`; `RecoveryScriptRefusal`), the rules in `Oxce.Mods` (`RecoveryStatBonuses`, `RuntimeEnviroConditions`).

- **Rules.** The `recovery` key of an armor and of a soldier bonus is no longer deferred: its six `RuleStatBonus` fields (`time`, `energy`, `morale`, `health`, `mana`, `stun`) load as coefficients
  (`RecoveryStatBonuses` on `ArmorStatBonusRules.Recovery`, `SoldierBonusRule.Recovery` and `RuntimeSoldierBonusRule.Recovery`; the armor's defaults are the unit's time units, `energyRegen` and one stun, the rest and all
  of a soldier bonus's add nothing). Only a scalar (script code) is still deferred, and `HasScript` names it. `RuntimeBattleUnitRule.BerserkChance` (33; -1 is one in three) and `RuntimeBattleRules.EnviroConditions`
  (per enviro effects, the friendly, hostile and neutral condition: chance per turn, turn range, weapon or ammunition, side, body part) are new.
- **`prepareNewTurn(fullProcess)`.** The flags reset (now with `HitByFire`), the stun counter up, a unit another side controlled returns to its side and recovers nothing; else `updateUnitStats(true, false)` and, for the full
  process, `updateUnitStats(false, true)`; the stage form (first turn) stands a kneeling unit up instead. `updateUnitStats` sums the soldier's bonuses first (from `BattleRestoreCampaign.Soldiers` and
  `CampaignState.SoldierBonuses`: commendation bonuses included) and then the armor's bonus reads the state as the previous stat left it, as the reference's argument order does. `prepareTimeUnits` and
  `prepareEnergy` are as at the first turn (now with the bonuses); `prepareHealth` takes the fatal wounds and a burning unit's fire roll (`fireDamageRange` cut by the armor's `DT_IN` modifier) unless `HitByFire`, down
  to four times the health below zero; `prepareMana`, `prepareStun` (a small unit heals while out, a big one only while it is not), and `prepareMorale` with the recovery and the **panic roll**
  (`100 - 2 * morale`, berserk at the unit rule's `berserkChance` or one in three for a soldier, `wantsToSurrender`, `hasPanickedLastTurn`, bravery experience for an avoided roll above 1; an unconscious unit wants to
  surrender at its wake-up). The plan's rows moved with it (S10 owns the roll, `isFearable` and `fearImmune` in the recovery; S11 keeps `handlePanickingPlayer`,
  `handlePanickingUnit`, `UnitPanicBState` and `canPanic`). `prepareNewTurn` also calls `setWantToEndTurn(false)` on the AI module's unsaved flag; the AI is not ported, so the AI slice resets it there.
- **`ChangeSide`'s unit loop**, in the reference's order: a hostile unit turned neutral rests at the aliens' turn (`updateUnitStats(false, true)`) and is hidden from X-COM at both non-X-COM turns, and at X-COM's turn
  `prepareNewTurn` returns it to the aliens (its AI targets X-COM again), skipping the standard branch; every other unit prepares its turn when it is a unit of the side (`prepareNewTurn`), rests when it began on the side
  (`updateUnitStats(false, true)`), and is hidden from X-COM when it is not X-COM's. `ReviveUnconsciousUnits(noTU: false)` recovers a waking unit's time units and energy through `updateUnitStats(true, false)`. `EndTurn`,
  `StartFirstTurn` and `ReviveUnconsciousUnits` take the `BattleRestoreCampaign` (required for `EndTurn` and `StartFirstTurn`, and for `ReviveUnconsciousUnits` unless its time units are lost with
  `noTU`, so a caller cannot drop the soldier bonuses unnoticed). `updateUnitStats` builds the soldier's bonus set once per call.
- **The selection at X-COM's turn** starts from the neutral side's current selection and goes on while the unit found is not X-COM's (the reference loops forever when only that unit can be found; the port ends with no
  selection).
- **Environmental conditions** (`ApplyEnvironmentalConditions`, for the side whose turn `EndTurn` just started: the friendly condition at X-COM's, the hostile and neutral ones at the aliens' while an alien stands).
  A faction whose condition the battle drew, X-COM not at turn 1, a chance per turn inside the turn range: each unit of the faction (the original one, not dead, not ignored) is hit on the chance by the weapon's damage
  (`RandomDamage(power)`, no bonus) on the named or a random side and body part through `HurtByEnvironment` (a `UnitHit` with no attacker), then the casualties are checked with the hidden-explosion flag as the reference
  does. The caller (S11's command) runs it after `EndTurn`, before the live-unit end check. The message and colour are presentation.
- **Left out, with its refusal.** The recovery bonuses written as code and global events of the six parsers (and the soldier ones): `battle.turn-recovery-script-unsupported` (still branch 8), for a unit that wakes up
  (time and energy only) and for a unit that starts a turn (all six); a coefficient form is evaluated natively. A soldier that has any bonus also runs `timeSoldierRecoveryBonusStats` and
  `energySoldierRecoveryBonusStats` whenever its time units and energy recover (it prepares its first turn, wakes or starts a turn), so those two events refuse for such a soldier on every path.
  An environmental condition with a chance per turn whose weapon or ammunition is no item of the mod (a crash in the reference) is refused by `TurnEndRefusal` before the side change
  (`battle.environmental-condition-item-unknown`, ADR 0039). The reason `battle.unit-new-turn-unsupported` and `StartsNewTurn`'s refusal are gone; `StartsNewTurn` only feeds the
  recovery gate. Not ported because the option is off: `areAllEnemiesNeutralized`.
- **Changed tests.** The three recovery-script refusal tests (the first turn's, the soldier bonus's and a waking unit's) use the code form now (`recovery: {time: "return bonus;"}`), as the coefficient form is not a
  script; the first-turn test that hand-builds a controlled unit gives it an armor; `BattleTurnEndTests` calls `EndTurn(link)`, and its two refusal tests moved to the scripted forms.
- Audit closing: the soldier bonus recovery events (`BattleFirstTurnTests`, through a campaign whose soldiers have no bonus, then a link giving them one, for the first turn and a waking soldier), every
  recovery event and a scripted soldier-bonus rest recovery at the gates, the environment's side and body part overrides, its dead, ignored and original-faction filter and its hidden-explosion casualties
  (the notice a fatal wound gives a soldier is absent), the AI dropped on death by wounds and by fire, a fear-immune unit's morale, `TurnsSinceStunned`'s stop for a unit that is out and at 255, the unknown-item
  refusal, the first turn's soldier-bonus time units through the command and a waking unit's armor and soldier-bonus recovery (`BattleCasualtyTests`). Mutation-checked: the hidden-explosion flag, the AI drop.
- Tests (`BattleUnitTurnTests`, 43 cases, on the sight tests' flat arena): the default recovery and the flag resets with a kneeling unit staying down; the aliens' turn preparing only the aliens; the six armor recoveries and
  their caps; a negative recovery; a soldier bonus through the link (with and without it); fatal wounds on health, time units and energy; death from bleeding as a casualty and the health floor; a burning unit; the
  fire flag; the armor's fire resistance; stun in a small and a big unit, in and out; an out unit recovering nothing; a mind-controlled alien and soldier returning; a hostile unit turned neutral through the three sides; its AI
  retargeting; an ignored unit; the panic roll's two outcomes, the soldier's one-in-three and the bravery experience; the recovery-script gate (coefficient, scripted, side, ignored); the environment (aliens at their turn,
  X-COM at turn 1 and 2, the turn range, the chance, the draw, hostile and neutral together with a killed civilian, no alien standing, no enviro effects); the selection. Mutation-checked (each fails a test): the fire flag,
  the stun rule for a big unit.
- Verified: `BattleUnitTurnTests` (43), `BattleTurnEndTests` (41), `BattleFirstTurnTests` (58), `BattleCasualtyTests`, `BattleCasualtyFollowUpTests`, `BattleEventFilterTests`, `BattleRuntimeTests`, `BattleSaveUnitTests`,
  `BattleMovementGroundworkTests`, `BattleThrowingTests`, `BattleFireTests`, `BattleExplosionTests`, `BattleCampaignSaveTests` and `Oxce.UnitTests` pass; `verify.py --quick` passed after the code map and the refusal
  inventory were regenerated; the driver runs the full suites.

## S11 — Morale, panic and the `EndTurn` command

Reference: `BattlescapeGame::handlePanickingPlayer`, `handlePanickingUnit`, `UnitPanicBState`, `UnitTurnBState` (`chargeTUs` off), `requestEndTurn`, `NextTurnState::close`, `BattlescapeState::init`'s autosave,
`UnitWalkBState`'s `getPanicHandled` branches. Port: `BattlePanic.cs` (`HandlePanics`, `HandlePanickingUnit`, `PanicState`, `FreeTurnState`), `BattleTurnCommand.cs` (`EndTurnRefusal`, `AiTurnRefusal`,
`ReinforcementWaveCouldDeploy`, `RunEndTurn`, `CloseTurn`), `Contracts/BattleTurnContracts.cs` (`EndTurn`, `UnitPanicked`), `CampaignBattles` (the command, the pending-outcome gates, the panics of a loaded battle).

- `EndTurn(UnitId) : IBattleCommand, IUnitCommand` is registered in `CampaignBattles` (it needs the content and the soldiers) through the runtime's fault path. `EndTurnRefusal` asks, before any change:
  the phase, a live unit of the side on turn (`battle.end-turn-unit-unknown`), `TurnEndRefusal` for the first change, a reinforcement wave that could deploy at the aliens' start
  (`battle.reinforcements-unsupported`, the first turn's predicate moved to `ReinforcementWaveCouldDeploy`), then for each later AI-played side the recovery scripts and `AiTurnRefusal`
  (`battle.ai-turn-unsupported`: a live or unconscious unit of the side or that began on it, a unit with a spawn unit of that faction, or a primed item whose rule spawns or infects a unit when it goes off at the
  turn's end), and for the human-played side the run stops at `HostilePanicRefusal` (`battle.hostile-reserve-unsupported`: a hostile side's flight through a door would need the S16 reserve).
- `RunEndTurn` loops: `EndTurn`; with an outcome from the turn's own end check it stops (the deaths run); at every side but the neutral one, or the neutral one when complete, `ApplyEnvironmentalConditions` and
  `CheckBugHuntMode` (at X-COM's turn start, as `NextTurnState`'s constructor does) and `CloseTurn` (the live-unit check with `MUST_DESTROY` and the VIP rule, recording `PendingOutcome` and `BattleOutcomePending`),
  the autosave event (`CampaignSaveRequested(BattleTurnOne, turn)` at a new X-COM turn that is a multiple of 5; turn 1's is the client's); then `RunStates`, `ResolveFalls`; a human-played side (`IsHumanSide`: X-COM, or a side whose unit a slot controls) ends the run after `HandlePanics`.
- `HandlePanickingUnit`: selection, `UnitPanicked` event, `RandomPercent(50)` flight for a panicking unit (hands' weapons dropped, 20 tries within 5 tiles, lower levels after 10 and 15, `RunWalk(panic: true)` with
  no time-unit reserve), then `PanicState` goes to the front (berserk: up to 10 auto, snap or, by `extendedBerserkWithAimed` (new rule, `Campaign.ExtendedBerserkWithAimed`), aimed shots with
  `PanicHandled = false`, nearest visible unit or a random tile within 6, turn paid for, `FreeTurnState`; then stand, time units 0, morale +15). `abortTurn` runs once, before the walk (a flight that
  takes the unit out leaves it out). `PanicsRunning` is the battle-wide `!getPanicHandled()` (set by `HandlePanickingUnit` and `HandlePanics`): reaction shots fired meanwhile carry `PanicHandled = false`.
  A loaded battle sets `PanicsPending` (`OpenLoadedBattlescape`) and `CampaignBattles.RunLoadedPanics` runs them as a runtime command (the fault path, `BeginCommand`/`EndCommand`), unless the script gate, the
  line-of-fire data check or `HostilePanicRefusal` would refuse every command, which leaves them pending. A load always opens at X-COM's turn: the reference's `SavedBattleGame::save` writes no side
  (`_side` is not in `save` or `load`; the constructor and `resetTurnCounter` set X-COM), so only X-COM's panics can be pending. Saving on a hostile or neutral side's turn (a human plays it) is refused with
  `battle.save-off-turn-unsupported` (`SaveGate`), as the reference's pause menu saves only on X-COM's turn; the save would otherwise reload on the wrong side.
- `battle.outcome-unsupported` now refuses every battle command (`CommandGate`) and saving while `PendingOutcome` is set. `battle.walk-unit-busy-unsupported` is now `battle.walk-unit-not-standing` (input validation).
- **Order of the fleeing walk's reaction fire and the panic state's end (checked against the reference).** `handlePanickingUnit` pushes the walk and then `UnitPanicBState` to the back of the list, and the reactions the walk
  draws (`TileEngine::reactionShot`) are pushed to the back too, so they run after the panic state ended (the unit stands, its time units are 0 and its 15 morale are in). The port runs the walk inline, which defers the reactions
  behind it, and puts `PanicState` in front of them. The test (`AFleeingUnitsReactionFireComesAfterItsPanicEnded...`) catches the other order: a soldier at morale 100 hurt by five reaction shots ends at 60, not 75.
- A panic handled on load changes the loaded battle (the flight, the berserk's shots, the selection), so `PrivateBattleSaveTests` no longer compares a corpus battle's rewrite with the plain restore for a save that holds an X-COM
  unit mid-panic at turn 2 or later; it asserts the panic was handled instead. `BattleAcceptanceDriver`'s walks run on loaded battles, so a first soldier held mid-panic no longer refuses (the acceptance classes pass).
- ADR 0042 (new): the panics of a human-played hostile or neutral side (the reference has no such side), the panic message shown to the viewers that see the unit, the autosave request before the panics with the host's save
  after them (the reference saves before them), the pending outcome, an AI-played side with nothing to do, the flight's draw order, `Options::autosaveFrequency` fixed at 5; and, after the audit, the battle-wide panic flag,
  the dropped sound draw (`RNG::generate` over the rules' panic and berserk sound lists, which are not read) and the null-weapon berserk.
- Tests: `BattlePanicTests` (28 cases: the freeze, the flight with a path, with none in twenty tries, with an outside target and the level drop after ten, no reserve; the fear-immune unit; the reaction fire's order; the reaction shots
  under the panic flag (half accuracy, tile centre); a flight taken out on its way staying out; the berserk's auto, snap and ten-shot cap, the aimed rule by rule and waypoints, the nearest visible unit, a random tile, a turn paid
  once, a turn without the shot, no weapon, its shots half as accurate with no reaction, one taken out by its own blast, a weapon the rules forbid at each of the three shot kinds) and `BattleEndTurnTests` (32: the AI refusals for a live
  unit, an unconscious one, a unit a death could convert, a primed spawn or zombie item and a neutral AI unit; the wave; the unit unknown; a hostile unit that could flee through a door; a scripted recovery after an empty side; a
  second slot on the hostile side; the panics of a side at its start and of two units in order; the last alien and the pending outcome; `MUST_DESTROY` and the VIP rule; later commands and saving refused; the last soldier killed by
  the environment and no autosave then; the autosave at turns 5 and 10 and not 4, carrying its turn; the bug hunt at each new X-COM turn; save and reload at the next player turn; a loaded battle's panics run as a command; the rule
  read), and `BattleEventFilterTests` (`UnitPanicked` is shown to the viewers that see the unit). Mutation-checked (each fails tests): the autosave frequency, the outcome gate, the panic's morale, the berserk's flag, the
  reaction's flag, the single `abortTurn`, the load's command wrapper, the bug hunt call, the primed-item refusal, the door refusal.
- Not ported: `canPanic` (the AI's reads, `AIModule.cpp:2872` and `5026`, S20 and S23; the psi attack's read is S13's), the panic and berserk sounds and their game-RNG draw (ADR 0042), the message box (a client matter), `setWantToEndTurn`, `areAllEnemiesNeutralized` (off with `battleAutoEnd`).
  Left to later slices: the AI turn (S16 and after), the reinforcements (S12), the client's end turn button and the first turn's autosave (S26).
- Audit findings (S11, 19 and one new): closed by code and tests except what is left here. The battle's current side: the reference does not save it, so the port does not either and refuses saving off X-COM's turn
  (`ABattleOnAHostileOrNeutralSidesTurnIsNotSavedBecauseTheReferenceSavesNoSide`); a loaded battle on a hostile side's turn cannot exist, so there is nothing to test (the `Side != Player` term in
  `OpenLoadedBattlescape` is for completeness). The neutral side's `NextTurnState` at a complete battle is tested
  (`TheNeutralSidesNextTurnStateRunsWhenTheHostileSidesOwnEndFinishesTheBattle`: the last alien dies in its own end-of-turn blast). The load-time panics' gate has its own test
  (`ALoadedBattleKeepsAPanicPendingWhenAScriptItCannotRunIsDeclared`; a line-of-fire fault cannot be loaded at all, as `Restore` throws on one). Accepted as unreachable: the flight's second level drop at the
  fifteenth try needs a map three levels high or more (a drop needs a level below), and the test arenas have two. The reflection test on `_commandActor` stays: the actor is read only by a reaction check, which needs a
  randomly fleeing kneeling soldier, an alien reaction and a second flight to show.

## S12 — Reinforcements

Ported from `NextTurnState::determineReinforcements`, `deployReinforcements`, `addReinforcement` and `placeReinforcementNearFriend` (`BattleReinforcements.cs`).

- `RunReinforcements(difficulty)` is `NextTurnState`'s `allowReinforcements`: at the start of the hostile side after turn 0 (`RunEndTurn`, after the environmental conditions and the bug hunt check, before `CloseTurn`, so a wave
  that brings a live alien keeps a battle with no live alien going) and at X-COM's turn 0 (`ConfirmBriefing`, after the bug hunt check; the first turn's wave comes with no alert). `areAllEnemiesNeutralized` is off with
  `battleAutoEnd` (not ported, as in S11).
- `DetermineReinforcements`, in the reference's order: the wave's difficulty range and trigger (`WaveTriggers`), then the odds draw (`RNG::percent` only under 100), then the runs (`getReinforcementsMemory()[type]`: the read
  inserts the wave at 0, which the save keeps, so the port does too), then the compliant blocks (`mapBlockFilterType` 0 to 4, `spawnBlocks` with `EDGES` ending the list, the battle's marked blocks added or multiplied,
  `spawnBlockGroups` through the terrain, the craft's or the UFO's map block; an unknown terrain or block is kept), the grid rebuilt from the list, the compliant nodes (rank, level, block, a unit on the tile, `minDistanceFromXcomUnits`,
  `maxDistanceFromBorders`) shuffled with `RNG::shuffle` (a draw per element past the first), then `deployReinforcements`: the quantity by difficulty with `dQty` and `extraQty` draws (`AlienQuantities` with no demigod rule: the
  reference's wave has none), the race's member, a neutral civilian for a group with `percentageOutsideUfo`, `addReinforcement` (nodes first, then up to 100 random tiles of the blocks with the level shuffle and the border
  draws, then near a friend when `forceSpawnNearFriend`), the item level drawn at the battle's reinforcements row even when nothing was placed, the unit's equipment (`UnitEquipment.InitUnit`, the group's item set at the level,
  the extra random sets). A unit that fits nowhere is not made (its ID is the last unit's plus one, so none is used). A wave that placed a unit counts a run and shows the alert.
- Placement differs from the reference only where the C# model does: a unit is positioned before it joins the battle (`BattlePlacement.TryPosition` and `PlaceNearPosition`, the first made `internal`), and a unit that is out is a
  friend at `RestingPosition` (the reference's `getPosition` of a dead unit).
- The wave's units are AI-controlled whatever side a human plays, as the units the rules create in play are (`ConvertUnit`, spawned items); on a human-played hostile side (ADR 0042) nobody acts for them before S16.
- `ReinforcementsRefusal` (`battle.reinforcements-invalid`, input validation before any change at the briefing and in `EndTurnRefusal`, for a wave that could deploy): what the reference throws, as the port would fault in the
  command: a reinforcements deployment the mod does not have (an empty name or `STR_NULL` is no wave, as in the reference), a `data` node it cannot read, a race the battle does not know (an empty race is no race, which only a group
  that names no unit type needs), a rank with no member, a unit without rules or armor (the environment's transformation included), no ten alien item levels at the battle's row for a group that brings units, a quantity whose
  checked sum overflows, a weighted built-in weapon set that names no weapon set or weighs 0 (for every item level, as the level is drawn), a living weapon whose race is shorter than four characters, a group with no item set for a unit
  that is no living weapon (stricter than the reference, which throws only for a unit that was placed), and block grids shorter than the map where the wave reads them (a loaded battle's). With random members every member the draw
  may pick has to pass (stricter: the draw is not made yet). Asked before X-COM's turn ends (`endTurnSpan`), an objective wave counts as one that could come while the battle's objective is not to destroy it and an objective is left:
  the end of the turn's fire or terrain explosions can destroy the last one before `NextTurnState` reads it (ADR 0042). (Retired by S25, with `AiTurnRefusal` and `ReinforcementWaveBringsUnits(side)`; `HasQuantity` still gates `ReinforcementsRefusal`.) It was: a wave that could deploy at the aliens' start
  with a group whose base quantity at the difficulty (which draws nothing) or random extra is above 0, for an AI-played side, stops `EndTurn` with `battle.ai-turn-unsupported` (hostile groups for the hostile side, civilian
  groups for the neutral side, which a human-played hostile side leaves to the next command's `AiTurnRefusal`).
- `StartWavesRan` (not saved): a wave of X-COM's turn 0 came to its odds at the briefing, so the save gate (`battle.save-after-start-waves-unsupported`) refuses a save in the inventory phase until the first turn starts; the
  reference cannot save before turn 1, and a reloaded briefing would run the turn-0 waves a second time (ADR 0039).
- `ReachableRules` adds every unit a wave of the battle's deployment may bring (the custom unit types, or all of the race's members, and the groups' item sets and extra random items), whatever the wave's turn, so the script gates see them.
- `RuntimeReinforcementWave` reads the wave's placement fields and its `data` (`RuntimeDeploymentData.ReadAll`); its custom briefing is a client matter (the turn screen's button) and is not read.
- `ReinforcementsArrived(Turn)` (new event; unit-less, so every viewer gets it): the turn screen's "STR_REINFORCEMENTS_ALERT" at the aliens' start. It names no unit or place; the units appear in the queries of the sides that see them.
  Not in the reference as an event: the alert is a screen. A decision for the audit (ADR 0042 holds the other turn-screen decisions).
- Not ported: the custom briefing (`_customBriefing`, `btnBriefingReinforcementsClick`); the wave units' first sight (the reference does not update the units' sight or lighting there either; the next move or turn does);
  `Options::skipNextTurnScreen`.
- Tests: `BattleReinforcementTests` (44 cases; audit closing added the objective wave in the end-of-turn span, an unknown deployment, the weapon sets, the overflow and the short living-weapon race, the living weapon with no item set, the turn range
  with `maxTurn` -1, the level filters, `randomizeZLevels` and the dummy node, the empty race, the base-quantity companion and a random member; `BattleFirstTurnTests` has the inventory-phase save gate. The first 31: the draw order and the placement of two units with the reference's draws, the level shuffle with a level that has no floor, the first turn's wave with no alert and no wave at the aliens' turn 0, the
  odds before the runs and the remembered wave, a wave that brings nothing remembered at 0, nine filter and spawn block cases, an empty intersection, the group filter with an unknown terrain, an unknown block and the UFO's own
  block, the border draws, `minDistanceFromXcomUnits`, the node filters (rank, a unit on the node, the X-COM unit near, the borders, the blocks) and the node shuffle, the node fallback to the blocks, near a friend with and without
  `forceSpawnNearFriend` and with a friend that is out, a civilian group and an item set with an unknown item and extra random sets, a race member by rank, `ReachableRules`, `EndTurn` deploying a wave that keeps a battle with no live
  alien going, the AI refusals (hostile, neutral, a later turn, no unit, another difficulty), four invalid groups, an unknown race, missing item levels and short block grids), `BattleEndTurnTests` (32: the old refusal case is now a wave of the
  aliens' turn that comes and one of a later turn that does not) and `BattleFirstTurnTests` (the briefing's wave deploys with no alert, an objective wave after its objectives, an invalid wave refuses). Mutation-checked (each fails tests):
  the friend's resting position, the run memory's insertion, the AI companion refusal, the objective wave in the end-of-turn span, the node level filter, the living-weapon exemption and the turn-0 save flag.

## S13 — Psi

Ported from `ActionMenuState` (the psi amp's lines), `BattlescapeGame::primaryAction`'s psi branch, `PsiAttackBState`, `ExplosionBState`'s psi form, `TileEngine::psiAttackCalculate` and `psiAttack`,
`BattleUnit::getPsiAccuracy`, `Armor::getPsiDefence` and `RuleItem::getPsiAccuracyRangeReduction` (`BattlePsi.cs`, `BattleExplosions.cs`).

- The command: `Attack` with the new `BattleAimKind`s `MindControl`, `Panic` and `Use` (the last is S14's too: the medikit, scanner and mind probe share `BA_USE`; for now only a psi amp's own use is accepted). `PsiAttackAction` checks, in the
  reference's order, the amp's line (`WeaponOffersPsi`: a psi amp, `WeaponShoots` for the psi skill and mana, a time cost above 0 for the action), `canUseWeapon` (research, depth, psi), a unit on the tile that is not out
  (`selectUnit`), that the player's side has spotted it, the amp's target matrix (`isTargetAllowed`), no mind control of the attacker's own faction, `canPanic` and `canBeMindControlled` of the unit rule (a soldier has none), and
  `LOSRequired` (an X-COM attacker needs no sight of a unit that is not hostile). Then `PsiAttackState` (`PsiAttackBState`): out of range (`STR_OUT_OF_RANGE`, `isOutOfRange` of the squared distance), the time units, and the explosion
  state in front at the target tile's voxel (height from the unit). All of these refuse before any change.
- `ExplosionState.Init` for a psi amplifier that is the damage item and not a hit (the amp's own action, a shot whose ammunition is a psi amplifier; a thrown amp is only dropped, as in `ProjectileFlyBState`): the unit on the tile, the power zeroed unless the action is `Use`,
  `PsiAttack` decides (a failure zeroes the power and is a miss), and the blast happens only for `Use` with a radius. The old `NotSupportedException` and the gate's psi-ammunition refusal are gone.
- `PsiAttackCalculate`: the attack strength (`PsiAccuracy`: the weapon's `accuracyMindControl`, `accuracyPanic` or `accuracyUse` for the action, 0 for another, plus the accuracy multiplier, whose default is `psi` times 0.02) plus a roll of 0 to 55
  (`Random.NextInclusive`, the reference's sub-sequence draw), less the defence (30 plus the armor's `psiDefence`, with the new `BattleStatBonusKind.PsiDefence`) and less `PsiAccuracyRangeReductionAt` (the dropoff per tile past the aimed
  range, from the distance between the units' tile corners in voxels). `IBattleHooks.TryPsiAttackItem` and `TryPsiAttackUnit` run after it in the reference's order; a bound script is refused at the gate with
  `battle.combat-script-unsupported` (`tryPsiAttackItem` and `tryPsiAttackUnit` joined the hook lists; a psi defence written as code was already refused).
- `PsiAttack`: the attacker's mana experience, one psi skill experience unless the soldier's natural psi skill is 0, and the victim's psi strength under the new `BattleOptions.AllowPsiStrengthImprovement` (off) for a weapon that needs psi,
  before the calculation (and again on a failure); a success adds two more psi skill experiences, or for a weapon with an experience mode `AwardExperience` (a panic or a mind control only). A panic cuts the victim's morale by its bravery-cut
  100 (`MoraleChange`: not for a fear-immune armor), names the attacker as its controller and credits the attacker's statistics with `STATUS_PANICKING` once per victim; a mind control credits `STATUS_TURNING`, names the controller, then
  `convertToCivilian` on a hostile unit makes it neutral (and rewires its AI to attack hostiles), else it takes the attacker's faction and the lighting and sight are recalculated around it; its time units and energy recover
  (`updateUnitStats(true, false)` with the soldier bonuses from the campaign link), `DontReselect` clears and its action aborts. `Options::battleAutoEnd` is off, so nothing ends the battle; the AI's `setWantToEndTurn(false)` is the
  per-think flag of the AI slices.
- Ownership follows (the plan's rule): a mind controlled unit's `Controller` becomes the attacker's (the neutral conversion: the AI), and `HomeController` keeps its own (saved in the port block as `homeController` and `homePlayerSlot`, so a load keeps it) for `PrepareNewTurn`, which gives it back with its faction; a unit
  controlled back to its original faction takes it back at once. A unit of the player's side commands it at once (`SelectionUnit` asks the faction).
- Events: `UnitPsiAttacked(attacker, weapon, target, kind, success)` (filtered like the melee event: an unseen attacker is blanked) and `UnitMindControlled(unit, controller, faction, controller's slot)`, with `BattleEventAudience` rows.
- The menu: `AimMenu` lists the mind control, panic and use lines after the hit (no accuracy; the use line needs a cost only: an empty `psiAttackName` is still a line, as in `ActionMenuState`; with no psi skill only the throw shows); `AimView` answers null for them. The psi amp no longer sets
  `BattleAimMenuView.Unsupported`. `YAML`: `accuracyMindControl` and `costMindControl` are the keys; the amp's `maxRange` and `psiTargetMatrix` or `targetMatrix` apply.
- Not ported: the infobox of the result (`psiAttackMessage`) and the animations (presentation); the psi cursor's chance (`Map::drawTerrain`'s psi accuracy figure: a query for S27 to add); `psiButtonAction` (the client's button picks the
  amp's first action, S27); a hostile or neutral attacker's command (a battle command exists only on X-COM's turn, `SelectionAvailable`, so none reaches `PsiAttackAction`, pinned by a test; the AI's psi, S20 and S23, will call `PsiAttackState` after `AIModule::validTarget`'s knowledge). A psi attack with no attacker
  or weapon fails (ADR 0042). The client's `BattleViewModel.Choose` refuses the three new kinds with `battle.psi-unsupported` until S27.
- Audit findings closed: the power zeroing and the `Use`-only blast, the bravery cut, the sight recalculation and the AI rewire after a mind control, the once-per-victim and cosmetic credit, the kill's fields, the experience mode on a use and
  on a mind control, the no-attacker failure and the client's psi lines each have a test (checked to fail without the code); `Attack` with `Use` on a medikit, scanner or mind probe is `battle.item-use-unsupported`;
  `HomeController` is saved in the port block (`homeController`, `homePlayerSlot`, tested in `BattleSaveUnitTests`); a unit controlled back to its original faction takes its home controller at once. Still open for the AI's psi
  (S20, S23): the roll is drawn outside the item hook (`BattleItem.cpp`'s default script draws it, so a bound `tryPsiAttackItem` should own it in branch 8).
- Tests: `BattlePsiTests` (24 cases: the strength with the dropoff and the roll's boundary, the multiplier and the defence, the hooks' places, a panic that succeeds and one that fails, the experience (no natural skill, an experience mode, the
  victim's strength under the option), a mind control with its controller and its return, a slot kept, `convertToCivilian`, selection of a controlled unit, ten refusals that change nothing and the allowed cases, line of sight, the menu, the use
  action with its blast, a shot whose ammunition is a psi amplifier, the range reduction), `BattleCombatGroundworkTests` (the psi ammunition case now opens the briefing; the psi hooks are refused) and `BattleClientCombatTests`.

## S14 — Item uses (medikit, scanner, mind probe)

Reference: `ActionMenuState::handleAction` (the medikit and scanner branches), `MedikitState`, `TileEngine::medikitUse`, `medikitRemoveIfEmpty`, `updateGameStateAfterScript`, `BattleUnit::heal`, `painKillers`, `stimulant`,
`ScannerView::draw`, `BattlescapeGame::primaryAction`'s mind probe branch. Code: `BattleItemUse.cs` (new), the menu in `BattleAimQueries.cs`, the contracts in `BattleAimContracts.cs`.

Done:
- Rules: `RuntimeMedikit` on `RuntimeBattleItem.Medikit` (`medikitType`, `medikitTargetSelf`, `medikitTargetImmune`, `medikitTargetMatrix` with `AllowGround` and `AllowStanding`, the six recoveries, `painKillerRecovery`), `MedikitActionName`, `Consumable`.
- `Attack` with `Use` goes through `UseItemAction` (a psi amp still reaches `PsiAttackAction`). Medikit: `MedikitTarget` (an unconscious woundable non-big unit on the user's tile, by the ground matrix bits; else the unit in front by
  `ValidMeleeRange(preferEnemy: false)`, by the standing bits; else the user), `STR_THERE_IS_NO_ONE_THERE`; a normal medikit opens (`MedikitOpened`, remembered in the unit's unsaved `MedikitScreen`), a heal, stimulant or
  painkiller type is used once at once (first wounded part, else torso; `STR_NO_USES_LEFT`). `UseMedikit` (new command: action, body part) is `MedikitState`'s three buttons, on the remembered unit (a unit that woke stands beside the user) or
  the use line's choice. `MedikitUse` ports `medikitUse` (the charge, the `healUnit` hook `IBattleHooks.HealUnit` with `BattleHealing`, painkillers, stimulant, heal with the wound's experience, statistics, `UpdateGameStateAfterScript`);
  `MedikitRemoveIfEmpty`. `MedikitUsed` shows to viewers that see the healer; `MedikitOpened`, `ItemScanned` and `MindProbed` are own-side only (`BattleEventAudience`).
- Scanner: the time units, then the blips (19 by 19 tiles, every level, a unit's tiles each) as an event (a decision: the answer of a paid action is an own-side event, not a free query; the plan's "viewer-scoped query" is met by the audience).
  Mind probe: target (another faction, spotted), line of sight, time units, `MindProbed` with the page (`BattleMindProbeView`).
- The menu lists the three use lines (`medikitActionName`; `psiAttackName` or `STR_USE_SCANNER` / `STR_USE_MIND_PROBE`); `BattleAimMenuView.Unsupported`, `BattleAimReasons` and `battle.item-use-unsupported` are gone; `healUnit` joined the combat script gate.
- Existing tests updated: `BattlePsiTests` and `BattleClientCombatTests` (the menu now lists the lines).

- Tests: `BattleItemUseTests` (34 cases: the screen opening, a wound healed with its experience (a medikit trains nothing unless it has an experience mode, as `awardExperience` says) and statistics, a heal of an unwounded part, a stimulant waking a unit beside the
  user with the revival counted by faction and the screen kept or ended, painkillers' morale with `MoraleRestored`, a spent consumable removed, a big unit and an unbleeding one refused on the ground, every bit of the target matrix on the ground and standing,
  the user as the target and the order of targets, the three auto types and a refusal for no charges, eight refusals that change nothing, a stale screen, the `healUnit` hook's values and changed values, the scanner's blips, frames and a big unit's four tiles,
  the probe's page and its refusals, the menu lines with the psi-required gate, the commands through the campaign, the audience rows and the YAML fields), `BattleCombatGroundworkTests` (`healUnit` in the armor-hook theory). ADR 0042 records the events and
  the other differences. Not ported: the sound, the infobox, the scanned unit's arrow (`setScannedTurn`, `Map::drawTerrain`, presentation) and the client's targeting (S27).
- Audit fixes: the screen is stamped with the user's tile, facing and turn (`MedikitScreenStamp`) and a later press on a remembered target needs all three unchanged (the reference's screen is modal); an unknown `medikitType` says
  `STR_NO_USES_LEFT`; an undefined action is `battle.medikit-action-unknown`; the scanner skips a negative frame; `BattleAimMenuView.IsPsiAmp` lets the client name `battle.item-use-unsupported (Phase 7 branch 6 S27)` for the three use lines.
  New refusal codes of the part: `battle.medikit-not-open`, `battle.medikit-action-unknown`, `battle.medikit-body-part-unknown` and `battle.mind-probe-target-not-allowed`.
- Open: the client's medikit, scanner and mind probe lines refuse with `battle.item-use-unsupported (Phase 7 branch 6 S27)` and the psi lines with `battle.psi-unsupported` until S27; `healUnit`'s script binding is branch 8's (refused as a combat script).

## S15 — Skills

Reference: `BattleUnit::skillMenuCheck` (set in the soldier constructor), `SkillMenuState` (the constructor, `addItem`, `btnActionMenuItemClick`, `chooseWeaponForSkill`), `TileEngine::skillUse`, `BattleActionCost::updateTU` and
`haveTU` (`skillRules`), `BattleUnit::getActionTUs(type, skillRules)`, `Soldier::hasAllRequiredBonusesForSkill`, `ActionMenuState::handleAction` (what a skill continues into). Code: `BattleSkills.cs` (new), `BattleSkillContracts.cs` (new),
`RuntimeSkillRule` in `Oxce.Mods`, `BattleActionCost.Skill`.

Done:
- Rules: the skills family is no longer identity only: `RuntimeSkillRule` (`TargetMode`, `BattleType`, `IsPsiRequired`, `CheckHandsOnly`, `CheckHandsOnly2`, `Cost` and `Flat` as `RuntimeUseCost` and `RuntimeUseFlat`, `CompatibleWeapons`,
  `RequiredBonuses`); the four places that matched `RuntimeIdentityRule` for a skill (script tags, price tags, detection tags, detection text) match it.
- `skillMenuCheck`: `BattleUnit.SkillMenuCheck` is worked out when the soldier unit is made (a skill whose soldier bonuses the soldier has, that costs time units or mana, and whose psi skill is there), with the soldier's bonus types kept
  in the unit's unsaved `SoldierBonusTypes`. `BattleState.HasSkills` (the client's skills button) reads it; the over-refusal of S10 (a soldier with any skill showed the button) is gone.
- `SkillMenuState`: the query `QuerySkillMenu` (`BattleSkillMenuView`; at most the first five skills that qualify now, as the hotkeys allow) lists each skill with its action (`BattleAimKind?`), the weapon `chooseWeaponForSkill` finds (the named
  items right hand then left, then, unless the hands only, the special weapons and the inventory; then the battle type the same way with its own hands only flag), the accuracy (for the throw, the shots, the launch and the hit of a weapon found)
  and the time units and mana of the skill's cost (`BattleUnit.SkillActionCost`: the percentage of the soldier's statistic unless flat).
- `skillUse` and the click: the `UseSkill` command (`UseSkillAction`) finds the weapon, builds the cost with `BattleActionCost.Skill` (`haveTU` does not stop at a skill that costs no time units), runs the hook
  `IBattleHooks.SkillUseUnit` (the actor, weapon, skill, action, whether the soldier can pay, and `BattleSkillUseValues`: continue and spend), spends the cost when it says so, then goes on as the click does: a skill with no action or one the hook stopped ends
  (`SkillUsed` with no action); no weapon is `STR_SKILL_NEEDS_ITEM` (a refusal, or, when a script paid, the message in `SkillUsed.Message`); an instant grenade is armed (`setFuseTimer(0)`), even when the soldier cannot pay (the throw then fails, as in the
  reference); the research and use checks; a scanner, a medikit of any type (the normal type opens its screen, which keeps the skill: `MedikitScreenSkill`, so each button pays the skill's cost) runs as the item's use line with the skill's cost
  (`UseItemAction`); a launch checks the skill's cost (with the time units left after the script) and the ammunition; a throw, shot, launch, hit or psi attack is chosen (`SkillUsed` with the action and the weapon) and the unit attacks with
  `Attack.Skill`. A skill that cannot pay is refused with the message of `haveTU` while nothing was spent (for a throw of a grenade the grenade is armed and the choice answers; the throw refuses). A priming or unpriming skill is refused
  (`battle.skill-action-unsupported`): the reference primes with the fuse the current action last held, which the battle does not keep.
- The attacks with a skill: `Attack.Skill` runs the same attack through `BattleState.SkillAttack`, which checks that the soldier offers the skill, that the attack is the skill's action and that the weapon is the one the skill chooses,
  then sets `_actionSkill` for the length of the command: the own-action cost sites (`OwnActionCost`: the shots, the launch, the throw, the hit, the psi attack and the item uses) pay the skill's cost, and `WeaponOf` finds a weapon anywhere the
  unit carries it. While a skill's action runs (`SkillRuns`) the weapon's own offer checks are skipped (the aimed, snap, auto and launch offers, the throw's cost and `Fixed`, the hit's and the psi amp's costs and the use line's psi and
  mana test), as the reference's skill menu applies none of them; `handleAction`'s research and use checks, the ammunition and the skill's cost remain. A throw of an instant grenade sent with `Attack.Skill` arms the grenade itself (the click
  always does) and puts the fuse back if the throw is refused. The reference keeps the skill in the current action while the player aims; the host has no such slot, so the skill is named in the command that uses it (ADR 0042).
- Combat script gate: a `skillUseUnit` global event, or a script of a skill that a soldier of the battle has, is refused as `battle.combat-script-unsupported`.
- Events: `SkillUsed` (own side only, `BattleEventAudience`). New refusal codes: `battle.skill-not-offered`, `battle.skill-action-unsupported`, `battle.skill-weapon-mismatch` and
  `battle.skill-action-mismatch`. `BattleSkillMenuItem.Unsupported` marks the lines `UseSkill` refuses.
- Tests: `BattleSkillTests` (29 cases: the rule's fields, the check and the live menu with the psi and bonus tests, a soldier with none, the first five, the percentage and flat costs, the weapon by name in the right and left hand, in the special
  weapons and the inventory with each hands only flag, by battle type, a no-action skill, a chosen shot paying nothing yet, refusals that change nothing (action, weapon, time units), a priming and an unpriming skill refused, an instant grenade
  and the throw's cost, a grenade the soldier cannot pay for and a throw sent without the choice, a scanner, a normal medikit's screen and a heal medikit with the skill's cost, a launch with the skill's cost, the weapon's offers skipped for a
  shot, a hit and a throw, a psi attack, a mana-only skill, research and `STR_SKILL_NEEDS_ITEM` after a script paid, a shot paying the skill's cost against the weapon's, a weapon in the pack and the mismatch refusals, the hook's arguments and each
  value, the script gate, the host's commands, the audience row); `BattleClientCombatTests` (the skill of the skills button test now costs time units).
- Left out, with a named refusal: a skill that primes or unprimes, or whose action is turn, walk, kneel or rethink, or close quarters (`battle.skill-action-unsupported`: the reference runs them from the player's targeting click, which turns the unit
  at a cost and primes with the action's last fuse; the plan's S27 row owns the click); a skill's script (`battle.combat-script-unsupported`, branch 8).
- Not done: `QueryAim` (the cursor of a shot) takes no skill, so for a skill's weapon outside the hands it answers nothing and for one in the hands it shows the weapon's cost and offers (S27 owns the cursor); the client's skills button and menu
  (S27, still `battle.skills-unsupported (Phase 7 branch 6)`). The menu's `QuerySkillMenu` and the session's `UseSkill` forwarding are exercised by the runtime test only through the runtime's commands, not the campaign session.
- Open: none of this slice's refusals is a gap in the rules except the one named above; the client's skill refusal retires in S27.

## S16 — The AI turn driver (two parts, both done)

Reference: `BattlescapeGame::think` (the AI side), `handleAI`, `checkReservedTU` (the hostile branch), `AIModule::getReserveMode`, `BattleUnit::think`, `reloadAmmo`, `checkForReactivation`, `SavedBattleGame::resetUnitHitStates`,
`UnitTurnBState` (init and think as `handleAI` pushes it), `UnitWalkBState::postPathProcedures` and its three reactivation sites, `ProjectileFlyBState`'s reactivation, `TileEngine::calculateUnitsInFOV`'s;
part 2: `BattlescapeGame::findItem`, `surveyItems`, `worthTaking`, `takeItemFromGround`, `takeItem`, `AIModule::getItemPickUpScore`, `tuCostToReachPosition`, `hasTileSight`, `TileEngine::resetVisibilityCache`
(and its three callers: `unitOpensDoor`, `closeUfoDoors`, `hit`) and `calculateLineTile` with `minLightBlock`, `BattleUnit::fitItemToInventory`, `Tile::hasNoFloor`.
Code: `BattleAiTurn.cs` (new), `BattleReserve.cs`, `BattleWalk.cs`, `BattleShooting.cs`, `BattleSight.cs`, `BattleTurnCommand.cs`; part 2: `BattleAiPickUp.cs` (new), `BattlePanic.cs`, `BattleDoors.cs`, `BattleFire.cs`,
`Generation/UnitEquipment.cs`, `RuntimeBattleEquipment.cs`, `RuntimeItemCombat.cs`.

Done (part 1):
- The decision seam: `IBattleAiDecider` and `BattleAiAction` (type, target, weapon, kneel, ignore spotted, final facing and action, waypoints, the action counter `Number`); `BattleState.AiDecider` is null in a running game, so the interim
  `battle.ai-turn-unsupported` still refuses a side the AI plays that has a unit that could act. With a decider installed (tests, until S17 supplies the AI's own) `AiTurnRefusal` and the wave check stop refusing and `RunEndTurn` runs `RunAiTurn`
  for each side the AI plays, then that side's own end of turn.
- `RunAiTurn` is `BattlescapeGame::think`'s AI side in a loop: falls first, `resetUnitHitStates`, no selection means select the first selectable unit of the side (none ends the turn), a panicking selection is handled
  (`HandlePanickingUnit`), else `HandleAi`. `HandleAi` is `handleAI`: the AI module made on demand, `dontReselect` from time units and `wantToEndTurn`, the next-unit selection with the action counter, hiding the unit and a field of view
  from its tile, the think and the rethink (a second `Rethink` makes the unit want to end its turn), then by type: walk (`AiWalk`: a path, a walk by `RunWalk` with the final facing and action, no path means wanting to end), turn and idle (`AiTurn`; the
  idle's turn state is pushed on an empty list, so its `init` runs at once: a unit that does not turn is done there (the door, the reactivation, the pop) and the selection that follows reads the flag the reactivation cleared; a unit that turns is
  selected away from first and then turns, as the reference's list order does), the attacks (`AiAttack`: the cost, the turn (kneeling when the action says so) only when the unit is not facing, then `StrikeMelee`, `PsiAttackState` or
  `RunProjectileAction` with the turn's outcome) and `Wait` (`NextUnitToSelect`, sticky as the reference's). A guard throws when a turn does not end (a decision defect).
- `popState`'s bookkeeping: `tuBefore` is taken after the think; a walk, turn or attack (its turn state, then the action) that ends with the unit's time units unchanged makes it want to end its turn (`NoteNoChange`, not for idle or wait).
  `getWantToEndTurn` is `WantsToEndTurn` (a non-brutal unit that woke this turn always wants to). The action counter is reset when the selected unit went out (no selection). A mind control clears the victim's wish to end its turn.
  A brutal AI unit that opens a UFO door on its walk drops the walk and thinks again (`BattleWalkStop.Reconsidered`). The decision's `Desperate` flag (an escape) keeps a walk going past the units it sees; the walk's `getCharging` hooks are S20's.
  The walk's step runs the reactivation before a proximity explosion ends the walk, and a walk stopped by a turn that spots a unit clears hiding.
- `AiTurn` is `UnitTurnBState` as `handleAI` pushes it: the whole body turns (no turret-only), the reserve is asked on the unit's own side's turn, an idle turn opens the door in front (and reactivates the unit when it sees more tiles) and stops for
  a newly spotted unit (telling the brutal allies), a turn-then-kneel pays and runs the kneel's reactions.
- `BattleUnit::think`: `ReloadAmmo` (cheapest compatible ammunition in the inventory, the mod's extended reload cost), `AiMedikitUsed` set (`medikit_think` is S20's: nothing happens yet).
- The hostile reserve: `CheckReservedTimeUnits`'s hostile branch (`BattleAiState.Reserve`, unsaved, set by the decision: a third, two fifths or half of the unit's time units kept for a snap, auto or aimed shot); the door and the walk read it.
  `battle.hostile-reserve-unsupported` is retired: `HostilePanicRefusal`, the door's refusal and the check's `Unsupported` are gone, so a human-played hostile side's flight through a door runs.
- `BattleAiState.WantToEndTurn` (unsaved, cleared by `prepareNewTurn`), `BattleUnit.IsHiding` (unsaved; the walk's end turns a hiding unit round), `resetUnitHitStates` and `checkForReactivation`
  (`CheckForReactivation`: the attacks a unit can pay for with its hands, melee and special weapons and the grenade `GrenadeFromBelt` finds, or any movement `IsAnyMovementPossible`; `ReactivateBrutalAllies`): called from the walk's three sites
  (a step, a turn, the path's end), the turn, the shot's `updateEnemyKnowledge` and `calculateUnitsInFOV`. It also wakes a player's unit (the reference does).
- Tests: `BattleAiTurnTests` (22: the refusal without a decision, a walk and the end of the turn, the reserve stopping a walk, a double rethink, an attack that turns and shoots (and kneels), the reload and the hit states, a walk to nowhere,
  an action that spends nothing, the counter reset, the stun rule, the tired unit, the idle door's reactivation, a turn with no kneel, the idle turn's stop for a spotted unit, hiding cleared by a spotting turn, the proximity step's reactivation,
  the UFO door's reconsider, the walk's final facing and hiding turn, an escape walk, the hand-off at two thinks, `CheckForReactivation`); `BattlePsiTests` (the mind control's flag);
  `BattleDoorTests`, `BattleMovementGroundworkTests`, `BattleEndTurnTests` and `BattleWalkTests` updated for the retired refusal (the hostile door and reserve cases are new).

Done (part 2):
- The pick-up, `BattleAiPickUp.cs` (new): `FindItem`, `SurveyItems`, `WorthTaking`, `TakeItemFromGround` (a `BattleTake`: `Success`, `NotEnoughTimeUnits`, `NotEnoughSpace`, `CouldNotFit`) and `TakeItem` (`ReloadFromGround`, `Equip`, through
  `UnitEquipment.FitItemToInventory`, which puts a taken item last in the unit's order), called from `HandleAi` after the think (a unit with no weapon, none with ammunition, or one it cannot use at this depth, off the player's side or AI
  controlled, with no unit in view or an active picker, looks; an active picker that took one thinks again at once with `WeaponPickedUp` set; a walk to an item that has no path marks the tile dangerous instead of ending the turn,
  `AiWalk`'s `walkToItem`). The reference's `pickUpWeaponsMoreActively` is the unit's flag or brutal.
- The three AI-module helpers it needs, ported where S21 and S25 had them in the plan: `AiItemPickUpScore` (`getItemPickUpScore`, both the classic attraction and the brutal score; S25 has nothing left of it), `TuCostToReachPosition`
  (`tuCostToReachPosition`; its no-floor test is `Tile::hasNoFloor()` without a save, `BattleMap.HasNoFloorOnly`) and `HasTileSight` (`hasTileSight`) with the reference's tile sight cache (`ResetVisibilityCache`, reset where the
  reference does: a door that opens, `CloseUfoDoors` that closed one, a terrain change or effect in `Hit`; unsaved, so a loaded battle starts empty as the reference's). `BattleSight.CalculateLineTile` takes the `minLightBlock`.
  `RuntimeItemCombat.Attraction` is new (`getAttraction`). ADR 0042 records the two places the reference reads past an array: a move with no cost entry (counted as 0 time units, which `haveTU` refuses as no action) and tile sight
  with an end raised above the top level (no sight).
  S21 has `tuCostToReachPosition` and `hasTileSight` left to do only for their other callers (the brutal reach maps): the functions exist, as `BattleState.TuCostToReachPosition` and `HasTileSight`.
- The AI side's panic flag: `HandlePanickingUnit(unit, aiTurn)` leaves `PanicsRunning` false for the AI's turn (the reference's `getPanicHandled` stays true): the flight keeps its time unit reserve and the berserk shot is fully accurate and aims
  at its target. `RunPanic`'s walk and `StartBerserkShot` read the flag instead of hard-coding it; `RunAiTurn` passes `aiTurn: true`.
- Tests: `BattleAiPickUpTests` (41: a walk to a gun and taking it, a non-active picker's conditions and an active one's, the re-think after a pick-up and the active walk's flags, a terrorist, dropping an empty weapon for a loaded one, the drop's
  and the take's time units, a dangerous tile, a walled-in item's failed path, ammunition and weapons and room, each kind of item's place and cost (the load into either hand, the belt when the load cannot be paid, the extended reload cost, a move
  that costs too much or has no entry), the survey's choice (score over time units, a tie, an unreachable item, an ignored owner, a carried item), what a non-active picker needs, the gate's weapon unusable at this depth, an empty weapon with a clip
  the unit cannot afford to load, a neutral unit, the classic and brutal scores to the exact value, `TuCostToReachPosition` (another level, no floor over a stair, a flyer), `HasTileSight` (the raised ends, the top level, `minLightBlock` at both ends
  of a step), the cache and its three resets each with and without a change, the `ai` constants, a saved and loaded battle, the AI side's flight and berserk) and `BattleAiTurnTests` (38: the part-1 tests and, added by the audit of part 2, the panic
  before a think, a hit, a mind control, panic and use, a throw, a launch, a turn then kneel, `Wait` with and without `NextUnitToSelect`, units that are out, `AiMedikitUsed`, a human-played hostile side, the extended reload cost, and
  the reactivation sites one by one: the player's turn, the shot's `updateEnemyKnowledge`, `calculateUnitsInFOV` for a unit that did not act, the walk's path end and turn, the belt grenade).
- Not tested, because the reference cannot reach it as ported: the glow branch of `findItem` (only a flare glows and `takeItem` has no place for a flare; the branch is ported as the reference has it); the `isOut` half of `findItem`'s walk test and the
  non-AI-controlled X-COM unit in `handleAI`'s gate (`surveyItems` leaves out a tile another unit stands on, and `handleAI` stops before the gate for a unit no AI controls).
- Not carried by the decision seam: `charging` (the walk's cancel and stand checks, the charge's melee at the path's end: S20's `meleeActionLeeroy`) and `BAM_RUN` for a brutal unit with `Options::strafe` (S24's `wantToRun`; `IsAnyMovementPossible` keeps "the strafe option is off", which the port has no option for); the decision that sets them does not
  exist until then (`AiDecider` is null in a running game, so `battle.ai-turn-unsupported` stops the side).
- `BattleDoors.UnitOpensDoor` still returns a nullable refusal that is always null (the reference returns the door code only); dropping it touches the door tests' call sites and is left for a cleanup.
- The `ai` constants beyond those branch 5 reads (`pickUpWeaponsMoreActively` is read) need no work; check `fireChoice*`, `extendedFireModeChoice`, `respectMaxRange` against S19's needs.

## S17 — The classic AI's decision (done, committed, audited and fixed)

Reference: `AIModule::think` (the non-brutal path), `evaluateAIMode`, `countKnownTargets`, `getSpottingUnits`, `selectNearestTarget`, `selectClosestKnownEnemy`, `selectRandomTarget`, `selectPointNearTarget`, `validTarget`, `visibleToAnyFriend`.

- Done: `BattleAiClassic.cs` has `ClassicAiMemory` (the unsaved `AIModule` fields on `BattleAiState.Classic`: the five actions, the escape and ambush time units, the counts, `_reachable`; `AIModule::reset` clears the time units in `BattleTurns`'s
  player half-turn loop), `IClassicAiMoves` (the seam for S18's `setupEscape`, `setupAmbush`, `setupAttack`, `setupPatrol` and `findFirePoint`), `ClassicAiDecider` (an `IBattleAiDecider`), and on `BattleState` `ValidAiTarget`, `VisibleToAnyFriend`,
  `CountKnownTargets`, `AiSpottingUnits`, `SelectNearestTarget`, `SelectClosestKnownEnemy`, `SelectRandomTarget`, `SelectPointNearTarget`, `ClassicThink` and `EvaluateAiMode`. The mod's `ai.targetWeightThreatThreshold` (default 50) is read
  (`CampaignCombatSettings.AiTargetWeightThreatThreshold`) and the unit rule's `isLeeroyJenkins` (`RuntimeUnitRule.IsLeeroyJenkins`); `BattlePathfinder.PathLength`. The mission type of a hand-built battle can be set by tests (`BattleState.MissionType` has an internal setter).
- Refusals in the decider: a brutal unit (S21) and a Leeroy Jenkins unit (S20) throw `InvalidOperationException` (the decider is not installed in a running game, so they are not reachable from a command). `charging` is not carried (S20): `think`'s and
  `evaluateAIMode`'s charging branches are left out. the escape's `run` is copied by S18 (`handleAI` reads it). A soldier's `isLeeroyJenkins` is read through the campaign link (`SoldierOf(...).Personal.IsLeeroyJenkins`, true by default and for a soldier the link does not know), so a soldier the reference treats as Leeroy Jenkins refuses too; the option's brutalAI 2 is not carried.
- Faithful quirk: `selectNearestTarget` runs before `_reachable`, `_melee` and `_rifle` are set in `think`, so it reads the previous think's.
- `selectNearestTarget` measures a shot's origin with an action of no type (`BattleSight.OriginVoxel(unit, type, target)`, which reads no weapon: the reference's weapon matters there only under `battleRealisticAccuracy`, which is not carried).
- Faithful details the tests pin: `Pathfinding::calculate`'s straight (Bresenham) path ignores `maxTUs`, so `selectPointNearTarget` finds a point in a straight line whatever the unit's time units; of equally near points the first in the x, y, z scan stays (the strict `<`);
  the classic AI asks the armor `allowsKneeling(false)`, so an ambush or an aimed or auto shot kneels only with `allowsKneeling: true` in the armor, a soldier included; a weapon's AI use delay (`ai.useDelayBlaster` and `useDelayGrenade` are above turn 1 by default) keeps it out of the think's flags on the first turns.
- Tests: `BattleAiClassicTests` (42) on the damage tests' flat arena: `validTarget` (spotted or not, the threshold read from the mod and strict, out, danger tile, ignored by the AI), `countKnownTargets` (civilians, danger, the hostile side only), `getSpottingUnits` (the 20 tile limit, a virtual position,
  a wall, no civilians), `selectNearestTarget` (a shot and a melee point, the nearer and the first of two equal, not seen), `selectClosestKnownEnemy`, `selectRandomTarget` (scripted draws), `selectPointNearTarget` (shortest path, unreachable, dangerous, none, the dodge from behind with the difficulty),
  `visibleToAnyFriend`, `evaluateAIMode` (the sum and the decision's draw for the no-enemy, spotted, hurt, aggression 0 to 9, ambush lined up, melee, no weapon and base defense cases, every fallback, cheating), `think` (the counts and flags, the order of the moves, a blaster, melee, the walk's number
  decrement, reset and own-tile walk, a throw priming the grenade, a launch's waypoints, kneeling, ambush, escape, patrol reserve per aggression, the evaluation triggers, the psi branch with its use delay, the turn's reset, the brutal and Leeroy Jenkins refusals, a soldier's flag from the link, no kneeling of a soldier, the held mode's factors, the hostile and civilian odds, each evaluation trigger, an unusable weapon, the difficulty, the reach with the attack's cost of a rifle, a blaster and a melee unit).
  Mutation checks that failed the tests: the known-enemy combat factor, the spotting distance, the walk's number decrement, the per-turn reset, the threat comparison, the prime's four time units, the nearest-target tie, the aggression-1 reserve, the ambush to escape fallback, the combat and escape held-mode factors, the unusable weapon's reset, the spotters threshold, the hostile-only escape of 5.
- Left for the next slices: `IClassicAiMoves` has no implementation (S18) and no decider is installed in a running game; S19 and S20 fill the attack and psi actions it reads; the content-state dump and compiled-cache tests pass with `IsLeeroyJenkins` and `AiTargetWeightThreatThreshold`.

## S18 — The classic AI's moves (done, committed, audit findings closed)

Reference: `AIModule::setupPatrol`, `setupAmbush`, `setupAttack`, `setupEscape`, `findFirePoint`, `getNodeOfBestEfficacy`, `freePatrolTarget`; `SavedBattleGame::getPatrolNode`; `TileEngine::faceWindow`.

- Done: `BattleAiMoves.cs` has `ClassicAiMoves` (the implementation of `IClassicAiMoves`, built on an `IClassicAiAttacks`) and on `BattleState` `SetupPatrol` (the reached node freed and the window peek, the nearest node on the unit's level, the base defense's shoot-the-module and walk-to-a-target-node
  branches with `ai.destroyBaseFacilities`, five tries, a node the unit cannot walk to dropped), `PatrolNode` (`getPatrolNode`: scouts and guards, the node ranks, the flags, small, flying, allocated, dangerous, fire, a big guard scouting; the unit that is lost starts from a random node), `SetupAmbush`, `SetupEscape`, `SetupAttack`
  (the order of psi, the blaster's waypoints, the sniper, the visible targets' choice, grenade, melee and shot, then the fire point), `FindFirePoint` (with `ai.extendedFireModeChoice` and the unit's `waitIfOutsideWeaponRange`), `NodeOfBestEfficacy` (`getNodeOfBestEfficacy`, for S19's grenade) and `FaceWindow` (moved from `AlienDeployment`).
  The 11x11 tile search is shuffled into `ClassicAiMemory.TileSearchOrder` and the copied path is `PathBuffer`, so a think allocates nothing for them (the pathfinder and the discarded path lists are the branch audit's C1: see the audit fixes); `BattlePathfinder.CopyPathTo`. New rules: `RuntimeUnitRule.WaitIfOutsideWeaponRange`, `CampaignCombatSettings.AiExtendedFireModeChoice` and `AiDestroyBaseFacilities`; `BattleNode.TypeFlying` and `TypeSmall`.
- `BattleAiAction.Run` (`BattleAction::run`): the escape sets it where the armor allows running (every odd try) and `ClassicThink` copies it; `AiWalk` finds the path as a normal walk and pays the steps as a run (`UnitWalkBState` uses `getMoveType()`; only the brutal AI's `wantToRun` changes the path).
- The attacks `setupAttack` calls (`psiAction`, `wayPointAction`, `sniperAction`, `selectMeleeOrRanged`, `grenadeAction`, `meleeAction`, `projectileAction`) are `IClassicAiAttacks`, which S19 and S20 implement; `UnportedClassicAiAttacks` throws `NotSupportedException` naming the missing one.
  No decider is installed in a running game, so `battle.ai-turn-unsupported` still refuses a side the AI plays and nothing reaches the throw.
- Faithful quirks the tests pin: `canTargetUnit` with a potential unit scans the potential unit's real position (only the tile's terrain level differs), so the ambush's and the spotters' "hidden at the node" tests ask whether the unit as it stands now can be aimed at, and the ambush's virtual fire at the walking target
  tests the target's real position; the ambush's own-tile branch (1 time unit) is dead because a path to the unit's own tile has no direction; `getPatrolNode` skips a link of 0 (`< 1`); a guard's `scout` is decided by the from node's rank, cheating, or fire; `lastCover` is never set by the reference, so the escape's first try stays on the unit's tile.
  Deviations (the crash and hang guards are recorded in ADR 0042): a map with only dummy nodes returns no patrol node (the reference loops forever); a base defense unit with no from node takes the target-node branch; a link past the node list, an off-map module tile and an off-map virtual step are skipped; the escape checks the tile's reach before counting its spotters (no draws or effects in between).
  The `node != fromNode` test of the base defense's target-node search only matters when the from node is a target node with module tiles left yet the shoot branch was not taken; a weapon whose `ai: {useDelay}` is past the turn is not usable, so `CanUseWeapon` fails and the else branch runs (a test pins it).
- Tests: `BattleAiMovesTests` (29) and `BattleAiClassicTests` (the escape's run flag copied by the think): patrol (the nearest node as from node and for a big unit, the scout's draw, a reached node freed with the window peek, a guard's choice with the skipped links, the small, flying, occupied, blast-reached and map-edge nodes, a big guard scouting, a lost unit's random from node, only dummy nodes, a unit in fire scouting, no node and the cheating scout, an unreachable node,
  the base defense's module and its target-node search with the allocated, friend-held and spent-block nodes), escape (a farther reachable tile, staying, nothing reachable, the run flag and the time units for the winning try of an armor that runs and one that does not, the desperate tries with the z clamp, the map's corner, the fire and danger penalties, the spotters' bonus ending the search, the walk's energy),
  ambush (the best hidden node with its facing, a dangerous node, the window bonus, no known enemy, an open unit, a far node), fire point (the walk and its facing, none known, none reachable, no line of fire, the extended choice and the waiting unit against the plain search, the view sector bonus and the 125 fast pass), the attack's order (psi, blaster, sniper at 0 and 100 percent, choice only with both weapons, grenade, melee, shot, the fire point by aggression and spotters), the node of best efficacy (a civilian too) and the seam (patrol, fire point, escape, ambush, attack).
  Mutation checks that failed the tests: the guard's `< 1` link test, the escape's run flag (both the flag and its copy in the think), the escape's fire penalty, the extended fire mode scaling, the view sector bonus, the target-node search's `node != fromNode`, the ambush's "enemy cannot walk there" test (a civilian the player has spotted stands on a node: only the soldier's path is blocked), its level test (a level 1 node made reachable by hand), its 80 fast pass and `findFirePoint`'s spotter penalty (a tile's spotters differ by the 20-tile distance test of `getSpottingUnits`, which uses the tile's own position).
- Left for the next slices: S19 and S20 implement `IClassicAiAttacks`; `ClassicAiDecider` is built on `new ClassicAiMoves(attacks)` and installed once they exist.

## S19a — The classic AI's attacks but the blaster's waypoints (done, committed, audit findings closed)

Reference: `AIModule::scoreFiringMode`, `extendedFireModeChoice`, `selectSpottedUnitForSniper`, `sniperAction`, `selectMeleeOrRanged`, `meleeAction`, `meleeAttack`, `projectileAction`, `grenadeAction`, `getTurnCostTowards`; `ProjectileFlyBState`'s danger zone of an AI unit's grenade.

- Done and tested: `BattleAiAttacks.cs` has `ClassicAiAttacks` (the implementation of `IClassicAiAttacks`) and on `BattleState` `ScoreFiringMode`, `ExtendedFireModeChoice` (the aimed, auto, snap and throw costs of `ClassicAiMemory.CostAimed` and the others are scratch objects, so the costs allocate none; a throw's or an arc's line-of-fire check, `GrenadeAction` and `SelectMeleeOrRanged` still allocate one small action or cost object per call, since `BattleAimAction` has a fixed weapon), `SelectSpottedUnitForSniper`, `SniperAction`, `SelectMeleeOrRanged`,
  `MeleeAction` (with `MeleeAttack`; it sets the new `BattleUnit.Charging`, which nothing reads or clears yet: S20 ports the readers (the walk, the think and the mode evaluation) and the clear sites (`AIModule.cpp:452` when the charged unit is out, `627`, `640` and `691` in the escape, patrol and ambush modes, `3491`; `UnitWalkBState.cpp:514`)), `ProjectileAction` (with `TestEffect`, `ai.respectMaxRange` and `ai.extendedFireModeChoice`), `GrenadeAction` (the proximity grenade's side tiles sorted by distance) and `TurnCostTowards` (the reference reads `getFaceDirection`, which is -1 outside a strafe: kept).
  New rules: `CampaignCombatSettings.AiRespectMaxRange`, `AiFireChoiceIntelCoeff` and `AiFireChoiceAggroCoeff`. The throw's danger zone: `ThrowImpact` marks it for a grenade or proximity grenade an AI-controlled unit throws, after the drop.
- Checked against the reference: every attack matches `AIModule.cpp` and `ProjectileFlyBState.cpp` as read (the vanilla order of `projectileAction` is the reference's with its nested returns flattened; a mode of 0 time units is not an option because `haveTU` is false for it, so it draws nothing; `getTurnCostTowards` keeps the reference's strafe facing of -1). `TurnCostTowards` and `ScoreFiringMode` are `internal` for the tests.
- Time costs in the rules are percentages of the unit's time units (a `tuSnap: 20` gun costs 12 of 60): the tests' costs follow. A grenade's `ai.useDelayGrenade` (and the proxy's `aiUseDelayProxy`) is above the first turn by default, so the tests' arena sets it to 0.
- Tests: `BattleAiAttacksTests` (37; the audit added the auto shot's raise over a tied aimed shot, a throw past its range and the underwater range, an arcing shot's line of fire over a wall, the melee odds through the target's armor, the 20-tile charge cap, a 2x2 unit's strike facing, a proximity grenade at each map edge and its danger zone): `scoreFiringMode` (accuracy, shots, cost, no mode, no weapon, the aimed range's and the minimum range's dropoff, out of range, the line of fire with a wall, a throw's belt grenade with the 4 and the priming, the throw's path past a wall), `extendedFireModeChoice` (through `projectileAction`: the best score, the intelligence's draws and their range, the aggression's auto factor and the mod's two coefficients, a rethink with no score, the waiting unit's vanilla choice), `projectileAction` (the vanilla distances 3, 5, 13 and 18, each fallback by affordable mode, `respectMaxRange` and the waiting unit, no ammunition, an explosive mode whose blast is not worth it),
  `selectSpottedUnitForSniper` and `sniperAction` (the pick by draw among two targets, none spotted, the visible-enemies floor, a wall, the throw when no shot can be paid, no throw without the flag), `selectMeleeOrRanged` (the odds' draw at 19 and 20, the visible enemies, the aggression, two thirds of the health, no melee or ranged weapon, the reach kept back), `meleeAction` (a hit at once with the turn, the charge to 7 tiles but not 8, the time units and the energy, the nearest target, a hit not paid), `grenadeAction` (the aggro target, a lone target refused, the node of best efficacy, the cost with the turn, a set fuse, no grenade, the proximity grenade's nearest side and the next one when a wall blocks it), the AI throw's danger zone against a player's, the three `ai:` keys and a held-back delayed grenade.
  Mutation checks that failed the tests: the throw's 4 time units, the aggression's `- 1`, the charge's `+ 1`, the grenade's turn cost, the proximity shifts' order, the danger zone's AI test, `respectMaxRange`'s waiting-unit test, the sniper's visible-enemies floor; after the audit the raise above aggression 1, the throw range test, the arcing operand, `reduceByResistance` in the odds, the 20-tile cap, the size offset of the strike's look and the proximity grenade's danger zone. The proximity shifts' four map-edge guards have no mutation that fails a test: an off-map landing is refused by `validateThrow` anyway, so the edge test only pins that nothing is thrown there.
- `BattleUnit.Charging` is unsaved (as the reference's `_charging`); no test lists the unit's unsaved fields.
- Not installed: no decider is installed in a running game, so `battle.ai-turn-unsupported` still stops every AI side. `ClassicAiAttacks.WayPointAction` (S19b ports it) and `PsiAction` throw `NotSupportedException` (the decider is built on `new ClassicAiMoves(new ClassicAiAttacks())` once S19b, S20 and S21 leave no unit reaching a refusal).
- Left for S19b: `wayPointAction` and the pathfinder's missile move (done: see the next section).

## S19b — The classic AI's blaster waypoints and the pathfinder's missile move (done, committed, audit findings closed)

Reference: `AIModule::wayPointAction`; `Pathfinding::calculate`, `aStarPath`, `getTUCost`, `getMovementType`, `isBlocked`, `isBlockedDirection`, `validateUpDown` and `bresenhamPath` with `BAM_MISSILE` and a missile target.

- Done and tested: `BattleActionMove.Missile` and `BattlePathfinder.CalculateMissile(unit, end, target)` (the AI's `calculate(.., BAM_MISSILE, target, -1)`, whose limit becomes 10000; the public `Calculate` and `GetTuCost` refuse `Missile` without a target). The missile flies (movement type fly whatever the unit's), its end bound is the size 1 one, and
  `GetTuCost` returns a free step with the end position (A* then orders by the guess alone, and the Bresenham line passes whatever the step costs; a brutal unit still skips the line). Blocking: a tile with a friend of the unit, or with a unit the unit knows (spotted within its unit rule's intelligence turns; a soldier has no rule) that is not the target, is blocked (`GetTuCost`'s unit check and `isBlocked`'s own-side check); the target's tile is never; a closed door or a UFO door not open blocks in a wall part (`BattlePathing.IsBlocked`'s `missile`) and in a floor or object part;
  `validateUpDown` passes a missile through any tile above or below with no floor, and through a grav lift floor only when the floor it leaves (down) or enters (up) has no loft; the flying unit's overlap check and the climb do not apply.
- `BattleState.WayPointAction` (`BattleAiAttacks.cs`, `ClassicAiAttacks.WayPointAction`): with the time units for a launch (the reference prices it a second time for its action; the same cost cannot fail twice), the first valid target whose missile path starts and whose blast is worth it (`ExplosiveEfficacy`) becomes the aggro target; the waypoints are the corners of its path, as many as the launcher takes (6 plus twice `memory.Difficulty` for any number); a path that does not end at the target's tile makes the attack a rethink. The scratch cost is `ClassicAiMemory.CostLaunch`. Where the reference crashes (no ammunition, no waypoint): ADR 0042.
- Tests: `BattlePathfindingTests` (4 new, with a UFO door record in the test terrain): the free straight path, the flight to a tile with no floor, the edge and the refusals; walls with one gap, then a gap closed at one level (the missile flies over) and at both (no path); closed doors in a west wall, a north wall and an object, a walker passing them and an open UFO door passing a missile; a friend, an unknown unit, a known unit, the target and a dead unit in the way.
  `BattleAiAttacksTests` (6 new, one changed): a target in the open (one waypoint), a bystander on the line (no waypoint of its own), a wall with a gap (the corners `(13,19)`, `(12,20)`, `(11,19)`, `(10,10)`) and a launcher of one waypoint (a rethink at the first corner), "any number" with a maze of eight walls (6 waypoints at difficulty 0, 10 at 2), no time units, a wall across the whole map, a blast outweighed by the unit's own side, no ammunition, and the first of two targets that can be reached (the soldier walled in). Mutation checks that failed the tests: the waypoint's `== aggro` test.
- Audit fixes: `validateUpDown` takes its missile flag from the missile target (as the reference), not from `BAM_MISSILE`, so a walking unit asked with a target and a normal move (the brutal AI's way) goes up through a tile with no floor; the refusal inventory classes the S20 psi sentence as a Phase 7 boundary and the two missile argument guards as invariants; `UnportedClassicAiAttacks` says it is the default seam. New tests in `BattlePathfindingTests` (4 new, 1 extended; one terrain record with a grav lift floor with a loft): the grav lift floor's loft (it stops a missile entering the upper floor going up or leaving it going down, never the lower floor, never a walker), the overlap check that a flying unit meets and a missile does not (a known unit poking up from below), a soldier's missile passing a known enemy (no unit rules) where an alien's does not, the missile target's `validateUpDown`, and a fire-avoiding alien's missile step with no penalty where its walk has one. Mutation checks that failed the tests: the overlap gate's `!missile`, the missile flag from `bam`, the loft test's swapped tiles.
- Not installed: `ClassicAiAttacks.PsiAction` still throws `NotSupportedException` (S20), and S21's brutal and S20's Leeroy units are refused, so no decider is installed in a running game and `battle.ai-turn-unsupported` stays.

## Branch audit fixes (the audit of S0-S19b)

The branch audit (the files `.agent-tmp/audit/battle-turns-ai-branch-{interim,A,B,C}.md`, at `12732350`) found 6 High, 10 Medium and 10 Low. All of the High and Medium findings are closed by a change and a test that fails without it, and so are the Lows. A second audit of these fixes
(`.agent-tmp/audit/battle-turns-ai-audit-fixes.md`, X1-X10) is closed in the rows below. One row per finding:

| Finding | State | What closes it |
|---|---|---|
| F3 (High) AI units on a human-played hostile side never think | closed (a named refusal, decided in the plan's interim refusals and ADR 0042 S12) | `HumanSideAiRefusal` in `EndTurnRefusal`: `battle.human-side-ai-units-unsupported` for a human-played hostile or neutral side holding an AI-controlled unit that could act, a spawning item or a wave that brings one, whatever decision is installed; S25 retired it (the refusal and its helpers are deleted; the units think, pinned by `BattleReinforcementTests.TheAiThinksForAWaveAndForAStrayUnitOnAHostileSideAHumanPlaysAndNotForTheHumansUnits` and `BattleEndTurnTests.TheAiUnitsOfAHostileSideAHumanPlaysThinkAfterItsPanicsAndTheHumansUnitsAndSelectionAreLeftAlone`). Its tests were: the unit's controller is read through `HomeController` (X1: an alien X-COM mind controls returns to its own side's AI turn; `BattleEndTurnTests.AnAiAlienXcomMindControlsIsNoAiUnitOfAHostileSideAHumanPlaysWhileXcomHoldsIt` now, which also covers the original-faction arm) and the spawn-unit and primed-item arms have `BattleEndTurnTests.ASpawnUnitOrAPrimedSpawningItemOnAHostileSideAHumanPlaysIsNoLongerRefused` now (X3). A converted civilian (original faction hostile, neutral now) was refused on a human-played hostile side (X9); S25 retired that with the refusal |
| A1 (High) `getPosition` of an out unit | closed | `UnitPosition` reads `RestingPosition`; `AnOutUnitReadsWhereItLies` |
| B1 (High) `allowPsiStrengthImprovement` | closed | `CampaignBattles.SetBattle` builds the options from `CampaignOptions`; `BattleInventoryTests.TheBattleReadsTheCampaignsPsiStrengthImprovementOptionAndItsUnitsDo` |
| B2 (High) `handleNonTargetAction`'s `BA_USE` pass | closed | `NonTargetUse` after a scanner use and a normal medikit screen's opening (ADR 0042 S14); `BattleItemUseTests.AScannerUseAndAMedikitScreenWithNoUseRunTheGameStateUpdateOfAScriptSoAPendingRevivalComes` |
| B4 (High) a skill's medikit screen on a kit outside the hands | closed | `MedikitAction` runs as the skill's when a skill's screen is open on the item; `BattleSkillTests.ASkillsMedikitScreenOnAKitInThePackAnswersEveryButtonAtTheSkillsCostAndAPlainUseOfThePackKitIsRefused` |
| B9 (High) a mind control's recovery has no script gate | closed (the existing refusal, extended; ADR 0042 S13) | the command gate asks `MindControlRecoveryRefusal` for a mind control only (X2: a psi amp's use line never reaches `psiAttack`, so it is not refused; X8: a sleeping unit's wake-up recovery is not the mind control's, so the gate skips it); `BattlePsiTests.AMindControlIsRefusedBeforeAnyChangeWhenAUnitsRecoveryIsScriptedAndAPanicIsNot` (the use line and a sleeping unit pass) |
| F1 (Medium) status says "uncommitted" | closed | the Progress table and the S17 to S19b headings |
| F2 (Medium) ADR 0042's panic flag | closed | the ADR's S11 entry states the S16 part 2 behaviour |
| A2, B5 (Medium) three audience rows with no test | closed | `BattleEventFilterTests.APsiAttackShowsTheSideTheViewerSeesAndIsDroppedWhenItSeesNeither`, `AMedikitUseIsDroppedForAnUnseenHealerAndBlanksAnUnseenTarget`, `AMindControlIsDroppedForAnUnseenUnitAndBlanksAnUnseenController` |
| A3 (Medium) a reason class in `Battles` | closed | `BattleSkillReasons` is in `Contracts`; `NamespaceLayeringTests.EveryBattleReasonClassLivesInTheContracts` |
| B3 (Medium) a hostile attacker's psi knowledge | closed (the premise did not hold) | a battle command needs X-COM on turn (`SelectionAvailable`), so no hostile attacker reaches `PsiAttackAction`: `BattlePsiTests.ABattleCommandNeedsXcomOnTurnSoNoHostileOrNeutralAttackerReachesThePsiCommand`; the record and the code comment say so (ADR 0042 S13) |
| B6 (Medium) the reloaded wave | closed | `BattleReinforcementTests.AReloadedBattleDeploysTheSameWaveAsOneThatWasNeverSavedAndKeepsTheRunsTheWavesMade` |
| B7 (Medium) record drift | closed | the S13 section |
| C1 (Medium) the AI's allocations | closed | one `BattleState.AiPathfinder` (reset when the options change) for the think, the moves, the pick-up and `IsAnyMovementPossible`; `BattlePathfinder.Plan` and `PlanMissile` for the searches that discard the path; one trajectory list per `ExplosiveEfficacy`. `AiWalk` keeps its own pathfinder (its path outlives the steps' door, sight and reaction checks). `BattleAiClassicTests.EveryThinkOfABattleSharesTheOnePathfinderAndAChangeOfOptionsMakesANewOne`, `BattlePathfindingTests.PlanLeavesTheSamePathInThePathfinderAsCalculateReturnsAndAMissilePlanTheSameAsCalculateMissile`. X5: the A* search reuses the pathfinder's own `OpenSet` (cleared, not rebuilt: the reference's `PathfindingOpenSet` member). Left, allocating per call: `FindReachableNodes` (its open set, reachable list and sorted node array), `CanAttack`'s five `BattleActionCost` per weapon, and `AiWalk`'s own pathfinder; S21's brutal AI and S28's timings measure them |
| C2 (Medium) two thinks on one memory | closed | `BattleAiClassicTests.ASecondThinkOnTheSameMemoryForgetsTheWeaponKindAndTheBaseModuleTheFirstOneFound` |
| Lows | A4, A5, A6, B8, B10, C3, C4, C5, F4, F5 closed | A4 and A5: the audience rows blank `LayoutsSaved` (for any viewer but X-COM's own, whether or not a unit is selected: X7) and the step count for a viewer that is not the unit's side (`BattleEventFilterTests`); C5: `ClassicThink` resets `Run` (`BattleAiClassicTests`); the rest are comment and record text |

The three tests changed for F3 ran a wave through a human-played hostile side (`BattleEndTurnTests.EndTurnBringsAReinforcementWave...`, two in `BattleReinforcementTests`); the scanner tests that counted exactly one event now filter for `ItemScanned`, because the pass knocks out
the stunned extra units those arenas set up.

## S20 — The classic AI's psi, healing and charging

Ported (`BattleAiPsi.cs`, `BattleAiLeeroy.cs`, edits in `BattleAiAttacks.cs`, `BattleAiClassic.cs`, `BattleAiTurn.cs`, `BattleTurnCommand.cs`, `BattleWalk.cs`):

- `AIModule::psiAction` (`BattleState.PsiActionOfAi`, behind `ClassicAiAttacks.PsiAction`, scratch `ClassicAiMemory.PsiCosts`): the amp's use, panic and mind control costs with the escape's time units set aside, the own-side, `didPsi` and cost gates, each X-COM-side unit of size 1 in range (and in the visible list when the amp's `LOSRequired` says so) weighed by `PsiAttackCalculate`, the mind control's odds (40, bravery and morale) with `canBeMindControlled`, the use's draw (80 less ten times the difficulty) with the blast's efficacy or the power bonus, the panic's 40 with `canPanic`, and the comparison with the unit's weapon (aimed, auto and snap power times shots, a hit's half) or the 35 to 155 draw. A use costs 0 for an amp with no `psiAttackName`, so such an amp is never tried for it (as the reference's cost). Costs are percentages unless the rule's `flat` says otherwise.
- `AIModule::medikit_think` (`BattleState.MedikitThink`): the heal and stimulant chances (a heal 120 less four times the health percent with a floor of 5, stun 140 less seven times, energy 120 less three times under 40 percent; certain when the wounds and stun would take the unit out), the AI use delay (not for a brutal unit), the extra 4 time units paid on every use, the first usable medikit and wounded body part, one use per call. `BattleState.Think` runs the heal loop and then the stimulant loop once a turn (`AiMedikitUsed`) for every AI unit, brutal ones too; a use adds a `MedikitUsed` event with the unit as user and target. The cost's own check (`haveTU`) refuses a unit whose health is no more than its stun, as the reference's.
- `AIModule::dont_think` with `selectNearestTargetLeeroy`, `selectPointNearTargetLeeroy` and `meleeActionLeeroy` (`BattleAiLeeroy.cs`): the melee weapon's gate (`canUseWeapon` for a hit, so the AI use delay applies), running when the armor allows (asked with a default of no, as the reference) and the energy is over 40 percent of the stamina, the first of the tiles around the target that has the shortest path (no limit of time units, no dangers, no dodge check), a patrol with no charge and no reserve when there is no target or no weapon.
- The charge's readers and clear sites: `think` clears a target that is out after the counts and the reachable search and before the moves, the escape, patrol and ambush modes clear it, `EvaluateAiMode` reads it (combat at once while the attack is not a rethink, escape odds of 5 for a hostile unit, combat enforced), the walk's turn that reveals units does not stop a charging unit (the step's own stop does not read it, as the reference), and `ChargeFacing` (`UnitWalkBState::postPathProcedures`) makes the unit look at its target at the path's end, strike when `validMeleeRange` holds (the hit state goes behind the walk) and make no hiding turn. A target that has no place (carried, or off the map) is read as the position it lay at or (-1, -1, -1), as the reference reads `getPosition`: no tile holds it, so no strike is in range and the charge goes on. This reproduces the reference, so no guard is added to ADR 0042.
- `battle.ai-turn-unsupported` is narrowed. With no `AiDecider` set, `AiTurnRefusal` and the wave check refuse only a unit (or spawn unit, primed spawn item or wave unit) that could be brutal (`MayUseBrutalAi`: the rule's `isNotBrutal`/`isBrutal`, else the option for the side). A soldier has no rule, so only the side's option decides; a unit that is not known (a spawn unit's rule that is not named, a primed item's zombie) counts when any unit rule says `isBrutal`, which is conservative and agrees with the plan's note (the refusal may stop a turn the classic AI could play, and never lets a brutal unit through). `RunEndTurn` always runs the AI turn, with `BattleState.ClassicDecider` when none is set, so a running game plays civilians and non-brutal aliens with the classic AI. Two tests that refused a neutral AI unit now turn `BrutalCivilians` on. `MindControlMakesBrutalUnit` also refuses a side with a live unit holding a psi amp while a unit of another side could be brutal on it once mind controlled (a soldier by the option alone), because a converted unit recovers its time units and thinks in the same turn; `SpawningItemMayBringBrutalUnit` refuses a side an item in play (held, lying, primed or not) could give a brutal unit through its `spawnUnit` (the spawn faction of -1 is the thrower's, so it counts for any side): a grenade the aliens throw can spawn a neutral unit that acts in the neutral turn of the same run. With these two checks and the units, spawn units, primed items and waves already vetted, no unit that could be brutal joins an AI side during a run, so the brutal throw in `ClassicThink` is unreachable through `EndTurn` (it stays a guard for a caller that installs no refusal).

Tests: `BattleAiPsiTests` (20: the psi gates, targets, weights, odds, blast and power, the weapon comparison and the draw; the medikit's chances, delay, cost, loop and choice), `BattleAiClassicTests` (the Leeroy charge, run, strike, patrol gates, the cleared charge and the evaluation), `BattleAiTurnTests` (the walk's turn, the strike at the path's end, a target with no place, a Leeroy unit and a classic AI turn through `EndTurn`, the narrowed refusal, the refusal of a psi amp that could mind control a unit into a brutal one), `BattleEndTurnTests` (a spawn unit and a primed spawning item against the unit rules and the option; the audit's weight, halving and no-cost cases are in `BattleAiPsiTests`, the several-target and next-to-the-unit charges and the think's clear of a dead charge in `BattleAiClassicTests`). Test items that hold themselves as ammunition (a melee weapon) need `AmmoSlots[0] = Id`, and melee and psi weapons must be in a hand to be a unit's utility weapon.

## S21 — The brutal AI's reach and cover

Ported (`BattleAiReach.cs`; small edits in `BattleAi.cs`, `BattleAiAttacks.cs`, `BattleAiTurn.cs`, `BattleActions.cs`, `BattleUnitState.cs` and `RuntimeBattleEquipment.cs`). Each helper takes the AI's unit first (the reference's `_unit`), and the nodes of `BattlePathfinder.FindReachableNodes` where the reference reads `_allPathFindingNodes`:

- `getReachableBy` (`BattleState.ReachableBy`): the time units a unit would have left at each tile it can reach, from where it stands (an ally, or any unit when the AI cheats) or where the AI's side last saw it, with its time units or its maximum, air tiles kept unless asked to prune them (`pruneAirTiles` defaults to false, as the reference's; only `AIModule.cpp:3458` asks). The answer is kept on the unit (`BattleUnit.ReachablePositions`, `PositionOfUpdate`, `MaxTimeUnitsOfUpdate`, `RanOutOfTimeUnits`, never saved) and given again for the same start and kind whatever the unit's time units are by then, as the reference does; `forceRecalculation` asks again. The positions are a `SortedDictionary` ordered by X, Y, Z (`BattlePositionOrder`, the reference's `PositionComparator`), so a loop over them runs in the reference's order. A unit with no known tile, or one off the map, reaches nothing (ADR 0042).
- `getMaxTU` (`MaxTimeUnitsOf`: strength over carried weight, the left leg's wounds counted twice and the right's never, as the reference), `getEnergyRecovery` (`EnergyRecoveryOf(aiUnit, unit)`: the soldier's bonuses and the AI unit's own armor), `isCheatOnMovement` (`CheatsOnMovement`: the hostile side by the new `BattleOptions.AiCheatMode`, or the new unit rule flag `IsCheatOnMovement`) and `isAvoidMines` (`IsAvoidMines`: a brutal, non-Leeroy unit that has not changed sides, by the new `BattleOptions.AvoidMines` (on) or for X-COM).
- `getSmokeFearMap` (`SmokeFearMap`), `getClosestSpawnTileId` (`ClosestSpawnTile`), `getPositionsOnPathTo` (`PositionsOnPathTo`, with an index of the node list so a path costs its length, not the list's), `isAnyMovementPossible` (already there from S16, now `internal` and tested), `getTurnCostTowards` with its `from` overload (`TurnCostTowards`), `isEnemy` and `isAlly` (`IsAiEnemy` and `IsAiAlly` were there from branch 5: a mind controlled unit counts as its original side, which is what `ignoreSameOriginalFaction` adds for any other, so the argument has no effect and is not ported).
- `clearSight`, `quickLineOfFire` (the last-location, friend-of-target and flee modes, a large target's every tile), `isPositionVisibleToEnemy` (by the enemy's visible tiles or, in tile line of sight mode, by `hasTileSight` from each of its tiles), `getCoverValue` (`CoverValue`, with `TileEngine::isNextToDoor` as `IsNextToDoor`; the float arithmetic is the reference's, a quality of 0 to 4, the cheat and the peak over a raised tile) and `highestCoverInRange`.
- `tuCostToReachPosition` and `hasTileSight` with its cache were S16's; their other callers are S22 to S24's.
- Ruled out (ADR 0042): a tile off the map in `clearSight`, `quickLineOfFire` and `getReachableBy` (the reference reads a null tile) answers no sight, no line and no reach. `getCoverValue` with no enemy known divides by zero and gives a number that is not one for a wall's cover, as the reference; the port keeps it, so a caller must read it as the reference does.

- Left out, with the slice that owns it: `brutalThink`'s `enemyReachable`, `friendReachable` and `bestFriendReachable` maps (`AIModule.cpp:3351-3353`, filled at `:3369` and `:3458`) are filled in the target-selection loop, so they are S22's, built with `ReachableBy`; `BAM_RUN` for a brutal unit with `Options::strafe` (`:6588`, `:3330`) is S24's `wantToRun` (the port has no strafe option, so `IsAnyMovementPossible` keeps "the strafe option is off"); the units answering through `UsesBrutalAi` in the refusal (`MayUseBrutalAi(side, rule, soldier)` in `BattleTurnCommand.cs`) is S25's, with the refusals' retirement; the options `aiCheatMode` and `avoidMines` stay at their defaults in a running game (`CampaignBattles` builds `BattleOptions.Default`), and S25 wires them from the campaign's options with `brutalAI` and `brutalCivilians`.
- Helpers with no caller that matters in the reference: `getEnergyRecovery` is read only by a `traceAI` log line (`AIModule.cpp:3697`), and `getSmokeFearMap` (`:6645`) and `highestCoverInRange` (`:6567`) have none; they are ported as the plan asks, so S22 to S24 need not look for their call sites.
- Differences kept small: `ReachableBy` clears its `ranOutOfTimeUnits` flag on entry, where the reference only ever sets it (ADR 0042; with the reference's callers nothing reads the difference, and a caller that passes a flag it reuses must pass a fresh one, as `:3279` does); it gives out its cached dictionary where the reference copies it, so a caller that reads a position that may be missing (`getReachableBy(...)[peekPreserveCompromise]` at `:4412` reads 0) must use `GetValueOrDefault`, and none may change it; the node lists are snapshots where the reference's vectors point into pathfinder storage that a later search resets (`_altNodes`: `getReachableBy` at `:6622`, `targetNodes` at `:3718`, `:6177`, `:6436`), which S22 to S24 must keep in mind where the reference reads a list after another search; `PositionsOnPathTo` keeps an index per node list by the list's identity, so a list that changes between two calls must be a new one.

Tests: `BattleAiReachTests` (38: the maximum time units, the energy recovery, the cheat flag and mine avoidance, the sides (an alien X-COM controls too), the reach with its cache, from the last seen tile, pruning and the time unit shortage, the smoke map, the spawn tile, the path positions and the node index, boxed-in movement, the turn cost from another tile, clear sight, the line of fire with its modes and a large target (each of its four tiles, and the search ending at a tile off the map), tiles visible to an enemy (an ally's and an out enemy's tiles do not count, a large AI unit's and a large enemy's tiles do), doors (each place a door can be, a UFO door in the tile's own west wall included), cover with its qualities, a wall that stops sight and one that only blocks a blast at the qualities of 3 and 4, an enemy that lies due north or north west (the wrap from direction 7 to 0 and back) with an out enemy and an ally that must not count, the peak and the best cover in range). `HeavyBarrier` is an object that stops walking, sight and light by 10.

## S22 — The brutal AI's turn order and attacks in place

Ported (`BattleAiBrutal.cs`, `BattleAiBrutalThink.cs`; `BattleAiScore.cs` is now the whole of `brutalScoreFiringMode`, with small edits in `BattleAi.cs` and `BattleAiClassic.cs`). Each helper takes the AI's unit first (the reference's `_unit`) and its `ClassicAiMemory` (the module's fields; the brutal think keeps its own in the same class) where the reference reads one:

- `brutalThink` from its start to the end of its target-selection loop and the clearing of the charge (`BattleState.BrutalThinkOpening`, `AIModule.cpp:3179-3487`): the shared start of `think` (`BeginThink` and `ReadThinkWeapon`, split out of `ClassicThink`, which keeps its order), then the waiting for team mates. A unit in a doorway (`IsNextToDoor`) never waits; a team mate in a doorway always moves first; otherwise the unit waits for the mate that reaches more tiles (when the think did not run out of time units) or, when both ran out, for the one nearer the armed enemies (0 for a mate that sees one). A wait sets `Wait`, takes one off the action's number and `NextUnitToSelect`, and is the whole answer (`true`, no scan). Else it fills a `BrutalThinkScan`: pure melee (and the melee weapon as the attack's), contact, the turret case (`!AllowsMoving` or no energy: `immobile`, `AllowedToCheckAttack`), the enemies' and friends' reach maps (`enemyReachable`, `friendReachable`, `bestFriendReachable`, by `ReachableBy` with the pathfinder ignoring friends), `damagePotentialFromCurrentPosition`, `visibleToEnemy` and where from, `immobileEnemies`, `enemyFarAwayFromStart`, `unitToWalkTo` with `shortestWalkingPath` (the cost of the way to where the enemy is or was last seen plus the turns since it was seen times the unit's maximum time units), the furthest position the enemy could reach, and it clears the charge. An enemy no tile is known of is put on the closest free start point or skipped; an enemy last seen where nobody now sees it (the tile explored this turn and clear of smoke, or one of the unit's side within view of it) has its last tile moved by `getNewTileIDToLookForEnemy` (`NewTileIdToLookForEnemy`) and its blind shot tile cleared, or is skipped when there is none. `MaxExtenderRangeWith`, `ClosestPositionEnemyCouldReach` come with it.
- `brutalValidTarget` (`BrutalValidTarget`: the AI's cheat mode below 0 asks the unit's own sight, a move's or a psi attack's target the side's; 2 and over any enemy), `projectileMayHarmFriends`, `inRangeOfAnyFriend` (with `maxExtenderRangeWith`, the main hand weapon's range with the extender option off), `grenadeRiddingUrgency` and `brutalExplosiveEfficacy`'s `validOnly`.
- `brutalScoreFiringMode` whole (`BrutalScoreFiringMode(unit, memory, type, weapon, actionTarget, target, checkLineOfFire, reactionCheck)`): the throw of the grenade from the belt (only while the memory says the unit holds one, not at a target in a danger zone, with the item's move cost to the left hand (`GrenadeToHandMoveCost`: the slot's cost, the item's move cost percentage, as `getMoveToCost`) and priming cost and the explosion's worth times the urgency), the non-throw weapons, the blind form (the distance to the tile last spotted for a blind shot, the clear sight and the quick line of fire instead of the line of fire) and the AI's damage of at least 0, where a reaction has at least 1. `ReactionScore` (branch 5) now calls it, so the reaction fire tests pin the shared part.
- `brutalExtendedFireModeChoice` (`BrutalExtendedFireModeChoice`: the aimed, auto, snap, throw and hit costs it can pay, the best score above the previous one), `brutalSelectSpottedUnitForSniper` (`BrutalSelectSpottedUnitForSniper`: every valid target with every weapon, the way out of sight added to the costs) and `damagePotential` (`DamagePotential`: the best use of each weapon, capped at the target's health with a tenth of the overkill, plus the uses left over, a throw once).
- Ruled out or kept (ADR 0042): the blind form's clear sight goes to the tile (0, 0, 0), as the reference's default-constructed position; a blind throw with no blind shot tile known scores 0 (the reference faults); the throw's cost grows in the sniper loop; `damagePotential` drops the pellets for the modes with a shots setting; `_tuWhenChecking` is the time units of the first think.
- Left out, with the slice that owns it: the rest of `brutalThink` (`AIModule.cpp:3485` on: `weaponRange`, `sweepMode`, `_attackAction.type = BA_RETHINK`, `_psiAction.type = BA_NONE`, phase 1 with the psi and blaster attacks from the current tile, the sniper and grenade calls, the movement) is S23's and S24's, so `BrutalThinkOpening` is not yet a decider: it returns the scan and never an attack; `ClassicThink` still throws for a brutal unit and `AiTurnRefusal` still refuses any unit that could be brutal while no decider is set (S25 retires both). `brutalBlaster`, `brutalGrenadeAction`, `brutalPsiAction` and `blindFire` are S23's (`damagePotential`, `grenadeRiddingUrgency` and the score are theirs to call).

Tests: `BattleAiBrutalTests` (43, the ten of the audit's second round added: a melee hit that skips the melee range check when the line of fire is not checked, the armor-only damage's third, the throw's worth times the urgency to be rid of a primed grenade (a mate in the unit's own blast), the ammunition's blast in the damage potential, the melee mode's reach from the position and its dodge, the overkill's tenth and the leftover uses, a tile checked by a unit of the unit's side, the ally view check with the smoke and the dark view cap, an unseen unit of the target's side on a checked tile, and the pure melee unit by a special weapon or a main hand blade; 33 before, the six of the audit's first round added: air tiles kept in the reach maps, a mate of another side not waited for, the break-of-sight costs forgotten when the time units changed with the contact and the start of the visible-from position, the throw's cost from the item's move cost percentage, the damage potential's ammunition reading and its pellets quirk, a throw's under armor; 27 before: the valid target by cheat mode, the extended range and the friends in range, a projectile and a friend on its line, the urgency to be rid of a primed grenade, the blast's worth for valid targets only, the score of each mode and of the reaction form, the out-of-range and blind forms with the quirk of the clear sight, the throw, the fire mode choice, the sniper selection with the way out of sight and the throw's growing cost, the damage potential with a throw, the closest position an enemy could reach, the new tile to look for an enemy, the waiting by reach, by distance and by doorway, the scan of the enemy to walk to and the reach maps, an unknown enemy put on a start point, a moved or skipped enemy, the turret, the enemy that sees the unit, immobile and panicked enemies, a start point in reach and a civilian, and the classic AI's refusal of a brutal unit).

## S23 — The brutal AI's weapons and first phase

Ported (`BattleAiBrutalAttack.cs`; small edits in `BattlePathfinding.cs`, `BattleActions.cs`, `BattleAiBrutalThink.cs`). Each helper takes the AI's unit first and its `ClassicAiMemory`:

- `brutalThink`'s set up and first phase (`BattleState.BrutalThinkAttackFromHere`, `AIModule.cpp:3486-3563`): `weaponRange` (`MaxExtenderRangeWith`) and `sweepMode` (a Leeroy Jenkins or a turret) go to the scan, the attack is a rethink and the psi action none, a unit with all its time units notes where the turn started and loses the permission to check its attacks when it has no damage to do from here (a turret keeps it). A unit with the permission, a blaster, a psi amp or a pure melee weapon tries `brutalPsiAction` (a psi attack is the action: type, target, weapon, the number counted down), `brutalBlaster`, then with the permission the sniper's choice and the grenade; the first attack that is not a rethink fills the action (a throw of an unprimed grenade pays the priming and the move to the hand and fuses it, a launch copies its waypoints, an aimed or auto shot kneels when the armor allows it, the unit is not floating and the time units cover the kneel, the shot and, when a way out of sight is set, that and the kneel up). Else the permission is spent and S24 carries on (`false`).
- `brutalPsiAction` (`BrutalPsiAction`): with a psi amp and the time units for one of its three actions (the way out of sight added), the best score over the valid targets (the psi mode) of size 1, armed when neutral, in sight when the amp asks, in range, not panicking or berserk: the attack's calculation capped at 55 and scaled to 1, a panic's times min(morale, 110 less bravery) over 100, none for a unit that cannot be mind controlled or panicked. Sets the aggro target and the psi action.
- `brutalBlaster` (`BrutalBlaster`) with `requiredWayPointCount` (`RequiredWayPointCount`): the special firearm with waypoints counts as the blaster; the first valid target (the move mode) whose tile a missile path (`FindReachableNodes` with a missile target: a flyer's steps, the whole map) reaches in no more waypoints than the weapon holds and whose blast is worth something is the aggro target; with the AI's cheat mode 0 or over a tile where an enemy was seen within a turn is a blind target when the blast is worth nothing less. The waypoints are the corners of the path (every node for an unlimited launcher, lifted over an object with an open floorless tile above), the target last when there is room; too many make a rethink, and a blind launch forgets the tile. The unit's list of nodes is brought up to date after each search (`ApplyLaterSearch`).
- `brutalGrenadeAction` (`BrutalGrenadeAction`): around each valid target (the move mode) not already thrown at, the tile on its level within the blast's radius that the unit can pay (with the take of 4 and the priming, and the turn) and whose arc reaches, of the best explosive efficacy (valid targets only); with the AI's cheat mode above 0, nothing found and a primed grenade to be rid of, the farthest tile an enemy was seen on within a turn. `blindFire`, `grenadeThrowAction` and `tryToPickUpGrenade` are ported (`BlindFire`, `GrenadeThrowAction`, `TryToPickUpGrenade`); the reference never calls the first, and S24 calls the others.
- Ruled out or kept (ADR 0042): a launch aborted for a start point is a rethink (the reference returns with a launch and no waypoints); a launch at the unit's own tile is no difference (the target is still pushed, so the list is not empty); a launcher with no ammunition has no target; `tryToPickUpGrenade` walks a copy; `isEnemy`'s second argument changes nothing, so `IsAiEnemy` has none; `BattleOptions.IgnoreDelay` is the reference's option (on).
- Left out, with the slice that owns it: `brutalThink` from `AIModule.cpp:3563` (the unit to walk to's line of fire, the turn to the enemy, the turret's end of turn, the second phase, the walk) is S24's; `BrutalThinkOpening` and `BrutalThinkAttackFromHere` are not yet a decider (`ClassicThink` still throws for a brutal unit, and `AiTurnRefusal` still refuses any unit that could be brutal until S25).

Tests: `BattleAiBrutalAttackTests` (38; the ten of the audit added: the special firearm as the blaster (set, kept when a gun was chosen, skipped with no waypoints), the unlimited launcher's lift over an object (not under an object or a floor, not for a limited launcher), a way that loses tile sight of the last waypoint (an object that stops sight and that a missile crosses, `Haze`), a way that changes level in its direction, the node list brought up to date by the blaster's searches, the first target of the blaster's loop, the blind launch's efficacy of 0 and its loss, the grenade at a group and not on the unit's own blast, the phase's grenade call (the way out of sight's cost only the sniper adds) and the blind throw's farthest tile and its skip of a loss. A blaster launch whose waypoint count is above the weapon's after the path is walked (`AIModule.cpp:5771`) cannot happen: the loop adds one waypoint per corner that `requiredWayPointCount` counts and one for the target when there is room, so the list is never longer than the count the target was accepted with, and the branch is kept as the reference has it. 28 before: the psi action's best score, a tie, a panic's scaling, no time units, the way out of sight's time units and energy, the targets and the units that cannot be panicked or controlled; a turret's attack from its tile with the number and the kneel, the kneel's time units and the way out's, the permission and the start of the turn, a psi amp's attack in the phase, a grenade thrown and primed, a launch with its waypoints; a blaster in the open, round a wall and with too few waypoints, the waypoint count, the launch's time units and an empty launcher, a friend in the blast, blind launches, the start point option, an unlimited launcher, the node list brought up to date and the missile search's flight; the grenade at the target's tile, away from a friend, with too few time units, a danger zone, no grenade or an unseen target, and the blind throw; blind fire, the throw action and the pick up). The search's `missileTarget` has its test there too.

## S24 — The brutal AI's movement

Ported (`BattleAiBrutalMoveThink.cs` and `BattleAiBrutalMove.cs`; `BattleSight.VisibleFrom.cs`; small edits in `BattleAi.cs`, `BattleProjectile.cs`, `BattleActions.cs`, `RuntimeItemCombat.cs` and `RuntimeBattleEquipment.cs`):

- `brutalThink` from `AIModule.cpp:3563` to its end (`BattleState.BrutalThinkMove(unit, action, scan)`), and the whole think as `BattleState.BrutalThink(unit, action)` (the opening, phase 1, the movement; not yet the decider of a running game). The line of fire of the unit to walk to from here; the turn towards the enemy that sees the unit when the unit sees none and does not cheat; a turret that has spent nothing ends its turn; the priming of a grenade (`Options::allowPreprime`, new `BattleOptions.AllowPreprime`, on) at once when no enemy can reach and see the tile (the reference's prime at the end, for a unit that "wants to prime", never runs: `wantToPrime` is set only when `saveDistance` is false and the end asks for it; the port keeps the branch); `improveItemization` when the tile is safe. Then every node of the think's search that the unit can pay (the search from the tile the unit's path to the enemy reaches has an `alternateStart`: the reference fills the pathfinder's other node array for it, so the think's nodes keep the costs and links from the unit; `ApplyLaterSearch` is not called) is scored: the attack (the damage the unit could do from there with what is left, from the tile's line of fire or an arc, the special door case, the reactions that watch the way), the direct and the indirect peek (`visibleTilesFrom`), great, good and okay cover by the enemies' reach (a tile in a doorway or next to a primed item is worth less, a lift and a corpse in sight cost), a pick-up bonus, the fallback; and the choice (the best attack the unit can pay or the best attack when no great cover is better, a direct peek, a sweeping unit's fallback, the peek that keeps time units when no friend reaches the tile better, cover, the fallback), the walk (`FurthestToGoTowards`; the time units it can pay) or the stay (a rethink when phase 1 did not check an attack, else the number is counted down and the action is none), the facing (the nearest enemy in sight from the end of the walk, else along the path to the enemy, else the peek's direction), and the end of the turn.
- `FurthestToGoTowards` (the plain mode), `ClosestToGoTowards` (with the peak mode), `IsPathSafeForProxies` (`isPathToPositionSave`: the mines of a unit that avoids them, a primed item with a random damage that is not hidden on the minimap, within a tile of the step and not stopped by the blockage, that would take half the health; a step without tile sight to the one before it makes the path safe again), `CorpseTiles`, `WantToRun` (never: `strafe` is off), `ScoreVisibleTiles`, `VisibleTilesFrom` (`BattleSight.VisibleTilesFrom`, with the performance option's cut), `ImproveItemization`, `ValidateArcingShot` from a tile (`FindArc`'s origin tile), `RuntimeItemCombat.HiddenOnMinimap`.
- Ruled out or kept (ADR 0042): an unarmed unit's weapon is worth 0, a target outside the map is not approached, the scored tiles are walked in the order the nodes were scored, a missing position read from the unit's reach map is added with 0 as `operator[]` does. `getPeakPosition` and `IsEnemyExposedEnough` have no caller in the reference's `brutalThink` and are not ported; the `strafe` option (so `BAM_RUN`) and `battleRealisticAccuracy` (the exposure of a line of fire) are off.
- Left out, with the slice that owns it: the decider of a running game (`ClassicThink` still throws for a brutal unit, `AiTurnRefusal` still refuses any unit that could be brutal while no decider is set, `getUnitPower` and `isArmed`: S25).

Tests: `BattleAiBrutalMoveTests` (11: the furthest node by time units, the kneel and the target on another level, the closest node and the peak mode, the path past a primed explosive (hurting, far, not avoided, a sturdy unit; hidden on the minimap, a random damage of none), the corpse tiles and the visible tiles and their score, the pick-up of what lies under the unit, the turret's end of turn, the turn towards the enemy that sees the unit, the priming out of sight, the sweeping unit's fallback and its end of turn) and `BattleAiBrutalMoveScoreTests` (38; 21 of the first audit pass and 17 that close what it left open, below; the audit's findings: the walk to the cheapest tile with a line of fire past a wall's gap with the think's nodes left as the unit's own search made them, the peek at the gap, a link that leaves the list, great cover and its end of turn, great cover next to a door against the same in contact, good cover next to a door, no valid cover for a short-range weapon, the special door case (the 8 time units that add up, the attack dismissed for the way back it cannot pay, the clear of the line-of-sight cost, the turn in place), the direct peek, the stay (a rethink or the number counted down), a prime that cannot be paid, a dangerous tile and a dangerous own tile, an own side's body and a roof, ally cuddling by the reference's formula, the performance option's cover and view cut, `ValidateArcingShot` from a tile, `ImproveItemization`'s better item and its ammunition, the facing along the path).
  The 17 that close the audit's open scenarios (S24-M3 to M10), each checked to fail when the line it pins is changed: `discoverThreat` for a unit of 2 by 2 tiles (a tile is no cover when any of the four tiles of its body sees the enemy's reach; the same ground for a unit of one tile), the tie-breaker's sign (out of range the nearer tile, in range the farther), the pick-up bonus under cover (kept where no reach sees the tile, none under a threat, none for an item no better than the weapon), okay cover that ends the turn (a door beside the only valid cover), great cover that does not end the turn of a unit that wants to prime, the peek that keeps time units (the normalized tiles times the normalized time units left picks the dearer tile over the cheaper, the facing is the best view's direction and not the way to the enemy, a friend with as much reach as the unit does not take the peek and one with one more does, a position the unit's reach lacks is added to it with 0), the door step in `IsPathSafeForProxies` (a wall between two steps makes the path safe again for the mines past it and not for those on the unit's side) and the blast stopped by a wall of as much block as its power, the performance option's air tile over air (not scored) and its indirect peek scored by the path the tile sees, the mind-controlled ×10, its start-point rules (a dangerous start point of the unit's own side is no draw, a start point is a tenth) and the sweep, the corpse in sight and the lift (each halves), the melee-range avoidance (the direct peek's tenth and the attack's half), the cross-vision cap (two tiles of the path capped, one not, in contact one is enough), `enemyHasHighGround` (a lift on the way to an enemy a level up takes the peeks away) and the exact facing along the path (the first step out of a dead end).
  How these are built, for the next test: `Only` walls every ground tile but the listed ones (a wall stops walking and a line of fire, not tile sight), `Prepared` and `Move` run the opening and phase 1 and then the movement with the scan edited (`EnemyReachable`, `BestFriendReachable`, `Contact`) and the node list given by hand (`Node`), `Sees` asks tile sight afresh, `Relit` rebuilds the light cache after a part is put (tile sight reads it: a part put on a tile counts only then; `HazeAt` does it). A haze stops a line that leaves its tile, not one that enters it, and a wall (or any object that blocks under 10 light) on the tile after it lets the line through again, so a haze that must hide something is not put against a wall. `PositionsOnPathTo` needs a node at the target's tile: an enemy known where its own tile is a node has a path, one standing on a tile no node holds has none (the lift and the path's visible tiles read it).
  Still not pinned: the melee-range avoidance's tenth of `indirectPeakScore` (it shares the branch with the two that are; the score is read only through `peakDirection`, which a peek that keeps time units overwrites); the cross-vision count's checks of the enemy's reaction score, view distance and weapon range (each skips the enemy; the test's enemy passes all three); the special door case's `highestDamage = 1` and the 8 time units taken from the remaining ones are pinned by the earlier tests (S24-M6), not again here.

## S25 — The brutal AI as the decider

Ported (small edits in `BattleAiTurn.cs`, `BattleSelection.cs`, `BattleAiBrutalThink.cs`, `BattleTurnCommand.cs`, `BattleReinforcements.cs` and `BattleReasons.cs`):

- `BattleState.Think` (`BattleUnit::think`'s call of `AIModule::think`): with no `AiDecider` installed (a test's), a unit that uses the brutal AI (`UsesBrutalAi`) thinks with `BrutalThink` (the opening, phase 1, the movement) and the others with the classic decider. `ClassicThink` still throws for a brutal unit, as a guard.
- Both interim refusals are retired: `battle.ai-turn-unsupported` (`AiTurnRefusal`, `SpawningItemMayBringBrutalUnit`, `MindControlMakesBrutalUnit`, `MayUseBrutalAi`, `PrimedSpawnItem` and the wave check with `ReinforcementWaveBringsUnits` are deleted, and the reason with them) and `battle.human-side-ai-units-unsupported` (`HumanSideAiRefusal`). `EndTurnRefusal` keeps what is not the AI's: `TurnEndRefusal`, the wave's `ReinforcementsRefusal` and the recovery scripts of each later side. A spawn or a zombie made at the turn's end, a wave's units and a mind-controlled unit that becomes brutal on its new side all think in their turn.
- The AI-controlled units of a hostile or neutral side a human plays (`RunEndTurn` after `HandlePanics`, `RunAiUnitsOfHumanSide`; ADR 0042): the AI turn runs with `AiUnitsOnly` set, so `AiThinksFor(unit)` (the unit's controller is the AI) filters `SelectPlayerUnit`, the brutal opening's wait for a team mate, a `Wait`'s stale `NextUnitToSelect` and `ReactivateBrutalAllies` (each pinned: `BattleAiBrutalTests.OnAHumanPlayedSideTheBrutalAiNeitherWaitsForNorReactivatesAUnitAPlayerControls`, `BattleAiTurnTests.AWaitOnAHumanPlayedSideNeverSelectsOrThinksForAUnitAPlayerControls`, and the end-to-end `BattleEndTurnTests`); the turn does not end, and the selection afterwards is the earlier one when it is still a live unit a human controls, else the side's first such unit (the side change and the panics can select an AI unit and the run can kill it). A unit X-COM holds by mind control is X-COM's and is not thought for. A side whose slot units are all out (`IsHumanSide` skips units that are out) is played by the AI whole, and `RunEndTurn` re-checks `IsHumanSide` after the run (the last slot unit may fall during it) and ends the turn when it no longer holds: nobody could send that side's `EndTurn`. This follows X-COM's `autoCombat` turn in the reference (`BattlescapeGame.cpp:230`, `:259-264`) but runs every AI unit before the human acts and does not end the turn when none is left (ADR 0042).
- `isArmed` and `getUnitPower` are not ported: the reference defines them (`AIModule.cpp:6355`, `:6835`) and has no caller (`getUnitPower` is `getMaxTU`, which `MaxTimeUnitsOf` is). `getNewTileIDToLookForEnemy`, `improveItemization`, `getCorpseTiles` and `getItemPickUpScore` were ported with S16, S22 and S24.
- X-COM's side under `autoCombat` (the units `BattleSight.IsAiControlled` calls AI-controlled) is not run by `EndTurn` (it stops at X-COM's turn as before); no refusal covers it, as it never did. It is unreachable in a running game: `CampaignBattles.cs:54-56` builds `BattleOptions.Default`, so `BattlePathingOptions.AutoCombat` is false outside tests. The plan lists `autoCombat` among the options "not ported while their options are off" and no slice owns it; a host that ever exposes the option needs a refusal or the X-COM AI run first.

Tests: `BattleAiTurnTests` (the brutal AI plays the turn with no decision, the option and the unit's rules choose the classic or the brutal AI, a mind controlling alien, and `EndTurnPlaysAFullAiTurnOfAGeneratedBattle...`: a generated landing battle over a first turn and three more with a node list recorded per alien by the brutal think and at least one alien spending time units; it does not assert what they chose), `BattleEndTurnTests` (also: a human-played side whose slot units are all out, before the turn or during the AI run, is played by the AI whole; the selection afterwards is a live unit a player controls; `BattleAiBrutalTests` and `BattleAiTurnTests` pin the wait, the next unit and the reactivation filters; `BattleReinforcementTests.AGroupIsReadOnlyWhenItsBaseQuantityOrAnExtraIsAboveZero` pins `HasQuantity` with an invalid group; the converted soldier that becomes brutal after a mind control is not asserted, only that no refusal blocks it) (the former refusals now play the turn: a live, an unconscious or a spawn unit, a primed item, the neutral side with brutal civilians; a hostile side a human plays whose AI unit alone thinks and whose human unit and selection are left alone, a unit X-COM holds not thinking) and `BattleReinforcementTests` (a wave's units on a side the AI plays, civilians with and without the option, a wave's and a stray AI unit on a side a human plays thinking and the human's alien not).

## S26 — The battlescape client, the turn

Ported (the reference: `BattlescapeState::btnEndTurnClick`, `btnZeroTUsClick`, `btnNextStopLClick`, `NextTurnState`, `BattlescapeGame::requestEndTurn` and `handlePanickingUnit`'s infobox):

- Rules: `ClearTimeUnits(UnitId)` (a live unit of the side on turn, as the selection commands; `BattleState.ClearTimeUnitsOf` sets its time units to 0) with the own-side event `TimeUnitsCleared`; `EnvironmentalConditionApplied(Faction, Message, Color)` (raised by `ApplyEnvironmentalCondition` when it hurt someone, the reference's `showMessage`; `RuntimeEnviroCondition` carries the rule's `message` and `color`; a unit-less event, so every viewer gets it); `NextTurnScreenPushed(Turn, Side)` (raised by `RunEndTurn` where `BattlescapeGame::endTurn` pushes `NextTurnState`: at every side's start but the neutral side's, which it follows only when the battle is complete, and never when the end check finished the battle before it; the conditions, reinforcements and panics come after it, the terrain explosions and deaths of the previous turn's end before it); `BugHuntModeActive` (X-COM's turn start with the mode on, `bugHuntMessage`); `ReinforcementsArrived.HasBriefing` (a wave that deployed has `briefing.title`; `RuntimeReinforcementWave.HasBriefing`); `UnitPanicked.UnitType` and `Gender` (for the infobox's name and gendered string); `BattleState.TurnLimit` and `ChronoTrigger` have an internal setter (tests).
- Client (`src/Oxce.Engine/Battlescape`): the end turn key (`e`, Backspace) and button (left click) send `EndTurn` through `BattleViewModel.EndTurn` (an aim ends, the selection is the rules' again; the reference's button asks for no fatal wounds confirmation, `requestEndTurn(false)`, so `ConfirmEndMissionState` has no caller here); the zero time units key (`z`, Delete) and button (right click, as `btnZeroTUs`) send `ClearTimeUnits`; the deselect key (backslash, `keyBattleDeselectUnit`) is "next and stop" by list order (`btnNextStopLClick`, the default of `oxceSwapDontReselectActions`; the plan's `btnNextStopMClick` is the by-distance form, which `Shift`+`k` already sends); Esc, which was refused as the deselect key, is the options menu's (`BattlescapeClient.OptionsCode`, Phase 8).
- `BattleTurnPlan.From(events, localize)` cuts the events of one end turn run at each `NextTurnScreenPushed` into steps: the frames of what came before a screen (the side's own turn end, and the blasts and deaths after the side change), then per screen a `BattleTurnNotice` (turn, side, the environmental lines, the reinforcement alert, the briefing button) and the frames of what happened after it. The rules raise the marker only where the reference pushes `NextTurnState`, so the neutral side's screen and the screen of a battle the end check finished first need no rule in the client. `BattleNextTurnScreen` is `NextTurnState` (alert, `STR_OPENXCOM`, `STR_TURN` with `/limit` in the warning colour within three turns of it, `STR_SIDE`, `STR_PRESS_BUTTON_TO_CONTINUE`, the messages each in its rule's palette colour (`PaletteColors`, drawn with `DrawTextShifted`), the `STR_TELL_ME_MORE` button of a wave with a briefing, which refuses with `ReinforcementBriefingCode` and does not close the screen; a key or a press closes it, a release or a key repeat does not). `BattlescapeClient.StartTurn` plays the steps in order, each notice's frames after its screen closes (`Revealed`, which also opens the viewer's own turn: selection and camera, before the panics), and at the end opens X-COM's turn when no screen did; the client holds keys and clicks while the run plays (`allowButtons`), apart from a press that ends a replay. `BattleReplay` has a frame for `UnitPanicked`: the infobox's gendered `STR_HAS_PANICKED_MALE/FEMALE` or `STR_HAS_GONE_BERSERK_...` string with the alien's localized type (a soldier's name is the campaign's: the line names it `Unit <id>`, Phase 8's unit screens) at `{0}`, and the camera centres on the unit when the frame plays. `BugHuntModeActive` sets `BattlescapeClient.BugHuntMessage` (`STR_BUG_HUNT_ACTIVATED`, drawn top left).
- The AI turns' replay reads the sender's filtered result (the session filters it for the viewer, so a seen alien's steps are frames and an unseen one's are not there) and, for turns other players ended, `BattleSessionFeed` (an `ISessionClient`: it keeps the batches that carry no command, `Take` hands them over; `BattleUiContext.Feed`, `CampaignUiSession.BattleFeed`, attached in `CampaignSdlCommand` and read by `GeoscapeClient`).
- The autosave a run asks for (`CampaignSaveRequested` in the result) calls `BattleUiContext.AutosaveRequested`, which `GeoscapeClient` points at the same save request as turn 1's; only the client that ended the turn asks (a run heard from the feed does not), and it asks before the screens, where the reference saves when X-COM's screen closes (the saved state is the same, the rules ran the whole run; ADR 0042). A `BattleOutcomePending` in the run is kept as `BattlescapeClient.Outcome` and shown in the panel with `OutcomeCode` (branch 7's refusal, which the rules' gate gives to every later command). A feed batch that holds no screen for the viewer's side (a partner's walk) moves neither the selection nor the camera.
- `IBattlePlayerQueries.Refusal`: `GeoscapeClient.PollBattle` makes it the status while a battle exists and no screen opens (a player with no unit).
- Retired: `battle.end-turn-unsupported`, `battle.zero-time-units-unsupported` (the `LaterButtons` rows) and `battle.deselect-unsupported` (`DeselectCode`).

Left out, with the owner: the sounds and the soldier's name of the panic infobox (a soldier is `Unit <id>`; Phase 8's unit screens), the hidden movement background and the tooltip handling of `NextTurnState`, the toggle of the touch buttons around the turn and the interface colour of the turn limit warning (Phase 8, the themed screens), the wave briefing screen behind "tell me more" (Phase 8, `BriefingState`; the button refuses with `battle.reinforcement-briefing-unsupported`), the `autoCombat` X-COM AI (see S25); the human-played neutral slot's notice and the autosave's order against the screens are ADR 0042's decisions (S26 paragraph); `skipNextTurnScreen`, `noAlienPanicMessages` and `oxceSwapDontReselectActions` are off by the plan's "User options at their defaults".

Audit (S26): the findings are closed by the changes above. A run's screens follow the rules' `NextTurnScreenPushed` (a battle the end check finished first has none, the blasts after a side change come before the screen), the panic infobox is localized with the alien's name and the camera, the bug hunt message and the wave briefing button exist, the colours are drawn, the client holds input while the run plays, the feed's batches do not ask for saves or move the selection, `Refusal` is the geoscape status, and the host wiring and the rules' conditions are tested.

Tests: `BattleClientTurnTests` (the end turn key through a session runs the aliens' turn with both screens and the seen alien's three steps as frames, an unseen alien's walk in no frame, the localized panic frames and the camera on the panicking unit, `BattleTurnPlan`'s cut by the screen marker with the neutral and finished-battle cases, the screen's lines with the limit, the colours drawn as pixels and the warning, the alert, an empty message and its closing inputs, the briefing button, the panel button's left and right clicks, a refused end turn, the autosave reaching the host, the outcome kept and shown with the later commands' refusal from the client's own key, a turn limit and a destroyed objective with no screen, the zero time units key, right click and Delete with the command's refusals, the silent no-op with nothing selected, the deselect key told apart from the by-distance form, input held between the steps of a run, the aliens' condition on their screen in its colour with the bug hunt message, and turns another player ended replayed from the feed without a save request, a selection or a camera move), `GeoscapeBattleHostTests` (the host's autosave request and feed, and the refusal as the status), `BattleEndTurnTests` (the environmental line only when someone was hurt, the hostile and neutral lines, the screen marker's order and absence, bug hunt) and `BattleReinforcementTests` (the alert's briefing flag).

## Next

1. S27 (battlescape client, the rest; the plan's S27 row): the psi, medikit, scanner, mind probe and skill targeting and screens, `battle.psi-unsupported (... S27)`, `battle.item-use-unsupported (... S27)` and `battle.skills-unsupported` in the client. S26 is audited and its findings are closed; the driver verifies and commits it first. Left open by it: the `CampaignSdlCommand` attach of the feed (App) has no test (the geoscape side is tested through `GeoscapeBattleHostTests`); a second player's turn replay is tested with scripted batches, not with two live clients.
   What S26 leaves to build on: `BattleTurnPlan` (cut by `NextTurnScreenPushed`), `BattleTurnNotice`, `BattleNextTurnScreen` (`PaletteColors`, `TurnLineWarning`, the briefing button), `BattleSessionFeed` (its own file), `BattleViewModel.EndTurn` and `ClearTimeUnits`, `BattlescapeClient.StartTurn`, `Outcome`, `BugHuntMessage` and `TurnPlaying` (the client holds input while it is true); `BattleClientTurnTests`' `Attached` (a session, a feed, the client for the local player and an optional localizer), `Walker`, `Alive`, `AssertNotice`, `ThreeSoldiers`; `BattleEndTurnTests.WithEnviro` and `EnviroOf` (internal); the rules' `ClearTimeUnits`, `TimeUnitsCleared`, `EnvironmentalConditionApplied`, `NextTurnScreenPushed` and `BugHuntModeActive`. The open refusals of the branch are unchanged (`battle.outcome-unsupported`, branch 7; `battle.turn-recovery-script-unsupported` and `battle.visibility-script-binding-unsupported`, branch 8). The client's own later buttons are `LaterButtons` (psi, skills, abort, stats, options, minimap).
   S25's audit is done and its findings are closed (one Low is left open: a scripted mind control after which the converted soldier runs `BrutalThink` is not asserted). What S25 leaves to build on: `BattleState.Think`'s dispatch, `RunAiUnitsOfHumanSide`, `AiThinksFor` and `AiUnitsOnly` (internal, so tests can set it); `BattleAiTurnTests.EndTurnPlaysAFullAiTurnOfAGeneratedBattle...` is the pattern for a generated battle (`BattleStartTests.Requested`, `Started`, `Battle`, then `BeginBriefing`, `ConfirmBriefing`, `StartFirstTurn`); `BattleEndTurnTests`' `Idle` and `Stray`, `BattleReinforcementTests`' `RecordingAi` record who thinks. The open refusals of this branch are `battle.outcome-unsupported` (branch 7), `battle.turn-recovery-script-unsupported` and `battle.visibility-script-binding-unsupported` (branch 8); none is the AI's.
   What S24 leaves to build on: `BattleState.BrutalThink` (the three steps in order), `BrutalThinkMove`, `FurthestToGoTowards`, `ClosestToGoTowards`, `IsPathSafeForProxies`, `CorpseTiles`, `VisibleTilesFrom`, `ScoreVisibleTiles`, `ImproveItemization`, `BattleOptions.AllowPreprime`, `ValidateArcingShot(action, originTile)`; `BattleAiBrutalMoveScoreTests`' `Think`, `Soldier` (the soldier's time units, stat and current), `Explored`, `HazeAt`, `Relit`, `Only`, `Prepared`, `Move`, `Node` and `Sees` are `private static`; `BattleAiBrutalAttackTests`' `Wall` and `Lying` are `internal`. A haze (`Haze`) stops tile sight but not a line of fire or walking; only a solid wall stops a line of fire.
   Warning: `ClassicAiMemory.AllPathFindingNodes` is a snapshot of the think's search that `ApplyLaterSearch` (S23) brings up to date after each later search (the nodes a later search visits take its costs and links, the list's order stays: the reference's pointers into `Pathfinding::_nodes`); a search with an `alternateStart` (`AIModule.cpp:3718` and `:4566`, `getReachableBy` at `:6622`, `:6177`, `:6436`) fills `_altNodes` and does not touch the list, so `BrutalThinkMove` does not call it for the search from the tile towards the enemy. A later search with no `alternateStart` (`:6590` `isAnyMovementPossible`, and any other) must do the same before later readers; `NodeIndex` keeps its index by the list's identity, so a rebuilt list is a new list.
   What S23 leaves to build on (`BattleAiBrutalAttack.cs`): `BrutalThinkAttackFromHere(unit, action, scan)` (the set up of `weaponRange` and `sweepMode`, now `BrutalThinkScan.WeaponRange` and `SweepMode`, the clear of `_psiAction`, the start of the turn's note and the permission to check attacks, then phase 1: true when it filled the action, else the permission is spent and S24 carries on), `BrutalPsiAction`, `BrutalBlaster` (the missile searches by `BattlePathfinder.FindReachableNodes(..., missileTarget:)`, whose steps are a flyer's with the target's tile free), `RequiredWayPointCount`, `BrutalGrenadeAction`, `BlindFire` (the reference never calls it), `GrenadeThrowAction`, `TryToPickUpGrenade`, `ApplyLaterSearch`, `BattleOptions.IgnoreDelay` (on, `Options::ignoreDelay`), `BattleState.AiCheatModeOf`; `BrutalThinkScan.CheckedAttack` (the reference's `checkedAttack`, set when phase 1's condition held, also when it then found nothing; the end of the think at `AIModule.cpp:4481-4487` reads it: a rethink when no check was made, else the action's number is counted down and the action is none); `BattleAiBrutalTests`' helpers `internal` (`Build`, `Armed`, `See`, `Extra` with a size, `Belt`, `Open`, `StartFloor`); `BattleAiBrutalAttackTests`' `Phase`, `Opened`, `Psi`, `Launcher`, `Thrower`, `Wall`, `Lying` are `private static` (make them `internal` when an S24 test class needs them). The scan's `unitToFaceTo`, `shortestDist` and `amInLoSToFurthestReachable` are still not carried.
   What S22 leaves to build on: `BattleState.BrutalThinkOpening(unit, action, out scan)` (true when the unit waits, else the `BrutalThinkScan` the phases read: `PureMelee`, `Contact`, `Immobile`, `ImmobileEnemies`, `VisibleToEnemy`, `VisibleFromPosition`, `EnemyFarAwayFromStart`, `DamagePotentialFromCurrentPosition`, `UnitToWalkTo`, `ShortestWalkingPath`, `FurthestPositionEnemyCanReach`, `ClosestDistanceOfFurthestPosition`, `TargetDistanceToFurthestReach` and the three reach maps; the locals `unitToFaceTo`, `shortestDist` and `amInLoSToFurthestReachable` of `AIModule.cpp:3333-3338` are not carried, add them where phase 1 or 2 first reads them), `ClassicAiMemory.AllPathFindingNodes`, `TimeUnitsWhenChecking`, `TimeUnitsToBreakLineOfSight`, `EnergyToBreakLineOfSight`, `AllowedToCheckAttack` and `PositionAtStartOfTurn`, `BrutalValidTarget`, `BrutalScoreFiringMode`, `BrutalExtendedFireModeChoice`, `BrutalSelectSpottedUnitForSniper`, `DamagePotential`, `GrenadeRiddingUrgency`, `MaxExtenderRangeWith`, `ProjectileMayHarmFriends`, `InRangeOfAnyFriend`, `ClosestPositionEnemyCouldReach`, `NewTileIdToLookForEnemy`, `BrutalWeapons`; `BattleAiBrutalTests`' `Build` (brutal by default, a gun with power 60, the lowest damage draws, an alien armed in its right hand, start-point floor `StartFloor`, nothing seen or known), `Armed`, `See`, `Extra`, `Belt` and `Open`. A brutal think must call `BeginThink` and `ReadThinkWeapon(..., brutal: true)` as the opening does (the opening does).
   What S21 leaves to build on (`BattleAiReach.cs`): `ReachableBy` (the reach and turn-cost maps `brutalThink` reads: `myReachable`, the allies', the enemies' with the max-time-units form), `MaxTimeUnitsOf`, `EnergyRecoveryOf`, `CheatsOnMovement`, `IsAvoidMines`, `SmokeFearMap`, `ClosestSpawnTile`, `PositionsOnPathTo`, `ClearSight`, `QuickLineOfFire`, `IsPositionVisibleToEnemy`, `CoverValue`, `HighestCoverInRange`, `IsNextToDoor`, `IsAiEnemy` and `IsAiAlly`; `BattleAiReachTests`' `Build` (the arena with a start-point floor `StartFloor`, an object that stops walking, sight and light by 10 `HeavyBarrier`, two walls that block a blast, `big` for a large alien, no tile last spotted), `Nodes`, `KnowSoldierAt`, `Blocks`, `Weighted`, `Extra` (with a size). Brutal think's own `_allPathFindingNodes`, `_reachable` lists and the target counts are S22 to S24's to keep (the helpers take the node list), and so are the `enemyReachable`, `friendReachable` and `bestFriendReachable` maps (filled in the target-selection loop, `AIModule.cpp:3369` and `:3458`). A script bonus in `EnergyRecoveryOf` throws as `UpdateUnitStats` does; the reference reads `getEnergyRecovery` only in a trace line, so a caller that ports it need not fear it, and S25 only has to see that the recovery-script refusals still hold for `UpdateUnitStats` at a turn change. Read the S21 section's notes on `ReachableBy` (the cached dictionary is not a copy, the flag) before the first caller.
   What S20 leaves to build on: `BattleState.ClassicDecider` (the classic decider a running game uses), `MayUseBrutalAi(side, rule, soldier)` (retired by S25: the units are on `UsesBrutalAi`), `BattleState.MedikitThink` (also called for brutal units from `Think`), `PsiActionOfAi` (S23's brutal psi may share its weights), `DontThink` and `ChargeFacing`; `BattleAiPsiTests`' `Psi` (an amp with chosen costs; unaffordable is 99 flat) and `Healer`, `BattleAiClassicTests`' `Leeroy`, `BattleAiTurnTests`' `Charger`. The open refusals are `battle.ai-turn-unsupported` (units that could be brutal, now also a side whose psi amp could mind control a unit that would be brutal on it: `MindControlMakesBrutalUnit`) and, as a guard only, the brutal throw in `ClassicThink` (no `EndTurn` path reaches it: the up-front refusal covers the units in play, the spawn units, the items that spawn a unit, the primed items, the waves and the mind control).
   The branch audit fixes leave to build on: `BattleState.AiPathfinder` (the one pathfinder of the AI's searches; `BattlePathfinder.Plan` and `PlanMissile` calculate with no list returned), `BattleState.NonTargetUse`, `BattleState.MindControlRecoveryRefusal` (`HumanSideAiRefusal` was retired by S25). `ClassicThink` now resets `_attackAction.run` as the reference does; S20's `meleeActionLeeroy` sets it.
   What S19b leaves to build on: `BattlePathfinder.CalculateMissile` and `BattleActionMove.Missile` (the brutal AI's missile calls, if any, take a `missileTarget` through `GetTuCost` and `IsBlockedDirection`), `BattleState.WayPointAction` and `ClassicAiMemory.CostLaunch`; `BattleAiAttacksTests`' `Blaster` and `Wall` helpers and `BattlePathfindingTests`' `Missile` and `Other` helpers. The only open refusal of `ClassicAiAttacks` is `PsiAction`.
   What S19a leaves to build on (`BattleAiAttacks.cs`): `ClassicAiAttacks` (the `IClassicAiAttacks` implementation), `BattleState.ScoreFiringMode`, `ExtendedFireModeChoice`, `SelectSpottedUnitForSniper`, `SniperAction`, `SelectMeleeOrRanged`, `MeleeAction` (sets `BattleUnit.Charging`, unsaved; S20 ports its readers, the walk, the think and the mode evaluation, and its clear sites: `AIModule.cpp:452`, `627`, `640`, `691`, `3491` and `UnitWalkBState.cpp:514`), `ProjectileAction`, `GrenadeAction`, `TurnCostTowards`; the scratch costs on `ClassicAiMemory` (`CostAuto`, `CostSnap`, `CostAimed`, `CostThrow`, `CostMelee`, `GrenadeAttack`, `SniperTargets`, `SniperTypes`); the three `ai:` keys (`CampaignCombatSettings.AiRespectMaxRange`, `AiFireChoiceIntelCoeff`, `AiFireChoiceAggroCoeff`); the AI throw's danger zone in `ThrowImpact`; `BattleAiAttacksTests`' arena (`Build` with `stab` and `proxy`, `Armed`, `Thrower`, `Duelist`, `Crowd`, `Barrier`). Each method reads and fills the unit's `ClassicAiMemory`. S20 supplies `psiAction` and the Leeroy, healing and charging parts.
   What S18 leaves to build on: `BattleState.SetupPatrol`, `SetupEscape`, `SetupAmbush`, `SetupAttack`, `FindFirePoint`, `PatrolNode`, `FaceWindow`, `ClassicAiMemory.TileSearchOrder`, `PathBuffer`, `BattleAiAction.Run`; the arena helpers of `BattleAiMovesTests` (`Build` clears the map's nodes, `Reach`, `Spot`, `Extra`, `Nodes`) and the scripted `Attacks` fake.
   What S17 leaves to build on: `BattleState.ClassicThink` and `EvaluateAiMode` (the mode and the action; they call the moves through the seam, so S18's tests can drive a think), `ValidAiTarget`, `CountKnownTargets`, `AiSpottingUnits` (the virtual position the escape and ambush search use), `SelectNearestTarget`,
   `SelectClosestKnownEnemy`, `SelectRandomTarget`, `SelectPointNearTarget`, `VisibleToAnyFriend`, `BattlePathfinder.PathLength`; the decider refuses a brutal unit (S21) and a Leeroy Jenkins unit (S20, with the charging branches of `think` and `evaluateAIMode`); the arena helpers of `BattleAiClassicTests` (`Build`, `Spot`, `Extra`, `Prepare`, `Evaluate`, `Think`, the scripted `Moves`) are the pattern for S18's tests (the option's brutal AI is on by default: `Build` turns it off).
   What S16 leaves to build on: `BattleAiTurn.cs` (`RunAiTurn`, `HandleAi`, `Think`, `ReloadAmmo`, `AiWalk`, `AiAttack`, `AiTurn`, `CheckForReactivation`, `ReactivateBrutalAllies`; the decision's fields are `BattleAiAction`'s, and the target of a launch is its first
   waypoint as `AIModule` sets it), `BattleAiPickUp.cs` (`FindItem`, `AiItemPickUpScore`, `TuCostToReachPosition`, `HasTileSight` and the tile sight cache `ResetVisibilityCache`, so S21 and S25 only add their other callers), `BattleAiState.Reserve`
   (the decision sets it; `CheckReservedTimeUnits` reads it), `BattleUnit.IsHiding` and `BattleAiState.WantToEndTurn`, `BattleState.NextUnitToSelect`; `charging` and `BAM_RUN` are not carried by the seam (S20, and S24 for `BAM_RUN`). The AI side's panic
   flag is `HandlePanickingUnit(unit, aiTurn)`. What S15 leaves to build on: `BattleSkills.cs` (`SkillMenu`, `UseSkillAction`, `SkillAttack`, `OwnActionCost` and `_actionSkill`: an attack command that is a skill's is one with `Attack.Skill`), `RuntimeSkillRule` on
   `rules.Skills`, `BattleActionCost.Skill` and `IBattleHooks.SkillUseUnit`; the AI never uses a skill (the reference's AI does not either). What S14 leaves to build on: `BattleItemUse.cs` has `UseItemAction` (`Attack` with
   `BattleAimKind.Use` for a psi amp, medikit, scanner or mind probe; `WeaponOffersUse` is the menu's and the action's gate), `MedikitAction` (`UseMedikit`), `MedikitUse`, `UpdateGameStateAfterScript` (the casualties, revivals, infections, lighting and sight
   after a script-like change; `skillUse` does not call it) and `IBattleHooks.HealUnit` with `BattleHealing` as the pattern for a value-changing hook; the answers of a paid action are events for the user's own side (`BattleEventAudience` `own: true`, ADR 0042);
   `battle.item-use-unsupported` is retired (its text and `BattleAimReasons` are gone), and a skill that continues into a psi attack or a medikit calls `PsiAttackAction` or `UseItemAction`. What S13 left to build on: `PsiAttackState` is the pattern for an action state with a precheck command and
   `UnitPsiAttacked` for an event (new events need a `BattleEventAudience` row), `BattleOptions` takes the reference's options at their defaults, `BattleUnit.HomeController` and `Controller` are how ownership follows a change of side.
   The AI's psi (S20, S23) calls `PsiAttackCalculate` and a state like `PsiAttackState` with the AI's own target check. Open refusals unchanged by S13. What S12 left to build on: the waves deploy in `BattleState.RunReinforcements` (`BattleReinforcements.cs`: `ReinforcementWaves`, `WaveTriggers`, `WaveCouldDeploy`, `ReinforcementsRefusal`,
   `DetermineReinforcements` (`ReinforcementWaveBringsUnits` was retired by S25) and the nested `WaveDeployer`), called from `RunEndTurn` and from `ConfirmBriefing`; a wave's units are AI-controlled units made as `AlienDeployment.AddAlien` makes them
   (`TempUnit`, `BattlePlacement.TryPosition`, `UnitEquipment.InitUnit`). `IsHumanSide(side)` is the test of a side a human plays; a human-played hostile side's units get the panics (ADR 0042). The
   refusals open in this branch after S12 (S25 retired `battle.ai-turn-unsupported` and `battle.human-side-ai-units-unsupported`): `battle.outcome-unsupported` (branch 7),
   `battle.turn-recovery-script-unsupported` (the scripted recovery forms, until the scripts are bound; a mind control asks it too) and what S8 left: `battle.visibility-script-binding-unsupported` (branch 8 owns its end). Still unported from S9 and
   S10: `BattleUnit.IsCheating` is set by the end of turn and read by the classic AI's decision (S17 to S19), and the unsaved counters S9 listed. S8's notes still hold: scripts run through `IBattleHooks`, a gate refuses unbound declarations before any change,
   `getInventoryItem` and `getSpecialItem` rebuild the unit's list on every call. Build on S6: a unit's rules are `unit.UnitRule` and `unit.Armor`, an item's are `item.Rule` and `item.BattleRule`; a code path
   that changes an item's type or a unit's armor must bind again (`BindRule`, `BindRules`). Build on S4: new battle commands, events, views and reasons go in `Oxce.Gameplay.Contracts`
   (`NamespaceLayeringTests` fails when `Sessions` or `Oxce.Engine` names a `Battles` type, and a new battle event type still needs a `BattleEventAudience` row). `Sessions` names `Campaigns.World` (S3's
   interception queries) and the engine's geoscape screens name `Campaigns` and `Campaigns.World`: both allowed for now.
2. After each slice: an independent audit of the slice, its findings fixed before the next slice, this record updated
   (the slice's section, the interim refusals it leaves or retires, and the Progress row).
3. S16–S25 in order, each slice naming the interim refusals it leaves; S25 must leave none of this branch's own. A new battle
   event type needs a row in `BattleEventAudience` (a test fails without it).
4. S26 and S27 (client), then S28 (acceptance and the AI timings). S26 builds the battle client's replay, the `ISessionClient`
   in `src/` that S2's plan row named; it reads the filtered events the session delivers and the sender's filtered result. The AI turn
   driver (S16) runs inside a host command; the host loop of S3 (`CampaignSession.Pump`) is where a battle's AI turn replay pacing belongs
   if it is ever timed by the host.
5. The branch audit (`git diff main...HEAD`), after every refusal this branch owns has retired (S25 retired the AI's two); it also decides who owns `autoCombat` (X-COM's AI run; unreachable while `CampaignBattles` builds `BattleOptions.Default`). It also checks the two findings S24's audit left open (S24-M9's residuals; each is pinned by no test, and a test is wanted that fails when the line it names is changed):
   - `indirectPeakScore /= 10` in the melee-avoidance branch: its only effect is the peek's direction, which the peek that keeps time units overwrites, so a test needs a case where that overwrite does not happen (or the line is shown to be dead and recorded in ADR 0042);
   - the cross-vision count's checks of the enemy's reaction score, view distance and weapon range: each skips the enemy, and the test's enemy passes all three; a test per check with an enemy that fails it.
   (The rest of what S24's tests do not pin is in the S24 section.)
