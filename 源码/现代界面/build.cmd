@echo off
setlocal
set FW=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319
set WPF=%FW%\WPF
pushd "%~dp0"
"%FW%\csc.exe" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ ^
  /win32icon:app.ico /win32manifest:app_modern.manifest ^
  /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\PresentationFramework.dll" /r:"%WPF%\WindowsBase.dll" /r:"%FW%\System.Xaml.dll" ^
  /r:"%FW%\System.Web.Extensions.dll" /r:"%FW%\System.Windows.Forms.dll" /r:"%FW%\System.Drawing.dll" ^
  /out:"%~dp0..\..\天工工作台.exe" *.cs
if errorlevel 1 pause
popd