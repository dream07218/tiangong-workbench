[General]
Description=随机密码生成并复制到剪贴板
SyntaxVersion=2
BeginHotkey=121
BeginHotkeyMod=0
PauseHotkey=0
PauseHotkeyMod=0
StopHotkey=123
StopHotkeyMod=0
RunOnce=1
EnableWindow=
MacroID=3F8A21C6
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
===日常应用===.
【功能说明】.
生成随机密码并自动复制到剪贴板，适合注册账号、临时密码.
【使用说明】.
1、点「运行」或按 F10 启动，按 F12 停止.
2、脚本属性里可改长度（8-48）和字符类型.
3、运行后弹窗显示密码，并已复制到剪贴板，直接 Ctrl+V 粘贴.

[Script]
UserVar ChangDu=16 "密码长度（8-48）"
UserVar LeiXing=DropList{"字母 + 数字":0|"字母 + 数字 + 符号":1|"纯数字":2|"纯字母":3}=0 "字符类型"
If ChangDu < 8 Then
    ChangDu = 8
End If
If ChangDu > 48 Then
    ChangDu = 48
End If
ZiFu = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789"
If LeiXing = 1 Then
    ZiFu = ZiFu & "!@#$%^&*-_=+"
ElseIf LeiXing = 2 Then
    ZiFu = "23456789"
ElseIf LeiXing = 3 Then
    ZiFu = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ"
End If
MiMa = ""
For i = 1 To ChangDu
    Wei = Int(Rnd() * Len(ZiFu)) + 1
    MiMa = MiMa & Mid(ZiFu, Wei, 1)
Next
SetClipboard MiMa
MessageBox "已生成并复制到剪贴板：" & MiMa
