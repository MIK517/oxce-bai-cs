# ADR 0056: The battle's screens and the inventory: commands, layouts, the hit log and auto combat

Status: accepted for Phase 8 (branch 4 planning slice, 2026-12-26). Implemented by Phase 8 branch 4 ([Phase 8
plan](../phase-8-plan.md#branch-4--battle-screens-and-inventory)), which records what it changes. Builds on [ADR
0037](0037-host-authoritative-session.md), [ADR 0038](0038-battle-aggregate.md), [ADR 0049](0049-presentation-layer.md),
[ADR 0054](0054-menus-saves-and-options.md) and [ADR 0055](0055-battle-map.md).

## Context

The rules of the inventory run (moves, loading, unloading, priming, the smart Ctrl click), behind a 640x400 screen.
Reading the reference's screens against the port shows what is still to be decided:

- `InventoryState` changes the battle directly and settles it in its destructor: gravity on the selected unit's tile, the
  items' light, the field of view. The port has no close command, so it settles after every single move (audit BA5).
- The reference keeps a copied template in the screen, a global layout in the campaign and a personal one in the
  soldier, and applies all three with the same function. The port refuses all five flows.
- The armor change, the avatar and "ground to base" of `InventoryState` need its `_base`. Every battle opens the inventory
  without one (`BriefingState.cpp:292`, `BattlescapeState.cpp:1267`); only `CraftEquipmentState.cpp:1026` and
  `SoldiersState.cpp:723` pass a base. The plan gave the armor change to this branch.
- The hit log is one text for the whole battle, in the player's language, appended to by the rules (`TileEngine`,
  `ProjectileFlyBState`) and by screens (`ActionMenuState`, `NextTurnState`). It tells of hits nobody of the side saw.
- `autoCombat` is a global option that the battle itself turns off and a key turns over. The AI then plays the selected
  unit in `BattlescapeGame::think`, one action a call, and ends the turn when it finds no further unit.
- `DebriefingState`'s OK opens a chain of windows, of which the stores, containment and event windows belong to branches 9
  and 7.

## Decision

