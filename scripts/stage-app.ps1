<#
.SYNOPSIS
    Prepare the same offline x64 editor used by Setup and Portable.
.EXAMPLE
    .\scripts\stage-app.ps1 -MediaPayload .\bin\media -Output .\bin\payload
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MediaPayload,
    [Parameter(Mandatory)][string]$Output,
    [string]$Version,
    [string]$DotNet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'modern\LumaCut.Modern.csproj'
$artifacts = Join-Path $root 'bin\distribution-build'
$media = (Get-Item -LiteralPath $MediaPayload).FullName
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$cli = (Get-Command $DotNet -CommandType Application | Select-Object -First 1).Source

foreach ($tool in 'runtime\mpv\mpv.exe','runtime\ffmpeg\ffmpeg.exe','runtime\ffmpeg\ffprobe.exe') {
    if (!(Test-Path -LiteralPath (Join-Path $media $tool) -PathType Leaf)) { throw "Incomplete media payload: $tool" }
}
if (Test-Path -LiteralPath $dest) {
    if (Get-ChildItem -LiteralPath $dest -Force) { throw "Use an empty output directory: $dest" }
}

# Do not change the normal, framework-dependent development build. Leave WPF
# untrimmed: runtime-loaded XAML and its control templates rely on reflection.
$versionOverride = @()
if ($Version) { $versionOverride += "-p:Version=$Version" }
& $cli publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false @versionOverride "-p:PathMap=$root=/_/LumaCut" --artifacts-path $artifacts --output $dest --nologo
if ($LASTEXITCODE -ne 0) { throw 'Publishing the x64 Windows desktop app failed.' }
Get-ChildItem -LiteralPath $media | Copy-Item -Destination $dest -Recurse
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination $dest

$notices = [IO.Directory]::CreateDirectory((Join-Path $dest 'licenses\dotnet')).FullName
Copy-Item -LiteralPath (Join-Path $root 'docs\licenses\nsis') -Destination (Join-Path $dest 'licenses') -Recurse
$sdk = Split-Path -Parent $cli
foreach ($name in 'LICENSE.txt','ThirdPartyNotices.txt') {
    Copy-Item -LiteralPath (Join-Path $sdk $name) -Destination (Join-Path $notices "Microsoft-$name")
}
# Use the notices for the runtime packs that were actually published.
$assets = Get-Content -Raw -LiteralPath (Join-Path $artifacts 'obj\LumaCut.Modern\project.assets.json') | ConvertFrom-Json
$config = Get-Content -Raw -LiteralPath (Join-Path $dest 'LumaCut.runtimeconfig.json') | ConvertFrom-Json
foreach ($framework in $config.runtimeOptions.includedFrameworks) {
    $id = $framework.name.ToLowerInvariant() + '.runtime.win-x64'
    $relative = Join-Path $id $framework.version
    $pack = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object { Join-Path $_ $relative } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
    if (!$pack) { throw "Missing restored runtime pack: $relative" }
    $files = @(Get-ChildItem -LiteralPath $pack -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$')
    if (!$files) { throw "Missing runtime license: $relative" }
    foreach ($file in $files) {
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $notices ($framework.name + '-' + $file.Name))
    }
}
Write-Output "Offline payload: $dest"
