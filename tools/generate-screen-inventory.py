"""Generates docs/screen-inventory.md: every reference screen state with its owner branch and its state.

The states are the reference inventory's screenStateFiles (docs/compatibility/reference-inventory.json, written by
tools/update-reference-inventory.ps1): every *State.cpp of src/Menu, src/Geoscape, src/Basescape, src/Battlescape and
src/Ufopaedia, and the Ufopaedia's ArticleState* variants (Phase 8 plan, "Screen inventory"). OWNERS is the reviewed
table of owner branches; PORTED names the port's screen class and its structural test class (ADR 0049); NOT_PORTED the
ADR that says why a state is not a screen of its own. Run with --check (CI does) to fail on a state with no owner, an
owner entry with no state, a ported state whose class or test is missing, or a committed inventory that is not current.
"""
import io
import json
import os
import re
import sys

OUTPUT = 'docs/screen-inventory.md'
REFERENCE_INVENTORY = 'docs/compatibility/reference-inventory.json'
PLAN = 'phase-8-plan.md'

BRANCHES = {
    1: 'presentation-foundation',
    2: 'menus-saves-options',
    3: 'battle-map',
    4: 'battle-screens-inventory',
    5: 'game-audio',
    7: 'geoscape-screens',
    8: 'base-personnel-craft-screens',
    9: 'economy-screens',
    10: 'ufopaedia-records',
    11: 'cutscenes-debug',
    13: 'original-save-import',
}

# The owner branch of every state, as the Phase 8 plan's branch sections name them. One owner per state: a screen
# reached from another branch's screen keeps its owner (InventoryState opens branch 8's SoldierDiaryLightState in
# battle too, so branch 4 needs it built first; branch 8's lists of soldiers and of a craft open branch 4's
# SoldiersAIState).
OWNERS = {
    1: '''AbortMissionState BriefingState ConfirmEndMissionState InfoboxOKState InfoboxState NextTurnState''',
    2: '''AbandonGameState ConfirmLoadState DeleteGameState ErrorMessageState ListGamesState ListLoadState ListSaveState
        LoadGameState MainMenuState ModConfirmExtendedState ModListState NewGameState OptionsAdvancedState
        OptionsAudioState OptionsBaseState OptionsBattlescapeState OptionsConfirmState OptionsControlsState
        OptionsDefaultsState OptionsFoldersState OptionsGeoscapeState OptionsNoAudioState OptionsVideoState PauseState
        SaveGameState SetWindowedRootState StartState''',
    3: '''BattleState BattlescapeState ExplosionBState MeleeAttackBState ProjectileFlyBState
        PsiAttackBState UnitDieBState UnitFallBState UnitPanicBState UnitTurnBState UnitWalkBState''',
    4: '''ActionMenuState AlienInventoryState AliensCrashState BriefingLightState CannotReequipState
        CommendationLateState CommendationState DebriefingState ExperienceOverviewState ExtendedBattlescapeLinksState
        ExtendedInventoryLinksState InventoryLoadState InventoryPersonalState InventorySaveState InventoryState
        MedikitState MiniMapState NoExperienceState PrimeGrenadeState PromotionsState ScannerState SkillMenuState
        SoldiersAIState TurnDiaryState UnitInfoState''',
    5: '''SelectMusicTrackState''',
    7: '''AlienBaseState BaseDefenseState BaseDestroyedState BaseNameState BuildNewBaseState ConfirmCydoniaState
        ConfirmDestinationState ConfirmLandingState ConfirmNewBaseState CraftErrorState CraftNotEnoughPilotsState
        CraftPatrolState DogfightErrorState DogfightExperienceState DogfightState ExtendedGeoscapeLinksState
        GeoscapeCraftState GeoscapeEventState GeoscapeState HiddenAlienActivityState InterceptState ItemsArrivingState
        LowFuelState MissionDetectedState MonthlyReportState MultipleTargetsState NewPossibleCraftState
        NewPossibleFacilityState NewPossibleManufactureState NewPossiblePurchaseState NewPossibleResearchState
        ProductionCompleteState ResearchCompleteState ResearchRequiredState SelectDestinationState TargetInfoState
        UfoDetectedState UfoLostState UfoTrackerState''',
    8: '''AllocatePsiTrainingState AllocateTrainingState BaseInfoState BasescapeState BuildFacilitiesState
        CraftArmorState CraftEquipmentLoadState CraftEquipmentSaveState CraftEquipmentState CraftInfoState
        CraftPilotSelectState CraftPilotsState CraftSoldiersState CraftWeaponsState CraftsState DismantleFacilityState
        MonthlyCostsState PlaceFacilityState PlaceLiftState PlaceStartFacilityState PsiTrainingState SackSoldierState
        SelectStartFacilityState SoldierArmorState SoldierAvatarState SoldierBonusState SoldierDiaryLightState
        SoldierDiaryMissionState SoldierDiaryOverviewState SoldierDiaryPerformanceState SoldierInfoState
        SoldierMemorialState SoldierRankState SoldierTransformState SoldierTransformationListState
        SoldierTransformationState SoldiersState TrainingFinishedState TrainingState''',
    9: '''GlobalAlienContainmentState GlobalManufactureState GlobalResearchDiaryState GlobalResearchState
        ItemLocationsState ManageAlienContainmentState ManufactureDependenciesTreeState ManufactureInfoState
        ManufactureStartState ManufactureState NewManufactureListState NewResearchListState PurchaseState
        ResearchInfoState ResearchState SellState StoresState TransferBaseState TransferConfirmState TransferItemsState
        TransfersState''',
    10: '''ArticleState ArticleStateArmor ArticleStateBaseFacility ArticleStateCraft ArticleStateCraftWeapon
        ArticleStateItem ArticleStateSoldier ArticleStateTFTD ArticleStateTFTDArmor ArticleStateTFTDCraft
        ArticleStateTFTDCraftWeapon ArticleStateTFTDFacility ArticleStateTFTDItem ArticleStateTFTDUso
        ArticleStateTFTDVehicle ArticleStateText ArticleStateTextImage ArticleStateUfo ArticleStateUnit
        ArticleStateVehicle FundingState GraphsState NotesState StatisticsState StatsForNerdsState TechTreeSelectState
        TechTreeViewerState UfopaediaSelectState UfopaediaStartState''',
    11: '''CutsceneState NewBattleState SlideshowState TestPaletteState TestState VideoState''',
    13: '''ListLoadOriginalState''',
}

