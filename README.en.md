# Larp Launcher v0.26.0

<p align="center"><strong>English</strong> | <a href="./README.md">中文</a></p>

This branch supports the official Larp v1.3.0 Windows NVIDIA runtime.

[Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-win-x64.zip) · [Source ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-source.zip) · [Release notes and checksums](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.26.0)

## Automatic VRAM budget adjustment

Turn on **Adjust VRAM budget automatically** under **Graphics**. When sustained VRAM pressure coincides with high native frame times, the launcher schedules a budget for the next launch. Larp reads the budget at startup. Turning the toggle off clears the scheduled budget. You still control resolution, graphics quality, and frame generation.

## Installation

1. Set up [Larp v1.3.0 for Windows NVIDIA](https://github.com/larpcity/larp/releases/tag/v1.3.0).
2. Extract the Windows x64 ZIP, then place the EXE and all three `Larp.Home.*.ps1` scripts in the Larp root next to `bin`.
3. Open `Larp-Launcher-0.26.0.exe` and select your local game directory if needed.

The launcher also includes a GitHub plugin marketplace and runtime rollback. See the [main English guide](https://github.com/Carrylin104/larp-launcher/blob/main/README.en.md), [build instructions](BUILD-AND-TEST.txt), and [test results](TEST-RESULTS.txt).
