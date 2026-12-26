# What the capture-*-reference.ps1 scripts share: the pinned C++ reference checkout, cutting blocks out of its sources, and
# compiling and running a probe with MSVC. A capture script says only what its own probe needs.
#
#     Import-Module (Join-Path $PSScriptRoot 'ReferenceCapture.psm1') -Force
#     $repository, $reference = Open-Reference $ReferenceRoot
#     Invoke-ReferenceCapture -Name 'strategic-time' -Source $template
#
# The manifests pin this file beside the script that made their fixture: after a change here, capture again and compare
# (tools/compare-captures.ps1) before the digests are updated.

$ErrorActionPreference = 'Stop'
$ReferenceCommit = '4df3a5e571a1a4b5e8a46d3161fb2e21a2adba15'
$RepositoryPath = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$ReferencePath = $null
$Utf8 = [Text.UTF8Encoding]::new($false)

# Finds the reference checkout (the argument, OXCE_REFERENCE_ROOT, then the usual places beside this repository), requires the
# pinned commit and returns the repository's and the reference's paths.
function Open-Reference([string]$ReferenceRoot) {
    if ($PSVersionTable.PSEdition -eq 'Core' -and -not $IsWindows) { throw 'The reference captures need Windows and the Visual Studio C++ tools.' }
    $found = @($ReferenceRoot, $env:OXCE_REFERENCE_ROOT, (Join-Path $RepositoryPath '..\oxce-bai'), (Join-Path $RepositoryPath '..\..\CPP\oxce-bai')) |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if (-not $found) { throw 'Could not find the C++ reference checkout. Pass -ReferenceRoot or set OXCE_REFERENCE_ROOT.' }
    $path = (Resolve-Path -LiteralPath $found).Path
    $commit = "$(& git -c "safe.directory=$path" -C $path rev-parse HEAD)".Trim()
    if ($LASTEXITCODE -ne 0 -or $commit -ne $ReferenceCommit) {
        throw "The reference checkout must be at the pinned commit $ReferenceCommit; found '$commit'."
    }
    $script:ReferencePath = $path
    return $RepositoryPath, $path
}

function Read-ReferenceFile([string]$RelativePath) { return [IO.File]::ReadAllText((Join-Path $ReferencePath $RelativePath)) }