**The inventory is open on the host while its screen is.** Two commands, for a unit of the sending slot: one opens the
inventory (`cancelAllActions` in a running battle, the ground of the unit's tile), one closes it. While a slot has it
open, a change is applied and told at once, but the battle is settled once, at the close, as `InventoryState`'s destructor
does it: gravity on the tile of the unit that is selected then, the items' light, the field of view, and what falls and is
seen after it. The open state is the slot's, is not saved, and never waits for a client. It stays open over the commands
the screen itself sends:

- the previous and next unit (`SelectNextUnit` with `InventoryOnly`), among the units of the sending slot; it
  becomes the unit the inventory is open for;
- the moves, automatic placing, loading, unloading, priming and unpriming (also as `PrimeItem` and `UnprimeItem`);
- the layouts, clearing, the automatic equipment and the rename.

Any other command of that slot that acts in the battle (another selection, a ready key and a reload too), the end of its
turn, a save and the slot's leaving close it first, for the unit it is open for. A change without an open inventory settles
by itself, as now. Another player's units and views are not held up meanwhile. The commands of the list keep it open for the
unit it is open for only: a change for another unit of the slot is on another tile, which the close would not settle, so it
closes it first. A close that comes before another command is told even when that command is then refused. The end of
the turn is the exception: it closes every slot's inventory once it is not refused, and a refused one leaves them open.

**The screen holds what the reference's screen holds.** The item on the cursor, the arrangement and page of the ground, the
search text, the copied template and the last global layout's index are client state. The host hears of an item when it is
put down. The ground has no positions in the rules (as before); `Inventory::arrangeGround` is the client's. The host
says which items make one pile, since that is a rule about their ammunition and charges (S6). Three results differ from
the reference, whose own code cannot be meant:

- An item wider or taller than the ground takes a whole page; the reference looks for its place for ever, or reads past
  its table.
- A ground that begins at the screen's edge has one column, where the reference divides by 0.
- What a move costs is on the labels in a running battle only. The reference also shows it before the battle once the
  ground is arranged while an item is held, though nothing is charged there.

As built in S7: nothing is shown before the host has answered. The reference moves the item and lets it go in one step; here the pointer goes on holding it until the answer, and only then does it lie at the place where it was
dropped, which is the client's own and stays until the ground is arranged. A refusal thus has nothing to take back.

**One operation for every layout.** A layout is data: item type, section, position, loaded ammunition, fuse, whether it is a
fixed weapon (`EquipmentLayoutItem`), in the shape `SoldierLayoutItem` has already. `_createInventoryTemplate` and
`_applyInventoryTemplate` are rules; a command says where the layout comes from or goes to:

- the copied template travels in the command (from the view the client has, or back to the host). The host treats it as
  untrusted, since `_applyInventoryTemplate` (`InventoryState.cpp:1421`) takes position, ammunition and fuse unchecked from a
  layout its own code made. Before any change it refuses a layout with too many entries, an unknown section or type, the
  ground as a section, or a fuse below -1 (not primed). The fuse
  is not checked against the item's fuse type, as the game itself sets others: the automatic equipment sets 0 on a grenade of
  any type (`preprimeGrenades`, `BattlescapeGenerator.cpp:1458-1476`), and a script -1 to 100 on any item
  (`setFuseTimerScript`, `BattleItem.cpp:1470`). It has no upper bound: a map block's `fuseTimers`, `fuseTimerMin` and
  `fuseTimerMax` set any number of turns the mod writes (`BattlescapeGenerator.cpp:2283`, `:2323`, `:2348`), and a long fuse does
  no harm. A `fuseTimers` range below -1 means nothing; a layout with such an item is refused, an accepted limit.
  An overlap is no refusal: that item stays on the ground, as in the reference. As built in S4: the bound is 1,000 entries; an
  entry must say rightly whether its item is a fixed one; a fixed weapon's place is only compared with the places of the unit's own, so it is not
  checked. A place that the item may not have (section or cells) and ammunition for another slot than the one that a load puts it in (`getSlotForAmmo`) are no
  refusals either: a battle can hold such an item after the mod changed, since neither a load nor a new battle's layouts (`placeItemByLayout`) ask, and a copy
  names it. The item stays on the ground, and the layout is told as incomplete, where the reference would place it: the place is a client's word, a move by hand
  to it is refused too (`canBePlacedIntoInventorySection`, `fitItemInSlot`), nothing is lost, and only a mod changed under a save leads there. A global or a personal
  layout is the host's own, so its places are not asked, as in the reference, whose new battle places the same entries (S5). In any layout, a weapon is not reloaded, and stays
  on the ground, told, with ammunition for another slot than a load puts it in, as a new battle's layouts (`setAmmoPreMission`) and a load by hand do not either; the reference
  would load it, and could match one clip for two slots that both take it. A weapon that still holds just what the entry names is taken as it is. Ammunition
  named for an item that takes none, or that the mod does not have, is no refusal: the item that takes none is placed and nothing is told, as in the reference; a weapon is told. The layout to copy comes from a query of its own (`QueryInventoryLayout`), as which items it leaves out is a rule.
  A hand has one cell: whatever cell a client names for it, in a layout or a move, is 0 and 0, as the reference compares only the section there (S21).
  An item left on the ground by an overlap is not told as a missing one. It
  takes nothing but what lies on the unit's tile or is carried, as the reference does;
- a global layout is named by its index, a personal one by the soldier. The host reads or writes the unit's inventory
  itself.

A name is text a player wrote: bounded, stored and shown as it is, never translated or parsed. The bound is 100 characters, of those that the
reference's field takes (`TextEdit::isValidChar`), which itself is bounded by its width in pixels (S4). The five refused values of
`InventoryFeature` go; each flow has a command of its own.

In a running battle the host refuses all of these flows but two: saving a global layout, and the rename. Loading a global
layout, saving and loading the personal one and the number keys (Ctrl to save, too) check `_tu` in the reference. Copying,
pasting, clearing and the automatic equipment have no check there; they cannot be reached, because their keys hang on the
two template buttons, which `_tu` hides (`InventoryState.cpp:283-291`, `:313`). `btnInventorySaveClick` (`:1115`) has no
check and its key is on the OK button, so the save window does open in the battle. Showing the personal layout changes
nothing and is allowed.

**Global layouts are campaign state**, in the save keys `globalEquipmentLayout{n}`, `...Name{n}` and `...Armor{n}`, and read
from the starting base's `globalTemplates`. All players of a campaign share them. The option
`oxceMaxEquipmentLayoutTemplates` (20 unless it is 10 to 50 in tens, `Mod.cpp:2483`) says how many the lists show, the
number keys reach and the save window writes. A save keeps all fifty (`SavedGame::MAX_EQUIPMENT_LAYOUT_TEMPLATES`): the
reference reads and writes only as many as the option says (`SavedGame.cpp:705`, `:862`), which would lose layouts to a
changed option and is not a rule of the game.

As built in S5: the host refuses an index outside the fifty. The armor kept with a layout is asked for by the command, as the save window's two buttons and the client's
`oxcePersonalLayoutIncludingArmor` do. A stored entry whose item or section the mod does not have is left out untold, as a load leaves it out, and so is one on the ground, whose item stays there. As in
the reference, a layout always keeps its fuses and the inventory without a base always sets them; `includePrimeStateInSavedLayout` decides whether a new battle sets them, and with a base also whether a right click does (branch 8).
Two queries show the global layouts and a soldier's personal one, both in a running battle too.

**The armor change moves to branch 8**, with `initUnit` at its call site, `SoldierArmorState` (`SA_BATTLESCAPE`), the avatar
and "ground to base": without a base the reference does none of them, and the inventory with a base is branch 8's. This
branch saves and shows the armor of a global or personal layout (`oxcePersonalLayoutIncludingArmor`) and changes nothing on
loading one, as the reference without a base. `ExtendedInventoryLinksState` and `InventoryState` take what branch 8 needs
as a parameter (in base or not), so it adds callers, not a second screen.

**The inventory's rules are a class of the runtime** (BA1), as the map and sight are since ADR 0055: with the battle's units
and items as its input, moves, ammunition, layouts and the settle at the close as its operations. The generator's
automatic equipment and the screen's are the same function (`BattlescapeGenerator::autoEquip`), for all units or one. The
reference's function first tries each item (`addItem` with `testMode`), but loads a clip into an empty hand weapon even then, and next, when that clip has the
best score, puts it into the other hand's empty weapon or a section too: in two places at once. The port loads in the try as well, so each empty hand weapon gets the clip it gets in the
reference, but a clip that is loaded is not placed again (S4). It still counts as the item that the unit gets in that pass, so the other units' turns in that pass are the
reference's; the pass counts as one in which an item was given, also where the reference finds no room or strength for the second place and may stop there. The second copy
also takes cells and strength in the reference and lowers the score of the next clip of its type, so in later passes a soldier of the port can take an item that has no room there, or take the
items in another order. A section
without a move cost to a hand, where the reference reads past its table, counts as 0 for the choice, as for the AI's pick-up (ADR 0042). The
campaign's battle forwards are made from the runtime's registry instead of written by hand; a command's answer without a
battle is stated where the command is registered.

**The hit log is the client's, made from what its side is told.** So it says nothing of a fight that the side neither
fights nor sees, where the reference does: a side's knowledge is guarded everywhere else (ADR 0050), and such a line names
nobody and helps little. As in the reference it is not saved and starts empty after a load. Its lines:

- New-turn texts and the weapon chosen are known to the client.
- **A hit's size** (none, up to a fifth of the health, more; health and stun together) comes with `UnitHit`, to the
  attacker's side and to every side that sees the unit hit. A hit without an attacker (fire, a terrain blast) has no size
  (null) and no line, as `TileEngine::hitUnit` logs only `if (attack.attacker)` (`TileEngine.cpp:3607`). A hit by an attacker
  the viewer does not see has its size and its line: `AttackerId` is -1 in both cases, so the client goes by the size alone.
  When the attacker's side does not see the unit hit, it is told the size and its attacker only: `UnitId`, the health lost and
  left are -1 and the burn 0, where that side got no event at all before.
- **"New shot"** is written for each `UnitFired` whose shooter or any part of whose flight the viewer is shown. `UnitFired`
  reaches every viewer; one with `UnitId` -1 and an empty `Trajectory` is skipped. A melee strike writes it for each
  `UnitMeleeAttacked` the viewer gets, but for one on terrain or in close quarters combat (`TileEngine.cpp:5354-5362`); a
  strike that is only heard (`BattleSoundHeard`) writes nothing. A hit told without its shot writes its result alone.
  When X-COM shoots on after a line of another faction (its reaction fire, or a hit by it), the log is first cleared into
  the turn diary and starts again with the weapon last chosen, then "new shot" (`HitLog.cpp:76-84`). The client knows its own
  units, so it knows whether the shooter is one, and takes a line whose attacker or shooter is none of them for another faction's.
- **Reaction fire** has an event of its own, raised where the reference logs it (`TileEngine.cpp:3330`), before the shot.
  It is told to the reactor's side, to the side of the unit it is aimed at, also when that side does not see the reactor (its
  ID is -1 then), and to every side that sees the reactor. The line clears the log into the turn diary, unless the last
  line was one too (`HitLog.cpp:68-75`); a side that is not told keeps its log.

