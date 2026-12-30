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
MacroID=d4bd963e-a70f-4766-9e14-7ed769816432
Description=我的脚本1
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

[Script]
//========设置区域========
Dim x1,y1,x2,y2
x1 = 1155 : y1 = 302  //第一个点击坐标，自行修改
x2 = 1239 : y2 = 305  //第二个点击坐标，自行修改
//========================

Rem 循环
MoveTo x1, y1
LeftClick 1
Delay 42000   //等待20秒

MoveTo x2, y2
LeftClick 1
Delay 500    //等待1秒

//如果不需要无限循环，删掉下面一行
Goto 循环
