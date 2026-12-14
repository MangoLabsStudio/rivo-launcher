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
    case claude
    case workbuddy
    // Retained so saved profiles and older builds keep decoding; no longer offered.
    case claudeDesktop
    case cursor
    case gemini
    case opencode
    case t3
    case cline
    case kilo

    /// The only client scenarios the launcher imports a key into.
    static let offered: [ClientChoice] = [.codex, .claude, .workbuddy]

    var id: String { rawValue }

    var title: String {
        switch self {
        case .codex: return "Codex"
        case .claude: return "Claude Code"
        case .workbuddy: return "WorkBuddy"
        case .claudeDesktop: return "Claude Desktop"
        case .cursor: return "Cursor"
        case .gemini: return "Gemini CLI"
        case .opencode: return "OpenCode"
        case .t3: return "T3 Code"
        case .cline: return "Cline"
        case .kilo: return "Kilo Code"
        }
    }

    var asset: String {
        switch self {
        case .codex: return "chatgpt-icon"
        case .claude: return "claude-icon"
        case .workbuddy: return "workbuddy-icon"
        case .claudeDesktop: return "claude-icon"
        case .cursor: return "cursor-icon"
        case .gemini: return "gemini-icon"
        case .opencode: return "opencode-icon"
        case .t3: return "t3-icon"
        case .cline: return "cline-icon"
        case .kilo: return "kilo-icon"
        }
    }

    var configureTitle: String { L10n.shared.format("configure.connect.one", title) }
    var openTitle: String { L10n.shared.format("configure.open", title) }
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
    @Published var installClaude = true
    @Published var installWorkBuddy = false
    @Published var installClaudeDesktop = false
    @Published var installCursor = false
    @Published var installGemini = false
    @Published var installCline = false
    @Published var installOpenCode = false
    @Published var installT3 = false
    @Published var installKilo = false
    @Published var customClient = ""
    @Published var lastConfigured: ClientChoice?
    @Published var lastConfiguredBundle = false
    @Published var lastConfiguredChoices: Set<ClientChoice> = []
    @Published var lastConfiguredCustom = ""
    @Published var availableModels: [String] = []
    @Published var busy = false
    @Published var status = L10n.shared.t("status.open.login")
    @Published var errorMessage: String?
    @Published var progress = 0.0
    @Published var uninstallConfirmed = false
    @Published var configured = false
    @Published var loginStatus = L10n.shared.t("status.opening.login")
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
            && !installOpenCode
            && !installT3
            && !installKilo
            && trimmedCustomClient.isEmpty
    }

    var trimmedCustomClient: String {
        customClient.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    var hasCustomClient: Bool {
        !trimmedCustomClient.isEmpty
    }

    var selectedChoices: [ClientChoice] {
        ClientChoice.offered.filter(isSelected)
    }

    var selectedChoiceSet: Set<ClientChoice> {
        Set(selectedChoices)
    }

    var selectedChoice: ClientChoice {
        selectedChoices.first ?? .codex
    }

    var selectedTitles: [String] {
        var titles = selectedChoices.map(\.title)
        if hasCustomClient { titles.append(trimmedCustomClient) }
        return titles
    }

    var selectedTitleSummary: String {
        Self.joinTitles(selectedTitles)
    }

    static func joinTitles(_ titles: [String]) -> String {
        L10n.shared.join(titles)
    }

    func isSelected(_ choice: ClientChoice) -> Bool {
        switch choice {
        case .codex: return installChatGPT
        case .claude: return installClaude
        case .workbuddy: return installWorkBuddy
        case .claudeDesktop: return installClaudeDesktop
        case .cursor: return installCursor
        case .gemini: return installGemini
        case .cline: return installCline
        case .opencode: return installOpenCode
        case .t3: return installT3
        case .kilo: return installKilo
        }
    }

    func setSelected(_ choice: ClientChoice, _ value: Bool) {
        switch choice {
        case .codex: installChatGPT = value
        case .claude: installClaude = value
        case .workbuddy: installWorkBuddy = value
        case .claudeDesktop: installClaudeDesktop = value
        case .cursor: installCursor = value
        case .gemini: installGemini = value
        case .cline: installCline = value
        case .opencode: installOpenCode = value
        case .t3: installT3 = value
        case .kilo: installKilo = value
        }
    }

    var selectedMatchesConfigured: Bool {
        configured
            && (!selectedChoiceSet.isEmpty || hasCustomClient)
            && selectedChoiceSet == lastConfiguredChoices
            && trimmedCustomClient == lastConfiguredCustom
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
            cursorRunning: installCursor && CursorApp.isRunning(),
            installWorkBuddy: installWorkBuddy,
            workBuddyRunning: installWorkBuddy && WorkBuddyApp.isRunning()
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
        cursorRunning: Bool,
        installWorkBuddy: Bool = false,
        workBuddyRunning: Bool = false
    ) -> String? {
        var names: [String] = []
        if installChatGPT && chatGptRunning { names.append("Codex") }
        if installClaudeDesktop && claudeDesktopRunning { names.append("Claude Desktop") }
        if installClaudeCode && claudeCodeRunning { names.append("Claude Code") }
        if installCursor && cursorRunning { names.append("Cursor") }
        if installWorkBuddy && workBuddyRunning { names.append("WorkBuddy") }
        guard !names.isEmpty else { return nil }
        return L10n.shared.format("status.running", L10n.shared.join(names))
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
        if selectedTitles.isEmpty {
            return L10n.shared.t("status.selected.empty")
        }
        if selectedMatchesConfigured {
            return L10n.shared.format("status.selected.ready", selectedTitleSummary)
        }
        return L10n.shared.format("status.selected.will", selectedTitleSummary)
    }

    func refreshCopy() {
        if screen == .access {
            if errorMessage == nil {
                status = loginStatus.isEmpty ? L10n.shared.t("status.opening.login") : loginStatus
            }
        } else if !busy {
            status = selectedMatchesConfigured
                ? L10n.shared.format("status.already", selectedTitleSummary)
                : normalSelectionStatus
            refreshRunningWarning()
        }
        if screen == .configure, selectedMatchesConfigured, errorMessage == nil, runningWarning == nil {
            status = L10n.shared.format("status.already", selectedTitleSummary)
        }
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
            installWorkBuddy = profile.installWorkBuddy
            // Clients dropped from the product are never restored.
            installClaudeDesktop = false
            installCursor = false
            installGemini = false
            installCline = false
            installOpenCode = false
            installT3 = false
            installKilo = false
            customClient = ""
            let official = profile.installChatGPT
                && profile.installClaudeDesktop
                && !profile.installClaudeCode
                && !profile.installCursor
                && !profile.installGemini
                && !profile.installCline
                && !profile.installOpenCode
                && !profile.installT3
                && !profile.installKilo
                && profile.customClient.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
            let exclusiveCount = [
                profile.installChatGPT, profile.installClaudeCode, profile.installWorkBuddy
            ].filter({ $0 }).count
            if exclusiveCount >= 1 {
                lastConfiguredChoices = selectedChoiceSet
                lastConfigured = selectedChoice
                lastConfiguredCustom = trimmedCustomClient
                lastConfiguredBundle = official
                configured = true
            } else {
                resetToDefaultSelection()
                lastConfigured = nil
                lastConfiguredBundle = false
                lastConfiguredChoices = []
                lastConfiguredCustom = ""
                configured = false
            }
        } else {
            resetToDefaultSelection()
        }
        if !launcher.apiKey.isEmpty {
            let host = URL(string: origin)?.host?.lowercased() ?? ""
            if configured && selectedMatchesConfigured && host == "api.rivoapi.ai" {
                screen = .configure
                status = L10n.shared.format("status.already", selectedTitleSummary)
                progress = 1
            } else {
                screen = .access
                status = L10n.shared.t("status.open.login")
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
        loginStatus = L10n.shared.t("status.opening.login")
        status = loginStatus
        screen = .access
        openSystemLogin()
    }

    func openSystemLogin() {
        guard lastOpenedLoginGeneration != loginGeneration else { return }
        lastOpenedLoginGeneration = loginGeneration
        loginStatus = L10n.shared.t("status.browser.opened")
        status = loginStatus
        errorMessage = nil
        if !SiteLoginBrowser.open() {
            loginStatus = L10n.shared.t("status.browser.failed")
            errorMessage = loginStatus
            status = loginStatus
        }
    }

    func finishConsoleCookies(_ cookies: [HTTPCookie]) {
        let generation = loginGeneration
        loginStatus = L10n.shared.t("status.logged.in")
        status = L10n.shared.t("status.logged.in")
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
        loginStatus = L10n.shared.t("status.key.ready")
        validateLauncher(thenConfigure: true)
    }

    func applyAuthURL(_ url: URL) {
        guard let parsed = LauncherAuthURL.parse(url) else {
            let scheme = url.scheme?.lowercased() ?? ""
            if scheme == ErisedConnection.launcherScheme || scheme == ErisedConnection.legacyLauncherScheme {
                errorMessage = L10n.shared.t("status.callback.bad")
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
        _ = thenConfigure
        busy = true
        errorMessage = nil
        status = L10n.shared.t("status.checking.key")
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
                    if self.selectedChoices.isEmpty {
                        self.resetToDefaultSelection()
                    }
                    self.status = L10n.shared.format("status.key.models", ids.count, gpt, claude)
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

    func resetToDefaultSelection() {
        installChatGPT = true
        installClaude = true
        installWorkBuddy = false
        installClaudeDesktop = false
        installCursor = false
        installGemini = false
        installCline = false
        installOpenCode = false
        installT3 = false
        installKilo = false
        customClient = ""
    }

    func selectClient(_ choice: ClientChoice) {
        setSelected(choice, !isSelected(choice))
        refreshSelectionStatus()
    }

    func refreshSelectionStatus() {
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
        guard !selectedChoices.isEmpty || hasCustomClient else {
            errorMessage = L10n.shared.t("err.select.one")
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
        installDetail = L10n.shared.format("status.installing", selectedTitleSummary)
        status = installDetail
        let request: InstallRequest
        do {
            let originValue = clientOrigin.isEmpty ? launcher.relayBaseUrl : clientOrigin
            let keyValue = clientKey.isEmpty ? launcher.apiKey : clientKey
            let classified = try ErisedRelayAPI.classify(originValue)
            guard ErisedRelayAPI.isPlausibleRelayKey(keyValue) else {
                throw L10n.shared.error("err.incomplete")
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
                installWorkBuddy: installWorkBuddy,
                installClaudeDesktop: installClaudeDesktop,
                installCursor: installCursor,
                installGemini: installGemini,
                installCline: installCline,
                installOpenCode: installOpenCode,
                installT3: installT3,
                installKilo: installKilo,
                customClient: trimmedCustomClient,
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
                    self.lastConfiguredChoices = self.selectedChoiceSet
                    self.lastConfiguredCustom = self.trimmedCustomClient
                    self.configured = true
                    if tools.warnings.isEmpty {
                        self.status = L10n.shared.format("status.done", self.selectedTitleSummary)
                    } else {
                        self.status = L10n.shared.format(
                            "status.done.warn",
                            tools.connectionLabel ?? "",
                            tools.warnings[0]
                        )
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
        if selectedChoices.isEmpty && !hasCustomClient {
            resetToDefaultSelection()
        }
        status = normalSelectionStatus
        errorMessage = nil
        refreshRunningWarning()
    }

    func open(_ choice: ClientChoice) {
        if ClientRuntime.isInstalled(choice) {
            ClientRuntime.launch(choice)
            return
        }
        guard !busy else { return }
        busy = true
        errorMessage = nil
        status = L10n.shared.format("status.installing", choice.title)
        installDetail = status
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                try ClientRuntime.install(choice) { line in
                    DispatchQueue.main.async {
                        self.installDetail = line
                        self.status = line
                    }
                }
                DispatchQueue.main.async {
                    self.busy = false
                    ClientRuntime.launch(choice)
                    self.status = L10n.shared.format("status.done", choice.title)
                }
            } catch {
                DispatchQueue.main.async {
                    self.busy = false
                    self.errorMessage = error.localizedDescription
                }
            }
        }
    }

    func openCodex() {
        ChatGPTApp.open()
    }

    func openClaude() {
        ClaudeCode.open()
    }

    func openSelectedClient() {
        open(selectedChoice)
    }

    func uninstall() {
        busy = true
        do {
            try UninstallService.perform()
            status = L10n.shared.t("status.uninstalled")
            NSApp.terminate(nil)
        } catch {
            busy = false
            errorMessage = error.localizedDescription
        }
    }
}

struct RootView: View {
    @StateObject private var session = Session()
    @ObservedObject private var l10n = L10n.shared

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
        .frame(minWidth: 820, idealWidth: 820, minHeight: 780, idealHeight: 860)
        .environmentObject(l10n)
        .onChange(of: l10n.language) { _, _ in
            session.refreshCopy()
        }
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
    @ObservedObject private var l10n = L10n.shared
    @State private var showingPaste = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            header(
                eyebrow: l10n.t("access.eyebrow"),
                title: l10n.t("access.title"),
                subtitle: l10n.t("access.subtitle")
            )
            FieldCard {
                Text(l10n.t("access.browser.title"))
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Text(l10n.t("access.browser.body"))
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
                    LabeledField(title: l10n.t("access.relay"), text: $session.origin, placeholder: ErisedRelayAPI.defaultOrigin)
                    LabeledField(title: l10n.t("access.key"), text: $session.key, placeholder: l10n.t("access.key.placeholder"), secret: true)
                    Text(l10n.t("access.paste.hint"))
                        .font(.system(size: 12))
                        .foregroundStyle(Palette.muted)
                }
            }
            HStack {
                OutlineButton(title: l10n.t("access.delete"), destructive: true) {
                    session.screen = .uninstall
                }
                OutlineButton(title: l10n.t("access.faq")) { session.screen = .faq }
                OutlineButton(title: showingPaste ? l10n.t("access.paste.hide") : l10n.t("access.paste")) {
                    showingPaste.toggle()
                }
                OutlineButton(title: l10n.t("access.reopen"), action: session.beginSiteLogin)
                Spacer()
                if showingPaste {
                    AccentButton(
                        title: session.busy ? l10n.t("access.verifying") : l10n.t("access.next"),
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
    @ObservedObject private var l10n = L10n.shared

    private var configureSubtitle: String {
        if session.selectedMatchesConfigured {
            return l10n.format("configure.sub.done", session.selectedTitleSummary)
        }
        return l10n.t("configure.sub")
    }

    private var configureButtonTitle: String {
        if session.busy {
            return l10n.t("configure.busy")
        }
        if session.runningWarning != nil {
            return l10n.t("configure.quit.first")
        }
        if session.selectedTitles.isEmpty {
            return l10n.t("configure.pick")
        }
        if session.selectedTitles.count == 1 {
            return session.selectedChoice.configureTitle
        }
        return l10n.format("configure.connect", session.selectedTitleSummary)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            header(
                eyebrow: session.selectedMatchesConfigured
                    ? l10n.t("configure.eyebrow.done")
                    : l10n.t("configure.eyebrow"),
                title: session.selectedMatchesConfigured ? l10n.t("configure.title.done") : l10n.t("configure.title"),
                subtitle: configureSubtitle
            )
            if !session.busy && !session.selectedMatchesConfigured {
                InstallGuideCard()
            }
            ScrollView {
                LazyVGrid(
                    columns: [
                        GridItem(.flexible(), spacing: 12),
                        GridItem(.flexible(), spacing: 12),
                        GridItem(.flexible(), spacing: 12)
                    ],
                    spacing: 12
                ) {
                    ForEach(ClientChoice.offered) { choice in
                        ToolChoice(
                            title: choice.title,
                            asset: choice.asset,
                            selected: session.isSelected(choice),
                            action: { session.selectClient(choice) }
                        )
                    }
                }
                Text(l10n.t("configure.clients.hint"))
                    .font(.system(size: 11))
                    .foregroundStyle(Palette.muted)
                    .padding(.top, 4)
            }
            .frame(maxHeight: 340)
            if session.selectedMatchesConfigured {
                CompletionGuideCard(session: session)
                LazyVGrid(
                    columns: [
                        GridItem(.flexible(), spacing: 12),
                        GridItem(.flexible(), spacing: 12)
                    ],
                    spacing: 12
                ) {
                    ForEach(session.selectedChoices) { choice in
                        LaunchCard(
                            title: choice.title,
                            asset: choice.asset,
                            action: { session.open(choice) }
                        )
                    }
                }
            } else {
                Text(l10n.t("configure.key.hint"))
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
                OutlineButton(title: l10n.t("access.delete"), destructive: true) {
                    session.screen = .uninstall
                }
                OutlineButton(title: l10n.t("access.faq")) { session.screen = .faq }
                OutlineButton(title: l10n.t("configure.switch.account"), action: session.beginSiteLogin)
                Spacer()
                if session.selectedMatchesConfigured {
                    OutlineButton(title: l10n.t("configure.again")) {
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
                        enabled: !session.busy && session.runningWarning == nil && !session.selectedTitles.isEmpty,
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
    @ObservedObject private var l10n = L10n.shared

    private var shortcutNames: String {
        if session.selectedTitles.isEmpty {
            return "Rivo Launcher"
        }
        return l10n.join(session.selectedTitles + ["Rivo Launcher"])
    }

    var body: some View {
        FieldCard {
            HStack(alignment: .top, spacing: 12) {
                Image(systemName: "checkmark.circle.fill")
                    .font(.system(size: 28, weight: .semibold))
                    .foregroundStyle(Palette.success)
                VStack(alignment: .leading, spacing: 6) {
                    Text(l10n.t("complete.title"))
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundStyle(Palette.ink)
                    Text(l10n.format("complete.body", shortcutNames))
                        .font(.system(size: 12))
                        .foregroundStyle(Palette.muted)
                        .fixedSize(horizontal: false, vertical: true)
                    Text(l10n.t("complete.refresh"))
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(Palette.accent)
                }
            }
        }
    }
}

struct InstallGuideCard: View {
    @ObservedObject private var l10n = L10n.shared

    private var rows: [(String, String)] {
        [
            ("wifi", l10n.t("guide.wifi")),
            ("lock.shield", l10n.t("guide.lock")),
            ("shippingbox", l10n.t("guide.install")),
            ("slider.horizontal.3", l10n.t("guide.config"))
        ]
    }

    var body: some View {
        FieldCard {
            VStack(alignment: .leading, spacing: 9) {
                HStack {
                    Text(l10n.t("guide.title"))
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(Palette.ink)
                    Spacer()
                    Text(l10n.t("guide.time"))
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
                Text(l10n.t("guide.stay"))
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(Palette.ink)
            }
        }
    }
}

struct InstallActivityCard: View {
    @ObservedObject var session: Session
    @ObservedObject private var l10n = L10n.shared

    private var stages: [String] {
        [
            l10n.t("activity.s0"),
            l10n.t("activity.s1"),
            l10n.t("activity.s2"),
            l10n.t("activity.s3"),
            l10n.t("activity.s4")
        ]
    }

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
                    Text(l10n.t("activity.title"))
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(Palette.ink)
                    Text(session.installDetail.isEmpty ? session.status : session.installDetail)
                        .font(.system(size: 12))
                        .foregroundStyle(Palette.muted)
                        .lineLimit(2)
                }
                Spacer(minLength: 8)
                TimelineView(.periodic(from: .now, by: 1)) { context in
                    Text(l10n.format("activity.waited", elapsedText(since: session.installStartedAt, now: context.date)))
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
    @ObservedObject private var l10n = L10n.shared

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            header(
                eyebrow: l10n.t("faq.eyebrow"),
                title: l10n.t("faq.title"),
                subtitle: l10n.t("faq.sub")
            )
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    ForEach(l10n.faqItems, id: \.0) { item in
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
                OutlineButton(title: l10n.t("faq.logs")) {
                    NSWorkspace.shared.open(AppPaths.logsDirectory)
                }
                Spacer()
                AccentButton(title: l10n.t("faq.back")) {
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
    @ObservedObject private var l10n = L10n.shared

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            header(
                eyebrow: l10n.t("uninstall.eyebrow"),
                title: l10n.t("uninstall.title"),
                subtitle: l10n.t("uninstall.sub")
            )
            FieldCard {
                Text(l10n.t("uninstall.will"))
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Text(l10n.t("uninstall.will.body"))
                    .foregroundStyle(Palette.muted)
                Text(l10n.t("uninstall.wont"))
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(Palette.ink)
                Text(l10n.t("uninstall.wont.body"))
                    .foregroundStyle(Palette.muted)
                Toggle(l10n.t("uninstall.confirm"), isOn: $session.uninstallConfirmed)
                    .toggleStyle(.checkbox)
                    .foregroundStyle(Palette.ink)
            }
            Spacer()
            HStack {
                OutlineButton(title: l10n.t("uninstall.back")) {
                    session.screen = session.launcher.apiKey.isEmpty ? .access : .configure
                }
                Spacer()
                AccentButton(
                    title: l10n.t("uninstall.go"),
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
    @ObservedObject private var l10n = L10n.shared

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
                Text(l10n.t("complete.launch"))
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
        .accessibilityLabel(L10n.shared.format("configure.open", title))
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
        LanguageSwitcher()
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