# Ported states: the reference state, the port's screen class (in src) and its structural test class (in tests).
PORTED = {
    'AbandonGameState': ('AbandonGameState', 'AbandonGameStateTests'),
    'AbortMissionState': ('AbortMissionState', 'BattleMessageStateTests'),
    'ActionMenuState': ('ActionMenuState', 'BattlescapePlayTests'),
    'AlienInventoryState': ('AlienInventoryState', 'AlienInventoryStateTests'),
    'AliensCrashState': ('AliensCrashState', 'BattleEndScreenTests'),
    'BattlescapeState': ('BattlescapeState', 'BattlescapeStateTests'),
    'BriefingLightState': ('BriefingLightState', 'BriefingLightStateTests'),
    'BriefingState': ('BriefingState', 'BattleTurnStateTests'),
    'CannotReequipState': ('CannotReequipState', 'AfterDebriefingStateTests'),
    'CommendationLateState': ('CommendationLateState', 'AfterDebriefingStateTests'),
    'CommendationState': ('CommendationState', 'AfterDebriefingStateTests'),
    'ConfirmEndMissionState': ('ConfirmEndMissionState', 'BattleMessageStateTests'),
    'ConfirmLoadState': ('ConfirmLoadState', 'ConfirmLoadStateTests'),
    'DebriefingState': ('DebriefingState', 'DebriefingStateTests'),
    'DeleteGameState': ('DeleteGameState', 'DeleteGameStateTests'),
    'ErrorMessageState': ('ErrorMessageState', 'ErrorMessageStateTests'),
    'ExperienceOverviewState': ('ExperienceOverviewState', 'BattleListStateTests'),
    'ExtendedBattlescapeLinksState': ('ExtendedBattlescapeLinksState', 'BattlescapePlayTests'),
    'ExtendedInventoryLinksState': ('ExtendedInventoryLinksState', 'InventoryStateTests'),
    'InfoboxOKState': ('InfoboxOKState', 'BattleMessageStateTests'),
    'InfoboxState': ('InfoboxState', 'BattleMessageStateTests'),
    'InventoryLoadState': ('InventoryLoadState', 'InventoryStateTests'),
    'InventoryPersonalState': ('InventoryPersonalState', 'InventoryStateTests'),
    'InventorySaveState': ('InventorySaveState', 'InventoryStateTests'),
    'InventoryState': ('InventoryState', 'InventoryStateTests'),
    'ListGamesState': ('ListGamesState', 'ListLoadStateTests'),
    'ListLoadState': ('ListLoadState', 'ListLoadStateTests'),
    'ListSaveState': ('ListSaveState', 'ListSaveStateTests'),
    'LoadGameState': ('LoadGameState', 'LoadGameStateTests'),
    'MainMenuState': ('MainMenuState', 'MainMenuStateTests'),
    'MedikitState': ('MedikitState', 'MedikitStateTests'),
    'MiniMapState': ('MiniMapState', 'MiniMapStateTests'),
    'ModConfirmExtendedState': ('ModConfirmExtendedState', 'ModListStateTests'),
    'ModListState': ('ModListState', 'ModListStateTests'),
    'NewGameState': ('NewGameState', 'NewGameStateTests'),
    'NextTurnState': ('NextTurnState', 'BattleTurnStateTests'),
    'NoExperienceState': ('NoExperienceState', 'BattleListStateTests'),
    'OptionsAdvancedState': ('OptionsAdvancedState', 'OptionsListStateTests'),
    'OptionsAudioState': ('OptionsAudioState', 'OptionsPageTests'),
    'OptionsBaseState': ('OptionsBaseState', 'OptionsStateTests'),
    'OptionsBattlescapeState': ('OptionsBattlescapeState', 'OptionsPageTests'),
    'OptionsConfirmState': ('OptionsConfirmState', 'OptionsStateTests'),
    'OptionsControlsState': ('OptionsControlsState', 'OptionsListStateTests'),
    'OptionsDefaultsState': ('OptionsDefaultsState', 'OptionsStateTests'),
    'OptionsFoldersState': ('OptionsFoldersState', 'OptionsPageTests'),
    'OptionsGeoscapeState': ('OptionsGeoscapeState', 'OptionsPageTests'),
    'OptionsNoAudioState': ('OptionsNoAudioState', 'OptionsPageTests'),
    'OptionsVideoState': ('OptionsVideoState', 'OptionsVideoStateTests'),
    'PauseState': ('PauseState', 'PauseStateTests'),
    'PrimeGrenadeState': ('PrimeGrenadeState', 'BattleMenuStatesTests'),
    'PromotionsState': ('PromotionsState', 'AfterDebriefingStateTests'),
    'SaveGameState': ('SaveGameState', 'SaveGameStateTests'),
    'ScannerState': ('ScannerState', 'ScannerStateTests'),
    'SelectMusicTrackState': ('SelectMusicTrackState', 'SelectMusicTrackStateTests'),
    'SetWindowedRootState': ('SetWindowedRootState', 'OptionsVideoStateTests'),
    'SkillMenuState': ('ActionMenuState', 'BattlescapePlayTests'),
    'SoldiersAIState': ('SoldiersAIState', 'SoldiersAIStateTests'),
    'StartState': ('StartState', 'StartStateTests'),
    'TurnDiaryState': ('TurnDiaryState', 'BattleListStateTests'),
    'UnitInfoState': ('UnitInfoState', 'UnitInfoStateTests'),
}

