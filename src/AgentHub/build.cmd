@echo off
setlocal
pushd "%~dp0"
set "framework=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%framework%\csc.exe" set "framework=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%framework%\csc.exe" (
    echo Missing Microsoft .NET Framework 4.8.
    popd
    exit /b 1
)
if not exist bin mkdir bin
set "build=/out:bin\AgentHub.exe"
"%framework%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output /warn:4 /warnaserror+ %build% ^
  /win32manifest:app.manifest /win32icon:Hub.ico /resource:Theme.xaml,Theme.xaml /resource:Languages.tsv,Languages.tsv /resource:Orbit.frames,Orbit.frames ^
  /reference:"%framework%\WPF\WindowsBase.dll" /reference:"%framework%\WPF\PresentationCore.dll" /reference:"%framework%\WPF\PresentationFramework.dll" ^
  /reference:System.Xaml.dll /reference:System.Core.dll /reference:System.dll /reference:System.Xml.dll ^
  /reference:Editor\ICSharpCode.AvalonEdit.dll /reference:Editor\DiffPlex.dll /reference:System.IO.Compression.dll /reference:System.Xml.Linq.dll ^
  /reference:"%framework%\System.Runtime.dll" /reference:"%framework%\System.Runtime.WindowsRuntime.dll" ^
  /reference:BuildRefs\Windows.WinMD /reference:BuildRefs\Windows.Foundation.FoundationContract.winmd /reference:BuildRefs\Windows.Foundation.UniversalApiContract.winmd ^
  /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Security.dll *.cs
if errorlevel 1 goto :failed
copy /y Editor\* bin\ >nul
if errorlevel 1 goto :failed
copy /y ..\..\README*.md bin\ >nul
if errorlevel 1 goto :failed
copy /y ..\..\LICENSE bin\ >nul
if errorlevel 1 goto :failed
if not exist bin\voice mkdir bin\voice
copy /y SpeechRuntime\assets\* bin\voice\ >nul
if errorlevel 1 goto :failed
"%framework%\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /utf8output /warn:4 /warnaserror+ /out:bin\voice\VoiceDecoder.exe SpeechRuntime\Decoder.cs
if errorlevel 1 goto :failed
popd
exit /b 0
:failed
popd
exit /b 1
