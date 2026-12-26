[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$globe = Read-ReferenceFile 'src/Geoscape/Globe.cpp'
$time = Read-ReferenceFile 'src/Savegame/GameTime.cpp'
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_landing_shade_probe.cpp'))
$template = $template.Replace('// CORD_HEADER', (Remove-ReferenceIncludes (Read-ReferenceFile 'src/Geoscape/Cord.h')))
$template = $template.Replace('// GAMETIME_DAYLIGHT', (Select-ReferenceBlock $time 'double GameTime::getDaylight() const'))
$template = $template.Replace('// GLOBE_STATIC_DATA', (Select-ReferenceRange $globe 'struct GlobeStaticData' 'struct Ocean'))
$template = $template.Replace('// CREATE_SHADOW_VALUE', (Select-ReferenceBlock $globe 'static inline Uint8 getShadowValue(const Cord& earth, const Cord& sun, const Sint16& noise)'))
$template = $template.Replace('// GLOBE_SUN_DIRECTION', (Select-ReferenceBlock $globe 'Cord Globe::getSunDirection(double lon, double lat) const'))
$shadeMethod = Select-ReferenceBlock $globe 'void Globe::getPolygonTextureAndShade(double lon, double lat, int *texture, int *shade) const'
$template = $template.Replace('// GLOBE_SHADE', (Select-ReferenceRange $shadeMethod 'int worldshades[32]' 'Polygon *t'))
if ($template -match '// (CORD|GAMETIME|GLOBE|CREATE)_[A-Z_]+') { throw 'Unreplaced probe marker.' }
Invoke-ReferenceCapture -Name 'strategic-landing-shade' -Source $template -Options '/W3'
