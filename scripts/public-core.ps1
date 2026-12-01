# Shared public payload allowlist. Do not take media binaries or development files from the staging tree.
function Copy-To([string]$From, [string]$To) {
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $To))
    Copy-Item -LiteralPath $From -Destination $To
}

function Get-AppLibraries([string]$app) {
    $deps = Get-Content -Raw -LiteralPath (Join-Path $app 'LumaCut.deps.json') | ConvertFrom-Json
    return $deps.targets.PSObject.Properties[$deps.runtimeTarget.name].Value.PSObject.Properties
}

function Get-ReleaseVersion($libraries) {
    $appId = $libraries.Name | Where-Object { $_ -match '^LumaCut/\d+\.\d+\.\d+$' }
    if (!$appId) { throw 'Expected a published release version such as LumaCut/0.1.0.' }
    return $appId.Substring(8)
}

function Copy-PublicCore([string]$app, [string]$core, $libraries, [string]$version) {
    $appId = "LumaCut/$version"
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
}
