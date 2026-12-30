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
MacroID=b601023999384c3c9b49449c1ae63d76
Description=定时自动保存（向当前窗口发送 Ctrl+S）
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
每隔一段时间自动向当前前台窗口发送一次 Ctrl+S，防止写文档、写代码时忘记保存。.
【使用说明】.
1、先切到需要自动保存的编辑窗口（Word / WPS / 记事本 / VS Code 等支持 Ctrl+S 的软件）；.
2、按 F10 启动，启动 3 秒后开始第一次保存，之后按设定间隔循环；按 F12 停止；.
3、参数可调保存间隔秒数，默认 300 秒（5 分钟），最小 10 秒；.
4、对没有保存功能的窗口不要启用，以免误触其他快捷键。.

[Script]
//======== 可调参数 ========
UserVar JianGe=300 "自动保存间隔（秒），默认 300 = 5 分钟"
//==========================
If JianGe < 10 Then
    JianGe = 10
End If
DengDai = JianGe * 1000
Delay 3000
Rem XunHuan
KeyDown 17, 1
Delay 40
KeyPress 83, 1
Delay 40
KeyUp 17, 1
Delay DengDai
Goto XunHuan
