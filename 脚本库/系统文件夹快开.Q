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
MacroID=8359c8b1-8011-49fc-9d4c-bfc122926d3f
Description=系统文件夹快开（下载 / 桌面 / 文档等）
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
系统文件夹快开（下载 / 桌面 / 文档等） · 天工工作台原创示例脚本（MIT）

[Script]
// 用资源管理器打开常用文件夹，也可填写自定义路径
UserVar WeiZhi=DropList{"下载文件夹":0|"桌面":1|"文档":2|"图片":3|"音乐":4|"临时目录":5}=0 "要打开的位置"
UserVar ZiDingYi="" "自定义文件夹（留空则按上方选择）"
Set Obj = CreateObject("WScript.Shell")
If Len(Trim(ZiDingYi)) > 0 Then
    Obj.Run "explorer.exe " & Chr(34) & ZiDingYi & Chr(34)
ElseIf WeiZhi = 0 Then
    Obj.Run "explorer.exe shell:Downloads"
ElseIf WeiZhi = 1 Then
    Obj.Run "explorer.exe shell:Desktop"
ElseIf WeiZhi = 2 Then
    Obj.Run "explorer.exe shell:Personal"
ElseIf WeiZhi = 3 Then
    Obj.Run "explorer.exe " & Chr(34) & "shell:My Pictures" & Chr(34)
ElseIf WeiZhi = 4 Then
    Obj.Run "explorer.exe " & Chr(34) & "shell:My Music" & Chr(34)
Else
    LuJing = Obj.ExpandEnvironmentStrings("%TEMP%")
    Obj.Run "explorer.exe " & Chr(34) & LuJing & Chr(34)
End If