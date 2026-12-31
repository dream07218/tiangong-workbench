[General]
SyntaxVersion=2
BeginHotkey=121
BeginHotkeyMod=0
PauseHotkey=0
PauseHotkeyMod=0
StopHotkey=123
StopHotkeyMod=0
RunOnce=0
EnableWindow=
MacroID=a38a6ec7-da8e-49d8-a2d6-83456c7161d2
Description=我的脚本1（循环点击示例）
Enable=0
AutoRun=0
[Repeat]
Type=1
Number=1
[SetupUI]
Type=2
QUI=
[Relative]
SetupOCXFile=
[Comment]
我的脚本1（循环点击示例） · 天工工作台原创示例脚本（MIT）

[Script]
// 在两个坐标之间循环点击，适合固定界面上的重复确认操作
Rem 循环
MoveTo 1155, 302
LeftClick 1
Delay 42000
MoveTo 1239, 305
LeftClick 1
Delay 500
Goto 循环