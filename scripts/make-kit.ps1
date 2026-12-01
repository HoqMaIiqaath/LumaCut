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
$deps = Get-Content -Raw -LiteralPath (Join-Path $app 'LumaCut.deps.json') | ConvertFrom-Json
$libraries = $deps.targets.PSObject.Properties[$deps.runtimeTarget.name].Value.PSObject.Properties
$appId = $libraries.Name | Where-Object { $_ -match '^LumaCut/\d+\.\d+\.\d+$' }
if (!$appId) { throw 'Expected a published release version such as LumaCut/0.1.0.' }
$version = $appId.Substring(8)
$archive = Join-Path $dest "LumaCut-$version-win-x64-Kit.zip"
if (Test-Path -LiteralPath $archive) { throw "File already exists: $archive" }
[void][IO.Directory]::CreateDirectory($dest)
$stage = [IO.Directory]::CreateDirectory((Join-Path $project ('bin\kit-' + [Guid]::NewGuid().ToString('N')))).FullName

function Copy-To([string]$From, [string]$To) {
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $To))
    Copy-Item -LiteralPath $From -Destination $To
}

try {
    $core = Join-Path $stage 'core'
    $tools = [IO.Directory]::CreateDirectory((Join-Path $stage 'tools')).FullName
    # Only ship the app, its SDK-declared runtime assemblies, localized resources,
    # and notices. The media runtime and build-host files are never inputs.
    $coreFiles = @('LumaCut.exe','LumaCut.runtimeconfig.json','LumaCut.deps.json','THIRD-PARTY-NOTICES.md')
    foreach ($library in $libraries) {
        if ($library.Name -ne $appId -and $library.Name -notmatch '^runtimepack\.Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.win-x64/') {
            throw "Review the new runtime dependency before publishing it: $($library.Name)"
        }
        foreach ($kind in 'runtime','native','resources') {
            $group = $library.Value.$kind
            if ($group) { $coreFiles += $group.PSObject.Properties.Name }
        }
    }
    foreach ($relative in $coreFiles) {
        Copy-To (Join-Path $app $relative) (Join-Path $core $relative)
    }
    foreach ($dir in Get-ChildItem $app -Directory | Where-Object Name -Match '^[a-z]{2}(-[A-Za-z]{2,4})?$') {
        foreach ($file in Get-ChildItem $dir.FullName -File -Filter '*.resources.dll') {
            Copy-To $file.FullName (Join-Path $core ($dir.Name + '\' + $file.Name))
        }
    }
    foreach ($file in Get-ChildItem (Join-Path $app 'licenses') -File -Recurse) {
        if ($file.Name -notmatch '^(COPYING|.*LICENSE.*|.*NOTICES.*)$') { throw "Unexpected notice: $($file.Name)" }
        Copy-To $file.FullName (Join-Path $core $file.FullName.Substring($app.Length + 1))
    }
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
    & $csc /nologo /target:exe /platform:x64 /optimize+ /debug- /codepage:65001 "/out:$tools\Assemble.exe" /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll (Join-Path $kit 'Assemble.cs')
    if ($LASTEXITCODE) { throw 'Could not compile the kit assembler.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
    Get-Item -LiteralPath $archive | Select-Object FullName, Length
} finally {
    # Only this invocation created the unique directory directly under project/bin.
    [IO.Directory]::Delete($stage, $true)
}
