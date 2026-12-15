import Foundation
import SQLite3

enum SelfTest {
    static var exitCode: Int32 = 0

    static func tryRun(_ args: [String]) -> Bool {
        var logPath = FileManager.default.temporaryDirectory.appendingPathComponent("ErisedAILauncher-self-test.log")
        var requested = false
        for argument in args {
            if argument == "--self-test" {
                requested = true
            } else if argument.hasPrefix("--self-test-log=") {
                logPath = URL(fileURLWithPath: String(argument.dropFirst("--self-test-log=".count)))
                requested = true
            }
        }
        guard requested else { return false }

        let originalHome = AppPaths.homeDirectory
        let originalSupport = AppPaths.supportRoot
        let temp = FileManager.default.temporaryDirectory.appendingPathComponent("erised-launcher-self-test-\(UUID().uuidString)")
        AppPaths.useTemporaryRoot(temp)
        try? FileManager.default.createDirectory(at: AppPaths.homeDirectory, withIntermediateDirectories: true)
        try? AppPaths.ensureSupportTree()

        var results: [String] = []
        var failures = 0
        func run(_ name: String, _ body: () throws -> Void) {
            do {
                try body()
                results.append("PASS \(name)")
            } catch {
                failures += 1
                results.append("FAIL \(name): \(error.localizedDescription)")
            }
        }

        run("origin normalize") { try testOriginNormalize() }
        run("connection classify") { try testClassify() }
        run("relay key validation") { try testKeys() }
        run("Codex config helper") { try testCodexConfig() }
        run("codex session provider migration") { try testCodexSessionMigration() }
        run("Claude settings helper") { try testClaudeSettings() }
        run("onboarding prompt contract") { try testPrompt() }
        run("auth migration encryption") { try AuthMigration.roundTripSelfTest() }
        run("agent config uses bash") { try testAgentConfig() }
        run("codex tarball binary name") { try testCodexBinaryFinder() }
        run("codex code-mode host required") { try testCodexHostRequired() }
        run("onboarding host path and quota warning") { try testOnboardingHostPath() }
        run("erised download mirrors") { try testMirrors() }
        run("codex package layout finder") { try testCodexPackageFinder() }
        run("Cursor OpenAI override") { try testCursorSettings() }
        run("Gemini CLI OpenAI env") { try testGeminiSettings() }
        run("Cline OpenAI settings") { try testClineSettings() }
        run("community harness settings") { try testCommunityHarnessSettings() }
        run("Claude Desktop 3P library") { try testClaudeDesktopSettings() }
        run("exclusive client configure") { try testExclusiveInstallerConfigure() }
        run("client selection toggles") { try testClientSelectionToggles() }
        run("language catalog") { try testLanguageCatalog() }
        run("direct install URLs") { try testDirectInstallURLs() }
        run("exclusive client prompts") { try testExclusivePrompts() }
        run("model catalog pickers") { try testModelPickers() }
        run("console mint parse") { try testConsoleMint() }
        run("launcher auth callback") { try testAuthCallback() }
        run("system browser sign-in url") { try testSystemBrowserSignIn() }
        run("official ChatGPT/Claude switch") { try testOfficialAppSwitch() }
        run("selected running client warnings") { try testRunningClientWarnings() }
        run("Cursor running write guard") { try testCursorRunningGuard() }
        run("complex Codex residue") { try testComplexCodexResidue() }
        run("complex Claude residue") { try testComplexClaudeResidue() }

        results.append(failures == 0 ? "PASS all tests" : "FAIL \(failures) test(s)")
        try? results.joined(separator: "\n").write(to: logPath, atomically: true, encoding: .utf8)
        FileHandle.standardOutput.write(Data((results.joined(separator: "\n") + "\n").utf8))
        AppPaths.homeDirectory = originalHome
        AppPaths.supportRoot = originalSupport
        try? FileManager.default.removeItem(at: temp)
        exitCode = failures == 0 ? 0 : 1
        return true
    }

    private static func testOriginNormalize() throws {
        let origin = try ErisedRelayAPI.normalizeOrigin("https://api.erisedai.com/v1/")
        try require(origin == "https://api.erisedai.com", "expected stripped origin, got \(origin)")
        let rivo = try ErisedRelayAPI.normalizeOrigin("https://api.rivoapi.ai/v1/")
        try require(rivo == "https://api.rivoapi.ai", "expected rivo origin, got \(rivo)")
        try require(ErisedRelayAPI.defaultOrigin == "https://api.rivoapi.ai", "default origin is rivo")
        do {
            _ = try ErisedRelayAPI.normalizeOrigin("http://example.com")
            throw UserFacingError(message: "public HTTP should fail")
        } catch is UserFacingError {
        }
    }

    private static func testClassify() throws {
        let erised = try ErisedRelayAPI.classify("https://api.erisedai.com/v1")
        try require(erised.0 == .erisedAI, "erised kind")
        let rivo = try ErisedRelayAPI.classify("https://api.rivoapi.ai/v1")
        try require(rivo.0 == .erisedAI, "rivo kind")
        let deepseek = try ErisedRelayAPI.classify("https://api.deepseek.com")
        try require(deepseek.0 == .deepSeekOfficial, "deepseek kind")
        let custom = try ErisedRelayAPI.classify("https://relay.example.com")
        try require(custom.0 == .customRelay && custom.2, "custom kind")
    }

    private static func testKeys() throws {
        try require(ErisedRelayAPI.isPlausibleRelayKey("sk-test-123456"), "plausible key")
        try require(!ErisedRelayAPI.isPlausibleRelayKey("sk-\nnope"), "newline key")
        try require(!ErisedRelayAPI.isPlausibleRelayKey("short"), "short key")
    }

    private static func testCodexConfig() throws {
        let config = AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml")
        let helper = AppPaths.clientHelper
        try CodexConfigPatcher.applyRelay(
            configPath: config,
            helperPath: helper,
            baseURL: "https://api.erisedai.com/v1",
            model: "gpt-6.1-sol",
            backupDirectory: AppPaths.backupsRoot.appendingPathComponent("self-test")
        )
        let text = try String(contentsOf: config, encoding: .utf8)
        try require(text.contains("base_url = \"https://api.erisedai.com/v1\""), "base url")
        try require(text.contains("requires_openai_auth = false"), "relay does not demand openai auth")
        try require(text.contains("command = \"/bin/bash\""), "bash helper")
        try require(!text.lowercased().contains("powershell"), "no powershell")
        try require(text.contains("model = \"gpt-6.1-sol\""), "model")
    }

