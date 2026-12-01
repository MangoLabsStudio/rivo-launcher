import AppKit
import SwiftUI

enum Screen {
    case access
    case configure
    case faq
    case uninstall
}

enum ClientChoice: String, CaseIterable, Identifiable {
    case codex
    case claudeDesktop
    case claude
    case cursor
    case gemini
    case cline

    var id: String { rawValue }

    var title: String {
        switch self {
        case .codex: return "ChatGPT"
        case .claudeDesktop: return "Claude Desktop"
        case .claude: return "Claude Code"
        case .cursor: return "Cursor"
        case .gemini: return "Gemini CLI"
        case .cline: return "Cline"
        }
    }

    var asset: String {
        switch self {
        case .codex: return "chatgpt-icon"
        case .claudeDesktop, .claude: return "claude-icon"
        case .cursor: return "cursor-icon"
        case .gemini: return "gemini-icon"
        case .cline: return "cline-icon"
        }
    }

    var configureTitle: String { "一键配置 \(title)" }
    var openTitle: String { "打开 \(title)" }
}

final class Session: ObservableObject {
    @Published var screen: Screen = .access
    @Published var launcher = LauncherCredentials(
        apiKey: "",
        relayBaseUrl: ErisedRelayAPI.defaultOrigin,
        relayModel: ErisedRelayAPI.defaultAgentModel
    )
    @Published var origin = ErisedRelayAPI.defaultOrigin
    @Published var key = ""
    @Published var model = ErisedRelayAPI.defaultAgentModel
    @Published var clientOrigin = ErisedRelayAPI.defaultOrigin
    @Published var clientKey = ""
    @Published var clientModel = ErisedRelayAPI.defaultClientModel
    @Published var installChatGPT = true
    @Published var installClaude = false
    @Published var installClaudeDesktop = true
    @Published var installCursor = false
    @Published var installGemini = false
    @Published var installCline = false
    @Published var lastConfigured: ClientChoice?
    @Published var lastConfiguredBundle = false
    @Published var availableModels: [String] = []
    @Published var busy = false
    @Published var status = "打开助手后先在系统浏览器登录 Rivo。登录后会自动创建密钥并接入官方应用。"
    @Published var errorMessage: String?
    @Published var progress = 0.0
    @Published var uninstallConfirmed = false
    @Published var configured = false
    @Published var loginStatus = "正在打开系统浏览器登录 Rivo。登录完成后会自动创建密钥并配置。"
    @Published var installStartedAt: Date?
    @Published var installDetail = ""
    @Published var runningWarning: String?
    var loginGeneration = 0
    private var lastOpenedLoginGeneration = -1
    private var onboardingArmed = false
    private var runningMonitor: Timer?

    var officialBundleSelected: Bool {
        installChatGPT
            && installClaudeDesktop
            && !installClaude
            && !installCursor
            && !installGemini
            && !installCline
    }

    var selectedChoice: ClientChoice {
        if officialBundleSelected { return .codex }
        if installClaudeDesktop { return .claudeDesktop }
        if installClaude { return .claude }
        if installCursor { return .cursor }
        if installGemini { return .gemini }
        if installCline { return .cline }
        return .codex
    }

    func isSelected(_ choice: ClientChoice) -> Bool {
        if officialBundleSelected {
            return choice == .codex || choice == .claudeDesktop
        }
        return selectedChoice == choice
    }

    var selectedMatchesConfigured: Bool {
        if lastConfiguredBundle {
            return configured && officialBundleSelected
        }
        return configured && lastConfigured == selectedChoice && !officialBundleSelected
    }

    func startMonitoring() {
        guard runningMonitor == nil else { return }
        let timer = Timer(timeInterval: 2, repeats: true) { [weak self] _ in
            self?.refreshRunningWarning()
        }
        RunLoop.main.add(timer, forMode: .common)
        runningMonitor = timer
        refreshRunningWarning()
    }

    func stopMonitoring() {
        runningMonitor?.invalidate()
        runningMonitor = nil
    }

    deinit {
        runningMonitor?.invalidate()
    }

    func refreshRunningWarning() {
        guard screen == .configure, !busy, !selectedMatchesConfigured else {
            setRunningWarning(nil)
            return
        }
        let next = Self.runningWarningText(
            installChatGPT: installChatGPT,
            installClaudeDesktop: installClaudeDesktop,
            installClaudeCode: installClaude,
            installCursor: installCursor,
            chatGptRunning: installChatGPT && ChatGPTApp.isRunning(),
            claudeDesktopRunning: installClaudeDesktop && ClaudeDesktopApp.isRunning(),
            claudeCodeRunning: installClaude && ClaudeCode.isRunning(),
            cursorRunning: installCursor && CursorApp.isRunning()
        )
        setRunningWarning(next)
    }

