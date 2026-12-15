import SwiftUI

enum AppLanguage: String, CaseIterable, Identifiable {
    case english = "en"
    case chinese = "zh"

    var id: String { rawValue }

    var label: String {
        switch self {
        case .english: return "EN"
        case .chinese: return "中文"
        }
    }
}

final class L10n: ObservableObject {
    static let shared = L10n()
    static let defaultsKey = "rivo.launcher.language"

    @Published var language: AppLanguage {
        didSet {
            UserDefaults.standard.set(language.rawValue, forKey: Self.defaultsKey)
        }
    }

    private init() {
        if let raw = UserDefaults.standard.string(forKey: Self.defaultsKey),
           let saved = AppLanguage(rawValue: raw) {
            language = saved
        } else {
            language = .english
        }
    }

    var locale: Locale {
        language == .english ? Locale(identifier: "en") : Locale(identifier: "zh-Hans")
    }

    func t(_ key: String) -> String {
        let table = language == .english ? Self.en : Self.zh
        return table[key] ?? Self.en[key] ?? key
    }

    func format(_ key: String, _ args: CVarArg...) -> String {
        String(format: t(key), locale: locale, arguments: args)
    }

    func error(_ key: String, _ args: CVarArg...) -> UserFacingError {
        if args.isEmpty {
            return UserFacingError(message: t(key))
        }
        return UserFacingError(message: String(format: t(key), locale: locale, arguments: args))
    }

    func join(_ names: [String]) -> String {
        if names.isEmpty { return "" }
        if names.count == 1 { return names[0] }
        if language == .chinese {
            return names.dropLast().joined(separator: "、") + " 和 " + names.last!
        }
        if names.count == 2 { return "\(names[0]) and \(names[1])" }
        return names.dropLast().joined(separator: ", ") + ", and " + names.last!
    }

    var faqItems: [(String, String)] {
        language == .english ? Self.faqEn : Self.faqZh
    }

    static func looksLikeDownloadProgress(_ line: String) -> Bool {
        ["下载进度", "正在下载", "Download progress", "Downloading"].contains { line.contains($0) }
    }

