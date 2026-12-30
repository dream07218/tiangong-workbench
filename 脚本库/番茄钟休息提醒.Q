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
MacroID=1d604fb4-9850-4a15-acb4-9514e07005d0
Description=番茄钟休息提醒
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
===日常应用===.
【功能说明】.
定时弹出提醒框，提醒你离开屏幕活动一下，适合学习、写代码、刷题时久坐提醒.
【使用说明】.
1、按 F10 启动，按 F12 停止.
2、默认每 45 分钟提醒一次，脚本属性里可改分钟数.
3、弹出提醒框后点“确定”，自动进入下一轮计时.

[Script]
//======== 可调参数（右键脚本→脚本属性 里修改） ========
UserVar Fenzhong=45 "多少分钟提醒一次"
//======================================================
Rem 开始
For Fenzhong
    Delay 60000
Next
MessageBox "已经过去 " & Fenzhong & " 分钟啦！起来活动活动，放松肩颈、看看远处、喝口水吧。"
Goto 开始
