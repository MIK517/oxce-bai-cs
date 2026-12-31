"""Generates docs/refusal-inventory.md: every reason sentence in the strategic and battle code, by class.

A reason sentence is a string literal (plain or interpolated, outside comments) of at least twelve characters that
contains a space and ends with a period, in src/Oxce.Gameplay, src/Oxce.Savegames or src/Oxce.Extensions. Each is put
in one class by the first matching pattern; OVERRIDES holds the hand-reviewed exceptions. A sentence no pattern and no
override places is an error (there is no fallback class), and so is a mark without a decision. NOT_REASONS lists the
sentences that are not refusals. Run with --check to verify that the committed inventory is current.
"""
import io
import os
import re
import sys

ROOTS = ['src/Oxce.Gameplay', 'src/Oxce.Savegames', 'src/Oxce.Extensions']
OUTPUT = 'docs/refusal-inventory.md'
LITERAL = re.compile(r'\$?"((?:[^"\\]|\\.){12,}?\.)"')

CLASSES = [
    ('phase8', 'Phase 8 boundaries (options, screens and inventory flows the implementation plan gives to Phase 8)', r'phase 8'),
    ('hold', 'Modal holds and the ended campaign (reference behaviour: the windows and the game over stop time and input; the port\'s faulted battle, ADR 0038)',
     r'is open|are open|pending|stop the clock|stops the clock|campaign has ended|until it is|answered|still running|has paused time|halted until|'
     r'turn is running'),
    ('invariant', 'Internal consistency checks (a stage, provider, recomputation or registration the code itself guarantees)',
     r'not preflighted|changed after|shadow|more than one|could not compile|disagreed|lost ufos|not reserved|did not stop|'
     r'differs from|failed after|lost its preflighted|was not|^random source returned|registered twice|ordering must be explicit|'
     r'runs? once|has not run|does not end|do not come to rest|did not produce|exact concrete type|published through interfaces|'
     r'interface registration|needs a level from which|opened twice|has no refusal of its own|^the action (has no actor|is not a shot)|'
     r'^a (melee|psi) attack|names no weapon|reported as not placed|is not in the content|from a session event callback'),
    ('bound', 'Port work and range bounds (deterministic execution limits on work, identities and values the reference leaves unbounded; forecast work budgets are marks)',
     r'work limit|exceed|supported range|exhaust|outside the supported|reaches the reference|out of range|outside its range|'
     r'overflow|too many|more soldiers than supported|population limit'),
    ('action', 'Player command refusals the reference also makes (its states disable or refuse the action; the session\'s refusals of a battle with no player unit)',
     r'^required |lift is in use|maximum|insufficient|needs two different|one to four|only to its own base|overlap|conflicts with|'
     r'do not fit|not enough|no free|cannot afford|already|is full|no room|limit reached|in use|place the starting base|is hidden|'
     r'no facility at|does not support autosell|signed an alien pact|requires base abandonment|^no |^cannot |not complete|incomplete|'
     r'was not found|is too low|has expired|'
     # The reference's own message keys and the battle's command checks.
     r'\(str_[a-z_]+\)|time units reserved|^the craft (is|carries|does|cannot)|cannot kneel|cannot be moved|^there is no (path|such)|'
     r'not under attack|no longer (exists|offers)|not the one shown|does not offer|cannot be sold|not purchasable|'
     r"^the unit('s| is| cannot| that)|^the weapon (does|is|holds)|^the item('s| is| has)|^a (launch|spray) needs|^an item with a settable fuse|"
     r'^the body part|^the medikit action|^the attack (could|is)|^units are selected|^another unit stands|^the first step|'
     r'^the soldier is not|^soldier (has completed|does not fit|health|transformation history|type is not)|^this (craft weapon slot|item)|'
     r'^vehicle is not loaded|^item is not a craft vehicle|^select a compatible|^research is (only|permanently)|^production amount|'
     r"^the mod does not let|^the screen's ok|^the prison type would|^a selection |^the (tile to|target tile)|not attached to the session|"
     r'does not control unit|^the destination|^the landing target|^the ufo contact|^the interception does|^that (base|landing)|'
     r'^a craft cannot|not a clock speed|comes from a player|^order contains|^a wing needs|^a sale quantity|not available for this base type|'
     r'craft production cannot be infinite'),
    ('mark', 'Marks: what the forecasts on a promoted tick\'s shadow cannot prove (ADR 0035, "Promotion"), or their work budgets, which are lifted there (ADR 0058); they have no effect, and what the shadow cannot run is a decided refusal of ADR 0045',
     r'forecast|ambiguous|shares|may reuse|unsupported|not supported|requires? world simulation|simulation is unavailable|latitude domain|'
     r'namespace|alternatives|guaranteed|bounded|compiler-owned|dormant ufo|reference the same|unavailable world transition|repair|require'),
    # No fallback: a sentence no pattern and no override places is an error (audit ST4). The families below are content and save
    # checks by their words; anything else is an override.
    ('input', 'Invalid content or save input (the reference throws, crashes or misbehaves; ADR 0036 and earlier decision records hold the choices)',
     r'cannot be negative|must be positive|must be finite|must be nonnegative|non-positive|cannot be zero|must not be zero|cannot be empty|'
     r'cannot be null|not (a )?finite|reversed|inverted|duplicate|does not exist|not defined|undefined|unknown|unavailable|unresolved|missing|'
     r'not found|invalid|corrupt|inconsistent|reads past|the reference crashes|^map generator|^map script|^unit generator|^mcd |'
     r'^map block|^map data|^terrain|^line of fire|must contain|must be an? |must have|must reference|must use|must be in |must travel|'
     r'must be unique|no entry for|^battle item |^battle unit |^route node |^tile |^extension|^entry type|^oxce save|^save |'
     r'^the \{kind\} version|^the \{name\} must|^armor |^item |^unit \{|^craft \{|^ufo \{|^vehicle |^mission zone|^facility \{|'
     r'^inventory \{|is outside the map|outside the 6x6|outside the reference range|outside 0|^the battle has no |^the mod has no |'
     r'^the mod\'s|^the map has|^the reinforcements|names no|has no (map block|battlescape terrain|armor|vehicle|custom deployment|'
     r'craft inventory tile|civilian|spawn areas|personal state|race|player base|valid|table|selectable)|cannot locate|'
     r'outside its (spawn zone|candidate list)|lies (past|outside)|is too short|leave no|repeat levels|needs an alien race|needs its|'
     r'needs the installation|needs logistics state|must be resolved before|^soldier state is unresolved|history is shorter|'
     r'^a mission location|^a mission tried|non-positive|is not a reference altitude|^the base defense has no base|'
     r'^something is wrong|failed to fully generate|must contain exactly'),
]

