# ADR 0055: The battle map: what the events and views carry, and where the battle runs

Status: accepted for Phase 8 (branch 3 planning slice, 2026-12-22). Implemented by Phase 8 branch 3 ([Phase 8
plan](../phase-8-plan.md#branch-3--the-battle-map)), which records what it changes. Refines [ADR
0050](0050-battle-presentation.md) (the event list, the payload fields, the scripts' views) and [ADR
0045](0045-battle-script-intentional-differences.md) (who owns the tag table); builds on [ADR
0037](0037-host-authoritative-session.md), [ADR 0038](0038-battle-aggregate.md), [ADR
0049](0049-presentation-layer.md), [ADR 0051](0051-input-actions-and-display.md) and [ADR
0054](0054-menus-saves-and-options.md).

## Context

ADR 0050 decided that the battle is drawn from a client model advanced by events, and left the event list and the
payload fields to this branch. Reading the reference's drawing against the port's contracts shows what is missing:

- `Map::drawTerrain` reads more than tiles, units and items. It asks the tile engine for the ground under a projectile
  and whether a voxel is visible (`castedShade`, `isVoxelVisible`), and those read terrain and units the viewer may not
  know.
- The events say what a unit did, not what the viewer's side sees after it: discovered parts, visible tiles and shade
  change with every step (`calculateFOV`, `calculateLighting`), and only the next view shows them.
- `BattleUnitView` has no armor, facing or walk phase; `BattleTileView` has no last explored turn, which the fog of war
  shades by.
- The corpus's presentation scripts do not read only scalars. They go from an item to its owner and its ammunition, from
  a unit to its armor and its tile, and from the tile to the unit on it; some read whether a research is done.
- The battle's client is a 640x400 screen in the geoscape's own navigator. A layer screen there is drawn at 320x200 and
  doubled, so `battlescapeScale` could not work.

## Decision

**The battle runs on the application's stack.** Opening a battle puts its screens on `ScreenApp`'s compositor above the
geoscape's `LegacyLoopState`, which they cover. `BattlescapeState` is a layer screen whose base resolution is the
battlescape's (`Display.UpdateBattlescapeScale`, `BattlescapeState::resize`). The 640x400 battle screens that branch 4
rebuilds run above it, each in a `LegacyLoopState`. The tests drive the same stack through a `ScreenApp` of their own.

The base resolution changes where the reference changes it: the battlescape's for a loaded battle and at the briefing's OK,
the geoscape's for the briefing, the crash window, the debriefing and the ending. A loaded battle is pushed with the geoscape, before
either is initialised (`LoadGameState`), and the ending's ironman save goes above the ending (`finishBattle`). With `maximizeInfoScreens` the inventory, the medikit, the scanner and the mind probe's page have
320x200 while they are open. Three differences
stay:

- After the options' OK over a battle the menus leave the stack and the battle's screens stay. The reference makes new states, which it can because
  its rules and its screen share one state; the port's client also holds what the player has selected and what of a finished run it has not shown yet.
  The options themselves are read anew by both.
- The turn's autosave is made where the reference makes it, when X-COM's screen has closed and before the turn's panics are shown, but the rules have
  run the whole turn by then, so the saved battle has the panics handled ([ADR 0042](0042-battle-turns-intentional-differences.md), "The autosave after the panics").
- A loaded battle whose screen cannot be made or drawn from the mod's files closes the campaign, shows the main menu and there the reference's "load unsuccessful" with the reason. The reference is left on its geoscape without a game, which the port has not.
  The terrain's sets of the battle's map are read with the load (`GameSession.LoadBattleTerrains`), as `MapDataSet::loadData` is by `SavedGame::load`, so that a missing one fails the load and not the first frame. A unit's or an item's set that is missing
  fails at its first use ("Resources").
- The base screens that a window after the debriefing opens are above that window on the application's stack, and load no save, since the
  windows below belong to the campaign that would go. The reference's have no load either.

**The event list.** Beside the present events the battle raises:

| Event | Raised at | Audience |
|---|---|---|
| A tile part changed (destroyed, or replaced by its `Die_MCD`) | every `SetPart` after the generation | who has discovered the part |
| A door opened or closed (swinging and UFO doors) | `BattleDoors` | who has discovered the part |
| Smoke or fire changed on a tile | `BattleFire`, the turn's end | who has discovered the tile's floor |
| An item placed on a tile, removed from it or landed (S4: `TileItemsChanged`, the tile's items in their order) | the sites that create, drop, throw, pick up, spend or destroy one | who has discovered the tile's floor |
| A unit spawned on the map (S4b: `UnitSpawned`, its place and direction) | the zombie conversion, a summoned unit, reinforcements seen at once | who sees the unit; the battlescape shows nothing for it, as the unit comes with `BattleSightChanged` and the reference shows no animation. In the collapse of the unit that becomes it, it is passed over with `UnitConverted` (S24), so that the new unit stands there two calls before the collapse ends |
| An unconscious unit back on its feet (S4b: `UnitRevived`), with its position (perhaps a neighbouring tile) and direction; its body item goes with the event of a removed item | `ReviveUnconsciousUnits` (`reviveUnconsciousUnits`): after a blast or hit, at every new turn, after a medikit | who sees the unit |
| The shown values of a unit or item changed (items, S4: `BattleItemsChanged`, for each side the items it is shown that changed or appeared, and those no longer shown; units, S4b: `BattleUnitsChanged`, for each side the changed units among those it was shown, as whole views) | with the event that changed them (a step, a shot, a hit, a medikit, a script), and at a new turn's recovery, bleeding and stun loss | who sees the unit or item, with the fields its view gives that viewer |
| A unit's free turn towards its target (a reaction, a panicking unit's shot), as `UnitTurned` | `BattleReactionFire`, `BattlePanic`'s `FreeTurnState` | who sees the unit |
| What the side sees changed: discovered parts, visible tiles, shade, units shown or hidden | after each sight or lighting pass that changed something for that side | that side |

The battlescape reads no more of these than their place in the order: `UnitDied`, `UnitKnockedOut`, `UnitConverted`, `UnitCloseQuartersFailed`, `UnitMarked`, `NameDisplayChanged`,
`TimeUnitReserveChanged`, `TimeUnitsCleared`, `ActiveHandChanged`, `HandForReactionsChanged` and those of the inventory and the briefing. What they changed comes with the views' events, or
the client asks for it.

"Discovered" is the view's own test (`BattleState.LevelView`): the part or floor discovered, or for a side other than
X-COM's the tile explored, whether it is in sight now or not, as `Map::drawTerrain` draws smoke, fire and the top item
wherever `isDiscovered(O_FLOOR)`. `TileIgnited` takes the same test: its stamp's exception for the side on turn
(`FactionsKnowing`) names a tile that the view and the reference leave out. "Sees the unit" is one test for events and
views too: `IsVisibleToPlayer` for X-COM's viewers, which counts an `alwaysVisible` armor.

A unit's shown values are its time units, energy, health, stun, morale, mana, fatal wounds, fire, armor and the items in its
hands; an item's are its ammunition and fuse; both have the fields that the linked presentation scripts read. The events
that name a cause (`UnitHit`, `UnitStepped`) keep their fields. So the panel's bars move with each step of a
replay, as the reference's do, and ADR 0050's rule needs no exception for them.

The event of what a side sees carries the changed tiles' new views, collected from the tiles the pass touched and not by
comparing the map. It is what makes ADR 0050's rule (revision N plus the events is what is drawn at N+1) hold in the
middle of a walk. It is computed only for the sides that a player controls. The map's events (parts, smoke, fire and
sight) are joined until the battle's next event: each tile is told once, with its last value (S3). The items' events are
joined the same way, after the map's and around the sight: the tiles' items, then for each side what it sees and the
values of the items it is shown (S4) and of the units (S4b). The items' are found by comparing the battle's items with what was told last, and only
when an item was written or a side came to know a tile with items: the items are few, and their writers many.

