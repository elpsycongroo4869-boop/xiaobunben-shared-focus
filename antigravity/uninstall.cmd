@echo off
setlocal
chcp 65001 >nul
powershell -NoLogo -NoProfile -Command ^
  "Get-Process -Name 'xiaoling-sync' -ErrorAction SilentlyContinue | Stop-Process -Force;" ^
  "$hooksFile = Join-Path $env:USERPROFILE '.gemini\config\hooks.json';" ^
  "if (Test-Path $hooksFile) { $raw = Get-Content -LiteralPath $hooksFile -Raw -Encoding UTF8; if (-not [string]::IsNullOrWhiteSpace($raw)) { $parsed = $raw | ConvertFrom-Json; $data = [ordered]@{}; foreach ($p in $parsed.PSObject.Properties) { if ($p.Name -ne 'xiaoling-sync') { $data[$p.Name] = $p.Value } }; $json = if ($data.Count -gt 0) { $data | ConvertTo-Json -Depth 10 } else { '{}' }; [System.IO.File]::WriteAllText($hooksFile, $json + \"`r`n\", (New-Object System.Text.UTF8Encoding($false))) } };" ^
  "$hookDir = Join-Path $env:USERPROFILE '.gemini\config\hooks\xiaoling-sync';" ^
  "if (Test-Path $hookDir) { Remove-Item -LiteralPath $hookDir -Recurse -Force -ErrorAction SilentlyContinue };" ^
  "Write-Host '[已卸载] 已从 Antigravity 移除小绫同频钩子与本地文件。' -ForegroundColor Yellow"
pause
