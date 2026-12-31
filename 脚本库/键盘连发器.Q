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
MacroID=8c423cd2-8506-48af-92b8-db6a61ae4a9c
Description=键盘连发器（按键连按）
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
键盘连发器（按键连按） · 天工工作台原创示例脚本（MIT）

[Script]
// 以固定间隔连续发送同一个按键，适合挂机或长按操作
UserVar An=DropList{"空格":0|"回车":1|"F 键":2|"E 键":3|"Q 键":4|"R 键":5}=0 "要连按的按键"
UserVar Jiange=100 "连按间隔（毫秒）"
Rem 循环
If An=0 Then
    KeyPress 32, 1
ElseIf An=1 Then
    KeyPress 13, 1
ElseIf An=2 Then
    KeyPress 70, 1
ElseIf An=3 Then
    KeyPress 69, 1
ElseIf An=4 Then
    KeyPress 81, 1
Else
    KeyPress 82, 1
End If
Delay Jiange
Goto 循环