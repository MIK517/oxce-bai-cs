"""Generates docs/phase-6-refusal-inventory.md: every reason sentence in the strategic and battle code, by class.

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
    ('phase8', 'Phase 8 boundaries (options, screens and inventory flows the implementation plan gives to Phase 8)', r'phase 8'),
    ('hold', 'Modal holds and the ended campaign (reference behaviour: the windows and the game over stop time and input; the port\'s faulted battle, ADR 0038)',
     r'is open|are open|pending|stop the clock|stops the clock|campaign has ended|until it is|answered'),
    ('invariant', 'Internal consistency checks (a stage, provider, recomputation or registration the code itself guarantees)',
     r'not preflighted|changed after|shadow|more than one|could not compile|disagreed|lost ufos|not reserved|did not stop|'
     r'differs from its recomputation|failed after|lost its preflighted|was not'),
    ('bound', 'Port work and range bounds (deterministic limits on forecast work, identities and values the reference leaves unbounded)',
     r'work limit|exceed|supported range|capacity|exhaust|outside the supported|reaches the reference|out of range|outside its range|'
     r'overflow|too many|more soldiers than supported|population limit'),
    ('action', 'Player command refusals the reference also makes (its states disable or refuse the action; the session\'s refusals of a battle with no player unit)',
     r'^required |lift is in use|maximum|insufficient|needs two different|one to four|only to its own base|overlap|conflicts with|'
     r'do not fit|not enough|no free|cannot afford|already|is full|no room|limit reached|in use|place the starting base|is hidden|'
     r'no facility at|does not support autosell|signed an alien pact|requires base abandonment|^no |^cannot |not complete|incomplete|'
     r'was not found|is too low|has expired'),
    ('mark', 'Marks: a tick the forecasts cannot prove runs on a shadow copy and is adopted (ADR 0035, "Promotion"); what the shadow cannot run is a decided refusal of ADR 0045',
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
    # A world mark's guard (branch audit X-M1): MarkUfoWave and MarkUfoMovement take only CampaignWorld.WorldMarkReasons.
    "The mark '{reason}' is not a decided mark.": 'invariant',
    # The script catalog's lookups by the port's own parser and input names (branch 8 S1, branch audit A-L2 and A-L3): a call site
    # names a parser or input the catalog lacks, a defect of the code, not of the content.
    'The parser {parser} has no input {name}.': 'invariant',
    'The parser {Parser} has no input {name}.': 'invariant',
    'Unknown script parser {parser}.': 'invariant',
    'The script catalog has no parser {parser}.': 'invariant',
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
    'Mission script requires site or another unavailable world transition.': ('input', ADR_0045, '## The rest of S15: waves, escorts, scripts and the unnamed base (S15f)'),
    'Regional newborn leader followers require flying escort forecasts.': ('input', ADR_0045, '## The rest of S15: waves, escorts, scripts and the unnamed base (S15f)'),
}

OVERRIDES_TAIL = {
    # The Phase 7 closure (S20): the battle's reasons, which the patterns put in a Phase 7 class until then, placed by what they are.
    # The reference's own refusals and the states that disable a command: the player's command is refused.
    'The battle is past its briefing.': 'action',
    'The first turn starts when the pre-battle inventory closes after the briefing.': 'action',
    "The inventory opens after the briefing, and in the battle only on X-COM's turn.": 'action',
    "The inventory primes only before the battle (the right click closes the battle's inventory); the action menu primes in the battle.": 'action',
    'In the battle only a weapon held in a hand is Shift-unloaded; the reference does nothing.': 'action',
    'In the battle only a weapon held in a hand takes the quick swap; the reference refuses without a message.': 'action',
    'The player controls no unit of the battle, so it has no view of it.': 'action',
    'The session has no battle whose units can be commanded.': 'action',
    'The attack kind is not one the battle knows (the hit, the throw, the shots, the launch, the mind control, the panic and the use are attacks; priming has its own commands).': 'action',
    'There is no deployment request to start a battle from.': 'action',
    # The reference saves only on X-COM's turn and from the first turn on (ADR 0039, ADR 0042): permanent, the reference's behaviour.
    "The reference saves no battle side (SavedBattleGame::save has no side) and loads every battle on X-COM's turn, and its pause menu saves only on X-COM's turn; a battle on a hostile or neutral side's turn, which a human plays, is not saved.": 'action',
    'A reinforcement wave of the first turn came when the briefing was confirmed; the reference saves only from the first turn on, and a save made now would run the wave again from the reloaded briefing, so the battle is not saved before the first turn starts.': 'action',
    # A battle holds the campaign until its debriefing, a confirmed landing until its battle starts, and a faulted battle refuses
    # every command until a save is loaded (ADR 0038).
    'A battle is in progress; the campaign continues after its debriefing.': 'hold',
    'A confirmed landing waits for its battle to start.': 'hold',
    'The battle stopped after an internal error and refuses further commands; load the last save.': 'hold',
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


def code_marks():
    source = io.open(MARK_SOURCE, encoding='utf-8').read()
    body = re.search(r'WorldMarkReasons = new HashSet<string>\(StringComparer\.Ordinal\)\s*\{(.*?)\};', source, re.S)
    if not body:
        raise SystemExit('CampaignWorld.WorldMarkReasons was not found in ' + MARK_SOURCE)
    names = [name.strip() for name in body.group(1).split(',') if name.strip()]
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
    return 'input'


CODE_MARKS = code_marks()


def render():
    places = {}
    for text, where in literals():
        places.setdefault(text, []).append(where)
    groups = {key: [] for key, _, _ in CLASSES}
    for text in sorted(places):
        groups[classify(text)].append(text)
    for text in groups['mark']:
        if text not in MARKS:
            raise SystemExit('no decision for the mark ' + text)
    for text in sorted(MARKS - set(groups['mark'])):
        raise SystemExit('a decided mark is not in the mark class: ' + text)
    lines = ['# Refusal inventory', '',
             'Generated by `tools/generate-refusal-inventory.py` for the Phase 6 closure (branch 6 S9,',
             '[plan D5](phase-6-campaign-cycle-plan.md#decisions)) and kept for the Phase 7 closure (branch 8 S20): every reason',
             'sentence in `src/Oxce.Gameplay`, `src/Oxce.Savegames` and `src/Oxce.Extensions`, in one class each. The classes and',
             'their owners are in [Phase 7 status](phase-7-status.md#refusal-inventory). Counts: ' +
             ', '.join(f'{key} {len(groups[key])}' for key, _, _ in CLASSES) + f'; {len(places)} in all.', '']
    for key, title, _ in CLASSES:
        lines += [f'## {title}', '']
        for text in groups[key]:
            first = places[text][0].replace('src/', '')
            more = f' (+{len(places[text]) - 1})' if len(places[text]) > 1 else ''
            lines.append(f'- "{text}" — `{first}`{more}')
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
