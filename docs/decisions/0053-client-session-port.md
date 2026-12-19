# ADR 0053: The client session port

Status: accepted for Phase 8 (planning slice, 2026-12-13). Implemented by Phase 8 branch 1 S2 and S3
([Phase 8 plan](../phase-8-plan.md)). Narrows how clients follow [ADR 0037](0037-host-authoritative-session.md).

## Context

Clients reach the host through the session, but concretely: they downcast to the sealed `SessionHandle`
(`BattleViewModel`, `CampaignLogisticsClient`), `SessionRun` has internal constructors, the geoscape reads the live
`SessionClock`, builds a host session itself when it has none, is not an `ISessionClient` and polls no revision, so
another player's strategic command is seen only through a host notice. `SessionHandle.GetQuery` is a deny-list, and
the layering test checks only references into `Oxce.Gameplay` ([audit](../project-audit-2026-12-13.md), UI6). Phase 8
ports the reference's screens; each would copy whichever access path its neighbour uses.

## Decision

- **`ISessionPort`** is the only way a screen reaches the host (amended by
  [ADR 0054](0054-menus-saves-and-options.md): the menus' loading, saving, new campaign and options are host actions
  behind the app's services; play stays on the port): execute a command, submit a long command with a
  pending result the screen polls (an interface, not `SessionRun`), read a clock view (time, speed, paused, busy;
  an immutable value per frame), take the player's event stream, and get a typed query.
- **Queries by allow-list.** `GetQuery<T>` answers only the query interfaces registered for clients; anything else is
  refused. The busy-refusing proxies of the audit's UI7 fix stay the queries' form.
- **The geoscape is a session client.** It refreshes from queries when the revision moves and never builds a host
  session; the app composes the session and hands the port to the root screen.
- **Layering.** The architecture test also forbids `Oxce.Engine` references into `Oxce.Savegames`, and into
  `Oxce.Mods` except the runtime content projections the screens read (the list is in the test).
- **Wire forms stay out of Phase 8.** Commands, events and views stay data-only as ADR 0037 requires, and a contract
  test keeps them so; their serialization comes with multiplayer.

## Consequences

- Screen tests (ADR 0049) run over a session port with a test host, the same path the app uses.
- `SessionHandle` and `SessionRun` stay host types; no Engine file names them after branch 1.
- The layering test's remaining exemptions for `Oxce.Engine` (`Campaigns`, `Campaigns.World`) go when the screens that
  need them are rebuilt (branches 9 and 7).
