# 天工 · 自动化工作台

> TIANGONG · AUTOMATION SUITE — 现代 Windows 桌面自动化套件（WPF / .NET Framework 4）

天工工作台是一套面向日常办公与桌面操作的自动化工具箱：内置 **10 个原生工具**、**Q 语言解释器**、**22 个开箱脚本** 与 **可视化界面定制**，采用深空墨蓝 + 香槟金的「夜穹鎏金」视觉体系。

![深色工具中心](screenshots/dark-tools.png)

## 功能一览

- **10 个原生工具**：连点器 Pro、自动翻页阅读器、键盘连发器、防休眠助手、番茄钟休息提醒、一键锁屏、宏录制器、屏幕取色器、鼠标防挂机、屏幕标尺。
- **Q 语言解释器**：直接运行 `脚本库\*.Q`，支持 UserVar、If/ElseIf、For/Do/While、Sub/Function、键鼠/窗口/剪贴板/文件等常用指令，自带 22 个顶层脚本。
- **界面定制**：深色 / 浅色主题，8 套强调色，星砂 / 经纬 / 流光 / 无底纹，品牌名称与副标，侧栏宽度 176–280 px，全部实时预览并持久化。
- **全局热键**：`F8` 启停当前原生工具，`F9` 停止全部，`F12` 停止当前 Q 脚本。

## 下载安装包（推荐）

**[下载 天工工作台 v4.0.0 安装包](https://github.com/dream07218/tiangong-workbench/releases/download/v4.0.0/TianGong-Workbench-v4.0.0-Setup.exe)**（约 285 KB，见 [Releases](https://github.com/dream07218/tiangong-workbench/releases)）

- 双击安装，可自选安装目录；默认 `%LOCALAPPDATA%\Programs\TianGong`，无需管理员权限。
- 自动创建桌面与开始菜单快捷方式，可选安装完成后立即启动。
- 安装包已内置主程序、脚本库与使用说明，可随时通过 Windows「应用和功能」或安装目录下的 `uninstall.exe` 卸载。

## 直接运行

下载仓库根目录的 `天工工作台.exe` 即可运行（清单要求管理员权限，用于全局热键与键鼠模拟）；相同目录需保留 `脚本库\`。

配置保存在 `%APPDATA%\TianGong\config.ini`，运行日志写入 `%TEMP%\TianGong.log`。

| 界面定制 | 浅色主题 |
| --- | --- |
| ![界面定制](screenshots/dark-appearance.png) | ![浅色工具中心](screenshots/light-tools.png) |

![脚本库](screenshots/dark-library.png)

## 目录结构

```
├─ 天工工作台.exe         可直接运行的 v4.0 主程序
├─ 源码/现代界面/         C# WPF 源码、图标、清单与 build.cmd
├─ 脚本库/                Q 语言脚本（仓库内为 UTF-8 展示版）
├─ screenshots/           界面预览图
├─ tools/                 脚本编码转换工具
├─ 使用说明.md            完整使用说明
└─ README.md
```

## 从源码编译

环境：Windows 10 / 11，.NET Framework 4.x（系统自带 `csc.exe`），无需 Visual Studio。

在 `源码\现代界面\` 下运行 `build.cmd`，会在仓库根目录生成 `天工工作台.exe`。

> 脚本库说明：程序运行时按旧版 Q 格式（GBK + CRLF）读写 `.Q` 文件；仓库中的脚本转为 UTF-8 便于在线阅读。克隆后若需直接运行仓库内脚本，先在仓库根目录执行 `tools\convert-scripts-to-gbk.ps1` 转回 GBK。

## 界面与素材

- 主题：夜穹鎏金（深空墨蓝 / 香槟金），支持浅色主题与自定义色号。
- 图标：[Lucide](https://lucide.dev/) 开源矢量图标（ISC License）。
- 字体：Noto Serif SC / 微软雅黑 UI / Cascadia Mono。
