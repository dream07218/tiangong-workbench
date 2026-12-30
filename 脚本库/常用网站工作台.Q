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
MacroID=db453c7c35e44063939a87934c65ec18
Description=常用网站工作台（一键打开多个常用网站）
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
按热键一次打开多个常用网站，省去逐个点书签；也可以只打开其中某一个。.
【使用说明】.
1、按 F10 启动（可在编辑页修改启动热键）；.
2、默认配置了 4 个网站地址，在脚本参数里把网址改成自己常用的即可；.
3、打开方式可选「全部打开」或只打开指定的某一条；.
4、网址需带 http:// 或 https:// 前缀。.

[Script]
//======== 可调参数 ========
UserVar FangShi=DropList{"全部打开":0|"只打开第 1 个":1|"只打开第 2 个":2|"只打开第 3 个":3|"只打开第 4 个":4}=0 "打开方式"
UserVar W1="https://www.baidu.com" "网站 1"
UserVar W2="https://github.com" "网站 2"
UserVar W3="https://chat.deepseek.com" "网站 3"
UserVar W4="https://www.bilibili.com" "网站 4"
UserVar JianGe=800 "连续打开之间的间隔（毫秒）"
//==========================
set Obj = createobject("WScript.Shell")
If FangShi=0 Or FangShi=1 Then
    Obj.Run W1
    Delay JianGe
End If
If FangShi=0 Or FangShi=2 Then
    Obj.Run W2
    Delay JianGe
End If
If FangShi=0 Or FangShi=3 Then
    Obj.Run W3
    Delay JianGe
End If
If FangShi=0 Or FangShi=4 Then
    Obj.Run W4
    Delay JianGe
End If
