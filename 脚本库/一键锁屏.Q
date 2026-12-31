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
MacroID=5125e8b4-8690-48f0-81c6-f237b9e63689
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
一键锁屏 · 天工工作台原创示例脚本（MIT）

[Script]
// 立即锁定当前 Windows 会话（等同于 Win+L）
Dim Obj
Set Obj = CreateObject("WScript.Shell")
Obj.Run "rundll32.exe user32.dll,LockWorkStation"