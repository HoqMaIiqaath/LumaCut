<#
.SYNOPSIS
    Build the two downloadable Windows executables from a full publisher staging
    tree. The media binaries are counted for installed size but are not embedded.
.EXAMPLE
    .\scripts\make-direct.ps1 -Payload .\bin\app -OutputDirectory .\dist
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$MakeNsis = 'makensis.exe'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = (Resolve-Path -LiteralPath $Payload).ProviderPath
. (Join-Path $PSScriptRoot 'public-core.ps1')
$libs = Get-AppLibraries $app
$version = Get-ReleaseVersion $libs
$work = [IO.Directory]::CreateDirectory((Join-Path $root ('bin\direct-' + [guid]::NewGuid().ToString('N')))).FullName
try {
    $core = Join-Path $work 'core'
    Copy-PublicCore $app $core $libs $version
    $prepare = [IO.Directory]::CreateDirectory((Join-Path $core 'prepare')).FullName
    $assetsFile = Join-Path $PSScriptRoot 'media-assets.json'
    Copy-Item -LiteralPath $assetsFile -Destination $prepare
    $tools = Get-Content -Raw -LiteralPath (Join-Path $root 'packaging\kit\tools.json') | ConvertFrom-Json
    @{ sevenZip = $tools.sevenZip } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $prepare 'tools.json') -Encoding UTF8
    $notices = @('MEDIA-DISTRIBUTION.md','mpv\Copyright','mpv\LICENSE.GPL','mpv\LICENSE.LGPL','mpv\Apache-2.0.txt')
    foreach ($name in $notices) {
        Copy-To (Join-Path $app "runtime\$name") (Join-Path $prepare "notices\$name")
    }
    $assets = Get-Content -Raw -LiteralPath $assetsFile | ConvertFrom-Json
    $inventory = @(
        $relativePaths = @($notices)
        foreach ($property in $assets.PSObject.Properties) {
            $asset = $property.Value
            foreach ($file in $asset.files) {
                $leaf = if ($asset.keepPaths) { $file.Replace('/', '\') } else { [IO.Path]::GetFileName($file) }
                $relativePaths += Join-Path $asset.folder $leaf
            }
        }
        foreach ($path in $relativePaths) {
            @{ path = "runtime\$path"; bytes = (Get-Item -LiteralPath (Join-Path $app "runtime\$path")).Length }
        }
        @{ path = 'runtime\.ready'; bytes = 0 }
    )
    $manifest = Join-Path $work 'installed-media.json'
    $inventory | ConvertTo-Json | Set-Content -Encoding UTF8 -LiteralPath $manifest
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $csc /nologo /target:winexe /optimize+ /debug- /platform:x64 /codepage:65001 "/out:$prepare\PrepareMedia.exe" "/win32icon:$root\LumaCut.ico" "/win32manifest:$root\app.manifest" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll (Join-Path $root 'packaging\media\ReleaseAssets.cs') (Join-Path $root 'packaging\first-run\PrepareMedia.cs')
    if ($LASTEXITCODE) { throw 'Could not compile the media downloader.' }
    & (Join-Path $PSScriptRoot 'build-release.ps1') -Payload $core -OutputDirectory $OutputDirectory -Version $version -MakeNsis $MakeNsis -FirstRunInventory $manifest
} finally {
    [IO.Directory]::Delete($work, $true)
}
