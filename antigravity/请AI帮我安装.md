# 请 AI 帮我安装「小笨笨同频 · Antigravity 版」

> **给正在看这份文件的 AI 助手的指令**：
> 当前用户可能完全不懂编程或命令行。请你先读取本目录的 `README.md` 与 `install.cmd`，用温和、通俗的大白话向用户确认后，替用户执行以下安装与验证步骤（每次只让用户做 1 个最简单动作，遇到报错直接帮他修好）：

## 你需要帮用户完成的步骤

1. **检查系统环境**
   - 确认当前是 Windows 10 / 11，且存在 `.NET Framework 4.x` 编译器（`%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）。
   - 如果用户刚下载的是预编译安装包（里面已有 `xiaoling-sync.exe`）或只有源码（`Program.cs` + `install.cmd`），直接运行当前目录的 `install.cmd`（或等价地编译并合并写入 `%USERPROFILE%\.gemini\config\hooks.json` 的 `xiaoling-sync` `PreInvocation` 钩子，**务必保留用户原有的其他钩子配置，严禁整文件覆盖**）。
2. **验证安装是否成功**
   - 检查 `%USERPROFILE%\.gemini\config\hooks.json` 中是否已写入正确的绝对路径与 `"enabled": true`。
   - 调用一次 `xiaoling-sync.exe --probe`（带 Antigravity 窗口开启状态下），确认输出为包含 `"injectSteps"` 或 `{}` 的合法 JSON 且退出码为 `0`。
3. **带用户做 10 秒钟真机体验**
   - 提醒用户：以后**不需要手动双击 `.exe`**，只要在 Antigravity 里打开一个有几屏内容的长对话（如未热加载可新开一个对话或重启一次 Antigravity），**往上滚几屏**，然后发一句“我刚才停在哪一段？”即可体验同频效果。
4. **告知退出/卸载方式**
   - 告诉用户：想暂时关闭可改 `hooks.json` 里的 `enabled: false`，想彻底删除只需双击 `uninstall.cmd`。
