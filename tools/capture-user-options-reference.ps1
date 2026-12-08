[CmdletBinding()]
param([string]$ReferenceRoot = 'D:\Development\Projects\CPP\oxce-bai')
$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$reference = (Resolve-Path -LiteralPath $ReferenceRoot).Path
$commit = (& git -c "safe.directory=$reference" -C $reference rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $commit -ne '4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15') { throw 'Unexpected reference revision.' }
function Read-Method([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing method $Signature" }
    $opening = $Source.IndexOf('{', $start)
    $depth = 1; $end = $opening + 1
    while ($depth -gt 0 -and $end -lt $Source.Length) {
        if ($Source[$end] -eq '{') { $depth++ }
        if ($Source[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced method $Signature" }
    return $Source.Substring($start, $end - $start)
}
$options = [IO.File]::ReadAllText((Join-Path $reference 'src/Engine/Options.cpp'))
$header = [IO.File]::ReadAllText((Join-Path $reference 'src/Engine/Options.h'))
$functions = @('createOptionsOXC', 'createAdvancedOptionsOXC', 'createControlsOXC', 'createOptionsOXCE', 'createAdvancedOptionsOXCE',
    'createControlsOXCE', 'createOptionsOTHER', 'createAdvancedOptionsOTHER', 'createControlsOTHER') |
    ForEach-Object { Read-Method $options "void $_()" }
$enumStart = $header.IndexOf('enum ScrollType', [StringComparison]::Ordinal)
$enumEnd = $header.IndexOf('/**', $enumStart, [StringComparison]::Ordinal)
$template = [IO.File]::ReadAllText((Join-Path $repository 'fixtures/reference-probes/platform/user_options_probe.cpp'))
$template = $template.Replace('// ENUMS', $header.Substring($enumStart, $enumEnd - $enumStart))
$template = $template.Replace('// OPTIONS_INC', [IO.File]::ReadAllText((Join-Path $reference 'src/Engine/Options.inc.h')))
$template = $template.Replace('// CREATE_FUNCTIONS', ($functions -join "`n"))
$work = Join-Path $repository 'artifacts/reference-user-options'
[IO.Directory]::CreateDirectory($work) | Out-Null
$probe = Join-Path $work 'user_options_probe.cpp'
$exe = Join-Path $work 'user_options_probe.exe'
[IO.File]::WriteAllText($probe, $template)
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$devCommand = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find Common7\Tools\VsDevCmd.bat
if (-not $devCommand) { throw 'Visual Studio C++ tools not found.' }
$include = Join-Path $reference 'deps/include/SDL'
foreach ($value in @($devCommand, $probe, $exe, $work, $include)) {
    if ($value -match '["&|<>^]') { throw 'Unsafe cmd.exe path.' }
}
$compile = 'call "{0}" -no_logo -arch=x64 -host_arch=x64 && cd /d "{1}" && cl.exe /nologo /std:c++20 /EHsc /I"{4}" "{2}" /Fe:"{3}"' -f $devCommand, $work, $probe, $exe, $include
& $env:ComSpec /d /c $compile
if ($LASTEXITCODE -ne 0) { throw 'Reference probe compilation failed.' }
$raw = & $exe
if ($LASTEXITCODE -ne 0) { throw 'Reference probe execution failed.' }
$rawPath = Join-Path $work 'user-options.raw.json'
[IO.File]::WriteAllText($rawPath, ($raw -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
$output = Join-Path $work 'user-options.actual.json'
& dotnet run --project (Join-Path $repository 'tools/Oxce.FixtureTool') --configuration Release --no-restore -- normalize $rawPath $output
if ($LASTEXITCODE -ne 0) { throw 'The C++ output could not be normalized.' }
Write-Output $output