# The text from the signature to the brace that closes the first one after it.
function Select-ReferenceBlock([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing in the reference source: $Signature" }
    $opening = $Source.IndexOf('{', $start)
    if ($opening -lt 0) { throw "No block follows in the reference source: $Signature" }
    $depth = 1; $end = $opening + 1
    while ($depth -gt 0 -and $end -lt $Source.Length) {
        if ($Source[$end] -eq '{') { $depth++ }
        if ($Source[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced block in the reference source: $Signature" }
    return $Source.Substring($start, $end - $start)
}

function Read-ReferenceBlock([string]$RelativePath, [string]$Signature) {
    return Select-ReferenceBlock (Read-ReferenceFile $RelativePath) $Signature
}

# The text from the first marker up to, not including, the next one after it.
function Select-ReferenceRange([string]$Source, [string]$From, [string]$To) {
    $start = $Source.IndexOf($From, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing in the reference source: $From" }
    $end = $Source.IndexOf($To, $start + $From.Length, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Missing in the reference source after '$From': $To" }
    return $Source.Substring($start, $end - $start)
}

function Remove-ReferenceIncludes([string]$Source) {
    return (($Source -split "`n") | Where-Object { $_ -notmatch '^\s*#(include|pragma)' }) -join "`n"
}

function Assert-ReferenceContains([string]$RelativePath, [string]$Text) {
    # Windows PowerShell 5.1 has no String.Contains(String, StringComparison) overload.
    if ((Read-ReferenceFile $RelativePath).IndexOf($Text, [StringComparison]::Ordinal) -lt 0) { throw "Missing reference fragment in $RelativePath" }
}

# Compiles one probe in artifacts/reference-<Name>, runs it, writes its output as UTF-8 with LF and returns the written path.
function Invoke-ReferenceCapture {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Name,
        # The probe: a file of this repository (-Probe), or a text made of a template and reference code (-Source), which is written
        # to the work folder as <ProbeStem>.cpp.
        [string]$Probe,
        [string]$Source,
        [string]$ProbeStem = ($Name.Replace('-', '_') + '_probe'),
        # Where the output goes; the work folder's <Name>.actual.json when it is not given.
        [string]$OutputPath,
        # Write the output as canonical JSON (Oxce.FixtureTool normalize; it must be restored).
        [switch]$Normalize,
        [string[]]$Arguments = @(),
        [string[]]$Options = @(),
        [string[]]$Include = @(),
        [string[]]$Sources = @(),
        [string[]]$LinkOptions = @(),
        # Compile the reference's rapidyaml in.
        [switch]$RapidYaml,
        # The reference's SDL libraries to link, for example SDL, SDL_mixer; their DLLs are copied beside the probe.
        [string[]]$Sdl = @()
    )
    if (-not $ReferencePath) { throw 'Open-Reference comes first.' }
    $work = Join-Path $RepositoryPath "artifacts\reference-$Name"
    [IO.Directory]::CreateDirectory($work) | Out-Null
    if ($Probe) {
        $probePath = Join-Path $RepositoryPath $Probe
        $ProbeStem = [IO.Path]::GetFileNameWithoutExtension($probePath)
    }
    else {
        $probePath = Join-Path $work "$ProbeStem.cpp"
        [IO.File]::WriteAllText($probePath, $Source)
    }
    $executable = Join-Path $work "$ProbeStem.exe"

    if ($RapidYaml) {
        $yaml = Join-Path $ReferencePath 'libs\rapidyaml'
        $Options += '/D_CRT_SECURE_NO_WARNINGS'
        $Include += $yaml
        $Sources += Get-ChildItem (Join-Path $yaml 'c4') -Recurse -Filter *.cpp | Sort-Object FullName | ForEach-Object { $_.FullName }
    }
    $libraries = Join-Path $ReferencePath 'deps\lib\x64'
    if ($Sdl) {
        $Include += Join-Path $ReferencePath 'deps\include\SDL'
        $LinkOptions = @("/LIBPATH:`"$libraries`"") + ($Sdl | ForEach-Object { "$_.lib" }) + $LinkOptions
    }

    $vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere)) { throw "Visual Studio Installer's vswhere.exe was not found." }
    $devCommand = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find Common7\Tools\VsDevCmd.bat
    if (-not $devCommand) { throw 'A Visual Studio C++ x64 toolchain was not found.' }
    foreach ($value in @($devCommand, $work, $probePath, $executable, $libraries) + $Include + $Sources) {
        if ($value -match '["&|<>^]') { throw "A capture path holds a character that is unsafe for cmd.exe: $value" }
    }
    $compile = @("call `"$devCommand`" -no_logo -arch=x64 -host_arch=x64 && cd /d `"$work`" && cl.exe /nologo /std:c++20 /EHsc") + $Options +
        ($Include | ForEach-Object { "/I`"$_`"" }) + "`"$probePath`"" + ($Sources | ForEach-Object { "`"$_`"" }) + "/Fe:`"$executable`""
    if ($LinkOptions) { $compile += @('/link') + $LinkOptions }
    & $env:ComSpec /d /c ($compile -join ' ') | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "The reference probe of '$Name' failed to compile." }
    foreach ($library in $Sdl) { Copy-Item -LiteralPath (Join-Path $libraries "$library.dll") -Destination $work -Force }

    $raw = & $executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "The reference probe of '$Name' failed." }
    $text = ($raw -join "`n") + "`n"
    $destination = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $work "$Name.actual.json" }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
    if ($Normalize) {
        $rawPath = Join-Path $work ([IO.Path]::GetFileNameWithoutExtension($destination) + '.raw.json')
        [IO.File]::WriteAllText($rawPath, $text, $Utf8)
        & dotnet run --project (Join-Path $RepositoryPath 'tools\Oxce.FixtureTool') --configuration Release --no-restore -- normalize $rawPath $destination | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "The output of '$Name' could not be normalized." }
    }
    else { [IO.File]::WriteAllText($destination, $text, $Utf8) }
    return $destination
}

Export-ModuleMember -Function Open-Reference, Read-ReferenceFile, Select-ReferenceBlock, Read-ReferenceBlock, Select-ReferenceRange,
    Remove-ReferenceIncludes, Assert-ReferenceContains, Invoke-ReferenceCapture