# Hand-reviewed exceptions to the patterns (closure audit, branch 6 S9).
OVERRIDES = {
    # A command naming a project by a place that is outside the list or holds another rule (S14d audit L2): player-reachable.
    'Production queue was not found.': 'action',
    # A soldier with no corpse is no candidate of the transformation screen (Soldier::isEligibleForTransformation): a player command and content reach it (S18 audit 2).
    'Soldier corpse was not recovered.': 'action',
    # S18b (ADR 0045): the reference lists an airborne craft only with the option and the fuel, so a transfer of one without it is a player refusal; a craft with no positive maximum speed divides by zero in Craft::getFuelLimit.
    'Airborne craft cannot be transferred.': 'action',
    'Craft fuel limit is undefined without a positive maximum speed.': 'input',
    'Craft speed range was checked before the craft changed base.': 'invariant',
    # Decided refusals of the reference's own defects (ADR 0045, S16a): a use after free, a destination type another kind of target reads, two bases one saved mission cannot tell apart.
    'Crashed UFO cannot expire while a mission site references it.': 'input',
    "Base objective marker is another kind of target's type name.": 'input',
    "Mission operation base marker is another kind of target's type name.": 'input',
    'Mission operation base identity is ambiguous.': 'input',
    # Decided refusals of S17a (ADR 0045, "Alien bases and retaliation (S17a)"): a mission with no wave (or an objective or operation outside the enum) is undefined in the reference, two alien bases of one marker and id are bound to the first match, and an upgrade that gives a base the marker and id of another target is the same reload defect.
    "Alien base upgrades can collide with another world target's marker identity.": 'input',
    'Alien base generation requires a valid mission objective, operation and first wave.': 'input',
    'Alien base hunting requires a valid mission and first wave.': 'input',
    'Alien base hunting source identity is ambiguous.': 'input',
    'Alien base self-destruction cannot resolve an ambiguous marker identity.': 'input',
    "A transferred craft follows the alien base, which a reference save cannot hold.": 'input',
    "The retaliation assault trajectory starts on the ground, where the reference sets no ground timer.": 'input',
    # Decided refusal of S16d (ADR 0045): a UFO that follows a site with no original waypoint is a use after free in the reference.
    "A despawning mission site has a UFO follower with no original waypoint to return to.": 'input',
    # S16e (ADR 0045): a source area past a second pole leaves the latitude domain in Target::setLatitude (one fold only).
    "New base hunting's source region runs past a second pole or outside the coordinate range.": 'input',
    # S16d (ADR 0045): a hunting mission with no waves indexes past the end of the reference's wave list.
    "New base objective hunting names a mission with no waves.": 'input',
    # Decided refusals of S16b (ADR 0045, "Shared identity counters"): an allocation that would give two UFOs, missions, sites or bases one identity the reference resolves by first match.
    'A new alien mission id {id} is already held by another mission.': 'input',
    'A new alien mission id is already held by another mission.': 'input',
    'A new {name} identity {id} is already held by another UFO.': 'input',
    'A new {marker} identity {id} is already held by another target.': 'input',
    'A new campaign requires at least one geographic country.': 'input',
    "The starting base's location is no place on the globe.": 'input',
    "The save's header has a turn and no mission.": 'input',
    'Unsupported stock kind.': 'invariant',
    # The setter of a switch for tests (ADR 0058).
    'Ticks are promoted from ten minutes, from five seconds or never.': 'invariant',
    # Restore-only checks of a loaded battle save, wrapped as "Battle save is corrupted: ..." (Phase 7 branch 2 audit).
    'Battle item ID {highest} leaves no ID for the next item.': 'input',
    'Battle item ID {item.Id} is saved twice.': 'input',
    "Battle item {entry.Id} 'ammoItem' names item {legacy}, which the battle does not have.": 'input',
    'Battle item {item.Id} lies at {position}, outside the map.': 'input',
    # The classic AI's caller invariant (Phase 7 branch 6 S17): a brutal unit is thought for by the brutal AI.
    'Unit {unit.Id} uses the brutal AI; the classic decision does not think for it.': 'invariant',
    # Caller invariants of the brutal AI (S22): the opening is asked only of a brutal unit and a reaction is never a throw.
    'Unit {unit.Id} does not use the brutal AI.': 'invariant',
    'A reaction is never a throw.': 'invariant',
    # A missile's path and step are asked for with a target: caller misuse, no content or save reaches these (S19b).
    "A missile's path has a target: use PlanMissile.": 'invariant',
    "A missile's step has a target.": 'invariant',
    # An internal guard: every caller of the template's application passes the content's tag catalog (S18).
    'A soldier template with tags needs the script tag catalog.': 'invariant',
    # The same invariant as the sentence above, in the patrol's moves (S18).
    'Battle unit {unit.Id} has no AI module.': 'invariant',
    # A loaded or generated battle whose reinforcement wave the reference could not deploy (Phase 7 branch 6 S12): invalid content, not a boundary.
    "A reinforcement wave that could deploy at the start or at the next change of turn would fail in the reference: the battle's reinforcements deployment, its units, race, alien item levels, item sets or weapon sets are missing from the mod, its data cannot be read or its quantity overflows, or the battle's block grids are too small for the map.": 'input',
    # The AI's start node is set only on units the generator gives an AI module.
    'Battle unit {Id} has no AI module.': 'invariant',
    # An item built by hand and never added to a battle with rules (every real item is bound when created or restored).
    'Item {ItemType} has no bound rule.': 'invariant',
    # Branch 7's reasons, placed by what they are rather than by the words the patterns match (the branch audit): input validation is an action refusal, the permanent pending-outcome hold is a hold,
    # and the lost defense's failure event is the reference's own undefined behaviour with no base left (ADR 0044), so it is invalid input, not a restriction (the equipment move's
    # restriction is gone since branch 8 S10 ported it).
    'The battle has no recorded outcome to finish.': 'action',
    'No pending containment decision has this ID.': 'action',
    'The battle is over (its outcome was recorded) and waits for FinishBattle, which runs the debriefing; no other battle command runs and the campaign is not saved until then.': 'hold',
    "The mission's failure event would run after the defense of the first base was lost, with the base removed: the reference's event reads the first base of the list, which may be none.": 'input',
    # Phase 7 branch 8 S12's triage of the named restrictions: the generator misfiled save input, extension input, content
    # checks, state invariants and command refusals the reference also makes. What stayed a restriction was a mark or decided by S20 (below).
    "Missing required mapping '{key}'.": 'input',
    "Missing required string '{key}'.": 'input',
    'Research diary date requires three unsigned values.': 'input',
    'Campaign creation requires runtime-linked content.': 'input',
    'Campaign restoration requires runtime-linked content.': 'input',
    'The script tag table was made for other content.': 'invariant',
    'Unsupported extension manifest schema {manifest.SchemaVersion}.': 'input',
    "Unsupported extension-state JSON kind '{element.ValueKind}'.": 'input',
    'Unsupported extension-state document schema.': 'input',
    'A world mission requires at least one alien race.': 'input',
    'A world mission requires at least one region.': 'input',
    'Multiple mission sites reference the same dormant UFO.': 'input',
    'Undelivered transfer arrival requires positive remaining hours.': 'input',
    'Initial world entry requires a valid UFO mission and trajectory.': 'input',
    'UFO hunting or escort state requires a valid original waypoint.': 'input',
    'UFO base detection requires a valid mission link.': 'input',
    'UFO forecast requires a mission link.': 'input',
    'Craft logistics state is required for sale or transfer.': 'input',
    'Soldier personal state is required for transfer or dismissal.': 'input',
    'Soldier arrival requires complete personal state.': 'input',
    'UFO dispatch requires its stable unique identity.': 'input',
    "Unsupported campaign command '{command.GetType().Name}'.": 'invariant',
    'Guaranteed score bounds are inconsistent.': 'invariant',
    'A globe target reference has an unsupported kind.': 'invariant',
    'A {what} has an unsupported kind.': 'invariant',
    'Transfer destination is required.': 'action',
    'An order must contain a bounded non-empty selection.': 'action',
    'Soldier stats are outside transformation requirements.': 'action',
    # The audit's second pass over the triage: content shape and save checks the reference reads without checking.
    'Retaliation assault spawning requires a source trajectory.': 'input',
    'Retaliation assault spawning requires a UFO rule.': 'input',
    'Retaliation assault spawning requires the assault trajectory.': 'input',
    'A strategic event payload requires a base.': 'input',
    'Arc research requires a headquarters base.': 'input',
    'Strategic script listing requires a nonempty timeline.': 'input',
    'Monthly world accounting requires a known soldier armor rule.': 'input',
    'Mission site UFO reactivation requires a dormant UFO.': 'input',
    "A promoted tick's state could not be adopted.": 'invariant',
    "A tick with a battle cannot be adopted.": 'invariant',
    "The capability '{capability}' keeps state but does not register its adoption.": 'invariant',
    # Phase 7 branch 8 S14: a production rule with a negative value is content the reference reads without checking, and the
    # item flight fuel refund with no refuel rate is the division the reference does not guard (typed as invalid data).
    'Production rule contains an unsupported negative value.': 'input',
    'Item flight fuel refunds require a positive refuel rate.': 'input',
    # A world mark's guard (branch audit X-M1): MarkUfoWave and MarkUfoMovement take only CampaignWorld.WorldMarkReasons.
    "The mark '{reason}' is not a decided mark.": 'invariant',
    # The script catalog's lookups by the port's own parser and input names (branch 8 S1, branch audit A-L2 and A-L3): a call site
    # names a parser or input the catalog lacks, a defect of the code, not of the content.
    'The parser {parser} has no input {name}.': 'invariant',
    'The parser {Parser} has no input {name}.': 'invariant',
    'Unknown script parser {parser}.': 'invariant',
    'The script catalog has no parser {parser}.': 'invariant',
    # The refusal inventory made strict (audit ST4): the sentences the old last class took by fallback that no pattern places,
    # each by what it is. Fragments of an interpolated sentence the extractor cuts at a nested quote are filed by the whole sentence.
    "'{forbiddenReference.Name}'. Only Oxce.Extensions.Abstractions may be referenced.": 'input',
    ', allowed.Order(StringComparer.Ordinal))}.': 'input',
    'but this host provides {ManagedExtensionApi.Current}.': 'input',
    # A script that does not complete: the step bound, which the reference does not have (a script error follows the reference's
    # error rule, ADR 0045).
    ')} failed: {result.FailureMessage ?? result.DiagnosticCode}.': 'bound',
    'Country script failed: {result.FailureMessage ?? result.DiagnosticCode}.': 'bound',
    'The {Parser} script failed: {failure ?? status.ToString()}.': 'bound',
    # The presentation scripts on the client (ADR 0055, S12): lines of the log for a program that asks what no view has, and what the runner's own wiring guarantees.
    "The global {parser} script '{item.Name}' at offset {item.Offset} is not run: {why}.": 'input',
    'The {script.ParserName} script of {script.OwnerId} is not run, its default is: {why}.': 'input',
    'The script has no random stream.': 'invariant',
    'The script host has no battle.': 'invariant',
    # The waiting site UFO's lift needs a destination and a speed the port can work out (battle-outcome-status: the port's own limit).
    'The UFO waiting on the mission site cannot take off again.': 'bound',
    # The memorial's soldiers are offered by SoldierTransformationListState; the memorial screens are Phase 8's.
    'A memorial soldier cannot be transformed yet.': 'phase8',
    # Command refusals: the reference's screens refuse or do not offer these, or the command names a row or slot no screen shows.
    'Funds, capacity or purchase limit leaves no available quantity.': 'action',
    'Sell or transfer enough items to bring stores within capacity.': 'action',
    'Craft vehicle capacity is full.': 'action',
    'Removing this weapon would exceed craft capacity.': 'action',
    'Selling mounted equipment would exceed craft capacity.': 'action',
    'Quantity exceeds the legal limit.': 'action',
    'The craft carries too many items.': 'action',
    'Craft weapon slot is outside its range.': 'action',
    'The screen shows the cleanup button only for an overcrowded prison type with prisoners under interrogation or on their way that exceed its space.': 'action',
    'The way of moving is none of those that a player can ask for.': 'action',
    'The mod has no such inventory section.': 'action',
    'Priming and unpriming are the PrimeItem and UnprimeItem commands, not attacks.': 'action',
    # Caller invariants: the outcome's own UFO, craft and mission, a sale the preflight measured, the save's restore order, the
    # runtime's binding table and the session's clock requests.
    'An intercepted UFO no longer exists.': 'invariant',
    'An intercepting craft no longer exists.': 'invariant',
    'An intercepted UFO has no mission.': 'invariant',
    'Sale quantity exceeds available inventory.': 'invariant',
    'Only walls keep a door frame in the save.': 'invariant',
    "The player's flags are restored part by part.": 'invariant',
    'Rule binding {name} has no handler.': 'invariant',
    '{command.GetType().Name} is not a known clock request.': 'invariant',
    # Words of a content family on a caller invariant: reversed accounting bounds, a tile the caller took off the map, the detection
    # catalog's own query names, the site script's own candidate list, a base defense generated without its base.
    'Accounting bounds are reversed.': 'invariant',
    'Score bounds are reversed.': 'invariant',
    'Item tile {position} is outside the map.': 'invariant',
    'Tile {tile} is outside the map.': 'invariant',
    'The start {start} is outside the map.': 'invariant',
    'Unknown damage classification query.': 'invariant',
    'Unknown damage conversion query.': 'invariant',
    'Unknown detection UFO stat.': 'invariant',
    'Unknown detection caller input.': 'invariant',
    'Unknown detection text query.': 'invariant',
    'Site script generated a mission outside its candidate list.': 'invariant',
    'Site script generated mission is outside its candidate list.': 'invariant',
    'The base defense has no base to generate the map from.': 'invariant',
    # A command naming a base or a speed no screen offers, as 'Production queue was not found.' above.
    'Base {id} does not exist.': 'action',
    'Selected speed is invalid.': 'action',
    # The old patterns' misfilings among the action and invariant classes (audit ST4): limits on extension input are bounds, and content,
    # extension and save checks are invalid input whatever word ("maximum", "required", "was not") the patterns met.
    'Encoded extension state is {stream.Length} bytes; the limit is {limits.MaximumEncodedBytes}.': 'bound',
    'Encoded extension state is {utf8Json.Length} bytes; the limit is {limits.MaximumEncodedBytes}.': 'bound',
    'Extension root contains {directories.Length} directories; the limit is {options.MaximumExtensions}.': 'bound',
    'Extension state has {document.Records.Count} records; the limit is {limits.MaximumRecords}.': 'bound',
    'Map block {block.Name} has a fuse timer range [{minimum}, {maximum}] that is reversed.': 'input',
    'Maximum base count must be positive.': 'input',
    'Craft maximum fuel cannot be negative.': 'input',
    'Craft movement requires a positive maximum speed.': 'input',
    'Cannot spawn mission site, invalid spawn zone.': 'input',
    "Required arc research '{id}' does not exist.": 'input',
    "Required event '{candidate.Id}' does not exist.": 'input',
    "Required event '{choice.Id}' does not exist.": 'input',
    "Required state for managed extension '{record.ExtensionId}' could not be restored.": 'input',
    'No starting-base template is available for {request.Difficulty}.': 'input',
    'Extension entry assembly was not found.': 'input',
    'the extension was not loaded.': 'input',
    # Save checks of a loaded campaign (InvalidDataException): staff past the space, a value past its saved field or sequence, a live
    # count past zero, a mission deleted while a UFO or base still points to it (the reference deletes it and keeps the pointer,
    # GeoscapeState.cpp:1917-1923), a follower whose craft state the save lacks or that is not out.
    'Assigned scientists exceed laboratory capacity.': 'input',
    'Assigned production exceeds workshop capacity.': 'input',
    'Airborne craft fuel or takeoff state is out of range.': 'input',
    'Transfer hours would overflow.': 'input',
    'Alien base birth identity exceeds its saved sequence.': 'input',
    'Research diary identity exceeds its saved sequence.': 'input',
    'Scheduled event identity exceeds its generation history.': 'input',
    'Research diary date exceeds its unsigned range.': 'input',
    'Research diary source type exceeds its byte range.': 'input',
    "Destroyed UFO count exceeds its mission's live count.": 'input',
    'A destroyed UFO has no live mission count to release.': 'input',
    'Alien mission cannot expire while UFOs still reference it.': 'input',
    'A non-retaliation mission cannot expire while a base links it as retaliation.': 'input',
    'UFO site follower craft cannot change destination.': 'input',
    'Soldier refers to a craft outside its base.': 'input',
    'Transfer payload does not match its kind.': 'input',
    'A deployment request records ammo for a different number of vehicles than it carries.': 'input',
    'The deployment request records no ammo for vehicle {vehicle}, and its craft no longer carries its vehicles.': 'input',
    "The deployment request's base {request.BaseId} no longer exists.": 'input',
    "UFO trajectory '{ufo.TrajectoryId}' has no waypoint {ufo.TrajectoryPoint}.": 'input',
    "Alien mission '{mission.RuleId}' has no wave {mission.NextWave}.": 'input',
    'A {what} position is outside the globe coordinate range.': 'input',
    "Battle tag '{name}' has the {valueType} value type, which the content compiler never declares.": 'input',
    'Script tag names must be scalars.': 'input',
    '{what} names must be scalars.': 'input',
    "The content has no tags for the script type '{ownerType}'.": 'input',
    'Direct mission site counters would reuse the identity of a living UFO.': 'input',
    'Mission site marker is another kind of target\'s type name.': 'input',
    # Content the reference reads without checking (it crashes, divides by zero, loops or reads past a list).
    'A custom craft deployment has no craft type.': 'input',
    'A possible male recruit has no enabled callsign pool.': 'input',
    'Male callsign pool is empty while female callsigns are enabled.': 'input',
    'Random starting soldiers were requested but no soldier type is eligible.': 'input',
    "A primed spawn item spawns a unit, but the mod lists no ten alien item levels for the battle's month.": 'input',
    'A retaliation mission without waves cannot start.': 'input',
    'A transformation cannot both clone a soldier and produce an item.': 'input',
    "A unit's armor or a map object refers to a line of fire template that LOFTEMPS.DAT lacks, where the reference's sight would throw.": 'input',
    'Alien base mission selects an empty region.': 'input',
    'Deployment data has a negative alien rank {alienRank}.': 'input',
    'Fixed weapon {weapon.ItemType} loads several layout ammo items from the craft inventory tile.': 'input',
    'Living weapon unit {unit.UnitType} has a race shorter than four characters.': 'input',
    'Mission script strategy cannot refresh an empty region distribution.': 'input',
    'Mission scripts share label {script.Label}.': 'input',
    'Site mission script region listing and selection timelines disagree.': 'input',
    'The X-COM units have no craft inventory tile.': 'input',
    'The reference purchase path cannot divide by a zero adjusted price.': 'input',
    'The reference purchase path cannot divide by a zero hire price.': 'input',
    # The reference's chooseRandomMission asserts on a region removeMission erased (AlienStrategy.cpp:154-159).
    'Earlier mission scripts can exhaust a required strategy region table.': 'input',
    # Extensions and the save's own fields: extension input (an extension runs third-party code, so its misuse is its input).
    'Campaign commands cannot be submitted from an extension event callback.': 'input',
    "Managed extension '{extension.Identity.Id}' could not capture save state.": 'input',
    'Expected an extension-state string.': 'input',
    'The globe view is not a finite position.': 'input',
}