**Only a left press chooses a row in the layouts' save window** (the user's decision, S15). In `InventorySaveState` of the
reference any press on a row chooses it, also one that opens no edit, and the buttons then save over that row's layout
under an empty name. Here a right or middle press, or the wheel, chooses none; a right press still takes an open edit away,
and the choice with it. `ListSaveState`, the window for the games, does the same: its reference chooses by a left press only
but keeps the row chosen after a right press took the edit away, and so renames the save to an empty name.

**The experience overview leaves the camera for a body that is carried** (S14). A click on a soldier centres the map on the
unit's position (`ExperienceOverviewState::lstSoldiersClick`), which is -1, -1, -1 for a body in somebody's hands or pack: a
place outside the map, a fault of the reference. The port closes the window and does not move the camera.

**The experience list and overview do not tell where a mind-controlled soldier is that X-COM does not see** (the maintainer's
decision, S21). The reference centres the map on it, which tells a place that the map hides; that is taken for a bug. The
query leaves the place out then, also of a body, and the click closes the window without moving the camera. The soldier
stays in the list with what he has learnt, as he is X-COM's own.

**While the host runs another player's command an inventory stays as it is** (S21; the reference has one player). A click
changes nothing and keeps the held item, a return from a page shows the unit once the command has ended, OK in the battle is
refused with `session.command-running`, as the host would not hear of the close, and the save window stays open with its
name. No edit of the soldier's name begins then, which is told with the same code; what is typed in one that has begun is sent
when the command has ended, also before an OK or a new edit. The windows that the battlescape's keys and links open wait for the
command's end, but in another side's turn they do nothing, nor when the command that ended has ended the turn, also while
what came before the turn's end is still to be shown.

