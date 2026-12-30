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
MacroID=07eb993d-149f-437e-a655-7ce94e517032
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
===通用脚本===.
【功能说明】.
以固定间隔连续按同一个按键，适合游戏挂机、按住式操作时省手指.
【使用说明】.
1、在脚本属性里选择要连按的键（空格/回车/F/E/Q/R）和间隔.
2、按 F10 启动，按 F12 停止.
3、默认间隔 100 毫秒，即每秒约 10 次.

[Script]
//======== 可调参数（右键脚本→脚本属性 里修改） ========
UserVar An=DropList{"空格":0|"回车":1|"F 键":2|"E 键":3|"Q 键":4|"R 键":5}=0 "要连按的按键"
UserVar Jiange=100 "连按间隔（毫秒）"
//======================================================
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
