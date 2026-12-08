# Larp launcher 0.17 | selected home profile only; based on Enhanced 077FA2A73361CA0CAB7A4895609B36602302989C85D2E23DD00FDDC8C0B2ABD2
# Starts the game with the program in this folder, in its window, and waits for it to end. Started by
# series-x.cmd (the game sees an Xbox Series X) and series-s.cmd (which passes -SeriesS); both hand on
# -Intro, which keeps the game's intro video.
#
# The game's folder is read from game-dir.txt (configure.cmd writes it), the frame-rate cap and the
# stream budget from options.ini, both in the package's folder, at each launch. The shader cache, the
# game's saves and settings, and the log stay there too: cache\, data\, logs\play.log (written anew at
# each launch).
param([switch]$Intro, [switch]$SeriesS, [switch]$Chinese, [ValidateSet('zh-CN','en')][string]$RuntimeLanguage)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$bin = Join-Path $here 'bin'

# Prefer the standard runtime's translations when a Chinese shortcut is used.
if ($Chinese -and -not $RuntimeLanguage) {
    $standard = Join-Path $bin 'larp.exe'
    if (Test-Path -LiteralPath $standard -PathType Leaf) {
        $markers = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($standard))
        if ($markers.Contains('LARP_LANGUAGE') -and $markers.Contains('zh-CN')) {
            $RuntimeLanguage = 'zh-CN'
        }
        $markers = $null
    }
}
$program = if ($Chinese -and -not $RuntimeLanguage) { 'larp-zhCN.exe' } else { 'larp.exe' }

$gameFile = Join-Path $here 'game-dir.txt'
if (-not (Test-Path $gameFile)) { throw 'no game-dir.txt: run configure.cmd first' }
$gameDir = (Get-Content -LiteralPath $gameFile -Encoding UTF8 -TotalCount 1).Trim()
$title = Join-Path $gameDir 'game_scarlett_master.exe'
if (-not (Test-Path $title)) { throw "no game at ${title}: run configure.cmd again" }

# options.ini: `key = value` lines, `;` starts a comment. A key left out keeps the value below.
$ini = Join-Path $here 'options.ini'
$opt = @{ frame_rate = 'default'; stream_budget = 'default'; prompt_style = 'auto'; save_profile = 'default' }
if (Test-Path -LiteralPath $ini) {
    foreach ($line in Get-Content -LiteralPath $ini -Encoding UTF8) {
        $t = ($line -replace '[;#].*$', '').Trim()
        if (-not $t) { continue }
        $k, $v = $t -split '=', 2 | ForEach-Object { $_.Trim().ToLowerInvariant() }
        if ($null -eq $v -or -not $opt.ContainsKey($k)) { throw "${ini}: not an option: $line" }
        $opt[$k] = $v
    }
}
if ($opt['frame_rate'] -notin 'default', '30', '40', '60') {
    throw "${ini}: frame_rate is default, 30, 40 or 60, not $($opt['frame_rate'])"
}
if ($opt['stream_budget'] -notmatch '^(default|[1-9][0-9]{0,6})$') {
    throw "${ini}: stream_budget is default or a number of MB (as 2000), not $($opt['stream_budget'])"
}
if ($opt['prompt_style'] -notin 'auto', 'xbox', 'playstation', 'keys') {
    throw "${ini}: prompt_style is auto, xbox, playstation or keys"
}

if ($opt['save_profile'] -cnotmatch '^(default|[a-f0-9]{32})$') {
    throw 'options.ini: invalid save profile'
}

# Only these switches: none taken over from the shell this is started in.
Get-ChildItem env:LARP_* | ForEach-Object { Remove-Item "env:$($_.Name)" }
$env:LARP_CACHE_DIR = Join-Path $here 'cache'
$env:LARP_DATA_DIR = Join-Path $here 'data'
if ($opt['save_profile'] -ne 'default') {
    $profile = Join-Path (Join-Path $here 'save-profiles') $opt['save_profile']
    $profileData = Join-Path $profile 'data'
    $profileTitle = Join-Path $profileData '7952987A'
    if (!(Test-Path -LiteralPath (Join-Path $profile 'name.txt') -PathType Leaf) -or
        !(Test-Path -LiteralPath (Join-Path $profileTitle 'saves') -PathType Container) -or
        !(Test-Path -LiteralPath (Join-Path $profileTitle 'storage') -PathType Container)) {
        throw 'The selected save profile is missing. Select a save profile in the launcher.'
    }
    $env:LARP_DATA_DIR = $profileData
}
$env:LARP_PROMPTS = $opt['prompt_style']
if ($opt['frame_rate'] -ne 'default') {
    $env:LARP_FRAME_RATE = $opt['frame_rate']
}
$env:LARP_DLSS_PATH = Join-Path $bin 'dlss'
$env:LARP_FSR_PATH = Join-Path $bin 'fsr'

$logs = Join-Path $here 'logs'
New-Item -ItemType Directory -Force $env:LARP_CACHE_DIR, $env:LARP_DATA_DIR, $logs | Out-Null
$log = Join-Path $logs 'play.log'
Set-Location $here
$args_ = @()
if ($RuntimeLanguage) { $args_ += @('--lang', $RuntimeLanguage) }
$args_ += @('run', "`"$title`"", '--execute')
$args_ += @('--console', $(if ($SeriesS) { 'series-s' } else { 'series-x' }))
if (-not $SeriesS -and $opt['stream_budget'] -eq 'default') { $opt['stream_budget'] = '3000' }
if ($opt['stream_budget'] -ne 'default') { $args_ += @('--stream-budget', $opt['stream_budget']) }
$args_ += '--'
if (-not $Intro) { $args_ += '-skipToIIS' }
Write-Host "game: $title, as an Xbox Series $(if ($SeriesS) { 'S' } else { 'X' })"
$frameRate = if ($opt['frame_rate'] -eq 'default') { 'controlled by F10' } else { "$($opt['frame_rate']) fps" }
Write-Host "options.ini: frame rate $frameRate, stream budget $($opt['stream_budget'])"
Write-Host "log:  $log"
try {
    $launchLock = [IO.File]::Open((Join-Path $bin '.larp-update.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
} catch [IO.IOException] {
    throw 'Larp is already launching or updating. Try again after it finishes.'
}
try {
    if (Test-Path -LiteralPath (Join-Path $bin '.larp-bundle-swap')) {
        throw 'Open the Larp launcher once to recover the interrupted update before launching.'
    }
    $p = Start-Process -FilePath (Join-Path $bin $program) -ArgumentList $args_ -NoNewWindow -PassThru `
        -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    $null = $p.Handle
    $p.WaitForExit()
    Get-Content -LiteralPath "$log.err" -Encoding UTF8 | Add-Content -LiteralPath $log -Encoding UTF8
    Remove-Item -LiteralPath "$log.err"
    Write-Host "exit $($p.ExitCode)"
    exit $p.ExitCode
} finally {
    $launchLock.Dispose()
}
