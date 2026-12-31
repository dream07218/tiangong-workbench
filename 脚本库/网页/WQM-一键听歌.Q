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
MacroID=6383d7d9-b6d1-442c-8f2b-5866d3b2c721
Description=WQM-一键听歌（旧版网页插件）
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
WQM-一键听歌（旧版网页插件） · 天工工作台原创示例脚本（MIT）

[Script]
// 旧版网页插件示例：打开音乐搜索页，输入歌名并点击搜索
UserVar diange="轻音乐" "输入歌名"
Delay 200
Call Plugin.Web.Bind("wqm.exe")
Call Plugin.Web.Go("https://music.163.com/")
Delay 500
Call Plugin.Web.HtmlInput(diange, "id:ww")
Delay 500
Call Plugin.Web.HtmlClick("tag:INPUT&value:搜索")
Delay 1500