# Sentences the extractor finds that are not refusals: diagnostics that report and go on, and the restore's notes. They are listed
# in the inventory's last section, outside the classes.
NOT_REASONS = {
    "Loaded managed extension '{identity.Id}' version {identity.Version}.",  # EXT0001, information
    "Preserving optional state for unavailable managed extension '{record.ExtensionId}'.",  # EXT0010, a warning; the load goes on
    "{what} '{name}' is not a {owner} tag of the mods; it is left out.",  # a skipped battle save tag; the load goes on
    'Unit {owner} owns more than {SpecialWeaponSlots} special built-in items; item {item.Id} ({item.ItemType}) keeps its owner but takes no slot.',  # a restore note
    'No save was written on this exit.',  # a line of the host's crash report (audit UI7)
    # A rule the save names and the active mods do not have: logged, left out, and the load goes on (Phase 8 branch 2 S7).
    'Failed to load {kind} {id}: the active mods do not have it.',
    # An equipment layout entry that cannot be read: logged, left out, and the load goes on (Phase 8 branch 4 S5).
    'An equipment layout entry is no mapping.',
    "An equipment layout entry has no '{key}'.",
}

# The restrictions S13-S16 decided rather than marked (Phase 7 closure, S20), each with the decision it relies on (branch audit
# X-M6): the generator checks that the record holds the cited heading. A sentence a world mark function takes is in the mark class
# whatever this says (see MARK_SOURCE).
ADR_0045 = 'docs/decisions/0045-battle-script-intentional-differences.md'
DECIDED = {
    # Every binding the detection, price and country parsers can call runs (branch audit X-H1): the check guards a catalog change;
    # the detection parsers' Target-base bindings are ones the reference cannot call.
    'Country script requires unsupported binding {binding.Name}.': ('invariant', ADR_0045, '## The strategic scripts (S13)'),
    'Detection script requires unsupported binding {binding.Name}.': ('invariant', ADR_0045, '## The strategic scripts (S13)'),
    'Price script requires unsupported binding {binding.Name}.': ('invariant', ADR_0045, '## The strategic scripts (S13)'),
    # The four cases the reference crashes on or leaves undefined.
    'Detection inventory movement requires a nonnull destination.': ('input', ADR_0045, '## The strategic scripts (S13)'),
    'Detection inventory movement requires missing cost {sourceInventory.Id} -> {targetInventory.Id}.': ('input', ADR_0045, '## The strategic scripts (S13)'),
    'Detection script requires missing inventory {DetectionInventoryRole(name)}.': ('input', ADR_0045, '## The strategic scripts (S13)'),
    'Price inventory movement requires a nonnull destination.': ('input', ADR_0045, '## The strategic scripts (S13)'),
    'Price inventory movement requires missing cost {source.Id} -> {target.Id}.': ('input', ADR_0045, '## The strategic scripts (S13)'),
    'Price script requires missing inventory {role}.': ('input', ADR_0045, '## The strategic scripts (S13)'),
    '{caller} random damage requires a null profile or null state.': ('input', ADR_0045, '## The strategic scripts (S13)'),
    # S15's: a defect of the reference (a pointer it holds and a save cannot, a mission, region or race the content does not define,
    # a follower the reference never makes). The played cases have their own sentences (branch audit X-M2): the wave whose newborn
    # is not ported (Phase 8 by its words) and the first wave's delay (a bound by its words).
    'Immediate generated mission source identity is ambiguous.': ('input', ADR_0045, '## The rest of S15: waves, escorts, scripts and the unnamed base (S15f)'),
    "A mission script reaches a mission, region or race the content does not define or cannot start.": ('input', ADR_0045, '## The rest of S15: waves, escorts, scripts and the unnamed base (S15f)'),
    "A newborn leader's follower is not a flying escort with a waypoint, which the reference does not make.": ('input', ADR_0045, '## The rest of S15: waves, escorts, scripts and the unnamed base (S15f)'),
}