    private static func testCodexSessionMigration() throws {
        let root = FileManager.default.temporaryDirectory
            .appendingPathComponent("codex-sessions-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let home = root.appendingPathComponent("home", isDirectory: true)
        let file = home.appendingPathComponent(".codex/sessions/2026/12/07/s.jsonl")
        try FileManager.default.createDirectory(
            at: file.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        let meta = #"{"timestamp":"2026-12-07T09:33:51.000Z","type":"session_meta","payload":{"model_provider":"openai","session_id":"s1"}}"#
        let later = #"{"type":"event_msg","payload":{"model_provider":"openai"}}"#
        try (meta + "\n" + later + "\n").write(to: file, atomically: true, encoding: .utf8)

        let backupRoot = root.appendingPathComponent("backup", isDirectory: true)
        let first = CodexSessions.migrateProvider(
            homeDirectory: home,
            provider: CodexConfigPatcher.relayProviderID,
            backupRoot: backupRoot,
            log: { _ in }
        )
        try require(first.changed == 1, "old chat is repointed")
        let text = try String(contentsOf: file, encoding: .utf8)
        try require(text.contains("\"model_provider\":\"fastagent_relay\""), "session meta rewritten")
        try require(text.contains(later), "later lines stay untouched")
        let backup = backupRoot
            .appendingPathComponent("2026/12/07/s.jsonl")
        try require(FileManager.default.fileExists(atPath: backup.path), "backup kept")

        let second = CodexSessions.migrateProvider(
            homeDirectory: home,
            provider: CodexConfigPatcher.relayProviderID,
            backupRoot: backupRoot,
            log: { _ in }
        )
        try require(second.changed == 0, "second run is a no-op")
    }

    private static func testClaudeSettings() throws {
        let helper = AppPaths.clientHelper
        try ClaudeSettingsStore.applyRelay(
            model: "gpt-6.1-sol",
            baseURL: "https://api.erisedai.com",
            helperPath: helper
        )
        let text = try String(contentsOf: ClaudeSettingsStore.settingsURL(), encoding: .utf8)
        try require(text.contains("ANTHROPIC_BASE_URL"), "base url env")
        try require(text.contains("/bin/bash"), "bash helper")
        try require(!text.lowercased().contains(".ps1"), "no powershell helper")
    }

    private static func testPrompt() throws {
        let request = InstallRequest(
            apiKey: "sk-fastagent-self-test-1234567890",
            launcherApiKey: "sk-fastagent-self-test-1234567890",
            launcherRelayBaseUrl: ErisedRelayAPI.defaultOrigin,
            launcherRelayModel: ErisedRelayAPI.defaultAgentModel,
            installChatGPT: true,
            installClaudeCode: true,
            installClaudeDesktop: false,
            installCursor: false,
            installGemini: false,
            installCline: false,
            useCustomRelay: false,
            relayBaseUrl: ErisedRelayAPI.defaultOrigin,
            relayModel: ErisedRelayAPI.defaultClientModel,
            claudeModel: ErisedRelayAPI.defaultClaudeModel,
            connectionKind: .erisedAI,
            operation: .onboard
        )
        let prompt = CodexCliOnboardingAgent.buildPrompt(
            request: request,
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(prompt.contains("macOS onboarding agent"), "macos agent")
        try require(prompt.contains("Keychain"), "keychain cleanup")
        try require(!prompt.lowercased().contains("winget"), "no winget")
        try require(!prompt.lowercased().contains("wsl"), "no wsl")
        try require(prompt.contains("/bin/bash"), "bash helper command")
        try require(prompt.contains("api.erisedai.com/launcher/macos"), "erised mirror")
        try require(!prompt.contains("claude.ai/install.sh"), "no claude install.sh requirement")
        try require(prompt.contains("Cursor is NOT selected"), "cursor excluded")
        try require(prompt.contains("Gemini CLI is NOT selected"), "gemini excluded")
        try require(prompt.contains("Cline is NOT selected"), "cline excluded")
        try require(prompt.contains("OpenCode is NOT selected"), "opencode excluded")
        try require(prompt.contains("T3 Code is NOT selected"), "t3 excluded")
        try require(prompt.contains("Kilo Code is NOT selected"), "kilo excluded")
        try require(prompt.contains("Custom client is NOT selected"), "custom excluded")
        try require(prompt.contains("Claude Desktop is NOT selected"), "desktop excluded")
    }

    private static func testCursorSettings() throws {
        try CursorSettingsStore.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            model: "gpt-6.1-sol",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let db = CursorSettingsStore.databaseURL()
        try require(FileManager.default.fileExists(atPath: db.path), "cursor db")
        var handle: OpaquePointer?
        guard sqlite3_open(db.path, &handle) == SQLITE_OK, let dbHandle = handle else {
            throw UserFacingError(message: "cursor db open")
        }
        defer { sqlite3_close(dbHandle) }
        var statement: OpaquePointer?
        defer { sqlite3_finalize(statement) }
        let sql = "SELECT value FROM ItemTable WHERE key = ?"
        guard sqlite3_prepare_v2(dbHandle, sql, -1, &statement, nil) == SQLITE_OK else {
            throw UserFacingError(message: "cursor db prepare")
        }
        sqlite3_bind_text(statement, 1, CursorSettingsStore.persistentKey, -1, unsafeBitCast(-1, to: sqlite3_destructor_type.self))
        guard sqlite3_step(statement) == SQLITE_ROW,
              let bytes = sqlite3_column_blob(statement, 0)
        else {
            throw UserFacingError(message: "cursor persistent missing")
        }
        let data = Data(bytes: bytes, count: Int(sqlite3_column_bytes(statement, 0)))
        let text = String(data: data, encoding: .utf8) ?? ""
        try require(text.contains("https://api.erisedai.com/v1"), "cursor base url")
        try require(text.contains("gpt-6.1-sol"), "cursor model")
        try require(!text.contains("sk-fastagent"), "cursor json has no key")
    }

    private static func testGeminiSettings() throws {
        try GeminiCLI.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            model: "gpt-6.1-sol",
            helperPath: AppPaths.clientHelper
        )
        let text = try String(contentsOf: GeminiCLI.settingsURL(), encoding: .utf8)
        try require(text.contains("OPENAI_BASE_URL"), "gemini base")
        try require(text.contains("https://api.erisedai.com/v1"), "gemini url")
        try require(text.contains("GOOGLE_GEMINI_BASE_URL"), "gemini native base")
        try require(text.contains("https://api.erisedai.com\""), "gemini origin without /v1")
        try require(text.contains("gemini-api-key"), "gemini auth type")
        try require(!text.contains("selectedType\": \"openai"), "gemini no openai selectedType")
        try require(!text.contains("selectedAuthType\": \"openai"), "gemini no openai selectedAuthType")
        try require(!text.contains("OPENAI_API_KEY"), "gemini no plaintext key")
        try require(!text.contains("GEMINI_API_KEY"), "gemini settings no key")
        let wrapper = try String(contentsOf: GeminiCLI.wrapperURL(), encoding: .utf8)
        try require(wrapper.contains("/bin/bash"), "gemini helper")
        try require(wrapper.contains("rivo-launcher-gemini-wrapper"), "gemini wrapper marker")
        try require(wrapper.contains("GEMINI_API_KEY"), "gemini wrapper key")
        try require(wrapper.contains("GOOGLE_GEMINI_BASE_URL"), "gemini wrapper origin")
        try require(wrapper.contains("command -v gemini"), "gemini runtime resolve")
        try require(!wrapper.contains("exec \"gemini\""), "gemini wrapper no bare exec")
        let envText = try String(contentsOf: GeminiCLI.envFileURL(), encoding: .utf8)
        try require(envText.contains("GOOGLE_GEMINI_BASE_URL"), "gemini dotenv origin")
        try require(envText.contains("https://api.erisedai.com"), "gemini dotenv url")
        let qwen = try String(contentsOf: GeminiCLI.qwenSettingsURL(), encoding: .utf8)
        try require(qwen.contains("OPENAI_BASE_URL"), "qwen openai base")
        try require(!qwen.contains("OPENAI_API_KEY"), "qwen no plaintext key")
    }

    private static func testCommunityHarnessSettings() throws {
        try OpenCodeApp.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            gptModel: "gpt-6.1-sol",
            claudeModel: "claude-sonnet-5",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let opencode = try String(contentsOf: OpenCodeApp.configURL(), encoding: .utf8)
        try require(opencode.contains("\"provider\""), "opencode v1")
        try require(opencode.contains("\"providers\""), "opencode v2")
        try require(opencode.contains("https://api.erisedai.com/v1"), "opencode url")
        try require(opencode.contains("gpt-6.1-sol"), "opencode gpt")

        try T3CodeApp.applyRelay(
            anthropicOrigin: "https://api.erisedai.com",
            openAIBase: "https://api.erisedai.com/v1",
            gptModel: "gpt-6.1-sol",
            claudeModel: "claude-sonnet-5",
            apiKey: "sk-fastagent-self-test-1234567890",
            helperPath: AppPaths.clientHelper,
            includeOpenCode: true
        )
        let t3 = try String(contentsOf: T3CodeApp.settingsURL(), encoding: .utf8)
        try require(t3.contains("\"rivo-claude\""), "t3 claude instance")
        try require(t3.contains("\"rivo-codex\""), "t3 codex instance")
        try require(t3.contains("\"rivo-opencode\""), "t3 opencode instance")
        try require(t3.contains("claudeAgent"), "t3 claude driver")
        try require(t3.contains("ANTHROPIC_AUTH_TOKEN"), "t3 claude token")
        try require(t3.contains(".codex-rivo"), "t3 isolated codex home")
        let t3Codex = try String(
            contentsOf: T3CodeApp.rivoCodexHome().appendingPathComponent("config.toml"),
            encoding: .utf8
        )
        try require(t3Codex.contains("https://api.erisedai.com/v1"), "t3 codex url")

        try KiloCodeApp.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            model: "gpt-6.1-sol",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let kilo = try String(contentsOf: KiloCodeApp.settingsURLs()[0], encoding: .utf8)
        try require(kilo.contains("openAiBaseUrl"), "kilo url field")
        try require(kilo.contains("https://api.erisedai.com/v1"), "kilo origin")
        try require(kilo.contains("kilocode.kilo-code") || KiloCodeApp.settingsURLs()[0].path.contains("kilocode.kilo-code"), "kilo path")

        try CrushApp.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            gptModel: "gpt-6.1-sol",
            claudeModel: "claude-sonnet-5",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let crush = try String(contentsOf: CrushApp.configURL(), encoding: .utf8)
        try require(crush.contains("openai-compat"), "crush type")
        try require(crush.contains("https://api.erisedai.com/v1"), "crush url")

        try AiderApp.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            model: "gpt-6.1-sol",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let aider = try String(contentsOf: AiderApp.configURL(), encoding: .utf8)
        try require(aider.contains("openai-api-base: https://api.erisedai.com/v1"), "aider base")
        try require(!aider.contains("openai-api-base: \""), "aider base unquoted")
        try require(aider.contains("model: openai/gpt-6.1-sol"), "aider model")
        try require(!RelayConfigIO.needsYAMLQuotes("https://api.erisedai.com/v1"), "url yaml plain")
        try require(!RelayConfigIO.needsYAMLQuotes("openai/gpt-6.1-sol"), "model yaml plain")
        try require(RelayConfigIO.needsYAMLQuotes("a: b"), "colon-space quoted")

        try ContinueApp.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            gptModel: "gpt-6.1-sol",
            claudeModel: "claude-sonnet-5",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let cont = try String(contentsOf: ContinueApp.configURL(), encoding: .utf8)
        try require(cont.contains("apiBase: https://api.erisedai.com/v1"), "continue base")
        try require(cont.contains("useResponsesApi: false"), "continue chat completions")

        try RooCodeApp.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            model: "gpt-6.1-sol",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let roo = try String(contentsOf: RooCodeApp.settingsURLs()[0], encoding: .utf8)
        try require(roo.contains("openAiBaseUrl"), "roo url field")
        try require(roo.contains("https://api.erisedai.com/v1"), "roo origin")

        try GooseApp.applyRelay(
            origin: "https://api.erisedai.com",
            baseURL: "https://api.erisedai.com/v1",
            gptModel: "gpt-6.1-sol",
            claudeModel: "claude-sonnet-5",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        let goose = try String(contentsOf: GooseApp.configURL(), encoding: .utf8)
        try require(goose.contains("GOOSE_PROVIDER: rivo"), "goose provider")
        let provider = try String(contentsOf: GooseApp.providerURL(), encoding: .utf8)
        try require(provider.contains("openai"), "goose engine")
        try require(provider.contains("https://api.erisedai.com/v1"), "goose url")
    }

    private static func testClineSettings() throws {
        try ClineApp.applyRelay(
            baseURL: "https://api.erisedai.com/v1",
            model: "gpt-6.1-sol",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        for url in ClineApp.settingsURLs() {
            let text = try String(contentsOf: url, encoding: .utf8)
            try require(text.contains("apiProvider") && text.contains("openai"), "cline provider")
            try require(text.contains("https://api.erisedai.com/v1"), "cline url")
            try require(text.contains("gpt-6.1-sol"), "cline model")
        }
    }

    private static func testClaudeDesktopSettings() throws {
        try ClaudeDesktopApp.applyRelay(
            baseURL: "https://api.erisedai.com",
            model: "gpt-6.1-sol",
            apiKey: "sk-fastagent-self-test-1234567890"
        )
        try require(ClaudeDesktopApp.appliedId() == ClaudeDesktopApp.erisedProfileID, "applied erised")
        guard let erised = ClaudeDesktopApp.profileObject(ClaudeDesktopApp.erisedProfileID) else {
            throw UserFacingError(message: "erised profile missing")
        }
        try require((erised["inferenceProvider"] as? String) == "gateway", "gateway provider")
        try require((erised["inferenceCredentialKind"] as? String) == "static", "static cred")
        try require((erised["inferenceGatewayAuthScheme"] as? String) == "bearer", "bearer")
        try require((erised["inferenceGatewayBaseUrl"] as? String) == "https://api.erisedai.com", "origin no v1")
        try require((erised["inferenceGatewayApiKey"] as? String) == "sk-fastagent-self-test-1234567890", "static key")
        let models = erised["inferenceModels"] as? [[String: Any]] ?? []
        try require((models.first?["name"] as? String) == "claude-sonnet-5", "claude model")
        guard let official = ClaudeDesktopApp.profileObject(ClaudeDesktopApp.officialProfileID) else {
            throw UserFacingError(message: "official profile missing")
        }
        try require((official["inferenceProvider"] as? String) == "anthropic", "official anthropic")
        let developer = try String(contentsOf: ClaudeDesktopApp.developerSettingsURL(), encoding: .utf8)
        try require(developer.contains("allowDevTools"), "developer mode")
        try require((erised["modelDiscoveryEnabled"] as? Bool) == true, "discovery on")
    }

    private static func testModelPickers() throws {
        try require(
            ErisedRelayAPI.preferredGPTModel(in: ["claude-sonnet-5", "gpt-6.1-sol", "gpt-5.6-luna"]) == "gpt-6.1-sol",
            "prefer 6.1-sol"
        )
        try require(
            ErisedRelayAPI.preferredClaudeModel(in: ["gpt-6.1-sol", "claude-opus-5", "claude-sonnet-5"]) == "claude-sonnet-5",
            "prefer sonnet-5"
        )
        try require(
            ErisedRelayAPI.preferredGPTModel(in: ["other"]) == ErisedRelayAPI.defaultClientModel,
            "gpt fallback"
        )
        try require(
            ErisedRelayAPI.preferredGeminiModel(in: ["gpt-6.1-sol", "gemini-3.8-flash", "gemini-2.5-pro"]) == "gemini-3.8-flash",
            "prefer gemini 3.8"
        )
    }

    private static func testConsoleMint() throws {
        try require(ConsoleMint.tokenName == "Rivo Launcher", "rivo token name")
        try require(ConsoleMint.storageKey == "rqy_local_session", "rivo session marker key")
        try require(ConsoleMint.asSecret("abc12345") == "sk-abc12345", "prefix sk")
        try require(ConsoleMint.asSecret("sk-already") == "sk-already", "keep sk")
        try require(ConsoleMint.isSessionToken("access-token-value-1234"), "session token")
        try require(!ConsoleMint.isSessionToken("sk-fastagent-self-test-1234567890"), "api key is not session")
        try require(!ConsoleMint.isSessionToken("short"), "short session")
        try require(!ConsoleMint.isSessionToken("1"), "localStorage marker is not a session token")
        try require(ConsoleMint.isSignedInMarker("1"), "signed-in marker")
        try require(!ConsoleMint.isSignedInMarker("access-token-value-1234"), "token is not marker")
        try require(ConsoleMint.isAuthedPath(URL(string: "https://rivoapi.ai/overview")), "overview is authed")
        try require(ConsoleMint.isAuthedPath(URL(string: "https://rivoapi.ai/api-keys")), "keys is authed")
        try require(!ConsoleMint.isAuthedPath(URL(string: "https://rivoapi.ai/sign-in")), "sign-in is not authed")
        try require(!ConsoleMint.isAuthedPath(URL(string: "https://erisedai.com/console")), "erised console is not rivo")

        let sessionCookie = HTTPCookie(properties: [
            .domain: ".rivoapi.ai",
            .path: "/",
            .name: "xr_session",
            .value: "session-cookie-value"
        ])!
        let csrfCookie = HTTPCookie(properties: [
            .domain: "rivoapi.ai",
            .path: "/",
            .name: "xr_csrf",
            .value: "csrf-token-value"
        ])!
        let googleCookie = HTTPCookie(properties: [
            .domain: "accounts.google.com",
            .path: "/",
            .name: "SID",
            .value: "google-sid"
        ])!
        let cookies = [sessionCookie, csrfCookie, googleCookie]
        try require(ConsoleMint.hasSessionCookie(cookies), "has xr_session")
        try require(ConsoleMint.csrfToken(from: cookies) == "csrf-token-value", "csrf from cookie")
        let header = ConsoleMint.cookieHeader(from: cookies)
        try require(header.contains("xr_session=session-cookie-value"), "cookie header session")
        try require(header.contains("xr_csrf=csrf-token-value"), "cookie header csrf")
        try require(!header.contains("google-sid"), "drop google cookies")

        let body = ConsoleMint.createBody()
        try require(body["name"] as? String == ConsoleMint.tokenName, "token name")
        try require(body["group"] as? String == "", "empty group")
        try require(body["unlimited_quota"] as? Bool == true, "unlimited")
        try require(body["remain_quota"] as? Int == 0, "remain 0")
        try require(body["expired_time"] as? Int == -1, "never expire")
        try require(body["model_limits_enabled"] as? Bool == false, "no model limits")
        try require(body["auto_groups"] == nil, "no auto_groups")
        try require(body["supply_routing"] == nil, "no supply_routing")
        let encoded = try JSONSerialization.data(withJSONObject: body, options: [])
        let text = String(data: encoded, encoding: .utf8) ?? ""
        try require(!text.lowercased().contains("distill"), "no distill")
        try require(!text.lowercased().contains("0inject"), "no 0inject")

        let listed = try ConsoleMint.parseList(Data("""
        {"success":true,"data":{"items":[
          {"id":8,"name":"other","status":1},
          {"id":12,"name":"Rivo Launcher","status":2},
          {"id":15,"name":"Rivo Launcher","status":1}
        ],"total":3}}
        """.utf8))
        try require(listed.count == 3, "list count")
        try require(ConsoleMint.decide(listed) == .reuse(id: 15), "reuse enabled launcher key")

        let empty = try ConsoleMint.parseList(Data(#"{"success":true,"data":[]}"#.utf8))
        try require(ConsoleMint.decide(empty) == .create, "empty creates")

        let disabledOnly = try ConsoleMint.parseList(Data("""
        {"success":true,"data":[{"id":3,"name":"Rivo Launcher","status":2}]}
        """.utf8))
        try require(ConsoleMint.decide(disabledOnly) == .create, "disabled creates")

        let created = try ConsoleMint.parseCreated(Data(#"{"success":true,"data":{"id":99,"name":"Rivo Launcher","key":"plain-secret-key"}}"#.utf8))
        try require(created.id == 99, "created id")
        try require(created.secret == "sk-plain-secret-key", "created secret")

        let revealed = try ConsoleMint.parseReveal(Data(#"{"success":true,"data":{"key":"sk-revealed-key-123"}}"#.utf8))
        try require(revealed == "sk-revealed-key-123", "reveal secret")

        let access = try ConsoleMint.parseAccessToken(Data(#"{"success":true,"data":{"access_token":"session-access-token-xyz"}}"#.utf8))
        try require(access == "session-access-token-xyz", "access token")
    }

    private static func testAuthCallback() throws {
        let url = URL(string: "rivo-launcher://auth?key=sk-callback-key-123456&origin=https://api.rivoapi.ai")!
        let parsed = LauncherAuthURL.parse(url)
        try require(parsed?.key == "sk-callback-key-123456", "callback key")
        try require(parsed?.origin == "https://api.rivoapi.ai", "callback origin")
        let legacy = LauncherAuthURL.parse(URL(string: "erised-launcher://auth?key=sk-callback-key-123456&origin=https://api.erisedai.com")!)
        try require(legacy?.key == "sk-callback-key-123456", "legacy callback key")
        try require(LauncherAuthURL.parse(URL(string: "https://rivoapi.ai/sign-in")!) == nil, "ignore https")
        try require(LauncherAuthURL.parse(URL(string: "rivo-launcher://auth?key=short")!) == nil, "reject short")
    }

    private static func testSystemBrowserSignIn() throws {
        let url = SiteLoginBrowser.signInURL()
        try require(url.host?.lowercased() == "rivoapi.ai", "rivo host")
        try require(url.path == "/sign-in", "sign-in path")
        let items = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems ?? []
        try require(items.contains(where: { $0.name == "from" && $0.value == "launcher" }), "from=launcher")
        try require(items.contains(where: { $0.name == "t" && !($0.value ?? "").isEmpty }), "nonce")
        try require(url.scheme?.lowercased() == "https", "https")
    }

    private static func exclusiveRequest(
        chatgpt: Bool = false,
        claude: Bool = false,
        desktop: Bool = false,
        cursor: Bool = false,
        gemini: Bool = false,
        cline: Bool = false,
        opencode: Bool = false,
        t3: Bool = false,
        kilo: Bool = false,
        customClient: String = ""
    ) -> InstallRequest {
        InstallRequest(
            apiKey: "sk-fastagent-self-test-1234567890",
            launcherApiKey: "sk-fastagent-self-test-1234567890",
            launcherRelayBaseUrl: ErisedRelayAPI.defaultOrigin,
            launcherRelayModel: ErisedRelayAPI.defaultAgentModel,
            installChatGPT: chatgpt,
            installClaudeCode: claude,
            installClaudeDesktop: desktop,
            installCursor: cursor,
            installGemini: gemini,
            installCline: cline,
            installOpenCode: opencode,
            installT3: t3,
            installKilo: kilo,
            customClient: customClient,
            useCustomRelay: false,
            relayBaseUrl: ErisedRelayAPI.defaultOrigin,
            relayModel: ErisedRelayAPI.defaultClientModel,
            claudeModel: ErisedRelayAPI.defaultClaudeModel,
            connectionKind: .erisedAI,
            operation: .configureOnly
        )
    }

    private static func withIsolatedHome(_ name: String, _ body: () throws -> Void) throws {
        let originalHome = AppPaths.homeDirectory
        let originalSupport = AppPaths.supportRoot
        let root = originalHome.deletingLastPathComponent().appendingPathComponent(name)
        AppPaths.useTemporaryRoot(root)
        defer {
            AppPaths.homeDirectory = originalHome
            AppPaths.supportRoot = originalSupport
        }
        try FileManager.default.createDirectory(at: AppPaths.homeDirectory, withIntermediateDirectories: true)
        try AppPaths.ensureSupportTree()
        FileManager.default.createFile(atPath: AppPaths.clientHelper.path, contents: Data("echo test\n".utf8))
        try body()
    }

    private static func testLanguageCatalog() throws {
        let original = L10n.shared.language
        L10n.shared.language = .english
        try require(L10n.shared.t("access.title") == "Sign in to Rivo", "en title")
        try require(L10n.shared.t("configure.title") == "Choose clients", "en configure")
        try require(L10n.shared.t("configure.custom") == "Other client", "en custom")
        try require(L10n.shared.join(["ChatGPT", "Cursor"]) == "ChatGPT and Cursor", "en join")
        L10n.shared.language = .chinese
        try require(L10n.shared.t("access.title") == "登录 Rivo", "zh title")
        try require(L10n.shared.t("configure.custom") == "其他客户端", "zh custom")
        try require(L10n.shared.join(["ChatGPT", "Cursor"]) == "ChatGPT 和 Cursor", "zh join")
        try require(L10n.shared.t("step.install.cursor") == "正在下载 Cursor", "zh cursor install")
        L10n.shared.language = original
    }

    private static func testDirectInstallURLs() throws {
        let json: [String: Any] = [
            "downloadUrl": "https://downloads.cursor.com/production/abc123/darwin/arm64/GrokBuild-darwin-arm64.dmg",
            "version": "3.32.24",
            "commitSha": "35373c21b6adbc9abeeaff77fdc78e2c008ba8a2"
        ]
        let url = try DirectInstall.cursorDMGURL(from: json, arch: "arm64")
        try require(url.absoluteString.contains("Cursor-darwin-arm64.dmg"), "cursor dmg name")
        try require(!url.absoluteString.contains("GrokBuild"), "rewrite grokbuild")
        try require(
            url.absoluteString.contains("35373c21b6adbc9abeeaff77fdc78e2c008ba8a2"),
            "cursor commit"
        )
        try require(
            DirectInstall.opencodeZipURL().absoluteString.contains("opencode-darwin-"),
            "opencode zip"
        )
        try require(
            DirectInstall.githubLatestReleaseURL(repo: "pingdotgg/t3code")
                .absoluteString.contains("pingdotgg/t3code/releases/latest"),
            "t3 release api"
        )
        try require(
            DirectInstall.marketplaceVSIX(publisher: "saoudrizwan", extensionName: "claude-dev")
                .absoluteString.contains("vspackage"),
            "cline vsix"
        )

        let plain = AppPaths.homeDirectory.appendingPathComponent("plain-vsix.txt")
        try "hello-vsix".write(to: plain, atomically: true, encoding: .utf8)
        let gz = AppPaths.homeDirectory.appendingPathComponent("plain-vsix.txt.gz")
        try? FileManager.default.removeItem(at: gz)
        let gzip = try ProcessRunner.run(
            executable: "/usr/bin/gzip",
            arguments: ["-kf", plain.path],
            timeout: 10
        )
        try require(gzip.exitCode == 0, "gzip")
        try require(Downloader.isGzip(gz), "gzip magic")
        let unpacked = try DirectInstall.gunzipIfNeeded(gz)
        let text = try String(contentsOf: unpacked, encoding: .utf8)
        try require(text.contains("hello-vsix"), "gunzip body")
    }

    private static func testClientSelectionToggles() throws {
        let session = Session()
        try require(ClientChoice.offered == [.codex, .claude, .workbuddy], "three offered clients")
        try require(session.isSelected(.codex), "default chatgpt")
        try require(session.isSelected(.claude), "default claude code")
        try require(!session.isSelected(.workbuddy), "default no workbuddy")
        try require(!session.isSelected(.cursor), "default no cursor")

        session.selectClient(.codex)
        try require(!session.isSelected(.codex), "chatgpt toggles off")
        try require(session.isSelected(.claude), "claude code stays on")

        session.selectClient(.workbuddy)
        try require(session.isSelected(.workbuddy), "workbuddy toggles on")
        try require(session.selectedChoices == [.claude, .workbuddy], "selection only holds offered clients")

        session.selectClient(.claude)
        try require(session.selectedChoices == [.workbuddy], "toggling claude off keeps workbuddy")

        session.selectClient(.cursor)
        try require(session.isSelected(.cursor), "retained case still toggles")
        try require(!session.selectedChoices.contains(.cursor), "dropped client stays out of the selection")

        session.customClient = "Windsurf"
        try require(session.hasCustomClient, "custom counts as selection")
        session.customClient = "  "
        try require(!session.hasCustomClient, "whitespace custom ignored")
    }

    private static func testExclusiveInstallerConfigure() throws {
        let installer = InstallerService { _ in }
        do {
            _ = try installer.applyConfiguration(exclusiveRequest())
            throw UserFacingError(message: "empty should fail")
        } catch let error as UserFacingError {
            try require(error.message == L10n.shared.t("err.select.one"), "empty message")
        }

        try withIsolatedHome("chatgpt-cursor") {
            _ = try installer.applyConfiguration(exclusiveRequest(chatgpt: true, cursor: true))
            try require(
                FileManager.default.fileExists(
                    atPath: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml").path
                ),
                "combo writes chatgpt"
            )
            try require(
                FileManager.default.fileExists(atPath: CursorSettingsStore.databaseURL().path),
                "combo writes cursor"
            )
            try require(
                !FileManager.default.fileExists(atPath: ClaudeSettingsStore.settingsURL().path),
                "combo skips claude code"
            )
        }

        try withIsolatedHome("codex-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(chatgpt: true))
            let text = try String(
                contentsOf: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml"),
                encoding: .utf8
            )
            try require(text.contains("base_url = \"\(ErisedRelayAPI.defaultOrigin)/v1\""), "codex url")
            try require(text.contains("model = \"gpt-6.1-sol\""), "codex model")
            try require(!FileManager.default.fileExists(atPath: ClaudeSettingsStore.settingsURL().path), "codex no claude")
            try require(!FileManager.default.fileExists(atPath: CursorSettingsStore.databaseURL().path), "codex no cursor")
            try require(!FileManager.default.fileExists(atPath: GeminiCLI.settingsURL().path), "codex no gemini")
            try require(!FileManager.default.fileExists(atPath: ClineApp.settingsURLs()[0].path), "codex no cline")
            try require(!FileManager.default.fileExists(atPath: ClaudeDesktopApp.libraryRoot().path), "codex no desktop")
        }
        try withIsolatedHome("claude-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(claude: true))
            let text = try String(contentsOf: ClaudeSettingsStore.settingsURL(), encoding: .utf8)
            try require(text.contains("ANTHROPIC_BASE_URL"), "claude url")
            try require(text.contains(ErisedRelayAPI.defaultOrigin), "claude origin")
            try require(!FileManager.default.fileExists(atPath: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml").path), "claude no codex")
            try require(!FileManager.default.fileExists(atPath: CursorSettingsStore.databaseURL().path), "claude no cursor")
            try require(!FileManager.default.fileExists(atPath: ClaudeDesktopApp.libraryRoot().path), "claude code no desktop")
        }
        try withIsolatedHome("desktop-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(desktop: true))
            try require(ClaudeDesktopApp.appliedId() == ClaudeDesktopApp.erisedProfileID, "desktop applied")
            try require(ClaudeDesktopApp.profileObject(ClaudeDesktopApp.officialProfileID) != nil, "desktop keeps official")
            try require(!FileManager.default.fileExists(atPath: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml").path), "desktop no codex")
            try require(!FileManager.default.fileExists(atPath: ClaudeSettingsStore.settingsURL().path), "desktop no claude code")
        }
        try withIsolatedHome("cursor-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(cursor: true))
            try require(FileManager.default.fileExists(atPath: CursorSettingsStore.databaseURL().path), "cursor db")
            try require(!FileManager.default.fileExists(atPath: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml").path), "cursor no codex")
            try require(!FileManager.default.fileExists(atPath: ClaudeSettingsStore.settingsURL().path), "cursor no claude")
        }
        try withIsolatedHome("gemini-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(gemini: true))
            let text = try String(contentsOf: GeminiCLI.settingsURL(), encoding: .utf8)
            try require(text.contains("OPENAI_BASE_URL"), "gemini env")
            try require(text.contains("GOOGLE_GEMINI_BASE_URL"), "gemini native env")
            try require(text.contains("gemini-api-key"), "gemini auth")
            try require(!text.contains("OPENAI_API_KEY"), "gemini no key")
            try require(FileManager.default.isExecutableFile(atPath: GeminiCLI.wrapperURL().path), "gemini wrapper")
            let envText = try String(contentsOf: GeminiCLI.envFileURL(), encoding: .utf8)
            try require(envText.contains("GOOGLE_GEMINI_BASE_URL"), "gemini dotenv")
            try require(envText.contains("GEMINI_API_KEY"), "gemini dotenv key name")
            try require(!FileManager.default.fileExists(atPath: CursorSettingsStore.databaseURL().path), "gemini no cursor")
        }
        try withIsolatedHome("opencode-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(opencode: true))
            let text = try String(contentsOf: OpenCodeApp.configURL(), encoding: .utf8)
            try require(text.contains("https://api.rivoapi.ai/v1"), "opencode origin")
            try require(!FileManager.default.fileExists(atPath: GeminiCLI.settingsURL().path), "opencode no gemini")
            try require(!FileManager.default.fileExists(atPath: T3CodeApp.settingsURL().path), "opencode no t3")
        }
        try withIsolatedHome("t3-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(t3: true))
            let text = try String(contentsOf: T3CodeApp.settingsURL(), encoding: .utf8)
            try require(text.contains("\"rivo-claude\""), "t3 settings claude")
            try require(text.contains("\"rivo-codex\""), "t3 settings codex")
            try require(!text.contains("\"rivo-opencode\""), "t3 no opencode instance")
            try require(
                FileManager.default.fileExists(
                    atPath: T3CodeApp.rivoCodexHome().appendingPathComponent("config.toml").path
                ),
                "t3 isolated codex"
            )
            try require(
                !FileManager.default.fileExists(
                    atPath: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml").path
                ),
                "t3 no default codex"
            )
            try require(!FileManager.default.fileExists(atPath: OpenCodeApp.configURL().path), "t3 no opencode")
            try require(!FileManager.default.fileExists(atPath: GeminiCLI.settingsURL().path), "t3 no gemini")
        }
        try withIsolatedHome("t3-opencode") {
            _ = try installer.applyConfiguration(exclusiveRequest(opencode: true, t3: true))
            let t3 = try String(contentsOf: T3CodeApp.settingsURL(), encoding: .utf8)
            try require(t3.contains("\"rivo-opencode\""), "combo t3 opencode instance")
            let openCode = try String(contentsOf: OpenCodeApp.configURL(), encoding: .utf8)
            try require(openCode.contains("\"provider\""), "combo opencode v1")
            try require(openCode.contains("\"providers\""), "combo opencode v2")
            try require(
                FileManager.default.fileExists(
                    atPath: T3CodeApp.rivoCodexHome().appendingPathComponent("config.toml").path
                ),
                "combo isolated codex"
            )
            try require(
                !FileManager.default.fileExists(
                    atPath: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml").path
                ),
                "combo no default codex"
            )
        }
        try withIsolatedHome("cline-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(cline: true))
            for url in ClineApp.settingsURLs() {
                let text = try String(contentsOf: url, encoding: .utf8)
                try require(text.contains("openAiBaseUrl"), "cline url field")
                try require(text.contains("\(ErisedRelayAPI.defaultOrigin)/v1"), "cline origin")
            }
            try require(!FileManager.default.fileExists(atPath: GeminiCLI.settingsURL().path), "cline no gemini")
        }
        try withIsolatedHome("kilo-only") {
            _ = try installer.applyConfiguration(exclusiveRequest(kilo: true))
            let text = try String(contentsOf: KiloCodeApp.settingsURLs()[0], encoding: .utf8)
            try require(text.contains("openAiBaseUrl"), "kilo url field")
            try require(text.contains("\(ErisedRelayAPI.defaultOrigin)/v1"), "kilo origin")
            try require(!FileManager.default.fileExists(atPath: ClineApp.settingsURLs()[0].path), "kilo no cline")
        }
        let customOnly = exclusiveRequest(customClient: "Windsurf")
        try require(customOnly.allowsConfiguration, "custom allows configure")
        try require(customOnly.hasCustomClient, "custom selected")
        try require(!exclusiveRequest(customClient: "  ").allowsConfiguration, "blank custom rejected")
    }

    private static func testExclusivePrompts() throws {
        let cursor = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(cursor: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(cursor.contains("Cursor only"), "cursor selected")
        try require(cursor.contains("Codex/ChatGPT is NOT selected"), "cursor excludes codex")
        try require(cursor.contains("Claude Code is NOT selected"), "cursor excludes claude")
        try require(cursor.contains("openAIBaseUrl"), "cursor config instruction")

        let gemini = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(gemini: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(gemini.contains("Gemini CLI only"), "gemini selected")
        try require(gemini.contains("Cursor is NOT selected"), "gemini excludes cursor")

        let cline = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(cline: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(cline.contains("Cline only"), "cline selected")
        try require(cline.contains("Gemini CLI is NOT selected"), "cline excludes gemini")

        let opencode = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(opencode: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(opencode.contains("OpenCode only"), "opencode selected")
        try require(opencode.contains("provider (1.x) and providers (2.x)"), "opencode config instruction")
        try require(opencode.contains("T3 Code is NOT selected"), "opencode excludes t3")

        let t3 = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(t3: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(t3.contains("T3 Code only"), "t3 selected")
        try require(t3.contains("providerInstances"), "t3 config instruction")
        try require(t3.contains("~/.codex-rivo"), "t3 isolated codex")
        try require(t3.contains("OpenCode is NOT selected"), "t3 excludes opencode")

        let kilo = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(kilo: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(kilo.contains("Kilo Code only"), "kilo selected")
        try require(kilo.contains("Kilo Code is selected"), "kilo scope")
        try require(kilo.contains("Custom client is NOT selected"), "kilo excludes custom")

        let custom = CodexCliOnboardingAgent.buildCustomOnlyPrompt(
            request: exclusiveRequest(customClient: "Windsurf"),
            backupRoot: AppPaths.backupsRoot,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(custom.contains("Configure only this custom coding client: Windsurf"), "custom only")
        try require(custom.contains("Do not install, update, log out, clean, start, or rewrite ChatGPT"), "custom skips known")
        try require(custom.contains("Kilo Code"), "custom skips kilo")

        let desktop = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(desktop: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(desktop.contains("Claude Desktop only"), "desktop selected")
        try require(desktop.contains("Codex/ChatGPT is NOT selected"), "desktop excludes chatgpt")
        try require(desktop.contains("Claude Code is NOT selected"), "desktop excludes claude code")
        try require(desktop.contains("configLibrary"), "desktop config instruction")
        try require(desktop.contains("Keep the official Anthropic profile"), "desktop keeps official")

        let official = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(chatgpt: true, desktop: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(official.contains("ChatGPT desktop and Claude Desktop"), "official bundle selected")
        try require(official.contains("Codex/ChatGPT is selected") || official.contains("ChatGPT desktop"), "bundle includes chatgpt")

        let mixed = CodexCliOnboardingAgent.buildPrompt(
            request: exclusiveRequest(chatgpt: true, cursor: true),
            backupRoot: AppPaths.backupsRoot,
            workRoot: AppPaths.homeDirectory,
            clientTokenHelperPath: AppPaths.clientHelper
        )
        try require(mixed.contains("ChatGPT desktop and Cursor"), "mixed summary")
        try require(mixed.contains("Codex/ChatGPT is selected"), "mixed includes chatgpt")
        try require(mixed.contains("Cursor is selected"), "mixed includes cursor")
        try require(mixed.contains("Claude Code is NOT selected"), "mixed skips claude code")
        try require(mixed.contains("Claude Desktop is NOT selected"), "mixed skips desktop")
    }

    private static func testOfficialAppSwitch() throws {
        let installer = InstallerService { _ in }
        try withIsolatedHome("official-switch") {
            let library = ClaudeDesktopApp.libraryRoot()
            try FileManager.default.createDirectory(at: library, withIntermediateDirectories: true)
            let officialPayload: [String: Any] = [
                "inferenceProvider": "anthropic",
                "erisedMarker": "keep-official"
            ]
            let officialData = try JSONSerialization.data(
                withJSONObject: officialPayload,
                options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
            )
            try officialData.write(to: ClaudeDesktopApp.profileURL(ClaudeDesktopApp.officialProfileID), options: .atomic)
            try ClaudeDesktopApp.switchApplied(to: ClaudeDesktopApp.officialProfileID)

            _ = try installer.applyConfiguration(exclusiveRequest(chatgpt: true, desktop: true))
            let codex = try String(
                contentsOf: AppPaths.homeDirectory.appendingPathComponent(".codex/config.toml"),
                encoding: .utf8
            )
            try require(codex.contains("base_url = \"\(ErisedRelayAPI.defaultOrigin)/v1\""), "chatgpt url")
            try require(ClaudeDesktopApp.appliedId() == ClaudeDesktopApp.erisedProfileID, "desktop switches to erised")
            try require(
                (ClaudeDesktopApp.profileObject(ClaudeDesktopApp.officialProfileID)?["erisedMarker"] as? String) == "keep-official",
                "bundle keeps official marker"
            )
            guard let erised = ClaudeDesktopApp.profileObject(ClaudeDesktopApp.erisedProfileID) else {
                throw UserFacingError(message: "erised profile after switch")
            }
            try require((erised["inferenceGatewayBaseUrl"] as? String) == ErisedRelayAPI.defaultOrigin, "desktop origin")
            try require((erised["modelDiscoveryEnabled"] as? Bool) == true, "discovery on")

            try ClaudeDesktopApp.switchApplied(to: ClaudeDesktopApp.officialProfileID)
            try require(ClaudeDesktopApp.appliedId() == ClaudeDesktopApp.officialProfileID, "flip to official")
            try require(ClaudeDesktopApp.profileObject(ClaudeDesktopApp.erisedProfileID) != nil, "erised profile remains")

            _ = try installer.applyConfiguration(exclusiveRequest(desktop: true))
            try require(ClaudeDesktopApp.appliedId() == ClaudeDesktopApp.erisedProfileID, "reapply erised")
            try require(
                (ClaudeDesktopApp.profileObject(ClaudeDesktopApp.officialProfileID)?["erisedMarker"] as? String) == "keep-official",
                "reapply keeps official"
            )
        }
    }

    private static func testComplexCodexResidue() throws {
        try withIsolatedHome("residue-codex") {
            try ResidueSim.plantAll()
            let request = exclusiveRequest(chatgpt: true)
            let before = ResidueScanner.overridingIds(request)
            try require(before.contains("codex.auth"), "scan auth")
            try require(before.contains("codex.bearer"), "scan bearer")
            try require(before.contains("codex.split-home"), "scan split home")
            try require(before.contains("codex.dotenv"), "scan dotenv")
            try require(before.contains("codex.profile.OPENAI_API_KEY"), "scan zsh openai")
            try require(before.contains("codex.profile.CODEX_HOME"), "scan CODEX_HOME")
            try require(before.contains("codex.vscode"), "scan vscode")
            try require(before.contains("shared.cc-switch"), "scan cc-switch")
            try require(!before.contains("claude.credentials"), "codex scan ignores claude")
            let installer = InstallerService { _ in }
            var session = try AuthMigration.createBackup(request, log: { _ in })
            try ResidueSim.verifyBackupHas(session, suffix: "/auth.json")
            try AuthMigration.applyCleanups(request, session: &session, log: { _ in })
            _ = try installer.applyConfiguration(request)
            try ResidueSim.verifyCodexClean()
            try ResidueSim.verifyClaudeUntouched()
            try ResidueSim.verifySharedUntouched()
            let after = ResidueScanner.overridingIds(request)
            try require(!after.contains("codex.auth"), "auth cleaned")
            try require(!after.contains("codex.bearer"), "bearer cleaned")
            try require(!after.contains("codex.split-home"), "split cleaned")
            try require(!after.contains("codex.profile.OPENAI_API_KEY"), "profile cleaned")
            try require(!after.contains("codex.vscode"), "vscode cleaned")
            try require(after.contains("shared.cc-switch"), "cc-switch still flagged")
        }
    }

    private static func testComplexClaudeResidue() throws {
        try withIsolatedHome("residue-claude") {
            try ResidueSim.plantAll()
            let request = exclusiveRequest(claude: true)
            let before = ResidueScanner.overridingIds(request)
            try require(before.contains("claude.credentials"), "scan credentials")
            try require(before.contains("claude.home-json"), "scan home json")
            try require(before.contains("claude.nested-json"), "scan nested json")
            try require(before.contains("claude.settings-key"), "scan settings key")
            try require(before.contains("claude.local-key"), "scan local key")
            try require(before.contains("claude.bare-helper"), "scan bare helper")
            try require(before.contains("claude.split-home"), "scan split home")
            try require(before.contains("claude.profile.ANTHROPIC_AUTH_TOKEN"), "scan zsh token")
            try require(before.contains("claude.profile.CLAUDE_CONFIG_DIR"), "scan CLAUDE_CONFIG_DIR")
            try require(!before.contains("codex.auth"), "claude scan ignores codex")
            let installer = InstallerService { _ in }
            var session = try AuthMigration.createBackup(request, log: { _ in })
            try ResidueSim.verifyBackupHas(session, suffix: "/.credentials.json")
            try AuthMigration.applyCleanups(request, session: &session, log: { _ in })
            _ = try installer.applyConfiguration(request)
            try ResidueSim.verifyClaudeClean()
            try ResidueSim.verifyCodexUntouched()
            try ResidueSim.verifySharedUntouched()
            let after = ResidueScanner.overridingIds(request)
            try require(!after.contains("claude.credentials"), "credentials cleaned")
            try require(!after.contains("claude.home-json"), "home json cleaned")
            try require(!after.contains("claude.settings-key"), "settings key cleaned")
            try require(!after.contains("claude.bare-helper"), "helper cleaned")
            try require(!after.contains("claude.profile.ANTHROPIC_AUTH_TOKEN"), "profile cleaned")
            try require(after.contains("shared.cc-switch"), "cc-switch still flagged")
        }
    }

    private static func testCursorRunningGuard() throws {
        let originalHome = AppPaths.homeDirectory
        let originalSupport = AppPaths.supportRoot
        defer {
            AppPaths.homeDirectory = originalHome
            AppPaths.supportRoot = originalSupport
        }
        AppPaths.resetToLive()
        guard CursorApp.isRunning() else { return }
        do {
            try CursorSettingsStore.applyRelay(
                baseURL: "https://api.erisedai.com/v1",
                model: "gpt-6.1-sol",
                apiKey: "sk-fastagent-self-test-1234567890"
            )
            throw UserFacingError(message: "running Cursor should block writes")
        } catch let error as UserFacingError {
            try require(error.message.contains("Cursor"), "running guard")
        }
    }

    private static func testRunningClientWarnings() throws {
        let unselected = Session.runningWarningText(
            installChatGPT: false,
            installClaudeDesktop: false,
            installClaudeCode: true,
            installCursor: false,
            chatGptRunning: true,
            claudeDesktopRunning: false,
            claudeCodeRunning: false,
            cursorRunning: false
        )
        try require(unselected == nil, "unselected running ChatGPT should not block Claude Code")

        let claudeCode = Session.runningWarningText(
            installChatGPT: false,
            installClaudeDesktop: false,
            installClaudeCode: true,
            installCursor: false,
            chatGptRunning: false,
            claudeDesktopRunning: false,
            claudeCodeRunning: true,
            cursorRunning: false
        )
        try require(claudeCode?.contains("Claude Code") == true, "selected running Claude Code is missing")

        let officialBundle = Session.runningWarningText(
            installChatGPT: true,
            installClaudeDesktop: true,
            installClaudeCode: false,
            installCursor: false,
            chatGptRunning: false,
            claudeDesktopRunning: true,
            claudeCodeRunning: false,
            cursorRunning: false
        )
        try require(
            officialBundle?.contains("Claude Desktop") == true,
            "selected running Claude Desktop is missing"
        )
    }

    private static func testMirrors() throws {
        try require(LauncherMirrors.prefersErised(LauncherMirrors.chatGPTZipURLs()), "chatgpt erised first")
        try require(LauncherMirrors.prefersErised(LauncherMirrors.claudeBinaryURLs()), "claude erised first")
        try require(LauncherMirrors.prefersErised(LauncherMirrors.codexPackageURLs()), "codex erised first")
        try require(
            LauncherMirrors.chatGPTZipURLs().contains { $0.host == "persistent.oaistatic.com" },
            "chatgpt official fallback"
        )
        try require(
            LauncherMirrors.claudeBinaryURLs().contains { $0.host == "downloads.claude.ai" },
            "claude official fallback"
        )
        try require(
            LauncherMirrors.codexPackageURLs().contains { $0.host == "github.com" },
            "codex official fallback"
        )
        try require(
            LauncherMirrors.claudeDesktopReleasesURL.host == "downloads.claude.ai",
            "claude desktop releases host"
        )
        try require(
            LauncherMirrors.claudeDesktopReleasesURL.path.hasSuffix("/RELEASES.json"),
            "claude desktop releases manifest"
        )
    }

    private static func testCodexPackageFinder() throws {
        let dir = AppPaths.homeDirectory.appendingPathComponent("codex-pkg-\(UUID().uuidString)")
        let bin = dir.appendingPathComponent("nested/bin", isDirectory: true)
        try FileManager.default.createDirectory(at: bin, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: dir) }
        let codex = bin.appendingPathComponent("codex")
        let host = bin.appendingPathComponent("codex-code-mode-host")
        FileManager.default.createFile(atPath: codex.path, contents: Data("ok".utf8))
        FileManager.default.createFile(atPath: host.path, contents: Data("ok".utf8))
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: codex.path)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: host.path)
        try require(
            CodexCLI.findPackageRoot(under: dir)?.lastPathComponent == "nested",
            "package root"
        )
        try require(CodexCLI.hasPackageBinaries(in: bin), "package binaries")
    }

    private static func testOnboardingHostPath() throws {
        let bin = AppPaths.homeDirectory.appendingPathComponent("codex-bin-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: bin, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: bin) }
        let codex = bin.appendingPathComponent("codex")
        let host = bin.appendingPathComponent("codex-code-mode-host")
        FileManager.default.createFile(atPath: host.path, contents: Data("ok".utf8))
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: host.path)
        try require(CodexCLI.hasCodeModeHost(in: CodexCLI.binDirectory(for: codex)), "host beside codex")
        let env = CodexCliOnboardingAgent.execEnvironment(
            codexPath: codex,
            agentHome: AppPaths.supportRoot.appendingPathComponent("agent-home")
        )
        try require((env["PATH"] ?? "").hasPrefix(bin.path + ":"), "host bin first on PATH")
        try require(env["CODEX_HOME"]?.isEmpty == false, "isolated CODEX_HOME")
        try require(
            CodexCliOnboardingAgent.isQuotaError("unexpected status 403 Forbidden: 用户额度不足, 剩余额度: ＄0.000000"),
            "quota 403"
        )
        try require(
            CodexCliOnboardingAgent.fallbackWarning(for: UserFacingError(message: "用户额度不足")).contains("账户余额"),
            "quota warning"
        )
        try require(
            !CodexCliOnboardingAgent.fallbackWarning(for: UserFacingError(message: "用户额度不足")).contains("代理未启动"),
            "quota is not missing host"
        )
        try require(
            CodexCliOnboardingAgent.fallbackWarning(for: UserFacingError(message: "code-mode-host 不可用")).contains("代理未启动"),
            "host warning"
        )
    }

    private static func testCodexHostRequired() throws {
        let dir = AppPaths.homeDirectory.appendingPathComponent("codex-host-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: dir) }
        try require(!CodexCLI.hasCodeModeHost(in: dir), "missing host")
        let host = dir.appendingPathComponent("codex-code-mode-host")
        FileManager.default.createFile(atPath: host.path, contents: Data("ok".utf8))
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: host.path)
        try require(CodexCLI.hasCodeModeHost(in: dir), "host present")
        try require(!CodexCLI.isComplete(dir), "versioned codex still required")
    }

    private static func testCodexBinaryFinder() throws {
        let dir = AppPaths.homeDirectory.appendingPathComponent("codex-find-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: dir) }
        let named = dir.appendingPathComponent("codex-aarch64-apple-darwin")
        FileManager.default.createFile(atPath: named.path, contents: Data("ok".utf8))
        try require(
            CodexCLI.findCodexBinary(under: dir)?.lastPathComponent == "codex-aarch64-apple-darwin",
            "arch-suffixed binary"
        )
        let exact = dir.appendingPathComponent("codex")
        FileManager.default.createFile(atPath: exact.path, contents: Data("ok".utf8))
        try require(
            CodexCLI.findCodexBinary(under: dir)?.lastPathComponent == "codex",
            "prefer exact name"
        )
    }

    private static func testAgentConfig() throws {
        let path = AppPaths.supportRoot.appendingPathComponent("agent-config.toml")
        try CodexCliOnboardingAgent.writeAgentConfig(
            to: path,
            helperPath: AppPaths.launcherHelper,
            baseURL: ErisedRelayAPI.defaultOrigin,
            model: ErisedRelayAPI.defaultAgentModel
        )
        let text = try String(contentsOf: path, encoding: .utf8)
        try require(text.contains("command = \"/bin/bash\""), "agent bash")
        try require(text.contains("base_url = \"\(ErisedRelayAPI.defaultOrigin)/v1\""), "agent base")
    }

    private static func require(_ condition: Bool, _ message: String) throws {
        if !condition {
            throw UserFacingError(message: message)
        }
    }
}
