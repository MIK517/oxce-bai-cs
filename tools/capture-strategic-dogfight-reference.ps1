[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$dogfight = Read-ReferenceFile 'src/Geoscape/DogfightState.cpp'
$craft = Read-ReferenceFile 'src/Savegame/Craft.cpp'
$craftWeapon = Read-ReferenceFile 'src/Savegame/CraftWeapon.cpp'
$ufo = Read-ReferenceFile 'src/Savegame/Ufo.cpp'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_dogfight_probe.cpp'))

$template = $template.Replace('// PROJECTILE_HEADER', (Remove-ReferenceIncludes (Read-ReferenceFile 'src/Savegame/CraftWeaponProjectile.h')))
$template = $template.Replace('// PROJECTILE_SOURCE', (Remove-ReferenceIncludes (Read-ReferenceFile 'src/Savegame/CraftWeaponProjectile.cpp')))
$template = $template.Replace('// CRAFT_METHODS', (@(
    'int Craft::getPilotAccuracyBonus(const std::vector<Soldier*> &pilots, const Mod *mod) const',
    'int Craft::getPilotDodgeBonus(const std::vector<Soldier*> &pilots, const Mod *mod) const',
    'int Craft::getPilotApproachSpeedModifier(const std::vector<Soldier*> &pilots, const Mod *mod) const',
    'void Craft::setDamage(int damage)', 'void Craft::setShield(int shield)', 'int Craft::getDamagePercentage() const',
    'bool Craft::isDestroyed() const', 'int Craft::getDamageMax() const', 'int Craft::getShieldCapacity() const'
) | ForEach-Object { Select-ReferenceBlock $craft $_ }) -join "`n")
$damageType = Read-ReferenceFile 'src/Mod/RuleDamageType.cpp'
$template = $template.Replace('// DAMAGE_TYPE_METHODS', (@('int RuleDamageType::getRandomDamage(int power) const',
    'int RuleDamageType::getRandomDamage(int power, FuncRef<int(int, int)> randFunc) const') | ForEach-Object { Select-ReferenceBlock $damageType $_ }) -join "`n")
$template = $template.Replace('// CRAFT_WEAPON_METHODS', (@('bool CraftWeapon::setAmmo(int ammo)', 'CraftWeaponProjectile* CraftWeapon::fire() const') |
    ForEach-Object { Select-ReferenceBlock $craftWeapon $_ }) -join "`n")
$template = $template.Replace('// UFO_METHODS', (@('void Ufo::setDamage(int damage, const Mod *mod)', 'void Ufo::setShield(int shield)',
    'bool Ufo::isCrashed() const', 'bool Ufo::isDestroyed() const') | ForEach-Object { Select-ReferenceBlock $ufo $_ }) -join "`n")

$constructor = Select-ReferenceBlock $dogfight 'DogfightState::DogfightState(GeoscapeState *state, Craft *craft, Ufo *ufo, bool ufoIsAttacking) :'
$initializers = Select-ReferenceRange $constructor '_state(state)' "`n{"
$template = $template.Replace('// CONSTRUCTOR_INITIALIZERS', $initializers)
$template = $template.Replace('// CONSTRUCTOR_OPTIONS', (Select-ReferenceRange $constructor '_craft->setInDogfight(true);' '// Create objects'))
$template = $template.Replace('// CONSTRUCTOR_MODE', (Select-ReferenceRange $constructor '_mode = (_ufoIsAttacking' '_craftDamageAnimTimer'))
$aggressive = $constructor.IndexOf('btnAggressivePress(0);', [StringComparison]::Ordinal)
$aggressiveStart = $constructor.LastIndexOf('if (', $aggressive, [StringComparison]::Ordinal)
$aggressiveEnd = $constructor.IndexOf('}', $aggressive, [StringComparison]::Ordinal) + 1
if ($aggressive -lt 0 -or $aggressiveStart -lt 0) { throw 'Missing initial aggressive mode.' }
$template = $template.Replace('// CONSTRUCTOR_AGGRESSIVE', $constructor.Substring($aggressiveStart, $aggressiveEnd - $aggressiveStart))
$template = $template.Replace('// CONSTRUCTOR_COUNTDOWNS', (Select-ReferenceRange $constructor "// don't set these variables" '// Set UFO size'))
$template = $template.Replace('// CONSTRUCTOR_UFO_SIZE', (Select-ReferenceRange $constructor '// Set UFO size' '// Get crafts height'))
$shield = Select-ReferenceRange $constructor '// Set this as the interception handling UFO shield recharge' "`n}"
$template = $template.Replace('// CONSTRUCTOR_SHIELD_HANDLE', $shield)
$template = $template.Replace('// DOGFIGHT_METHODS', (@(
    'void DogfightState::think()', 'void DogfightState::endDogfight()', 'void DogfightState::animate()', 'void DogfightState::update()',
    'void DogfightState::fireWeapon(int i)', 'void DogfightState::ufoFireWeapon()', 'void DogfightState::minimumDistance()',
    'void DogfightState::maximumDistance()', 'void DogfightState::aggressiveDistance()',
    'void DogfightState::setStatus(const std::string &status)', 'void DogfightState::btnStandoffPress(Action *)',
    'void DogfightState::btnCautiousPress(Action *)', 'void DogfightState::btnStandardPress(Action *)',
    'void DogfightState::btnAggressivePress(Action *)', 'void DogfightState::btnDisengagePress(Action *)'
) | ForEach-Object { Select-ReferenceBlock $dogfight $_ }) -join "`n")
if ($template -match '// [A-Z_]+\r?\n' -and $template -match '// (PROJECTILE|CRAFT|UFO|CONSTRUCTOR|DOGFIGHT|DAMAGE)_[A-Z_]+') { throw 'Unreplaced probe marker.' }
Invoke-ReferenceCapture -Name 'strategic-dogfight' -Source $template -Options '/W3'