OVERRIDES_TAIL = {
    # The Phase 7 closure (S20): the battle's reasons, which the patterns put in a Phase 7 class until then, placed by what they are.
    # The reference's own refusals and the states that disable a command: the player's command is refused.
    'The battle is past its briefing.': 'action',
    'The first turn starts when the pre-battle inventory closes after the briefing.': 'action',
    'The inventory is cleared, equipped automatically or by a layout, and a personal layout saved, only before the first turn.': 'action',
    # A layout and a name that a client sends (ADR 0056).
    'The layout has a fuse below -1 (not primed).': 'action',
    'The layout names an item that the mod does not have, or has the wrong word on whether it is a fixed one.': 'action',
    'The layout puts an item on the ground.': 'action',
    'The campaign has no equipment layout of that number.': 'action',
    'The inventory has no such feature.': 'action',
    'The soldier has no personal layout (STR_PERSONAL_EQUIPMENT_NOT_DEFINED).': 'action',
    "The name is too long or has characters that cannot be typed into the name's field.": 'action',
    "The inventory opens after the briefing, and in the battle only on X-COM's turn.": 'action',
    'The player has no inventory open.': 'action',
    'The kind of item to ready is not one of the eight.': 'action',
    'The left hand is empty.': 'action',
    "The inventory primes only before the battle (the right click closes the battle's inventory); the action menu primes in the battle.": 'action',
    'In the battle only a weapon held in a hand is Shift-unloaded; the reference does nothing.': 'action',
    'In the battle only a weapon held in a hand takes the quick swap; the reference refuses without a message.': 'action',
    'The player controls no unit of the battle, so it has no view of it.': 'action',
    'The session has no battle whose units can be commanded.': 'action',
    'The attack kind is not one the battle knows (the hit, the throw, the shots, the launch, the mind control, the panic and the use are attacks; priming has its own commands).': 'action',
    'The weapon has no ammunition for the strike: {key}.': 'action',
    'There is no deployment request to start a battle from.': 'action',
    # The reference saves only on X-COM's turn and from the first turn on (ADR 0039, ADR 0042): permanent, the reference's behaviour.
    "The reference saves no battle side (SavedBattleGame::save has no side) and loads every battle on X-COM's turn, and its pause menu saves only on X-COM's turn; a battle on a hostile or neutral side's turn, which a human plays, is not saved.": 'action',
    'A reinforcement wave of the first turn came when the briefing was confirmed; the reference saves only from the first turn on, and a save made now would run the wave again from the reloaded briefing, so the battle is not saved before the first turn starts.': 'action',
    # A battle holds the campaign until its debriefing, a confirmed landing until its battle starts, and a faulted battle refuses
    # every command until a save is loaded (ADR 0038).
    'A battle is in progress; the campaign continues after its debriefing.': 'hold',
    'A confirmed landing waits for its battle to start.': 'hold',
    'The battle stopped after an internal error and refuses further commands; load the last save.': 'hold',
    # The campaign's fault holds it the same way (audit ST7).
    'The campaign stopped after an internal error ({failure.GetType().Name}: {failure.Message}) and refuses further commands; load the last save.': 'hold',
    # The host binds the session to its frame thread (audit UI7): a call from another thread is a caller defect.
    "{action} runs on the host's frame thread only.": 'invariant',
    # Caller invariants of the battle: a state list that ends, a trial copy with its runtime, a command that refuses before it
    # changes anything, a walk that ends, the rules the runtime binds, units the caller took from the battle.
    'A battle state did not finish.': 'invariant',
    "A trial copy needs the battle's runtime.": 'invariant',
    "The battle's rules are not the campaign's.": 'invariant',
    "The command was refused with '{refusal.Code}' after it had changed the battle.": 'invariant',
    "The restored battle does not hold the live battle's items.": 'invariant',
    'The walk of battle unit {unit.Id} does not end.': 'invariant',
    'The battle does not know this command.': 'invariant',
    'The battle has no rules.': 'invariant',
    'The battle has no rules to see by.': 'invariant',
    'The battle has no campaign link to read the difficulty from.': 'invariant',
    "The AI plays none of the player's units: his switch (autoCombat) is off.": 'action',
    'The player plays the selected unit himself (it does not allow autoCombat): the AI goes on once he selects another.': 'action',
    'Battle unit {unit.Id} already exists.': 'invariant',
    'Battle unit {unit.Id} is not in this battle.': 'invariant',
    'Battle unit {unit.Id} has not started its first turn.': 'invariant',
    'Battle unit {Id} is not on the map.': 'invariant',
    'Battle unit {unit.Id} falls but is not on the map.': 'invariant',
    # Content the battle's generation requires (RuleInventory sections): invalid content, not a restriction.
    'The rules define no inventory section {id}, which battle generation requires.': 'input',
}