    static func runningWarningText(
        installChatGPT: Bool,
        installClaudeDesktop: Bool,
        installClaudeCode: Bool,
        installCursor: Bool,
        chatGptRunning: Bool,
        claudeDesktopRunning: Bool,
        claudeCodeRunning: Bool,
        cursorRunning: Bool
    ) -> String? {
        var names: [String] = []
        if installChatGPT && chatGptRunning { names.append("ChatGPT / Codex") }
        if installClaudeDesktop && claudeDesktopRunning { names.append("Claude Desktop") }
        if installClaudeCode && claudeCodeRunning { names.append("Claude Code") }
        if installCursor && cursorRunning { names.append("Cursor") }
        guard !names.isEmpty else { return nil }
        return "检测到 \(names.joined(separator: " 和 ")) 正在运行。请完全退出后再点击一键配置。"
    }

    private func setRunningWarning(_ warning: String?) {
        guard warning != runningWarning else { return }
        let hadWarning = runningWarning != nil
        runningWarning = warning
        if let warning {
            status = warning
            errorMessage = nil
        } else if hadWarning && errorMessage == nil {
            status = normalSelectionStatus
        }
    }

    private var normalSelectionStatus: String {
        if selectedMatchesConfigured {
            return officialBundleSelected
                ? "官方应用已经配好。打开 ChatGPT 或 Claude 即可切换。"
                : "\(selectedChoice.title) 已经配好。"
        }
        return officialBundleSelected
            ? "官方 ChatGPT 和 Claude 一次接入，不用配两次。"
            : "一键配置 \(selectedChoice.title)。"
    }

    func restoreSavedState() {
        if let saved = try? LauncherCredentialStore.load() {
            launcher = saved
            origin = saved.relayBaseUrl
            key = saved.apiKey
            model = saved.relayModel
            clientKey = saved.apiKey
            clientOrigin = saved.relayBaseUrl
        }
        if let storedClientKey = try? KeychainStore.load(account: .client), clientKey.isEmpty {
            clientKey = storedClientKey
        }
        if let profile = ConnectionProfileStore.load() {
            clientOrigin = profile.relayBaseUrl
            clientModel = profile.relayModel
            installChatGPT = profile.installChatGPT
            installClaude = profile.installClaudeCode
            installClaudeDesktop = profile.installClaudeDesktop
            installCursor = profile.installCursor
            installGemini = profile.installGemini
            installCline = profile.installCline
            let official = profile.installChatGPT
                && profile.installClaudeDesktop
                && !profile.installClaudeCode
                && !profile.installCursor
                && !profile.installGemini
                && !profile.installCline
            let exclusiveCount = [profile.installChatGPT, profile.installClaudeCode, profile.installClaudeDesktop, profile.installCursor, profile.installGemini, profile.installCline].filter({ $0 }).count
            if official {
                lastConfiguredBundle = true
                lastConfigured = .codex
                configured = true
            } else if exclusiveCount == 1 {
                lastConfiguredBundle = false
                lastConfigured = selectedChoice
                configured = true
            } else {
                selectClient(.codex)
                lastConfigured = nil
                lastConfiguredBundle = false
                configured = false
            }
        } else {
            selectClient(.codex)
        }
        if !launcher.apiKey.isEmpty {
            let host = URL(string: origin)?.host?.lowercased() ?? ""
            if configured && selectedMatchesConfigured && host == "api.rivoapi.ai" {
                screen = .configure
                if officialBundleSelected {
                    status = "官方 ChatGPT 和 Claude 已接入。打开任一应用即可切换。"
                } else {
                    status = "\(selectedChoice.title) 已接入，也可以改选其他客户端。"
                }
                progress = 1
            } else {
                screen = .access
                status = "打开助手后先在系统浏览器登录 Rivo。登录后会自动创建密钥并接入官方应用。"
            }
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) { [weak self] in
            self?.onboardingArmed = true
        }
    }

    func beginSiteLogin() {
        loginGeneration += 1
        lastOpenedLoginGeneration = -1
        errorMessage = nil
        loginStatus = "正在打开系统浏览器登录 Rivo。登录完成后会自动创建密钥并配置。"
        status = loginStatus
        screen = .access
        openSystemLogin()
    }

    func openSystemLogin() {
        guard lastOpenedLoginGeneration != loginGeneration else { return }
        lastOpenedLoginGeneration = loginGeneration
        loginStatus = "已打开系统浏览器。Google 和邮箱都在浏览器里完成。登录后会自动回到启动器。"
        status = loginStatus
        errorMessage = nil
        if !SiteLoginBrowser.open() {
            loginStatus = "无法打开系统浏览器，请检查默认浏览器后重试。"
            errorMessage = loginStatus
            status = loginStatus
        }
    }