    private static let en: [String: String] = [
        "access.eyebrow": "RIVO · STEP 1",
        "access.title": "Sign in to Rivo",
        "access.subtitle": "The launcher opens rivoapi.ai in your system browser. Finish Google or email there. After sign-in, the browser returns a key to this app.",
        "access.browser.title": "Opening sign-in in your browser",
        "access.browser.body": "Use your usual browser. When you finish, it hands the key back to Rivo Launcher.",
        "access.paste.hint": "You can paste an existing key. After you sign in to Rivo, the launcher creates one for you.",
        "access.relay": "API URL",
        "access.key": "Key",
        "access.key.placeholder": "Paste a key if you already have one",
        "access.delete": "Delete launcher",
        "access.faq": "FAQ",
        "access.paste": "I already have a key",
        "access.paste.hide": "Hide paste fields",
        "access.reopen": "Reopen browser",
        "access.next": "Next: choose clients  →",
        "access.verifying": "Checking key…",
        "status.open.login": "Open the launcher, then sign in to Rivo in your system browser. After sign-in it creates a key.",
        "status.opening.login": "Opening your system browser to sign in to Rivo. After sign-in it creates a key and continues.",
        "status.browser.opened": "Browser opened. Finish Google or email there. The launcher comes back automatically.",
        "status.browser.failed": "Could not open your system browser. Check the default browser and try again.",
        "status.logged.in": "Signed in. Creating a key…",
        "status.key.ready": "Key is ready. Choose the clients to connect.",
        "status.callback.bad": "The key from the site callback is incomplete.",
        "status.checking.key": "Checking the key and available models…",
        "status.key.models": "This key can call %d models. Select clients, then connect. Default GPT %@, Claude %@.",
        "status.select.one": "Select at least one client, or enter a custom one.",
        "status.installing": "Installing and configuring %@",
        "status.done": "Done. Desktop shortcuts are ready. Open %@ to start.",
        "status.done.warn": "Done. Desktop shortcuts are ready. %@ (%@)",
        "status.uninstalled": "Launcher removed. ChatGPT and Claude Code stay on this Mac.",
        "status.already": "%@ is already connected. You can change the selection and connect again.",
        "status.selected.empty": "Select a client, or enter a custom one.",
        "status.selected.ready": "%@ is already connected.",
        "status.selected.will": "Only selected clients will be connected: %@.",
        "status.running": "Detected %@ still running. Quit completely, then click Connect.",
        "configure.eyebrow": "RIVO LAUNCHER · STEP 2",
        "configure.eyebrow.done": "RIVO LAUNCHER · DONE",
        "configure.title": "Choose clients",
        "configure.title.done": "Install complete",
        "configure.sub": "Cards are multi-select. Click to check, click again to clear. Only selected clients are installed or rewritten.",
        "configure.sub.done": "%@ is ready. Change the checks, then connect again if you want a different set.",
        "configure.busy": "Connecting…",
        "configure.quit.first": "Quit the running apps first",
        "configure.pick": "Choose apps to connect",
        "configure.connect": "Connect %@",
        "configure.connect.one": "Connect %@",
        "configure.open": "Open %@",
        "configure.key.hint": "Uses the key just verified. Models come from the catalog. GPT and Claude each get one default; you can change them in the app.",
        "configure.switch.account": "Sign in with another Rivo account",
        "configure.again": "Configure again",
        "guide.title": "Before you install",
        "guide.time": "Usually 3–10 minutes",
        "guide.wifi": "Stay online. The first install may download hundreds of MB and usually takes 3–10 minutes.",
        "guide.lock": "Old auth is backed up and cleaned. Chats, projects, workspaces, MCP, and normal settings stay.",
        "guide.install": "Missing items are installed for you: Codex (ChatGPT desktop), Claude Code. WorkBuddy is configured but has to be installed from workbuddy.ai first.",
        "guide.config": "If a selected client is missing, the launcher downloads it, then writes config. Codex chats that were created before you connected keep their original provider, so start a new chat after connecting.",
        "configure.custom": "Other client",
        "configure.custom.placeholder": "e.g. Crush, Aider, Goose",
        "configure.custom.hint": "Optional. Codex CLI writes OpenAI-compatible config for this name. Known cards above are configured directly.",
        "configure.clients.hint": "Pick one or more. The launcher writes your Rivo key into each client.",
        "step.custom.running": "Configuring %@ with Codex CLI",
        "step.custom.done": "%@ config written by Codex CLI",
        "warn.custom.codex": "No Codex CLI on this Mac, so %@ was not configured. Connect ChatGPT first or install Codex CLI, then configure again.",
        "warn.custom.codex.short": "Codex CLI not found; custom client skipped",
        "warn.custom.fail": "Codex CLI did not finish %@: %@",
        "warn.custom.fail.short": "%@ not configured",
        "guide.stay": "Do not close this window or click Connect again while it is running.",
        "complete.title": "Desktop shortcuts are ready",
        "complete.body": "Double-click %@ on the desktop. The Rivo API URL, key, and models are already written. You do not need to paste them again.",
        "complete.refresh": "If the desktop is empty, refresh it or wait a few seconds.",
        "complete.launch": "Launch",
        "activity.title": "Installing selected clients",
        "activity.waited": "Elapsed %@",
        "activity.s0": "Verify sign-in and models",
        "activity.s1": "Prepare installers",
        "activity.s2": "Install or update clients",
        "activity.s3": "Clean and write config",
        "activity.s4": "Create desktop shortcuts",
        "faq.eyebrow": "RIVO LAUNCHER · HELP",
        "faq.title": "FAQ and fixes",
        "faq.sub": "Start here. Most install and sign-in issues have a direct step.",
        "faq.logs": "Open log folder",
        "faq.back": "Back to Rivo Launcher",
        "uninstall.eyebrow": "UNINSTALL",
        "uninstall.title": "Remove the launcher",
        "uninstall.sub": "This only deletes Rivo Launcher. ChatGPT, Claude Code, and their configs stay.",
        "uninstall.will": "Will remove",
        "uninstall.will.body": "The launcher app, launcher/client keys in Keychain, local settings, cache, logs, and the launcher desktop shortcut.",
        "uninstall.wont": "Will keep",
        "uninstall.wont.body": "ChatGPT.app, Claude Code, ~/.codex, ~/.claude, and those clients' desktop shortcuts.",
        "uninstall.confirm": "I confirm deleting the launcher",
        "uninstall.back": "Back",
        "uninstall.go": "Uninstall launcher",
        "reveal.show": "Show",
        "reveal.hide": "Hide",
        "step.scan": "Scanning local clients and old sign-in conflicts",
        "step.install.chatgpt": "Installing ChatGPT desktop",
        "step.ready.chatgpt": "ChatGPT desktop is ready",
        "step.skip.chatgpt": "ChatGPT not selected",
        "step.install.claude": "Installing Claude Code",
        "step.ready.claude": "Claude Code is ready",
        "step.skip.claude": "Claude Code not selected",
        "step.found.workbuddy": "WorkBuddy found",
        "step.skip.workbuddy": "WorkBuddy not selected",
        "step.found.desktop": "Claude Desktop found",
        "step.install.desktop": "Downloading and installing Claude Desktop",
        "step.ready.desktop": "Claude Desktop installed",
        "step.write.config": "Writing connection settings",
        "step.config.done": "Client connection settings are done",
        "step.install.cursor": "Downloading Cursor",
        "step.ready.cursor": "Cursor is ready",
        "step.install.gemini": "Downloading Gemini CLI",
        "step.ready.gemini": "Gemini CLI is ready",
        "step.install.opencode": "Downloading OpenCode",
        "step.ready.opencode": "OpenCode is ready",
        "step.install.t3": "Downloading T3 Code",
        "step.ready.t3": "T3 Code is ready",
        "step.install.cline": "Downloading Cline",
        "step.ready.cline": "Cline is ready",
        "step.install.kilo": "Downloading Kilo Code",
        "step.ready.kilo": "Kilo Code is ready",
        "warn.install.fail": "Could not download %@: %@",
        "warn.install.fail.short": "%@ download skipped",
        "step.key.saved": "Client key verified and saved to Keychain",
        "step.shortcuts": "Desktop shortcuts are ready",
        "step.failed": "This step did not finish",
        "step.cleanup.partial": "Old sign-in cleanup did not finish completely: %@",
        "err.select.one": "Select at least one client, or enter a custom client.",
        "err.incomplete": "The API key is incomplete. Copy it again and retry.",
        "err.not.connected": "The launcher is not connected yet. Finish sign-in first.",
        "err.op.failed": "The operation did not finish. Check the network and retry.",
        "err.origin": "The API URL is invalid.",
        "err.origin.https": "The API URL must be a full HTTPS address.",
        "err.origin.http": "Public relays must use HTTPS. Only localhost may use HTTP.",
        "err.origin.format": "The API URL format is incorrect.",
        "err.timeout": "Timed out connecting to Rivo. Check the network and retry.",
        "err.connect": "Could not reach Rivo. Check the network or proxy and retry.",
        "err.verify": "Rivo could not verify the key. Try again shortly.",
        "err.forbidden": "This Rivo API key is invalid, or the account has no model access.",
        "err.busy": "Rivo is rate-limiting requests. Try again shortly.",
        "err.no.models": "The key works, but this account has no available models.",
        "err.model.missing": "This key cannot call model %@. Pick another model.",
        "err.model.chars": "Model name cannot contain spaces, quotes, or control characters.",
        "err.quit.cursor": "Quit Cursor completely, then click Connect.",
        "err.quit.desktop": "Quit Claude Desktop completely, then click Connect.",
        "err.config.json": "Existing %@ settings are not valid JSON. Install stopped so that file is not overwritten.",
        "chatgpt.found": "Found ChatGPT desktop: %@",
        "chatgpt.downloading": "Downloading ChatGPT desktop…",
        "chatgpt.downloading.ver": "Downloading ChatGPT %@…",
        "chatgpt.progress": "ChatGPT download progress %d%%",
        "chatgpt.unzip.fail": "Could not unzip the ChatGPT package. Try again shortly.",
        "chatgpt.missing.app": "Download finished, but ChatGPT.app was not found.",
        "chatgpt.installed": "ChatGPT installed at %@",
        "claude.progress": "Claude Code download progress %d%%",
        "desktop.progress": "Claude Desktop download progress %d%%",
        "desktop.downloading": "Downloading Claude Desktop %@…",
        "warn.cursor.missing": "Cursor is not installed yet. Config is written; install Cursor to use it.",
        "warn.gemini.missing": "Gemini CLI was not found. Config and a PATH wrapper are written; install the official CLI, then use the Gemini CLI desktop shortcut.",
        "err.gemini.launch": "Gemini CLI has no Rivo key yet. Connect Gemini CLI in Rivo Launcher first.",
        "warn.opencode.missing": "OpenCode was not found. Config is written; install OpenCode to use it.",
        "warn.t3.missing": "T3 Code was not found. Config is written; install T3 Code to use it.",
        "warn.t3.agents": "T3 Code is a control plane. Install Claude Code, ChatGPT/Codex, or OpenCode so T3 has an agent to drive.",
        "warn.desktop.missing": "Claude Desktop is not installed yet. Config is written; install Claude.app to use it.",
        "warn.workbuddy.missing": "WorkBuddy is not installed yet. Model config is written; install WorkBuddy to use it.",
        "warn.workbuddy.install": "Install WorkBuddy from workbuddy.ai, then configure again.",
        "warn.desktop.fail": "Claude Desktop config did not finish: %@"
    ]

