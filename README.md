# Rivo Launcher

面向 AI 新手的桌面启动器。打开后先在系统浏览器登录 [rivoapi.ai](https://rivoapi.ai)，站点自动创建（或复用）名为 `Rivo Launcher` 的密钥，再自动完成客户端下载、安装、旧鉴权清理和连接配置。

## 平台能力

| 客户端 | Windows | macOS |
| --- | --- | --- |
| Codex（ChatGPT 桌面版 + Codex CLI） | 自动安装、更新和配置 | 自动安装、更新和配置 |
| Claude Code | 自动安装、更新和配置 | 自动安装、更新和配置 |
| WorkBuddy | 写入自定义模型配置 | 写入自定义模型配置 |

启动器只提供这三个接入场景。WorkBuddy 没有可用的静默安装包，需要用户先从 [workbuddy.ai](https://www.workbuddy.ai/) 安装；启动器负责把中转站写进 `~/.workbuddy/models.json`（`vendor` 为 `OpenAI`，`url` 为完整的 `/v1/chat/completions` 地址）。

Claude Desktop、Cursor、Gemini CLI、Cline、Kilo Code、OpenCode、T3 Code 的适配代码仍在仓库里，但已经不在界面上提供，也不会再写入配置。

源码：https://github.com/MangoLabsStudio/rivo-launcher

## 当前流程

1. 打开助手后用系统浏览器登录 `https://rivoapi.ai/sign-in?from=launcher`。Google 和邮箱都在浏览器里完成。
2. 登录后站点把钥匙交回 `rivo-launcher://auth`。不用粘贴。
3. 启动器读取 `https://api.rivoapi.ai/v1/models`，显示旋转进度、当前步骤、阶段状态和累计等待时间。
4. 官方 Codex CLI 扫描并备份旧配置，清理会覆盖新连接的旧登录、环境变量、注册表 / 钥匙串和客户端缓存。
5. 完成后自动创建桌面入口；打开 ChatGPT 或 Claude 即可切换。
6. 已有 Key 仍可在登录页展开手动粘贴。

## 目录

- `macos/` — SwiftUI `.app`，`./build.sh`
- `windows/` — WinForms / .NET Framework 4.8，`build.ps1 -Package`

## 发布包

提交 PR 时，GitHub Actions 会构建 macOS 和 Windows 并运行自检，但不会发布文件。打 `v*` tag 后，两个平台产物会挂到同一个 Release。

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

- `macos/dist/Rivo-Launcher-1.0.2-macOS.zip`
- `windows/dist/Rivo Launcher Setup.exe`
- `windows/dist/Rivo-Launcher-1.0.2-Windows.zip`

当前 macOS 包是 ad-hoc 签名。正式分发还需要 Developer ID 公证。

## 客户端下载来源

- ChatGPT：Windows 使用官方 WinGet / Microsoft Store 包；macOS 使用官方 Codex 应用包及启动器镜像。
- Claude Desktop：macOS 读取 `https://downloads.claude.ai/releases/darwin/universal/RELEASES.json`，下载当前 Universal ZIP，并校验 Bundle ID 和代码签名。
- Claude Code：优先使用启动器镜像，官方 `downloads.claude.ai` 作为备用，并按架构校验 SHA-256。
- Codex CLI：使用官方隔离安装包，仅用于固定目标接入任务。

## 使用边界

- 新账号由 Rivo 站点发放体验余额；启动器本身不内置可被批量薅取的 Key。
- 默认通过 `/v1/models` 验证 Key，不在安装阶段调用付费模型。
- 本软件不是 OpenAI 或 Anthropic 官方产品。
- Cursor、Gemini CLI 和 Cline 的 macOS 入口只写配置，不负责下载应用或扩展。
