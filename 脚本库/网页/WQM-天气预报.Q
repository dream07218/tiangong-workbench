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
MacroID=440d7f56-3e8d-4cc2-a9db-4b6900c43713
Description=WQM-天气预报（旧版网页插件）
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
WQM-天气预报（旧版网页插件） · 天工工作台原创示例脚本（MIT）

[Script]
// 旧版网页插件示例：打开天气页面并查询城市天气
UserVar city="北京" "请输入城市名"
Call Plugin.Web.Bind("wqm.exe")
Call Plugin.Web.Tips("请等待页面加载完成")
Call Plugin.Web.Go("https://weather.com/")
Delay 500
Call Plugin.Web.HtmlInput(city, "name:city")
Delay 500
Call Plugin.Web.HtmlClick("tag:input&type:submit")
EndScript