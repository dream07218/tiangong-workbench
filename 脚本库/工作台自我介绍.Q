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
MacroID=abb1674b-aff2-4ee3-8892-f720011d3890
Description=工作台自我介绍（动作演示）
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
工作台自我介绍（动作演示） · 天工工作台原创示例脚本（MIT）

[Script]
// 演示启动程序、输入文字、组合键、画圆轨迹与按键等待
Dim KeyCode
Call 开场演示()
Call 画圆轨迹(480, 360, 110)
MessageBox "第一圈画完了，按任意键再看一遍。"
KeyCode = WaitKey()
Call 画圆轨迹(480, 360, 110)
MessageBox "演示结束，感谢使用天工工作台。"
KeyCode = WaitKey()

Sub 开场演示()
    Call RunApp("notepad")
    Delay 600
    SayString "天工工作台：把重复操作交给脚本。"
    Delay 300
    KeyDown 18
    Delay 80
    KeyUp 18
End Sub

Sub 画圆轨迹(cx, cy, r)
    Dim i, x, y
    For i = 0 To 45
        x = cx + CInt(r * Cos(i * 8 * 3.14159265 / 180))
        y = cy + CInt(r * Sin(i * 8 * 3.14159265 / 180))
        MoveTo x, y
        Delay 15
    Next
End Sub