    private static let zh: [String: String] = [
        "access.eyebrow": "RIVO · 第一步",
        "access.title": "登录 Rivo",
        "access.subtitle": "打开助手后先在系统浏览器登录 rivoapi.ai。Google 和邮箱都在浏览器里完成。登录后会自动回到启动器。",
        "access.browser.title": "正在系统浏览器里打开登录页",
        "access.browser.body": "用你平时的浏览器登录。登录完成后浏览器会把钥匙交回启动器。",
        "access.paste.hint": "已有 Key 可以粘贴。登录 Rivo 后不用填，会自动创建。",
        "access.relay": "API 地址",
        "access.key": "Key",
        "access.key.placeholder": "已有 Key 可以粘贴，登录后不用填",
        "access.delete": "一键删除启动器",
        "access.faq": "常见问题",
        "access.paste": "已有 Key，手动粘贴",
        "access.paste.hide": "收起手动粘贴",
        "access.reopen": "重新打开系统浏览器",
        "access.next": "下一步：选择客户端  →",
        "access.verifying": "正在验证 Key…",
        "status.open.login": "打开助手后先在系统浏览器登录 Rivo。登录后会自动创建密钥。",
        "status.opening.login": "正在打开系统浏览器登录 Rivo。登录完成后会自动创建密钥并配置。",
        "status.browser.opened": "已打开系统浏览器。Google 和邮箱都在浏览器里完成。登录后会自动回到启动器。",
        "status.browser.failed": "无法打开系统浏览器，请检查默认浏览器后重试。",
        "status.logged.in": "已登录，正在创建密钥…",
        "status.key.ready": "密钥已就绪，请选择要接入的客户端。",
        "status.callback.bad": "站点回跳的 Key 不完整。",
        "status.checking.key": "正在验证 Key 和可用模型…",
        "status.key.models": "这把 Key 可打 %d 个模型。勾选要接入的客户端，再点一键配置。默认 GPT %@，Claude %@。",
        "status.select.one": "请至少选择一个客户端，或填写自定义客户端。",
        "status.installing": "正在安装并配置 %@",
        "status.done": "接入完成，桌面入口已创建。打开 %@ 即可使用。",
        "status.done.warn": "接入完成，桌面入口已创建。%@（%@）",
        "status.uninstalled": "启动器已删除。ChatGPT 和 Claude Code 仍保留。",
        "status.already": "%@ 已接入。也可以改选其他客户端后再配置。",
        "status.selected.empty": "请勾选客户端，或填写自定义客户端。",
        "status.selected.ready": "%@ 已经配好。",
        "status.selected.will": "只会接入勾选的客户端：%@。",
        "status.running": "检测到 %@ 正在运行。请完全退出后再点击一键配置。",
        "configure.eyebrow": "RIVO LAUNCHER · 第二步",
        "configure.eyebrow.done": "RIVO LAUNCHER · 已完成",
        "configure.title": "选择客户端",
        "configure.title.done": "安装完成",
        "configure.sub": "卡片可多选。点一下勾选，再点一下取消。只会安装和改写勾选的客户端。",
        "configure.sub.done": "%@ 已经配好。要改组合，勾选或取消卡片后再一键配置。",
        "configure.busy": "正在接入…",
        "configure.quit.first": "请先退出正在运行的应用",
        "configure.pick": "请选择要接入的应用",
        "configure.connect": "一键接入 %@",
        "configure.connect.one": "一键配置 %@",
        "configure.open": "打开 %@",
        "configure.key.hint": "使用刚才验证过的 Key。模型从目录自动选，GPT 和 Claude 各写一个默认值，应用里可以再换。",
        "configure.switch.account": "换账号登录 Rivo",
        "configure.again": "重新配置",
        "guide.title": "安装前请确认",
        "guide.time": "通常 3–10 分钟",
        "guide.wifi": "保持网络连接。首次安装可能需要下载数百 MB，通常需要 3–10 分钟。",
        "guide.lock": "会先备份并清理旧鉴权；对话、项目、工作区、MCP 和普通设置都会保留。",
        "guide.install": "勾选且本机没有的会自动安装：Codex（ChatGPT 桌面版）、Claude Code。WorkBuddy 只写入配置，需要先从 workbuddy.ai 安装。",
        "guide.config": "选中的客户端如果还没装，启动器会直接下载，再写入配置。接入前就已存在的 Codex 历史会话仍沿用原来的 provider，接入后请新建会话。",
        "configure.custom": "其他客户端",
        "configure.custom.placeholder": "例如 Crush、Aider、Goose",
        "configure.custom.hint": "可选。Codex CLI 会按这个名字写入 OpenAI 兼容配置。上面的已知卡片由启动器直接配置。",
        "configure.clients.hint": "可多选。启动器会把你的 Rivo 密钥写入每个勾选的客户端。",
        "step.custom.running": "正在用 Codex CLI 配置 %@",
        "step.custom.done": "Codex CLI 已写入 %@ 配置",
        "warn.custom.codex": "本机没有 Codex CLI，%@ 未配置。请先接入 ChatGPT，或自行安装 Codex CLI 后再配置。",
        "warn.custom.codex.short": "未找到 Codex CLI，已跳过自定义客户端",
        "warn.custom.fail": "Codex CLI 没有完成 %@：%@",
        "warn.custom.fail.short": "%@ 未配置",
        "guide.stay": "安装期间请勿关闭窗口或重复点击“一键接入”。",
        "complete.title": "桌面入口已经创建",
        "complete.body": "双击桌面上的 %@ 即可打开。Rivo API 地址、Key 和模型已经自动配置好，无需再次填写。",
        "complete.refresh": "如果桌面暂时没有显示，请刷新桌面或稍等几秒。",
        "complete.launch": "启动",
        "activity.title": "正在安装并配置选中的客户端",
        "activity.waited": "已等待 %@",
        "activity.s0": "验证登录与模型",
        "activity.s1": "准备安装组件",
        "activity.s2": "安装或更新客户端",
        "activity.s3": "清理并写入配置",
        "activity.s4": "创建桌面入口",
        "faq.eyebrow": "RIVO LAUNCHER · 新手帮助",
        "faq.title": "常见问题与解决方法",
        "faq.sub": "先看这里。大多数安装和使用问题都有直接处理步骤。",
        "faq.logs": "打开日志文件夹",
        "faq.back": "返回 Rivo Launcher",
        "uninstall.eyebrow": "卸载",
        "uninstall.title": "删除启动器",
        "uninstall.sub": "这只会删除 Rivo Launcher 自己。ChatGPT、Claude Code 和它们的配置都会留下。",
        "uninstall.will": "将清除",
        "uninstall.will.body": "启动器程序、钥匙串中的启动器/客户端 Key、本地设置、缓存、日志，以及桌面上的启动器入口。",
        "uninstall.wont": "不会清除",
        "uninstall.wont.body": "ChatGPT.app、Claude Code、~/.codex、~/.claude，以及这两个客户端的桌面入口。",
        "uninstall.confirm": "我确认删除启动器",
        "uninstall.back": "返回",
        "uninstall.go": "彻底卸载启动器",
        "reveal.show": "显示",
        "reveal.hide": "隐藏",
        "step.scan": "正在扫描本机客户端和旧登录冲突",
        "step.install.chatgpt": "正在安装 ChatGPT 桌面版",
        "step.ready.chatgpt": "ChatGPT 桌面版已就绪",
        "step.skip.chatgpt": "未选择 ChatGPT",
        "step.install.claude": "正在安装 Claude Code",
        "step.ready.claude": "Claude Code 已就绪",
        "step.skip.claude": "未选择 Claude Code",
        "step.found.workbuddy": "已检测到 WorkBuddy",
        "step.skip.workbuddy": "未选择 WorkBuddy",
        "step.found.desktop": "已检测到 Claude Desktop",
        "step.install.desktop": "正在下载并安装 Claude Desktop",
        "step.ready.desktop": "Claude Desktop 已安装",
        "step.write.config": "正在写入连接配置",
        "step.config.done": "客户端连接配置已完成",
        "step.install.cursor": "正在下载 Cursor",
        "step.ready.cursor": "Cursor 已就绪",
        "step.install.gemini": "正在下载 Gemini CLI",
        "step.ready.gemini": "Gemini CLI 已就绪",
        "step.install.opencode": "正在下载 OpenCode",
        "step.ready.opencode": "OpenCode 已就绪",
        "step.install.t3": "正在下载 T3 Code",
        "step.ready.t3": "T3 Code 已就绪",
        "step.install.cline": "正在下载 Cline",
        "step.ready.cline": "Cline 已就绪",
        "step.install.kilo": "正在下载 Kilo Code",
        "step.ready.kilo": "Kilo Code 已就绪",
        "warn.install.fail": "无法下载 %@：%@",
        "warn.install.fail.short": "已跳过下载 %@",
        "step.key.saved": "客户端 Key 已验证并保存到钥匙串",
        "step.shortcuts": "桌面入口已准备好",
        "step.failed": "这一步没有完成",
        "step.cleanup.partial": "旧登录清理未完全成功：%@",
        "err.select.one": "请至少选择一个客户端，或填写自定义客户端。",
        "err.incomplete": "API Key 不完整，请重新复制后再试。",
        "err.not.connected": "启动器尚未连接，请重新完成第一步。",
        "err.op.failed": "操作没有完成。请检查网络后重试。",
        "err.origin": "API 地址无效。",
        "err.origin.https": "API 地址必须是完整的 HTTPS 地址。",
        "err.origin.http": "公网地址必须使用 HTTPS；只有本机地址可以使用 HTTP。",
        "err.origin.format": "API 地址格式不正确。",
        "err.timeout": "连接 Rivo 超时，请检查网络后重试。",
        "err.connect": "无法连接 Rivo，请检查网络或代理设置后重试。",
        "err.verify": "Rivo 暂时无法验证 Key，请稍后重试。",
        "err.forbidden": "Rivo API Key 无效，或当前账号没有模型权限。",
        "err.busy": "Rivo 接口请求太频繁，请稍后再试。",
        "err.no.models": "Key 有效，但当前账号没有可用模型。",
        "err.model.missing": "当前 Key 没有模型 %@ 的访问权限，请重新选择模型。",
        "err.model.chars": "Model Name 不能包含空格、引号或控制字符。",
        "err.quit.cursor": "请先完全退出 Cursor，再点击一键配置。",
        "err.quit.desktop": "请先完全退出 Claude Desktop，再一键配置。",
        "err.config.json": "现有 %@ 设置不是合法 JSON。为避免覆盖，安装已停止。",
        "chatgpt.found": "已检测到 ChatGPT 桌面版：%@",
        "chatgpt.downloading": "正在下载 ChatGPT 桌面版…",
        "chatgpt.downloading.ver": "正在下载 ChatGPT %@…",
        "chatgpt.progress": "ChatGPT 下载进度 %d%%",
        "chatgpt.unzip.fail": "ChatGPT 安装包解压失败，请稍后重试。",
        "chatgpt.missing.app": "下载完成，但没有找到 ChatGPT.app。",
        "chatgpt.installed": "ChatGPT 已安装到 %@",
        "claude.progress": "Claude Code 下载进度 %d%%",
        "desktop.progress": "Claude Desktop 下载进度 %d%%",
        "desktop.downloading": "正在下载 Claude Desktop %@…",
        "warn.cursor.missing": "尚未安装 Cursor，配置已写入。安装 Cursor 后即可使用。",
        "warn.gemini.missing": "尚未找到 Gemini CLI。配置和 PATH 包装脚本已写入。安装官方 CLI 后，用桌面上的 Gemini CLI 入口启动。",
        "err.gemini.launch": "还没有写入 Rivo 密钥。请先在启动器里连接 Gemini CLI。",
        "warn.opencode.missing": "尚未找到 OpenCode，配置已写入。安装 OpenCode 后即可使用。",
        "warn.t3.missing": "尚未找到 T3 Code，配置已写入。安装 T3 Code 后即可使用。",
        "warn.t3.agents": "T3 Code 是控制面。请再安装 Claude Code、ChatGPT/Codex 或 OpenCode，T3 才有可驱动的 agent。",
        "warn.desktop.missing": "Claude Desktop 尚未安装，配置已写入。安装 Claude.app 后即可使用。",
        "warn.workbuddy.missing": "尚未安装 WorkBuddy，模型配置已写入。安装 WorkBuddy 后即可使用。",
        "warn.workbuddy.install": "请先从 workbuddy.ai 安装 WorkBuddy，然后再执行一次配置。",
        "warn.desktop.fail": "Claude Desktop 配置未完成：%@"
    ]

