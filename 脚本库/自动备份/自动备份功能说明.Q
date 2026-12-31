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
MacroID=16779c23-4422-4749-9e2c-cc2d51b7707c
Description=自动备份功能说明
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
自动备份功能说明 · 天工工作台原创示例脚本（MIT）

[Script]
// 说明工作台的自动备份机制，并打开备份目录供查看
Call 备份说明()
Call 如何恢复()
EndScript

Sub 备份说明()
    Txt = "天工工作台会在保存脚本时把上一版内容备份到「自动备份」目录。" & VbCrLf
    Txt = Txt & "最多保留 10 份历史备份，后缀名为 .bak，按时间顺序编号。" & VbCrLf
    Txt = Txt & "遇到误删或改错时，可以从这里找回之前的版本。"
    MessageBox Txt
End Sub

Sub 如何恢复()
    MessageBox "需要恢复时，把对应的 .bak 文件复制一份并将后缀改为 .Q，即可在脚本库中打开。"
    Call RunApp(Plugin.Sys.GetDir(0) & "\QMScript\自动备份")
    MessageBox "接下来可以自己动手整理一份重要脚本试试看。"
End Sub