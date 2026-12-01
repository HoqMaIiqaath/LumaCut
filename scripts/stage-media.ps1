<#
.SYNOPSIS
    Prepare the offline x64 media payload for the installer and portable executable.
.EXAMPLE
    .\scripts\stage-media.ps1 -Output .\qa\release-inputs\media -Cache D:\build-cache\lumacut
#>
[CmdletBinding()]
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\qa\release-inputs\media'),
    [string]$Cache = (Join-Path $PSScriptRoot '..\qa\release-inputs\downloads')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$cachePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Cache)
if (Test-Path -LiteralPath $destination) { throw "Choose a new output directory: $destination" }
$seven = (Get-Command 7z.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (!$seven) { $seven = Join-Path $env:ProgramFiles '7-Zip\7z.exe' }
if (!(Test-Path -LiteralPath $seven -PathType Leaf)) { throw 'Install 7-Zip or add 7z.exe to PATH.' }

function Get-ReleaseAsset([string]$url, [string]$expectedDigest) {
    $name = [IO.Path]::GetFileName($url)
    $asset = Join-Path $cachePath $name
    $download = !(Test-Path -LiteralPath $asset -PathType Leaf)
    $candidate = $asset
    if ($download) {
        $candidate = "$asset.$([guid]::NewGuid().ToString('N')).partial"
        Invoke-WebRequest -UseBasicParsing $url -OutFile $candidate
    }
    if ((Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -ne $expectedDigest) {
        throw "Archive does not match the upstream release: $candidate"
    }
    if ($download) { [IO.File]::Move($candidate, $asset) }
    return $asset
}

# Check the archives themselves; binaries on the build host's PATH may be shims,
# or a different FFmpeg build with the same executable names.
[void][IO.Directory]::CreateDirectory($cachePath)
$assets = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'media-assets.json') -Raw | ConvertFrom-Json

$stage = "$destination.$([guid]::NewGuid().ToString('N')).staging"
$player = Join-Path $stage 'runtime\mpv'
foreach ($property in $assets.PSObject.Properties) {
    $item = $property.Value
    $archive = Get-ReleaseAsset $item.url $item.sha256
    $out = [IO.Directory]::CreateDirectory((Join-Path $stage ("runtime\" + $item.folder))).FullName
    $members = @($item.files | ForEach-Object { ($item.prefix + $_).Replace('/', '\') })
    $action = if ($item.keepPaths) { 'x' } else { 'e' }
    & $seven $action $archive "-o$out" @members -y -bso0 -bsp0
    if ($LASTEXITCODE) { throw "Could not unpack $($property.Name) (7-Zip exit $LASTEXITCODE)." }
}
Copy-Item -LiteralPath (Join-Path $root 'docs\licenses\vulkan\Apache-2.0.txt') -Destination $player
foreach ($name in 'Copyright','LICENSE.GPL','LICENSE.LGPL') {
    Copy-Item -LiteralPath (Join-Path $root "docs\licenses\mpv\$name") -Destination $player
}
Copy-Item -LiteralPath (Join-Path $root 'docs\MEDIA-DISTRIBUTION.md') -Destination (Join-Path $stage 'runtime')
[IO.Directory]::Move($stage, $destination)
Write-Output "Prepared media: $destination"
