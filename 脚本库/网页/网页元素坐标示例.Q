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
MacroID=8d5bf0c4-d7a1-4284-8b95-8efa2fc2478a
Description=网页元素坐标示例（旧版 WQM 插件）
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
网页元素坐标示例（旧版 WQM 插件） · 天工工作台原创示例脚本（MIT）

[Script]
// 旧版网页插件示例：绑定 WQM 后获取页面元素位置；新版引擎会提示网页插件未移植
PID = Plugin.Web.Bind("wqm.exe")
Call Plugin.Web.Go("https://www.baidu.com/")
XY = Plugin.Web.HtmlGet("offset", "id:su")
ZB = InStr(XY, "|")
X = CLng(Left(XY, ZB - 1))
Y = CLng(Right(XY, Len(XY) - ZB))
MessageBox "按钮左上角坐标为：" & X & "," & Y