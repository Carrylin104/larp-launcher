# Larp Launcher for Windows

<p align="center"><strong>English</strong> | <a href="./README.md">中文</a></p>

Carrylin104's Windows x64 community launcher brings game startup, graphics settings, Larp runtime versions, saved games, and crash logs into one interface.

## Downloads

| Version | Which package to choose | Download |
| --- | --- | --- |
| **v0.26.0 latest** | Official Larp v1.3.0 for Windows NVIDIA, with automatic VRAM budget adjustment | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-win-x64.zip) · [Source](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-source.zip) · [Release notes and checksums](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.26.0) |
| **v0.25.0 stable** | An existing compatible Windows Larp setup, with a quick-install wizard | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0/larp-launcher-zh-v0.25.0-win-x64.zip) · [Source](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0/v0.25.0-source.zip) · [Release notes and checksums](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.25.0) |

> To start the game, set up the Larp runtime and select your local game files. The portable ZIP contains the launcher and its adapter scripts.

## What's new

- **Automatic VRAM budget adjustment**. v0.26.0 adds an opt-in toggle under **Graphics**. After sustained VRAM pressure and high native frame times, the launcher schedules a budget for the next launch only. Turning the toggle off clears any scheduled budget. You still control resolution, graphics quality, and the frame generation multiplier.
- **Quick install**. The stable release can find an existing Larp setup, copy the launcher and its scripts, and create a desktop shortcut.
- **Runtime rollback**. Updates installed through the launcher keep a copy of the previous runtime. v0.26.0 offers a rollback button on Home.
- **GitHub plugin marketplace**. Import Windows x64 DLL, ASI, or ZIP assets from public releases in v0.26.0. Review the files and SHA-256 before choosing whether to enable the plugin.
- **Updated Home page**. In v0.26.0, switch between Series X and Series S and expand launch settings, personal presets, or hardware details as needed.

## Screenshot

![Larp Launcher v0.25.0-rc.4 English Home page with launch, rollback, and graphics presets](docs/images/launcher-rc4-home-en.png)

_Home page in the v0.25.0-rc.4 preview_

## Features

| Page | What you can do |
| --- | --- |
| Home | Check your hardware and choose a Series X or Series S quality or performance preset. |
| Graphics / Advanced graphics | Adjust resolution, upscaling, frame generation, and textures. Select a controller prompt style. Advanced options depend on your runtime and hardware. |
| Version management | Browse official LarpCity releases, prereleases, and source tags. Download, verify, and switch supported stable Windows NVIDIA builds. |
| Save management | Import a ZIP or folder, back up the current save, switch to an imported save, or restore the original save. |
| Logs and folders | Read startup and crash logs. Compatible runtime logs also show native FPS, frame intervals, and P99 frame times. |
| Appearance | Switch between English and Simplified Chinese, change themes, set a background, and adjust panel opacity. |

## Installation and first launch

1. On Windows x64 with .NET Framework 4.8, configure the runtime using the [Larp setup guide](https://github.com/larpcity/larp/blob/main/docs/setup-and-quickstart.md) and prepare your local game directory. Automatic VRAM budgeting in v0.26.0 uses the [Larp v1.3.0 Windows NVIDIA FULL package](https://github.com/larpcity/larp/releases/tag/v1.3.0).
2. Select a **Windows x64 ZIP** from the table and extract it in full. For v0.25.0, open `Larp 启动器.exe` and select your existing Larp folder in the quick-install wizard.
3. To install v0.26.0 manually, close the game and any older launcher. Copy the EXE and every included `Larp.Home.*.ps1` script into the **Larp root**, next to the `bin` folder. Keep the existing `bin/launch.ps1` in place, then open `Larp-Launcher-0.26.0.exe`.
4. Select `game_scarlett_master.exe` in your local game directory. Once Home shows that the setup is ready, choose a preset or save your own graphics settings and click **Launch game**. Check **Logs and folders** for first-run pipeline compilation and loading progress.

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
| The launcher opens, but the game fails to start | Check that the EXE and the included scripts are in the Larp root. Check `bin/launch.ps1` and the game directory, then read the startup log. |
| The imported progress is missing | Select the imported save in **Save management** and click **Use selected save** before launching. |
| The controller icons are wrong | Wake the controller before launch, or select the Xbox or PlayStation prompt style manually. |
| Official versions fail to load | Check access to [official LarpCity releases](https://github.com/larpcity/larp/releases). A failed check leaves the installed runtime in place. |
| The camera stutters even with high displayed FPS | Compare native FPS and P99 in the same scene to see how consistently native frames arrive. |

## Verification, source, and support

- Open PowerShell in the download folder and run `Get-FileHash ./Larp-0.26.0-for-1.3.0-win-x64.zip -Algorithm SHA256`, then compare with `SHA256SUMS.txt` from the release.
- See the [launcher source and build guide](launcher-zh/), [changelog](launcher-zh/CHANGELOG.md), and [license](LICENSE).
- Open an [issue](https://github.com/Carrylin104/larp-launcher/issues) with your launcher version, Larp version, Windows version, GPU, reproduction steps, and relevant log excerpts. Remove personal paths, usernames, and private details. Keep game files and saves local.
