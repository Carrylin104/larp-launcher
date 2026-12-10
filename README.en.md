# Larp Launcher for Windows

<p align="center"><strong>English</strong> | <a href="./README.md">中文</a></p>

Carrylin104's Windows x64 community launcher brings game startup, graphics settings, Larp runtime versions, saved games, and crash logs into one interface.

## Downloads

| Version | Which package to choose | Download |
| --- | --- | --- |
| **v0.29.0 latest** | Windows x64, redesigned UI, local plug-in import | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.29.0/larp-launcher-zh-v0.29.0-win-x64.zip) · [Source ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.29.0/v0.29.0-source.zip) · [SHA-256](https://github.com/Carrylin104/larp-launcher/releases/download/v0.29.0/SHA256SUMS.txt) · [Release notes](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.29.0) |
| **v0.28.5 previous release** | Windows x64, local plug-in import, official Larp for Windows NVIDIA | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.5/larp-launcher-zh-v0.28.5-win-x64.zip) · [Source ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.5/v0.28.5-source.zip) · [SHA-256](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.5/SHA256SUMS.txt) · [Release notes](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.28.5) |
| **v0.28.0 older release** | Windows x64 with official Larp v1.3.0 for Windows NVIDIA | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.0/larp-launcher-zh-v0.28.0-win-x64.zip) · [Source ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.0/v0.28.0-source.zip) · [SHA-256](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.0/SHA256SUMS.txt) · [Release notes](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.28.0) |
| **v0.26.0 older release** | Official Larp v1.3.0 for Windows NVIDIA, with automatic VRAM budget adjustment | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-win-x64.zip) · [Source](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-source.zip) · [Release notes and checksums](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.26.0) |
| **v0.25.0 stable** | An existing compatible Windows Larp setup, with a quick-install wizard | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0/larp-launcher-zh-v0.25.0-win-x64.zip) · [Source](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0/v0.25.0-source.zip) · [Release notes and checksums](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.25.0) |

> The portable ZIP contains the launcher and its adapter scripts. Provide your own local game files. If you need the runtime, the launcher can download the official full package.

## What's new in v0.29.0

- **Home guides the next step.** The main button helps you locate the game, set up the runtime, or start playing. Select the active save, graphics, or runtime summary to open its settings.
- **One place for graphics.** Switch between common and advanced settings on the same page. The automatic VRAM budget toggle is next to resolution and frame rate.
- **Save and launch.** Review unsaved changes before applying them, or save your current changes when launching.
- **Clearer updates and troubleshooting.** Versions separates Larp runtime updates from launcher updates. Logs and folders keeps common diagnostics visible and lets you expand file locations as needed.

## Plug-ins and runtime updates introduced in v0.28.5

- **DLSS 5 Neural Rendering.** Import your own compatible plug-in ZIP under **Graphics**, then choose whether to load it at launch. A one-time clean launch skips it.
- **GHST trainer controls.** Use **Mods** to enable a compatible local GHST trainer, edit its settings, or manage your vehicle list.
- **Runtime updates and rollback.** Version management recognizes official Windows NVIDIA FULL packages and checks their size and SHA-256 against the release. It updates the runtime and its launch scripts together and offers offline rollback to the previous version.

The public ZIP includes the launcher and adapter scripts. Supply the trainer and DLSS 5 files locally if you want to use them.

## Startup and troubleshooting introduced in v0.28.0

- **Guided setup on Home.** The main button lets you choose a game folder, download and install official Larp, or start the game. The launcher runs its preflight checks after installation. You can also import a local ZIP.
- **Startup stage and elapsed time.** Activity shows when the game is starting, loading, or compiling pipelines. A pending count appears when the runtime reports current queue data.
- **F10 graphics sync.** After exiting the game, view the in-game changes under Graphics. If a launcher draft changes the same setting, choose which value to keep before saving.
- **Actions for startup issues.** A missing game folder has a shortcut to choose it again. When a session crashes with mods enabled, you can try a single launch without mods for comparison.

## Other features

- **Automatic VRAM budget adjustment**. v0.26.0 adds an opt-in toggle under **Graphics**. After sustained VRAM pressure and high native frame times, the launcher schedules a budget for the next launch only. Turning the toggle off clears any scheduled budget. You still control resolution, graphics quality, and the frame generation multiplier.
- **Quick install**. The stable release can find an existing Larp setup, copy the launcher and its scripts, and create a desktop shortcut.
- **Runtime rollback**. Updates installed through the launcher keep a copy of the previous runtime. v0.26.0 offers a rollback button on Home.
- **GitHub plugin marketplace**. Import Windows x64 DLL, ASI, or ZIP assets from public releases in v0.26.0. Review the files and SHA-256 before choosing whether to enable the plugin.
- **Updated Home page**. In v0.26.0, switch between Series X and Series S and expand launch settings, personal presets, or hardware details as needed.

## v0.29.0 screenshots

### Home

![English v0.29.0 Home with the Launch game button and active save, graphics, and runtime summaries](docs/images/v0.29.0/home-en.png)

### Graphics settings

![English v0.29.0 common settings with the advanced settings tab, automatic VRAM budget toggle, and Save and launch button](docs/images/v0.29.0/graphics-en.png)

## Features

