@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
"%fx%\csc.exe" /nologo /target:exe /optimize+ /codepage:65001 /r:System.Web.Extensions.dll "/r:%fx%\WPF\UIAutomationClient.dll" "/r:%fx%\WPF\UIAutomationTypes.dll" "/r:%fx%\WPF\WindowsBase.dll" /out:shared-focus-codex.exe Program.cs
exit /b %errorlevel%