    func finishConsoleCookies(_ cookies: [HTTPCookie]) {
        let generation = loginGeneration
        loginStatus = "已登录，正在创建密钥…"
        status = "已登录，正在创建密钥…"
        busy = true
        errorMessage = nil
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                let secret = try ConsoleMint.mint(cookies: cookies)
                DispatchQueue.main.async {
                    guard generation == self.loginGeneration else { return }
                    self.origin = ErisedRelayAPI.defaultOrigin
                    self.finishMintedKey(secret)
                }
            } catch {
                DispatchQueue.main.async {
                    guard generation == self.loginGeneration else { return }
                    self.busy = false
                    self.errorMessage = error.localizedDescription
                    self.loginStatus = error.localizedDescription
                    self.status = error.localizedDescription
                }
            }
        }
    }

    func finishMintedKey(_ secret: String) {
        key = secret
        loginStatus = "密钥已就绪，正在接入官方应用…"
        validateLauncher(thenConfigure: true)
    }

    func applyAuthURL(_ url: URL) {
        guard let parsed = LauncherAuthURL.parse(url) else {
            let scheme = url.scheme?.lowercased() ?? ""
            if scheme == ErisedConnection.launcherScheme || scheme == ErisedConnection.legacyLauncherScheme {
                errorMessage = "站点回跳的 Key 不完整。"
            }
            return
        }
        key = parsed.key
        if !parsed.origin.isEmpty {
            origin = parsed.origin
        } else {
            origin = ErisedRelayAPI.defaultOrigin
        }
        validateLauncher(thenConfigure: true)
    }

    func validateLauncher(thenConfigure: Bool = false) {
        busy = true
        errorMessage = nil
        status = thenConfigure ? "正在验证 Key 并接入官方应用…" : "正在验证 Key 和可用模型…"
        let originValue = origin
        let keyValue = key
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                let ids = try RelayClient.validate(apiKey: keyValue, origin: originValue)
                let gpt = ErisedRelayAPI.preferredGPTModel(in: ids)
                let claude = ErisedRelayAPI.preferredClaudeModel(in: ids)
                let credentials = LauncherCredentials(
                    apiKey: keyValue,
                    relayBaseUrl: try ErisedRelayAPI.normalizeOrigin(originValue),
                    relayModel: gpt
                )
                try LauncherCredentialStore.save(credentials)
                DispatchQueue.main.async {
                    self.launcher = credentials
                    self.clientOrigin = credentials.relayBaseUrl
                    self.clientKey = credentials.apiKey
                    self.clientModel = gpt
                    self.model = gpt
                    self.availableModels = ids
                    self.busy = false
                    self.screen = .configure
                    self.selectClient(.codex)
                    self.status = thenConfigure
                        ? "这把 Key 可打 \(ids.count) 个模型。正在接入官方 ChatGPT 和 Claude…"
                        : "这把 Key 可打 \(ids.count) 个模型。默认 GPT \(gpt)，Claude \(claude)。一键接入官方应用。"
                    if thenConfigure {
                        self.startOnboarding(force: true)
                    }
                }
            } catch {
                DispatchQueue.main.async {
                    self.busy = false
                    self.errorMessage = error.localizedDescription
                    self.status = error.localizedDescription
                }
            }
        }
    }

    func selectClient(_ choice: ClientChoice) {
        switch choice {
        case .codex, .claudeDesktop:
            installChatGPT = true
            installClaude = false
            installClaudeDesktop = true
            installCursor = false
            installGemini = false
            installCline = false
        case .claude, .cursor, .gemini, .cline:
            installChatGPT = choice == .codex
            installClaude = choice == .claude
            installClaudeDesktop = choice == .claudeDesktop
            installCursor = choice == .cursor
            installGemini = choice == .gemini
            installCline = choice == .cline
        }
        errorMessage = nil
        if selectedMatchesConfigured {
            progress = 1
        } else {
            progress = 0
        }
        status = normalSelectionStatus
        refreshRunningWarning()
    }

    func startOnboarding(force: Bool = false) {
        guard force || onboardingArmed else { return }
        let requestFlags = [installChatGPT, installClaude, installClaudeDesktop, installCursor, installGemini, installCline]
        let selectedCount = requestFlags.filter({ $0 }).count
        guard selectedCount == 1 || officialBundleSelected else {
            errorMessage = "请选择一个客户端。"
            return
        }
        refreshRunningWarning()
        if let runningWarning {
            errorMessage = nil
            status = runningWarning
            return
        }
        busy = true
        errorMessage = nil
        progress = 0.02
        installStartedAt = Date()
        installDetail = officialBundleSelected ? "正在接入官方 ChatGPT 和 Claude…" : "正在准备 Codex CLI 并执行完整接入"
        status = officialBundleSelected ? "正在接入官方 ChatGPT 和 Claude…" : "正在准备 Codex CLI 并执行完整接入"
        let request: InstallRequest
        do {
            let originValue = clientOrigin.isEmpty ? launcher.relayBaseUrl : clientOrigin
            let keyValue = clientKey.isEmpty ? launcher.apiKey : clientKey
            let classified = try ErisedRelayAPI.classify(originValue)
            guard ErisedRelayAPI.isPlausibleRelayKey(keyValue) else {
                throw UserFacingError(message: "API Key 不完整，请重新复制后再试。")
            }
            let gpt = availableModels.isEmpty
                ? (clientModel.isEmpty ? launcher.relayModel : clientModel)
                : ErisedRelayAPI.preferredGPTModel(in: availableModels)
            let claude = availableModels.isEmpty
                ? ErisedRelayAPI.defaultClaudeModel
                : ErisedRelayAPI.preferredClaudeModel(in: availableModels)
            request = InstallRequest(
                apiKey: keyValue.trimmingCharacters(in: .whitespacesAndNewlines),
                launcherApiKey: launcher.apiKey,
                launcherRelayBaseUrl: launcher.relayBaseUrl,
                launcherRelayModel: launcher.relayModel,
                installChatGPT: installChatGPT,
                installClaudeCode: installClaude,
                installClaudeDesktop: installClaudeDesktop,
                installCursor: installCursor,
                installGemini: installGemini,
                installCline: installCline,
                useCustomRelay: classified.2,
                relayBaseUrl: classified.1,
                relayModel: gpt,
                claudeModel: claude,
                connectionKind: classified.0,
                operation: .onboard
            )
        } catch {
            busy = false
            errorMessage = error.localizedDescription
            return
        }

        DispatchQueue.global(qos: .userInitiated).async {
            do {
                let tools = try InstallerService { update in
                    DispatchQueue.main.async {
                        if update.overallPercent >= 0 {
                            self.progress = Double(update.overallPercent) / 100
                        }
                        if !update.detail.isEmpty {
                            self.installDetail = update.detail
                            self.status = update.detail
                        }
                    }
                }.run(request)
                DispatchQueue.main.async {
                    self.busy = false
                    self.progress = 1
                    self.lastConfigured = self.selectedChoice
                    self.lastConfiguredBundle = self.officialBundleSelected
                    self.configured = true
                    if tools.warnings.isEmpty {
                        self.status = self.officialBundleSelected
                            ? "接入完成，桌面入口已创建。打开 ChatGPT 或 Claude 即可使用。"
                            : "接入完成，桌面入口已创建。\(tools.connectionLabel ?? "") 现在可以打开客户端。"
                    } else {
                        self.status = "接入完成，桌面入口已创建。\(tools.connectionLabel ?? "")（\(tools.warnings[0])）"
                    }
                    self.errorMessage = nil
                }
            } catch {
                DispatchQueue.main.async {
                    self.busy = false
                    self.errorMessage = error.localizedDescription
                    self.status = error.localizedDescription
                }
            }
        }
    }

    func reopenForConfigure() {
        configured = false
        lastConfiguredBundle = false
        progress = 0
        let count = [installChatGPT, installClaude, installClaudeDesktop, installCursor, installGemini, installCline]
            .filter({ $0 }).count
        if count != 1 && !officialBundleSelected {
            selectClient(.codex)
        }
        status = officialBundleSelected
            ? "官方 ChatGPT 和 Claude 一次接入，不用配两次。"
            : "一键配置 \(selectedChoice.title)。"
        errorMessage = nil
        refreshRunningWarning()
    }

    func openCodex() {
        ChatGPTApp.open()
    }

    func openClaude() {
        ClaudeCode.open()
    }

    func openSelectedClient() {
        switch selectedChoice {
        case .codex: openCodex()
        case .claudeDesktop: ClaudeDesktopApp.open()
        case .claude: openClaude()
        case .cursor: CursorApp.open()
        case .gemini: GeminiCLI.open()
        case .cline: ClineApp.open()
        }
    }

    func uninstall() {
        busy = true
        do {
            try UninstallService.perform()
            status = "启动器已删除。ChatGPT 和 Claude Code 仍保留。"
            NSApp.terminate(nil)
        } catch {
            busy = false
            errorMessage = error.localizedDescription
        }
    }
}

