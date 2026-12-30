[General]
SyntaxVersion=2
BeginHotkey=122
BeginHotkeyMod=0
PauseHotkey=0
PauseHotkeyMod=0
StopHotkey=123
StopHotkeyMod=0
RunOnce=1
EnableWindow=
MacroID=a73e9d299bb347c5822e10f7a0bd8d19
Description=常用语快捷输入（预设 6 条，按热键直接输入）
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
预设 6 条常用语，在任意输入框按热键即可一键输入；可选输入后自动回车。.
【使用说明】.
1、按 F11 启动（可在编辑页修改启动热键），默认只输入文本；.
2、在脚本参数里选择要输入第几条，并修改 1~6 号常用语内容；.
3、输入前先把光标放到目标输入框；自动回车适合聊天窗口，不适合搜索框。.

[Script]
//======== 可调参数（在编辑页参数区修改） ========
UserVar YuJu=DropList{"第 1 条":1|"第 2 条":2|"第 3 条":3|"第 4 条":4|"第 5 条":5|"第 6 条":6}=1 "要输入哪一条常用语"
UserVar Ju1="收到，我马上处理。" "常用语 1"
UserVar Ju2="谢谢！" "常用语 2"
UserVar Ju3="请稍等，我看一下。" "常用语 3"
UserVar Ju4="老师您好，打扰一下：" "常用语 4"
UserVar Ju5="好的，没问题。" "常用语 5"
UserVar Ju6="已提交，麻烦查收。" "常用语 6"
UserVar HuiChe=DropList{"只输入文本":0|"输入后按回车":1}=0 "输入后是否按回车"
//================================================
If YuJu=1 Then
    SayString Ju1
ElseIf YuJu=2 Then
    SayString Ju2
ElseIf YuJu=3 Then
    SayString Ju3
ElseIf YuJu=4 Then
    SayString Ju4
ElseIf YuJu=5 Then
    SayString Ju5
Else
    SayString Ju6
End If
If HuiChe=1 Then
    KeyPress 13, 1
End If
