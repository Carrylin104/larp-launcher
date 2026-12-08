# Larp 简体中文启动器

面向已有 Windows 版 Larp 的社区启动器。可以在启动前调整画面和按键提示、切换运行库版本、管理多份剧情存档，以及查看原生帧率和启动日志。

[项目主页](../README.md) · [下载 Windows x64](https://github.com/Carrylin104/larp-launcher/releases/download/v0.18/larp-launcher-zh-v0.18-win-x64.zip) · [发布页与校验文件](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.18) · [Larp 上游指南](https://github.com/larpcity/larp/blob/main/docs/setup-and-quickstart.md)

## v0.18 的官方版本目录

在「版本管理」点击「检查官方更新」，可筛选正式发行、预发布版（RC）、仅源码标签及 Windows NVIDIA 包。如果无法识别本机版本，可以选中已知版本并设为比较基准。该操作只查询 Larp 官方目录，不会自动下载安装，不会更新启动器本身。旧版安装包的按钮和界面可能不同。

从 v0.18 源码构建时，构建脚本会把两份适配脚本输出到 EXE 同目录；使用首页预设时请保留这些脚本。

## 快速开始

1. 准备 64 位 Windows、.NET Framework 4.8、已配置的 Larp 运行库，以及完整的本地游戏目录。运行库从 [Larp 上游发布页](https://github.com/larpcity/larp/releases)获取。
2. 退出游戏和旧启动器。完整解压 ZIP。要启动游戏，把 EXE 和两份配套脚本放到 Larp 根目录，与原有 `bin` 文件夹同级。免安装包不含 `bin/launch.ps1`，请保留你已有的脚本。
3. 双击 `Larp 启动器.exe`。点「选择游戏目录」，选中目录内的 `game_scarlett_master.exe`。按需要选择 Series X 或 Series S、按键提示和画面设置，再点「启动游戏」。

## 功能一览

| 页面 | 能做什么 |
| --- | --- |
| 画面设置 | 调整分辨率、显示模式、超分辨率、帧生成和纹理细节。保存后会在下次启动时读取。 |
| 高级选项 | 查看和调整更多运行库参数。具体选项是否生效取决于当前运行库及硬件。 |
| 版本管理 | 从 GitHub 读取上游 Windows NVIDIA 稳定版。选择最新或历史版本，下载后自动校验 SHA-256 并切换。也可以手动导入兼容的更新 ZIP。 |
| 存档管理 | 自动导入存档 ZIP 或文件夹。每份存档独立保存，支持备份当前档案和切回本机原存档。 |
| 日志与目录 | 查看启动日志和崩溃记录。运行库写出兼容的场景日志后，会显示原生 FPS、帧间隔和 P99 帧时间。 |

![Larp 启动器的版本管理页面](https://github.com/Carrylin104/larp-launcher/releases/download/v0.1.0/launcher-version-management.png)

## 更新和回退

退出游戏后，进入「版本管理」，点「检查新版本」，选中版本并点「下载并切换」。启动器会显示将使用完整包还是增量更新包。更新后遇到兼容性问题，可以点「恢复上一版」，取回最近一次切换前的运行库和对应的配套文件。

「版本管理」切换的是 `larp.exe` 及配套运行库文件。安装新版中文启动器时，从本项目的 [Releases](https://github.com/Carrylin104/larp-launcher/releases) 下载对应的启动器 ZIP。

## 导入别人的存档

1. 打开「存档管理」，把兼容的 Larp Xbox 存档文件夹或 ZIP 拖进页面。也可以点「打开自动导入目录」，把文件复制到 `save-inbox`，等启动器扫描完成后出现在列表里。
2. 退出游戏。从列表选中档案，点「使用选中存档」。下次启动会读取该档案，后续进度也会写入该档案。
3. 想回到自己的进度时，选「本机原存档」再应用。想保留当前进度的副本时，点「备份当前存档」。

导入包请保留 `saves` 中的原始目录层级，并在可用时一并附上对应的 `storage`。支持这款标题的 Larp Xbox 剧情存档容器。导入时会使用本机的 Larp 画面配置。 [上游存档迁移说明](https://github.com/larpcity/larp/blob/main/docs/setup-and-quickstart.md)

![Larp 启动器的存档管理页面](https://github.com/Carrylin104/larp-launcher/releases/download/v0.1.0/launcher-save-management.png)

## 常见问题

| 现象 | 怎么处理 |
| --- | --- |
| 手柄连着，画面仍显示键鼠图标 | 在启动前唤醒手柄，或手动选「Xbox 手柄」或「PlayStation 手柄」后重启游戏。「启动时自动识别」会在启动时选定本次提示。 |
| 导入后还是自己的进度 | 自动导入只会把档案加入列表。退出游戏后选中导入的档案，点「使用选中存档」，再启动。 |
| 首次启动长时间停在准备管线 | 在「日志与目录」确认是否仍在编译。等待进入游戏场景后再查看帧率。游戏内可按 `F9` 查看运行库性能面板、按 `F10` 打开运行库设置。 |
| 游戏启动后退出 | 打开「日志与目录」并点「检测闪退」或「崩溃记录」。记录运行库版本、显卡和错误码。 [上游故障排查](https://github.com/larpcity/larp/blob/main/docs/troubleshooting-and-crashes.md) |
| 画面帧率高，但转镜头依然顿挫 | 对照同一场景的原生 FPS、帧间隔和 P99。P99 越高，说明较慢的帧耗时越长。开启帧生成插入的额外画面不会计入日志里的原生 FPS。 |

## 校验与构建

下载后可以把安装 ZIP 的 SHA-256 与发布页的 `SHA256SUMS.txt` 对照。

```powershell
Get-FileHash .\larp-launcher-zh-v0.18-win-x64.zip -Algorithm SHA256
```

在安装了 .NET Framework 4.8 的 64 位 Windows 上，从本仓库的 `launcher-zh` 目录运行。

```powershell
.\build.ps1 -OutputPath '.\Larp 启动器.exe'
```

这是 Carrylin104 的社区启动器。免安装包包含启动器、两份适配脚本、使用说明和许可证。仓库中保留的 `bin/launch.ps1` 基于上游 v1.2.3 脚本，遵循 GPL-3.0-or-later。 [许可证](../LICENSE)
