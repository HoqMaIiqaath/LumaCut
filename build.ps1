param([string]$Output = (Join-Path $PSScriptRoot 'LumaCut.exe'))

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $references = @('System.Core','System','System.Xml','System.Windows.Forms','System.Drawing','System.Web.Extensions','System.Xaml',
                    'WPF\PresentationCore','WPF\PresentationFramework','WPF\WindowsBase','WPF\WindowsFormsIntegration') |
        ForEach-Object { '/r:' + (Join-Path $framework ($_ + '.dll')) }
    [xml]$project = Get-Content -Raw -LiteralPath 'LumaCut.csproj'
    $sources = @($project.Project.ItemGroup.Compile | Where-Object { $_ } | ForEach-Object { $_.Include })
    $assets = @('/win32manifest:app.manifest','/win32icon:LumaCut.ico')
    $assets += @($project.Project.ItemGroup.EmbeddedResource | Where-Object { $_ } |
        ForEach-Object { '/resource:{0},{1}' -f $_.Include,$_.LogicalName })
    & $compiler /nologo /utf8output /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$Output" @references @assets @sources
    if ($LASTEXITCODE -ne 0) { throw 'LumaCut 编译失败。' }
    Get-Item -LiteralPath $Output | Select-Object FullName,Length
} finally { Pop-Location }
