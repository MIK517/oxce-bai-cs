[CmdletBinding()]
param([string]$ReferenceRoot, [ValidateSet('catalog', 'first-load')][string]$Oracle = 'catalog')
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
$options = Read-ReferenceFile 'src/Engine/Options.cpp'
$header = Read-ReferenceFile 'src/Engine/Options.h'
$functions = @('createOptionsOXC', 'createAdvancedOptionsOXC', 'createControlsOXC', 'createOptionsOXCE', 'createAdvancedOptionsOXCE',
    'createControlsOXCE', 'createOptionsOTHER', 'createAdvancedOptionsOTHER', 'createControlsOTHER') |
    ForEach-Object { Select-ReferenceBlock $options "void $_()" }
$enumStart = $header.IndexOf('enum ScrollType', [StringComparison]::Ordinal)
$enumEnd = $header.IndexOf('/**', $enumStart, [StringComparison]::Ordinal)
$name = if ($Oracle -eq 'catalog') { 'user_options' } else { 'user_options_first_load' }
$label = if ($Oracle -eq 'catalog') { 'user-options' } else { 'user-options-first-load' }
$template = [IO.File]::ReadAllText((Join-Path $repository "fixtures/reference-probes/platform/${name}_probe.cpp"))
if ($Oracle -eq 'first-load') {
    # Mod::loadAll from the recommended options to the end of the options validation, verbatim
    $mod = Read-ReferenceFile 'src/Mod/Mod.cpp'
    $from = $mod.IndexOf("`t// recommended user options", [StringComparison]::Ordinal)
    $to = $mod.IndexOf("`tLog(LOG_INFO) << `"Loading ended.`";", $from, [StringComparison]::Ordinal)
    if ($from -lt 0 -or $to -lt 0) { throw 'Missing the options passes of Mod::loadAll.' }
    $template = $template.Replace('// MOD_PASSES', $mod.Substring($from, $to - $from))
}
$template = $template.Replace('// ENUMS', $header.Substring($enumStart, $enumEnd - $enumStart))
$template = $template.Replace('// OPTIONS_INC', (Read-ReferenceFile 'src/Engine/Options.inc.h'))
$template = $template.Replace('// CREATE_FUNCTIONS', ($functions -join "`n"))
Invoke-ReferenceCapture -Name 'user-options' -Source $template -ProbeStem "${name}_probe" -Include (Join-Path $reference 'deps/include/SDL') `
    -OutputPath (Join-Path $repository "artifacts/reference-user-options/$label.actual.json") -Normalize
