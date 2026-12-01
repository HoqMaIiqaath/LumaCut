param(
    [string]$Output = (Join-Path $PSScriptRoot 'bin\modern\LumaCut.exe'),
    [string]$DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'modern\LumaCut.Modern.csproj'
$published = Join-Path $PSScriptRoot 'modern\bin\Release\net10.0-windows\win-x64\publish'
& $DotNet publish $project --configuration Release --output $published --nologo
if ($LASTEXITCODE -ne 0) { throw "Could not publish LumaCut. This build requires the .NET 10 SDK or later." }

$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
$binary = Join-Path $published 'LumaCut.exe'
if ($binary -ne $destination) { Copy-Item -LiteralPath $binary -Destination $destination -Force }
Get-Item -LiteralPath $destination | Select-Object FullName,Length