struct RootView: View {
    @StateObject private var session = Session()

    var body: some View {
        ZStack {
            Palette.canvas.ignoresSafeArea()
            switch session.screen {
            case .access:
                AccessView(session: session)
            case .configure:
                ConfigureView(session: session)
            case .faq:
                FAQView(session: session)
            case .uninstall:
                UninstallView(session: session)
            }
        }
        .frame(width: 820, height: 780)
        .onAppear {
            session.startMonitoring()
            session.restoreSavedState()
            NSApp.activate(ignoringOtherApps: true)
        }
        .onDisappear {
            session.stopMonitoring()
        }
        .onOpenURL { url in
            session.applyAuthURL(url)
        }
        .onReceive(NotificationCenter.default.publisher(for: .erisedLauncherAuth)) { note in
            if let url = note.object as? URL {
                session.applyAuthURL(url)
            }
        }
    }
}

struct AccessView: View {
    @ObservedObject var session: Session
    @State private var showingPaste = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            header(
                eyebrow: "RIVO · 第一步",
                title: "登录 Rivo",
                subtitle: "打开助手后先在系统浏览器登录 rivoapi.ai。Google 和邮箱都在浏览器里完成。登录后会自动回到启动器并接入官方 ChatGPT 和 Claude。"
            )
            FieldCard {
                Text("正在系统浏览器里打开登录页")
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Text("用你平时的浏览器登录。登录完成后浏览器会把钥匙交回启动器。")
                    .font(.system(size: 13))
                    .foregroundStyle(Palette.muted)
                HStack(alignment: .top, spacing: 10) {
                    if session.errorMessage == nil {
                        ProgressView()
                            .progressViewStyle(.circular)
                            .controlSize(.small)
                            .padding(.top, 1)
                    }
                    Text(session.loginStatus)
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundStyle(session.errorMessage == nil ? Palette.muted : Palette.error)
                        .lineLimit(3)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            if let error = session.errorMessage {
                errorBanner(error)
            }
            if showingPaste {
                FieldCard {
                    LabeledField(title: "中转站 URL", text: $session.origin, placeholder: ErisedRelayAPI.defaultOrigin)
                    LabeledField(title: "Key", text: $session.key, placeholder: "已有 Key 可以粘贴，登录后不用填", secret: true)
                    Text("已有 Key 可以粘贴。登录 Rivo 后不用填，会自动创建并接入官方应用。")
                        .font(.system(size: 12))
                        .foregroundStyle(Palette.muted)
                }
            }
            HStack {
                OutlineButton(title: "一键删除启动器", destructive: true) {
                    session.screen = .uninstall
                }
                OutlineButton(title: "常见问题") { session.screen = .faq }
                OutlineButton(title: showingPaste ? "收起手动粘贴" : "已有 Key，手动粘贴") {
                    showingPaste.toggle()
                }
                OutlineButton(title: "重新打开系统浏览器", action: session.beginSiteLogin)
                Spacer()
                if showingPaste {
                    AccentButton(
                        title: session.busy ? "正在验证 Key…" : "下一步：接入官方应用  →",
                        enabled: !session.busy,
                        action: { session.validateLauncher() }
                    )
                    .frame(width: 260)
                }
            }
        }
        .padding(24)
        .onAppear {
            session.openSystemLogin()
        }
    }
}