# The marks (Phase 7 closure, S20): every sentence of the mark class is one of these, so a new sentence the patterns put there
# needs a decision (a mark with a test that completes and reloads, or an override to its class).
MARKS = {
    'Detection scripts are not proven by a forecast.',  # S13, "detection scripts"
    'Production price scripts are not proven by a forecast.',  # S13
    'Production and stock forecasts of the UFO retargeting inputs are not proven.',  # S14, "UFO retargeting inputs"
    'UFO state requires world simulation.',  # S15a, "UFO movement"
    'Loaded idle escorts require same-tick newborn craft pursuit forecasts.',  # S15e, "UFO waves"
    'Loaded idle escorts require same-tick newborn waypoint forecasts.',  # S15e, "UFO waves"
    'New UFO escorts require craft retarget forecasts.',  # S15g, "UFO waves"
    "A base or site marker's identity can repeat one the forecast does not follow.",  # S16b, S16c
    "A mission site's research grant can follow a state the forecast does not order.",  # S16d
    'New base hunting supply waves require a live source forecast.',  # S16d, "UFO waves"
    # The world's other marks (CampaignWorld.WorldMarkReasons, branch audit X-M1): "UFO movement" and "UFO waves" take them too;
    # where the shadow cannot run the case it refuses with the same sentence (ADR 0045, S15a, S15b and S15f).
    'UFO destination requires world simulation.',  # S15a, "UFO movement"
    'UFO waypoint arrival requires mission simulation.',  # S15a
    'UFO mission link requires world simulation.',  # S15b
    'Alien mission wave spawning requires world simulation.',  # S15e, "UFO waves"
    'Immediate generated mission waves require creation-tick lifecycle forecasts.',  # S15e
    "Alien base generation's immediate wave is not followed by the forecast.",  # S17a, "UFO waves"
    "Alien base hunting's immediate wave is not followed by the forecast.",  # S17a
    "Alien base hunting's retaliation target discovery is not followed by the forecast.",  # S17a
    "A deleted alien base's following craft speed alternatives are not followed by the forecast.",  # S17a, "UFO movement"
    "A deleted alien base's following escort speed alternatives are not followed by the forecast.",  # S17a
}