    private static let faqEn: [(String, String)] = [
        ("Why do I need a Rivo API key?",
         "ChatGPT Codex mode, Claude Desktop, Claude Code, Cursor, Gemini CLI, Cline, OpenCode, T3 Code, and Kilo Code all call models through Rivo. T3 Code drives Claude Code, Codex, and OpenCode after those are configured. A custom client name is handed to Codex CLI. Sign in at rivoapi.ai in your system browser; the launcher creates the key."),
        ("Can Rivo Launcher chat by itself?",
         "No chat UI. Work happens in ChatGPT, Claude Desktop, Claude Code, or another selected client."),
        ("Does install use billed tokens?",
         "Downloads and config writes do not call models. Billing starts when a selected client actually sends a task."),
        ("Invalid key or low balance?",
         "Confirm the key is complete at rivoapi.ai and check the account balance. The launcher only verifies the key and model access."),
        ("Does normal ChatGPT chat use Rivo?",
         "No. The launcher only configures Codex mode in official ChatGPT.app. Normal chat still uses your OpenAI account."),
        ("Can I pick clients independently?",
         "Yes. Check any combination of the listed clients, or type a custom client. Missing selected clients are downloaded; only selected clients are rewritten."),
        ("Why is there no model field?",
         "The launcher reads /v1/models when it checks the key. It writes one GPT default and one Claude default; change them in the app."),
        ("How do I get a key?",
         "Open the launcher and sign in at rivoapi.ai in your system browser. After sign-in, the browser returns a Rivo Launcher key. You can still paste an existing key."),
        ("How do I uninstall? Does it change ChatGPT?",
         "Use Delete launcher. It removes the launcher, its Keychain keys, settings, cache, logs, and its desktop shortcut. ChatGPT, Claude Desktop, Claude Code, and their configs stay."),
        ("Do I need a VPN?",
         "No. Sign in at rivoapi.ai, then call models at api.rivoapi.ai. Client downloads use Rivo mirrors first, with official sources as fallback."),
        ("Mac vs Windows?",
         "Same flow. Mac stores keys in Keychain and also supports Claude Desktop, Cursor, Gemini CLI, Cline, OpenCode, T3 Code, Kilo Code, and a custom client field."),
    ]

