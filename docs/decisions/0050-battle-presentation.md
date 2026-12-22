# ADR 0050: Battle presentation from events

Status: accepted for Phase 8 (planning slice, 2026-12-13). Implemented by Phase 8 branch 3
([Phase 8 plan](../phase-8-plan.md)); its S0 refined the event list, the payload fields and the scripts' views in [ADR
0055](0055-battle-map.md).

## Context

A battle command resolves a whole action and returns ordered events stamped per viewer; animation replays them and
decides nothing ([ADR 0038](0038-battle-aggregate.md), D3; [ADR 0037](0037-host-authoritative-session.md)). Today the
client shows one event a tick as a text line over placeholder rectangles. The events cover units but not the map or
the items: a wall destroyed, a door, smoke, fire, an item dropped, spawned or landing raise nothing, and
`BattleExploded` carries only centre, power and radius ([audit](../project-audit-2026-12-13.md), BA2). The reference
chooses fire and hit sounds and animations from the item rules at that moment (`ProjectileFlyBState.cpp:529-578`,
`ExplosionBState.cpp:223-312`), and an expended item may be gone when a client looks it up (UI2). A whole AI turn
arrives as one batch ([ADR 0043](0043-host-commands-off-the-frame-loop.md)).

## Decision

**Events are complete enough to animate.** The battle raises tile-part, door, smoke and fire changes and item placed,
removed and landed events at their sites, stamped by tile knowledge as `TileIgnited` is, plus the reactor's free turn
and the events Phase 7 did not raise. The rule is: a client that holds the view at revision N and applies the batch's
events reaches what it draws at revision N+1.

**The host resolves presentation payloads.** An event that the reference animates or sounds carries, as stable data,
what the reference reads at that moment: item, ammunition and armor rule IDs, and the sound and animation indices
the host resolves from them (fire, hit, explosion and death sounds; bullet and hit sprites; the explosion's frames and
its kind). A shot also carries its realistic accuracy rolls when `battleRealisticDisplayRolls` or
`battleRealisticDisplayOthersRolls` may show them (`Projectile.cpp:785,990`; displayed by branch 11). A walk step
carries the inputs of its sound, not the sound: the unit's move sound and the footstep sounds of the tiles, which the
client passes to `selectMoveSoundUnit` (`UnitWalkBState::playMovementSound`). Payloads stay data only (no rule
handles), so a later remote client gets the same.

**The client keeps a presentation model.** `Oxce.Engine` holds a per-viewer model of what is drawn, set from the view
and advanced by events, so a replay never shows the state after the batch before its cause. When the batch ends the
model is compared with the new view; a difference is snapped to the view and, in tests, fails.

**A sequencer replays the batch in frame time.** Each event becomes a step with the reference's animation state's
timing (`UnitWalkBState`, `ProjectileFlyBState`, `ExplosionBState`, `MeleeAttackBState`, `PsiAttackBState`,
`UnitDieBState`, `UnitFallBState`, `UnitTurnBState`, `UnitPanicBState`), the speed options (`battleXcomSpeed`,
`battleAlienSpeed`, `battleFireSpeed`) and the camera rules (follow, centre on the hostile unit). Input can skip the
rest of a batch. Steps decide nothing; the session's command flow is unchanged. These nine states and their base class
`BattleState` are not ported as screens: they become the sequencer's steps.

**The renderer and sprites.** The map is drawn as `Map.cpp` draws it (tile parts in order, units by their armor's
drawing routine through `UnitSprite`, items through `ItemSprite`, projectiles, explosions, particles, light shade,
fog of war, the cursor and the path preview) from the presentation model and a battle sprite service in
`Oxce.App` (sprite sets by mod, terrain sprites, palettes). The cost on Rosigma's 60x60x8 maps is measured against
the frame budget.

**Presentation scripts run on the client.** `recolorUnitSprite`, `selectUnitSprite`, `recolorItemSprite`,
`selectItemSprite`, `selectMoveSoundUnit` and `vaporParticle*` take their unit or item as read-only in the reference
(`ModScript.h`: `const BattleUnit*`, `const BattleItem*`), so they change nothing the host owns, and the client runs
them over the view with the content's compiled scripts.

- **What the views carry.** `BattleUnit` alone registers 126 script bindings. When content is linked, the presentation
  programs are scanned for the bindings they call, and the views carry only those fields (tags included), for the units
  and items the viewer is shown. That can give the client fields the screens do not show of a visible enemy unit (its
  time units, its stats), as the reference's scripts read them too. This is accepted for the in-process client; a
  remote client gets the same fields, which multiplayer revisits.
- **Randomness.** The vapour particle scripts draw from a random sequence (`Projectile::addVaporCloud` seeds them from
  the global random state). The client gives them its own presentation random source, never the host's
  `IRandomSource`, so drawing never moves the battle's stream.
- **Script tags** become per host, not process-wide (BA8), so two hosts in one process do not share them.

## Consequences

- Every battle event type gains presentation fields, and `BattleEventFilterTests`' audience rules cover the new kinds.
- The battle's view contracts grow (armor and facing, walk phase, the presentation scripts' fields); views stay
  immutable and per viewer.
- Sound cues are part of the payload from branch 3 and are played from branch 5 (ADR 0052).
