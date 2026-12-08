"""Generates docs/phase-6-refusal-inventory.md: every reason sentence in the strategic code, by class.

A reason sentence is a string literal (plain or interpolated, outside comments) of at least twelve characters that
contains a space and ends with a period, in src/Oxce.Gameplay, src/Oxce.Savegames or src/Oxce.Extensions. Each is put
in one class by the first matching pattern; OVERRIDES holds the hand-reviewed exceptions. Run with --check to verify
that the committed inventory is current.
"""
import io
import os
import re
import sys

ROOTS = ['src/Oxce.Gameplay', 'src/Oxce.Savegames', 'src/Oxce.Extensions']
OUTPUT = 'docs/phase-6-refusal-inventory.md'
LITERAL = re.compile(r'\$?"((?:[^"\\]|\\.){12,}?\.)"')

CLASSES = [
    ('hold', 'Modal holds and the ended campaign (reference behaviour: the windows and the game over stop time and input)',
     r'is open|are open|pending|stop the clock|stops the clock|campaign has ended|until it is|answered'),
    ('invariant', 'Internal consistency checks (a stage, provider, recomputation or registration the code itself guarantees)',
     r'not preflighted|changed after|shadow|more than one|could not compile|disagreed|lost ufos|not reserved|did not stop|'
     r'differs from its recomputation|failed after|lost its preflighted|was not'),
    ('phase7', 'Tactical and battle boundaries (Phase 7)', r'tactical|battle|battlescape'),
    ('bound', 'Port work and range bounds (deterministic limits on forecast work, identities and values the reference leaves unbounded)',
     r'work limit|exceed|supported range|capacity|exhaust|outside the supported|reaches the reference|out of range|outside its range|'
     r'overflow|too many|more soldiers than supported|population limit'),
    ('action', 'Player command refusals the reference also makes (its states disable or refuse the action)',
     r'^required |lift is in use|maximum|insufficient|needs two different|one to four|only to its own base|overlap|conflicts with|'
     r'do not fit|not enough|no free|cannot afford|already|is full|no room|limit reached|in use|place the starting base|is hidden|'
     r'no facility at|does not support autosell|signed an alien pact|requires base abandonment|^no |^cannot |not complete|incomplete|'
     r'was not found|is too low|has expired'),
    ('restriction', 'Named restrictions: strategic transitions and same-tick interactions the port does not run yet (R3-R6 and the other capability boundaries)',
     r'forecast|ambiguous|shares|may reuse|unsupported|not supported|requires? world simulation|simulation is unavailable|latitude domain|'
     r'namespace|alternatives|guaranteed|bounded|compiler-owned|dormant ufo|reference the same|unavailable world transition|repair|require'),
    ('input', 'Invalid content or save input (the reference throws, crashes or misbehaves; ADR 0036 and earlier decision records hold the choices)',
     r'.'),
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
    'Base objective uses an unsupported marker namespace.': 'input',
    'Mission operation base uses an unsupported marker namespace.': 'input',
    'Mission operation base identity is ambiguous.': 'input',
    # Decided refusals of S17a (ADR 0045, "Alien bases and retaliation (S17a)"): a mission with no wave (or an objective or operation outside the enum) is undefined in the reference, two alien bases of one marker and id are bound to the first match, and an upgrade that gives a base the marker and id of another target is the same reload defect.
    "Alien base upgrades can collide with another world target's marker identity.": 'input',
    'Alien base generation requires a valid mission objective, operation and first wave.': 'input',
    'Alien base hunting requires a valid mission and first wave.': 'input',
    'Alien base hunting source identity is ambiguous.': 'input',
    'Alien base self-destruction cannot resolve an ambiguous marker identity.': 'input',
    'Alien base self-destruction requires linked-target alternatives for uncertain research.': 'input',
    'Retaliation assault ground starts require lifecycle forecasts.': 'input',
    # Decided refusal of S16d (ADR 0045): a UFO that follows a site with no original waypoint is a use after free in the reference.
    'Targeted mission site despawn requires UFO follower destination repair.': 'input',
    # S16e (ADR 0045): a source area past a second pole leaves the latitude domain in Target::setLatitude (one fold only).
    'New base hunting requires normalized source-region bounds.': 'input',
    # S16d (ADR 0045): a hunting mission with no waves indexes past the end of the reference's wave list.
    'New base objective hunting requires creation-tick mission forecasts.': 'input',
    # Decided refusals of S16b (ADR 0045, "Shared identity counters"): an allocation that would give two UFOs, missions, sites or bases one identity the reference resolves by first match.
    'A new alien mission id {id} is already held by another mission.': 'input',
    'A new alien mission id is already held by another mission.': 'input',
    'A new {name} identity {id} is already held by another UFO.': 'input',
    'A new {marker} identity {id} is already held by another target.': 'input',
    'A new campaign requires at least one geographic country.': 'input',
    'Unsupported stock kind.': 'invariant',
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
    # A port boundary owned by Phase 8 (the player's AI turn), not invalid content (branch 6 audit).
    "A loaded mod fixes the autoCombat option on, which hands the player's units to the AI; the player's AI turn, its per-unit flag and its toggles arrive with Phase 8's options and soldier screens.": 'phase7',
    # An item built by hand and never added to a battle with rules (every real item is bound when created or restored).
    'Item {ItemType} has no bound rule.': 'invariant',
    # Branch 7's reasons, placed by what they are rather than by the words the patterns match (the branch audit): input validation is an action refusal, the permanent pending-outcome hold is a hold,
    # the equipment move is a named restriction (Phase 8 owns it), and the lost defense's failure event is the reference's own undefined behaviour with no base left (ADR 0044), so it is invalid input, not a restriction.
    'The battle has no recorded outcome to finish.': 'action',
    'No pending containment decision has this ID.': 'action',
    'The battle is over (its outcome was recorded) and waits for FinishBattle, which runs the debriefing; no other battle command runs and the campaign is not saved until then.': 'hold',
    "A wounded soldier leaving his craft would move the equipment reserved for him (oxceAlternateCraftEquipmentManagement), which arrives with Phase 8's craft equipment screens.": 'restriction',
    "The mission's failure event would run after the defense of the first base was lost, with the base removed: the reference's event reads the first base of the list, which may be none.": 'input',
    # Phase 7 branch 8 S12's triage of the named restrictions: the generator misfiled save input, extension input, content
    # checks, state invariants and command refusals the reference also makes. What stays a restriction is given a family below.
    "Missing required mapping '{key}'.": 'input',
    "Missing required string '{key}'.": 'input',
    'Research diary date requires three unsigned values.': 'input',
    'Campaign creation requires runtime-linked content.': 'input',
    'Campaign restoration requires runtime-linked content.': 'input',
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
    'Craft arrival requires complete logistics state.': 'input',
    'Soldier arrival requires complete personal state.': 'input',
    'Craft dispatch requires resolved craft state.': 'input',
    'Craft servicing requires resolved craft state.': 'input',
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
    # Phase 7 branch 8 S14: a production rule with a negative value is content the reference reads without checking, and the
    # item flight fuel refund with no refuel rate is the division the reference does not guard (typed as invalid data).
    'Production rule contains an unsupported negative value.': 'input',
    'Item flight fuel refunds require a positive refuel rate.': 'input',
}

