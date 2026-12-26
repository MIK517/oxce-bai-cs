[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$saved = Read-ReferenceFile 'src/Savegame/SavedGame.cpp'
$region = Read-ReferenceFile 'src/Savegame/Region.cpp'
$country = Read-ReferenceFile 'src/Savegame/Country.cpp'
$mod = Read-ReferenceFile 'src/Mod/Mod.cpp'
$mission = Read-ReferenceFile 'src/Mod/RuleAlienMission.cpp'
$report = Read-ReferenceFile 'src/Geoscape/MonthlyReportState.cpp'
$geoscape = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_monthly_report_probe.cpp'))
$template = $template.Replace('// SAVEDGAME_METHODS', (@('void SavedGame::addMonth()', 'void SavedGame::monthlyFunding()',
    'int SavedGame::getCountryFunding() const', 'int SavedGame::getBaseMaintenance() const',
    'int SavedGame::getDifficultyCoefficient() const', 'int64_t SavedGame::getFunds() const',
    'void SavedGame::setFunds(int64_t funds)') | ForEach-Object { Select-ReferenceBlock $saved $_ }) -join "`n")
$template = $template.Replace('// REGION_METHODS', (Select-ReferenceBlock $region 'void Region::newMonth()'))
$template = $template.Replace('// COUNTRY_METHODS', (@('Country::Satisfaction Country::getSatisfaction() const',
    'void Country::addActivityAlien(int activity)',
    'void Country::newMonth(int xcomTotal, int alienTotal, int pactScore, int averageFunding, const SavedGame* save)') |
    ForEach-Object { Select-ReferenceBlock $country $_ }) -join "`n")
$template = $template.Replace('// MISSION_METHODS', (@(
    (Select-ReferenceBlock $mission 'int RuleAlienMission::getWeight(const size_t monthsPassed) const'),
    (Select-ReferenceBlock $mod 'const RuleAlienMission *Mod::getRandomMission(MissionObjective objective, size_t monthsPassed) const')) -join "`n"))
# The constructor from calculateChanges() on, including its closing brace; the widget construction before it is skipped.
$template = $template.Replace('// REPORT_CONSTRUCTOR_TAIL', (Select-ReferenceRange $report "calculateChanges();`n`n`tint month" 'MonthlyReportState::~MonthlyReportState()'))
$template = $template.Replace('// REPORT_METHODS', (@('void MonthlyReportState::btnOkClick(Action*)', 'void MonthlyReportState::calculateChanges()',
    'std::string MonthlyReportState::countryList(const std::vector<std::string>& countries, const std::string& singular, const std::string& plural)') |
    ForEach-Object { Select-ReferenceBlock $report $_ }) -join "`n")
$template = $template.Replace('// TIME1MONTH', (Select-ReferenceBlock $geoscape 'void GeoscapeState::time1Month()'))
if ($template -match '// (SAVEDGAME|REGION|COUNTRY|MISSION|REPORT|TIME1MONTH)[A-Z_]*') { throw 'Unreplaced probe marker.' }
Invoke-ReferenceCapture -Name 'strategic-monthly-report' -Source $template -Options '/W3'
