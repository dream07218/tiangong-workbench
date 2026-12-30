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
MacroID=e3a11350d48a46119343cb3b1a8be4ba
Description=喝水休息提醒（自定义间隔与提醒语）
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
===健康作息===.
【功能说明】.
每隔一段时间弹出一次提醒，提示喝水、起身活动、远眺放松，适合久坐写代码、复习、上网课。.
【使用说明】.
1、按 F10 启动，按 F12 停止；启动后先等待一个完整间隔，再弹出第一次提醒；.
2、参数可调提醒间隔（分钟，默认 45）、提醒内容和弹窗自动关闭秒数；.
3、可把间隔临时改成 1 分钟测试效果；弹窗弹出后会显示 10 秒自动关闭。.

[Script]
//======== 可调参数 ========
UserVar JianGe=45 "提醒间隔（分钟），默认 45"
UserVar NeiRong="该喝水啦！起身活动一下肩颈和眼睛。" "提醒内容"
UserVar TingLiu=10 "弹窗停留秒数（到时间自动关闭）"
//==========================
If JianGe < 1 Then
    JianGe = 1
End If
If TingLiu < 1 Then
    TingLiu = 1
End If
DengDai = JianGe * 60000
set Obj = createobject("WScript.Shell")
Rem TiXing
Delay DengDai
Obj.Popup NeiRong, TingLiu, "喝水 · 休息提醒", 64
Goto TiXing
