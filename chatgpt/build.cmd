@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "py="
for /f "delims=" %%I in ('where python 2^>nul') do (
  if not defined py (
    echo %%I | findstr /i "WindowsApps" >nul || set "py=%%I"
  )
)
if not defined py if exist "%LOCALAPPDATA%\Programs\Python\Python312\python.exe" set "py=%LOCALAPPDATA%\Programs\Python\Python312\python.exe"
if not defined py (
  echo [Error] Python 3 not found in PATH. Please install Python 3.10+ and try again.
  exit /b 1
)
"%py%" -I -B prepare.py
if errorlevel 1 exit /b 1
"%fx%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Security.dll "/r:%fx%\WPF\UIAutomationClient.dll" "/r:%fx%\WPF\UIAutomationTypes.dll" "/r:%fx%\WPF\WindowsBase.dll" "/r:%fx%\WPF\PresentationFramework.dll" "/r:%fx%\WPF\PresentationCore.dll" /resource:Shell.xaml,Shell.xaml /win32icon:Focus.ico /resource:Focus.ico,Focus.ico /out:小笨笨同频-V0.55.exe Shell.cs NativeTabScope.cs ScrollSource.cs Focus.cs Session.cs Launcher.cs ProxyPolicy.cs runtime\P03-Tunnel\WindowsNative.cs
exit /b %errorlevel%