struct ConfigureView: View {
    @ObservedObject var session: Session

    private var configureSubtitle: String {
        if session.selectedMatchesConfigured {
            if session.officialBundleSelected {
                return "官方应用已经配好。打开 ChatGPT 或 Claude 即可切换。"
            }
            return "当前客户端已经配好。要换另一个，点另一张卡片再一键配置。"
        }
        return "ChatGPT 和 Claude Desktop 是一套官方应用，一次接入。Claude Code、Cursor、Gemini CLI、Cline 仍可单独选。"
    }

    private var configureButtonTitle: String {
        if session.busy {
            return "正在接入…"
        }
        if session.runningWarning != nil {
            return "请先退出正在运行的应用"
        }
        if session.officialBundleSelected {
            return "一键接入 ChatGPT 和 Claude"
        }
        return session.selectedChoice.configureTitle
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            header(
                eyebrow: session.selectedMatchesConfigured
                    ? "RIVO LAUNCHER · 已完成"
                    : "RIVO LAUNCHER · 第二步",
                title: session.selectedMatchesConfigured ? "安装完成" : "选择客户端",
                subtitle: configureSubtitle
            )
            if !session.busy && !session.selectedMatchesConfigured {
                InstallGuideCard()
            }
            LazyVGrid(
                columns: [
                    GridItem(.flexible(), spacing: 12),
                    GridItem(.flexible(), spacing: 12),
                    GridItem(.flexible(), spacing: 12)
                ],
                spacing: 12
            ) {
                ForEach(ClientChoice.allCases) { choice in
                    ToolChoice(
                        title: choice.title,
                        asset: choice.asset,
                        selected: session.isSelected(choice),
                        action: { session.selectClient(choice) }
                    )
                }
            }
            if session.selectedMatchesConfigured {
                CompletionGuideCard(session: session)
                if session.officialBundleSelected {
                    HStack(spacing: 12) {
                        LaunchCard(title: "ChatGPT", asset: "chatgpt-icon", action: session.openCodex)
                        LaunchCard(title: "Claude", asset: "claude-icon", action: { ClaudeDesktopApp.open() })
                    }
                } else {
                    LaunchCard(
                        title: session.selectedChoice.title,
                        asset: session.selectedChoice.asset,
                        action: session.openSelectedClient
                    )
                }
            } else {
                Text("使用刚才验证过的 Key。模型从目录自动选，GPT 和 Claude 各写一个默认值，应用里可以再换。")
                    .font(.system(size: 12))
                    .foregroundStyle(Palette.muted)
            }
            if let warning = session.runningWarning {
                warningBanner(warning)
            }
            if session.busy {
                InstallActivityCard(session: session)
            } else {
                ProgressView(value: session.progress)
                    .tint(Palette.accent)
                Text(session.status)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(
                        session.runningWarning != nil
                            ? Palette.warning
                            : (session.errorMessage == nil ? Palette.muted : Palette.error)
                    )
                    .lineLimit(2)
            }
            if let error = session.errorMessage {
                errorBanner(error)
            }
            Spacer()
            HStack {
                OutlineButton(title: "一键删除启动器", destructive: true) {
                    session.screen = .uninstall
                }
                OutlineButton(title: "常见问题") { session.screen = .faq }
                OutlineButton(title: "换账号登录 Rivo", action: session.beginSiteLogin)
                Spacer()
                if session.selectedMatchesConfigured {
                    OutlineButton(title: "重新配置") {
                        session.reopenForConfigure()
                    }
                    AccentButton(
                        title: session.selectedChoice.openTitle,
                        action: session.openSelectedClient
                    )
                    .frame(width: 190)
                } else {
                    AccentButton(
                        title: configureButtonTitle,
                        enabled: !session.busy && session.runningWarning == nil,
                        action: { session.startOnboarding() }
                    )
                    .frame(width: 280)
                }
            }
        }
        .padding(32)
    }
}