OVERRIDES.update(OVERRIDES_TAIL)
for _text, (_key, _record, _heading) in DECIDED.items():
    if _heading not in io.open(_record, encoding='utf-8').read():
        raise SystemExit(f'the decision of "{_text}" cites {_heading!r}, which {_record} does not hold')
    OVERRIDES[_text] = _key

# The world's marks in the code (branch audit X-M1): every sentence the mark functions take is in the mark class, so MARKS checks
# a new one too.
MARK_SOURCE = 'src/Oxce.Gameplay/Campaigns/World/CampaignWorldMissions.cs'
# The exhausted forecast budgets (ADR 0048, part 1): ForecastLimits.BudgetMarkReasons. Each is a decided mark: the tick
# preflight stops there and the tick is promoted (StrategicForecastBudgetTests).
BUDGET_SOURCE = 'src/Oxce.Gameplay/Campaigns/ForecastLimits.cs'
# The work-limit sentences that are execution bounds, not budgets (audit S1-L2): a work-limit sentence in neither list fails
# the generator, so a new forecast budget cannot fall into the bound class and stay a refusal.
EXECUTION_WORK_BOUNDS = {
    # CampaignWorld.WaveWorkReason: the reference recurses without end for an endless infiltration whose waves all spawn at once.
    'Immediate mission waves exceed the supported work limit.',
}


