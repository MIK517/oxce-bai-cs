[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-script-core\script-core.actual.json"),
    [string] $ProbeStem = "script_core_probe",
    [switch] $AllowUnresolvedProviderSymbols,
    [string[]] $ExtraReferenceSources = @()
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
$extraSources = foreach ($relativeSource in $ExtraReferenceSources) {
    $fullSource = [IO.Path]::GetFullPath((Join-Path $reference $relativeSource))
    if (-not $fullSource.StartsWith($reference + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        -not (Test-Path -LiteralPath $fullSource -PathType Leaf) -or
        $fullSource -match '["&|<>^]') {
        throw "Extra reference source escapes the checkout or does not exist: $relativeSource"
    }
    $fullSource
}
$linkFlags = if ($AllowUnresolvedProviderSymbols) { '/OPT:REF', '/FORCE:UNRESOLVED' } else { '/OPT:REF' }
Invoke-ReferenceCapture -Name 'script-core' -Probe "fixtures/reference-probes/scripting/$ProbeStem.cpp" `
    -RapidYaml -Options '/O2', '/Gy', '/DNDEBUG' `
    -Include (Join-Path $reference 'src'), (Join-Path $reference 'deps/include/SDL') `
    -Sources (@((Join-Path $reference 'src/Engine/Script.cpp'), (Join-Path $reference 'src/Engine/Yaml.cpp')) + $extraSources) -LinkOptions $linkFlags `
    -OutputPath $OutputPath -Normalize
