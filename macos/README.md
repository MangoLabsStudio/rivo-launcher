# Rivo Launcher for macOS

面向 AI 新手的 Mac 桌面安装器。登录后显示图形化五阶段安装进度，自动完成官方
ChatGPT.app（Codex 模式）、官方 Claude.app、Claude Code，以及已有 Cursor、
Gemini CLI、Cline 的旧鉴权迁移与中转站配置。

Windows 对照实现：`../windows/`。产品规则相同，平台桥不同。

## 当前流程

1. 打开助手后用系统浏览器登录 `https://rivoapi.ai/sign-in?from=launcher`。Google 和邮箱都在浏览器里完成。登录后站点把钥匙交回 `rivo-launcher://auth`，自动创建（或复用）名为 `Rivo Launcher` 的密钥，读取 `https://api.rivoapi.ai/v1/models`，并一次接入官方 ChatGPT 和 Claude。不用粘贴，也不用再点一次配置。
2. 已有 Key 仍可在登录页展开手动粘贴后点下一步。验证时读取 `/v1/models`，不用填模型。目录里有的模型这把 Key 都能打。
3. 默认组合会安装 ChatGPT 和 Claude Desktop 并写入配置；打开 ChatGPT 或 Claude 即可切换。Claude Code 可单独选择并安装。站点也可以用 `rivo-launcher://auth?key=` 回跳，回跳后同样自动配置。
4. 手动选其他客户端时，点“一键配置”。启动器准备官方 Codex CLI，由 Codex CLI 完成扫描、备份、旧鉴权清理、客户端安装更新、配置写入和桌面入口。
5. Codex CLI 失败时回退到确定性安装与清理流程。
6. 两个主界面都提供“一键删除启动器”。

启动器凭据与客户端凭据分开保存。Key 写入 macOS 钥匙串，不进明文配置。

## Mac 平台桥

- Key：钥匙串 `ai.rivo.launcher`，由 `/bin/bash` helper 读取。
- ChatGPT：优先 `https://api.erisedai.com/launcher/macos` 的 darwin zip，官方 `persistent.oaistatic.com` 仅作备用；优先 `/Applications`，失败则 `~/Applications`。写入 `~/.codex/config.toml`，官方 ChatGPT.app 的 Codex 模式会读这份配置。
- Claude Desktop：读取 Anthropic 官方 `downloads.claude.ai/releases/darwin/universal/RELEASES.json`，下载当前 Universal ZIP 并安装到 `/Applications/Claude.app`，无权限时回退到 `~/Applications/Claude.app`。写入 `~/Library/Application Support/Claude-3p/configLibrary` 的 Rivo gateway 配置，并保留一份 Anthropic 官方 profile，便于在 Claude.app 里切回去。
- Claude Code：按当前 CPU 架构选择官方二进制，优先启动器镜像，安装到 `~/.local/bin/claude`；官方 `downloads.claude.ai` 作为备用，并校验 SHA-256。
- Codex CLI：优先启动器镜像的官方 `codex-package` 0.170.0，隔离安装在 Application Support，包含 `codex` 和 `codex-code-mode-host`；GitHub / `releases.openai.com` 仅作备用。
- 从零安装不需要 VPN。模型调用走 `api.rivoapi.ai`。安装包镜像仍在 `api.erisedai.com/launcher/macos`。
- 旧登录清理：`~/.codex`、`~/.claude`、shell profile、钥匙串；不碰注册表、WSL、WinGet。
- 卸载只删启动器、钥匙串条目、启动器桌面入口和 Application Support；不删 ChatGPT / Claude Code / 客户端配置。

### 客户端范围

- 自动下载安装：ChatGPT、Claude Desktop、Claude Code、OpenCode、T3 Code。
- 仅自动配置：Cursor、Gemini CLI、Cline。
- T3 Code 是控制面：写入 `~/.t3/userdata/settings.json` 的 Rivo Claude / Rivo Codex 实例，并把 Codex 连到独立的 `~/.codex-rivo`。它会驱动本机已有的 Claude Code、Codex 或 OpenCode，不会在只勾选 T3 时强行安装 ChatGPT 或 Claude Code。

## 构建

需要 macOS 14+ 和 Command Line Tools（`swiftc`、`sips`、`iconutil`）。
当前环境的 SwiftPM 无法编译 `Package.swift`（PackageDescription 链接器不匹配），`build.sh` 直接用 `swiftc` 打 `.app`。

CLT 6.1.2 同时带了 `module.modulemap` 和 `bridging.modulemap`，都会定义 `SwiftBridging`，直接 `swiftc` 会编不过 `Foundation`。`build.sh` 会建一份只保留 `bridging.modulemap` 的 shadow `resource-dir`（`.swift-overlay/`，不进 git）。有完整 Xcode 时一般不需要这份 overlay。

```bash
./build.sh
```

产物位于 `dist/`：

- `Rivo Launcher.app`（Universal：`arm64` + `x86_64`）
- `Rivo-Launcher-1.0.2-macOS.zip`
- `self-test.log`

单独跑自检：

```bash
./dist/Rivo\ Launcher.app/Contents/MacOS/ErisedAILauncher --self-test
```

当前包是 ad-hoc 签名。正式分发还需要 Developer ID 公证，否则 Gatekeeper 会提示未知开发者。

## 技术要求

- macOS 14 或更高，64 位。
- 不需要管理员权限；若无法写入 `/Applications`，ChatGPT 和 Claude Desktop 会装到 `~/Applications`。
- 不需要用户预先安装 Node.js、npm 或 Homebrew。

## 使用边界

- 新账号由 Rivo 站点发放体验余额；启动器本身不内置可被批量薅取的 Key。
- 默认通过 `/v1/models` 验证 Key，不在安装阶段调用付费模型。
- 本软件不是 OpenAI 或 Anthropic 官方产品。
