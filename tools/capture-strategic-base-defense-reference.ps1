[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$defense = Read-ReferenceFile 'src/Geoscape/BaseDefenseState.cpp'
$ufo = Read-ReferenceFile 'src/Savegame/Ufo.cpp'
$damageType = Read-ReferenceFile 'src/Mod/RuleDamageType.cpp'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_base_defense_probe.cpp'))
$template = $template.Replace('// DAMAGE_TYPE_METHODS', (@('int RuleDamageType::getRandomDamage(int power) const',
    'int RuleDamageType::getRandomDamage(int power, FuncRef<int(int, int)> randFunc) const') | ForEach-Object { Select-ReferenceBlock $damageType $_ }) -join "`n")
$template = $template.Replace('// UFO_METHODS', (@('void Ufo::setDamage(int damage, const Mod *mod)', 'void Ufo::setShield(int shield)',
    'bool Ufo::isCrashed() const', 'bool Ufo::isDestroyed() const') | ForEach-Object { Select-ReferenceBlock $ufo $_ }) -join "`n")
$template = $template.Replace('// BASE_DEFENSE_METHODS', (@('bool BaseDefenseState::applyDamage(const RuleBaseFacility* rule)',
    'void BaseDefenseState::nextStep()') | ForEach-Object { Select-ReferenceBlock $defense $_ }) -join "`n")
$timer = Read-ReferenceFile 'src/Engine/Timer.cpp'
$template = $template.Replace('// TIMER_METHODS', (@('void Timer::start()', 'void Timer::think(State* state, Surface* surface)',
    'void Timer::setInterval(Uint32 interval)') | ForEach-Object { Select-ReferenceBlock $timer $_ }) -join "`n")
if ($template -match '// (DAMAGE|UFO|BASE|TIMER)_[A-Z_]+') { throw 'Unreplaced probe marker.' }
Invoke-ReferenceCapture -Name 'strategic-base-defense' -Source $template -Options '/W3'
