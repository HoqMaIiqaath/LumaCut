<#
.SYNOPSIS
    Install LumaCut's pinned x64 preview player into runtime/mpv without changing Windows file associations.
.DESCRIPTION
    Run on 64-bit Windows with PowerShell 5.1+ and 7-Zip.
    mpv lists this Windows builder at https://mpv.io/installation/. This script verifies the release asset before extracting it.
    Binary and build recipe: https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261111
    Player source and license terms: https://github.com/mpv-player/mpv/tree/bcde6b93cc
    Keep the bundled notices, Copyright, LICENSE.GPL and LICENSE.LGPL with the runtime. Dependencies retain their own licenses.
.EXAMPLE
    .\scripts\get-mpv.ps1
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$runtime = Join-Path $root 'runtime'
$destination = Join-Path $runtime 'mpv'
$commit = 'bcde6b93cc'
$tag = '20261111'
$archive = "mpv-x86_64-${tag}-git-${commit}.7z"
$baseUrl = "https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/$tag"
$expected = 'f259b5fd4b5c395617c948a4fadcdf55bba1c5282fb7c13e88626b3f71072baf'
$cache = Join-Path ([System.IO.Path]::GetTempPath()) $archive

if (Test-Path -LiteralPath $destination) {
    $console = Join-Path $destination 'mpv.com'
    if (Test-Path -LiteralPath $console) {
        $version = @(& $console --no-config --version)[0]
        if ($version -match 'v0\.42\.0-38-gbcde6b93c' -and (Test-Path -LiteralPath (Join-Path $destination 'LICENSE.GPL'))) {
            Write-Output "Ready: $version"
            return
        }
    }
    throw "A different or incomplete runtime already exists at $destination. Move it elsewhere before installing the pinned build."
}

$seven = Get-Command 7z.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source
if (!$seven) { $seven = Join-Path $env:ProgramFiles '7-Zip\7z.exe' }
if (!(Test-Path -LiteralPath $seven -PathType Leaf)) { throw '7-Zip is required. Install it from https://www.7-zip.org/ and rerun.' }

if (!(Test-Path -LiteralPath $cache)) {
    $partial = "$cache.$([guid]::NewGuid().ToString('N')).partial"
    Invoke-WebRequest -UseBasicParsing "$baseUrl/$archive" -OutFile $partial
    if ((Get-FileHash -LiteralPath $partial).Hash -ne $expected) {
        throw "Download checksum mismatch: $partial. Nothing has been installed."
    }
    [IO.File]::Move($partial, $cache)
} elseif ((Get-FileHash -LiteralPath $cache).Hash -ne $expected) {
    throw "Cached file has an unexpected checksum. Move or replace $cache and rerun."
}

[void][IO.Directory]::CreateDirectory($runtime)
$staging = Join-Path $runtime ('.mpv-download-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($staging)
& $seven x $cache "-o$staging" -y -bso0 -bsp0
if ($LASTEXITCODE -ne 0) { throw "7-Zip failed to extract $archive (exit $LASTEXITCODE)." }
foreach ($name in 'Copyright','LICENSE.GPL','LICENSE.LGPL') {
    Invoke-WebRequest -UseBasicParsing "https://raw.githubusercontent.com/mpv-player/mpv/$commit/$name" -OutFile (Join-Path $staging $name)
}
[IO.Directory]::Move($staging, $destination)
Write-Output "Installed: $destination"
