# OpenAI `tunnel-client.exe` 放置说明

出于开源分发体积与第三方二进制规范，本仓库不包含 `tunnel-client.exe`（约 26.5 MB）可执行文件。

请按以下步骤自行获取并放置到本目录：

1. 从 OpenAI 官方发布渠道下载 Windows 64 位版本 **`tunnel-client.exe`（v0.0.20）**。
2. 将其放入本目录：`chatgpt/runtime/tunnel-client/tunnel-client.exe`。
3. 校验文件 SHA-256（程序启动时也会自动校验）：
   ```powershell
   Get-FileHash .\tunnel-client.exe -Algorithm SHA256
   ```
   期望值（v0.0.20）：
   `92812D43CBBF030F2BEE30D9AD1BEF26884DCF12D2CCAEFC60C40FA8122501DB`

本目录下的 `LICENSE` 与 `NOTICE` 为 `tunnel-client` 上游 Apache-2.0 原始授权声明，请完整保留。
