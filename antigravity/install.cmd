@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
echo [1/3] 正在准备 xiaoling-sync.exe ...
call build.cmd >nul 2>&1
if errorlevel 1 (
  if exist "xiaoling-sync.exe" (
    echo [提示] 本机跳过现场编译，直接使用包内预编译版 xiaoling-sync.exe。
  ) else (
    call build.cmd
    echo [失败] 编译失败，请确认本机为 Windows 10/11 且包含 .NET Framework 4.x。
    pause
    exit /b 1
  )
) else (
  echo [OK] 已使用本机 .NET 编译器编译最新 xiaoling-sync.exe。
)

set "HOOK_DIR=%USERPROFILE%\.gemini\config\hooks\xiaoling-sync"
set "HOOKS_JSON=%USERPROFILE%\.gemini\config\hooks.json"

echo [2/3] 正在复制到 %HOOK_DIR% ...
powershell -NoLogo -NoProfile -Command "Get-Process -Name 'xiaoling-sync' -ErrorAction SilentlyContinue | Stop-Process -Force" >nul 2>&1
if not exist "%HOOK_DIR%" mkdir "%HOOK_DIR%"
copy /y "xiaoling-sync.exe" "%HOOK_DIR%\xiaoling-sync.exe" >nul
copy /y "Program.cs" "%HOOK_DIR%\Program.cs" >nul
copy /y "build.cmd" "%HOOK_DIR%\build.cmd" >nul

echo [3/3] 正在安全合并写入 %HOOKS_JSON% ...
powershell -NoLogo -NoProfile -Command ^
  "$ErrorActionPreference='Stop';" ^
  "$cfgDir = Join-Path $env:USERPROFILE '.gemini\config';" ^
  "if (-not (Test-Path $cfgDir)) { New-Item -ItemType Directory -Path $cfgDir -Force | Out-Null };" ^
  "$hooksFile = Join-Path $cfgDir 'hooks.json';" ^
  "$exe = Join-Path $cfgDir 'hooks\xiaoling-sync\xiaoling-sync.exe';" ^
  "$data = [ordered]@{};" ^
  "if (Test-Path $hooksFile) { $raw = Get-Content -LiteralPath $hooksFile -Raw -Encoding UTF8; if (-not [string]::IsNullOrWhiteSpace($raw)) { $parsed = $raw | ConvertFrom-Json; foreach ($p in $parsed.PSObject.Properties) { $data[$p.Name] = $p.Value } } };" ^
  "$data['xiaoling-sync'] = [ordered]@{ enabled = $true; PreInvocation = @( [ordered]@{ type = 'command'; command = ('\"' + $exe + '\"'); timeout = 5 } ) };" ^
  "$json = $data | ConvertTo-Json -Depth 10;" ^
  "[System.IO.File]::WriteAllText($hooksFile, $json + \"`r`n\", (New-Object System.Text.UTF8Encoding($false)));" ^
  "Write-Host '[完成] Antigravity 同频钩子已安装并启用！' -ForegroundColor Green"

if errorlevel 1 (
  echo [失败] 写入 hooks.json 失败，请检查文件格式。
  pause
  exit /b 1
)
echo.
echo 现在回到 Antigravity 随便发一条消息即可自动激活（如未生效请新开对话或重启 Antigravity）。
echo 注意：如使用其他界面版本且未生效，请参考 hooks 根目录说明核对 hooks.json 所在位置。
pause
