# 小笨笨同频（Shared Focus）

**让 AI 大概知道你在长对话或长文档里正看到哪里、停了多久、是在往下读还是往上回看——让你和 AI 的语音、文字沟通更舒服自然。**

在长对话或长文档里和 AI 交流（尤其是开语音聊天，或者打字讨论长内容时），我们经常想随口说一句：*“这里不对”*、*“那里没看明白”*。但 AI 根本不知道你嘴里的“这里”“那里”到底指哪一段，每次都得费劲复制粘贴引用。

**小笨笨同频**并不是一个精确的视线追踪工具，而是一个**粗略辅助阅读的工具**——通过 Windows 原生可访问性接口（UI Automation），把你的大致阅读位置、可视比例、停留时长与滑动节奏安静地同步给 AI，帮它多获得一个“空间与节奏”维度，更自然地理解你在说什么。

> **核心原则**：纯开源分享，只为让更多人用 AI 时沟通更舒服；位置信息仅作粗略参考，**绝非视线追踪**；不截屏、不装浏览器注入外挂、采集在本机完成；获得的阅读线索会送入你正在使用的 AI 对话。各版采集范围见对应说明。

---

## 一、怎么开始使用？（就两步，不用懂电脑）

> **你不需要知道里面的文件是干嘛的，也不用自己研究怎么点脚本。** 下载后直接丢给你正在用的 AI，让它替你装好就行！

### 第 1 步：点下面对应链接下载压缩包并解压
- **你在用 Google Antigravity（反重力桌面端 · Windows）**
  👉 **[点击下载：小笨笨同频 Antigravity 版](https://github.com/elpsycongroo4869-boop/xiaobunben-shared-focus/releases/latest/download/xiaobunben-shared-focus-antigravity-v0.1.zip)**（零配置，最省心，推荐！）
- **你在用 网页版 ChatGPT（Chrome / Edge · Windows）**
  👉 **[点击下载：小笨笨同频 ChatGPT 网页版（V0.55）](https://github.com/elpsycongroo4869-boop/xiaobunben-shared-focus/releases/latest/download/xiaobunben-shared-focus-chatgpt-v0.55.zip)**
  *（注：ChatGPT 网页版需要你已具备 OpenAI Tunnel 凭据与官方客户端权限；若没有，建议优先体验上面的 Antigravity 版。）*
- **你在用 Windows 桌面 Codex（试用版）**
  👉 **[点击查看：Codex 试用版说明](./codex/README.md)**（目前为手动单次授权的实验版本，独立于上面两个下载包）

*(也可以前往 [全部版本 Releases 页面](https://github.com/elpsycongroo4869-boop/xiaobunben-shared-focus/releases) 查看历史下载)*

### 第 2 步：把解压出来的文件夹，直接交给你的 AI
1. 右键把刚下载的 `.zip` 压缩包**全部解压**到一个文件夹；
2. 打开你平时用的 AI（比如 Antigravity、ChatGPT、Codex、Claude、Cursor 等）：
   - 如果 AI 能直接操作你电脑，把**整个文件夹路径**发给它；
   - 如果 AI 是网页版不能看本地文件，把文件夹里的 **`请AI帮我安装.md`** 和 **`README.md`** 一起发给它；
3. 对它说这一句话就够了：

> **“我不太懂电脑操作，请你看看这个文件夹里的《请AI帮我安装.md》和《README.md》，帮我检查环境并一步步替我装好、测通！”**

AI 会看懂里面的一切并手把手带你完成（如果是本机 AI，它会直接帮你搞定，你只需要负责点头）。

---

<details>
<summary>如果你自己熟悉电脑操作，点这里查看手动安装入口</summary>

- **Antigravity 版手动方式**：解压后直接双击 `install.cmd`（无需自己配环境），详细说明见 [antigravity/README.md](./antigravity/README.md)。
- **ChatGPT 网页版手动方式**：解压后先双击 `check-env.cmd` 核对缺失项，再按保姆级图文流程操作，详见 [chatgpt/README.md](./chatgpt/README.md)。
- **Codex 试用版手动方式**：见 [codex/README.md](./codex/README.md)。

</details>

---

## 二、各版本有什么区别？

Codex 试用版是手动指定阅读区、单次发送；下表比较已发行的两种自动同步版本：

| 对比项 | `antigravity/`（小笨笨同频 · 反重力版） | `chatgpt/`（小笨笨同频 · ChatGPT 网页版 · V0.55） |
|---|---|---|
| **适用人群** | 使用 **Google Antigravity 桌面端（Windows）** 的用户 | 使用 **网页版 ChatGPT（Chrome / Edge，Windows）** 的用户 |
| **工作原理** | Antigravity 原生 `PreInvocation` 本地钩子 + Windows UIA | 独立 WPF 桌面端 + 本地 MCP Server + OpenAI Tunnel + ChatGPT MCP App 卡片 |
| **额外依赖** | **零依赖**（Windows 自带 .NET Framework 4.x 即可） | Python 3.10+、Node.js 20+、OpenAI `tunnel-client.exe` |
| **是否需要隧道 / 配对码** | **不需要** | 需要（OpenAI Tunnel ID + Runtime Key + 首次 8 位配对码） |
| **是否需要手动绑定窗口** | **不需要**（装完即自动感知当前窗口与侧栏文档） | 首次需拖动按钮到聊天区绑定（支持**同窗多标签**与多独立窗口） |
| **同步给 AI 的内容** | 滚动位置、约第几屏、停留轨迹与方向 + **视口上/中/下三段简短可见文字锚点**（纯本机注入，不联网） | **严格零正文**：仅同步滚动位置%、可视比例%、距底屏数、近似区域宽高、停留与回看轨迹（不读标题、URL、正文或屏幕坐标） |

---

## 三、设计哲学与仓库结构

1. **帮助理解，而非假装读心**：所有注入上下文末尾都自带护栏——“仅作阅读位置参考，非视线追踪；未问不报数”，避免 AI 刻意炫耀百分比或臆测你在看哪一个字。
2. **`📡` 实时状态验真尾标**：只要同频在线并确实收到本轮同步信号，AI 会在每次回复的**最末尾**附上一个 **`📡`** 小图标；看到 `📡`，就说明同频正开着，可以放心往上滑滚轮或开语音聊。
3. **绝不越界与防串台**：切到其他窗口/标签页立刻暂停并清空上下文；未确认绑定绝不乱发读数。
4. **零额外付费 API**：各版本直接复用你已有的 Antigravity 或 ChatGPT 订阅能力，无需租用任何服务器。

```text
xiaobunben-shared-focus/
├── README.md                 # 本总览说明与下载入口
├── LICENSE                   # MIT 开源许可证（自研代码部分）
├── THIRD_PARTY_NOTICES.md    # 第三方组件与上游许可证声明
├── antigravity/              # Antigravity（反重力）桌面端版本（零依赖 + 请AI帮我安装.md）
├── chatgpt/                  # ChatGPT 网页版版本（V0.55 + 请AI帮我安装.md）
└── codex/                    # Windows 本地发送钩子（试用）
```

## 开源协议

本项目自研源码采用 [MIT License](./LICENSE)。`chatgpt/` 目录下引用的第三方组件遵循其各自原始开源许可证，详见 [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md)。
