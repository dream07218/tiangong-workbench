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
MacroID=b40483e4-fa76-4695-a71c-e397198f82a1
Description=喝水休息提醒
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
喝水休息提醒 · 天工工作台原创示例脚本（MIT）

[Script]
// 每隔一段时间弹窗提醒喝水并远眺放松
UserVar Jiange=45 "提醒间隔（分钟）"
Rem 循环
For Jiange
    Delay 60000
Next
MessageBox "该喝水啦，起身活动一下，顺便看看远处放松眼睛。"
Delay 10000
Goto 循环