struct CompletionGuideCard: View {
    @ObservedObject var session: Session

    private var shortcutNames: String {
        if session.officialBundleSelected {
            return "ChatGPT、Claude 和 Rivo Launcher"
        }
        return "\(session.selectedChoice.title) 和 Rivo Launcher"
    }

    var body: some View {
        FieldCard {
            HStack(alignment: .top, spacing: 12) {
                Image(systemName: "checkmark.circle.fill")
                    .font(.system(size: 28, weight: .semibold))
                    .foregroundStyle(Palette.success)
                VStack(alignment: .leading, spacing: 6) {
                    Text("桌面入口已经创建")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundStyle(Palette.ink)
                    Text("双击桌面上的 \(shortcutNames) 即可打开。Rivo API 地址、Key 和模型已经自动配置好，无需再次填写。")
                        .font(.system(size: 12))
                        .foregroundStyle(Palette.muted)
                        .fixedSize(horizontal: false, vertical: true)
                    Text("如果桌面暂时没有显示，请刷新桌面或稍等几秒。")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(Palette.accent)
                }
            }
        }
    }
}

struct InstallGuideCard: View {
    private let rows: [(String, String)] = [
        ("wifi", "保持网络连接。首次安装可能需要下载数百 MB，通常需要 3–10 分钟。"),
        ("lock.shield", "会先备份并清理旧鉴权；对话、项目、工作区、MCP 和普通设置都会保留。"),
        ("shippingbox", "自动安装：ChatGPT、Claude Desktop、Claude Code。"),
        ("slider.horizontal.3", "Cursor、Gemini CLI、Cline 只写入已有客户端的配置，不会安装应用或扩展。")
    ]

