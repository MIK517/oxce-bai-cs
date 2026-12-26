[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/savegames/strategic_world_newborn_monthly_probe.cpp'))
$template = $template.Replace('// WEIGHTED_CHOOSE', (Read-ReferenceBlock 'src/Savegame/WeightedOptions.cpp' 'std::string WeightedOptions::choose() const'))
$template = $template.Replace('// GENERATE_UPGRADE', (Read-ReferenceBlock 'src/Mod/AlienDeployment.cpp' 'std::string AlienDeployment::generateAlienBaseUpgrade('))
$template = $template.Replace('// SET_DEPLOYMENT', (Read-ReferenceBlock 'src/Savegame/AlienBase.cpp' 'void AlienBase::setDeployment('))
$template = $template.Replace('// EVOLUTION', (Read-ReferenceBlock 'src/Geoscape/GeoscapeState.cpp' 'bool GeoscapeState::attemptAlienRaceEvolution('))
$template = $template.Replace('// CRAFT_DESTINATION', (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'if (const auto& dest = reader["dest"])'))
$template = $template.Replace('// CRAFT_FINISH_LOADING', (Read-ReferenceBlock 'src/Savegame/Craft.cpp' 'void Craft::finishLoading('))
$source = Read-ReferenceFile 'src/Geoscape/GeoscapeState.cpp'
$start = $source.IndexOf('// Alien base upgrades happen only AFTER the first game month')
$end = $source.IndexOf("`n}`n", $start)
if ($start -lt 0 -or $end -le $start) { throw 'Missing monthly upgrade/evolution block.' }
$template = $template.Replace('// MONTHLY_BLOCK', $source.Substring($start, $end - $start))
Invoke-ReferenceCapture -Name 'strategic-world-newborn-monthly' -Source $template
