$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('LumaCut-QA-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$exe = Join-Path $scratch 'MediaQa.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /codepage:65001 /r:System.Drawing.dll /r:System.Xml.dll /r:System.Web.Extensions.dll "/out:$exe" (Join-Path $root 'Media.cs') (Join-Path $root 'VideoProbe.cs') (Join-Path $root 'FfmpegProcess.cs') (Join-Path $root 'Session.cs') (Join-Path $root 'AppPaths.cs') (Join-Path $root 'JsonCodec.cs') (Join-Path $PSScriptRoot 'MediaQa.cs') (Join-Path $PSScriptRoot 'DynamicHdrQa.cs')
if ($LASTEXITCODE -ne 0) { throw '不能编译媒体检验程序。' }
& $exe (Join-Path $PSScriptRoot 'media-fixtures') $scratch
if ($LASTEXITCODE -ne 0) { throw '媒体导出检验失败。' }
"QA 输出目录：$scratch"
