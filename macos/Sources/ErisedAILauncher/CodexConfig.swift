import Foundation

enum CodexConfigPatcher {
    /// The provider id every relay config and every migrated chat points at.
    static let relayProviderID = "fastagent_relay"

    static func applyRelay(
        configPath: URL,
        helperPath: URL,
        baseURL: String,
        model: String,
        backupDirectory: URL
    ) throws {
        guard !baseURL.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
              !model.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        else {
            throw UserFacingError(message: "中转站地址或 Model Name 为空。")
        }
        try FileManager.default.createDirectory(
            at: configPath.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        if FileManager.default.fileExists(atPath: configPath.path) {
            try FileManager.default.createDirectory(at: backupDirectory, withIntermediateDirectories: true)
            let stamp = ISO8601DateFormatter().string(from: Date()).replacingOccurrences(of: ":", with: "")
            let backup = backupDirectory.appendingPathComponent("config-\(stamp).toml")
            try FileManager.default.copyItem(at: configPath, to: backup)
        }

        let existing = (try? String(contentsOf: configPath, encoding: .utf8)) ?? ""
        let kept = keepUnrelatedSections(existing)
        var output: [String] = [
            "model = \"\(escapeToml(model))\"",
            "model_provider = \"\(relayProviderID)\"",
            "model_reasoning_effort = \"high\"",
            "preferred_auth_method = \"apikey\"",
            "forced_login_method = \"api\"",
            ""
        ]
        if !kept.isEmpty {
            output.append(contentsOf: kept)
            output.append("")
        }
        output.append(contentsOf: [
            "[model_providers.\(relayProviderID)]",
            "name = \"FastAgent Relay\"",
            "base_url = \"\(escapeToml(baseURL))\"",
            "wire_api = \"responses\"",
            "requires_openai_auth = false",
            "",
            "[model_providers.\(relayProviderID).auth]",
            "command = \"/bin/bash\"",
            "args = [\"\(escapeToml(helperPath.path))\"]",
            "timeout_ms = 10000",
            "refresh_interval_ms = 0",
            ""
        ])
        try output.joined(separator: "\n").write(to: configPath, atomically: true, encoding: .utf8)
    }

    static func applyDeepSeek(configPath: URL, helperPath: URL) throws {
        let lines = ((try? String(contentsOf: configPath, encoding: .utf8)) ?? "")
            .replacingOccurrences(of: "\r\n", with: "\n")
            .split(separator: "\n", omittingEmptySubsequences: false)
            .map(String.init)
        var output: [String] = []
        var inAuth = false
        for line in lines {
            let trimmed = line.trimmingCharacters(in: .whitespaces)
            if trimmed.hasPrefix("experimental_bearer_token") { continue }
            if trimmed.hasPrefix("[") {
                inAuth = trimmed.caseInsensitiveCompare("[model_providers.deepseek.auth]") == .orderedSame
                if inAuth { continue }
            }
            if inAuth { continue }
            output.append(line)
        }
        while output.last?.trimmingCharacters(in: .whitespaces).isEmpty == true {
            output.removeLast()
        }
        output.append(contentsOf: [
            "",
            "[model_providers.deepseek.auth]",
            "command = \"/bin/bash\"",
            "args = [\"\(escapeToml(helperPath.path))\"]",
            "timeout_ms = 10000",
            "refresh_interval_ms = 0",
            ""
        ])
        try output.joined(separator: "\n").write(to: configPath, atomically: true, encoding: .utf8)
    }

    private static func keepUnrelatedSections(_ existing: String) -> [String] {
        var body: [String] = []
        var skip = false
        var inSection = false
        for line in existing.replacingOccurrences(of: "\r\n", with: "\n").split(separator: "\n", omittingEmptySubsequences: false) {
            let raw = String(line)
            let trimmed = raw.trimmingCharacters(in: .whitespaces)
            if trimmed.hasPrefix("[") {
                inSection = true
                let name = trimmed.dropFirst().split(separator: "]").first.map(String.init)?.trimmingCharacters(in: .whitespaces) ?? ""
                skip = name == "model_providers.deepseek"
                    || name.hasPrefix("model_providers.deepseek.")
                    || name == "model_providers.\(relayProviderID)"
                    || name.hasPrefix("model_providers.\(relayProviderID).")
                    || name == "model_providers.openai"
                    || name.hasPrefix("model_providers.openai.")
                    || name == "profiles"
                    || name.hasPrefix("profiles.")
                if skip { continue }
            }
            if skip { continue }
            if !inSection,
               trimmed.range(of: #"^(model|model_provider|model_reasoning_effort|model_catalog_json|preferred_auth_method|forced_login_method)\s*="#, options: .regularExpression) != nil {
                continue
            }
            if trimmed.hasPrefix("experimental_bearer_token") { continue }
            body.append(raw)
        }
        while body.last?.trimmingCharacters(in: .whitespaces).isEmpty == true {
            body.removeLast()
        }
        return body
    }

    static func escapeToml(_ value: String) -> String {
        value
            .replacingOccurrences(of: "\\", with: "\\\\")
            .replacingOccurrences(of: "\"", with: "\\\"")
            .replacingOccurrences(of: "\r", with: "")
            .replacingOccurrences(of: "\n", with: "")
    }
}
