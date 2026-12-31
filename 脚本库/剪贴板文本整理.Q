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
MacroID=16109d99-a133-4fe6-b8b1-ad518442cce9
Description=剪贴板文本整理（合并空白 / 删除空行 / 去首尾空白）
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
剪贴板文本整理（合并空白 / 删除空行 / 去首尾空白） · 天工工作台原创示例脚本（MIT）

[Script]
// 读取剪贴板文本，按所选方式整理后写回
UserVar MoShi=DropList{"合并多余空白（空格 / 换行 / 制表符）":0|"删除空行":1|"只去首尾空白":2}=0 "整理方式"
YuanWen = GetClipboard()
If Len(Trim(YuanWen)) = 0 Then
    MessageBox "剪贴板里没有可整理的文本，请先复制一段文字。"
    EndScript
End If
YuanChang = Len(YuanWen)
S = YuanWen
If MoShi = 2 Then
    S = Trim(S)
ElseIf MoShi = 1 Then
    S = Replace(S, VbCrLf, VbLf)
    S = Replace(S, VbCr, VbLf)
    While InStr(S, VbLf & VbLf) > 0
        S = Replace(S, VbLf & VbLf, VbLf)
    Wend
    S = Replace(S, VbLf, VbCrLf)
    S = Trim(S)
Else
    S = Replace(S, VbTab, " ")
    S = Replace(S, VbCrLf, " ")
    S = Replace(S, VbCr, " ")
    S = Replace(S, VbLf, " ")
    While InStr(S, "  ") > 0
        S = Replace(S, "  ", " ")
    Wend
    S = Trim(S)
End If
SetClipboard S
YuLan = S
If Len(YuLan) > 120 Then
    YuLan = Left(YuLan, 120) & "…"
End If
If Len(S) = YuanChang Then
    MessageBox "已整理并写回剪贴板（内容长度 " & Len(S) & " 字，未发生变化）：" & VbCrLf & YuLan
Else
    MessageBox "已整理并写回剪贴板（" & YuanChang & " 字 → " & Len(S) & " 字）：" & VbCrLf & YuLan
End If