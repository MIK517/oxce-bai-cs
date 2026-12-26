[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$diary = Read-ReferenceFile 'src/Savegame/SoldierDiary.cpp'
$statistics = Read-ReferenceFile 'src/Savegame/MissionStatistics.h'
$kills = Read-ReferenceFile 'src/Savegame/BattleUnitStatistics.h'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_commendations_probe.cpp'))
$template = $template.Replace('// MISSION_STATISTICS_METHODS', (@('bool isDarkness(const Mod* mod) const', 'bool isAlienBase() const',
    'bool isBaseDefense() const', 'bool isUfoMission() const') | ForEach-Object { Select-ReferenceBlock $statistics $_ }) -join "`n")
$template = $template.Replace('// BATTLE_UNIT_KILLS_METHODS', (@('bool hostileTurn() const', 'std::string getUnitStatusString() const',
    'std::string getUnitFactionString() const', 'std::string getUnitSideString() const', 'std::string getUnitBodyPartString() const') |
    ForEach-Object { Select-ReferenceBlock $kills $_ }) -join "`n")
$template = $template.Replace('// SOLDIER_COMMENDATIONS_METHODS', (@(
    'SoldierCommendations::SoldierCommendations(const std::string& commendationName, const std::string& noun, const Mod* mod)',
    'const std::string& SoldierCommendations::getType() const', 'const std::string& SoldierCommendations::getNoun() const',
    'int SoldierCommendations::getDecorationLevelInt() const', 'void SoldierCommendations::addDecoration()') |
    ForEach-Object { Select-ReferenceBlock $diary $_ }) -join "`n")
$template = $template.Replace('// SOLDIER_DIARY_METHODS', (@(
    'bool SoldierDiary::manageCommendations(const Mod* mod, SavedGame* save, const Soldier* soldier)',
    'std::map<std::string, int> SoldierDiary::getAlienRankTotal() const', 'std::map<std::string, int> SoldierDiary::getAlienRaceTotal() const',
    'std::map<std::string, int> SoldierDiary::getWeaponTotal() const',
    'std::map<std::string, int> SoldierDiary::getRegionTotal(std::vector<MissionStatistics*> *missionStatistics) const',
    'int SoldierDiary::getKillTotal() const',
    'int SoldierDiary::getMissionTotalFiltered(std::vector<MissionStatistics*>* missionStatistics, const RuleCommendations* rule) const',
    'int SoldierDiary::getWinTotal(std::vector<MissionStatistics*> *missionStatistics) const', 'int SoldierDiary::getStunTotal() const',
    'void SoldierDiary::addMonthlyService()', 'int SoldierDiary::getTrapKillTotal(const Mod* mod) const',
    'int SoldierDiary::getReactionFireKillTotal(const Mod* mod) const',
    'int SoldierDiary::getTerrorMissionTotal(std::vector<MissionStatistics*> *missionStatistics) const',
    'int SoldierDiary::getNightMissionTotal(std::vector<MissionStatistics*> *missionStatistics, const Mod* mod) const',
    'int SoldierDiary::getNightTerrorMissionTotal(std::vector<MissionStatistics*> *missionStatistics, const Mod* mod) const',
    'int SoldierDiary::getBaseDefenseMissionTotal(std::vector<MissionStatistics*> *missionStatistics) const',
    'int SoldierDiary::getAlienBaseAssaultTotal(std::vector<MissionStatistics*> *missionStatistics) const',
    'int SoldierDiary::getImportantMissionTotal(std::vector<MissionStatistics*> *missionStatistics) const',
    'int SoldierDiary::getScoreTotal(std::vector<MissionStatistics*> *missionStatistics) const',
    'int SoldierDiary::getValiantCruxTotal(std::vector<MissionStatistics*> *missionStatistics) const') |
    ForEach-Object { Select-ReferenceBlock $diary $_ }) -join "`n")
if ($template -match '// (MISSION_STATISTICS|BATTLE_UNIT_KILLS|SOLDIER_COMMENDATIONS|SOLDIER_DIARY)_METHODS') { throw 'Unreplaced probe marker.' }
Invoke-ReferenceCapture -Name 'strategic-commendations' -Source $template -Options '/W3'
