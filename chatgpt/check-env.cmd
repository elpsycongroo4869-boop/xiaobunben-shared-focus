@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
echo ============================================================
echo   小笨笨同频（ChatGPT 网页版 V0.56）环境一键体检
echo ============================================================
echo.
powershell -NoLogo -NoProfile -Command ^
  "$okAll = $true;" ^
  "$fx = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe';" ^
  "if (Test-Path -LiteralPath $fx) { Write-Host '[OK]   .NET 编译器 (csc.exe) 可用' -ForegroundColor Green } else { Write-Host '[缺失] 未找到 .NET 4.x csc.exe' -ForegroundColor Red; $okAll=$false };" ^
  "$pyCmd = Get-Command python -ErrorAction SilentlyContinue | Where-Object { $_.Source -notmatch 'WindowsApps\\python\.exe$' } | Select-Object -First 1;" ^
  "if (-not $pyCmd) { $lp = Join-Path $env:LOCALAPPDATA 'Programs\Python'; if (Test-Path $lp) { $pyCmd = Get-ChildItem $lp -Filter 'python.exe' -Recurse -Depth 2 -ErrorAction SilentlyContinue | Select-Object -First 1 } };" ^
  "if ($pyCmd) { $pySrc = if ($pyCmd.Source) { $pyCmd.Source } else { $pyCmd.FullName }; $pyv = (& $pySrc --version 2>&1); Write-Host ('[OK]   Python: ' + $pyv + ' (' + $pySrc + ')') -ForegroundColor Green } else { Write-Host '[缺失] 未找到 Python 3.10+ (请安装并勾选 Add Python to PATH)' -ForegroundColor Red; $okAll=$false };" ^
  "$nd = Get-Command node -ErrorAction SilentlyContinue | Select-Object -First 1;" ^
  "if (-not $nd) { $pf = Join-Path $env:ProgramFiles 'nodejs\node.exe'; if (Test-Path $pf) { $nd = Get-Item $pf } };" ^
  "if ($nd) { $ndSrc = if ($nd.Source) { $nd.Source } else { $nd.FullName }; $ndv = (& $ndSrc -v 2>&1); Write-Host ('[OK]   Node.js: ' + $ndv + ' (' + $ndSrc + ')') -ForegroundColor Green } else { Write-Host '[缺失] 未找到 Node.js 20+ (请安装 LTS 版本)' -ForegroundColor Red; $okAll=$false };" ^
  "$tc = Join-Path $PWD 'runtime\tunnel-client\tunnel-client.exe';" ^
  "$expectedHash = '92812D43CBBF030F2BEE30D9AD1BEF26884DCF12D2CCAEFC60C40FA8122501DB';" ^
  "if (Test-Path -LiteralPath $tc) { $h = (Get-FileHash -LiteralPath $tc -Algorithm SHA256).Hash.ToUpperInvariant(); if ($h -eq $expectedHash) { Write-Host '[OK]   tunnel-client.exe 已放置且 SHA-256 校验通过' -ForegroundColor Green } else { Write-Host ('[异常] tunnel-client.exe SHA-256 不匹配: ' + $h) -ForegroundColor Yellow; $okAll=$false } } else { Write-Host '[缺失] 尚未放置 runtime\tunnel-client\tunnel-client.exe (见 runtime\tunnel-client\README.md)' -ForegroundColor Red; $okAll=$false };" ^
  "$exe = Get-ChildItem -LiteralPath $PWD -Filter '*.exe' -File -ErrorAction SilentlyContinue | Select-Object -First 1;" ^
  "if ($exe) { Write-Host ('[OK]   主程序已就绪: ' + $exe.Name) -ForegroundColor Green } else { Write-Host '[提示] 尚未生成 .exe 主程序，请运行 build.cmd 编译' -ForegroundColor Yellow };" ^
  "$cfg = Get-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' -ErrorAction SilentlyContinue;" ^
  "if ($cfg.ProxyEnable -eq 1 -and $cfg.ProxyServer) { Write-Host ('[提示] Windows 系统代理已开启: ' + $cfg.ProxyServer + ' (启动时会自动复用)') -ForegroundColor Cyan } else { Write-Host '[提示] Windows 系统代理当前未开启 (若使用环境代理或直连可忽略)' -ForegroundColor Cyan };" ^
  "Write-Host ''; if ($okAll) { Write-Host '>>> 体检通过！你可以直接双击运行主程序（若刚放置文件可先跑一次 build.cmd）。' -ForegroundColor Green } else { Write-Host '>>> 还有缺失项。把上面的输出结果复制给你正在用的 AI，它会手把手教你补齐！' -ForegroundColor Yellow }"
echo.
pause
