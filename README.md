# 天工 · 自动化工作台

> TIANGONG · AUTOMATION SUITE — 现代 Windows 桌面自动化套件（WPF / .NET Framework 4）

天工工作台是一套面向日常办公与桌面操作的自动化工具箱：内置 **10 个原生工具**、**Q 语言解释器**、**27 个开箱脚本** 与 **可视化界面定制**，采用深空墨蓝 + 香槟金的「夜穹鎏金」视觉体系。

**当前基线：v4.1.9 · 27 个 `.Q`（22 个顶层 + `网页\` 4 个 + `自动备份\` 1 个）+ 10 个 `.bak` · 主程序自测 87 项 · 安装器端到端测试 87 项**

![深色工具中心](screenshots/dark-tools.png)

## 功能一览

- **10 个原生工具**：连点器 Pro、自动翻页阅读器、键盘连发器、防休眠助手、番茄钟休息提醒、一键锁屏、宏录制器、屏幕取色器、鼠标防挂机、屏幕标尺。
- **宏录制器**：录制键盘、鼠标左/右键与中键、垂直滚轮及操作间隔，自动生成可编辑的 Q 脚本（不录制鼠标移动与水平滚轮）。
- **Q 语言解释器**：递归扫描并运行脚本库中的 `*.Q`（含子目录，自动跳过 `_回收站`），支持 UserVar、If/ElseIf、单行 If（含 Else、冒号多条语句、嵌套单行 If 及内外层 Else 正确配对、带参 COM 属性赋值）、For/Do/While、Sub/Function（条件分支里的 `Dim` 也预声明为局部变量）、键鼠/剪贴板/文件/窗口等常用指令：`Plugin.File`（或 `FileRead`/`FileWrite`/`FileAppend`/`FileExists`/`FileDelete`/`FileMakeDir`）读写文本文件（相对路径按脚本所在目录解析，自动识别 UTF-8/GBK，单文件读取上限 16 MB，读取中途停止按手动停止处理而不是运行出错），`Plugin.Window` 查找、激活、移动或关闭当前桌面顶层窗口（旧版浏览器插件 `Plugin.Web` 仍未移植，运行会明确提示），`CreateObject` 创建的 COM 对象同时支持方法调用、属性读写、子对象链式访问与带参数索引属性（并在每条语句执行后释放不再被引用对象），`MouseWheel` 支持垂直滚轮；输入注入按完整扩展键表（含右 Ctrl/Alt、NumLock、小键盘除号、Win 键等）发送，被系统或更高权限窗口拦截、或只部分成功时会先补发未注入的抬起事件再报错并提示 Win32 错误码，避免卡键。`Plugin.File`/`Plugin.Window` 脚本运行前会弹出风险确认。内置 27 个原创示例脚本（22 个顶层 `.Q`、`网页\` 4 个 `.Q`、`自动备份\` 1 个 `.Q`）与 10 个 `.bak` 备份示例，自测 87 项；脚本库全部为项目原创内容，按 MIT 授权。
- **界面定制**：深色 / 浅色主题，8 套强调色，星砂 / 经纬 / 流光 / 无底纹，品牌名称与副标，侧栏宽度 176–280 px，全部实时预览并持久化。
- **权限与更新**：设置页显示运行权限并可一键以管理员身份重启；可手动检查 GitHub 最新版本；自动更新检查默认开启（每 24 小时最多一次、仅请求本仓库 Releases 地址），可在设置页关闭，有新版本时只提示、不自动下载安装。
- **全局热键**：`F8` 启停当前原生工具（Q 脚本运行期间仅停止该脚本），`F9` 停止全部，`F12` 停止当前 Q 脚本。

## 下载安装包（推荐）

**[下载 天工工作台 v4.1.9 安装包](https://github.com/dream07218/tiangong-workbench/releases/download/v4.1.9/TianGong-Workbench-v4.1.9-Setup.exe)**（SHA256 与更新说明见 [Releases](https://github.com/dream07218/tiangong-workbench/releases)，每次发布同时附带 `SHA256SUMS.txt` 校验文件与 `winget` 清单包；历史版本仍保留在 Releases）

- **系统要求**：Windows 10（1903+）/ 11 64 位，.NET Framework 4.8（系统自带）。
- 双击安装，自选空文件夹；默认安装到 `%LOCALAPPDATA%\Programs\TianGong`，安装与卸载都**无需管理员权限**。
- 管理员可用 `Setup.exe --all-users` 安装到 `%ProgramFiles%\TianGong`（供所有账户使用）。全用户安装共享的程序目录不存放用户脚本：程序会为每个账户自动把脚本库定位到 `%LOCALAPPDATA%\TianGong\脚本库`；首次启动从内置模板复制，之后启动时若模板更新且该副本仍未被用户改动则自动更新，用户修改或删除过的模板不再覆盖（用 `.tg-seeded.tsv` 记录播种哈希）。新建、录制、保存都写入该用户目录，避免跨账户泄露与写入失败。全用户服务目录 ACL 仅允许 Administrators / SYSTEM 写入，普通用户只有读取和执行权限。
- 自动创建开始菜单快捷方式，可选创建桌面快捷方式；完成后可选立即启动。安装器支持高 DPI（按鼠标所在显示器 DPI 与屏幕工作区等比缩放，多屏窗口 DPI 变化时重算并夹回工作区）、高对比度模式（运行期间切换系统高对比度会即时重建向导配色，保留已填路径、选项与焦点；忙碌时延后到当前步骤结束应用）与键盘操作（Tab / Enter / Esc）。安装器带单实例锁（另一个安装/卸载程序运行时拒绝并发操作；管理员全用户模式使用 `Global\` 锁避免跨账户并发），并在解包前预检目标盘与服务目录工作区剩余空间（空间不足直接提示，不落盘）。
- 安装包已内置主程序、脚本库与使用说明。**升级**时再次运行安装包选择原目录即可：未修改的内置脚本随版本更新，用户修改或新增的脚本自动保留；勾选「覆盖已有内置脚本（修复安装）」可恢复被改坏的内置脚本。换到新目录安装时会自动迁移旧目录中用户新增或修改过的脚本，清理旧目录的官方程序/清单（保留旧目录用户文件），不创建桌面快捷方式时移除旧快捷方式并恢复用户原有快捷方式。
- **修复**：Windows「设置 → 应用 → 已安装的应用 → 天工工作台 → 修改」，或运行 `Setup.exe --repair-ui "<安装目录>"`。
- **卸载**：Windows「设置 → 应用 → 已安装的应用 → 天工工作台」或运行 `%LOCALAPPDATA%\TianGong\uninstall.exe`（全用户安装运行 `%ProgramData%\TianGong\uninstall.exe`，非管理员会自动请求 UAC 提权）。卸载前先对安装目录做整树重解析点预检，发现任意 junction/symlink 直接拒绝并保持现场原样；安装清单采用严格解析（非法/重复/截断行直接报错，不再静默跳过），只删除当前作用域注册表中 `InstallLocation` 与安装目录匹配的卸载项、安装清单登记且未被修改的文件，用户新增或修改的脚本会保留；安装前已存在的同名桌面快捷方式会被备份并在卸载时恢复；随后延迟清理助手副本、修复入口与程序日志。
- **崩溃恢复**：暂存与回滚备份放在服务目录的 `work\` 子目录（不再依赖当前账户的 `%TEMP%`，跨管理员账户也能恢复，普通用户无写权限；服务目录及其整棵目录树的所有者可信校验接受任意属于本机 Administrators 组的管理员账户，包括内置 Administrator、关闭 UAC 或其他管理员创建的旧目录，并在重建 ACL 前拒绝树中低权限用户自有的子项与重解析点）。安装中断或断电后，下次真正执行安装/修复/卸载时安装器会按 `pending-install.txt` 自动还原被替换的文件、注册表、快捷方式及其原始用户备份、辅助程序副本和本次新建的空目录，并清理暂存区与空工作区；`--help`、未知参数与无效修复入口不会触发恢复副作用。安装器先持久记录新建文件/目录/根目录与改动清单、再写入对应内容，所有备份正文、恢复文件、辅助标记、清单与注册表快照统一走“唯一临时文件 + `Flush(true)` + 原子替换”；快捷方式本体及其侧边备份在写恢复日志之前完成快照，失败时不会误删安装前已有的快捷方式。恢复成功时严格按“先提交删除恢复日志、再清理备份”的顺序执行，避免两步之间断电留下日志存在而备份缺失的永久卡死状态；卸载注册表快照与辅助备份标记采用严格校验（缺少/非法 SHA256、未知/非法行一律失败），且注册表快照先完整校验再改动现有卸载项。安装/升级/卸载都拒绝经过 junction/symlink 的路径，卸载前做整树预检；回滚或恢复任一项失败（包括非法的回滚记录或新建安装根目录回滚后仍非空）不会吞错，会保留 `pending-install.txt` 与备份目录供下次重试，且在恢复完成前卸载会被明确拒绝。恢复日志只接受服务目录 `work\` 下 `backup-` / `stage-` 前缀的直接子目录（非重解析点）；仅旧版安装器遗留在 `%TEMP%` 的 `TianGongBackup-*` 日志按兼容策略忽略并删除，其余损坏/路径无效的日志或 `work\` 下备份缺失、被替换成文件/重解析点一律 fail-closed 保留日志与现场并拒绝继续。
- **静默命令行**（供脚本调用；参数顺序无关，未知/缺值/互斥参数返回 `2` 并打印帮助）：
  - `Setup.exe --silent-install <目录> [--no-desktop] [--repair] [--all-users] [--hc]`
  - `Setup.exe --repair-ui <目录> [--all-users] [--hc]`
  - `Setup.exe --help`（列出全部参数与退出码）
  - `uninstall.exe --silent-uninstall <目录>`
  - 返回码：`0` 成功、`1` 失败、`2` 参数错误；日志位于 `%LOCALAPPDATA%\TianGong\logs\setup.log`（超过 256 KB 自动轮转）。
- **版本更新**：设置页「版本更新」可手动检查最新 Release；「启动时自动检查更新」默认开启（每 24 小时最多一次，可在设置页取消勾选），只提示不自动下载安装；需要回退时可从 Releases 页面手动下载历史版本覆盖安装。更新检查只访问 `https://github.com/dream07218/tiangong-workbench/releases/` 白名单地址。
- 安装包默认**未使用商业代码签名证书**，首次运行可能弹出 SmartScreen 提示；请先核对 Release 页面公布的 SHA256。仓库预备了 `TG_CERT_PFX_BASE64` / `TG_CERT_PFX_PASSWORD` Secrets 与 `signtool` 自动签名钩子，配置受信任证书后自动签名（不会生成或使用自签证书冒充可信签名）。

