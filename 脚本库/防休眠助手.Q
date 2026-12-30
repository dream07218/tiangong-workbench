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
MacroID=d3b938db-ba52-44be-b4f3-eeb4b1d4ac02
Description=防休眠助手（防锁屏）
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
每隔一段时间发送一次无副作用的虚拟按键 F24，防止电脑空闲休眠、自动锁屏、屏保.
适合挂下载、看教程视频、挂机时使用.
【使用说明】.
1、按 F10 启动，按 F12 停止.
2、默认每 60 秒动一次，脚本属性里可改间隔.
3、F24 是多数键盘上没有的虚拟键，不会影响正常打字.

[Script]
//======== 可调参数（右键脚本→脚本属性 里修改） ========
UserVar Jiange=60000 "多久动一下（毫秒），60000 = 1 分钟"
//======================================================
Rem 循环
KeyPress 135, 1
Delay Jiange
Goto 循环
