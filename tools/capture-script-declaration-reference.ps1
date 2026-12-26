[CmdletBinding()]
param(
    [string] $ReferenceRoot,
    [string] $OutputPath = (Join-Path $PSScriptRoot "..\artifacts\reference-script-declaration\script-declaration.actual.json")
)

$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
$repository, $reference = Open-Reference $ReferenceRoot
Invoke-ReferenceCapture -Name 'script-declaration' -Probe 'fixtures/reference-probes/scripting/script_declaration_probe.cpp' `
    -RapidYaml -Options '/O2', '/Gy', '/DNDEBUG' `
    -Include (Join-Path $reference 'src'), (Join-Path $reference 'deps/include/SDL') `
    -Sources (Join-Path $reference 'src/Engine/Script.cpp'), (Join-Path $reference 'src/Engine/Yaml.cpp') -LinkOptions '/OPT:REF' `
    -OutputPath $OutputPath
