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
MacroID=e0e5e76f-f294-41e8-af24-6af897edc9ef
Description=连点器Pro（左键/右键可切换）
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
连点器Pro（左键/右键可切换） · 天工工作台原创示例脚本（MIT）

[Script]
// 可切换鼠标左键或右键的连点器，间隔建议不小于 20 毫秒
UserVar Jian=DropList{"鼠标左键":0|"鼠标右键":1}=0 "点击类型"
UserVar Jiange=50 "两次点击的时间间隔（毫秒）"
Rem 循环
If Jian=0 Then
    LeftClick 1
Else
    RightClick 1
End If
Delay Jiange
Goto 循环