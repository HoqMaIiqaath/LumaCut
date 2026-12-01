<#
.SYNOPSIS
    Create the public Windows kit from a self-contained LumaCut publish directory.
.EXAMPLE
    .\scripts\make-kit.ps1 -Payload .\bin\payload -OutputDirectory .\dist
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$package = Join-Path $project 'packaging'
$kit = Join-Path $package 'kit'
$app = (Resolve-Path -LiteralPath $Payload).ProviderPath
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
. (Join-Path $PSScriptRoot 'public-core.ps1')
$libraries = Get-AppLibraries $app
$version = Get-ReleaseVersion $libraries
$archive = Join-Path $dest "LumaCut-$version-win-x64-Kit.zip"
if (Test-Path -LiteralPath $archive) { throw "File already exists: $archive" }
[void][IO.Directory]::CreateDirectory($dest)
$stage = [IO.Directory]::CreateDirectory((Join-Path $project ('bin\kit-' + [Guid]::NewGuid().ToString('N')))).FullName

try {
    $core = Join-Path $stage 'core'
    $tools = [IO.Directory]::CreateDirectory((Join-Path $stage 'tools')).FullName
    Copy-PublicCore $app $core $libraries $version
    foreach ($file in 'setup.nsi','portable.nsi','payload.nsi','common.nsh') {
        Copy-To (Join-Path $package $file) (Join-Path $tools $file)
    }
    Copy-To (Join-Path $kit 'tools.json') (Join-Path $tools 'tools.json')
    Copy-To (Join-Path $PSScriptRoot 'media-assets.json') (Join-Path $tools 'media-assets.json')
    Copy-To (Join-Path $project 'LumaCut.ico') (Join-Path $tools 'LumaCut.ico')
    Copy-To (Join-Path $kit 'Make-LumaCut.cmd') (Join-Path $stage 'Make-LumaCut.cmd')
    Copy-To (Join-Path $project 'docs\MEDIA-DISTRIBUTION.md') (Join-Path $tools 'media-notices\MEDIA-DISTRIBUTION.md')
    foreach ($name in 'Copyright','LICENSE.GPL','LICENSE.LGPL') {
        Copy-To (Join-Path $project "docs\licenses\mpv\$name") (Join-Path $tools "media-notices\mpv\$name")
    }
    Copy-To (Join-Path $project 'docs\licenses\vulkan\Apache-2.0.txt') (Join-Path $tools 'media-notices\mpv\Apache-2.0.txt')
    [IO.File]::WriteAllText((Join-Path $tools 'version.txt'), $version)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $csc /nologo /target:exe /platform:x64 /optimize+ /debug- /codepage:65001 "/out:$tools\Assemble.exe" /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll (Join-Path $kit 'Assemble.cs') (Join-Path $package 'media\ReleaseAssets.cs')
    if ($LASTEXITCODE) { throw 'Could not compile the kit assembler.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
    Get-Item -LiteralPath $archive | Select-Object FullName, Length
} finally {
    # Only this invocation created the unique directory directly under project/bin.
    [IO.Directory]::Delete($stage, $true)
}
