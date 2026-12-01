$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('LumaCut-Cuts-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$exe = Join-Path $scratch 'CutRangeCheck.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /codepage:65001 /r:System.Web.Extensions.dll "/out:$exe" (Join-Path $root 'Session.cs') (Join-Path $root 'AppPaths.cs') (Join-Path $root 'JsonCodec.cs') (Join-Path $PSScriptRoot 'CutRangeCheck.cs')
if ($LASTEXITCODE -ne 0) { throw 'Cut range check failed to build.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'Cut range check failed.' }