# States that are not screens of their own: the ADR that decides it and the reason.
_SEQUENCER = ('0050', 'a step of the battle presentation sequencer, not a screen')
NOT_PORTED = {
    'BattleState': ('0050', 'the base class of the battle\'s animation states, which become the sequencer\'s steps'),
    'ExplosionBState': _SEQUENCER,
    'MeleeAttackBState': _SEQUENCER,
    'ProjectileFlyBState': _SEQUENCER,
    'PsiAttackBState': _SEQUENCER,
    'UnitDieBState': _SEQUENCER,
    'UnitFallBState': _SEQUENCER,
    'UnitPanicBState': _SEQUENCER,
    'UnitTurnBState': _SEQUENCER,
    'UnitWalkBState': _SEQUENCER,
}

FOLDERS = ['Menu', 'Geoscape', 'Basescape', 'Battlescape', 'Ufopaedia']


def fail(message):
    raise SystemExit('generate-screen-inventory: ' + message)


def reference_states():
    with io.open(REFERENCE_INVENTORY, encoding='utf-8') as handle:
        files = json.load(handle)['discovery'].get('screenStateFiles')
    if not files:
        fail(f'{REFERENCE_INVENTORY} has no screenStateFiles; run tools/update-reference-inventory.ps1.')
    states = {}
    for path in files:
        match = re.fullmatch(r'src/(\w+)/(\w+)\.cpp', path)
        if not match or match.group(1) not in FOLDERS:
            fail('an unexpected screen state file ' + path)
        states[match.group(2)] = match.group(1)
    return states


def owners():
    table = {}
    for branch, names in OWNERS.items():
        if branch not in BRANCHES:
            fail(f'branch {branch} has no name')
        for name in names.split():
            if name in table:
                fail(f'{name} is owned twice (branches {table[name]} and {branch})')
            table[name] = branch
    return table


