[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(\.\d+)?$')][string]$Version,
    [string]$MakeNsis = 'makensis.exe'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sources = Join-Path $root 'packaging'
$compiler = (Get-Command $MakeNsis -CommandType Application).Source
$payloadPath = (Resolve-Path -LiteralPath $Payload).ProviderPath.TrimEnd('\')
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory).TrimEnd('\')
if (-not (Test-Path -LiteralPath "$payloadPath\LumaCut.exe" -PathType Leaf)) {
    throw 'Payload must contain the ready-to-run LumaCut.exe and its dependencies.'
}
if ($outputPath -eq $payloadPath -or $outputPath.StartsWith($payloadPath + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The output directory must be outside the input payload.'
}
$numbers = @($Version.Split('.') | ForEach-Object { [uint16]::Parse($_) })
if ($numbers.Count -eq 3) { $numbers += 0 }

$buildId = [Guid]::NewGuid().ToString('N')
$stem = "LumaCut-$Version-win-x64"
$work = Join-Path $root "bin\packaging\$buildId"
$archive = Join-Path $work 'payload.exe'
$cleanFiles = Join-Path $work 'cleanup.nsh'
$files = @(Get-ChildItem -LiteralPath $payloadPath -Recurse -Force -File)
$directories = @(Get-ChildItem -LiteralPath $payloadPath -Recurse -Force -Directory)
foreach ($item in @($files + $directories)) {
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Stage ordinary files, not symbolic links, in the release payload: $($item.FullName)"
    }
}
$sizeKiB = [math]::Ceiling(($files | Measure-Object -Property Length -Sum).Sum / 1KB)

function Invoke-Compiler([string]$ScriptName, [string]$OutFile) {
    $options = @('/V2', '/INPUTCHARSET', 'UTF8', "/DVERSION=$Version", "/DFILE_VERSION=$($numbers -join '.')",
        "/DBUILD_ID=$buildId", "/DSIZE_KIB=$sizeKiB", "/DICON=$root\LumaCut.ico",
        "/DPAYLOAD=$payloadPath", "/DARCHIVE=$archive", "/DCLEAN_FILES=$cleanFiles", "/DOUTFILE=$OutFile")
    if ($ScriptName -eq 'setup.nsi') {
        $options += "/DARCHIVE_KIB=$([math]::Ceiling((Get-Item -LiteralPath $archive).Length / 1KB))"
    }
    & $compiler @options (Join-Path $sources $ScriptName)
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $OutFile -PathType Leaf)) {
        throw "NSIS failed to compile $ScriptName (exit $LASTEXITCODE)."
    }
}

function OwnedPath([IO.FileSystemInfo]$Entry) {
    $relative = $Entry.FullName.Substring($payloadPath.Length + 1)
    # Escape an actual dollar sign, never an NSIS variable from a payload filename.
    return '$INSTDIR\' + $relative.Replace('$', '$$')
}

$names = @("$stem-Portable.exe", "$stem-Setup.exe")
foreach ($name in $names) {
    if (Test-Path -LiteralPath (Join-Path $outputPath $name)) { throw "$name already exists. Use a new output directory." }
}
[void][IO.Directory]::CreateDirectory($work)
[void][IO.Directory]::CreateDirectory($outputPath)
$cleanup = @(
    foreach ($file in $files) { 'Delete "' + (OwnedPath $file) + '"' }
    foreach ($dir in ($directories | Sort-Object { $_.FullName.Length } -Descending)) {
        'RMDir "' + (OwnedPath $dir) + '"'
    }
)
[IO.File]::WriteAllLines($cleanFiles, [string[]]$cleanup, [Text.UTF8Encoding]::new($true))
try {
    Invoke-Compiler 'payload.nsi' $archive
    Invoke-Compiler 'portable.nsi' (Join-Path $work $names[0])
    Invoke-Compiler 'setup.nsi' (Join-Path $work $names[1])
    foreach ($name in $names) {
        [IO.File]::Move((Join-Path $work $name), (Join-Path $outputPath $name))
        Get-Item -LiteralPath (Join-Path $outputPath $name) | Select-Object FullName, Length
    }
    Write-Host "Portable cache: %LOCALAPPDATA%\LumaCut\PortableCache\$buildId"
} finally {
    foreach ($file in @($archive, $cleanFiles, (Join-Path $work $names[0]), (Join-Path $work $names[1]))) {
        [IO.File]::Delete($file)
    }
    [IO.Directory]::Delete($work)
}