def listed_names(path, name):
    source = io.open(path, encoding='utf-8').read()
    body = re.search(name + r' = new HashSet<string>\(StringComparer\.Ordinal\)\s*\{(.*?)\};', source, re.S)
    if not body:
        raise SystemExit(name + ' was not found in ' + path)
    return [name.strip() for name in body.group(1).split(',') if name.strip()]


def code_marks():
    names = listed_names(MARK_SOURCE, 'WorldMarkReasons') + listed_names(BUDGET_SOURCE, 'BudgetMarkReasons')
    constants = {}
    for root in ROOTS:
        for folder, _, files in os.walk(root):
            for name in files:
                if name.endswith('.cs'):
                    text = io.open(os.path.join(folder, name), encoding='utf-8').read()
                    for match in re.finditer(r'const string (\w+) =\s*"((?:[^"\\]|\\.)*)";', text):
                        constants[match.group(1)] = match.group(2).replace("\\'", "'")
    missing = [name for name in names if name not in constants]
    if missing:
        raise SystemExit('the world marks name no constant: ' + ', '.join(missing))
    return {constants[name] for name in names}


def budget_marks():
    constants = {}
    for match in re.finditer(r'const string (\w+) =\s*"((?:[^"\\]|\\.)*)";', io.open(BUDGET_SOURCE, encoding='utf-8').read()):
        constants[match.group(1)] = match.group(2)
    return {constants[name] for name in listed_names(BUDGET_SOURCE, 'BudgetMarkReasons')}