**A player who has nobody to equip before the battle waits in the inventory** for the one who has (S21). When no unit of the side
has an inventory the screen closes at once, as the reference's does.

**OK on a briefing or a crash whose battle is over by then leads to what the other player's finish led to** (S21), and
does not confirm the next battle's briefing unread.

**The hit log has a line for each weapon of other players' attacks** (S21). The reference begins a line where its one player
chooses an attack; here the event's weapon begins it, as no client hears of another's choice. Whose attack it is goes by the
unit that attacks, not by the command that led to it, so a soldier of the player's own that goes berserk as another player ends
the turn has no such line.

**The promoted of a lost base are never listed** (S21). The reference opens no window after a lost base either, but keeps the mark of the
soldiers of other bases until the next window of promotions, which lists them too (`Soldier::isPromoted`).

**What a screen shows comes from a query, checked for its viewer:** the inventory's own side; the enemy's hands, look and
wounds only of a unit the side sees now; a mind probe's values from its event; the experience of the side's own soldiers;
the melee damage preview, which runs the weapon's bonus rules, from the host. The minimap draws from the client's model,
which knows no undiscovered tile, and draws one black, as the map does (ADR 0055). Of the units that only a bug hunt shows there,
a query tells X-COM the place, the side and the size, and no ID (`QueryBugHunt`, S13). The inventory's answer brings what the content's scripts read of the items on the
ground: before the first turn the side knows no floor, so that the battle's own values leave them out (S6). It names an
item that is not researched an artifact, but still tells its type, which the client needs for the picture. The damage of an
item in the inventory is a query of its own, asked for the one item under the pointer: it runs the weapon's bonus rules (S8).

