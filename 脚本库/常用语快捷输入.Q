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
MacroID=a84a8a3e-bb93-44a0-b8b5-f9dcb1f5696e
Description=常用语快捷输入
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
常用语快捷输入 · 天工工作台原创示例脚本（MIT）

[Script]
// 选中一条常用语后直接输入到当前光标位置
UserVar YuJu=DropList{"问候语":0|"感谢语":1|"稍等回复":2|"会议提醒":3|"自定义":4}=0 "要输入的常用语"
UserVar ZiDingYi="这里填写你自己的常用语" "自定义内容"
If YuJu = 0 Then
    SayString "你好，很高兴见到你！"
ElseIf YuJu = 1 Then
    SayString "收到，非常感谢！"
ElseIf YuJu = 2 Then
    SayString "请稍等，我马上处理。"
ElseIf YuJu = 3 Then
    SayString "会议即将开始，请准备好材料。"
Else
    SayString ZiDingYi
End If