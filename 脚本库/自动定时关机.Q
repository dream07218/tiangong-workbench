[General]
SyntaxVersion=2
BeginHotkey=120
BeginHotkeyMod=0
PauseHotkey=0
PauseHotkeyMod=0
StopHotkey=123
StopHotkeyMod=0
RunOnce=1
EnableWindow=
MacroID=3bf93284-3669-4c10-9827-2f3c672e2752
Description=自动定时关机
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
自动定时关机 · 天工工作台原创示例脚本（MIT）

[Script]
// 输入 24 小时制的关机时间并在到达时间后执行关机，格式错误会提示重新输入
Dim Obj, SWTime, LenS, Num, NowTime
Set Obj = CreateObject("WScript.Shell")
YN = Obj.Popup("准备使用自动定时关机，是否继续？", 0, "定时关机", 36)
If YN = 6 Then
    Rem InputTime
    SWTime = InputBox("请输入关机时间！24 小时制（00:00~23:59），例如 2:03 或 22:35")
    LenS = Len(SWTime)
    Num = InStr(SWTime, ":")
    If Num = 0 Then
        Num = InStr(SWTime, "：")
    End If
    If Num = 0 Then
        Call Obj.Popup("间隔符错误！请用 : 或 ：", 5, "时间格式错误", 48)
        Goto InputTime
    End If
    If Left(SWTime, Num - 1) > 23 or Left(SWTime, Num - 1) < 0 Then
        Call Obj.Popup("小时格式输入错误！", 5, "时间格式错误", 48)
        Goto InputTime
    End If
    If Right(SWTime, LenS - Num) > 59 or Right(SWTime, LenS - Num) < 0 Then
        Call Obj.Popup("分钟格式输入错误！", 5, "时间格式错误", 48)
        Goto InputTime
    End If
    Call Obj.Popup("系统将在 " & SWTime & " 关机！", 5, "自动关机", 48)
    Rem Start
    NowTime = Time
    If Hour(SWTime) = Hour(NowTime) And Minute(SWTime) = Minute(NowTime) Then
        Obj.Run "shutdown /f /s /t 0"
    End If
    For 30
        Delay 1000
    Next
    Goto Start
End If