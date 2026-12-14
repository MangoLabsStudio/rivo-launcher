# Rivo Launcher for Windows

面向 AI 新手的 Windows 桌面安装器。打开后先在系统浏览器登录 Rivo，站点自动创建密钥，再一次接入官方 ChatGPT（Codex 模式）和 Claude Code。

Mac 对照实现：`../macos/`。产品规则相同，平台桥不同。

Windows 版自动下载、安装、更新和配置：

- ChatGPT 桌面版 / Codex
- Claude Code
- WorkBuddy（只写入自定义模型配置，需先自行安装）

启动器只提供这三个接入场景，默认勾选 ChatGPT 和 Claude Code。Claude Desktop、Cursor、Gemini CLI、Cline、Kilo Code、OpenCode、T3 Code 的适配代码仍保留，但界面不再提供。

## 当前流程

1. 打开助手后用系统浏览器登录 `https://rivoapi.ai/sign-in?from=launcher`。Google 和邮箱都在浏览器里完成。登录后站点把钥匙交回 `rivo-launcher://auth`，自动创建（或复用）名为 `Rivo Launcher` 的密钥，读取 `https://api.rivoapi.ai/v1/models`，并一次接入官方 ChatGPT 和 Claude Code。安装过程会显示旋转进度、当前步骤和累计等待时间。
2. 已有 Key 仍可在登录页展开手动粘贴后点下一步。验证时读取 `/v1/models`，不用填模型。目录里有的模型这把 Key 都能打。
3. 安装过程显示旋转进度、当前步骤、进度条和累计等待时间；完成后写入 ChatGPT 与 Claude Code 配置。
4. Codex CLI 失败时回退到确定性安装与清理流程。
5. 两个主界面都提供“一键删除启动器”。

启动器凭据与客户端凭据分开保存。Key 用 Windows DPAPI 按当前用户加密。

## Windows 平台桥

- 登录：`Process.Start` 打开系统默认浏览器。站点握手与 Mac 相同，回跳 `rivo-launcher://auth?key=&origin=`。
- 协议：安装时和每次启动都向 `HKCU\Software\Classes\rivo-launcher` 注册；旧方案 `erised-launcher` 仍能解析。单实例用互斥量 + 命名管道把回跳交给已打开的窗口。
- ChatGPT：WinGet / Microsoft Store 官方 MSIX。写入 `%USERPROFILE%\.codex\config.toml`。
- Claude Code：优先官方 WinGet 包 `Anthropic.ClaudeCode`，失败时走 `downloads.claude.ai`。
- Codex CLI：隔离安装在 `%LOCALAPPDATA%\FastAgent\tools\codex-cli`，负责扫描、备份、旧鉴权清理。
- 卸载只删启动器、本地 Key、启动器快捷方式和协议注册；不删 ChatGPT / Claude Code / 客户端配置。

本机是 macOS 时编不出 WinForms EXE。请在 64 位 Windows 10/11 上执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Package
```

## 构建

需要 Windows 10/11 64 位和已内置的 .NET Framework 4.8（`csc.exe`）。

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Package
```

产物位于 `dist/`：

- `Rivo Launcher Setup.exe`：发给小白用户的一键安装程序。AnyCPU，覆盖 64 位 x64 和 ARM64 Windows。
- `Rivo Launcher.exe`：可直接双击运行。
- `Rivo-Launcher-1.0.2-Windows.zip`：发给用户的完整压缩包。
- `self-test.log`：构建自检结果。
- `setup-self-test.log`：安装程序自检结果。

提交 PR 时，Windows 包会由 `windows-2022` runner 构建并运行自检；打 `v*` tag 时才会与 macOS Universal zip 一起挂到 Release。

单独跑自检：

```powershell
.\dist\"Rivo Launcher.exe" --self-test
```

当前包未做商业代码签名。Windows SmartScreen 可能显示“未知发布者”。

## 技术要求

- Windows 10/11 64 位。
- 已内置的 .NET Framework 4.8。
- 不需要管理员权限。
- 不需要用户预先安装 Node.js、npm 或终端环境。

## 安装、卸载与重装

1. 双击 `Rivo Launcher Setup.exe`，安装完成后会自动打开启动器并弹出系统浏览器登录页。
2. 卸载时可点击任意主界面左下角的“一键删除启动器”，也可以从 Windows“设置 → 应用 → 已安装的应用”卸载。
3. 卸载会清除启动器程序、本地 API Key、连接设置、缓存、日志、启动器快捷方式、登录回跳协议和卸载注册信息。
4. 卸载不会卸载 ChatGPT / Claude Code / WorkBuddy，会保留它们的桌面快捷方式，也不会修改它们的 `config.toml`、`settings.json` 或 `~/.workbuddy/models.json`。

## 使用边界

- 新账号由 Rivo 站点发放体验余额；启动器本身不内置可被批量薅取的 Key。
- 默认通过 `/v1/models` 验证 Key，不在安装阶段调用付费模型。
- 本软件不是 OpenAI 或 Anthropic 官方产品。
- 模型能力、工具调用兼容性和计费以 Rivo 控制台和对应模型说明为准。

## 安全设计

- Rivo API Key 通过 Windows DPAPI 按当前用户加密。
- ChatGPT 的 Codex 模式与 Claude Code 都通过本机读取组件获取 Key，不在配置文件中保存明文。
- 安装日志会过滤 API Key。
- 最近一次安装日志保存在 `%LOCALAPPDATA%\FastAgent\last-install.log`。
- 中转站模式下，软件只把用户输入的 URL、Key 和模型写入本机配置，不会把 Key 上传到启动器自有服务器。

## 已知限制

- 当前构建未做商业代码签名，Windows SmartScreen 可能显示“未知发布者”。
- Windows 官方包与 Mac 一致：ChatGPT 桌面版 + Claude Code，外加 WorkBuddy 的模型配置。
- Windows Credential Manager 中的已识别 Codex/Claude 凭据会通过官方 logout 或 `cmdkey` 清理；这类系统凭据无法从文件备份还原。
