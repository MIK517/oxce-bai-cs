# Battle turns and AI status

Phase 7 branch 6 (`claude/battle-turns-ai`), from `main` after PR #82 (branch 5 merged, `f3e49f73`). Plan:
[Phase 7 branch 6](phase-7-plan.md#branch-6--battle-turns-and-ai); decisions:
[ADR 0037](decisions/0037-host-authoritative-session.md), [ADR 0038](decisions/0038-battle-aggregate.md),
[ADR 0039](decisions/0039-battle-save-intentional-differences.md),
[ADR 0040](decisions/0040-battle-movement-intentional-differences.md),
[ADR 0041](decisions/0041-battle-combat-intentional-differences.md), ADR 0042 (battle turns and AI intentional
differences; the first slice that needs it creates it) and the plan's branch decisions. What branch 5 leaves to build
on (the failure model, `MarkChanged`, `RequiredRules`, the event sink, `RunStates` before `ResolveFalls`, the test
helpers) is in [its "Next"](battle-combat-status.md#next).

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-11-21) |
| S1 session queries and unit ownership (B1, B4) | Not started |
| S2 per-viewer events (B2) | Not started |
| S3 host clock (B3) | Not started |
| S4 contracts and layering (B5) | Not started |
| S5 one projection per rule family (A5, first part) | Not started |
| S6 rule references on units and items (A5, second part) | Not started |
| S7 battle script object model (C2, first part) | Not started |
| S8 the visibility script family end to end (C2, second part) | Not started |
| S9 the end of a side's turn | Not started |
| S10 the start of a unit's turn, environmental conditions | Not started |
| S11 morale, panic and the `EndTurn` command | Not started |
| S12 reinforcements | Not started |
| S13 psi | Not started |
| S14 item uses: medikit, scanner, mind probe | Not started |
| S15 skills | Not started |
| S16 the AI turn driver | Not started |
| S17 classic AI, the decision | Not started |
| S18 classic AI, the moves | Not started |
| S19 classic AI, the attacks | Not started |
| S20 classic AI, psi, healing and charging | Not started |
| S21 brutal AI, reach and cover | Not started |
| S22 brutal AI, turn order and attacks in place | Not started |
| S23 brutal AI weapons | Not started |
| S24 brutal AI movement | Not started |
| S25 brutal AI items and search | Not started |
| S26 battlescape client, the turn | Not started |
| S27 battlescape client, item uses, psi and skills | Not started |
| S28 acceptance | Not started |
| Branch audit | Not started |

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
- Not yet checked against the reference, left to the owning slice: the phases of `brutalThink` after phase 1, the
  reinforcement placement rules (`addReinforcement`, `placeReinforcementNearFriend`), `RuleSkill`'s fields and
  `SkillMenuState`'s checks, the scanner's range (`ScannerView`), and the set of const bindings the visibility
  parser reaches (S7 lists them from the script API catalog).

### Refusals this branch inherits, and the slice that retires each

| Refusal | From | Retired by |
|---|---|---|
| Branch 3's named gap "queries carry no player yet" (the client chooses its `BattleViewer`) | branch 3 | S1 |
| `battle.visibility-script-unsupported` (owner was branch 8) | branch 4 S4 | S8 (plan change, audit C2) |
| `battle.turn-recovery-script-unsupported` (branch 8) | branch 3 S3 | S10 narrows it to the scripted form (still branch 8) |
| `battle.walk-unit-busy-unsupported` | branch 4 S8 | S11 |
| `battle.reinforcements-unsupported` | branch 3 S3 | S12 |
| `battle.psi-unsupported` (the gate's psi ammunition case, `ExplosionState.Init`'s exception, the action menu, the psi button) | branches 3 and 5 | S13 (rules), S27 (client) |
| `battle.item-use-unsupported` (the medikit, scanner and mind probe lines) | branch 5 S10 | S14 (rules), S27 (client) |
| `battle.skills-unsupported` | branch 3 | S15 (rules), S27 (client) |
| `battle.hostile-reserve-unsupported` | branch 4 S1 | S16 |
| The client's `battle.end-turn-unsupported`, `battle.zero-time-units-unsupported`, `battle.deselect-unsupported` | branch 3 | S26 (`EndTurn` itself is S11's) |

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
- The interim `battle.ai-turn-unsupported` (S11 until S25, narrowed by S20): `EndTurn` refused before any change while
  a side it would run (an AI-controlled one) has a live unit, an unconscious unit that can wake, a unit that a death
  or blast could convert or spawn, or (from S12) a wave that brings one, whose AI is not ported yet.
- The interim `battle.reinforcements-unsupported` in `EndTurn` (S11 until S12): refused before any change when a wave
  could deploy in the span.

## Next

1. S1, session queries and unit ownership. S1–S8 (the audit rows) come before S9, the first rule slice.
2. After each slice: an independent audit of the slice, its findings fixed before the next slice, this record updated
   (the slice's section, the interim refusals it leaves or retires, and the Progress row).
3. S9–S25 in order, each slice naming the interim refusals it leaves; S25 must leave none of this branch's own.
4. S26 and S27 (client), then S28 (acceptance and the AI timings).
5. The branch audit (`git diff main...HEAD`), after every refusal this branch owns has retired.
