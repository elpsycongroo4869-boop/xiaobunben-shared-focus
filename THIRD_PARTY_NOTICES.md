# 第三方开源组件与许可证声明（Third-Party Notices）

本项目自研源码（`antigravity/` 全部文件及 `chatgpt/` 下的自研 C# / Python / JS / XAML / HTML 源码）采用根目录 `LICENSE`（MIT）授权。

以下随 `chatgpt/` 模块引用或打包的第三方组件继续受各自原始许可证约束，不以本项目许可证覆盖：

| 组件 | 路径 | 原始许可证 | 说明 |
|---|---|---|---|
| **MCP Apps SDK（浏览器包）** | `chatgpt/vendor/app-with-deps.js`<br>`chatgpt/vendor/SDK-LICENSE` | MIT / Apache-2.0（详见 `SDK-LICENSE`） | 来自 `@modelcontextprotocol/ext-apps`，用于 ChatGPT MCP App 卡片通信与 `updateModelContext`。 |
| **MCP Debug Server 基础打包体** | `chatgpt/vendor/base-server.js`<br>`chatgpt/runtime/package/dist/index.js`<br>`chatgpt/runtime/package/package.json` | MIT（`@modelcontextprotocol/server-debug` 及对应传递依赖） | `prepare.py` 基于固定哈希对其打补丁以生成本地 stdio MCP 服务；构建前会自动校验 `vendor/hashes.json`。 |
| **OpenAI `tunnel-client`** | `chatgpt/runtime/tunnel-client/LICENSE`<br>`chatgpt/runtime/tunnel-client/NOTICE` | Apache-2.0 | 本仓库不直接分发二进制文件，由使用者自行从上游下载固定版本，仅保留上游原始 `LICENSE` 与 `NOTICE`。 |

`antigravity/` 模块完全不依赖上述第三方组件，仅调用 Windows 系统自带的 `.NET Framework 4.x` 与 `UIAutomationClient`。