A side is shown the items on the floors it knows, those that its own units carry and the ammunition loaded in these
(`QueryItems`).

A side that sees a unit of another side is shown its fire (the number of turns it still burns, not only that it does: the
reference draws the flames alone, but gives a sprite script `getFire`, and `UnitIgnited` carries the same number) and which items its hands hold, by ID and type, because the
reference draws them (S4b). It gets no other numbers of the unit (`BattleUnitView.Values` is null) and neither the ammunition nor
the fuse of what it holds: the reference shows those only through a mind probe. A built-in weapon is among the held items,
as sprite scripts read it; whether it is drawn is its rule's `fixedWeaponShow`, which the client reads. Of an item on a floor only that it is primed and enabled stays (S8, "Views"): the reference's screens show no more
there (`Inventory.cpp:407-409`, `MiniMapView.cpp:138-160`), and only a sprite script reads the number of turns.

**The order of an action and what it shows.** What a unit does is told first, then what that changed of the map, of a
side's sight and of the items, whoever made it (a command, the walk, the turn before an attack, the AI): a turn, a walk's
turn, a kneel, a door opened in a walk, a step and a mind control (S3), a shot, a throw, a melee attack, a medikit's use,
a priming and a skill's (S4). Since S4b the same goes for the units' values: the event stands before the time units and
energy that the act cost, a hit before what it took, a fire before its flames, a death or a stun before the morale it moves,
and a spawned or woken unit before the sight of it. So a side still holds the grenade, the clip or the medikit that such an event names, and is
told after it that the item changed or is gone. What a script writes while the rules still decide on a skill is
told before that event, where it was written; a psi attack's cost is paid first, so its event stands before all of that. The reference reveals while the unit turns or steps
(`UnitTurnBState::think` calls `turn`, then `calculateFOV`), so the client shows the changes that follow such an event with its
animation, at the turn's last eighth or the step's end. The events that sum up (`UnitConverted`,
`UnitWalkEnded`, `BattleSideChanged`) follow what led to them; `UnitFell` comes at the landing, before what that sets off. A turn or kneel's event may therefore precede the one that
shows its unit to a side: S8's model ignores a unit that it does not hold.

**Payload fields.** Resolved by the host at the moment the reference reads them:

- *A shot or throw:* the bullet sprite or the item's type, the ammunition's and the weapon's speed apart (the fire speed
  options they are added to are the client's), vapour colour, density and probability, the fire sound (a throw's are the
  mod's `ITEM_THROW` and, where it lands, `ITEM_DROP`), the trajectory (masked per viewer, as today) with, for each voxel, the height its shadow falls on (`castedShade`) and two
  flags from `isVoxelVisible`: whether the shadow's voxel and whether the bullet's own voxel is uncovered. That function
  knows no side: it is false only when an object part covers the voxel, looking from it up to the top of its level and as
  far east and south as up, so perhaps in a neighbouring tile. The side's sight is
  the trajectory's mask (`_projectileInFOV`), which the port has. Also whether the camera follows the shot
  (`followProjectiles` of the weapon's action; Alt held is the client's own); the extra pellets' ends and hits, which
  have no trajectory of their own (`UnitPelletLanded`, one for each that hits, shown to a side that sees its tile, on its
  own turn too, as `_explosionInFOV` asks; the reference draws all the explosions of the moment once one of them is seen,
  and the port decides pellet by pellet, since the others would tell a side what was hit in the dark; the maintainer accepted this
  on 2026-12-23, as long as it stays cheap: it is one look at the tile per hit); the
  realistic rolls, only while an option may show them, to X-COM's viewers, on whose screen the reference writes them, and
  to the shooter's own side. A viewer that sees no voxel of the flight gets no look, but the
  sound and what its time follows from (S22: the length and the speeds), as the reference takes that time in the dark too.
- *A sound drawn from a list:* the host picks it from the state of the game's stream, salted, without drawing from it
  (`BattleState.DrawSound`). A stream of its own would need its state in the save, or a reload would play other sounds than
  the live battle; `Seedless` also picks the built-in weapons of a unit that comes later. The reference draws it from the game's
  (`RuleItem::getRandomSound`), so its later draws differ from the port's, as with the animation draws of ADR 0040 and
  0041.
