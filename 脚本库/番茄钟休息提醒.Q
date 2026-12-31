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
MacroID=5e4dbf56-950a-48c6-ae9a-787f64f6fd6d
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
番茄钟休息提醒 · 天工工作台原创示例脚本（MIT）

[Script]
// 每专注一段时间提醒起身休息，默认 45 分钟
UserVar GengZhong=45 "专注时长（分钟）"
Rem 开始
For GengZhong
    Delay 60000
Next
MessageBox "已经过去 " & GengZhong & " 分钟啦，起来喝口水、活动一下肩颈吧。"
Delay 300000
Goto 开始