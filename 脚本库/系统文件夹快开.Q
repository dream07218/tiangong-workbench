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
MacroID=B7C4E2A1
Description=系统文件夹快开（下载 / 桌面 / 文档 / 图片 / 音乐 / 临时目录）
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
在脚本参数里选一个常用位置，一键用资源管理器打开，省得层层点目录。.
【使用说明】.
1、在脚本参数里选择要打开的位置（下载 / 桌面 / 文档 / 图片 / 音乐 / 临时目录），也可以在「自定义文件夹」里填任意路径；.
2、点「运行」或按启动热键（默认 F10，冲突时可在编辑页改键）即可打开；.
3、本脚本只调用资源管理器打开文件夹，不删除、不修改任何文件。.

[Script]
//======== 可调参数 ========
UserVar WeiZhi=DropList{"下载文件夹":0|"桌面":1|"文档":2|"图片":3|"音乐":4|"临时目录":5}=0 "要打开的位置"
UserVar ZiDingYi="" "自定义文件夹（留空则按上方选择）"
//==========================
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