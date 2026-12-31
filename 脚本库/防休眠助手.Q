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
MacroID=3b8b22d0-3d92-493d-b8ae-f10db87411db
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
防休眠助手（防锁屏） · 天工工作台原创示例脚本（MIT）

[Script]
// 定时发送无副作用的虚拟按键 F24（键码 135），防止系统空闲休眠或锁屏
UserVar Jiange=60000 "多久动一下（毫秒），60000 = 1 分钟"
Rem 循环
KeyPress 135, 1
Delay Jiange
Goto 循环