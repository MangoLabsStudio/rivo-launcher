import AppKit
import Foundation

enum OpenCodeApp {
    static let installPage = URL(string: "https://opencode.ai")!
    static func configURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".config/opencode/opencode.json")
    }

    static func detectPath() -> String? {
        RelayConfigIO.detectExecutable(["opencode"])
    }

    static func applyRelay(baseURL: String, gptModel: String, claudeModel: String, apiKey: String) throws {
        var root = (try? RelayConfigIO.loadJSON(at: configURL())) ?? [:]
        root["$schema"] = "https://opencode.ai/config.json"
        root["model"] = "rivo/\(gptModel)"
        let models: [String: Any] = [
            gptModel: ["name": gptModel],
            claudeModel: ["name": claudeModel]
        ]
        let v1: [String: Any] = [
            "npm": "@ai-sdk/openai-compatible",
            "name": "Rivo",
            "options": [
                "baseURL": baseURL,
                "apiKey": apiKey
            ],
            "models": models
        ]
        let v2: [String: Any] = [
            "name": "Rivo",
            "package": "@opencode/ai/providers/openai-compatible",
            "settings": [
                "baseURL": baseURL,
                "apiKey": apiKey
            ],
            "models": models
        ]
        var provider = root["provider"] as? [String: Any] ?? [:]
        provider["rivo"] = v1
        root["provider"] = provider
        var providers = root["providers"] as? [String: Any] ?? [:]
        providers["rivo"] = v2
        root["providers"] = providers
        try RelayConfigIO.writeJSON(root, to: configURL(), backupName: "opencode.erised.bak.json")
    }

    static func open() {
        if let path = detectPath() {
            RelayConfigIO.openInTerminal(
                command: "export PATH=\"$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH\"; cd \"$HOME\"; exec \"\(path)\""
            )
        }
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws {
        if let existing = detectPath() {
            log("OpenCode is ready: \(existing)")
            return
        }
        log("Downloading OpenCode…")
        let zip = try DirectInstall.download([DirectInstall.opencodeZipURL()], named: "opencode-darwin.zip", log: log)
        defer { try? FileManager.default.removeItem(at: zip) }
        let extract = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-opencode-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: extract) }
        try DirectInstall.unzip(zip, to: extract)
        guard let binary = DirectInstall.findFile(named: ["opencode"], under: extract) else {
            throw UserFacingError(message: "OpenCode 安装包里没有找到 opencode。")
        }
        let installed = try DirectInstall.installCLIBinary(binary, named: "opencode")
        log("OpenCode installed at \(installed.path)")
    }
}

enum CrushApp {
    static let installPage = URL(string: "https://github.com/charmbracelet/crush")!
    static func configURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".config/crush/crush.json")
    }

    static func detectPath() -> String? {
        RelayConfigIO.detectExecutable(["crush"])
    }

    static func applyRelay(baseURL: String, gptModel: String, claudeModel: String, apiKey: String) throws {
        var root = (try? RelayConfigIO.loadJSON(at: configURL())) ?? [:]
        root["$schema"] = "https://charm.land/crush.json"
        var providers = root["providers"] as? [String: Any] ?? [:]
        providers["rivo"] = [
            "name": "Rivo",
            "type": "openai-compat",
            "base_url": baseURL,
            "api_key": apiKey,
            "models": [
                [
                    "id": gptModel,
                    "name": gptModel,
                    "context_window": 200000,
                    "default_max_tokens": 8192
                ],
                [
                    "id": claudeModel,
                    "name": claudeModel,
                    "context_window": 200000,
                    "default_max_tokens": 8192
                ]
            ]
        ]
        root["providers"] = providers
        try RelayConfigIO.writeJSON(root, to: configURL(), backupName: "crush.erised.bak.json")
    }

    static func open() {
        if let path = detectPath() {
            RelayConfigIO.openInTerminal(
                command: "export PATH=\"$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH\"; cd \"$HOME\"; exec \"\(path)\""
            )
            return
        }
        NSWorkspace.shared.open(installPage)
    }
}

enum AiderApp {
    static let installPage = URL(string: "https://aider.chat")!
    static func configURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".aider.conf.yml")
    }

    static func detectPath() -> String? {
        RelayConfigIO.detectExecutable(["aider"])
    }

    static func applyRelay(baseURL: String, model: String, apiKey: String) throws {
        try RelayConfigIO.upsertYAML(
            at: configURL(),
            keys: [
                ("openai-api-base", baseURL),
                ("openai-api-key", apiKey),
                ("model", "openai/\(model)")
            ],
            backupName: ".aider.conf.erised.bak.yml"
        )
    }

    static func open() {
        if let path = detectPath() {
            RelayConfigIO.openInTerminal(
                command: "export PATH=\"$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH\"; cd \"$HOME\"; exec \"\(path)\""
            )
            return
        }
        NSWorkspace.shared.open(installPage)
    }
}

