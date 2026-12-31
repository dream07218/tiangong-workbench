[General]
SyntaxVersion=2
BeginHotkey=120
BeginHotkeyMod=0
PauseHotkey=0
PauseHotkeyMod=0
StopHotkey=123
StopHotkeyMod=0
RunOnce=1
EnableWindow=
MacroID=2c1d1164-9c18-4ff4-a6a2-f857d681b5ef
Description=自动喊话
Enable=0
AutoRun=0
[Repeat]
Type=1
Number=1015
[SetupUI]
Type=2
QUI=
[Relative]
SetupOCXFile=
[Comment]
自动喊话 · 天工工作台原创示例脚本（MIT）

[Script]
// 循环发送多句预设内容，适合游戏内或聊天窗口的固定喊话
UserVar MoShi=DropList{"普通模式":0|"超级模拟":1|"硬件模拟":2}=0 "设置模拟方式"
UserVar str1="这是自动喊的第1句话" "要自动喊的第1句话"
UserVar str2="这是自动喊的第2句话" "要自动喊的第2句话"
UserVar str3="这是自动喊的第3句话" "要自动喊的第3句话"
UserVar str4="这是自动喊的第4句话" "要自动喊的第4句话"
UserVar str5="这是自动喊的第5句话" "要自动喊的第5句话"
UserVar Yanshi=3000 "两句喊话之间的等待时间，1 秒是 1000"
If MoShi=0 Then
    SetSimMode 0
ElseIf MoShi=1 Then
    SetSimMode 2
ElseIf MoShi=2 Then
    SetSimMode 1
End If
Delay 500
Rem go
SayString str1
KeyPress 13,1
Delay Yanshi
SayString str2
KeyPress 13,1
Delay Yanshi
SayString str3
KeyPress 13,1
Delay Yanshi
SayString str4
KeyPress 13,1
Delay Yanshi
SayString str5
KeyPress 13,1
Delay Yanshi
For 30
    Delay 1000
Next
Goto go