**Auto combat is a switch of each player's slot in the battle.**

- It starts at the option `autoCombat`, off if `autoCombatEachCombat` is off (when a battle starts and when one is loaded,
  `BattlescapeGame.cpp:196`), and goes off at each new turn of the side if `autoCombatEachTurn` is off (`:691`). The key's
  command turns the sending slot's over. The reference changes the option itself in all three places, so the slot is told
  of every change of its switch, by the key or by the rules, and its client writes its own option then: a switch that a new
  turn turned off is off after a load and in the next battle too. In single player this is the reference's behaviour. With
  several players, one does not hand over another's units. When the rules turn the switches off they tell every slot, also
  one whose switch was off, as its client may have an "on" that it has not sent. The client writes its option when the event
  is shown, so a new turn turns it off after the aliens' turn was seen, as in the reference; what no screen shows, because
  the battle ended meanwhile, counts at once. A load raises no event that a client hears, so the client compares its option
  with the switch (`QueryAutoCombat`) whenever it opens a battle, a loaded one or not.
- What a client writes becomes the campaign's option too, once no command runs, so the next battle's switches start from it.
  With several players that is the host's option alone (`GameSession.FollowAutoCombat`).
  A mod that fixes `autoCombat` sets it when the mods load, and not again with each campaign that is opened, as its other
  fixed options: the reference has one variable, which the key changes after that.
- A press of the key during another player's command or another side's turn changes the option at once; the switch's command
  follows when the host is free and everything heard is shown. If the stage is over by then, the next stage gets the choice,
  unless the rules turned the switches off at its opening.
- The options screen is a fourth place that changes the option, and the reference reads the option at every think
  (`BattlescapeGame.cpp:230`, `BattleUnit::isAIControlled`), so a change there acts at once. A client whose `autoCombat` changes in
  the options during a battle sends the switch's command with the new value. The host's change of its options
  (`GameSession.SetOptions`) sets no slot's switch, so it does not reach another player's units. The command therefore names the
  value, on or off; the key sends the other one.
- Which units the AI plays then is `BattleUnit::isAIControlled` over the slot's units. The per-unit flag and "Leeroy
  Jenkins" are the unit's, changed by a command (`SoldiersAIState`), and do not change the soldier (the reference's neither).