def literals():
    for root in ROOTS:
        for folder, _, files in os.walk(root):
            if os.sep + 'bin' in folder or os.sep + 'obj' in folder or '/bin' in folder or '/obj' in folder:
                continue
            for name in sorted(files):
                if not name.endswith('.cs'):
                    continue
                path = os.path.join(folder, name).replace('\\', '/')
                for number, line in enumerate(io.open(path, encoding='utf-8'), 1):
                    code = line.strip()
                    if code.startswith('//') or code.startswith('*') or code.startswith('[') and 'Obsolete' in code:
                        continue
                    for match in LITERAL.finditer(line.split('//')[0] if '"' not in line.split('//')[0][-1:] else line):
                        text = match.group(1)
                        if ' ' in text and not text.startswith('STR_'):
                            yield text, f'{path}:{number}'


def classify(text):
    if text in CODE_MARKS:
        return 'mark'
    if text in OVERRIDES:
        return OVERRIDES[text]
    lowered = text.lower()
    if ('inventory' in lowered or 'danger zone' in lowered) and ('not ported yet' in lowered or 'turn processing' in lowered):
        return 'phase8'
    # Corrupted battle saves (Phase 7 branch 2) are input validation, not a battle boundary.
    if lowered.startswith('battle save '):
        return 'input'
    for key, _, pattern in CLASSES:
        if re.search(pattern, lowered):
            return key
    return None


CODE_MARKS = code_marks()
MARKS |= budget_marks()


def source_file(place):
    """The file of a place, without its line: the sentence itself finds the line, and an edit above it changes nothing here."""
    return place.rpartition(':')[0].removeprefix('src/')


def render():
    places = {}
    for text, where in literals():
        places.setdefault(text, []).append(where)
    groups = {key: [] for key, _, _ in CLASSES}
    unclassified = []
    for text in sorted(places):
        if text in NOT_REASONS:
            continue
        key = classify(text)
        if key is None:
            unclassified.append(text)
        else:
            groups[key].append(text)
    if unclassified:
        raise SystemExit('no pattern or override places these sentences (add a pattern for a family or a reviewed override):\n' +
                         '\n'.join(f'  "{text}" ({places[text][0]})' for text in unclassified))
    for text in sorted(NOT_REASONS - set(places)):
        raise SystemExit('NOT_REASONS names a sentence the code does not hold: ' + text)
    for text in sorted(places):
        if 'work limit' in text.lower() and text not in MARKS and text not in EXECUTION_WORK_BOUNDS:
            raise SystemExit('a work-limit sentence is neither in ForecastLimits.BudgetMarkReasons nor a named execution bound: ' + text)
    for text in sorted(EXECUTION_WORK_BOUNDS - set(places)):
        raise SystemExit('EXECUTION_WORK_BOUNDS names a sentence the code does not hold: ' + text)
    for text in groups['mark']:
        if text not in MARKS:
            raise SystemExit('no decision for the mark ' + text)
    for text in sorted(MARKS - set(groups['mark'])):
        raise SystemExit('a decided mark is not in the mark class: ' + text)
    total = sum(len(group) for group in groups.values())
    lines = ['# Refusal inventory', '',
             'Generated by `tools/generate-refusal-inventory.py` for the Phase 6 closure (branch 6 S9,',
             '[plan D5](phase-6-campaign-cycle-plan.md#decisions)) and kept for the Phase 7 closure (branch 8 S20): every reason',
             'sentence in `src/Oxce.Gameplay`, `src/Oxce.Savegames` and `src/Oxce.Extensions`, in one class each. A sentence is in a',
             'class by a pattern of its words or by a reviewed override; one that neither places fails the generator and its',
             '`--check` (CI runs the check). Each names the first file that holds it; search for the sentence to find its line.',
             'The classes and their owners are in',
             '[Phase 7 status](phase-7-status.md#refusal-inventory). Counts: ' +
             ', '.join(f'{key} {len(groups[key])}' for key, _, _ in CLASSES) + f'; {total} in all.', '',
             '`src/Oxce.Mods` and `src/Oxce.Scripting` are out of scope. Their sentences are not reasons a command or a load',
             'returns: they are structured diagnostics, each with a code (`ModDiagnosticCodes`, `ScriptDiagnosticCodes`), a',
             'severity and a source span, which the mod loader and the script compiler report against the content they read',
             '(a YAML node, a script statement). Whether content is refused, warned about or loaded is the',
             '[YAML rulesets](compatibility/yaml-rulesets.md) and [scripting](compatibility/scripting.md) matrices\' and the',
             'diagnostic tests\' business, and the content loader stops on an error diagnostic before a game starts; the classes',
             'below are about what the running game and its saves refuse. `src/Oxce.Engine` is out of scope too:',
             '[ADR 0049](decisions/0049-presentation-layer.md) lists what its presentation layer refuses.', '']
    for key, title, _ in CLASSES:
        lines += [f'## {title}', '']
        for text in groups[key]:
            first = source_file(places[text][0])
            more = f' (+{len(places[text]) - 1})' if len(places[text]) > 1 else ''
            lines.append(f'- "{text}" — `{first}`{more}')
        lines.append('')
    lines += ['## Sentences that are not refusals (diagnostics that report and go on, restore notes; outside the counts)', '']
    for text in sorted(NOT_REASONS):
        lines.append(f'- "{text}" — `{source_file(places[text][0])}`')
    lines.append('')
    return '\n'.join(lines)


if __name__ == '__main__':
    text = render()
    if '--check' in sys.argv:
        current = io.open(OUTPUT, encoding='utf-8').read() if os.path.exists(OUTPUT) else ''
        if current != text:
            print(f'{OUTPUT} is out of date; run python tools/generate-refusal-inventory.py.')
            sys.exit(1)
        print(f'{OUTPUT} is current.')
    else:
        io.open(OUTPUT, 'w', encoding='utf-8', newline='\n').write(text)
        print('wrote ' + OUTPUT)
