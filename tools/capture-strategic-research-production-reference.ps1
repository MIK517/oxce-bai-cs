[CmdletBinding()]
param([string]$ReferenceRoot)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $null = Open-Reference $ReferenceRoot
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures\reference-probes\savegames\strategic_research_production_probe.cpp'))
$template = $template.Replace('// RESEARCH_STEP', (Read-ReferenceBlock 'src\Savegame\ResearchProject.cpp' 'bool ResearchProject::step()'))
$template = $template.Replace('// RESEARCH_FINISHED', (Read-ReferenceBlock 'src\Savegame\ResearchProject.cpp' 'bool ResearchProject::isFinished()'))
$template = $template.Replace('// RESEARCH_PROGRESS', (Read-ReferenceBlock 'src\Savegame\ResearchProject.cpp' 'std::string ResearchProject::getResearchProgress() const'))
$template = $template.Replace('// PRODUCTION_AMOUNT', (Read-ReferenceBlock 'src\Savegame\Production.cpp' 'int Production::getAmountProduced() const'))
Assert-ReferenceContains 'src\Savegame\Production.cpp' 'g->setFunds(g->getFunds() - _rules->getManufactureCost());'
Assert-ReferenceContains 'src\Savegame\Base.cpp' '_scientists += project->getAssigned();'
Invoke-ReferenceCapture -Name 'strategic-research-production' -Source $template
