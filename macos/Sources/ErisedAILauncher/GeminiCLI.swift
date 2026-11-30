import AppKit
import Foundation

enum GeminiCLI {
    static let installPage = URL(string: "https://github.com/google-gemini/gemini-cli")!

    static func detectPath() -> String? {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let candidates = [
            "/opt/homebrew/bin/gemini",
            "/usr/local/bin/gemini",
            home.appendingPathComponent(".local/bin/gemini").path,
            home.appendingPathComponent(".nvm/current/bin/gemini").path
        ]
        for path in candidates where FileManager.default.isExecutableFile(atPath: path) {
            return path
        }
        if let result = try? ProcessRunner.run(
            executable: "/usr/bin/env",
            arguments: ["which", "gemini"],
            timeout: 5
        ), result.exitCode == 0 {
            let path = result.standardOutput.trimmingCharacters(in: .whitespacesAndNewlines)
            if !path.isEmpty { return path }
        }
        return nil
    }

    static func wrapperURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".local/bin/gemini-erised")
    }

    static func settingsURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".gemini/settings.json")
    }

    static func applyRelay(baseURL: String, model: String, helperPath: URL) throws {
        let settingsPath = settingsURL()
        try FileManager.default.createDirectory(
            at: settingsPath.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        var root: [String: Any] = [:]
        if FileManager.default.fileExists(atPath: settingsPath.path) {
            let existing = try String(contentsOf: settingsPath, encoding: .utf8)
            if !existing.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                guard let parsed = try JSONSerialization.jsonObject(with: Data(existing.utf8)) as? [String: Any] else {
                    throw UserFacingError(message: "现有 Gemini CLI 设置格式不受支持。为避免破坏配置，安装已停止。")
                }
                root = parsed
                let backup = settingsPath.deletingLastPathComponent()
                    .appendingPathComponent("settings.erised.bak.json")
                try? FileManager.default.removeItem(at: backup)
                try FileManager.default.copyItem(at: settingsPath, to: backup)
            }
        }
        var security = root["security"] as? [String: Any] ?? [:]
        var auth = security["auth"] as? [String: Any] ?? [:]
        auth["selectedType"] = "openai"
        security["auth"] = auth
        root["security"] = security
        var modelRoot = root["model"] as? [String: Any] ?? [:]
        modelRoot["name"] = model
        root["model"] = modelRoot
        var env = root["env"] as? [String: Any] ?? [:]
        env["OPENAI_BASE_URL"] = baseURL
        env["OPENAI_MODEL"] = model
        env.removeValue(forKey: "OPENAI_API_KEY")
        env.removeValue(forKey: "GEMINI_API_KEY")
        root["env"] = env
        let data = try JSONSerialization.data(
            withJSONObject: root,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try data.write(to: settingsPath, options: .atomic)
        try writeWrapper(baseURL: baseURL, model: model, helperPath: helperPath)
    }

    static func writeWrapper(baseURL: String, model: String, helperPath: URL) throws {
        let wrapper = wrapperURL()
        try FileManager.default.createDirectory(
            at: wrapper.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        let binary = detectPath() ?? "gemini"
        let script = """
        #!/bin/bash
        set -euo pipefail
        export OPENAI_API_KEY="$(/bin/bash \"\(helperPath.path)\")"
        export OPENAI_BASE_URL="\(baseURL)"
        export OPENAI_MODEL="\(model)"
        export PATH="$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH"
        exec "\(binary)" "$@"
        """
        try script.write(to: wrapper, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: wrapper.path)
    }

    static func open() {
        let wrapper = wrapperURL()
        if FileManager.default.isExecutableFile(atPath: wrapper.path) {
            NSWorkspace.shared.open(wrapper)
            return
        }
        if let path = detectPath() {
            NSWorkspace.shared.open(URL(fileURLWithPath: path))
            return
        }
        NSWorkspace.shared.open(installPage)
    }
}
