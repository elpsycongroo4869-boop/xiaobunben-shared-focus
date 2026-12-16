@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
"%fx%\csc.exe" /nologo /target:exe /main:Tests /optimize+ /codepage:65001 /r:System.Web.Extensions.dll "/r:%fx%\WPF\UIAutomationClient.dll" "/r:%fx%\WPF\UIAutomationTypes.dll" "/r:%fx%\WPF\WindowsBase.dll" /out:fixture.exe Program.cs Tests.cs
if errorlevel 1 exit /b 1
fixture.exe
exit /b %errorlevel%