    private static let faqZh: [(String, String)] = [
        ("为什么需要 Rivo API Key？",
         "ChatGPT 的 Codex 模式、Claude Desktop、Claude Code、Cursor、Gemini CLI、Cline、OpenCode、T3 Code 和 Kilo Code 都通过 Rivo 调用模型。T3 Code 会驱动已经配好的 Claude Code、Codex 和 OpenCode。自定义客户端名称会交给 Codex CLI。请先在系统浏览器登录 rivoapi.ai；启动器会自动创建 API Key。"),
        ("Rivo Launcher 本身可以聊天吗？",
         "不提供聊天界面。实际任务在 ChatGPT、Claude Desktop、Claude Code 或其他已选客户端中使用。"),
        ("安装时为什么没有调用模型？",
         "下载工具和写入配置本身不会调用模型。只有选中的客户端真正提交任务时才会计费。"),
        ("Key 无效或余额不足怎么办？",
         "先在 rivoapi.ai 确认 Key 复制完整，并检查账户余额。启动器只验证 Key 和模型访问权限。"),
        ("ChatGPT 的普通聊天也会使用 Rivo 吗？",
         "不会。启动器只配置官方 ChatGPT.app 里的 Codex 模式。普通聊天仍由 OpenAI 账号控制。"),
        ("可以单独勾选客户端吗？",
         "可以。列出的客户端都能任意组合，也可以填写自定义客户端。没装的会直接下载，只会改写选中的客户端。"),
        ("为什么不用填模型？",
         "验证 Key 时读取 /v1/models。启动器只给 GPT 和 Claude 各写一个默认值，应用里可以再换。"),
        ("怎样拿到 Key？",
         "打开助手后会跳到系统浏览器登录 rivoapi.ai。登录后浏览器把钥匙交回启动器。已有 Key 仍可手动粘贴。"),
        ("怎样彻底卸载启动器？会改 ChatGPT 配置吗？",
         "点击“一键删除启动器”。会清除启动器、钥匙串里的启动器 Key、设置、缓存、日志和启动器桌面入口；ChatGPT、Claude Desktop、Claude Code 及其配置都会保留。"),
        ("没有 VPN 能用吗？",
         "不需要 VPN。打开助手后先在系统浏览器登录 rivoapi.ai，之后调用模型走 api.rivoapi.ai。客户端下载优先走镜像，官方源作为备用。"),
        ("Mac 版和 Windows 版有什么差别？",
         "流程相同。Mac 用钥匙串保存 Key，并额外支持 Claude Desktop、Cursor、Gemini CLI、Cline、OpenCode、T3 Code、Kilo Code 和自定义客户端。")
    ]
}

struct LanguageSwitcher: View {
    @ObservedObject var l10n = L10n.shared

    var body: some View {
        HStack(spacing: 0) {
            ForEach(AppLanguage.allCases) { language in
                Button(language.label) {
                    l10n.language = language
                }
                .buttonStyle(.plain)
                .font(.system(size: 11, weight: .semibold))
                .foregroundStyle(l10n.language == language ? Palette.primaryText : Palette.muted)
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background(l10n.language == language ? Palette.primary : Color.clear)
            }
        }
        .background(Palette.surface)
        .overlay(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .stroke(Palette.border, lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
        .accessibilityLabel("Language")
    }
}
