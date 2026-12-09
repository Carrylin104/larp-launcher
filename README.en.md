# Larp Launcher for Windows

<p align="center"><strong>English</strong> | <a href="./README.md">中文</a></p>

Carrylin104's Windows x64 community launcher brings game startup, graphics settings, Larp runtime versions, saved games, and crash logs into one interface.

[Download the portable Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v2.0/larp-launcher-zh-v2.0-win-x64.zip) · [Release notes and SHA-256 checksums](https://github.com/Carrylin104/larp-launcher/releases/tag/v2.0) · [Detailed Chinese guide and source](launcher-zh/)

> Open the portable launcher directly on Windows x64. To start the game, set up the Larp runtime and select your local game files. The ZIP contains the launcher and its adapter scripts.

## Features

| Page | What you can do |
| --- | --- |
| Home | Check your hardware and choose a Series X or Series S quality or performance preset. |
| Graphics / Advanced graphics | Adjust resolution, upscaling, frame generation, and textures. Select a controller prompt style. Advanced options depend on your runtime and hardware. |
| Version management | Browse official LarpCity releases, prereleases, and source tags. Download, verify, and switch supported stable Windows NVIDIA builds. |
| Save management | Import a ZIP or folder, back up the current save, switch to an imported save, or restore the original save. |
| Logs and folders | Read startup and crash logs. Compatible runtime logs also show native FPS, frame intervals, and P99 frame times. |
| Appearance | Switch between English and Simplified Chinese, change themes, set a background, and adjust panel opacity. |

## Download and first launch

1. Open the [v2.0 release](https://github.com/Carrylin104/larp-launcher/releases/tag/v2.0). Under **Assets**, download `larp-launcher-zh-v2.0-win-x64.zip`. On Windows x64 with .NET Framework 4.8, extract the full ZIP and open `Larp 启动器.exe`. Keep the two `Larp.Home.v017.*.ps1` scripts next to the EXE.
2. To start the game, follow the [upstream Larp setup guide](https://github.com/larpcity/larp/blob/main/docs/setup-and-quickstart.md) and prepare your local game directory.
3. Close the game and any older launcher. Copy the new EXE and its two adapter scripts to your configured **Larp root**, alongside the `bin` folder. Keep the runtime's `bin/launch.ps1` in place. Back up the old launcher EXE before replacing it.
4. Open the launcher and choose **Select game folder**. Select `game_scarlett_master.exe` in your local game directory. The Larp root holds the launcher and runtime. The game directory holds the game files.
5. Choose a Home preset or save your own graphics settings, then click **Launch game**. If first startup takes a while, check **Logs and folders** for compilation or loading progress.

## Common tasks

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
| The launcher opens, but the game fails to start | Check that the EXE and both scripts are in the Larp root, that `bin/launch.ps1` is in place, and that you selected the correct game directory. Then read the startup log. |
| The imported progress is missing | Select the imported save in **Save management** and click **Use selected save** before launching. |
| The controller icons are wrong | Wake the controller before launch, or select the Xbox or PlayStation prompt style manually. |
| Official versions fail to load | Check access to [official LarpCity releases](https://github.com/larpcity/larp/releases). A failed check leaves the installed runtime in place. |
| The camera stutters even with high displayed FPS | Compare native FPS and P99 in the same scene to see how consistently native frames arrive. |

## Verification, source, and support

- Run `Get-FileHash ./larp-launcher-zh-v2.0-win-x64.zip -Algorithm SHA256` in PowerShell and compare the result with `SHA256SUMS.txt` from the release.
- See the [launcher source and build guide](launcher-zh/), [changelog](launcher-zh/CHANGELOG.md), and [license](LICENSE). A [screenshot from v0.1.0](https://github.com/Carrylin104/larp-launcher/releases/download/v0.1.0/launcher-version-management.png) shows an earlier interface.
- Open an [issue](https://github.com/Carrylin104/larp-launcher/issues) with your launcher version, Larp version, Windows version, GPU, reproduction steps, and relevant log excerpts. Remove personal paths, usernames, and private details. Keep game files and saves local.