enum ContinueApp {
    static let marketplace = URL(
        string: "https://marketplace.visualstudio.com/items?itemName=Continue.continue"
    )!
    static func configURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".continue/config.yaml")
    }

    static func applyRelay(baseURL: String, gptModel: String, claudeModel: String, apiKey: String) throws {
        let yaml = """
        name: Rivo
        version: 0.0.1
        schema: v1
        models:
          - name: Rivo GPT
            provider: openai
            model: \(gptModel)
            apiBase: \(baseURL)
            apiKey: \(RelayConfigIO.yamlQuote(apiKey))
            useResponsesApi: false
            roles:
              - chat
              - edit
              - apply
          - name: Rivo Claude
            provider: openai
            model: \(claudeModel)
            apiBase: \(baseURL)
            apiKey: \(RelayConfigIO.yamlQuote(apiKey))
            useResponsesApi: false
            roles:
              - chat
              - edit
              - apply
        """
        try RelayConfigIO.writeText(yaml, to: configURL(), backupName: "config.erised.bak.yaml")
    }

    static func open() {
        if CursorApp.detect().isInstalled {
            CursorApp.open()
            return
        }
        let code = URL(fileURLWithPath: "/Applications/Visual Studio Code.app")
        if FileManager.default.fileExists(atPath: code.path) {
            NSWorkspace.shared.open(code)
            return
        }
        NSWorkspace.shared.open(marketplace)
    }
}

enum ClineFamilySettings {
    static let editorHosts = [
        "Library/Application Support/Cursor/User/globalStorage",
        "Library/Application Support/Code/User/globalStorage",
        "Library/Application Support/Code - Insiders/User/globalStorage",
        "Library/Application Support/Windsurf/User/globalStorage"
    ]

    static func settingsURLs(extensionFolder: String) -> [URL] {
        let home = AppPaths.homeDirectory
        return editorHosts.map { host in
            home.appendingPathComponent("\(host)/\(extensionFolder)/settings/cline_settings.json")
        }
    }

    static func applyRelay(baseURL: String, model: String, apiKey: String, urls: [URL]) throws {
        var payload: [String: Any] = [
            "apiProvider": "openai",
            "openAiBaseUrl": baseURL,
            "openAiModelId": model,
            "openAiApiKey": apiKey
        ]
        for settingsPath in urls {
            if FileManager.default.fileExists(atPath: settingsPath.path),
               let existing = try? RelayConfigIO.loadJSON(at: settingsPath), !existing.isEmpty {
                payload.merge(existing) { new, _ in new }
                payload["apiProvider"] = "openai"
                payload["openAiBaseUrl"] = baseURL
                payload["openAiModelId"] = model
                payload["openAiApiKey"] = apiKey
            }
            try RelayConfigIO.writeJSON(
                payload,
                to: settingsPath,
                backupName: "cline_settings.erised.bak.json"
            )
        }
    }
}

enum KiloCodeApp {
    static let marketplace = URL(
        string: "https://marketplace.visualstudio.com/items?itemName=kilocode.Kilo-Code"
    )!

    static func settingsURLs() -> [URL] {
        ClineFamilySettings.settingsURLs(extensionFolder: "kilocode.kilo-code")
    }

    static func applyRelay(baseURL: String, model: String, apiKey: String) throws {
        try ClineFamilySettings.applyRelay(
            baseURL: baseURL,
            model: model,
            apiKey: apiKey,
            urls: settingsURLs()
        )
    }

    static func open() {
        ClineApp.open()
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws {
        try DirectInstall.installVSIX(
            publisher: "kilocode",
            extensionName: "kilo-code",
            displayName: "Kilo Code",
            log: log
        )
    }
}

enum RooCodeApp {
    static func settingsURLs() -> [URL] {
        ClineFamilySettings.settingsURLs(extensionFolder: "rooveterinaryinc.roo-code")
    }

    static func applyRelay(baseURL: String, model: String, apiKey: String) throws {
        try ClineFamilySettings.applyRelay(
            baseURL: baseURL,
            model: model,
            apiKey: apiKey,
            urls: settingsURLs()
        )
    }
}

enum GooseApp {
    static let installPage = URL(string: "https://block.github.io/goose")!
    static func configURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".config/goose/config.yaml")
    }

    static func providerURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".config/goose/custom_providers/rivo.json")
    }

    static func detectPath() -> String? {
        RelayConfigIO.detectExecutable(["goose"])
    }

    static func applyRelay(origin: String, baseURL: String, gptModel: String, claudeModel: String, apiKey: String) throws {
        try RelayConfigIO.writeJSON(
            [
                "name": "rivo",
                "engine": "openai",
                "display_name": "Rivo",
                "description": "Rivo OpenAI-compatible gateway",
                "api_key_env": "OPENAI_API_KEY",
                "base_url": baseURL,
                "models": [
                    ["name": gptModel, "context_limit": 200000],
                    ["name": claudeModel, "context_limit": 200000]
                ],
                "requires_auth": true,
                "supports_streaming": true
            ],
            to: providerURL(),
            backupName: "rivo.erised.bak.json"
        )
        try RelayConfigIO.upsertYAML(
            at: configURL(),
            keys: [
                ("GOOSE_PROVIDER", "rivo"),
                ("GOOSE_MODEL", gptModel),
                ("OPENAI_HOST", origin),
                ("OPENAI_BASE_PATH", "v1/chat/completions"),
                ("OPENAI_API_KEY", apiKey)
            ],
            backupName: "config.erised.bak.yaml"
        )
    }

    static func open() {
        if let path = detectPath() {
            RelayConfigIO.openInTerminal(
                command: "export PATH=\"$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH\"; cd \"$HOME\"; exec \"\(path)\""
            )
            return
        }
        NSWorkspace.shared.open(installPage)
    }
}
