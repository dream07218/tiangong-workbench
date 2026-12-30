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
MacroID=12b6f7f5-5969-497d-9ffa-a442e08fac13
Description=一键锁屏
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
===日常应用===.
【功能说明】.
按下热键立刻锁定电脑屏幕（离开座位时保护隐私）.
【使用说明】.
1、按 F10 立即锁屏（等同于 Win+L）.
2、本脚本执行一次就结束，不需要中止键.

[Script]
Dim Obj
Set Obj = CreateObject("WScript.Shell")
Obj.Run "rundll32.exe user32.dll,LockWorkStation"
