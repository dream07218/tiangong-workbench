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

**[下载 天工工作台 v4.0.0 安装包](https://github.com/dream07218/tiangong-workbench/releases/download/v4.0.0/TianGong-Workbench-v4.0.0-Setup.exe)**（约 405 KB，SHA256 与更新说明见 [Releases](https://github.com/dream07218/tiangong-workbench/releases)，每次发布同时附带 `SHA256SUMS.txt` 校验文件）

- **系统要求**：Windows 10 / 11 64 位，.NET Framework 4.x（系统自带）。
- 双击安装，自选空文件夹；默认安装到 `%LOCALAPPDATA%\Programs\TianGong`，安装与卸载都**无需管理员权限**。
- 自动创建开始菜单快捷方式，可选创建桌面快捷方式；完成后可选立即启动。安装器支持高 DPI、键盘操作（Tab / Enter / Esc）与实时路径校验。
- 安装包已内置主程序、脚本库与使用说明。**升级**时再次运行安装包选择原目录即可：未修改的内置脚本随版本更新，用户修改或新增的脚本自动保留；勾选「覆盖已有内置脚本（修复安装）」可恢复被改坏的内置脚本。
- **卸载**：Windows「设置 → 应用 → 已安装的应用 → 天工工作台」，或运行 `%LOCALAPPDATA%\TianGong\uninstall.exe`。卸载只删除安装清单登记且未被修改的文件，用户新增或修改的脚本会保留；安装前已存在的同名桌面快捷方式会被备份并在卸载时恢复。
- **静默命令行**（供脚本调用）：
  - `Setup.exe --silent-install <目录> [--no-desktop] [--repair]`
  - `uninstall.exe --silent-uninstall <目录>`
  - 返回码：`0` 成功、`1` 失败、`2` 参数错误；日志位于 `%TEMP%\TianGongSetup.log`。
- 安装包与主程序目前**未使用商业代码签名证书**，首次运行可能弹出 SmartScreen 提示；请先核对 Release 页面公布的 SHA256，再选择「仍要运行」。

## 直接运行

下载仓库根目录的 `天工工作台.exe` 即可运行（普通权限启动，不触发 UAC；操控管理员窗口时才需要以管理员身份运行）；相同目录需保留 `脚本库\`。程序版本号 4.0.0.0，文件属性包含产品名、公司、版权与版本信息。

配置保存在 `%APPDATA%\TianGong\config.ini`，运行日志写入 `%TEMP%\TianGong.log`。

| 界面定制 | 浅色主题 |
| --- | --- |
| ![界面定制](screenshots/dark-appearance.png) | ![浅色工具中心](screenshots/light-tools.png) |

![脚本库](screenshots/dark-library.png)

## 目录结构

```
├─ 天工工作台.exe         可直接运行的 v4.0 主程序（asInvoker + 版本资源）
├─ 源码/现代界面/         C# WPF 源码、图标、清单与 build.cmd
├─ installer/            安装器与卸载器源码（Installer.cs）、清单、载荷打包与构建脚本
├─ 脚本库/                Q 语言脚本（仓库内为 UTF-8 展示版）
├─ screenshots/           界面预览图
├─ tools/                 脚本编码转换工具
├─ .github/workflows/     自动构建并发布 Release（从源码编译、打包、计算 SHA256）
├─ 使用说明.md            完整使用说明（含安装、升级、卸载与静默命令行）
└─ README.md
```

## 从源码编译

环境：Windows 10 / 11，.NET Framework 4.x（系统自带 `csc.exe`）与 Python 3，无需 Visual Studio。

- 仅编译主程序：在 `源码\现代界面\` 下运行 `build.cmd`，会在仓库根目录生成 `天工工作台.exe`。
- 完整构建安装包：在仓库根目录执行 `pwsh installer\build-installer.ps1 -Version 4.0.0`，依次编译主程序与精简卸载器、把脚本转为 GBK 运行时编码并打入 `payload.zip`，最终在 `dist\` 生成 `TianGong-Workbench-v4.0.0-Setup.exe` 并打印 SHA256。
- 推送 `installer/`、主程序清单/版本信息、`使用说明.md` 或 `README.md` 的改动，或手动触发 `Release Installer` 工作流，都会在 GitHub Actions 中重新构建并把安装包、`SHA256SUMS.txt` 与更新说明发布到 `v4.0.0` Release。

> 脚本库说明：程序运行时按旧版 Q 格式（GBK + CRLF）读写 `.Q` 文件；仓库中的脚本转为 UTF-8 便于在线阅读。克隆后若需直接运行仓库内脚本，先在仓库根目录执行 `tools\convert-scripts-to-gbk.ps1` 转回 GBK（安装器构建脚本会自动处理载荷中的脚本编码）。

## 界面与素材

- 主题：夜穹鎏金（深空墨蓝 / 香槟金），支持浅色主题与自定义色号。
- 图标：[Lucide](https://lucide.dev/) 开源矢量图标（ISC License）。
- 字体：Noto Serif SC / 微软雅黑 UI / Cascadia Mono。

---

最新发布与校验值以 [Releases](https://github.com/dream07218/tiangong-workbench/releases) 页面为准。
