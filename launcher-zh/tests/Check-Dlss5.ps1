param(
    [Parameter(Mandatory = $true)][string]$CompiledLauncher,
    [string]$PluginZip,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$launcherPath = (Resolve-Path -LiteralPath $CompiledLauncher).Path
$base = (Resolve-Path -LiteralPath $OutputDirectory).Path
$fixture = Join-Path $base ('Dlss5-Fixture-' + [Guid]::NewGuid().ToString('N'))
$bin = Join-Path $fixture 'bin'
$null = New-Item -ItemType Directory -Path $bin -Force
$loader = Join-Path $bin 'dxgi.dll'
$store = Join-Path $bin '.larp-dlss5'
$config = Join-Path $bin 'ReShade.ini'
$options = Join-Path $fixture 'options.ini'
$null = New-Item -ItemType Directory -Path (Join-Path $fixture 'data/7952987A')
$settings = Join-Path $fixture 'data/7952987A/settings.ini'
[IO.File]::WriteAllText($options, 'frame_rate = 40')
[IO.File]::WriteAllText($settings, "upscaler=dlss`nframe_generation=4x")
[IO.File]::WriteAllText($config, "[GENERAL]`nPerformanceMode=1`n")
$assembly = [Reflection.Assembly]::LoadFile($launcherPath)
$gameType = $assembly.GetType('LarpLauncher.GameFiles', $true)
$game = $gameType.GetConstructor([type[]]@([string])).Invoke([object[]]@([string]$fixture))
$pluginType = $assembly.GetType('LarpLauncher.Dlss5Plugin', $true)
$members = [Reflection.BindingFlags]'NonPublic,Instance'
$static = [Reflection.BindingFlags]'NonPublic,Static'
$plugin = $pluginType.GetConstructors($members)[0].Invoke([object[]]@($game.PSObject.BaseObject))
$import = $pluginType.GetMethod('Import', $members)
$set = $pluginType.GetMethod('SetEnabled', $members)
$start = $pluginType.GetMethod('Start', $members)
$enabled = $pluginType.GetProperty('Enabled', $members)

$extraType = $null
if ($PluginZip) {
    $zipPath = (Resolve-Path -LiteralPath $PluginZip).Path
    $import.Invoke($plugin, [object[]]@([string]$zipPath))
    if ($enabled.GetValue($plugin) -or (Test-Path -LiteralPath $loader) -or
        !(Test-Path -LiteralPath (Join-Path $store 'nvngx_dlssnr.dll'))) {
        throw 'Import must stage the model with the plug-in turned off.'
    }
    Write-Output 'PASS inactive ZIP import'
} else {
    if (!$pluginType.GetProperty('HasBundledPackage', $static).GetValue($null) -or
        (Test-Path -LiteralPath $store) -or $enabled.GetValue($plugin)) {
        throw 'The standalone EXE must carry an inactive, on-demand DLSS 5 plug-in.'
    }
    $extraType = $assembly.GetType('LarpLauncher.LarpCityExtras', $true)
    $extras = $extraType.GetConstructors($members)[0].Invoke([object[]]@([string]$fixture, [string]$fixture))
    $readTrainer = $extraType.GetMethod('ReadTrainer', $members)
    $setTrainer = $extraType.GetMethod('SetTrainer', $members)
    $trainerDll = Join-Path $fixture 'mods/ghst-trainer.dll'
    $trainerConfig = Join-Path $fixture 'mods/ghst-trainer-zh.ini'
    $trainerVehicles = Join-Path $fixture 'mods/ghst-trainer-zh-vehicles.example.txt'
    if (!$extraType.GetProperty('HasPackage', $members).GetValue($extras) -or
        $readTrainer.Invoke($extras, $null).ToString() -ne 'Available') {
        throw 'Fresh installs must offer the bundled trainer before installing it.'
    }
    $setTrainer.Invoke($extras, [object[]]@($true))
    if ($readTrainer.Invoke($extras, $null).ToString() -ne 'Enabled' -or
        (Get-FileHash -LiteralPath $trainerDll).Hash -ne '8CAB3871A0AAB85C7BBD256CD792FA9CB19BB4CEE227AE7091C669FD470728F8' -or
        !(Test-Path -LiteralPath $trainerConfig) -or !(Test-Path -LiteralPath $trainerVehicles) -or
        $enabled.GetValue($plugin) -or (Test-Path -LiteralPath $store)) {
        throw 'The EXE failed to install the trainer and its defaults independently.'
    }
    Write-Output 'PASS fresh EXE offers both bundled plug-ins and installs the trainer independently'
}

[IO.File]::WriteAllText($loader, 'different existing plug-in')
$refused = $false
try { $set.Invoke($plugin, [object[]]@($true)) }
catch { $refused = $_.Exception.InnerException -is [IO.IOException] }
if (!$refused -or $enabled.GetValue($plugin) -or [IO.File]::ReadAllText($loader) -ne 'different existing plug-in') {
    throw 'The switch replaced an unrelated DXGI loader.'
}
Remove-Item -LiteralPath $loader
Write-Output 'PASS existing DXGI loader preserved'

$set.Invoke($plugin, [object[]]@($true))
$activeConfig = [IO.File]::ReadAllText($config)
if (!$enabled.GetValue($plugin) -or
    !(Test-Path -LiteralPath (Join-Path $store 'nvngx_dlssnr.dll')) -or
    (Get-FileHash -LiteralPath $loader).Hash -ne (Get-FileHash -LiteralPath (Join-Path $store 'dxgi.dll')).Hash -or
    $activeConfig -notmatch '(?m)^AddonPath\s*=\s*\.larp-dlss5$' -or
    $activeConfig -notmatch '(?m)^NeuralUplift\s*=\s*1$' -or
    $activeConfig -notmatch '(?m)^PerformanceMode=1$') {
    throw 'Enable did not set up the ReShade loader, its add-on path and neural rendering.'
}
Write-Output 'PASS enabled startup settings'

# Observe launch preparation without starting any executable.
$clean = [Func[Diagnostics.Process]]{
    if (Test-Path -LiteralPath $loader) { throw 'Clean launch retained the plug-in loader.' }
    [Diagnostics.Process]::GetCurrentProcess()
}
$dummy = $start.Invoke($plugin, [object[]]@($true, $clean))
$dummy.Dispose()
if (!$enabled.GetValue($plugin)) { throw 'Clean launch lost the saved plug-in switch.' }
$ordinary = [Func[Diagnostics.Process]]{
    if (!(Test-Path -LiteralPath $loader)) { throw 'Ordinary launch did not restore the plug-in loader.' }
    [Diagnostics.Process]::GetCurrentProcess()
}
$dummy = $start.Invoke($plugin, [object[]]@($false, $ordinary))
$dummy.Dispose()
Write-Output 'PASS clean launch bypass and ordinary launch restoration'

$set.Invoke($plugin, [object[]]@($false))
$inactiveConfig = [IO.File]::ReadAllText($config)
if ($enabled.GetValue($plugin) -or (Test-Path -LiteralPath $loader) -or
    $inactiveConfig -notmatch '(?m)^NeuralUplift\s*=\s*0$' -or
    [IO.File]::ReadAllText($options) -ne 'frame_rate = 40' -or
    [IO.File]::ReadAllText($settings) -ne "upscaler=dlss`nframe_generation=4x") {
    throw 'Disable did not remove the plug-in or changed the graphics settings.'
}
Write-Output 'PASS disabled startup and graphics configuration preserved'
if ($extraType) {
    if ($readTrainer.Invoke($extras, $null).ToString() -ne 'Enabled') {
        throw 'The DLSS 5 switch changed the trainer state.'
    }
    [IO.File]::AppendAllText($trainerConfig, "`n; test user config")
    $setTrainer.Invoke($extras, [object[]]@($false))
    if ($readTrainer.Invoke($extras, $null).ToString() -ne 'Disabled' -or
        [IO.File]::ReadAllText($trainerConfig) -notmatch 'test user config') {
        throw 'The trainer switch did not preserve its configuration.'
    }
    Write-Output 'PASS separate trainer disable and configuration retained'
}
