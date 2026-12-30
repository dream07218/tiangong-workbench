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
MacroID=86824ffb-eedc-48fe-af1f-dee316778f24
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
===通用脚本===.
【功能说明】.
定时自动翻页，解放双手，适合看长文档、网页、电子书、PDF 时挂着自动滚屏.
【使用说明】.
1、把要看的文档/网页切到前台，按 F10 启动，按 F12 停止.
2、脚本属性里可选翻页方式：PageDown / PageUp / 方向键↓ / 方向键↑.
3、翻页间隔默认 5000 毫秒（5 秒）一页，按阅读速度调整.

[Script]
//======== 可调参数（右键脚本→脚本属性 里修改） ========
UserVar Fangshi=DropList{"PageDown 下翻一页":0|"PageUp 上翻一页":1|"方向键↓ 逐行滚":2|"方向键↑ 逐行滚":3}=0 "翻页方式"
UserVar Jiange=5000 "翻页间隔（毫秒），5000 = 5 秒"
//======================================================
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
