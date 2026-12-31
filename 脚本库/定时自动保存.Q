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
MacroID=ebceb64d-3840-4a4b-9360-0c62434dda92
Description=定时自动保存（保存提醒）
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
定时自动保存（保存提醒） · 天工工作台原创示例脚本（MIT）

[Script]
// 每 15 分钟提醒一次按 Ctrl+S 保存当前文档，避免忙碌时忘记保存
UserVar Jiange=15 "提醒间隔（分钟）"
Rem 循环
For Jiange
    Delay 60000
Next
MessageBox "已经过 " & Jiange & " 分钟，记得按 Ctrl+S 保存当前文档。"
Delay 3000
Goto 循环