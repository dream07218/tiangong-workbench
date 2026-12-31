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
MacroID=85f38f7e-5583-407c-b90f-9ffdfe5a1962
Description=常用网站工作台（一键打开）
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
常用网站工作台（一键打开） · 天工工作台原创示例脚本（MIT）

[Script]
// 选择常用网站并在默认浏览器中打开
UserVar WangZhan=DropList{"百度":0|"必应":1|"知乎":2|"哔哩哔哩":3|"GitHub":4}=0 "要打开的网站"
Set Obj = CreateObject("WScript.Shell")
If WangZhan = 0 Then
    Obj.Run "https://www.baidu.com/"
ElseIf WangZhan = 1 Then
    Obj.Run "https://cn.bing.com/"
ElseIf WangZhan = 2 Then
    Obj.Run "https://www.zhihu.com/"
ElseIf WangZhan = 3 Then
    Obj.Run "https://www.bilibili.com/"
Else
    Obj.Run "https://github.com/"
End If