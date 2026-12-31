[General]
SyntaxVersion=2
BeginHotkey=121
BeginHotkeyMod=0
PauseHotkey=0
PauseHotkeyMod=0
StopHotkey=123
StopHotkeyMod=0
RunOnce=1
EnableWindow=
MacroID=d773c29e-ea28-4fd3-ab2e-83f98a88bd94
Description=WQM-一键百度搜索（旧版网页插件）
Enable=0
AutoRun=0
[Repeat]
Type=0
Number=1
[SetupUI]
Type=2
QUI=
[Relative]
SetupOCXFile=
[Comment]
WQM-一键百度搜索（旧版网页插件） · 天工工作台原创示例脚本（MIT）

[Script]
// 旧版网页插件示例：打开百度并搜索指定关键词
UserVar txt="天工工作台" "搜索内容"
Call Plugin.Web.Bind("wqm.exe")
Call Plugin.Web.Go("https://www.baidu.com/")
Call Plugin.Web.HtmlInput(txt, "tag:input&name:wd")
Call Plugin.Web.HtmlClick("tag:input&id:su")