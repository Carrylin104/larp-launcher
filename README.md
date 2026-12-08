# Larp 启动器 · 简体中文 Windows Launcher

Carrylin104 的简体中文 Larp启动器，适用于 Windows x64。可以切换 Larp 运行库版本、导入和备份存档、调整画面与手柄提示，以及查看原生帧率和帧时间。

[下载 Windows x64 安装包](https://github.com/Carrylin104/larp-launcher/releases/download/v0.1.0/larp-launcher-zh-v0.1.0-win-x64.zip) · [发布页与校验文件](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.1.0) · [安装说明与源码](launcher-zh/)

![Larp 启动器的版本管理页面](https://github.com/Carrylin104/larp-launcher/releases/download/v0.1.0/launcher-version-management.png)

## 功能

- **版本管理** — 下载和校验上游 Windows NVIDIA 稳定版，切换历史版本或恢复上一版。
- **存档管理** — 拖入 ZIP 或文件夹，或复制到 `save-inbox` 自动导入。每份档案可独立使用和备份。
- **画面与手柄** — 调整分辨率、帧生成和纹理细节，选择键鼠、Xbox 或 PlayStation 按键提示。
- **帧率与闪退诊断** — 查看运行日志和崩溃记录。运行库提供兼容的场景日志后，可查看原生 FPS、帧间隔和 P99。

## v0.18：检查 Larp 官方版本

打开「版本管理」，点击「检查官方更新」。列表来自 [LarpCity 官方 GitHub](https://github.com/larpcity/larp/releases)，可筛选正式版、预发布版（RC）、仅源码标签，以及提供 Windows NVIDIA 包的版本。仅源码标签没有可通过启动器安装的运行库。

即使无法识别本机运行库版本，也能浏览列表。知道当前版本时，可选中对应记录，设为比较基准，再对照最新稳定版。检查只读取版本信息，不会自动下载、安装或切换运行库，也不会检查启动器自身的更新。

首页另有 Series X／S 四档画质和性能预设；预设会明确指定启动模式，但不代表保证达到某个帧率。v0.18 此次更新为源码；现有下载链接仍指向 v0.1.0 安装包。

## 安装

准备已配置的 [Windows 版 Larp](https://github.com/larpcity/larp/releases)、.NET Framework 4.8 和完整的本地游戏目录。退出游戏后，把安装包解压到 Larp 根目录，保留 `bin/launch.ps1` 的位置，再打开 `Larp 启动器.exe`。详细步骤见 [安装指南](launcher-zh/README.md#快速开始)。

源码和构建脚本在本仓库的 [`launcher-zh` 目录](launcher-zh/)。也可以查看 [Larp Fork 中的启动器分支](https://github.com/Carrylin104/larp/tree/launcher-zh)。
