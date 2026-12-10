param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath,
    [string]$ArtRoot,
    [string]$TrainerAssets,
    [string]$Dlss5Assets,
    [switch]$RegressionTests
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$source = $PSScriptRoot
if([string]::IsNullOrEmpty($ArtRoot)){$ArtRoot=Join-Path $source "gallery-art"}
$galleryResources=@("abyss-glow","dusk-shore","quiet-blueprint")|ForEach-Object {$f=Join-Path $ArtRoot ($_+".jpg");if(-not (Test-Path -LiteralPath $f -PathType Leaf)){throw ("Missing original gallery art: "+$_)}; "/resource:"+$f+",Larp.Gallery."+$_+".jpg"}

function Get-PluginResources($directory, $kind, $files) {
    if ([string]::IsNullOrWhiteSpace($directory)) { return }
    $directory = (Resolve-Path -LiteralPath $directory).Path
    foreach ($name in $files.Keys) {
        $file = Join-Path $directory $name
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $files[$name]) {
            throw "Unexpected $kind component SHA-256 ($name)"
        }
        "/resource:$file,Larp.Plugins.$kind.$name"
    }
}

$pluginResources = @(
    Get-PluginResources $TrainerAssets 'Trainer' ([ordered]@{
        'ghst-trainer.dll' = '8CAB3871A0AAB85C7BBD256CD792FA9CB19BB4CEE227AE7091C669FD470728F8'
        'ghst-trainer-zh.ini' = '16CF14FDAEC619D30A1F16DE82AA493075C30911450B80E163909743CF1D50FD'
        'ghst-trainer-zh-vehicles.example.txt' = '34D6A558D689AC38AA82C1267E83AF2BD8FA4E98CCCD91CE1125162F30106466'
    })
    Get-PluginResources $Dlss5Assets 'Dlss5' ([ordered]@{
        'dxgi.dll' = '0CEE63F9C9F13F3AC909C5B4903F4DBB4B719A7AB3B4F13B0DEAF83C814B94F7'
        'dlss5-nr.addon64' = '78472267257AEA269320B7EE787AF32515BFA1FE2E5C34EA8F4E3756771E690C'
        'nvngx_dlssnr.dll' = '2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F'
    })
)
$compiler = Join-Path $framework 'csc.exe'
[string[]]$targetArgs=if($RegressionTests){@("/target:exe","/main:LarpLauncher.Astra130Tests")}else{@("/target:winexe")}
$extraSrc=@();if($RegressionTests){$extraSrc=@((Join-Path $source "tests\Astra130Tests.cs"))}
& $compiler /preferreduilang:en-US /nologo @targetArgs /platform:x64 /langversion:5 /optimize+ /codepage:65001 @galleryResources @pluginResources `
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
    (Join-Path $source 'GameFiles.cs') (Join-Path $source 'RuntimeBundle.cs') (Join-Path $source 'RuntimeUpdate.cs') (Join-Path $source 'OfficialRuntimeIdentity.cs') (Join-Path $source 'Dlss5Plugin.cs') `
    (Join-Path $source 'ReleaseCatalog.cs') (Join-Path $source 'OfficialInventory.cs') (Join-Path $source 'OfficialDirectoryPane.cs') (Join-Path $source 'SaveLibrary.cs') `
    (Join-Path $source 'ManagementPanels.cs') (Join-Path $source 'StartupChecks.cs') (Join-Path $source 'LauncherBackground.cs') `
    (Join-Path $source 'SupportTools.cs') (Join-Path $source 'SessionPerformance.cs') (Join-Path $source 'FrameTimeProtection.cs') (Join-Path $source 'PersonalPresets.cs') (Join-Path $source 'SaveManagement.cs') `
    ('/reference:' + (Join-Path $framework 'System.Windows.Forms.dll')) ('/reference:' + (Join-Path $framework 'System.Drawing.dll')) `
    (Join-Path $source 'RuntimeTuning.cs') (Join-Path $source 'DesktopFeatures.cs') (Join-Path $source 'QuickInstall.cs') (Join-Path $source 'ModCenter.cs') (Join-Path $source 'PluginMarket.cs') (Join-Path $source 'GithubModSource.cs') (Join-Path $source 'PreparedModPackage.cs') (Join-Path $source 'CacheSnapshots.cs') (Join-Path $source 'LauncherReleaseCheck.cs') (Join-Path $source 'LauncherUpdater.cs') `
    (Join-Path $source 'SessionOptions.cs') (Join-Path $source 'ControlBindings.cs') (Join-Path $source 'SettingsDiagnosis.cs') (Join-Path $source 'SessionToolsPane.cs') (Join-Path $source 'TrainerPane.cs') `
    (Join-Path $source 'StableWindows.cs') (Join-Path $source 'HomePresets.cs') (Join-Path $source 'GraphicsHelp.cs') `
    (Join-Path $source 'GalleryAssets.cs') (Join-Path $source 'PreviousAppearance.cs') (Join-Path $source 'WallpaperPalette.cs') (Join-Path $source 'Appearance.cs') (Join-Path $source 'ChromeComponents.cs') (Join-Path $source 'FusionChrome.cs') (Join-Path $source 'SetupGuide.cs') (Join-Path $source 'LaunchExperience.cs') (Join-Path $source 'GraphicsSync.cs') (Join-Path $source 'HomePane.cs') (Join-Path $source 'HomeProfiles.cs') (Join-Path $source 'HomeMachine.cs') (Join-Path $source 'Launcher.cs') @extraSrc
if ($LASTEXITCODE -ne 0) { throw "C# compiler exited with $LASTEXITCODE" }
# The two byte-pinned adapters ship next to the output, not in the target installation's bin.
$outDir=[IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($OutputPath))
$adapters=[ordered]@{
    'Larp.Home.v130.Stock.ps1'='1A7E7B77A7D92DC89A77BE2E6B580F6FF9FA1C9AC5FDDD18C2B426D6E49307B9'
    'Larp.Home.v021.Enhanced.ps1'='2290A355837D2CFA9FC416684D73FAE1B384A88A50FB1B5F8A2C8A8DC8C850BD'
    'Larp.Home.v021.Stock.ps1'='D664561654BFF381C828078CD2F6C0D4AA75869D2F5C06828976807AC4050B4B'
}
foreach($name in $adapters.Keys){
    $origin=Join-Path (Join-Path $source 'adapters') $name
    if((Get-FileHash -LiteralPath $origin -Algorithm SHA256).Hash -ne $adapters[$name]){throw ("Adapter content changed: "+$name)}
    $dest=Join-Path $outDir $name
    if([IO.Path]::GetFullPath($origin) -ne [IO.Path]::GetFullPath($dest)){Copy-Item -LiteralPath $origin -Destination $dest -Force}
}
