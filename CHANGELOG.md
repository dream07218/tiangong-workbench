# 更新日志

本项目的发布版本记录。版本号以仓库根目录 `VERSION` 为准，每个版本的发布说明见 `release-notes/vX.Y.Z.md`。

## v4.1.1 — 2026-12-31

### 修复（逐项对应专家审查清单）

- 图形安装/卸载向导在按钮创建前设置 `AccessibleName` 导致空引用异常；新增 `--ui-smoke` 冒烟（DEV_TOOLS）。
- 全用户卸载在非管理员下层时通过 UAC 提权重启并等待退出码，快捷方式/注册表失败不再吞错。
- 安装事务回滚补齐注册表快照、快捷方式逐项恢复与崩溃恢复路径；新增故障注入 E2E 验证。
- 生产安装器移除 `TIANGONG_TEST_ROOT` 等测试入口（仅 `DEV_TOOLS` 编译保留），CI 做字节级后门扫描。
- 卸载自清理改为临时目录 helper 脚本 + 环境变量传参并校验目录，清理服务目录日志、应用日志、旧 `%TEMP%\TianGong.log` 与助手副本。
- 主程序日志迁至 `%LOCALAPPDATA%\TianGong\logs\app.log`（256 KB 轮转、单条截断）；`TracePrint` 日志脱敏；自动更新检查默认开启、24 小时间隔、Release 链接白名单、可在设置页关闭。
- 脚本库全部替换为项目原创 MIT 示例（27 个 `.Q` + 10 个 `.bak`），清理旧教程来源与旧品牌脚本名。
- 卸载只读当前作用域根键并校验 `InstallLocation`，不再无条件双删 HKCU/HKLM。
- 崩溃恢复 journal 路径校验（仅 `%TEMP%` 下指定前缀的直接子目录、非重解析点）；全用户服务目录收紧 ACL。
- 运行含 `RunApp` / `CreateObject` 的脚本前弹窗说明风险并确认；修复空主体无限循环无法被 F9 停止。
- 配置与脚本文件原子保存 + `.bak` 备份；配置非法值钳制、损坏自动回退并显示加载警告。
- F8/F9 与脚本 F1–F12 热键注册失败/冲突不再静默，启动或运行时给出提示。
- `winget` 清单动态 `ReleaseDate`、`neutral` 架构、清空重建、字段/制表符校验与 `winget validate`（1.30 多文件缺陷用等价单文件清单兜底）。
- `fetch-roslyn.ps1` 缓存 SHA256 校验与下载重试；安装器 E2E 扩展至空间/中文/特殊字符路径、故障回滚、升级/修复、崩溃恢复、卸载自清理、非管理员拒绝（DEV_TOOLS 专用开关，不依赖 `runas`）。

### 改进

- CI/发布工作流：Actions 固定提交 SHA、`persist-credentials: false`、`timeout-minutes`；发布拆分为只读 `build` 与 `contents: write` 的 `publish`（`release` 环境）。
- 发布网关：草稿 Release、标签指向不一致直接失败；已存在 Release 只读复核；tag-only 且指向当前提交用 `--verify-tag` 补建；发布后校验资产名/大小/GitHub `digest` 与发布说明占位符。
- `release-notes/v4.1.0.md` 更正 v4.0.0 被旧工作流覆盖的历史说明。
- 自测增至 37 项（新增配置回退/钳制、空循环停止、更新链接白名单、脚本风险提示）。

## v4.1.0 — 2026-12-30

### 新增

- 设置页「运行权限」卡片：显示普通/管理员状态，支持「以管理员身份重新启动」。
- 设置页「版本更新」卡片：手动检查 GitHub 最新 Release、比较版本、打开发布页；启动时后台静默检查并在有新版本时提示。
- 安装器/卸载器支持 `--all-users` 全用户安装模式（需管理员；Program Files + HKLM + 公共快捷方式 + ProgramData 服务目录）。
- 安装器支持 `--repair-ui <目录>`，并写入系统「已安装的应用」的 `ModifyPath` 修复入口。
- 安装事务日志与崩溃恢复：中断的安装会在下次启动安装器/卸载器时自动回滚。
- 可复现构建：Roslyn 3.11.0（SHA256 校验）+ `/deterministic+` + `/pathmap` + 确定性 ZIP；CI 二次构建比对。
- `CI` 工作流与沙盒化安装器端到端测试 `installer/test-installer.ps1`。
- winget 三段式清单生成脚本与发布附件。
- `LICENSE`（MIT）、`THIRD-PARTY-NOTICES.txt`、`.gitattributes`、`CHANGELOG.md`、`release-notes/`。

### 改进

- 发布流程改为不可变：不再覆盖 Release 资产、不移动标签、不自动提交主程序；已存在版本自动跳过。
- Q 脚本加载自动识别 UTF-8 / GBK，仓库内 UTF-8 脚本检出/下载后可直接运行。
- 安装日志改到 `%LOCALAPPDATA%\TianGong\logs\setup.log`，超过 256 KB 自动轮转。
- 安装器/卸载器支持 Windows 高对比度模式，补充辅助功能名称与说明。
- 构建脚本自动校验版本并统一脚本载荷为 GBK + CRLF。

### 修复

- 自测报告标题硬编码 `v4.0`，改为读取程序集版本。
- 自测报告版本与程序集版本、安装器版本保持同步（由工作流强制校验）。
- 文档中版本号、脚本数量口径与历史痕迹清理，更新界面截图。

## v4.0.0 — 2026-12-30

- 品牌与视觉升级为「天工工作台 / 夜穹鎏金」，接入 Lucide 矢量图标，重做字体体系。
- 安装器重写：隐藏安装清单、空间预检、失败回滚、独立卸载助手、快捷方式备份恢复、高 DPI 与静默命令行。
- GitHub Actions 从源码构建并发布安装包与 SHA256 校验文件。
