# Rivo Launcher

面向 AI 新手的桌面启动器。打开后先在系统浏览器登录 [rivoapi.ai](https://rivoapi.ai)，站点自动创建（或复用）名为 `Rivo Launcher` 的密钥，再一次接入官方 ChatGPT 和 Claude。

- macOS：官方 ChatGPT.app（Codex 模式）+ Claude Desktop + Claude Code
- Windows：官方 ChatGPT（Codex 模式）+ Claude Code

源码：https://github.com/MangoLabsStudio/rivo-launcher

## 当前流程

1. 打开助手后用系统浏览器登录 `https://rivoapi.ai/sign-in?from=launcher`。Google 和邮箱都在浏览器里完成。
2. 登录后站点把钥匙交回 `rivo-launcher://auth`。不用粘贴。
3. 启动器读取 `https://api.rivoapi.ai/v1/models`，显示带旋转进度和阶段状态的一键安装过程。
4. 已有 Key 仍可在登录页展开手动粘贴。

## 目录

- `macos/` — SwiftUI `.app`，`./build.sh`
- `windows/` — WinForms / .NET Framework 4.8，`build.ps1 -Package`

## 发布包

打 `v*` tag 后，GitHub Actions 会同时编 macOS 和 Windows，并挂到同一个 Release。

- macOS：一个 Universal zip，里面同时有 `arm64` 和 `x86_64`。Apple Silicon 和 Intel 都用这一份。
- Windows：一个 AnyCPU 安装包。x64 原生跑；ARM64 的 Windows 11 走 64 位兼容。ChatGPT 桌面版本身只要 64 位系统，所以不单独发 32 位 x86 包。

本机构造：

```bash
cd macos
./build.sh
```

```powershell
cd windows
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Package
```

产物：

- `macos/dist/Rivo-Launcher-1.0.0-macOS.zip`
- `windows/dist/Rivo Launcher Setup.exe`
- `windows/dist/Rivo-Launcher-1.0.0-Windows.zip`

当前 macOS 包是 ad-hoc 签名。正式分发还需要 Developer ID 公证。

## 使用边界

- 新账号由 Rivo 站点发放体验余额；启动器本身不内置可被批量薅取的 Key。
- 默认通过 `/v1/models` 验证 Key，不在安装阶段调用付费模型。
- 本软件不是 OpenAI 或 Anthropic 官方产品。
