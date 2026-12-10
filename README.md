# Larp 启动器 · 简体中文 Windows Launcher

<p align="center"><a href="./README.en.md">English</a> | <strong>中文</strong></p>

这是 Carrylin104 制作的 Windows x64 社区启动器，面向已经在 Windows 上使用 Larp 的玩家。它把启动游戏、调整画面、查看运行库版本、切换存档和排查闪退放进同一个中文界面。

## 下载

| 版本 | 适合的环境 | 下载 |
| --- | --- | --- |
| **v0.29.0 最新版** | Windows x64，新版界面，支持本地导入插件 | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.29.0/larp-launcher-zh-v0.29.0-win-x64.zip) · [源码 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.29.0/v0.29.0-source.zip) · [SHA-256](https://github.com/Carrylin104/larp-launcher/releases/download/v0.29.0/SHA256SUMS.txt) · [发行说明](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.29.0) |
| **v0.28.5 上一版** | Windows x64，本地导入插件，适配官方 Windows NVIDIA 版 Larp | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.5/larp-launcher-zh-v0.28.5-win-x64.zip) · [源码 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.5/v0.28.5-source.zip) · [SHA-256](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.5/SHA256SUMS.txt) · [发行说明](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.28.5) |
| **v0.28.0 历史版本** | Windows x64，适配官方 Larp v1.3.0 Windows NVIDIA | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.0/larp-launcher-zh-v0.28.0-win-x64.zip) · [源码 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.0/v0.28.0-source.zip) · [SHA-256](https://github.com/Carrylin104/larp-launcher/releases/download/v0.28.0/SHA256SUMS.txt) · [发行说明](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.28.0) |
| **v0.26.0 历史版本** | 官方 Larp v1.3.0 Windows NVIDIA，支持自动调整显存预算 | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-win-x64.zip) · [源码](https://github.com/Carrylin104/larp-launcher/releases/download/v0.26.0/Larp-0.26.0-for-1.3.0-source.zip) · [发行说明与校验](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.26.0) |
| **v0.25.0 稳定版** | 已配置兼容的 Windows 版 Larp，使用快捷安装向导 | [Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0/larp-launcher-zh-v0.25.0-win-x64.zip) · [源码](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0/v0.25.0-source.zip) · [发行说明与校验](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.25.0) |

> 免安装包内含启动器和配套脚本。请准备自己的本地游戏文件。缺少兼容运行库时，可在启动器里下载官方完整包。

## v0.29.0 新版功能

- **首页提示下一步**。主按钮按进度引导选择游戏目录、准备 Larp 运行库和启动。点击当前存档、画面或运行库摘要，就能进入对应页面。
- **画面设置更集中**。常用和高级设置在同一页切换。自动调整显存预算和分辨率、帧率选项放在一起。
- **保存并启动**。有画面草稿时，可以先查看并单独保存，也可以在启动时一并保存修改。
- **更新与排障更好找**。「版本管理」区分 Larp 运行库和启动器更新。「日志与目录」保留常用诊断入口，文件位置按需展开。

## v0.28.5 的插件与运行库更新

- **DLSS 5 神经渲染**。在「画面设置」导入本地插件 ZIP，可控制下次启动是否加载。单次纯净启动会跳过插件。
- **GHST 修改器管理**。在「Mod 中心」启用兼容的本地 GHST 中文修改器，编辑配置或载具列表。
- **完整运行库更新与回退**。「版本管理」识别官方 Windows NVIDIA FULL 包，按 GitHub 发布记录校验体积和 SHA-256，成套更新运行库和启动脚本，并保留上一版供离线回退。

公开程序包提供启动器和配套脚本。修改器和 DLSS 5 组件由玩家本地导入。

## v0.28.0 的启动与排障改进

- **首页启动引导**。主按钮按当前状态提供选择游戏目录、下载并安装官方 Larp 或启动游戏。安装完自动运行预检，也可导入本地 ZIP。
- **加载阶段与耗时**。运行面板显示正在启动、加载游戏或编译管线。日志提供有效数据时，一并显示待编译数量。
- **F10 画面设置同步**。退出游戏后，可在「画面设置」查看游戏内改动。相同选项有冲突时，保存前可选择保留游戏内设置或启动器草稿。
- **启动问题的处理入口**。缺少游戏目录配置时可直接重新选择目录。启用了 Mod 且遇到闪退时，可用一次无 Mod 启动进行对照。

## 其他功能

- **自动调整显存预算**。v0.26.0 在「画面设置」加入开关，默认关闭。启用后，检测到显存持续吃紧且原生帧时间过高时，启动器会自动为下一次启动应用一次预算。关闭开关会取消待应用预算。分辨率、画质和帧生成倍数仍可手动调整。
- **快捷安装**。稳定版可自动搜索已配置的 Larp 目录、复制启动器和配套脚本，也可以创建桌面快捷方式。
- **运行库回退**。通过启动器安装受支持的运行库时，会保留可切回的上一版。v0.26.0 可在首页回退。
- **GitHub 插件市场**。v0.26.0 支持从公开发行页导入 Windows x64 的 DLL、ASI 或 ZIP。安装前可查看文件和 SHA-256，再决定是否启用。
- **首页整理**。v0.26.0 可在 Series X 和 Series S 之间切换，按需展开启动设置、自定义预设和硬件信息。

## v0.29.0 界面截图

### 首页

![v0.29.0 中文首页，显示启动按钮、当前存档、画面设置和 Larp 运行库](docs/images/v0.29.0/home-zh.png)

### 画面设置

![v0.29.0 中文画面设置，显示常用与高级设置切换、自动调整显存预算和保存并启动](docs/images/v0.29.0/graphics-zh.png)

## 能做什么

| 页面 | 常见用途 |
| --- | --- |
| 首页 | 查看本机硬件；从 Series X／S 的画质、性能四档预设中选一个起点。 |
| 画面设置 | 在常用和高级之间切换，调整输出分辨率、超分、帧生成和纹理。可用选项取决于运行库和硬件。 |
| 版本管理 | 浏览 LarpCity 官方发行，下载安装受支持的 Windows NVIDIA FULL 包，或回退到上一个运行库。 |
| Mod 中心 | 导入本地 DLL 或 ASI 插件，管理兼容的 GHST 中文修改器。 |
| 存档管理 | 导入 ZIP 或文件夹、备份当前存档、切换已导入的存档，或恢复原存档。 |
| 日志与目录 | 检查启动日志和崩溃记录；运行库提供兼容的性能日志时，可查看原生 FPS、帧间隔和 P99 帧时间。 |
| 个性化 | 切换简体中文或 English、切换主题、设置背景图和面板透明度。 |

## 安装和第一次启动

1. 准备装有 .NET Framework 4.8 的 Windows x64，以及本地游戏目录。
2. 完整解压 v0.29.0 的 **Windows x64 ZIP**，运行 `Larp-Launcher-0.29.0.exe`。已有 Larp 环境时，可使用快捷安装，或将 EXE 和三份 `Larp.Home.*.ps1` 放到 Larp 根目录，与 `bin` 同级。
3. 在首页选择本地游戏目录内的 `game_scarlett_master.exe`。缺少运行库时，点「下载并安装 Larp」获取官方 Windows NVIDIA 完整包。安装完成后，启动器会自动预检。
4. 首页就绪后点「启动游戏」。首次加载时可打开「运行面板」查看阶段、耗时和管线队列。

## 常用功能怎么用

### 导入本地插件

1. **GHST**。有受支持的 GHST 中文 v0.6.0 组件时，将 `ghst-trainer.dll`、`ghst-trainer-zh.ini` 和可选的 `ghst-trainer-zh-vehicles.example.txt` 放到 EXE 旁的 `LarpCityExtras` 文件夹，然后在「Mod 中心」点击「启用修改器」。其他版本可以用「导入插件」添加 DLL，导入后在 Mod 列表中启用。 [GHST 上游发布页](https://github.com/ghstace/ghst-trainer/releases)
2. **DLSS 5**。打开「画面设置 → DLSS 5 神经渲染 → 导入插件 ZIP」。ZIP 中的 ReShade `dxgi.dll`、DLSS 5 插件 `dlss5-nr.addon64`（也接受 `renodx-dlss5*.addon64`）和 NVIDIA NR 模型 `nvngx_dlssnr.dll` 需在同一目录。导入后勾选「启动游戏时启用 DLSS 5」，再在游戏内选择 DLSS 超分。 [Lecram 插件主页](https://lecramdev.gumroad.com/l/dlss5-nr)

### 切换启动器语言

在「个性化 → 界面语言」点 English；切回时在 Appearance 点「简体中文」。切换后启动器会重新打开并记住选择，不改游戏内语言。切换前请先保存未保存的设置。


### 选画质或性能预设

首页四张卡分别是 **Series X 画质、Series X 性能、Series S 画质、Series S 性能**。想先看清晰度就选画质档，遇到卡顿可在同一个 Series 模式下换性能档，再到同一场景对比。预设主要调整内部渲染比例、超分档位或纹理相关设置；不会替你改输出分辨率、帧率上限或插帧开关。选择 X 或 S 会明确指定对应启动模式，不用先去游戏内改 F10 设置。

预设是调试起点，不保证固定帧率。要判断是否更流畅，建议先关帧生成，在同一场景对比原生 FPS 和帧时间，再决定要不要打开插帧。

### 查官方版本和历史记录

1. 打开「版本管理」→「检查官方更新」。这查的是 **LarpCity 运行库**，不是本启动器的新版本。
2. 在列表里筛选正式版、预发布版（RC）、仅源码标签或提供 Windows NVIDIA 包的版本。仅源码标签没有可通过启动器安装的运行库。
3. 本机版本识别失败也能看完整公开列表。知道自己用的是哪版时，选中对应记录作为比较基准，再看稳定版是否更新。
4. 查询本身不会下载、安装或切换。确实要更换受支持的运行库时，先退出游戏，再使用版本管理里的下载和切换功能；若新版不合适，可查看「恢复上一版」。

想升级 **启动器本身**，去 [本仓库 Releases](https://github.com/Carrylin104/larp-launcher/releases) 下载新的 Windows ZIP。

### 导入、备份和恢复存档

1. 在「存档管理」把兼容的 ZIP 或文件夹拖入页面，也可以把文件复制到 `save-inbox`。导入只会把存档加入列表，不会自动切换当前进度。
2. 退出游戏后，先点「备份当前存档」保存现有进度。选中导入的存档，点「使用选中存档」，然后重新启动游戏。
3. 想回到原进度时，退出游戏后按界面选回原存档。手动整理存档时保留原目录层级，不要只复制最里面的文件。

### 查帧率、卡顿和闪退

打开「日志与目录」查看最近一次的启动日志和崩溃记录。支持的运行库写出场景性能日志后，才会显示原生 FPS 和帧时间；没有日志不等于 0 FPS。P99 帧时间用来观察较慢的那部分帧，数值越高，越值得检查是否有偶发卡顿。屏幕上经过插帧的显示帧率不要和日志里的原生 FPS 直接相比。

## 常见问题

| 遇到的问题 | 先检查什么 |
| --- | --- |
| 下载后只有源码，没有 EXE | 回到发行页的 Assets，下载名字含 `win-x64.zip` 的包。 |
| 启动器能打开，游戏打不开 | 确认 EXE 和下载包里的适配脚本都在 Larp 根目录，检查 `bin/launch.ps1` 和游戏目录，再看启动日志。 |
| 找不到刚导入的进度 | 导入后还需退出游戏并点「使用选中存档」。 |
| 手柄图标不对 | 启动游戏前唤醒手柄，或手动选择 Xbox／PlayStation 按键提示。 |
| 官方版本查不到 | 确认能访问 [LarpCity 官方 Releases](https://github.com/larpcity/larp/releases)；也可先用网页查看。查询失败不会修改已装版本。 |
| 画面帧率高但转镜头还是顿 | 先用相同场景比较原生 FPS 和 P99，不要只看插帧后的显示帧率。 |

## 校验、源码和反馈

- **校验下载**。在下载目录用 PowerShell 运行 `Get-FileHash ./larp-launcher-zh-v0.29.0-win-x64.zip -Algorithm SHA256`，再与该版本的 `SHA256SUMS.txt` 比对。
- **源码与构建**。参阅 [v0.29.0 源码和构建说明](https://github.com/Carrylin104/larp-launcher/blob/v0.29.0/BUILD-AND-TEST.txt)、[更新日志](https://github.com/Carrylin104/larp-launcher/blob/v0.29.0/launcher-zh/CHANGELOG.md) 和 [许可证](LICENSE)。
- **问题反馈：** 到 [Issues](https://github.com/Carrylin104/larp-launcher/issues) 留下启动器版本、Larp 运行库版本、Windows 版本、显卡、复现步骤和相关日志片段。请先遮住个人路径、用户名和其他私密信息，不要上传游戏文件或存档。