    var body: some View {
        FieldCard {
            VStack(alignment: .leading, spacing: 9) {
                HStack {
                    Text("安装前请确认")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(Palette.ink)
                    Spacer()
                    Text("通常 3–10 分钟")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(Palette.accent)
                }
                ForEach(rows.indices, id: \.self) { index in
                    HStack(alignment: .top, spacing: 9) {
                        Image(systemName: rows[index].0)
                            .frame(width: 18)
                            .foregroundStyle(Palette.accent)
                        Text(rows[index].1)
                            .font(.system(size: 12))
                            .foregroundStyle(Palette.muted)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
                Text("安装期间请勿关闭窗口或重复点击“一键接入”。")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(Palette.ink)
            }
        }
    }
}

struct InstallActivityCard: View {
    @ObservedObject var session: Session

    private let stages = [
        "验证登录与模型",
        "准备安装组件",
        "安装或更新客户端",
        "清理并写入配置",
        "创建桌面入口"
    ]

    private var normalizedProgress: Double {
        min(max(session.progress, 0), 1)
    }

    private var activeStage: Int {
        if normalizedProgress < 0.18 { return 0 }
        if normalizedProgress < 0.50 { return 1 }
        if normalizedProgress < 0.74 { return 2 }
        if normalizedProgress < 0.90 { return 3 }
        if normalizedProgress < 1.0 { return 4 }
        return stages.count
    }

    var body: some View {
        FieldCard {
            HStack(alignment: .top, spacing: 12) {
                ProgressView()
                    .progressViewStyle(.circular)
                    .controlSize(.regular)
                    .frame(width: 24, height: 24)
                VStack(alignment: .leading, spacing: 4) {
                    Text("Codex CLI 正在自动完成")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(Palette.ink)
                    Text(session.installDetail.isEmpty ? session.status : session.installDetail)
                        .font(.system(size: 12))
                        .foregroundStyle(Palette.muted)
                        .lineLimit(2)
                }
                Spacer(minLength: 8)
                TimelineView(.periodic(from: .now, by: 1)) { context in
                    Text("已等待 \(elapsedText(since: session.installStartedAt, now: context.date))")
                        .font(.system(size: 11, weight: .semibold, design: .monospaced))
                        .foregroundStyle(Palette.muted)
                }
            }
            ProgressView(value: normalizedProgress)
                .tint(Palette.accent)
                .animation(.easeInOut(duration: 0.25), value: normalizedProgress)
            LazyVGrid(
                columns: [
                    GridItem(.flexible(), spacing: 10),
                    GridItem(.flexible(), spacing: 10)
                ],
                alignment: .leading,
                spacing: 8
            ) {
                ForEach(stages.indices, id: \.self) { index in
                    HStack(spacing: 8) {
                        stageBadge(index)
                        Text(stages[index])
                            .font(.system(size: 11, weight: state(for: index) == .pending ? .regular : .semibold))
                            .foregroundStyle(state(for: index) == .pending ? Palette.muted : Palette.ink)
                    }
                }
            }
        }
        .animation(.easeInOut(duration: 0.25), value: activeStage)
    }

    private func state(for index: Int) -> StepState {
        if normalizedProgress >= 1 || index < activeStage {
            return .completed
        }
        return index == activeStage ? .running : .pending
    }

    @ViewBuilder
    private func stageBadge(_ index: Int) -> some View {
        let stageState = state(for: index)
        ZStack {
            Circle()
                .fill(
                    stageState == .completed
                        ? Palette.success.opacity(0.18)
                        : (stageState == .running ? Palette.accent : Palette.border.opacity(0.45))
                )
            if stageState == .completed {
                Image(systemName: "checkmark")
                    .font(.system(size: 9, weight: .bold))
                    .foregroundStyle(Palette.success)
            } else if stageState == .running {
                ProgressView()
                    .progressViewStyle(.circular)
                    .controlSize(.mini)
                    .scaleEffect(0.72)
            } else {
                Text("\(index + 1)")
                    .font(.system(size: 9, weight: .semibold))
                    .foregroundStyle(Palette.muted)
            }
        }
        .frame(width: 20, height: 20)
    }

    private func elapsedText(since: Date?, now: Date) -> String {
        guard let since else { return "00:00" }
        let seconds = max(0, Int(now.timeIntervalSince(since)))
        let hours = seconds / 3600
        let minutes = (seconds % 3600) / 60
        let remainder = seconds % 60
        return hours > 0
            ? String(format: "%02d:%02d:%02d", hours, minutes, remainder)
            : String(format: "%02d:%02d", minutes, remainder)
    }
}

struct FAQView: View {
    @ObservedObject var session: Session

    private let items: [(String, String)] = [
        ("为什么需要 Rivo API Key？", "Codex CLI 深度清理、ChatGPT 桌面版中的 Codex 模式、Claude Desktop 以及 Claude Code 都通过 Rivo 中转站调用模型。请先在系统浏览器登录 rivoapi.ai 确认账户可用；启动器会自动创建 API Key。"),
        ("Rivo Launcher 本身可以聊天吗？", "不提供聊天界面。实际任务在官方 ChatGPT.app、官方 Claude.app、Claude Code 或其他已选客户端中使用。"),
        ("安装时为什么没有调用模型？", "下载工具和写入配置本身不会调用模型。只有 Codex CLI 深度清理、ChatGPT 的 Codex 模式、Claude Desktop 或 Claude Code 真正提交任务时才会计费。"),
        ("Key 无效或余额不足怎么办？", "先在 rivoapi.ai 确认 Key 复制完整，并检查账户余额或套餐。启动器只验证 Key 和模型访问权限。"),
        ("ChatGPT 的普通聊天也会使用 Rivo 吗？", "不会。启动器只配置官方 ChatGPT.app 里的 Codex 模式。普通聊天仍由 OpenAI 账号控制。"),
        ("官方 ChatGPT 和 Claude 桌面应用能直接用吗？", "可以。ChatGPT 和 Claude Desktop 是一套官方应用，点任一卡片都会一次写入两边。打开 ChatGPT 或打开 Claude 就是切换。Claude.app 需要先退出再配置；首次使用可在 Help → Troubleshooting 打开 Developer Mode。"),
        ("为什么不用填模型？", "验证 Key 时读取 /v1/models。目录里有的模型这把 Key 都能打。启动器只给 GPT 和 Claude 各写一个默认值，应用里可以再换。"),
        ("怎样拿到 Key？", "打开助手后会跳到系统浏览器登录 rivoapi.ai。Google 和邮箱都在浏览器里完成。登录后浏览器把钥匙交回启动器，自动创建（或复用）名为 Rivo Launcher 的密钥，并接入官方 ChatGPT 和 Claude。已有 Key 仍可手动粘贴。"),
        ("怎样彻底卸载启动器？会改 ChatGPT 配置吗？", "点击“一键删除启动器”。会清除启动器、钥匙串里的启动器 Key、设置、缓存、日志和启动器桌面入口；ChatGPT、Claude Desktop、Claude Code 及其配置都会保留。"),
        ("还可以配置哪些客户端？", "官方 ChatGPT 和 Claude Desktop 一次接入。Claude Code、Cursor、Gemini CLI、Cline 仍可单独选，用同一把 Key。"),
        ("没有 VPN 能用吗？", "全程不需要 VPN。打开助手后先在系统浏览器登录 rivoapi.ai。从零安装 ChatGPT 桌面版、Claude Code 和 Codex CLI 走镜像；之后调用模型走 api.rivoapi.ai。官方 GitHub / OpenAI / Claude 下载只作为备用源。Claude Desktop、Cursor、Gemini CLI 和 Cline 写入本机配置；若本机还没有对应软件，安装后再打开即可。"),
        ("为什么不需要学习 Tailscale 或 cc-switch？", "这些是配置和网络层的工具。启动器把下载、认证和配置放在后台完成。"),
        ("Mac 版和 Windows 版有什么差别？", "流程相同。Mac 用钥匙串保存 Key，ChatGPT / Claude Code / Codex CLI 优先从 api.erisedai.com 镜像安装，并额外支持 Claude Desktop、Cursor、Gemini CLI 和 Cline。旧登录清理覆盖 Keychain 和 shell profile，不涉及注册表或 WSL。")
    ]

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            header(
                eyebrow: "RIVO LAUNCHER · 新手帮助",
                title: "常见问题与解决方法",
                subtitle: "先看这里。大多数安装和使用问题都有直接处理步骤。"
            )
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    ForEach(items, id: \.0) { item in
                        VStack(alignment: .leading, spacing: 6) {
                            Text(item.0)
                                .font(.system(size: 14, weight: .semibold))
                                .foregroundStyle(Palette.ink)
                            Text(item.1)
                                .font(.system(size: 13))
                                .foregroundStyle(Palette.muted)
                        }
                        .padding(14)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Palette.surface)
                        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                    }
                }
            }
            HStack {
                OutlineButton(title: "打开日志文件夹") {
                    NSWorkspace.shared.open(AppPaths.logsDirectory)
                }
                Spacer()
                AccentButton(title: "返回 Rivo Launcher") {
                    session.screen = session.launcher.apiKey.isEmpty ? .access : .configure
                }
                .frame(width: 260)
            }
        }
        .padding(32)
    }
}

