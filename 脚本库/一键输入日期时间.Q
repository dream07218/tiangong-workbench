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
MacroID=bc9484c199754f53a3176244715324a6
Description=一键输入日期时间（多种格式可切换）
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
===效率工具===.
【功能说明】.
按热键把当前日期、时间或文件名时间戳直接输入到光标处，写笔记、交作业、命名文件都方便。.
【使用说明】.
1、先把光标放到目标输入框或文档里；.
2、按 F10 启动（可在编辑页修改启动热键），立即输入；.
3、参数里可选择：日期+时间 / 仅日期 / 仅时间 / 文件名时间戳。.

[Script]
//======== 可调参数 ========
UserVar GeShi=DropList{"日期 + 时间（2026-12-30 13:05:22）":0|"仅日期（2026-12-30）":1|"仅时间（13:05:22）":2|"文件名时间戳（20261230_130522）":3}=0 "输入格式"
//==========================
Dim D, T, S
D = Date
T = Time
If GeShi=0 Then
    S = D & " " & T
ElseIf GeShi=1 Then
    S = D
ElseIf GeShi=2 Then
    S = T
Else
    S = Left(D,4) & Mid(D,6,2) & Mid(D,9,2) & "_" & Left(T,2) & Mid(T,4,2) & Mid(T,7,2)
End If
SayString S
