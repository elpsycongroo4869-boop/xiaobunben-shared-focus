# 小笨笨同频 · Antigravity 版（Shared Focus for Antigravity）

面向 **Windows 版 Google Antigravity 桌面端** 的超轻量阅读位置同频插件（`PreInvocation` 本地钩子）。

- **零额外依赖**：仅需 Windows 10/11 自带的 `.NET Framework 4.x`，编译后仅约 **30 KB** 单个 `.exe`。
- **零配置、零绑定、零隧道**：不需要配对码、不需要 Node/Python、不需要打开任何额外桌面窗口。
- **开箱即用**：装完之后照常聊天，你往上翻看历史回复或右侧长文档时，直接语音/打字问“这里什么意思”，AI 就能知道你刚刚停在哪一段。

> **小白偷懒小窍门**：不想自己看步骤？解压后直接把整个文件夹（或 **`请AI帮我安装.md`**）发给 Antigravity 里的 AI，对它说一句“请帮我按《请AI帮我安装.md》装好并测试”，AI 就会直接帮你装妥。

---

## 它具体能做什么？

1. **免疫“点发送自动滚回底部”**：
   - Antigravity 在你发送消息瞬间常会把聊天框拉回底部。内置的极轻前哨（`--watch`，仅在 Antigravity 位于前台时每 0.6 秒低频采样；切到其他软件 0% CPU 休眠；关闭 Antigravity 自动退出）会记住你**发送前刚停留的位置与画面片段**。
2. **阅读节奏与方向感知**：
   - 自动记录最近 3 分钟内最多 3 个停留点（例如 `42%停8秒 → 51%停10秒（正往下读）` 或 `（往上回看）`），让 AI 跟上你的阅读方向。
3. **视口可见文字锚点（纯本机读取，不上传任何第三方）**：
   - 除了滚动百分比和“约第 X/Y 屏、距底几屏”，还会提取当前屏幕可见区域的 **上 / 中 / 下** 三段极短文字摘录（过滤掉时间戳、状态提示等界面杂项），大幅降低 AI 定位误差。
4. **同时感知侧栏文档区**：
   - 当你在 Antigravity 右侧打开长报告/Artifact 时，钩子会自动一并识别右侧滚动区。
5. **绝对克制，平时 0 干扰**：
   - 平时停在最底部正常聊天时 **0 字节注入**；停在同一个位置追问时不重复刷屏；任何异常自动安全跳过（fail-open），绝不卡死对话。

---

## 安装步骤（1 分钟搞定）

### 环境要求
- Windows 10 / 11（64 位）
- 已安装 **Google Antigravity 桌面端**
- 无需安装 Python、Node.js 或 Visual Studio（直接调用系统自带 `csc.exe`）

### 一键安装
1. 下载或克隆本仓库，进入 `antigravity/` 目录。
2. 双击运行 **`install.cmd`**。
   - 脚本会自动完成 3 件事：
     1. 编译生成 `xiaoling-sync.exe`；
     2. 复制到 `%USERPROFILE%\.gemini\config\hooks\xiaoling-sync\`；
     3. **安全合并**写入 `%USERPROFILE%\.gemini\config\hooks.json`（保留你已有的其他钩子配置，不会覆盖）。
3. 看到绿色提示 **`[完成] Antigravity 同频钩子已安装并启用！`** 即完成。

> **注意**：不需要也不应该手动双击运行 `xiaoling-sync.exe`，它是由 Antigravity 在你每次发送消息时自动在后台调用的。

---

## 如何验证是否生效？

1. 打开 Antigravity，进入任意一个**超过 2 屏的长对话**（如果是刚装完，先随便发一句短话，这一句会自动在后台拉起前哨记录器）。
2. 把聊天框**往上滚几屏**，停在前面某一段看 2 秒钟。
3. 直接发一句话问 AI：
   > “猜猜我现在屏幕上正停在哪一段？”
4. 如果 AI 能说出你刚才停在的大致位置和那几行内容，即说明完全生效！

---

## 临时停用与彻底卸载

- **临时停用**：打开 `%USERPROFILE%\.gemini\config\hooks.json`，把 `"xiaoling-sync"` 里的 `"enabled": true` 改成 `false` 即可。
- **彻底卸载**：双击运行本目录下的 **`uninstall.cmd`**，会自动停止后台进程、清理 `hooks.json` 对应项并删除安装目录。

---

## 文件说明

| 文件 | 作用 |
|---|---|
| `Program.cs` | 完整源码（UIA 滚动检测、视口行合并锚点、无句柄泄漏前哨进程、`PreInvocation` 协议输出） |
| `build.cmd` | 仅编译 `xiaoling-sync.exe`（不修改 Antigravity 配置） |
| `install.cmd` | 编译并安全注册到 Antigravity 全局 `hooks.json` |
| `uninstall.cmd` | 停止前哨并彻底卸载 |