## 直接运行

下载仓库根目录的 `天工工作台.exe` 即可运行（普通权限启动，不触发 UAC；设置页可一键以管理员身份重启来操控管理员窗口）；相同目录需保留 `脚本库\`。程序版本号 4.1.9.0，文件属性包含产品名、公司、版权与版本信息。

配置保存在 `%APPDATA%\TianGong\config.ini`（原子保存并保留 `.bak`，非法值自动钳制、损坏时回退备份并提示）；运行日志写入 `%LOCALAPPDATA%\TianGong\logs\app.log`（超过 256 KB 轮转为 `app.log.1`，单条最长 1200 字符；`TracePrint` 日志脱敏不记录完整文本）。

| 界面定制 | 浅色主题 |
| --- | --- |
| ![界面定制](screenshots/dark-appearance.png) | ![浅色工具中心](screenshots/light-tools.png) |

![脚本库](screenshots/dark-library.png)

| 设置（含运行权限 / 版本更新卡片） | 脚本编辑器 |
| --- | --- |
| ![设置](screenshots/dark-settings.png) | ![脚本编辑器](screenshots/dark-editor.png) |

## 目录结构

```
├─ 天工工作台.exe         可直接运行的 v4.1.9 主程序（asInvoker + 版本资源，由确定性构建生成）
├─ VERSION                单一版本源（4.1.9），发布工作流强制校验
├─ CHANGELOG.md           变更日志
├─ release-notes/         各版本发布说明（v4.1.9.md 为当前 Release 正文模板）
├─ LICENSE                MIT 许可证（覆盖程序与脚本库）
├─ THIRD-PARTY-NOTICES.txt 第三方许可（Lucide ISC、构建期 Roslyn、字体与原创脚本库声明）
├─ 源码/现代界面/         C# WPF 源码、图标、清单与 build.cmd / build-app.ps1
├─ installer/             安装器/卸载器源码、构建脚本、Roslyn 与参考程序集获取脚本、端到端测试、payload 打包与 winget 清单脚本
├─ 脚本库/                Q 语言脚本（仓库内 UTF-8 展示版，检出自动转 GBK）
├─ screenshots/           界面预览图
├─ tools/                 脚本编码转换、隐私脱敏扫描（check-privacy.ps1）与文档/版本/计数门禁（check-docs.ps1）
├─ .github/workflows/     ci.yml（构建+自测+安装器 E2E）与 release.yml（不可变发布）
├─ 使用说明.md            完整使用说明（含安装、升级、修复、卸载、权限与更新）
└─ README.md
```

## 从源码编译

环境：Windows 10 / 11，.NET Framework 4.x（系统自带），PowerShell 7（PowerShell 5.1 亦可），Python 3，无需 Visual Studio。

- 仅编译主程序：在 `源码\现代界面\` 下运行 `build.cmd`（调用 `build-app.ps1`），会用固定版本 Roslyn 确定性编译并更新仓库根目录的 `天工工作台.exe`。
- 完整构建安装包：在仓库根目录执行 `pwsh installer\build-installer.ps1`，自动读取 `VERSION`、下载并校验 Roslyn 3.11.0 与 .NET Framework 4.8 参考程序集 1.0.3（分别支持 `-SourceZip` / `-RefSourceZip` 离线指定），使用 `/noconfig /nostdlib+` 与固定引用程序集编译主程序、卸载助手与安装器，不读取本机 GAC 或 `csc.rsp`，把脚本统一为 GBK + CRLF 并打入确定性 `payload.zip`，最终在 `dist\` 生成 `TianGong-Workbench-v4.1.9-Setup.exe`、`SHA256SUMS.txt` 并打印 SHA256。正式构建不包含任何 `DEV_TOOLS` 测试入口；安装器同时嵌入 `installer/legacy-script-hashes.tsv`（由历史版本官方脚本模板哈希汇总而成），供无清单旧版目录升级与跨版本累积认领使用。
- 测试：先构建 `pwsh installer\build-installer.ps1 -DevTools -OutDir dist-e2e`，再运行 `pwsh installer\test-installer.ps1`（默认使用 `dist-e2e` 并校验其中确实包含测试入口；通过 `TIANGONG_TEST_ROOT` 沙盒隔离，不触碰真实桌面/注册表/开始菜单；覆盖图形向导构造与高对比度配色重建 smoke（含焦点恢复与完成态保留）、参数顺序无关与错误码/引号转义、服务目录 ACL、特殊路径安装、仅含空子目录的目标目录安装、故障注入回滚（含新建根目录/快捷方式原始备份还原）、磁盘空间预检（估算/目标盘拦截/低磁盘注入）、单实例锁、快捷方式冲突恢复、升级/修复、跨版本累积历史脚本哈希与无清单旧版目录升级、换目录脚本迁移与旧快捷方式恢复、错误参数不触发恢复、合法非法与损坏崩溃恢复（含新格式清单/哈希/快捷方式快照恢复、work 下备份缺失/文件占位 fail-closed、非法回滚记录与新建根目录非空 fail-closed、新建空目录清理与工作区回收）、严格清单与元数据校验（非法清单拒绝卸载、辅助标记缺哈希拒绝恢复、注册表快照先校验后改动）、升级载荷失败保留已有快捷方式、卸载整树 junction 预检拒绝、恢复失败保留日志/备份且拒绝卸载、根目录与脚本子目录 junction 写前预检拒绝、管理员所有者组判定与服务目录树所有者校验、卸载自清理，以及非管理员 `--all-users` 拒绝用例；安装器端到端测试当前本地非管理员环境 87 项通过，管理员全用户正向用例由管理员环境执行）。主程序自测：`天工工作台.exe --selftest <报告路径> 脚本库`（87 项）。
- 生成 winget 清单：`pwsh installer\make-winget-manifest.ps1 -ReleaseDate 2027-01-01`，动态填写 `ReleaseDate`、生成 `neutral` 架构清单并校验结构后调用 `winget validate`（部分 winget 1.30 预览版对多文件目录误报 incomplete 时自动改用等价单文件清单兜底），输出 `dist\TianGong-Workbench-v4.1.9-winget.zip`。
- 发布：推送 `VERSION`、`installer/`、源码、脚本库、使用说明、`release-notes/` 或 `tools/` 的改动到 `main`（或手动触发 `Release Installer`）。工作流全部 Actions 固定提交 SHA、checkout 不持久化凭据，拆分为只读 `build` 与最小 `contents: write` 的 `publish`（`release` 环境）；`build` 先执行隐私脱敏扫描与文档计数/版本门禁，再做版本一致性、确定性构建、核验仓库主程序哈希、二次构建比对、自测、DEV_TOOLS 构建与 E2E、正式包无后门扫描、再次执行文档计数门禁、winget 清单生成；`publish` 只在 tag 与 Release 都不存在时新建，或对指向当前提交的 tag-only 中断状态用 `--verify-tag` 补建，对草稿 Release、标签指向其他提交、资产/说明不一致直接失败，已存在 Release 仅只读复核，绝不覆盖资产或移动标签。新版本需提升 `VERSION`、同步文档基线并新增 `release-notes/vX.Y.Z.md`。
- 可选代码签名：配置仓库 Secrets `TG_CERT_PFX_BASE64`（PFX 的 Base64）与 `TG_CERT_PFX_PASSWORD`；工作流在一次性 runner 中导入证书并用 `signtool` 签名后清理。

> 脚本编码说明：Q 加载器与编码工具都会自动识别 UTF-8 / GBK；`.gitattributes` 让仓库内脚本保持 UTF-8 便于阅读，Windows 检出自动转 GBK + CRLF。安装器构建脚本同样会自动规范化为 GBK + CRLF，无需手动转码。

## 界面与素材

- 主题：夜穹鎏金（深空墨蓝 / 香槟金），支持浅色主题与自定义色号。
- 图标：[Lucide](https://lucide.dev/) 开源矢量图标（ISC License，许可全文见 `THIRD-PARTY-NOTICES.txt`）。
- 字体：Noto Serif SC / 微软雅黑 UI / Cascadia Mono（调用系统字体，不分发字体文件）。
- 界面语言：目前仅简体中文。
- 脚本库：`脚本库\` 中 27 个 `.Q` + 10 个 `.bak`，共 37 个示例文件均为本项目原创内容（MIT License），不含第三方教程或商业软件附带脚本。