# The family that owns each named restriction (Phase 7 branch 8 S12; plan rows S13-S18): the first pattern that matches the
# lowered sentence. Every restriction must match one, so a new one cannot be added without an owner.
FAMILIES = [
    ('S17', r'^alien base |^retaliation |immediate hunting retaliation'),
    ('S13', r'^detection |^price |^country script|^production prices|^production price scripts|^\{caller\} random damage'),
    ('S16', r'marker|latitude domain|mission site|^direct mission|^landing base|^late hunting|^base objective|^mission operation base|'
            r'^new base|^ufo site conversion|^crashed ufo'),
    ('S14', r'production|retargeting requires|item flight fuel'),
    ('S15', r'^ufo |wave|escort|newborn|^mission script|destroyed craft removal|craft target removal|airborne craft coordinates|'
            r'auto-patrol|a world mission|globe|^immediate generated mission'),
    ('S18', r'.'),
]


def family(text):
    lowered = text.lower()
    for key, pattern in FAMILIES:
        if re.search(pattern, lowered):
            return key
    raise SystemExit('no family for ' + text)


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
    if text in OVERRIDES:
        return OVERRIDES[text]
    lowered = text.lower()
    if ('inventory' in lowered or 'danger zone' in lowered) and ('not ported yet' in lowered or 'turn processing' in lowered):
        return 'phase7'
    # Corrupted battle saves (Phase 7 branch 2) are input validation, not a battle boundary.
    if lowered.startswith('battle save '):
        return 'input'
    for key, _, pattern in CLASSES:
        if re.search(pattern, lowered):
            return key
    return 'input'


def render():
    places = {}
    for text, where in literals():
        places.setdefault(text, []).append(where)
    groups = {key: [] for key, _, _ in CLASSES}
    for text in sorted(places):
        groups[classify(text)].append(text)
    owners = {text: family(text) for text in groups['restriction']}
    counts = {}
    for owner in owners.values():
        counts[owner] = counts.get(owner, 0) + 1
    lines = ['# Phase 6 refusal inventory', '',
             'Generated by `tools/generate-refusal-inventory.py` for the Phase 6 closure (branch 6 S9,',
             '[plan D5](phase-6-campaign-cycle-plan.md#decisions)): every reason sentence in `src/Oxce.Gameplay`,',
             '`src/Oxce.Savegames` and `src/Oxce.Extensions`, in one class each. The classes and their owners are in',
             '[Phase 6 status](phase-6-status.md#refusal-inventory). Counts: ' +
             ', '.join(f'{key} {len(groups[key])}' for key, _, _ in CLASSES) + f'; {len(places)} in all. Owners of the restrictions (branch 8 S12): ' +
             ', '.join(f'{key} {counts[key]}' for key in sorted(counts)) + '.', '']
    for key, title, _ in CLASSES:
        lines += [f'## {title}', '']
        for text in groups[key]:
            first = places[text][0].replace('src/', '')
            more = f' (+{len(places[text]) - 1})' if len(places[text]) > 1 else ''
            owner = f' — {owners[text]}' if key == 'restriction' else ''
            lines.append(f'- "{text}" — `{first}`{more}{owner}')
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
