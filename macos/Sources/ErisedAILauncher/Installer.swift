import Foundation

final class InstallerService {
    private let report: (InstallUpdate) -> Void
    private var activeStep = ""
    private var logLock = NSLock()

    init(report: @escaping (InstallUpdate) -> Void) {
        self.report = report
    }

    func applyConfiguration(_ request: InstallRequest) throws -> InstalledTools {
        guard request.allowsConfiguration else {
            throw L10n.shared.error("err.select.one")
        }
        var tools = InstalledTools(operation: request.operation)
        try configureTools(request, tools: &tools)
        return tools
    }

    func run(_ request: InstallRequest) throws -> InstalledTools {
        guard request.allowsConfiguration else {
            throw L10n.shared.error("err.select.one")
        }
        try AppPaths.ensureSupportTree()
        var tools = InstalledTools(operation: request.operation)
        let temporaryRoot = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: temporaryRoot, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: temporaryRoot) }

        do {
            switch request.operation {
            case .installOrUpdate:
                try runInstallOrUpdate(request, tools: &tools)
            case .configureOnly:
                try validateAndStore(request)
                try configureTools(request, tools: &tools)
            case .onboard:
                try runOnboarding(request, tools: &tools, temporaryRoot: temporaryRoot)
            }
            try ShortcutService.create(request: request, tools: tools)
            reportStep("shortcuts", .completed, L10n.shared.t("step.shortcuts"), 100)
            return tools
        } catch let error as UserFacingError {
            if !activeStep.isEmpty {
                reportStep(activeStep, .failed, L10n.shared.t("step.failed"), -1)
            }
            throw error
        } catch {
            if !activeStep.isEmpty {
                reportStep(activeStep, .failed, L10n.shared.t("step.failed"), -1)
            }
            throw L10n.shared.error("err.op.failed")
        }
    }

    private func runInstallOrUpdate(_ request: InstallRequest, tools: inout InstalledTools) throws {
        reportStep("key", .skipped, "安装和更新软件不需要 API Key", 16)
        if request.installChatGPT {
            let info = try ChatGPTApp.installOrUpdate(log: { self.log($0) })
            tools.chatGPTLocation = info.location?.path
            tools.chatGPTVersion = info.version.map { "ChatGPT \($0)" }
            reportStep("chatgpt", .completed, "ChatGPT 桌面版已就绪", 40)
        } else {
            reportStep("chatgpt", .skipped, "未选择 ChatGPT", 38)
        }
        if request.installClaudeCode {
            let path = try ClaudeCode.installOrUpdate(log: { self.log($0) })
            tools.claudePath = path
            tools.claudeVersion = ClaudeCode.version(at: path)
            reportStep("claude", .completed, "Claude Code 已就绪", 55)
        } else {
            reportStep("claude", .skipped, "未选择 Claude Code", 55)
        }
        installOptionalClients(request, tools: &tools, percent: 58)
        if request.installWorkBuddy {
            if WorkBuddyApp.detect().isInstalled {
                reportStep("workbuddy", .completed, L10n.shared.t("step.found.workbuddy"), 58)
            } else {
                reportStep("workbuddy", .skipped, L10n.shared.t("warn.workbuddy.install"), 58)
            }
        } else {
            reportStep("workbuddy", .skipped, L10n.shared.t("step.skip.workbuddy"), 58)
        }
        if request.installClaudeDesktop {
            if ClaudeDesktopApp.detect().isInstalled {
                reportStep("claude-desktop", .completed, "已检测到 Claude Desktop", 58)
            } else {
                reportStep("claude-desktop", .running, "正在下载并安装 Claude Desktop", 58)
                _ = try ClaudeDesktopApp.installOrUpdate(log: { self.log($0) })
                reportStep("claude-desktop", .completed, "Claude Desktop 已安装", 60)
            }
        }
        if request.hasCustomClient {
            reportStep("custom", .skipped, "自定义客户端交给 Codex CLI 配置", 58)
        }
        reportStep("config", .skipped, "未执行配置，可随时使用“一键重新配置”", 88)
    }

    private func runOnboarding(
        _ request: InstallRequest,
        tools: inout InstalledTools,
        temporaryRoot: URL
    ) throws {
        guard !request.launcherApiKey.isEmpty,
              !request.launcherRelayBaseUrl.isEmpty,
              !request.launcherRelayModel.isEmpty
        else {
            throw L10n.shared.error("err.not.connected")
        }
        reportStep("config", .running, L10n.shared.t("step.scan"), 2)
        log(scanSummary(request))
        try validateAndStore(request)

        var session = try AuthMigration.createBackup(request, log: { self.log($0) })
        do {
            try AuthMigration.applyCleanups(request, session: &session, log: { self.log($0) })
            session.cleanupPerformed = true
        } catch {
            log(L10n.shared.format("step.cleanup.partial", error.localizedDescription))
        }

        if request.installChatGPT {
            reportStep("chatgpt", .running, L10n.shared.t("step.install.chatgpt"), 30)
            let info = try ChatGPTApp.installOrUpdate(log: { line in
                self.log(line)
                if L10n.looksLikeDownloadProgress(line) {
                    self.reportStep("chatgpt", .running, line, 45)
                }
            })
            tools.chatGPTLocation = info.location?.path
            tools.chatGPTVersion = info.version.map { "ChatGPT \($0)" }
            reportStep("chatgpt", .completed, L10n.shared.t("step.ready.chatgpt"), 58)
        } else {
            reportStep("chatgpt", .skipped, L10n.shared.t("step.skip.chatgpt"), 38)
        }

        if request.installClaudeCode {
            reportStep("claude", .running, L10n.shared.t("step.install.claude"), 62)
            let path = try ClaudeCode.installOrUpdate(log: { line in
                self.log(line)
                if L10n.looksLikeDownloadProgress(line) {
                    self.reportStep("claude", .running, line, 66)
                }
            })
            tools.claudePath = path
            tools.claudeVersion = ClaudeCode.version(at: path)
            reportStep("claude", .completed, L10n.shared.t("step.ready.claude"), 70)
        }

        if request.installClaudeDesktop {
            if ClaudeDesktopApp.detect().isInstalled {
                reportStep("claude-desktop", .completed, L10n.shared.t("step.found.desktop"), 72)
            } else {
                reportStep("claude-desktop", .running, L10n.shared.t("step.install.desktop"), 72)
                _ = try ClaudeDesktopApp.installOrUpdate(log: { line in
                    self.log(line)
                    if L10n.looksLikeDownloadProgress(line) {
                        self.reportStep("claude-desktop", .running, line, 73)
                    }
                })
                reportStep("claude-desktop", .completed, L10n.shared.t("step.ready.desktop"), 74)
            }
        }

        installOptionalClients(request, tools: &tools, percent: 76)
        try configureTools(request, tools: &tools)
        refresh(&tools)
    }

    private func installOptionalClients(
        _ request: InstallRequest,
        tools: inout InstalledTools,
        percent: Int
    ) {
        installSelected(
            "cursor",
            enabled: request.installCursor,
            runningKey: "step.install.cursor",
            doneKey: "step.ready.cursor",
            name: "Cursor",
            percent: percent,
            tools: &tools
        ) { _ = try CursorApp.installOrUpdate(log: $0) }
        installSelected(
            "gemini",
            enabled: request.installGemini,
            runningKey: "step.install.gemini",
            doneKey: "step.ready.gemini",
            name: "Gemini CLI",
            percent: percent,
            tools: &tools
        ) { try GeminiCLI.installOrUpdate(log: $0) }
        installSelected(
            "opencode",
            enabled: request.installOpenCode,
            runningKey: "step.install.opencode",
            doneKey: "step.ready.opencode",
            name: "OpenCode",
            percent: percent,
            tools: &tools
        ) { try OpenCodeApp.installOrUpdate(log: $0) }
        installSelected(
            "t3",
            enabled: request.installT3,
            runningKey: "step.install.t3",
            doneKey: "step.ready.t3",
            name: "T3 Code",
            percent: percent,
            tools: &tools
        ) { try T3CodeApp.installOrUpdate(log: $0) }
        installSelected(
            "cline",
            enabled: request.installCline,
            runningKey: "step.install.cline",
            doneKey: "step.ready.cline",
            name: "Cline",
            percent: percent,
            tools: &tools
        ) { try ClineApp.installOrUpdate(log: $0) }
        installSelected(
            "kilo",
            enabled: request.installKilo,
            runningKey: "step.install.kilo",
            doneKey: "step.ready.kilo",
            name: "Kilo Code",
            percent: percent,
            tools: &tools
        ) { try KiloCodeApp.installOrUpdate(log: $0) }
    }

    private func installSelected(
        _ id: String,
        enabled: Bool,
        runningKey: String,
        doneKey: String,
        name: String,
        percent: Int,
        tools: inout InstalledTools,
        body: (@escaping (String) -> Void) throws -> Void
    ) {
        guard enabled else { return }
        reportStep(id, .running, L10n.shared.t(runningKey), percent)
        do {
            try body { line in
                self.log(line)
                if L10n.looksLikeDownloadProgress(line) {
                    self.reportStep(id, .running, line, percent)
                }
            }
            reportStep(id, .completed, L10n.shared.t(doneKey), percent)
        } catch {
            tools.warnings.append(L10n.shared.format("warn.install.fail", name, error.localizedDescription))
            log(error.localizedDescription)
            reportStep(id, .skipped, L10n.shared.format("warn.install.fail.short", name), percent)
        }
    }

    private func validateAndStore(_ request: InstallRequest) throws {
        _ = try RelayClient.validate(
            apiKey: request.apiKey,
            origin: request.relayBaseUrl
        )
        try KeychainStore.save(request.apiKey, account: .client)
        try KeychainStore.writeHelper(account: .client, to: AppPaths.clientHelper)
        try ConnectionProfileStore.save(profile(from: request))
        reportStep("key", .completed, L10n.shared.t("step.key.saved"), 18)
    }

    private func configureTools(_ request: InstallRequest, tools: inout InstalledTools) throws {
        activeStep = "config"
        reportStep("config", .running, L10n.shared.t("step.write.config"), 74)
        let helper = AppPaths.clientHelper
        if request.installChatGPT {
            let config = AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml")
            switch request.connectionKind {
            case .deepSeekOfficial:
                try CodexConfigPatcher.applyDeepSeek(configPath: config, helperPath: helper)
            case .erisedAI:
                try CodexConfigPatcher.applyRelay(
                    configPath: config,
                    helperPath: helper,
                    baseURL: try ErisedRelayAPI.openAIBase(request.relayBaseUrl),
                    model: request.relayModel,
                    backupDirectory: AppPaths.backupsRoot.appendingPathComponent("codex-erised")
                )
            case .customRelay:
                try CodexConfigPatcher.applyRelay(
                    configPath: config,
                    helperPath: helper,
                    baseURL: request.relayBaseUrl,
                    model: request.relayModel,
                    backupDirectory: AppPaths.backupsRoot.appendingPathComponent("codex-relay")
                )
            }
            log("ChatGPT 的 Codex 模式已写入中转站配置。")
            // Old chats carry their own provider, so point them at Rivo too.
            // OpenAI-official configs never call the relay without this.
            let migrated = CodexSessions.migrateProvider(
                homeDirectory: AppPaths.homeDirectory,
                provider: CodexConfigPatcher.relayProviderID,
                backupRoot: AppPaths.backupsRoot.appendingPathComponent("codex-sessions", isDirectory: true),
                log: { self.log($0) }
            )
            if migrated.changed == 0 && migrated.failed == 0 {
                log("历史 Codex 会话已经全部指向中转站。")
            }
        }
        if request.installClaudeCode {
            switch request.connectionKind {
            case .deepSeekOfficial:
                try ClaudeSettingsStore.applyDeepSeek(helperPath: helper)
            case .erisedAI:
                try ClaudeSettingsStore.applyRelay(
                    model: request.claudeModel,
                    baseURL: try ErisedRelayAPI.normalizeOrigin(request.relayBaseUrl),
                    helperPath: helper
                )
            case .customRelay:
                try ClaudeSettingsStore.applyRelay(
                    model: request.claudeModel,
                    baseURL: request.relayBaseUrl,
                    helperPath: helper
                )
            }
            log("Claude Code 已写入中转站配置。")
        }
        if request.installWorkBuddy {
            try WorkBuddyApp.applyRelay(
                baseURL: try openAIOrigin(for: request),
                gptModel: request.relayModel,
                claudeModel: request.claudeModel,
                apiKey: request.apiKey
            )
            if !WorkBuddyApp.detect().isInstalled {
                tools.warnings.append(L10n.shared.t("warn.workbuddy.missing"))
            }
            log("WorkBuddy 已写入自定义模型配置。")
        }
        if request.installCursor {
            let origin = try openAIOrigin(for: request)
            try CursorSettingsStore.applyRelay(
                baseURL: origin,
                model: request.relayModel,
                apiKey: request.apiKey
            )
            if !CursorApp.detect().isInstalled {
                tools.warnings.append(L10n.shared.t("warn.cursor.missing"))
            }
            log("Cursor 已写入中转站配置。")
        }
        if request.installGemini {
            let origin = try openAIOrigin(for: request)
            let geminiOrigin = try geminiOrigin(for: request)
            try GeminiCLI.applyRelay(
                openAIBaseURL: origin,
                geminiBaseURL: geminiOrigin,
                model: request.relayModel,
                helperPath: helper
            )
            if GeminiCLI.detectPath() == nil {
                tools.warnings.append(L10n.shared.t("warn.gemini.missing"))
            }
            log("Gemini CLI 已写入 Gemini 原生协议和 OpenAI 兼容配置。")
        }
        if request.installClaudeDesktop {
            do {
                try ClaudeDesktopApp.applyRelay(
                    baseURL: try anthropicOrigin(for: request),
                    model: request.claudeModel,
                    apiKey: request.apiKey
                )
                if !ClaudeDesktopApp.detect().isInstalled {
                    tools.warnings.append(L10n.shared.t("warn.desktop.missing"))
                }
                log("Claude Desktop 已写入第三方推理配置。")
            } catch {
                tools.warnings.append(L10n.shared.format("warn.desktop.fail", error.localizedDescription))
                log("Claude Desktop 配置未完成：\(error.localizedDescription)")
            }
        }
        if request.installCline {
            let origin = try openAIOrigin(for: request)
            try ClineApp.applyRelay(
                baseURL: origin,
                model: request.relayModel,
                apiKey: request.apiKey
            )
            log("Cline 已写入中转站配置。")
        }
        if request.installOpenCode {
            let origin = try openAIOrigin(for: request)
            try OpenCodeApp.applyRelay(
                baseURL: origin,
                gptModel: request.relayModel,
                claudeModel: request.claudeModel,
                apiKey: request.apiKey
            )
            if OpenCodeApp.detectPath() == nil {
                tools.warnings.append(L10n.shared.t("warn.opencode.missing"))
            }
            log("OpenCode 已写入中转站配置。")
        }
        if request.installT3 {
            try T3CodeApp.applyRelay(
                anthropicOrigin: try anthropicOrigin(for: request),
                openAIBase: try openAIOrigin(for: request),
                gptModel: request.relayModel,
                claudeModel: request.claudeModel,
                apiKey: request.apiKey,
                helperPath: helper,
                includeOpenCode: request.installOpenCode
            )
            if T3CodeApp.detectPath() == nil {
                tools.warnings.append(L10n.shared.t("warn.t3.missing"))
            }
            if ClaudeCode.detectPath() == nil && ChatGPTApp.detect().isInstalled == false && OpenCodeApp.detectPath() == nil {
                tools.warnings.append(L10n.shared.t("warn.t3.agents"))
            }
            log("T3 Code 已写入 Rivo Claude 和 Rivo Codex 实例。")
        }
        if request.installKilo {
            let origin = try openAIOrigin(for: request)
            try KiloCodeApp.applyRelay(
                baseURL: origin,
                model: request.relayModel,
                apiKey: request.apiKey
            )
            log("Kilo Code 已写入中转站配置。")
        }
        try configureCustomClient(request, tools: &tools)
        refresh(&tools)
        tools.connectionLabel = label(for: request)
        reportStep("config", .completed, L10n.shared.t("step.config.done"), 88)
    }

    private func configureCustomClient(_ request: InstallRequest, tools: inout InstalledTools) throws {
        guard request.hasCustomClient else { return }
        let name = request.trimmedCustomClient
        reportStep("custom", .running, L10n.shared.format("step.custom.running", name), 82)
        guard let codex = CodexCLI.detectExisting() else {
            tools.warnings.append(L10n.shared.format("warn.custom.codex", name))
            reportStep("custom", .skipped, L10n.shared.t("warn.custom.codex.short"), 84)
            return
        }
        let temporaryRoot = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-custom-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: temporaryRoot, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: temporaryRoot) }
        do {
            let result = try CodexCliOnboardingAgent.runCustom(
                codexPath: codex,
                request: request,
                launcherApiKey: request.launcherApiKey.isEmpty ? request.apiKey : request.launcherApiKey,
                launcherRelayBaseUrl: request.launcherRelayBaseUrl.isEmpty ? request.relayBaseUrl : request.launcherRelayBaseUrl,
                launcherRelayModel: request.launcherRelayModel.isEmpty ? request.relayModel : request.launcherRelayModel,
                clientTokenHelperPath: AppPaths.clientHelper,
                temporaryRoot: temporaryRoot,
                log: { self.log($0) },
                activity: { detail, percent in
                    self.reportStep("custom", .running, detail, min(87, max(82, percent)))
                }
            )
            log(result.summary)
            reportStep("custom", .completed, L10n.shared.format("step.custom.done", name), 87)
        } catch {
            tools.warnings.append(L10n.shared.format("warn.custom.fail", name, error.localizedDescription))
            log("自定义客户端 \(name) 未完成：\(error.localizedDescription)")
            reportStep("custom", .skipped, L10n.shared.format("warn.custom.fail.short", name), 84)
        }
    }

    private func refresh(_ tools: inout InstalledTools) {
        let chat = ChatGPTApp.detect()
        tools.chatGPTLocation = chat.location?.path
        tools.chatGPTVersion = chat.version.map { "ChatGPT \($0)" }
        tools.claudePath = ClaudeCode.detectPath()
        if let path = tools.claudePath {
            tools.claudeVersion = ClaudeCode.version(at: path)
        }
    }

    private func scanSummary(_ request: InstallRequest) -> String {
        var lines = ["自动接入扫描结果："]
        let chat = ChatGPTApp.detect()
        lines.append(request.installChatGPT
            ? "ChatGPT：\(chat.isInstalled ? (chat.location?.path ?? "已安装") : "未安装")"
            : "ChatGPT：未选择")
        lines.append(request.installClaudeCode
            ? "Claude Code：\(ClaudeCode.detectPath() ?? "未安装")"
            : "Claude Code：未选择")
        lines.append(request.installWorkBuddy
            ? "WorkBuddy：\(WorkBuddyApp.detect().location?.path ?? "未安装")"
            : "WorkBuddy：未选择")
        lines.append(request.installClaudeDesktop
            ? "Claude Desktop：\(ClaudeDesktopApp.detect().location?.path ?? "未安装")"
            : "Claude Desktop：未选择")
        lines.append(request.installCursor
            ? "Cursor：\(CursorApp.detect().location?.path ?? "未安装")"
            : "Cursor：未选择")
        lines.append(request.installGemini
            ? "Gemini CLI：\(GeminiCLI.detectPath() ?? "未安装")"
            : "Gemini CLI：未选择")
        lines.append(request.installCline ? "Cline：写入编辑器配置" : "Cline：未选择")
        lines.append(request.installOpenCode
            ? "OpenCode：\(OpenCodeApp.detectPath() ?? "未安装")"
            : "OpenCode：未选择")
        lines.append(request.installT3
            ? "T3 Code：\(T3CodeApp.detectPath() ?? "未安装")"
            : "T3 Code：未选择")
        lines.append(request.installKilo ? "Kilo Code：写入编辑器配置" : "Kilo Code：未选择")
        lines.append(request.hasCustomClient
            ? "自定义：\(request.trimmedCustomClient)（Codex CLI）"
            : "自定义：未填写")
        let envHits = AuthMigration.environmentNames.filter {
            !(ProcessInfo.processInfo.environment[$0] ?? "").isEmpty
        }
        if !envHits.isEmpty {
            lines.append("冲突环境变量：\(envHits.joined(separator: ", "))")
        }
        lines.append(ResidueScanner.summary(request))
        return lines.joined(separator: "\n")
    }

    private func profile(from request: InstallRequest) -> ConnectionProfile {
        ConnectionProfile(
            connectionVersion: ErisedConnection.profileVersion,
            useCustomRelay: request.useCustomRelay,
            relayBaseUrl: request.relayBaseUrl,
            relayModel: request.relayModel,
            claudeModel: request.claudeModel,
            connectionKind: request.connectionKind.rawValue,
            installChatGPT: request.installChatGPT,
            installClaudeCode: request.installClaudeCode,
            installWorkBuddy: request.installWorkBuddy,
            installClaudeDesktop: request.installClaudeDesktop,
            installCursor: request.installCursor,
            installGemini: request.installGemini,
            installCline: request.installCline,
            installOpenCode: request.installOpenCode,
            installT3: request.installT3,
            installKilo: request.installKilo,
            customClient: request.trimmedCustomClient
        )
    }

    private func openAIOrigin(for request: InstallRequest) throws -> String {
        switch request.connectionKind {
        case .deepSeekOfficial:
            return "https://api.deepseek.com/v1"
        case .erisedAI:
            return try ErisedRelayAPI.openAIBase(request.relayBaseUrl)
        case .customRelay:
            return request.relayBaseUrl
        }
    }

    private func geminiOrigin(for request: InstallRequest) throws -> String {
        switch request.connectionKind {
        case .deepSeekOfficial:
            return "https://api.deepseek.com"
        case .erisedAI:
            return try ErisedRelayAPI.normalizeOrigin(request.relayBaseUrl)
        case .customRelay:
            let origin = try ErisedRelayAPI.normalizeOrigin(request.relayBaseUrl)
            return origin
        }
    }

    private func anthropicOrigin(for request: InstallRequest) throws -> String {
        switch request.connectionKind {
        case .deepSeekOfficial:
            return "https://api.deepseek.com/anthropic"
        case .erisedAI:
            return try ErisedRelayAPI.normalizeOrigin(request.relayBaseUrl)
        case .customRelay:
            return request.relayBaseUrl
        }
    }

    private func label(for request: InstallRequest) -> String {
        switch request.connectionKind {
        case .customRelay:
            return "自定义中转站 · \(URL(string: request.relayBaseUrl)?.host ?? request.relayBaseUrl) · \(request.relayModel)"
        case .deepSeekOfficial:
            return "DeepSeek 官方 · deepseek-flash"
        case .erisedAI:
            return "Rivo 中转站 · \(request.relayModel)"
        }
    }

    private func reportStep(_ id: String, _ state: StepState, _ detail: String, _ percent: Int) {
        activeStep = id
        log(detail)
        report(InstallUpdate(stepId: id, state: state, detail: detail, overallPercent: percent, logLine: detail))
    }

    private func log(_ line: String) {
        let safe = AppPaths.redact(line, keys: [])
        logLock.lock()
        defer { logLock.unlock() }
        try? FileManager.default.createDirectory(at: AppPaths.logsDirectory, withIntermediateDirectories: true)
        let stamped = "\(ISO8601DateFormatter().string(from: Date())) \(safe)\n"
        if let handle = try? FileHandle(forWritingTo: AppPaths.lastInstallLog) {
            handle.seekToEndOfFile()
            handle.write(Data(stamped.utf8))
            try? handle.close()
        } else {
            try? stamped.write(to: AppPaths.lastInstallLog, atomically: true, encoding: .utf8)
        }
    }
}
