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
MacroID=29db3b29-3f3e-414b-a326-ae2e0bcaeaf2
Description=网页定时刷新（F5）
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
网页定时刷新（F5） · 天工工作台原创示例脚本（MIT）

[Script]
// 定时向当前窗口发送 F5 刷新页面，适合监控页或数据看板
UserVar Jiange=60 "刷新间隔（秒）"
Rem 循环
KeyPress 116, 1
Delay Jiange * 1000
Goto 循环