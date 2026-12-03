import AppKit
import Foundation

enum ClineApp {
    static let marketplace = URL(
        string: "https://marketplace.visualstudio.com/items?itemName=saoudrizwan.claude-dev"
    )!

    static func settingsURLs() -> [URL] {
        let home = AppPaths.homeDirectory
        return [
            home.appendingPathComponent(
                "Library/Application Support/Cursor/User/globalStorage/saoudrizwan.claude-dev/settings/cline_settings.json"
            ),
            home.appendingPathComponent(
                "Library/Application Support/Code/User/globalStorage/saoudrizwan.claude-dev/settings/cline_settings.json"
            )
        ]
    }

    static func applyRelay(baseURL: String, model: String, apiKey: String) throws {
        var payload: [String: Any] = [
            "apiProvider": "openai",
            "openAiBaseUrl": baseURL,
            "openAiModelId": model,
            "openAiApiKey": apiKey
        ]
        for settingsPath in settingsURLs() {
            try FileManager.default.createDirectory(
                at: settingsPath.deletingLastPathComponent(),
                withIntermediateDirectories: true
            )
            if FileManager.default.fileExists(atPath: settingsPath.path) {
                if let existing = try JSONSerialization.jsonObject(
                    with: Data(contentsOf: settingsPath)
                ) as? [String: Any] {
                    payload.merge(existing) { new, _ in new }
                    payload["apiProvider"] = "openai"
                    payload["openAiBaseUrl"] = baseURL
                    payload["openAiModelId"] = model
                    payload["openAiApiKey"] = apiKey
                }
                let backup = settingsPath.deletingLastPathComponent()
                    .appendingPathComponent("cline_settings.erised.bak.json")
                try? FileManager.default.removeItem(at: backup)
                try FileManager.default.copyItem(at: settingsPath, to: backup)
            }
            let data = try JSONSerialization.data(
                withJSONObject: payload,
                options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
            )
            try data.write(to: settingsPath, options: .atomic)
        }
    }

    static func open() {
        if CursorApp.detect().isInstalled {
            CursorApp.open()
            return
        }
        let code = URL(fileURLWithPath: "/Applications/Visual Studio Code.app")
        if FileManager.default.fileExists(atPath: code.path) {
            NSWorkspace.shared.open(code)
        }
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws {
        try DirectInstall.installVSIX(
            publisher: "saoudrizwan",
            extensionName: "claude-dev",
            displayName: "Cline",
            log: log
        )
    }
}
