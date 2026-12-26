[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$source = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$method = $source.IndexOf('bool GeoscapeState::processMissionSite(', [StringComparison]::Ordinal)
$start = $source.IndexOf('bool removeSite = site->getSecondsRemaining() < 30 * 60;', $method, [StringComparison]::Ordinal)
$end = $source.IndexOf('if (removeSite)', $start, [StringComparison]::Ordinal)
$score = $source.IndexOf('int score = removeSite ?', $end, [StringComparison]::Ordinal)
$scoreEnd = $source.IndexOf(';', $score) + 1
if ($method -lt 0 -or $start -lt 0 -or $end -lt 0 -or $score -lt 0 -or $scoreEnd -le $score) { throw 'Missing reference site-timer statements.' }
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_site_timer_probe.cpp'))
$template = $template.Replace('// TIMER_AND_FOLLOWERS', $source.Substring($start, $end - $start))
$template = $template.Replace('// SCORE', $source.Substring($score, $scoreEnd - $score))
$hour = $source.IndexOf('void GeoscapeState::time1Hour()', [StringComparison]::Ordinal)
$discovery = $source.IndexOf('bool postpone = false;', $hour, [StringComparison]::Ordinal)
$discoveryEnd = $source.IndexOf('updateSlackingIndicator();', $discovery, [StringComparison]::Ordinal)
if ($hour -lt 0 -or $discovery -lt 0 -or $discoveryEnd -le $discovery) { throw 'Missing hourly site discovery statements.' }
$template = $template.Replace('// DISCOVERY', $source.Substring($discovery, $discoveryEnd - $discovery))
$saveSource = Read-ReferenceFile 'src/Savegame/SavedGame.cpp'
$counterStart = $saveSource.IndexOf('void SavedGame::increaseCustomCounter(', [StringComparison]::Ordinal)
$decreaseStart = $saveSource.IndexOf('void SavedGame::decreaseCustomCounter(', $counterStart, [StringComparison]::Ordinal)
$counterEnd = $saveSource.IndexOf('/**', $decreaseStart, [StringComparison]::Ordinal)
if ($counterStart -lt 0 -or $decreaseStart -lt 0 -or $counterEnd -le $decreaseStart) { throw 'Missing reference counter methods.' }
$template = $template.Replace('// COUNTER_METHODS', $saveSource.Substring($counterStart, $counterEnd - $counterStart))
$template = $template.Replace('// TARGET_DESTRUCTOR', (Read-ReferenceBlock 'src/Savegame/Target.cpp' 'Target::~Target()'))
$template = $template.Replace('// UFO_DESTINATION', (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'void Ufo::setDestination(Target *dest)'))
$template = $template.Replace('// UFO_RESET', (Read-ReferenceBlock 'src/Savegame/Ufo.cpp' 'void Ufo::resetOriginalDestination(bool debugHelper)'))
Invoke-ReferenceCapture -Name 'strategic-site-timer' -Source $template
