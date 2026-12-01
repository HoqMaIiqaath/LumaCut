<#
.SYNOPSIS
    Run the embedded Windows player against synthetic SDR and PQ videos.
.DESCRIPTION
    Requires an interactive Windows desktop, the prepared mpv runtime and ffmpeg on PATH.
    The source is red for two seconds, then blue for three. The requested cuts are
    [0.1,0.9) and [3.1,4.2). A blue boundary frame proves the gap was skipped.
    The PQ fixture checks decoder signal interpretation, not monitor calibration.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!(Test-Path -LiteralPath (Join-Path $root 'runtime\mpv\mpv.exe'))) {
    throw 'mpv runtime is missing. Run scripts/get-mpv.ps1 from the project first.'
}
$ffmpeg = (Get-Command ffmpeg.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework 4.x 64-bit C# compiler is required.' }

$output = Join-Path $PSScriptRoot '.playback'
[void][IO.Directory]::CreateDirectory($output)
$video = Join-Path $output (([char]0x7247).ToString() + ',sample;1.mp4')
$hdr = Join-Path $output 'pq-test.mp4'
$picture = Join-Path $output 'seam.png'
$check = Join-Path $output 'PlayerCheck.exe'
& $ffmpeg -v error -nostdin -y -f lavfi -i 'color=red:s=320x180:r=30:d=2' -f lavfi -i 'color=blue:s=320x180:r=30:d=3' -f lavfi -i 'sine=frequency=330:duration=5' -filter_complex '[0:v][1:v]concat=n=2:v=1:a=0[v]' -map '[v]' -map '2:a' -c:v libx264 -preset ultrafast -c:a aac $video
if ($LASTEXITCODE -ne 0) { throw 'Failed to generate the two-scene SDR fixture.' }
& $ffmpeg -v error -nostdin -y -f lavfi -i 'testsrc2=s=320x180:r=30:d=1' -vf 'format=yuv420p10le,setparams=range=full:colorspace=bt2020nc:color_primaries=bt2020:color_trc=smpte2084' -c:v libx265 -x265-params 'log-level=error:range=full:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc' -preset ultrafast $hdr
if ($LASTEXITCODE -ne 0) { throw 'Failed to generate the tagged PQ decoder fixture.' }

& $compiler /nologo /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll "/out:$check" (Join-Path $root 'Player.cs') (Join-Path $root 'Session.cs') (Join-Path $root 'AppPaths.cs') (Join-Path $root 'JsonCodec.cs') (Join-Path $PSScriptRoot 'PlayerCheck.cs')
if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the player check.' }
& $check $video $picture $hdr
if ($LASTEXITCODE -ne 0) { throw "Player check failed with exit $LASTEXITCODE." }
