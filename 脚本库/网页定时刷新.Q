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
MacroID=733aadbfb3934b33b4cb8cccd6961147
Description=网页定时刷新（F5 / Ctrl+F5 / 回到顶部）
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
===效率工具===.
【功能说明】.
定时向当前前台窗口发送刷新按键，适合挂机看课程页面、监控公告、等待网页更新。.
【使用说明】.
1、先把要刷新的浏览器或窗口切到前台；.
2、按 F10 启动，按 F12 停止；启动后先等 2 秒再开始刷新；.
3、参数里可选刷新方式（普通 F5 / 强制 Ctrl+F5 / 刷新回顶部 / 回顶部再刷新）和刷新间隔秒数；.
4、请勿设置过短间隔或高频刷新，以免给网站造成压力或被限制访问。.

[Script]
//======== 可调参数 ========
UserVar FangShi=DropList{"普通刷新（F5）":0|"强制刷新（Ctrl+F5）":1|"刷新后回到顶部（F5 + Home）":2|"回到顶部再刷新（Home + F5）":3}=0 "刷新方式"
UserVar JianGe=30 "刷新间隔（秒），建议不小于 10"
//==========================
If JianGe < 5 Then
    JianGe = 5
End If
DengDai = JianGe * 1000
Delay 2000
Rem XunHuan
If FangShi=0 Then
    KeyPress 116, 1
ElseIf FangShi=1 Then
    KeyDown 17, 1
    Delay 30
    KeyPress 116, 1
    Delay 30
    KeyUp 17, 1
ElseIf FangShi=2 Then
    KeyPress 116, 1
    Delay 300
    KeyPress 36, 1
Else
    KeyPress 36, 1
    Delay 200
    KeyPress 116, 1
End If
Delay DengDai
Goto XunHuan
