# Rivo Launcher

面向 AI 新手的桌面启动器。打开后先在系统浏览器登录 [rivoapi.ai](https://rivoapi.ai)，站点自动创建（或复用）名为 `Rivo Launcher` 的密钥，再一次接入官方 ChatGPT 和 Claude。

- macOS：官方 ChatGPT.app（Codex 模式）+ Claude Desktop + Claude Code
- Windows：官方 ChatGPT（Codex 模式）+ Claude Code

源码：https://github.com/MangoLabsStudio/rivo-launcher

## 当前流程

1. 打开助手后用系统浏览器登录 `https://rivoapi.ai/sign-in?from=launcher`。Google 和邮箱都在浏览器里完成。
2. 登录后站点把钥匙交回 `rivo-launcher://auth`。不用粘贴。
3. 启动器读取 `https://api.rivoapi.ai/v1/models`，一次写入官方应用。
4. 已有 Key 仍可在登录页展开手动粘贴。

## 目录

- `macos/` — SwiftUI `.app`，`./build.sh`
- `windows/` — WinForms / .NET Framework 4.8，`build.ps1 -Package`

## 构建

macOS 14+：

```bash
cd macos
./build.sh
```

产物：`macos/dist/Rivo Launcher.app` 和 `macos/dist/Rivo-Launcher-1.0.0-macOS.zip`。当前包是 ad-hoc 签名。

Windows 10/11 64 位（需要本机已有的 .NET Framework 4.8）：

```powershell
cd windows
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Package
```

产物：`windows/dist/Rivo Launcher Setup.exe` 和 `windows/dist/Rivo Launcher.exe`。

## 使用边界

- 新账号由 Rivo 站点发放体验余额；启动器本身不内置可被批量薅取的 Key。
- 默认通过 `/v1/models` 验证 Key，不在安装阶段调用付费模型。
- 本软件不是 OpenAI 或 Anthropic 官方产品。