| Page | What you can do |
| --- | --- |
| Home | Check your hardware and choose a Series X or Series S quality or performance preset. |
| Graphics | Switch between Common settings and Advanced. Adjust resolution, upscaling, frame generation, and textures. Available options depend on the runtime and hardware. |
| Version management | Browse official LarpCity releases, prereleases, and source tags. Verify, install, and roll back supported Windows NVIDIA FULL packages. |
| Mods | Import local DLL or ASI plug-ins and manage a compatible GHST trainer. |
| Save management | Import a ZIP or folder, back up the current save, switch to an imported save, or restore the original save. |
| Logs and folders | Read startup and crash logs. Compatible runtime logs also show native FPS, frame intervals, and P99 frame times. |
| Appearance | Switch between English and Simplified Chinese, change themes, set a background, and adjust panel opacity. |

## Installation and first launch

1. Prepare a local game directory and use Windows x64 with .NET Framework 4.8.
2. Extract the v0.29.0 **Windows x64 ZIP** in full and run `Larp-Launcher-0.29.0.exe`. For an existing Larp installation, use the quick-install wizard or place the EXE and the three `Larp.Home.*.ps1` scripts in the Larp root beside `bin`.
3. On Home, choose `game_scarlett_master.exe` in your local game directory. If the runtime is missing, choose **Download and install Larp** to get the official Windows NVIDIA full package. The launcher runs preflight checks after installation.
4. When setup is ready, choose **Launch game**. Open **Activity** to see the startup stage, elapsed time, and the pipeline queue when available.

## Common tasks

### Import local plug-ins

1. **GHST.** If you have the supported GHST Chinese v0.6.0 package, place `ghst-trainer.dll`, `ghst-trainer-zh.ini`, and the optional `ghst-trainer-zh-vehicles.example.txt` in `LarpCityExtras` beside the EXE. Choose **Enable trainer** under **Mods**. For other versions, use **Import plugins**, then enable the DLL in the mod list. [GHST releases](https://github.com/ghstace/ghst-trainer/releases)
2. **DLSS 5.** Go to **Graphics → DLSS 5 Neural Rendering → Import plug-in ZIP**. The ZIP must contain ReShade `dxgi.dll`, `dlss5-nr.addon64` (or `renodx-dlss5*.addon64`), and the NVIDIA NR model `nvngx_dlssnr.dll` together in one folder. After importing, select **Enable DLSS 5 when launching the game** and choose DLSS upscaling in-game. [Lecram’s add-on page](https://lecramdev.gumroad.com/l/dlss5-nr)

### Switch the launcher language

Save pending settings, then go to **Appearance → Interface language** and choose **English** or **简体中文**. The launcher reopens and remembers the selection. The game uses its own language setting.

### Choose a graphics preset

Home offers **Series X Quality**, **Series X Performance**, **Series S Quality**, and **Series S Performance**. Compare presets for the same console mode in the same scene. Presets adjust options such as internal render scale, upscaling, and texture settings. Output resolution, the frame cap, and frame generation are set separately. Choosing Series X or S passes that mode to the runtime.

For a like-for-like comparison of native FPS and frame times, test the same scene with frame generation off, then choose your preferred frame generation setting.

### Browse official runtime versions

1. Open **Version management → Check for official updates** to see LarpCity runtime versions.
2. Filter by stable releases, prereleases, source tags, or Windows NVIDIA packages. Installable runtimes are provided as release assets.
3. You can browse the public list even if the installed runtime cannot be identified. Select your known version as the comparison baseline.
4. To change a supported runtime, exit the game and use the download and switch controls. Use the rollback option to return to your previous runtime.

Get launcher updates from [this repository's releases](https://github.com/Carrylin104/larp-launcher/releases).

### Import, back up, and restore saves

1. Drag a compatible ZIP or folder into **Save management**, or copy it to `save-inbox`. Imported saves appear in the list.
2. Exit the game and click **Back up current save**. Choose the imported save, click **Use selected save**, and relaunch the game.
3. To return to the original progress, exit the game and select the original save. Keep the directory structure intact when organizing saves manually.

### Diagnose stutter and crashes

Open **Logs and folders** for the latest startup and crash logs. Native FPS and frame timings appear once a supported runtime logs valid gameplay samples. P99 describes the slow end of the frame-time distribution. Compare native FPS and P99 in the same scene, and track the display FPS from frame generation separately.

## Troubleshooting

| Problem | What to check |
| --- | --- |
| The download contains source files only | Open the release and select the `win-x64.zip` file under **Assets**. |
| The launcher opens, but the game fails to start | Check that the EXE and the included scripts are in the Larp root. Check `bin/launch.ps1` and the game directory, then read the startup log. |
| The imported progress is missing | Select the imported save in **Save management** and click **Use selected save** before launching. |
| The controller icons are wrong | Wake the controller before launch, or select the Xbox or PlayStation prompt style manually. |
| Official versions fail to load | Check access to [official LarpCity releases](https://github.com/larpcity/larp/releases). A failed check leaves the installed runtime in place. |
| The camera stutters even with high displayed FPS | Compare native FPS and P99 in the same scene to see how consistently native frames arrive. |

## Verification, source, and support

- Open PowerShell in the download folder and run `Get-FileHash ./larp-launcher-zh-v0.29.0-win-x64.zip -Algorithm SHA256`, then compare with `SHA256SUMS.txt` from the release.
- See the [v0.29.0 source and build guide](https://github.com/Carrylin104/larp-launcher/blob/v0.29.0/BUILD-AND-TEST.txt), [changelog](https://github.com/Carrylin104/larp-launcher/blob/v0.29.0/launcher-zh/CHANGELOG.md), and [license](LICENSE).
- Open an [issue](https://github.com/Carrylin104/larp-launcher/issues) with your launcher version, Larp version, Windows version, GPU, reproduction steps, and relevant log excerpts. Remove personal paths, usernames, and private details. Keep game files and saves local.