- **The AI plays the selected unit, not a list of units** (`BattlescapeGame::think`, `:230`). The selection is the client's,
  so the command names the unit it has selected, or none. The host plays one think and its action for it, or, when the unit
  is done or none is selected, moves the selection on as `handleAI` and `think` do (`selectNextPlayerUnit` with
  `checkReselect`, over the slot's units) and answers with the unit to select (`UnitSelected`).
- **A unit the AI does not play is not skipped.** `selectNextPlayerUnit` does not look at the per-unit flag, so such a unit
  can come up. The run then waits: the client sends no more, and the host refuses the command for it. The player plays the unit and
  selects another; the run goes on when an AI-controlled unit is selected. `AiUnitsOnly`, which leaves out a player's units,
  is not this run.
- The client asks for the next think when the last one's animation has ended, as it does for a walk's steps (ADR 0055), so
  the switch, a window or the end of the turn takes effect between two actions. The AI's counters are the slot's, so that
  two players' runs do not disturb each other or the enemy's turn.
- While the AI plays the player's units, the pointer stays and each button and key that does not ask `allowButtons` in the
  reference works: the level and layer buttons, the buttons of the units in sight (left button), the options, the map's drag,
  and Ctrl with B, C, E, F, H, M, S, Home and End. A window that asks the host, by its key or by the extended links, opens
  after the step that the host thinks of, and holds the next one. Any other press is one while others play
  (`portOthersPlayPress`, ADR 0055), and one that skips or ends what is shown is no click on the map when it is released.
- Not as in the reference while the AI plays:
  - The right button does not stop a walk of the AI (`UnitWalkBState::cancel`, after which the unit thinks again). A walk is
    one step of the AI here and stays whole (ADR 0055); the button ends only a projectile's flight.
  - Alt and C does nothing: it names a place, and the rules are ahead of what is shown (ADR 0055). Ctrl, Shift and Del names
    none, so it takes the time units between two steps, and does nothing if the step before it ended the turn.
  - Ctrl and X, which mutes the units' answers, is branch 5's; until then it does nothing.
  - A window of Ctrl and B, E or M, or of the links' Briefing and Notes, that is asked for in the step that ends the turn, or after it while the
    step is still shown, does not open: the host has thought the aliens' turn through too, as the two are one run, and
    would answer with the time after it. The list of the AI's units, whose key works in any side's turn, does. Of two
    windows asked for in one step the last one counts; the time units that Ctrl, Shift and Del takes go all the same.
  - A key that both the list of the AI's units and a window have opens the window alone; the reference lays the list over it.
- The aim of a weapon stays while its unit stays selected, with its cursor, as `_currentAction.targeting` does. It ends with
  another selection, without the weapon, after a launch by the AI, and with the turn. A throw by the AI takes only the mark of
  `battleConfirmFireMode`, or a spray's last waypoint, if there is one, and the aim stays (`BattleViewModel.EndAimAfter`). In the reference it also stays when another
  unit is selected, so that a later click fires with a unit that is not selected; here an aim is the selected unit's. A
  skill's aim ends at each step, as the host drops it (`EndSkillAims`).
- A save holds no switch. When one is written the client takes what the rules did to its switch by then, although the
  turn that did it is still to be shown, or a load would have the AI play a turn that the option had ended.
- The turn ends, without the confirmation, only when that selection finds no unit at all, the ones the player plays
  included. With several players on the side it does not end while another one has a unit that can be selected: the player is
  told that the AI has finished (`AutoCombatFinished`), and the last player to finish, or an `EndTurn`, ends it.
- An action that did nothing gives its player the reference's warning (`popState`) by an event of its own (`AiActionStopped`).
  The event reaches the unit's whole side, as `UnitAttackStopped` does, and a client warns of its own units only.
- A step that the host refuses is not asked for again before something changed: an event, the selection or an option.
- `aiCheatMode` is the hostile side's alone: it is 0 for X-COM's units whatever the option says, and such a unit cheats on
  movement only by its own unit rule (`BattleUnit::aiCheatMode`, `isCheatOnMovement`, `BattleUnit.cpp:6307-6326`). So the AI
  finds enemies by X-COM's sight and memory. Its events go through the same audience tests. The player's side has no hidden
  movement screen.

**The debriefing** is rebuilt over `MissionDebriefReport`, which has its data. The chain after OK keeps the reference's order.
This branch ports the promotions, the commendations, the dead's commendations and the missing items; the stores, containment
and event windows stay in the 640x400 `BattleAfterScreen`, which holds nothing else then, until branches 9 (stores,
containment) and 7 (event); the later of the two deletes it. Its base class `BattleScreenBase` is also that of
`BattleEndingScreen`, which stays until branch 11's videos, so the last of the three branches deletes it. Buttons into
other branches' screens (Sell, Transfer, manufacture, purchase, notes, Ufopaedia, diary, music) are drawn and answer with
their owner's code.

**A screen whose opener is a later branch's** is ported here where it is this branch's by the plan, tested in the harness,
and opened by that branch: `BriefingLightState` (the geoscape's target window, 7), `CannotReequipState` from the craft's
equipment (8), `CommendationState` from the monthly report (7).

**Debug displays wait for branch 11:** the hand weapons' numbers in `AlienInventoryState`, the links' button that turns on
the debug mode or kills all aliens, and in the debug mode the mind probe by Ctrl and the middle click, the time units
given back by Shift at the inventory's opening and the unit's ID after its name on its page. Without `debug` that button is the multi-level view, which this branch has.

## Consequences

- Gravity and light after an inventory change come at the close, so an item over a missing floor falls later than it did in
  the port, at the reference's moment. Tests that move an item and look for the fall need a close.
- A slot that leaves its inventory open holds up the light of what it dropped, for itself and others, until its next
  command.
- The commands with a layout are the first with a list a player's client composes; the bounds and their tests belong to them.
- `autoCombat` no longer refuses a battle, so a mod that fixes it on can be played; the AI's rules for X-COM's units run in
  games for the first time and need the AI's tests repeated on that side.
- The hit log of the port can be shorter than the reference's.