struct UninstallView: View {
    @ObservedObject var session: Session

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            header(
                eyebrow: "卸载",
                title: "删除启动器",
                subtitle: "这只会删除 Rivo Launcher 自己。ChatGPT、Claude Code 和它们的配置都会留下。"
            )
            FieldCard {
                Text("将清除")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Text("启动器程序、钥匙串中的启动器/客户端 Key、本地设置、缓存、日志，以及桌面上的启动器入口。")
                    .foregroundStyle(Palette.muted)
                Text("不会清除")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Text(verbatim: "ChatGPT.app、Claude Code、~/.codex、~/.claude，以及这两个客户端的桌面入口。")
                    .foregroundStyle(Palette.muted)
                Toggle("我确认删除启动器", isOn: $session.uninstallConfirmed)
                    .toggleStyle(.checkbox)
                    .foregroundStyle(Palette.ink)
            }
            Spacer()
            HStack {
                OutlineButton(title: "返回") {
                    session.screen = session.launcher.apiKey.isEmpty ? .access : .configure
                }
                Spacer()
                AccentButton(
                    title: "彻底卸载启动器",
                    enabled: session.uninstallConfirmed && !session.busy,
                    action: session.uninstall
                )
                .frame(width: 240)
            }
        }
        .padding(32)
    }
}

struct LaunchCard: View {
    let title: String
    let asset: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 12) {
                if let image = AssetImage.named(asset) {
                    Image(nsImage: image)
                        .resizable()
                        .frame(width: 28, height: 28)
                        .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
                }
                Text(title)
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Spacer()
                Text("启动")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(Palette.accent)
            }
            .padding(16)
            .background(Palette.accent.opacity(0.12))
            .overlay(
                RoundedRectangle(cornerRadius: 14, style: .continuous)
                    .stroke(Palette.accent.opacity(0.5), lineWidth: 1)
            )
            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
        }
        .buttonStyle(.plain)
        .accessibilityLabel("打开 \(title)")
    }
}

struct ToolChoice: View {
    let title: String
    let asset: String
    let selected: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 12) {
                if let image = AssetImage.named(asset) {
                    Image(nsImage: image)
                        .resizable()
                        .frame(width: 28, height: 28)
                        .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
                }
                Text(title)
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Spacer()
                Image(systemName: selected ? "checkmark.circle.fill" : "circle")
                    .foregroundStyle(selected ? Palette.success : Palette.muted)
            }
            .padding(14)
            .background(selected ? Palette.accent.opacity(0.12) : Palette.canvas)
            .overlay(
                RoundedRectangle(cornerRadius: 14, style: .continuous)
                    .stroke(selected ? Palette.accent.opacity(0.5) : Palette.border, lineWidth: 1)
            )
            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
        }
        .buttonStyle(.plain)
        .accessibilityLabel(title)
        .accessibilityAddTraits(selected ? [.isSelected] : [])
    }
}

private func header(eyebrow: String, title: String, subtitle: String) -> some View {
    HStack(alignment: .top, spacing: 16) {
        BrandMark()
        VStack(alignment: .leading, spacing: 6) {
            Text(eyebrow)
                .font(.system(size: 11, weight: .bold))
                .tracking(0.8)
                .foregroundStyle(Palette.accent)
            Text(title)
                .font(.system(size: 28, weight: .bold))
                .foregroundStyle(Palette.ink)
            Text(subtitle)
                .font(.system(size: 13))
                .foregroundStyle(Palette.muted)
        }
        Spacer()
    }
}

private func errorBanner(_ text: String) -> some View {
    Text(text)
        .font(.system(size: 13, weight: .medium))
        .foregroundStyle(Palette.error)
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Palette.errorSoft)
        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
}

private func warningBanner(_ text: String) -> some View {
    HStack(alignment: .top, spacing: 10) {
        Image(systemName: "exclamationmark.triangle.fill")
            .font(.system(size: 13, weight: .semibold))
            .foregroundStyle(Palette.warning)
            .padding(.top, 1)
        Text(text)
            .font(.system(size: 13, weight: .medium))
            .foregroundStyle(Palette.warning)
            .fixedSize(horizontal: false, vertical: true)
    }
    .padding(12)
    .frame(maxWidth: .infinity, alignment: .leading)
    .background(Palette.warningSoft)
    .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
}
