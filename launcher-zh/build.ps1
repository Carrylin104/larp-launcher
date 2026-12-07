param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$source = $PSScriptRoot
$compiler = Join-Path $framework 'csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /langversion:5 /optimize+ /codepage:65001 `
    ('/out:' + [System.IO.Path]::GetFullPath($OutputPath)) `
    ('/reference:' + (Join-Path $wpf 'PresentationCore.dll')) `
    ('/reference:' + (Join-Path $wpf 'PresentationFramework.dll')) `
    ('/reference:' + (Join-Path $wpf 'WindowsBase.dll')) `
    ('/reference:' + (Join-Path $framework 'System.Xaml.dll')) `
    ('/reference:' + (Join-Path $framework 'System.IO.Compression.dll')) `
    ('/reference:' + (Join-Path $framework 'System.Web.Extensions.dll')) `
    ('/win32manifest:' + (Join-Path $source 'Launcher.manifest')) `
    ('/resource:' + (Join-Path $source 'Theme.xaml') + ',Theme.xaml') `
    ('/resource:' + (Join-Path $source 'settings.tsv') + ',settings.tsv') `
    (Join-Path $source 'GameFiles.cs') (Join-Path $source 'RuntimeBundle.cs') (Join-Path $source 'RuntimeUpdate.cs') `
    (Join-Path $source 'ReleaseCatalog.cs') (Join-Path $source 'SaveLibrary.cs') `
    (Join-Path $source 'ManagementPanels.cs') (Join-Path $source 'Launcher.cs')
if ($LASTEXITCODE -ne 0) { throw "C# compiler exited with $LASTEXITCODE" }
