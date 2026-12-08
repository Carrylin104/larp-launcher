param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath,
    [string]$ArtRoot
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$source = $PSScriptRoot
if([string]::IsNullOrEmpty($ArtRoot)){$ArtRoot=Join-Path $source "gallery-art"}
$galleryResources=@("abyss-glow","dusk-shore","quiet-blueprint")|ForEach-Object {$f=Join-Path $ArtRoot ($_+".jpg");if(-not (Test-Path -LiteralPath $f -PathType Leaf)){throw ("Missing original gallery art: "+$_)}; "/resource:"+$f+",Larp.Gallery."+$_+".jpg"}
$compiler = Join-Path $framework 'csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /langversion:5 /optimize+ /codepage:65001 @galleryResources `
    ('/out:' + [System.IO.Path]::GetFullPath($OutputPath)) `
    ('/reference:' + (Join-Path $wpf 'PresentationCore.dll')) `
    ('/reference:' + (Join-Path $wpf 'PresentationFramework.dll')) `
    ('/reference:' + (Join-Path $wpf 'WindowsBase.dll')) `
    ('/reference:' + (Join-Path $framework 'System.Xaml.dll')) `
    ('/reference:' + (Join-Path $framework 'System.IO.Compression.dll')) `
    ('/reference:' + (Join-Path $framework 'System.Management.dll')) ('/reference:' + (Join-Path $framework 'System.Web.Extensions.dll')) `
    ('/win32manifest:' + (Join-Path $source 'Launcher.manifest')) `
    ('/win32icon:' + (Join-Path $source 'Launcher.ico')) `
    ('/resource:' + (Join-Path $source 'Theme.xaml') + ',Theme.xaml') `
    ('/resource:' + (Join-Path $source 'settings.tsv') + ',settings.tsv') `
    ('/resource:' + (Join-Path $source 'settings.en.tsv') + ',settings.en.tsv') `
    (Join-Path $source 'UiText.cs') (Join-Path $source 'UiText.English.cs') `
    (Join-Path $source 'GameFiles.cs') (Join-Path $source 'RuntimeBundle.cs') (Join-Path $source 'RuntimeUpdate.cs') `
    (Join-Path $source 'ReleaseCatalog.cs') (Join-Path $source 'OfficialInventory.cs') (Join-Path $source 'OfficialDirectoryPane.cs') (Join-Path $source 'SaveLibrary.cs') `
    (Join-Path $source 'ManagementPanels.cs') (Join-Path $source 'StartupChecks.cs') (Join-Path $source 'LauncherBackground.cs') `
    (Join-Path $source 'StableWindows.cs') (Join-Path $source 'GraphicsPresets.cs') (Join-Path $source 'GraphicsHelp.cs') (Join-Path $source 'PresetPanel.cs') `
    (Join-Path $source 'GalleryAssets.cs') (Join-Path $source 'PreviousAppearance.cs') (Join-Path $source 'WallpaperPalette.cs') (Join-Path $source 'Appearance.cs') (Join-Path $source 'HomePane.cs') (Join-Path $source 'HomeProfiles.cs') (Join-Path $source 'HomeMachine.cs') (Join-Path $source 'Launcher.cs')
if ($LASTEXITCODE -ne 0) { throw "C# compiler exited with $LASTEXITCODE" }
# The two byte-pinned adapters ship next to the output, not in the target installation's bin.
$outDir=[IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($OutputPath))
$adapters=[ordered]@{
    'Larp.Home.v017.Enhanced.ps1'='5A90674F03A7C8B688EA98C3513E6B1B5FAC388E0BC963FBACE3C3C0531BCC72'
    'Larp.Home.v017.Stock.ps1'='D928649B4EA7E8DEDF7BC6796672C311F733F67BD83F9F97C299F660F96B47C7'
}
foreach($name in $adapters.Keys){
    $origin=Join-Path (Join-Path $source 'adapters') $name
    if((Get-FileHash -LiteralPath $origin -Algorithm SHA256).Hash -ne $adapters[$name]){throw ("Adapter content changed: "+$name)}
    $dest=Join-Path $outDir $name
    if([IO.Path]::GetFullPath($origin) -ne [IO.Path]::GetFullPath($dest)){Copy-Item -LiteralPath $origin -Destination $dest -Force}
}
