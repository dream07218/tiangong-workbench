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
MacroID=538da1ec-9415-47b8-ba23-4fd31dc2576c
Description=鼠标左键连点器（可调频率）
Enable=1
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
鼠标左键连点器（可调频率） · 天工工作台原创示例脚本（MIT）

[Script]
// 默认每 20 毫秒点击一次鼠标左键，可在脚本属性里调整间隔
UserVar Yanshi=20 "两次点击的间隔（毫秒）"
LeftClick 1
Delay Yanshi