- *An explosion or hit:* its kind, first sprite, frames, frame delay and sound after the reference's chain of choices
  (`ExplosionBState::init`, `explode`), hit or miss, and the power for the number of sprites. The random offsets of a
  blast's sprites are the client's own. A hit without a blast has an event of its own (`AttackLanded`).
- *A melee or psi attack:* the same for its hit, miss or psi animation.
- *A death or collapse:* `UnitDied` and `UnitKnockedOut` say that it was found (`checkForCasualties`), `UnitCollapsed` that
  its state runs (`UnitDieBState::think`), so that a blast that the same blast set off comes between and several victims go
  down in the reference's order. The latter has the sound drawn by the host (with the unit's ID in the pick, since one blast's
  victims may find the stream in the same state), the frames of the armor, whether the unit is out already, and how far each
  frame is burnt by the damage that was too much, 0 to 16 as the reference draws it: neither the damage nor the health.
  `UnitHit` has the shade of the hit itself in the same way, since the reference burns the unit from there on.
- *A sound's place:* its column on the screen alone, which is all that `Map::getSoundAngle` reads. The reference plays a
  death, a hit, a melee or psi attack and an opened door whether or not X-COM sees them, so a side that sees nothing of
  one gets a `BattleSoundHeard` with the sound and column and the time that it takes (S22), and neither unit nor tile.
  In a turn that the AI plays there is no column either (S22's audit): the reference has its camera on the AI's unit then and
  hears it from about the middle, while the port's camera stays, so that the column would tell where the unit is. The same
  holds for the two sounds of a shot whose shooter is not seen, and for the cry of a unit that charges (`UnitCried`). A hit
  or landing out of sight keeps its column when the side sees who fired, since the camera is there or has followed the shot.
  A difference that stays: the reference's camera does not follow an unseen flight or an unseen walk, so what an unseen unit
  hits far away, or does after it has walked, is heard there from its distance to the camera, up to the edge, and in the port
  from the middle. Telling it would need a column relative to the AI's unit.
- *A walk step:* the move sound's inputs (ADR 0050).
- *A shot or throw without a line of fire:* the tile parts and units that stopped it (`Tile::setObstacle`), which `Map`
  pulses for 2.5 seconds. `UnitAttackStopped` carries them, for the unit's own side. An attack refused before it changed
  anything raises no event, so the client reads them from the aim query (`BattleAimView`), which finds the same ones:
  the battle is unchanged and the search draws no random number. For a throw the
  query looks for the straight line first, as the flight does, because the origin that finds it is the arcs' too. An
  alien's reaction on X-COM's turn marks nothing in the reference either (`canTargetUnit`'s scan for the AI and
  `validateThrow` mark for X-COM's units only). A panicking unit's arcing shot without an arc raises the event with no
  reason. The event and the query leave out a part that the viewer's view does not show and a unit the viewer does not see. The reference draws
  neither a hidden unit nor a tile whose floor is undiscovered (it is black); it would pulse an undiscovered wall on a
  discovered floor, which the port's view leaves out of the drawing altogether.

The hit log and the diary lines stay out: they are text of branch 4's windows.

**Views** (S8). Everything is immutable, per viewer, and equal by value.

- *A tile* has the last turn its side explored it and whether a unit of the side sees it now: `Map::drawTerrain`'s fog of war reads one or the other (`oxceFOW`), and there is no "last seen turn" beside them. The second is
  `SavedBattleGame::isTileVisible`, not `Tile::getVisible`, whose count stays above zero. An object is known with the tile's floor, as nothing in the reference discovers it alone. A UFO door's part says whether it stands open.
  The terrain level is told whether or not the floor is known: a side can see a unit without the floor under it, and the reference draws that unit as high as it stands. Where the floor is not known, `QueryDarkTerrain` shows the same shapes anyway.
- *The animation offset* of smoke and flames is not state of the battle. The reference draws it from the game's stream (`RNG::generate`) at each `setFire`, `setSmoke`, `addSmoke` and `ignite`, does not save it, and draws another from `RNG::seedless` at a load. The port leaves those draws out ([ADR 0040](0040-battle-movement-intentional-differences.md)) and computes it from the tile's place, smoke
  and fire: it changes when they do, neighbours differ, a reload shows the same, and no event has to carry it. Which of the four frames a tile starts with differs from the reference; that was random there.
- *A unit* has its look (armor, size, turret type, gender, the side it was made for, whether it flies now and by its armor, its three heights, the recolour pairs) and its pose (both directions, kneeling, floating, the active hand). They are the same
  for whoever sees it, as the reference draws them. Its rank and its view distance in the dark (`Map::reShade`'s night vision) are its own side's. A walk's phase is 0 whenever a walk has ended, so no view has one.
  `BattleUnitsChanged` carries the pose too, after the event of the act (S19 animates by the act and ends on the view). The place stays with the events of what a unit does; of one that is out, the place of its body is told.
- *An item* that the side's units carry, or that is loaded in one, has its numbers. *One on a floor* has only whether it is primed and whether its fuse is enabled, and what is loaded in it is not listed: that is what the reference's
  screens show there. The inventory query gives the unit that stands on the tile the rest. A field that a linked sprite script reads of such an item is in the scripts' values ("Presentation scripts").
- *A body* on a floor has the one mark that `Map::drawTerrain` draws over it, chosen by the host: burning, wounded, losing health or stunned, the first that is so and that the mod has an image for. The host chooses because the plain games
  have none of the four images, and there a player is told nothing of a body's state; a view with its fire, wounds and recovery would tell it. So the view of another side's unit that is out has a fire of 0, and `UnitIgnited` is raised for no
  unit that is out: no flames are drawn on one. An environment's own `mapShockIndicator` counts only where the mod has one of the four images, as `Map::Map` asks for those first (`_anyIndicator`).
- *The overview* has whether the personal light is on, for X-COM's viewers. `PersonalLightToggled` changes it.

**The client model** (S8). `BattlePresentationModel` (Engine) is made from the views once and advanced by `Apply`, one event at a time. It knows no rule. An event about a unit or tile that it does not hold is ignored, as the side's sight tells that whole.
At the end of the events it equals the next view. `Take` compares the two, returns what was not equal and goes on from the view, so an event that a later change forgets costs a jump on the screen, not a wrong battle.
The screen calls it once a turn, when all of the turns before the player's is shown and the player may act (`BattlescapeState.CompareModel`); a difference goes to the log (`OXCE-UI-0002`) with the tiles, units and items that were not equal.
It costs 2 to 3 ms there. A right model is not changed by it, and motions and what the client alone knows stay.

**The motion-scanner arrows** (`Map.cpp:1998-2056`, with Alt held on the player's turn) have a query of their own, for
X-COM's viewers only: for every living unit of another side, a mark at the tile where X-COM last spotted it, when that
was at most one turn ago (with its size, height and kneeling), and a mark at its present column when a scanner showed it
this turn (size and kneeling, no height). A mark has no unit ID. These are the only places that a view gives of a unit
its viewer does not see, and they are what the reference shows. The marks are read when they are drawn; they are not
part of the client's model or its comparison with the view.

A unit that was never spotted has no mark, as in the reference, where its count of turns is 255. (Only a save that has a
count of 0 or 1 without a tile would have the reference draw an arrow outside the map; the port draws none.) As in the
reference, the map's first tile (0) counts as none. The turn of a scan (`BattleUnit.ScannedTurn`) is not
saved, as there. The client asks when Alt goes down and when the battle is told anew, not for every frame.

**The cursor's text** (S15) has a query of its own, `QueryCursor`: numbers, flags and a colour's name, of which the client
makes the text by its options and by Alt and Ctrl. It answers for a tile that the side has not discovered too, as the
reference does, where `QueryAim` answers nothing. Only a unit that the side is shown counts for the target's size, sight
and exposure. The query changes nothing and draws no random number. The client asks again only when the aim, the tile, Ctrl
or the battle is another, when it takes new options (the reference's new `Map` has an empty cache), or when the cursor is
set anew, and not while a command runs. Differences from the reference:

- With the realistic accuracy the reference keeps its number for a tile, but not the distance. Without Ctrl, from the second
  frame on, Alt shows the damage without what it loses over the distance. The port always shows the first frame's. While Ctrl
  is held the reference works everything out in each frame, so there is no difference.
- The number that the reference worked out with Ctrl (forced fire's) stays after Ctrl is released over the same tile. The
  port asks again, so that the number is that of the shot which a click would fire.
- The reference keeps whether the tile is in sight until the pointer moves or the cursor is set. The port asks again after each
  event.
- With the realistic accuracy the reference's cursor marks the tiles that stop its own lines too (`rememberObstacles`), so for the 2.5 seconds after a refused shot what stands in the way to each tile
  under the pointer pulses as well. In the port only what stopped the shot does (S24).
- A path that a unit may not walk because its armor does not move has no preview (`battle.walk-not-allowed`); the reference
  shows it, and the walk then ends at once.

**Presentation scripts** (S12). One runner in `Oxce.Gameplay` (`BattlePresentationScripts`) runs the seven kinds of program over the client's model. The Engine sees it
as an interface (`IBattlePresentationScripts`), which `Oxce.App` gives it with the content, because the Engine may reference neither scripting nor the battle's internals.

- *The scan.* When the content's scripts are linked, `BattleScriptFields` lists what the programs and the mod's events ask of a unit, an item and the battle that no view has: a binding with a constant argument (`getTag r Tag.X`) is one
  field, one with the argument in a register a field for each value it can have. Host and client make the same list from the same content.
- *The fields travel as numbers by their place in that list*, in a view and an event of their own (`QueryScriptValues`, `BattleScriptValuesChanged`), and not in the views of the units and items, which the reference's screens justify field by field. A side gets them for the
  units it is shown, the items it is shown and those in the hands of these units with the ammunition loaded in them; for a body on a tile it sees, also the fields and the look of its unit. A tag's name or a program never crosses the
  boundary (ADR 0037, rule 11), and a place that a client's list lacks reads as 0 or null. A content whose scripts ask for nothing has neither view nor event.
- *A reference* (owner, ammunition, tile, unit) is an ID that the runner follows inside the viewer's views, and one that is not shown reads as null, where the reference gives the object. The shade, smoke and fire of a tile that the side does not know read
  as 0 (the air's shade is that which the side was told, S24), and a unit that is carried stands where its carrier does.
- *What an animation changes* (walking, turning, aiming, collapsing, the breath, the floor above) is answered from the client's model (`SetMotion`), not from the view. `isStanding` needs both: a unit in motion does not stand, and one at rest does unless the
  host says that it panics, is berserk or is out, which is a field. A unit turns from its first look to its last eighth, also in a walk (S24). One that turns before it collapses stands after each eighth, as in
  the reference, whose `UnitDieBState` looks and turns in one call (`BattleUnit::turn` ends each such turn).
- *What only the client knows* is answered by the client (`BattleScreenState`): the battle's `isAltPressed`, `isCtrlPressed`, `isShiftPressed`, `getDebugVisionMode`, `isNightVisionEnabled`, `getNightVisionColor` and `getSelectedUnit`
  (`SavedBattleGame::ScriptRegisterUnitAnimations`). In another side's turn `getSelectedUnit` is the unit that the AI plays, and null while the side does not see it, once it is out, or while nobody is chosen (S24). `isPersonalLightEnabled` beside them is the host's, from the view.
- *Rule getters* read the content, with the handlers of the battle's own scripts. A tag of a rule, a skill's too, is the content's, which nothing changes (scripts have every `RuleSkill` const, so `RuleSkill.setTag` reaches none), so a frame may read it while the host's worker runs (ADR 0043, rule 3). The mod's own tags, which scripts write, are a field.
- *What the client cannot answer* leaves a program out: its default is used, an event is passed over, and one line in the log names program and binding. These are the time units of an action's cost, `getMoveToCost`,
  `getInventoryItem` and `getSpecialItem` by a rule or as a list, the view distances, `reduceByBravery` and `reduceByResistance`, the stat bonuses, a country, the special type of a tile's floor or object, and `isResearched` of a topic
  that the program does not name. No program of the private mods asks for one of them.
- *A program that fails* while it runs (the step limit, a rule that is missing) is not run again until the content is loaded anew, with one line in the log that names it: an owner's is replaced by its default, an event is passed over for every owner, and the other programs of the chain run on. The reference has no step limit and would hang.
- *The random stream* of a vapour program is the client's own. No presentation script reaches the battle's stream or writes to anything.
- *A recolour program* gives one table of colours for the same unit or item, part, shade and burn, filled as colours are asked for and kept until something that its bindings can read changes; a unit's motion, which changes with every phase of a walk and every step of a breath, counts only for a program that asks for one. A result of 0 leaves the pixel, and any other is cut to a byte, as in the reference; so a program runs once for a colour, not once for a pixel, which cannot be seen.
- *What a colour depended on* is followed run by run (S13, `ScriptInfluence`): the inputs `anim_frame` and `old_pixel` and `getAnimFrame` mark each register written from them, and a condition, a divisor or a binding's argument that is marked marks the whole answer.
  Only a marked colour is asked for again at a new frame, or for another pixel under it; one without a mark is the same for every value. A mod's events read the frame before they look whether the unit has their tag (Rosigma's `40k_rUS_buffs_debuffs_recolor`), so a test of what a program
  *can* read made every unit's table anew ten times a second.

**Script tag tables are given to the host.** The content-keyed static goes (BA8). The application makes one
`ScriptTagTable` with the loaded content and gives it to each campaign that it creates or loads over that content; the
campaign passes it to what reads or writes tags. A script's write to a `RuleMod` or `RuleSkill` tag therefore still
survives the next battle, a load and a new campaign until the restart that loads the content again, as it does in the
reference's `Mod` (ADR 0045, "Rule and mod tag writes", whose behaviour stays). Two hosts that run at once are given a
table each, and a campaign made without one has its own.

**The sight and the map are a component.** The map, its doors, light, field of view and the sight queries move from
`BattleState` into one runtime-owned class with a stated input (the units' places) and output (what changed for each
side), which is also where the map events are raised (BA1).

**The client owns how it looks.** The camera, the view level, the cursor, the selection box, the path preview, the fog
of war's shading, night vision and brightness are client state. The saved toggles (`toggleNightVision`,
`toggleBrightness`) are written through a host action when `oxceToggleNightVisionType` or `oxceToggleBrightnessType`
keeps them.

**A walk is cancelled between its steps** (maintainer's decision, 2026-12-22, in place of the refusal: play stays close to
the original where that costs little). The reference's right click drops the rest of the path (`UnitWalkBState::cancel`)
and the unit finishes the tile it is on. A command still resolves fully (ADR 0037); the client walks one tile a command:

- The route is planned once, by the first command, and told to the commanding player only. A later command carries the
  rest of the route and does not plan again, as the reference's walk does not. The host trusts no route: every step
  passes the walk's own checks (cost, reserve, blocked tile, doors).
- A command with a step limit ends when its step has ended: a fall is finished first, and what the step draws (sight,
  spotting, proximity explosions, reaction fire) resolves in it. Nothing is kept between two commands, so a save, a lost
  connection or another command finds a unit that stands.
- The client sends the next step when the last one's animation has ended and no right click came. Any reason that ends
  the whole walk ends the sequence too. A walk step by step gives the same state, events and random draws as the
  whole walk in one command; a test compares the two. The AI's walks and a panic's flight stay whole.
- The turn before a step is in the step's command, so it can't be cancelled on its own. The reference refuses that before
  the first step only (the turn would be free); that a turn later in the walk still takes its step is an intentional
  difference.
- A command that opens a UFO's door on its way ends before the step through it, and the client sends that step when the
  door is open. So a click while it opens leaves the unit outside, as in the reference. What the unit saw through the door
  goes with the rest of the walk as a number of units (`SpottedCount`), as it stops the walk after the next step.
- During any other animation of the player's own action the right click brings a projectile in the air to its end, as in the
  reference, and no other press does anything (changed on 2026-12-25; before, any press ended all that was still to show).

What S18b built (`WalkUnit.StepLimit`, `Route` and `KeepsFacing`, `UnitWalkEnded.Rest`), where it says more than the above:

- *A cancelled walk ends with a command of its own*, whose route is empty. The reference's walk without a path still ends as one
  that has arrived (`postPathProcedures`), which takes the unit's light and sight once more; so does this. A client that is gone
  and does not send it leaves a battle that is as valid.
- *What must not wait between two commands goes on in the same one.* The jump from a ladder to a ledge is one with the step
  before it, as the unit stands on nothing between them. A sighting in a fall onto another unit, which the reference judges after
  the next step, a floor that a unit has burnt through and a reaction to a large unit's standing up that would still hit
  it bring the next step too. In these rare cases a click takes effect a step later than in the reference, where a jump that is
  cancelled falls back to the ladder.
- *The rest of a walk is never refused for what stops the whole one* (time units, energy, the reserve, a blocked tile): it ends
  there with the same reason and warning. A route that the host would not tell is refused (`battle.walk-route-invalid`).
- *A strafe to the next tile that goes a longer way round* is walked a tile a command too: the rest tells that the unit keeps its
  facing (`KeepsFacing`), as the directions do not.
- *A click while a UFO's door opens* does not keep the unit outside when something else opened it (the unit's own right click,
  say) and it is before the walk's first step, as the client learns the way with that step; nor when the step comes in the
  command of the one before, as above.
- *Two separate UFO doors on one step* (of a large unit, or a diagonal one) open one after the other in a walk that goes step by step, as in the
  reference; in a walk that is one command (the AI's) they open together, and the unit waits half as long.
- *A turn at the start of a later command is free*, as any turn after the first step is. The host takes the client's word that the
  walk goes on, as players trust each other.

`battle.cancel-walk-unsupported` went with the old client (S23); the Phase 7 records that list it as permanent say so.

**Resources** (S7). The surface sets, panels and vapour tables of `Mod::loadBattlescapeResources` are read when they are first
asked for, as ADR 0049 has it for the other images, and within a set a mod's image is read when one of its frames is. The
reference reads whole sets, the most of them while loading. Rosigma's packs name some 416,000 frames, 507 MiB once decoded,
of which a battle draws a small part. What differs:

- A mod's image that cannot be read fails when one of its frames is drawn, and for that image alone; the reference stops at
  the set. An image of a folder is read with the set, since an unreadable one leaves its index to the next and a line in the
  log, as in the reference.
- What stops the reference's start stops the application's: before its menu it looks for each game file that `Mod` opens by
  name for a set or a surface (their presence, not their content) and reads every frame that `Mod::modResources` asks for
  (`HANDOB.PCK`, `FLOOROB.PCK`, `BIGOBS.PCK`, `UNIBORD.PCK` and the geoscape's backgrounds), as the reference does with
  `lazyLoadResources` on. A mod's image there of which a later pack replaced every frame is not read. A build of rules alone
  has no such check: there a missing file is the reference's exception at the first use (ADR 0049).
- The stop for version 1.0 data is the reference's, at the load, but it reads only the number of offsets in `CHRYS.TAB`.
- `battleHairBleach` leaves out a frame that a short file lacks, where the reference reads a null one. The option is read at
  the load, as there.
- An armor of `deathFrames: 0` or less collapses in one frame. The reference loads it too, and then divides by zero (`UnitSprite::draw`) or never ends the collapse (`BattleUnit::keepFalling`). A script reads the rule's own number.
- A `transparencyLUTs` value outside 0 to 255 stops the load, as the reference does at its default validation level.

**Drawing.** The order of `drawTerrain` is ported, as are its offsets, shades and masks. The port draws a frame from the
model at that moment; it keeps no reference to the host's state. What the drawing needs beyond what a side knows (S11):

- *Undiscovered terrain.* The reference draws the parts of a tile that the side has not discovered, in black, and they hide
  what lies behind them. So a side is told their shapes: `QueryDarkTerrain` gives the object of each undiscovered part of an
  undiscovered tile and whether its door is open. It is the one exception to the rule that a side is
  told only what it knows. A modified client could read the map from it, as could one of the reference from its save,
  which is accepted (ADR 0037, "Trust between players"). A change of
  such a shape is told at once (`BattleDarkTerrainChanged`, S12), so the shape of a wall destroyed out of sight goes as in the
  reference. The event names tiles and shapes only, not what changed them.
- *What a side knows of a place.* A black shape counts only while the side does not know what is in its place, be it nothing: a
  view says which walls the side knows (`KnownWalls`), and with the floor it knows all. A tile with nothing to show is in no
  view, so `BattleSightChanged.BareTiles` tells what the side knows and sees of it when that changes, which the fog of war asks
  for too: its colour passes from such a tile to the next.
- *Items on an undiscovered floor.* The reference draws the top one's sprite in black too, and many reach beyond the tile's
  floor. `QueryDarkTerrain` gives the frame of `FLOOROB.PCK` and the terrain level that moves it, and neither the item nor its
  type. A change of it is told as the terrain's shapes are.
- *The light behind a door.* `getWallShade` reads a neighbouring tile that the side may not know. The view of a door carries that
  shade (`ShadeBehind`), and a change of it is told with the door's tile.
- *The top item* is chosen by the host (`Top`), since the weight of a loaded weapon counts the ammunition in it, which a side is not told.
- *The shade of the air* (S13, S14). A unit on a slope or stairs is shaded between its tile and the one above, and one that moves between its two tiles and those above them; a thrown item is shaded with its tile, and scripts ask for the shade (S24). Such a tile is often empty and so in no view. What a side knows of a tile (`BattleTileSight`) therefore has its shade where the side knows its floor, and
  a change of it is told as for any tile, for an empty one in `BareTiles`. Where the side does not know the floor, it counts as dark, as in the reference.
- *A unit that moves* (S14). The host tells whole steps, and where the unit is between two tiles is the client's (`BattleUnitMotion`), as is which unit's walk is played (`Map.MovingUnitId`). The height of ground of which the side knows no part, which such a unit may come to, is that of its black shapes, or none.
- *The marks over a body* (S14). The view names the mark, not an image. The overview names the rule of the battle's enviro effects, whose image the client finds in its own content (ADR 0037, rule 11). The reference draws the mark of a body on an undiscovered floor in black, so `BattleDarkItem` has the mark; it says that such a body lies there, and not whose.
- *The breath* (S14). The reference keeps the bubbles in the unit and draws them at random outside the battle's stream; no rule reads them and no save has them. They are the client's, so two players see them at other times. The chance is 105 less the unit's morale, and a stranger's morale is in no view, so the view of a unit whose armor breathes bubbles has that
  chance for whoever sees it (`BreathChance`). It tells an observer what the reference shows by how often the bubbles rise.
- *A unit that the side is not shown* stands in no one's way: where it stands above a unit that is shown, the reference draws nothing of the lower one inside the upper tile (`Tile::getOverlappingUnit`), and the port draws it, as the client knows of no unit there. The reference then draws up to 16 rows above the lower unit's own tile, so what it loses is only what is higher: the top of a unit on a slope above -16. Drawing it as the reference does would tell
  the player where a hidden unit is.
- *A drawing routine that is none* (`drawingRoutine` outside 0 to 22, S13). The reference reads past its table of routines, which is undefined. The port refuses the drawing with a message that names the armor and the number, as the reference does for a sheet that lacks a frame.
  A frame that `SMOKE.PCK` or `DETBLOB.DAT` lacks for a unit's flames or its arrow, where the reference follows a null pointer, is left out.
- *The black item* on an undiscovered floor has the rule's sprite, not that of its script: the side is told neither the item nor what its script reads.
- *The panel follows the battle* (S16). The reference calls `updateSoldierInfo` after each change. The panel here compares the selected unit, the battle's events and the options at each think, and asks the host (`QueryUnitInfo`) only when one of them changed. The numbers, the items in the hands and the kneeling are the client's model's; the maxima, the name, the soldier's look and the
  special buttons are the host's. While the host runs a command it answers nothing: the panel then keeps the last answer of the same unit, and of another unit it shows the numbers without a name or a rank.
- *A soldier's stat string* (S16). The reference keeps it in the soldier and, in the name, in the battle's unit. It works it out anew only at a load, after training, a dogfight and a debriefing, and for a new battle; the unit copies the name when it is made or the soldier is renamed. The port works it out from the soldier when the panel asks. So three things show at once that the
  reference shows after the next of those calls or the next load: the stat string of a soldier who was hired or transformed since, stats that a script writes to the soldier during the battle, and `psiStrengthEval` changed in the options during the battle. The save has neither copy, so in the reference a load alone changes the name. Copies in the port would be state of the host that no save has, and a battle that goes on would differ from
  the same battle loaded. After a load both show the same.
- *The palettes of the environment* (S16). The reference writes the new colours into the mod's own palettes and restores them after the battle, those with a backup only. Here the content never changes: `ScreenContext.ChangedPalettes` has the battle's palettes for every screen, a new battle's screen sets them anew, and `ResetPalettes` empties them. The order is the reference's (by name), so a palette
  that took another's colours passes them on. A palette that no mod has is passed over.
- *The panel's picture* (S16). The reference draws `TFTDReserve` and the links' button into the mod's `ICONS.PCK`, once for the program. Here each screen draws them into its own surface, and the links again when the options over the battle switch them. The step of the health bar's blinking is the screen's too, not the program's.
- *The battle's play* (S17). The reference's state machine runs an action while it is drawn. Here the rules have finished it, and its events are played one after another (*The sequencer*, below); those without an animation are shown at once. While an action of the player's own is shown a press does what it does in the reference, as decided above. What a press does while another side or player acts, or a soldier that panics as the turn opens, is an option (*A press while others play*, below); the keys of the options and saves work at any time, as the reference's options button does. Ctrl, Alt and Shift alone are no press, and neither is a notch of the wheel (S24): it changes the level in another side's turn, where the reference's cursor stays, and does nothing in an action of the player's. The map's animation goes on while the
  battle is busy, where the reference stops it (`animate(!isBusy())`) because its states redraw the map themselves.
- *What is said of a refusal* (S17). A refusal has the reference's warning where the reference has one. Of the others it says nothing, and neither does the port, but for what the port cannot do yet: its code is shown on the panel. When the reserve stops a walk at a door, the warning comes at the walk's end instead of at the door.
- *The special weapon's button during an aim* (S17). The reference ends the aim and lets the click through to the map below the button, which then walks the unit there. The port keeps the click from the map, as the reference does for every other click on that button.
- *A key that two buttons share* (S17). As in the reference the surface that was added last gets it first. Once one has opened a window the others do not get it, where the reference goes on and may open a second window over the first.
- *The way of moving* (S17b). The client names the keys and the host decides between a run, a strafe and a walk, as only the host knows the whole path and the armor. The option `strafe`, with which the keys count, is
  the player's own: the client reads it, and the host takes what it asks for, a walk and a turret's turn alike.
- *Whose `strafe` a turret's sight follows* (S17b). With the option a unit with a turret sees where its turret looks, else where its body does (`calculateTilesInFOV`). In the reference both uses of the option are one player's. In the port the sight is the battle's and goes by the host's option, as all its rules do: each side has one sight, which players with different options share.
  So where a remote player has the option and the host does not, Ctrl turns the turret and the unit goes on looking where its body does. In single player the two are the same option.
- *A turn during the aim of a launch* (S17b) ends the aim as in the reference, and the waypoints' numbers and the launch button go with it. The reference clears the action's waypoints but leaves the numbers on the map and the button, whose press then reads the first of no waypoints (`launchAction`), which is undefined.
- *A path over tiles that the side does not know* (S17b). The reference works out the whole path and draws it on every tile whose floor is discovered. The host tells the steps before the first tile that is not (for a large unit all the tiles it stands on count), what they cost and the direction in which the path goes on
  (`BattlePathView.GoesOn`), as the last arrow shows it. Known tiles behind an unknown stretch stay blank, since their numbers would tell what the stretch costs, and so do the known tiles of a large unit's first step that is partly unknown, as its cost follows from all its tiles. The reference asks each tile by itself (`Map::drawTerrain`) and draws both.
- *The preview is what the walk will do* (S17b). The reference works the markers out from the keys once more (`refreshPath`), so with Ctrl and Alt and an armor that does not run they may show the cost of a strafe or a sneak where the unit walks; and after all time units were given up they stay as they were. The port shows the walk's own path at each moment. A preview does not change the way of moving that the
  next move up or down takes, which in the reference it does even when it was cancelled.
- *The touch buttons after a refused end of the turn* (S17b), which the reference cannot have, come back. And a touched button stays touched while the options are open, where the reference makes the screen anew.
- *A refused end of the battle* (S17), which the reference cannot have, is shown on the panel, and the next press tries again.
- *The sequencer* (S19) plays one event at a time, a call of the reference's `think` at a time. So units that fall together fall one after another. A turn that the reference makes within one call (a reaction's, a melee attack's, a spray's, the AI's at a walk's end) is told as such (`UnitTurned.AtOnce`) and not played.
- *Shots and throws* (S20). The side is told the voxels that it saw and how many it did not see before, between and after them (S22). The projectile takes its time for those too, but is not shown there, nor the particles of its tail that are there, which the reference draws over any tile once it sees the first.
  What the shot changed (the item that left the hand, the ammunition, the light) is told after the flight; only the thrown item is out of the unit's hand while it flies. Whether Alt is held is asked at each shot of a burst, in the reference at its start. A burst that something stops early lowers the weapon with what is shown next.
  The right button brings the projectile in the air to its end (`ProjectileFlyBState::cancel`), when it is pressed. Until 2026-12-25 any press showed the end of all that was left of the player's own action, so that a stray click hid a whole burst whose time units were spent.
- *Impacts and deaths* (S21). What an attack did is shown when its impact begins, as in the reference, but with it also what the host tells in the same breath: a grenade is gone from the tile at the beginning of its blast, in the reference at its end. An impact on a tile that the side does not see takes its frames' time (S22). The camera comes back in the call that begins what comes next, in the reference in the last call of the attack.
  Of X-COM's units that die one after another in the aliens' turn every one is shown; the reference has one flag for them, which the first that is down clears (`setUnitDying`), so that the hidden movement's message may cover the others.
  The aliens' victim of a mind control is named to X-COM's players as in the reference's infobox, seen or not (`PsiAttackNoticed`). Of several units that turn as they die each does so at its own interval; in the reference the one that the last state's constructor set holds for the first.
- *Another side's turn* (S22). The host has worked out the whole turn before its first event is shown. The hidden movement's message with its bar stands on the screen while it thinks, before the aliens' own turn screen, and again where the reference has it: when neither the AI's unit, nor a projectile where it is, nor an impact is seen, and nobody of the player's side is dying.
  The camera goes to the AI's next unit only when the side sees it. The reference goes to a unit out of sight as well, behind the message, and then shows whatever comes into sight from there; the port, which does not tell where such a unit is, goes to it when it comes into sight off the screen, after the animation that showed it. A step or turn that nobody sees is not told and takes no time, where the reference takes two calls for a step; a shot, an impact, a death and a blow do. A blast is shown to every side, as the reference shows any big explosion.
  The AI's unit, or that it is one out of sight, and the progress are an event (`AiUnitSelected`), which a side gets whose opponent the AI plays; a turn that another player plays has no message, and the map stays as the side knows it.
- *Vapour* (S20) is drawn from the client's own random numbers, as in the reference (`RNG::seedless`), so no two players see the same cloud. The mod's scripts get the shot's items by id and type, since a side may not know the item.
  No vapour is left where the side does not see the shot; the reference draws the trail back to a shooter that is not seen. The way before the first voxel seen and after the last counts in the distances by the length of the voxels between them, as only their number is told (S24).
- *The panel tells what was shown* (S19): its numbers and the units in sight stay those of the last step while the rules are further.
- *A walk of the player's own* (S19). The right button cancels it when it is pressed, on the panel too, where the reference waits for the release over the map. The host has taken the first step by then, so it is always shown and paid, where a click before the reference's first call ends an unturned walk without one. No other press changes the walk. A window that opens over the walk holds it, and it goes on afterwards. Another player sees each step begin from rest, a call later, as the next one is not known yet.
- *Night vision and brightness in a session* (S18). They are each player's own view, as nothing in the rules depends on them, but the save has one place for them: the last player who chose is the one it keeps. Only X-COM's viewers are told what is kept.
- *The night vision shows at once* (S18). Each step of the fade draws the map anew; the reference shows it with the next step of the animation.
- *The options' OK does not make the screen anew* (S18), but the vision, the levels shown and the environment's palettes start as if they did: what no option keeps is gone, and the threshold is asked again. While the host thinks through another side's turn it cannot say what is kept, so all this waits until it has done; a vision chosen in that time is kept then too, by the options of that moment. Their Cancel leaves the view as it is, as in the reference, which makes no new screen then.
- *The quick mode* (S18). The reference writes a 1 into `battleXcomSpeed` or `battleAlienSpeed` and remembers the old value beside it. The port leaves the options alone and keeps the mode beside them, so that the options' screen shows the player's own speed and the file never gets the 1.
- *A press while others play* (2026-12-25, the maintainer's decision). The reference takes no press then but the right button, which brings a projectile in the air to its end, and Ctrl and S. The port has an option of its own, `portOthersPlayPress`, on the advanced options' page (in the port's own list since 2026-12-31, ADR 0046): 0 is the reference's way; 1, the default, turns the quick mode on in another side's turn, as Ctrl and S do, so that it ends with that turn or with Ctrl and S, and otherwise (a soldier that panics, another player's unit) speeds up only what is being shown; 2 does at once all that is still to be shown, up to the next window, as every press did before. With 1 all of it is still seen, and shots, explosions and deaths keep their time, as in the reference's quick mode. With 1 a click counts also while the host thinks between two things that are shown.
- *Ctrl, Shift and Del* (S18) clears the time units of the sender's own units; the reference, with one player, those of the whole side. In another side's turn it does nothing, where the reference would clear the aliens'. The personal light is the battle's, so any player of the side turns it for all, and the command says on or off, so that two players who press at once ask for the same.
- *Alt and C* (S18) gives a marker in X-COM's turn only and not while something is shown, where the reference does it in any side's turn. It changes the saved battle, so it is a command as the others, which the host takes in the turn of the sender's side; and nothing draws the marker, there or here.
- *The held key of the night vision* (S18) does not end what is being shown, unlike every other press.
- *The animation.* The frame goes on from the save's; what is drawn after that is the client's count. The parts' steps start at 0 at
  a load, as in the reference.

## Consequences

- A blast on a large map raises hundreds of map events in a batch. They are small records, but the cost of a turn is
  measured before and after (S3 to S4b), on the private battles.
- The visible-change event makes a side's knowledge explicit, so the audience tests must show that no event names a tile
  or unit its side does not know.
- The values' event makes every change of a unit's numbers a raise site; the comparison of the model with the next view
  finds the ones that were missed.
- Script-driven sprites that depend on hidden objects read null where the reference reads the object. The reference
  draws only what the player sees, so the difference is in a script that looks beyond it.
- The battle's screens leave the geoscape's navigator before branch 7 rebuilds the geoscape.
- An added binding in a mod's presentation script needs a view field in the port, not only a script binding.
