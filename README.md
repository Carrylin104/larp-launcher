# Larp 启动器 · v0.25.0-rc.4

Carrylin104 的简体中文／English Windows x64 社区启动器。这条分支适配 Larp v1.3.0 的 Windows NVIDIA 运行库，包含 GitHub 插件市场、运行库回退和重新排版的首页。

[下载 Windows x64 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0-rc.4/Larp-0.25.0-rc.4-for-1.3.0-win-x64.zip) · [发行说明与校验](https://github.com/Carrylin104/larp-launcher/releases/tag/v0.25.0-rc.4) · [下载源码 ZIP](https://github.com/Carrylin104/larp-launcher/releases/download/v0.25.0-rc.4/Larp-0.25.0-rc.4-for-1.3.0-source.zip)

## 安装启动器

1. 在 Windows x64 上完整解压发行 ZIP。
2. 将启动器 EXE 和三份 Larp.Home.*.ps1 放到已配置的 Larp 根目录，和 bin 文件夹同级。
3. 打开 Larp-Launcher-0.25.0-rc.4.exe。需要重新定位时，在侧栏选择本地游戏目录。

发行包包含启动器和配套脚本。Larp 运行库可从 [上游 Releases](https://github.com/larpcity/larp/releases) 获取。

## 从 GitHub 安装插件

在「Mod 中心 → 插件市场」粘贴 GitHub 公开仓库、发布页或附件链接，选择 Windows x64 的 DLL、ASI 或 ZIP。下载完成后可以查看即将安装的插件、配套文件和 SHA-256，再确认安装。

默认安装为关闭状态。勾选「安装后启用」即可随下次启动加载。同名插件和配置会保留。若 ZIP 还带有外部加载器，启动器会提示安装范围。

## 回退运行库

通过启动器更新 Larp 时，会保留更新前的运行库和本次替换的配套文件。退出游戏后，在首页或版本管理确认回退。回退后也可以切回刚才的版本。

## 说明、构建与许可

- [详细使用说明](README-1.3.0.txt)
- [构建和测试命令](BUILD-AND-TEST.txt)
- [测试结果](TEST-RESULTS.txt)
- [启动器源码](launcher-zh/)
- [GPL-3.0 许可证](LICENSE)
