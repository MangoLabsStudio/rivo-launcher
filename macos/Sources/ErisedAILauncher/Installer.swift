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
            throw UserFacingError(message: "请选择一个客户端。")
        }
        var tools = InstalledTools(operation: request.operation)
        try configureTools(request, tools: &tools)
        return tools
    }

    func run(_ request: InstallRequest) throws -> InstalledTools {
        guard request.allowsConfiguration else {
            throw UserFacingError(message: "请选择一个客户端。")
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
            reportStep("shortcuts", .completed, "桌面入口已准备好", 100)
            return tools
        } catch let error as UserFacingError {
            if !activeStep.isEmpty {
                reportStep(activeStep, .failed, "这一步没有完成", -1)
            }
            throw error
        } catch {
            if !activeStep.isEmpty {
                reportStep(activeStep, .failed, "这一步没有完成", -1)
            }
            throw UserFacingError(message: "操作没有完成。请检查网络后重试。")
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
        if request.installCursor {
            if CursorApp.detect().isInstalled {
                reportStep("cursor", .completed, "已检测到 Cursor", 58)
            } else {
                reportStep("cursor", .skipped, "尚未安装 Cursor，配置仍会写入", 58)
            }
        }
        if request.installGemini {
            reportStep("gemini", .skipped, GeminiCLI.detectPath() == nil ? "尚未找到 Gemini CLI，配置仍会写入" : "已检测到 Gemini CLI", 58)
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
        if request.installCline {
            reportStep("cline", .skipped, "Cline 写入编辑器配置，不单独安装应用", 58)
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
            throw UserFacingError(message: "启动器尚未连接，请重新完成第一步。")
        }
        reportStep("config", .running, "正在扫描本机客户端和旧登录冲突", 2)
        log(scanSummary(request))
        try validateAndStore(request)
        reportStep("config", .running, "正在准备 Codex CLI 深度清理", 20)

        var session = try AuthMigration.createBackup(request, log: { self.log($0) })
        session.cleanupPerformed = true
        var codexCompleted = false
        do {
            reportStep("config", .running, "正在安装或准备 Codex CLI 和深度清理代理", 24)
            let codexPath = try CodexCLI.ensureInstalled(log: { self.log($0) })
            reportStep("config", .running, "正在启动深度清理代理", 28)
            let onboarding = try CodexCliOnboardingAgent.run(
                codexPath: codexPath,
                request: request,
                launcherApiKey: request.launcherApiKey,
                launcherRelayBaseUrl: request.launcherRelayBaseUrl,
                launcherRelayModel: request.launcherRelayModel,
                clientTokenHelperPath: AppPaths.clientHelper,
                temporaryRoot: temporaryRoot,
                log: { self.log($0) },
                activity: { self.reportStep("config", .running, $0, $1) }
            )
            codexCompleted = onboarding.success
            log("Codex CLI 接入完成：\(onboarding.summary)")
        } catch {
            log("Codex CLI 接入未完成，切换确定性兼容流程：\(error.localizedDescription)")
            tools.warnings.append(CodexCliOnboardingAgent.fallbackWarning(for: error))
            do {
                try AuthMigration.applyCleanups(request, session: &session, log: { self.log($0) })
            } catch {
                log("确定性清理未完全成功：\(error.localizedDescription)")
            }
        }

        if !codexCompleted {
            if request.installChatGPT {
                reportStep("chatgpt", .running, "正在安装或更新 ChatGPT 桌面版", 50)
                let info = try ChatGPTApp.installOrUpdate(log: { self.log($0) })
                tools.chatGPTLocation = info.location?.path
                tools.chatGPTVersion = info.version.map { "ChatGPT \($0)" }
                reportStep("chatgpt", .completed, "ChatGPT 桌面版已就绪", 58)
            }
            if request.installClaudeCode {
                reportStep("claude", .running, "正在安装或更新 Claude Code", 62)
                let path = try ClaudeCode.installOrUpdate(log: { self.log($0) })
                tools.claudePath = path
                tools.claudeVersion = ClaudeCode.version(at: path)
                reportStep("claude", .completed, "Claude Code 已就绪", 70)
            }
        }
        if request.installClaudeDesktop && !ClaudeDesktopApp.detect().isInstalled {
            reportStep("claude-desktop", .running, "正在下载并安装 Claude Desktop", 72)
            _ = try ClaudeDesktopApp.installOrUpdate(log: { self.log($0) })
            reportStep("claude-desktop", .completed, "Claude Desktop 已安装", 74)
        }
        try configureTools(request, tools: &tools)
        refresh(&tools)
    }

    private func validateAndStore(_ request: InstallRequest) throws {
        _ = try RelayClient.validate(
            apiKey: request.apiKey,
            origin: request.relayBaseUrl
        )
        try KeychainStore.save(request.apiKey, account: .client)
        try KeychainStore.writeHelper(account: .client, to: AppPaths.clientHelper)
        try ConnectionProfileStore.save(profile(from: request))
        reportStep("key", .completed, "客户端 Key 已验证并保存到钥匙串", 18)
    }

    private func configureTools(_ request: InstallRequest, tools: inout InstalledTools) throws {
        activeStep = "config"
        reportStep("config", .running, "正在写入连接配置", 74)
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
        if request.installCursor {
            let origin = try openAIOrigin(for: request)
            try CursorSettingsStore.applyRelay(
                baseURL: origin,
                model: request.relayModel,
                apiKey: request.apiKey
            )
            if !CursorApp.detect().isInstalled {
                tools.warnings.append("尚未安装 Cursor，配置已写入。安装 Cursor 后即可使用。")
            }
            log("Cursor 已写入中转站配置。")
        }
        if request.installGemini {
            let origin = try openAIOrigin(for: request)
            try GeminiCLI.applyRelay(
                baseURL: origin,
                model: request.relayModel,
                helperPath: helper
            )
            if GeminiCLI.detectPath() == nil {
                tools.warnings.append("尚未找到 Gemini CLI，配置和桌面入口已写入。安装官方 Gemini CLI 后即可使用。")
            }
            log("Gemini CLI 已写入中转站配置。")
        }
        if request.installClaudeDesktop {
            try ClaudeDesktopApp.applyRelay(
                baseURL: try anthropicOrigin(for: request),
                model: request.claudeModel,
                apiKey: request.apiKey
            )
            if !ClaudeDesktopApp.detect().isInstalled {
                tools.warnings.append("Claude Desktop 尚未安装，配置已写入。安装 Claude.app 后即可使用。")
            }
            log("Claude Desktop 已写入第三方推理配置。")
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
        refresh(&tools)
        tools.connectionLabel = label(for: request)
        reportStep("config", .completed, "客户端连接配置已完成", 88)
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
            installClaudeDesktop: request.installClaudeDesktop,
            installCursor: request.installCursor,
            installGemini: request.installGemini,
            installCline: request.installCline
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
