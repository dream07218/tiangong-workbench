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
MacroID=01775cec-2e88-4f81-a4d8-7193450ed70b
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
===通用脚本===.
【功能说明】.
鼠标连点器，可在脚本属性里切换“鼠标左键 / 鼠标右键”，可调点击频率.
【使用说明】.
1、在脚本列表里右键点本脚本→“脚本属性”，选择点击类型并设置间隔.
2、按 F10 启动，按 F12 停止.
3、间隔建议不小于 20 毫秒，太小会卡顿或点不动.

[Script]
//======== 可调参数（右键脚本→脚本属性 里修改） ========
UserVar Jian=DropList{"鼠标左键":0|"鼠标右键":1}=0 "点击类型"
UserVar Jiange=50 "两次点击的时间间隔（毫秒）"
//======================================================
Rem 循环
If Jian=0 Then
    LeftClick 1
Else
    RightClick 1
End If
Delay Jiange
Goto 循环
