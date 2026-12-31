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
MacroID=2d17be6f-7475-4271-9f11-a66e51c90118
Description=随机密码生成（12 位）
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
随机密码生成（12 位） · 天工工作台原创示例脚本（MIT）

[Script]
// 生成随机密码并写入剪贴板，可调整长度；不含容易混淆的 0/O/1/l/I
UserVar ChangDu=12 "密码长度"
ZiFu = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789!@#$%"
MiMa = ""
For i = 1 To ChangDu
    Wei = Int(Rnd() * Len(ZiFu)) + 1
    MiMa = MiMa & Mid(ZiFu, Wei, 1)
Next
SetClipboard MiMa
MessageBox "已生成随机密码并复制到剪贴板：" & VbCrLf & MiMa