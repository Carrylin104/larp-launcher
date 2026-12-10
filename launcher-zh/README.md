# Larp 简体中文启动器

面向已有 Windows 版 Larp 的社区启动器。可以在启动前调整画面和按键提示、切换运行库版本、管理多份剧情存档，以及查看原生帧率和启动日志。

[项目主页](https://github.com/Carrylin104/larp-launcher) · [发布历史](https://github.com/Carrylin104/larp-launcher/releases) · [Larp 上游指南](https://github.com/larpcity/larp/blob/main/docs/setup-and-quickstart.md)

## v0.29.0 界面

- 首页把启动、首次配置和当前会话信息放在一起。可直接点击存档、画面设置和 Larp 运行库进入相应页面。
- 「画面设置」里切换常用和高级设置。启动时需要先保存的草稿会显示为「保存并启动」，也可以先查看并单独保存。
- 「版本管理」分别显示 Larp 运行库和启动器更新。「日志与目录」把常用排障操作放在前面，日志文件和目录可按需展开。

## v0.28.5 本地导入版

有受支持的 GHST 中文 v0.6.0 组件时，将 `ghst-trainer.dll`、`ghst-trainer-zh.ini` 和可选的 `ghst-trainer-zh-vehicles.example.txt` 放到 EXE 旁的 `LarpCityExtras` 文件夹，然后在「Mod 中心」点击「启用修改器」。其他版本可以用「导入插件」添加 DLL，导入后在 Mod 列表中启用。

打开「画面设置 → DLSS 5 神经渲染 → 导入插件 ZIP」。ZIP 中的 ReShade `dxgi.dll`、DLSS 5 插件 `dlss5-nr.addon64`（也接受 `renodx-dlss5*.addon64`）和 NVIDIA NR 模型 `nvngx_dlssnr.dll` 需在同一目录。导入后勾选「启动游戏时启用 DLSS 5」，再在游戏内选择 DLSS 超分。

## v0.28.4 DLSS 5 插件

「画面设置」新增独立的「DLSS 5 神经渲染」栏。导入含 ReShade、RenoDX DLSS 5 与 NVIDIA NR 模型的 ZIP 后，可控制启动游戏时是否加载插件。游戏内需选择 DLSS 超分，纯净启动会跳过该插件。

## v0.28.3 运行库更新

「版本管理」从 LarpCity 官方发布识别 Windows NVIDIA FULL 包。将 ZIP 的大小和 SHA-256 与 GitHub 发布记录核对，安装时成套切换运行库和配套脚本。可在首页或「版本管理」离线回退上一版。

新版本沿用官方 Windows NVIDIA FULL 布局并提供 GitHub 发布摘要时，可直接安装。官方目录中可以手动选择预发布版。导入本地新包时，保留官方文件名以查找对应的发布记录。

## v0.28.2 运行库切换

「版本管理」可以安装已校验的官方 v1.3.1-rc.3 Windows NVIDIA FULL 包。安装时一并更换运行库与启动脚本，并备份上一版。自动显存预算仍需官方 v1.3.0。 [官方预发布说明](https://github.com/larpcity/larp/releases/tag/v1.3.1-rc.3)

## v0.28.1 版本管理布局

「LarpCity 官方版本」和「Windows NVIDIA 稳定包」显示在「已安装的运行库」卡片下方。

## v0.28.0 启动与排障

- 首页主按钮按状态提供选择游戏目录、下载并安装 Larp 或启动游戏。官方 Windows NVIDIA Larp 1.3.0 完整包安装后自动预检，版本管理也可导入本地 ZIP。
- 运行面板显示当前阶段和已用时间。运行库提供有效数据时，显示待编译管线数量。
- 游戏退出后，「画面设置」可查看已同步的游戏内 F10 改动。同一选项存在冲突时，保存前可选择保留游戏内设置或启动器草稿。
- 启动问题旁提供对应的处理入口。闪退时若检测到启用中的 Mod，可对照测试一次无 Mod 启动。

## v0.27.1 品牌主题

在「个性化 → 主题配色」预览品牌主题，点「保存外观」后回首页查看对应主卡。主题使用 Larp 的原创图库和 Windows 字体。设计参考见 awesome-design-md 的 [PlayStation](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/playstation/DESIGN.md)、[Ferrari](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/ferrari/DESIGN.md) 和 [WIRED](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/wired/DESIGN.md)。

DeepSeek 使用浅蓝玻璃面和蓝色主按钮。Stripe 使用靛紫主按钮和多色渐变。SpaceX 使用黑底、黑白海岸图和白色描边按钮。参考资料见 [DeepSeek](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/deepseek/DESIGN.md)、[Stripe](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/stripe/DESIGN.md) 和 [SpaceX](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/spacex/DESIGN.md)。

Binance 使用深灰底和明黄按钮。Apple 使用珍珠白、海岸主图和蓝色胶囊按钮。1win 使用深灰底、绿色按钮和蓝色焦点。参考资料见 [Binance](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/binance/DESIGN.md)、[Apple](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/apple/DESIGN.md) 和 [1win](https://github.com/VoltAgent/awesome-design-md/blob/main/design-md/1win/DESIGN.md)。

## v0.27.0

- 首页提供启动准备和预检。顶栏显示游戏目录、运行库与启动状态。
- 运行面板显示当前会话的原生 FPS、P99 与显存状态，并按窗口宽度停靠或展开。页面和面板动效遵循 Windows 动画设置。
- 「版本管理 → 启动器更新」会提醒高于本机版本的正式发布。可在启动器内下载、校验并安装，更新前自动备份上一版，可从版本管理或同目录的 `Larp-Launcher-Restore.exe` 回退。

## v0.26.0 的帧时间保护

在「画面设置」勾选「自动调整显存预算」。显存持续吃紧且原生慢帧增加时，启动器会在下一次匹配的启动中传入一次预算。官方 Windows NVIDIA v1.3.0 在启动时读取预算。关闭开关会取消待应用预算，切换运行库或调整画质也会使待应用预算失效。运行库确认后，帧率历史会标记该场次。

显存预算影响 Larp 回收缓存纹理的时机。画质预设、分辨率、流送预算和帧生成仍由你的配置控制。可以用同一存档和场景对比原生 P99 和显存峰值，并观察远处贴图的加载。 [Larp 1.3.0 参数文档](https://github.com/larpcity/larp/blob/v1.3.0/docs/environment-variables.md)

## v0.25.0 的启动器快捷安装

- **自动识别并部署到游戏目录**：从桌面、下载目录或任意非游戏文件夹打开启动器时，会自动扫描本机 GTA VI / Larp 目录并弹出「快捷安装到游戏目录」向导；一键确认后自动复制启动器 EXE、两份 `Larp.Home.v021` 适配脚本与 `LarpCityExtras`（仅补全缺失文件），自动生成 `game-dir.txt` 并直接从游戏目录启动（可选同时创建桌面快捷方式）。也可以随时在首页点击「快捷安装到游戏目录」手动迁移或覆盖升级，或使用 `--no-quick-install` 跳过自动引导。

## v0.24.1 的官方目录全量下载

- **LarpCity 官方版本直下与安装**：在「版本管理 → LarpCity 官方版本」中选中任意正式版、RC 预发布版、Windows NVIDIA / AMD / Linux 附件或仅源码标签，均可直接选择对应文件「下载到本机」（保存至 `larp-downloads\`，支持断点续传、SHA-256 校验、进度条与取消下载，并可一键在资源管理器中定位文件）；若为 Windows 运行库包还可一键「下载并安装」切换版本，并保留「恢复上一版」回退。

## v0.24.0 的 Raycast + Linear 视觉重构

- **三套全新深色主题 + 原生深色标题栏**：默认启用「曜石（Linear 靛紫）」，个性化页新增「极夜（Raycast 黑白）」与「绿曜（NVIDIA 性能绿）」，同时保留原有全部九套配色与壁纸浓度／自动配色引擎，并自动适配 Windows 10/11 原生深色窗口标题栏。
- **高效桌面布局与遥测视图**：左侧采用分组导航栏、快捷参数搜索（`Ctrl+F`）、实时数量徽标与底部固定启动区；顶部提供面包屑与快捷键提示；首页整合 Hero 启动概览、Series X/S 分段切换与规格芯片预设卡；「日志与目录」顶部新增 4 格实时 KPI 遥测卡片（原生帧率、最差 P99、显存与 GPU 进度条、着色器缓存与内联清理）。

## v0.23.0 的运行库设置与 Mod 管理

- 「画面设置」可切换第一人称。「显示、HDR 和 F9 浮窗」提供窗口／无边框全屏、HDR10 亮度、DLSS 模型和帧生成解锁、超宽屏雷达及 F9 浮窗设置。留空沿用脚本或运行库默认值。HDR10 需要开启 Windows HDR，可用的帧生成倍率由显卡、驱动和后端决定。 [Larp v1.2.4 参数文档](https://github.com/larpcity/larp/blob/v1.2.4/docs/environment-variables.md)
- 「输入与手柄设置」支持 Modern PC、Classic PC、键鼠手感、搜索改键和按键冲突提示。「镜头与 DualSense」提供直接镜头、扳机、触觉反馈、灯条与触控板选项。
- 「Mod 中心」管理 `mods` 和 `mods-off` 下的 DLL／ASI，导入时先停用。纯净启动仅作用于下一次启动。可编辑 GHST 配置和载具名单，开启金钱修改前会备份当前存档。
- 「日志与目录」显示管线队列、显存预算和 GPU 占用。「实测对比」可按预设筛选历史场次。缓存快照支持 ZIP 导出和恢复，恢复时要求当前运行库 SHA-256 对应快照。
- 「版本管理」可筛选 RC 和 Windows AMD 包，单独查询启动器发布。高版本兼容模式绑定确认时的运行库 SHA-256，沿用已核验的启动脚本和适配器。
- 「桌面与自动备份」可设置启动后最小化／托盘、存档轮转及清理或更新前的缓存备份。启动器记住窗口位置和大小及运行库语言。自动轮转只处理启动器创建的自动备份。

### 命令行启动与快捷方式

在首页创建桌面快捷方式，可指定存档和内置或自定义预设。指定的档案和预设会应用到正常启动配置。命令行接受 `--launch`、`--save=<档案 ID>`、`--preset=<内置 ID>` 或 `--custom-preset=<名称>`。存档 ID 可用 `default` 或 `save-profiles` 中的 32 位档案编号。

```powershell
& '.\Larp 启动器.exe' --launch --save=default --preset=larpcity-x-performance
& '.\Larp 启动器.exe' --launch '--custom-preset=拍照档'
```

## v0.22.1 的排障、预设与存档

- 「日志与目录」显示 `cache` 占用。清理前会确认，下次启动重新编译管线。排障诊断可复制到剪贴板或导出 ZIP，报告会遮盖本机用户名和路径。日志支持警告／错误筛选与常见崩溃码提示。
- 游戏运行中会读取 `play.log.err` 和 `play.log`。退出后用最终日志归档原生 FPS 的加权平均和各采样窗口里最差的 P99。管线时间来自运行库日志，日志缺少计时的场次会标明。
- 游戏运行时，左下角可双重确认后结束此启动器目录下的游戏进程。
- 首页可保存、套用、重命名、删除、导出和导入自定义画面预设。终极档会根据显卡、显存和显示分辨率给出提示。点击底栏的未保存项可查看改动。高级画面设置支持全部展开、全部收起和预览恢复默认。
- 存档管理支持重命名、删除、导出 ZIP、查看档案信息，以及同步当前档案的 `settings.ini` 到一个或多个其他档案。

## v0.21.2 的本地补充组件

- 配套的 `LarpCityExtras` 文件夹放在启动器 EXE 同目录。
- 「修改器」页控制 GHST 中文修改器的启用、关闭，并提供配置和日志入口。启停在下次启动生效，剧情模式按 F4 打开菜单。
- 「存档管理」可以导入「100%存档」作为独立档案。导入后可选择该档案，也可继续使用本机原存档。

## v0.21 的启动与输入工具

- **首页 → 画面预设**。Series X／S 画质档推荐 2× 帧生成。运行日志确认当前后端支持 3× 时，性能档推荐 3×，其余情况推荐 2×。性能档保存 60 FPS 启动上限，画质档沿用当前上限。
- **终极档**。使用 Series X、原生 4K、最高画质和视距，填入 DLSS 4× 帧生成，适用于支持该倍率的显卡。沿用当前启动帧率上限。保存前仍可单独调整画质和倍率。
- **首页 → 启动参数**。编辑 `options.ini` 的启动帧率上限和流送预算。增强脚本可选「由 F10 / 画面配置控制」。
- **首页 → 键鼠改键**。输入或录入按键，可用逗号分隔备选键。例如 `W, UP`。用 `none` 解除该项绑定。下次启动读取保存的 `controls.ini`。适用于已核验的 Larp v1.2.3 和 v1.2.4。 [Larp v1.2.4 键位模板](https://github.com/larpcity/larp/blob/v1.2.4/docs/controls.example.ini)
- **日志与目录 → 设置生效诊断**。查看最近一次启动的读入值、覆盖、忽略的行，以及运行库留下的生效记录。
- 在「画面设置」或游戏内 F10 手动调整画质和帧生成。

## 官方版本目录

在「版本管理」点击「检查官方更新」，可筛选正式发行、预发布版（RC）、仅源码标签及 Windows NVIDIA 包。如果无法识别本机版本，可以选中已知版本并设为比较基准。该操作只查询 Larp 官方目录，不会自动下载安装，不会更新启动器本身。旧版安装包的按钮和界面可能不同。

从源码构建时，构建脚本会把三份适配脚本输出到 EXE 同目录。使用首页预设时请保留这些脚本。

## 快速开始

1. 准备 64 位 Windows、.NET Framework 4.8、已配置的 Larp 运行库，以及完整的本地游戏目录。运行库从 [Larp 上游发布页](https://github.com/larpcity/larp/releases)获取。
2. 退出游戏和旧启动器。完整解压 ZIP。要启动游戏，把 EXE 和三份配套脚本放到 Larp 根目录，与原有 `bin` 文件夹同级。免安装包不含 `bin/launch.ps1`，请保留你已有的脚本。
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

Windows x64 免安装包为 `larp-launcher-zh-v0.29.0-win-x64.zip`，源码包为 `v0.29.0-source.zip`。解压免安装包后运行 `Larp-Launcher-0.29.0.exe`。可用随包提供的 SHA256SUMS.txt 核验两个 ZIP。

```powershell
Get-FileHash .\larp-launcher-zh-v0.29.0-win-x64.zip, .\v0.29.0-source.zip -Algorithm SHA256
```

在安装了 .NET Framework 4.8 的 64 位 Windows 上，从本仓库的 `launcher-zh` 目录运行。

```powershell
.\build.ps1 -OutputPath '.\Larp 启动器.exe'
```

这是 Carrylin104 的社区启动器。免安装包包含启动器、三份适配脚本、使用说明和许可证。仓库中保留的 `bin/launch.ps1` 基于上游 v1.2.3 脚本，遵循 GPL-3.0-or-later。 [许可证](../LICENSE.txt)
