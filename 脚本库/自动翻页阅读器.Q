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
MacroID=d6e40ca7-3039-416a-b014-f602b2898473
Description=自动翻页阅读器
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
自动翻页阅读器 · 天工工作台原创示例脚本（MIT）

[Script]
// 定时向后翻页，适合看长文档、电子书或网页
UserVar Fangshi=DropList{"PageDown 下翻一页":0|"PageUp 上翻一页":1|"方向键↓ 逐行下移":2|"方向键↑ 逐行上移":3}=0 "翻页方式"
UserVar Jiange=5000 "翻页间隔（毫秒），5000 = 5 秒"
Rem 循环
If Fangshi=0 Then
    KeyPress 34, 1
ElseIf Fangshi=1 Then
    KeyPress 33, 1
ElseIf Fangshi=2 Then
    KeyPress 40, 1
Else
    KeyPress 38, 1
End If
Delay Jiange
Goto 循环