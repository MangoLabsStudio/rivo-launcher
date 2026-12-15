import Foundation

enum CodexCliOnboardingAgent {
    static func run(
        codexPath: URL,
        request: InstallRequest,
        launcherApiKey: String,
        launcherRelayBaseUrl: String,
        launcherRelayModel: String,
        clientTokenHelperPath: URL,
        temporaryRoot: URL,
        log: @escaping (String) -> Void,
        activity: @escaping (String, Int) -> Void,
        timeout: TimeInterval = 35 * 60,
        customOnly: Bool = false
    ) throws -> CodexCliOnboardingResult {
        guard FileManager.default.fileExists(atPath: codexPath.path) else {
            throw UserFacingError(message: "Codex CLI 尚未准备好。")
        }
        guard !launcherApiKey.isEmpty, !launcherRelayBaseUrl.isEmpty, !launcherRelayModel.isEmpty else {
            throw UserFacingError(message: "启动器连接信息不完整。")
        }
        guard FileManager.default.fileExists(atPath: clientTokenHelperPath.path) else {
            throw UserFacingError(message: "客户端密钥读取组件尚未准备好。")
        }

        let runRoot = temporaryRoot.appendingPathComponent("codex-onboarding-\(UUID().uuidString)")
        let agentHome = runRoot.appendingPathComponent("codex-home")
        let workRoot = runRoot.appendingPathComponent("workspace")
        let backupRoot = AppPaths.backupsRoot
            .appendingPathComponent("codex-agent", isDirectory: true)
            .appendingPathComponent(timestamp(), isDirectory: true)
        let schemaPath = runRoot.appendingPathComponent("result-schema.json")
        let resultPath = runRoot.appendingPathComponent("result.json")
        try FileManager.default.createDirectory(at: agentHome, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: workRoot, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: backupRoot, withIntermediateDirectories: true)
        try writeAgentConfig(
            to: agentHome.appendingPathComponent("config.toml"),
            helperPath: AppPaths.launcherHelper,
            baseURL: launcherRelayBaseUrl,
            model: launcherRelayModel
        )
        try writeResultSchema(to: schemaPath)
        guard CodexCLI.hasCodeModeHost(in: CodexCLI.binDirectory(for: codexPath)) else {
            throw UserFacingError(message: "Codex CLI 已安装，但深度清理代理 code-mode-host 不可用。")
        }

        let prompt = customOnly
            ? buildCustomOnlyPrompt(
                request: request,
                backupRoot: backupRoot,
                clientTokenHelperPath: clientTokenHelperPath
            )
            : buildPrompt(
                request: request,
                backupRoot: backupRoot,
                workRoot: workRoot,
                clientTokenHelperPath: clientTokenHelperPath
            )
        var activityIndex = 0
        activity("正在启动深度清理代理", 30)
        let result = try ProcessRunner.run(
            executable: codexPath.path,
            arguments: [
                "exec",
                "--ephemeral",
                "--skip-git-repo-check",
                "--json",
                "--color", "never",
                "-s", "danger-full-access",
                "-C", workRoot.path,
                "--output-schema", schemaPath.path,
                "--output-last-message", resultPath.path,
                "-"
            ],
            environment: execEnvironment(codexPath: codexPath, agentHome: agentHome),
            stdin: prompt,
            timeout: timeout,
            onLine: { line in
                let safe = AppPaths.redact(line, keys: [launcherApiKey, request.apiKey])
                let trimmed = safe.trimmingCharacters(in: .whitespaces)
                if trimmed.hasPrefix("{"), let description = describeCodexEvent(trimmed) {
                    activityIndex += 1
                    activity(
                        "步骤 \(activityIndex) · \(description)",
                        min(68, 30 + activityIndex * 2)
                    )
                    return
                }
                log(String(safe.prefix(500)))
            }
        )
        if result.exitCode != 0 {
            throw UserFacingError(message: "Codex CLI 接入任务失败：\(ProcessRunner.lastUsefulLine(result))")
        }
        guard FileManager.default.fileExists(atPath: resultPath.path),
              let data = try? Data(contentsOf: resultPath),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            throw UserFacingError(message: "Codex CLI 已结束，但没有返回接入结果。")
        }
        guard (root["success"] as? Bool) == true else {
            throw UserFacingError(
                message: "Codex CLI 没有完成全部接入：\((root["summary"] as? String) ?? "未返回原因")"
            )
        }
        return CodexCliOnboardingResult(
            success: true,
            summary: (root["summary"] as? String) ?? "Codex CLI 已完成接入。",
            backupDirectory: (root["backup_directory"] as? String) ?? backupRoot.path,
            changedSources: stringArray(root["changed_sources"]),
            installedClients: stringArray(root["installed_clients"])
        )
    }

    static func runCustom(
        codexPath: URL,
        request: InstallRequest,
        launcherApiKey: String,
        launcherRelayBaseUrl: String,
        launcherRelayModel: String,
        clientTokenHelperPath: URL,
        temporaryRoot: URL,
        log: @escaping (String) -> Void,
        activity: @escaping (String, Int) -> Void
    ) throws -> CodexCliOnboardingResult {
        return try run(
            codexPath: codexPath,
            request: request,
            launcherApiKey: launcherApiKey,
            launcherRelayBaseUrl: launcherRelayBaseUrl,
            launcherRelayModel: launcherRelayModel,
            clientTokenHelperPath: clientTokenHelperPath,
            temporaryRoot: temporaryRoot,
            log: log,
            activity: activity,
            timeout: 8 * 60,
            customOnly: true
        )
    }

    static func execEnvironment(codexPath: URL, agentHome: URL) -> [String: String] {
        let bin = CodexCLI.binDirectory(for: codexPath).path
        let current = ProcessInfo.processInfo.environment["PATH"] ?? "/usr/bin:/bin:/usr/sbin:/sbin"
        return [
            "CODEX_HOME": agentHome.path,
            "NO_COLOR": "1",
            "TERM": "dumb",
            "HOME": AppPaths.homeDirectory.path,
            "PATH": "\(bin):\(current)"
        ]
    }

    static func isQuotaError(_ text: String) -> Bool {
        let lowered = text.lowercased()
        return text.contains("额度不足")
            || text.contains("剩余额度")
            || lowered.contains("insufficient_quota")
            || (lowered.contains("403") && (text.contains("额度") || lowered.contains("quota")))
    }

    static func fallbackWarning(for error: Error) -> String {
        let text = error.localizedDescription
        if isQuotaError(text) {
            return "深度清理需要账户余额，已用内置流程完成安装和配置。"
        }
        if text.contains("code-mode") || text.contains("尚未准备好") || text.contains("没有找到") {
            return "深度清理代理未启动，已用内置流程完成安装和配置。"
        }
        return "深度清理没有跑完，已用内置流程完成安装和配置。"
    }

    static func writeAgentConfig(to path: URL, helperPath: URL, baseURL: String, model: String) throws {
        let config = """
        model = "\(CodexConfigPatcher.escapeToml(model))"
        model_provider = "erised_onboarding"
        model_reasoning_effort = "low"
        forced_login_method = "api"
        approval_policy = "never"
        sandbox_mode = "danger-full-access"

        [model_providers.erised_onboarding]
        name = "Rivo Onboarding"
        base_url = "\(CodexConfigPatcher.escapeToml(try ErisedRelayAPI.openAIBase(baseURL)))"
        wire_api = "responses"
        requires_openai_auth = false

        [model_providers.erised_onboarding.auth]
        command = "/bin/bash"
        args = ["\(CodexConfigPatcher.escapeToml(helperPath.path))"]
        timeout_ms = 10000
        refresh_interval_ms = 0
        """
        try config.write(to: path, atomically: true, encoding: .utf8)
    }

    static func writeResultSchema(to path: URL) throws {
        let schema = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "success": {"type": "boolean"},
            "summary": {"type": "string"},
            "backup_directory": {"type": "string"},
            "changed_sources": {
              "type": "array",
              "items": {"type": "string"}
            },
            "installed_clients": {
              "type": "array",
              "items": {"type": "string"}
            }
          },
          "required": ["success", "summary", "backup_directory", "changed_sources", "installed_clients"]
        }
        """
        try schema.write(to: path, atomically: true, encoding: .utf8)
    }

    static func selectedClientSummary(_ request: InstallRequest) -> String {
        var names: [String] = []
        if request.installChatGPT { names.append("ChatGPT desktop") }
        if request.installClaudeDesktop { names.append("Claude Desktop") }
        if request.installClaudeCode { names.append("Claude Code") }
        if request.installCursor { names.append("Cursor") }
        if request.installGemini { names.append("Gemini CLI") }
        if request.installCline { names.append("Cline") }
        if request.installOpenCode { names.append("OpenCode") }
        if request.installT3 { names.append("T3 Code") }
        if request.installKilo { names.append("Kilo Code") }
        if request.hasCustomClient { names.append(request.trimmedCustomClient) }
        if names.isEmpty { return "none" }
        if names.count == 1 { return "\(names[0]) only" }
        if names.count == 2 { return "\(names[0]) and \(names[1])" }
        return names.dropLast().joined(separator: ", ") + ", and " + names.last!
    }

    static func buildPrompt(
        request: InstallRequest,
        backupRoot: URL,
        workRoot: URL,
        clientTokenHelperPath: URL
    ) -> String {
        let selected = selectedClientSummary(request)
        let helperCommand = "/bin/bash \"\(clientTokenHelperPath.path)\""
        let (codexBase, claudeBase, officialMode): (String, String, String)
        switch request.connectionKind {
        case .deepSeekOfficial:
            codexBase = "https://api.deepseek.com/v1"
            claudeBase = "https://api.deepseek.com/anthropic"
            officialMode = "Use the official DeepSeek setup flow for Codex and the Anthropic-compatible DeepSeek endpoint for Claude."
        case .erisedAI:
            codexBase = (try? ErisedRelayAPI.openAIBase(request.relayBaseUrl)) ?? (ErisedRelayAPI.defaultOrigin + "/v1")
            claudeBase = (try? ErisedRelayAPI.normalizeOrigin(request.relayBaseUrl)) ?? ErisedRelayAPI.defaultOrigin
            officialMode = "Use one Rivo relay for both clients."
        case .customRelay:
            codexBase = request.relayBaseUrl
            claudeBase = request.relayBaseUrl
            officialMode = "Use the user-supplied relay for both clients."
        }

        let scopeRules =
            (request.installChatGPT
             ? "Codex/ChatGPT is selected. Inspect its auth files, CODEX_HOME, default ~/.codex, relevant environment variables, Keychain items, VS Code state and CC Switch state.\n"
             : "Codex/ChatGPT is NOT selected. Do not read, log out, clean, install, update, configure, start or verify ChatGPT, Codex config or Codex auth.\n")
            + (request.installClaudeCode
               ? "Claude Code is selected. Inspect its auth files, CLAUDE_CONFIG_DIR, default ~/.claude, relevant environment variables, Keychain items, VS Code state and CC Switch state.\n"
               : "Claude Code is NOT selected. Do not read, log out, clean, install, update, configure, start or verify Claude Code or its auth.\n")
            + (request.installCursor
               ? "Cursor is selected. Update OpenAI override fields only. Do not log out of the Cursor account.\n"
               : "Cursor is NOT selected. Do not read, log out, clean, install, update, configure, start or verify Cursor.\n")
            + (request.installGemini
               ? "Gemini CLI is selected. Inspect ~/.gemini/settings.json, set selectedType gemini-api-key, GOOGLE_GEMINI_BASE_URL to the origin without /v1, OPENAI_BASE_URL to the OpenAI /v1 URL, and a PATH wrapper that injects GEMINI_API_KEY from the helper. Also write ~/.qwen/settings.json OpenAI env for Qwen Code. Do not store a plaintext API key.\n"
               : "Gemini CLI is NOT selected. Do not read, log out, clean, install, update, configure, start or verify Gemini CLI or Qwen Code.\n")
            + (request.installCline
               ? "Cline is selected. Write OpenAI-compatible settings for the Cline VS Code/Cursor extension.\n"
               : "Cline is NOT selected. Do not read, log out, clean, install, update, configure, start or verify Cline.\n")
            + (request.installOpenCode
               ? "OpenCode is selected. Write ~/.config/opencode/opencode.json with both provider (1.x) and providers (2.x) Rivo OpenAI-compatible blocks.\n"
               : "OpenCode is NOT selected. Do not read, clean, install, update, configure, start or verify OpenCode.\n")
            + (request.installT3
               ? "T3 Code is selected. Install T3 Code.app from GitHub pingdotgg/t3code when missing. Merge ~/.t3/userdata/settings.json providerInstances rivo-claude (claudeAgent, ANTHROPIC_BASE_URL / ANTHROPIC_AUTH_TOKEN / empty ANTHROPIC_API_KEY) and rivo-codex (codex, config.codexHome ~/.codex-rivo). Write ~/.codex-rivo/config.toml to the OpenAI-compatible Rivo base URL. Do not silently install ChatGPT or Claude Code unless those clients are also selected.\n"
               : "T3 Code is NOT selected. Do not read, clean, install, update, configure, start or verify T3 Code, ~/.t3 or ~/.codex-rivo.\n")
            + (request.installKilo
               ? "Kilo Code is selected. Write Kilo Code OpenAI settings under VS Code/Cursor/Windsurf globalStorage.\n"
               : "Kilo Code is NOT selected. Do not read, clean, install, update, configure, start or verify Kilo Code.\n")
            + (request.hasCustomClient
               ? "Custom client \(request.trimmedCustomClient) is selected. Codex CLI will write OpenAI-compatible Rivo config for that client only.\n"
               : "Custom client is NOT selected. Do not invent extra clients.\n")
            + (request.installClaudeDesktop
               ? "Claude Desktop is selected. Install Claude.app from the official downloads.claude.ai universal release ZIP when missing, write Claude-3p configLibrary Erised gateway profile, keep the official Anthropic profile, set appliedId to Erised, and enable developer mode. Do not log out of the Claude.app account.\n"
               : "Claude Desktop is NOT selected. Do not read, log out, clean, install, update, configure, start or verify Claude Desktop, Claude.app or Claude-3p.\n")

        let logoutInstruction: String
        if request.installChatGPT && request.installClaudeCode {
            logoutInstruction = "Run official `codex logout` and `claude auth logout` before removing their files.\n"
        } else if request.installChatGPT {
            logoutInstruction = "Run official `codex logout` before removing Codex files.\n"
        } else if request.installClaudeCode {
            logoutInstruction = "Run official `claude auth logout` before removing Claude files.\n"
        } else {
            logoutInstruction = "Do not run Codex or Claude logout. Do not log out of Cursor.\n"
        }

        var installInstruction = ""
        if request.installChatGPT {
            installInstruction += "Install or update ChatGPT desktop from \(LauncherMirrors.chatGPTZipURLs()[0].absoluteString) using curl and ditto. Prefer /Applications, fall back to ~/Applications. Official persistent.oaistatic.com is fallback only. "
        }
        if request.installClaudeCode {
            installInstruction += "Install or update Claude Code from \(LauncherMirrors.claudeBinaryURLs()[0].absoluteString) into ~/.local/bin/claude. Official downloads.claude.ai is fallback only. Do not require the Claude website install script. "
        }
        if request.installCursor {
            installInstruction += "Do not download Cursor. Write OpenAI override configuration into the Cursor user database if present. "
        }
        if request.installGemini {
            installInstruction += "Do not download Gemini CLI unless npm is already present. Write ~/.gemini/settings.json, ~/.qwen/settings.json, and ~/.local/bin/gemini wrapper. "
        }
        if request.installCline {
            installInstruction += "Do not install the Cline extension. Write Cline OpenAI settings under VS Code and Cursor globalStorage. "
        }
        if request.installOpenCode {
            installInstruction += "Do not download OpenCode. Write ~/.config/opencode/opencode.json. "
        }
        if request.installT3 {
            installInstruction += "Install T3 Code.app from the pingdotgg/t3code GitHub latest DMG when missing. "
        }
        if request.installKilo {
            installInstruction += "Do not install Kilo Code. Write Kilo OpenAI settings under editor globalStorage. "
        }
        if request.hasCustomClient {
            installInstruction += "Do not download \(request.trimmedCustomClient) unless a one-line official install already exists on PATH. Prefer writing its OpenAI-compatible config. "
        }
        if request.installClaudeDesktop {
            let releaseURL = LauncherMirrors.claudeDesktopReleasesURL.absoluteString
            installInstruction += "Resolve the current Claude Desktop universal ZIP from \(releaseURL), then install Claude.app when missing. Write Claude-3p configLibrary and developer_settings.json. Keep any existing official Anthropic profile JSON. "
        }
        installInstruction += "Do not install or modify clients that are not selected.\n"

        var configInstruction = ""
        if request.installChatGPT {
            configInstruction += "Configure ChatGPT Codex mode in ~/.codex/config.toml using the target base URL, model and an auth command that executes `/bin/bash` plus the client secret helper. "
        }
        if request.installClaudeCode {
            configInstruction += "Configure Claude settings.json with ANTHROPIC_BASE_URL, ANTHROPIC_MODEL, fallback model and this exact apiKeyHelper command string: \(helperCommand). "
        }
        if request.installCursor {
            configInstruction += "Set Cursor persistentStorage openAIBaseUrl to the OpenAI/Codex base URL, useOpenAIKey true, and aiSettings.openAIModel to the client model. "
        }
        if request.installGemini {
            configInstruction += "Set Gemini CLI auth selectedType gemini-api-key, env GOOGLE_GEMINI_BASE_URL to the origin without /v1, OPENAI_BASE_URL and OPENAI_MODEL, and a ~/.local/bin/gemini wrapper that reads the client secret helper into GEMINI_API_KEY. Also write Qwen Code ~/.qwen/settings.json OpenAI env. Never write selectedType openai. "
        }
        if request.installCline {
            configInstruction += "Set Cline apiProvider openai with openAiBaseUrl and openAiModelId. "
        }
        if request.installOpenCode {
            configInstruction += "Set OpenCode provider.rivo and providers.rivo to the OpenAI-compatible base URL and key. "
        }
        if request.installT3 {
            configInstruction += "Merge T3 providerInstances rivo-claude and rivo-codex. Point rivo-codex at ~/.codex-rivo and write that Codex home to the Rivo OpenAI-compatible base URL. "
        }
        if request.installKilo {
            configInstruction += "Set Kilo Code apiProvider openai with openAiBaseUrl and openAiModelId. "
        }
        if request.hasCustomClient {
            configInstruction += "Configure \(request.trimmedCustomClient) to the OpenAI-compatible Rivo base URL, model, and the client secret helper. "
        }
        if request.installClaudeDesktop {
            configInstruction += "Set Claude Desktop inferenceProvider gateway, inferenceCredentialKind static, inferenceGatewayAuthScheme bearer, inferenceGatewayBaseUrl to the Anthropic origin without /v1, a claude-* model, and appliedId to the Erised profile. Keep the official Anthropic profile. "
        }
        configInstruction += "Never apply the new connection to an unselected client.\n"

        return """
        You are the unattended macOS onboarding agent. Do not ask questions. Work autonomously until only the selected clients are installed, old authentication is removed, and the new connection is configured and verified.

        Selected clients: \(selected).
        Persistent backup directory: \(backupRoot.path)
        Working directory: \(workRoot.path)
        Client OpenAI/Codex base URL: \(codexBase)
        Client Anthropic/Claude base URL: \(claudeBase)
        Client OpenAI model: \(request.relayModel)
        Client Claude model: \(request.claudeModel)
        Client secret helper: \(clientTokenHelperPath.path)

        Claude apiKeyHelper must be a command, never a bare script path. Use exactly: \(helperCommand)

        \(officialMode)

        \(scopeRules)
        Execution order:
        1. Inspect authentication sources only for selected clients and determine which source is effective. Never mutate an unselected client.
        2. Before every mutation, save an exact recoverable file copy or credential-state record under the backup directory and update manifest.json.
        3. \(logoutInstruction)
        4. Clean old OAuth state, auth files, API keys, base URLs, provider state, environment variables, Keychain items and login caches that can override the new connection.
        5. Inspect relevant environment variables, zsh/bash profiles, VS Code settings/extension storage, Keychain, and CC Switch state only within scope. Stay on macOS paths; do not touch other operating systems' package managers, registries, or credential stores.
        6. \(installInstruction)
        7. \(configInstruction)
        8. Preserve sessions, projects, workspace data, MCP servers, plugins, skills, themes, shell files unrelated to authentication, and all non-auth client settings.
        9. Do not modify VPN, system proxy, certificates, firewall, TCC, or unrelated LaunchAgents.
        10. Never print, copy into logs, or commit a usable API key, OAuth token or refresh token.
        11. Create or repair Desktop aliases only for selected clients and the launcher.
        12. Verify only the selected clients' installation, effective base URL/model, helper command and a low-cost real model request. Do not treat HTTP 200 alone as success.
        13. If an operation is unsafe or unsupported, record the exact reason and return success=false. Do not claim success with unresolved required steps.

        Return installed_clients with the client names actually installed and verified. Use bash, curl, ditto, hdiutil, security, osascript and normal file tools as needed. You have full access for this onboarding task.
        """
    }

    static func buildCustomOnlyPrompt(
        request: InstallRequest,
        backupRoot: URL,
        clientTokenHelperPath: URL
    ) -> String {
        let name = request.trimmedCustomClient
        let helperCommand = "/bin/bash \"\(clientTokenHelperPath.path)\""
        let openAIBase = (try? ErisedRelayAPI.openAIBase(request.relayBaseUrl)) ?? (request.relayBaseUrl + "/v1")
        return """
        You are the unattended macOS onboarding agent. Do not ask questions.
        Configure only this custom coding client: \(name).
        Do not install, update, log out, clean, start, or rewrite ChatGPT, Claude Desktop, Claude Code, Cursor, Gemini CLI, Cline, OpenCode, T3 Code, or Kilo Code.

        OpenAI-compatible base URL: \(openAIBase)
        Model: \(request.relayModel)
        Client secret helper: \(clientTokenHelperPath.path)
        Read the key with exactly: \(helperCommand)
        Persistent backup directory: \(backupRoot.path)

        Write \(name)'s documented OpenAI-compatible / OpenAI-compat / custom provider config so it calls Rivo at that base URL with the helper key. Prefer the user's existing config file if present. Backup every file you change. Never print the API key. If \(name) is not installed, write the config anyway and say so in the summary. Return success=true when the config is written.
        """
    }

    static func describeCodexEvent(_ line: String) -> String? {
        guard let data = line.data(using: .utf8),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            return nil
        }
        let eventType = root["type"] as? String ?? ""
        if eventType == "thread.started" { return "Codex CLI 已启动，正在读取当前电脑状态…" }
        if eventType == "turn.started" { return "Codex CLI 正在分析本机环境并规划下一步…" }
        if eventType == "turn.completed" { return "Codex CLI 已完成执行，正在返回接入结果…" }
        if eventType == "error" { return "Codex CLI 遇到问题，正在尝试恢复…" }
        guard eventType == "item.started" || eventType == "item.completed",
              let item = root["item"] as? [String: Any]
        else {
            return nil
        }
        let itemType = item["type"] as? String ?? ""
        let status = item["status"] as? String ?? ""
        let completed = eventType == "item.completed" || status == "completed"
        let failed = status == "failed" || ((item["exit_code"] as? Int) ?? 0) != 0
        if itemType == "command_execution" {
            let action = describeCommand(item["command"] as? String ?? "")
            if failed { return "Codex CLI 的“\(action)”没有成功，正在尝试替代方案…" }
            return completed ? "Codex CLI 已完成“\(action)”，继续检查下一步…" : "Codex CLI 正在\(action)…"
        }
        if itemType == "file_change" {
            return completed ? "Codex CLI 已完成配置文件或备份更新…" : "Codex CLI 正在更新配置文件或备份…"
        }
        return completed ? "Codex CLI 已完成一项内部处理，正在继续…" : "Codex CLI 正在处理接入任务…"
    }

    private static func describeCommand(_ command: String) -> String {
        let value = command.lowercased()
        if value.contains("install.sh") || value.contains("chatgpt") { return "安装或更新客户端" }
        if value.contains("logout") { return "清理旧登录状态" }
        if value.contains("apikeyhelper") || value.contains("settings.json") || value.contains("config.toml") {
            return "写入客户端连接配置"
        }
        if value.contains("security") || value.contains("keychain") { return "检查钥匙串登录残留" }
        if value.contains("curl") || value.contains("/v1/") { return "验证中转站和模型连接" }
        return "执行系统检查"
    }

    private static func stringArray(_ value: Any?) -> [String] {
        (value as? [Any])?.compactMap { ($0 as? String)?.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty } ?? []
    }

    private static func timestamp() -> String {
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyyMMdd-HHmmss"
        return formatter.string(from: Date())
    }
}