def class_sources(root):
    found = {}
    for directory, _, files in os.walk(root):
        if {'bin', 'obj'} & set(os.path.normpath(directory).split(os.sep)):
            continue
        for file in files:
            if file.endswith('.cs'):
                path = os.path.join(directory, file)
                text = io.open(path, encoding='utf-8-sig').read()
                for name in re.findall(r'^\s*(?:(?:public|internal|private|protected|sealed|abstract|static|partial)\s+)*class\s+(\w+)', text, re.M):
                    found.setdefault(name, []).append((path.replace(os.sep, '/'), text))
    return found


def render():
    states = reference_states()
    table = owners()
    for name in sorted(set(states) - set(table)):
        fail(f'the reference state {name} has no owner branch')
    for name in sorted(set(table) - set(states)):
        fail(f'the owner table names {name}, which is not a reference state')
    for name in list(PORTED) + list(NOT_PORTED):
        if name not in states:
            fail(f'{name} is marked ported or not ported but is not a reference state')
        if name in PORTED and name in NOT_PORTED:
            fail(f'{name} is both ported and not ported')
    sources = class_sources('src') if PORTED else {}
    tests = class_sources('tests') if PORTED else {}
    status = {}
    for name in states:
        if name in PORTED:
            screen, test = PORTED[name]
            if screen not in sources:
                fail(f'the ported state {name} names the class {screen}, which src does not hold')
            if test not in tests:
                fail(f'the ported state {name} has no structural test class {test} in tests')
            if not any(re.search(r'\b' + screen + r'\b', text) for _, text in tests[test]):
                fail(f'the test class {test} does not name {screen}')
            status[name] = f'ported: `{screen}`, tested by `{test}`'
        elif name in NOT_PORTED:
            adr, reason = NOT_PORTED[name]
            status[name] = f'not ported: {reason} ([ADR {adr}](decisions/{adr_file(adr)}))'
        else:
            status[name] = 'not started'
    counts = {}
    for name in states:
        kind = status[name].split(':')[0]
        counts.setdefault(table[name], {}).setdefault(kind, 0)
        counts[table[name]][kind] += 1
    kinds = ['ported', 'not ported', 'not started']
    total = {kind: sum(c.get(kind, 0) for c in counts.values()) for kind in kinds}
    lines = ['# Screen inventory', '',
             'Generated by `tools/generate-screen-inventory.py` (Phase 8 branch 1 S15, [plan](' + PLAN + '#screen-inventory)):',
             'every reference screen state (`*State.cpp` of `src/Menu`, `src/Geoscape`, `src/Basescape`, `src/Battlescape` and',
             '`src/Ufopaedia`, and the Ufopaedia\'s `ArticleState*` variants, as `docs/compatibility/reference-inventory.json`',
             'lists them) with its owner branch and its state. Owners come from the script\'s reviewed table; a ported state names',
             'its screen class and its structural test (ADR 0049), and a state that is not ported the ADR that says why. The',
             'script\'s `--check` (CI runs it) fails on a state without an owner, an owner without a state, a ported state',
             'without its class or test, or a stale inventory. This is the Phase 8 exit gate\'s screen count.', '',
             f'States: {len(states)}; ' + ', '.join(f'{kind} {total[kind]}' for kind in kinds) + '.', '',
             '| Branch | States | Ported | Not ported | Not started |', '|---|---|---|---|---|']
    for branch in sorted(counts):
        c = counts[branch]
        lines.append(f'| {branch} `claude/{BRANCHES[branch]}` | {sum(c.values())} | {c.get("ported", 0)} | '
                     f'{c.get("not ported", 0)} | {c.get("not started", 0)} |')
    lines.append('')
    for folder in FOLDERS:
        names = sorted(name for name, where in states.items() if where == folder)
        lines += [f'## `src/{folder}` ({len(names)})', '', '| State | Branch | State of the port |', '|---|---|---|']
        for name in names:
            lines.append(f'| `{name}` | {table[name]} | {status[name]} |')
        lines.append('')
    return '\n'.join(lines)


def adr_file(number):
    for file in sorted(os.listdir('docs/decisions')):
        if file.startswith(number + '-'):
            return file
    fail(f'ADR {number} has no file in docs/decisions')


if __name__ == '__main__':
    text = render()
    if '--check' in sys.argv:
        current = io.open(OUTPUT, encoding='utf-8').read() if os.path.exists(OUTPUT) else ''
        if current != text:
            print(f'{OUTPUT} is out of date; run python tools/generate-screen-inventory.py.')
            sys.exit(1)
        print(f'{OUTPUT} is current.')
    else:
        io.open(OUTPUT, 'w', encoding='utf-8', newline='\n').write(text)
        print('wrote ' + OUTPUT)
