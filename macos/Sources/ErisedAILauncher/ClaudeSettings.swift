import Foundation

enum ClaudeSettingsStore {
    static func settingsURL() -> URL {
        let liveHome = FileManager.default.homeDirectoryForCurrentUser.path
        if AppPaths.homeDirectory.path == liveHome,
           let override = ProcessInfo.processInfo.environment["CLAUDE_CONFIG_DIR"],
           !override.isEmpty {
            return URL(fileURLWithPath: override).appendingPathComponent("settings.json")
        }
        return AppPaths.homeDirectory.appendingPathComponent(".claude/settings.json")
    }

    static func applyRelay(model: String, baseURL: String, helperPath: URL) throws {
        try apply(
            baseURL: baseURL,
            chatModel: model,
            smallModel: model,
            helperPath: helperPath
        )
    }

    static func applyDeepSeek(helperPath: URL) throws {
        try apply(
            baseURL: "https://api.deepseek.com/anthropic",
            chatModel: "claude-sonnet-4-5",
            smallModel: "claude-haiku-4-5",
            helperPath: helperPath
        )
    }

    private static func apply(
        baseURL: String,
        chatModel: String,
        smallModel: String,
        helperPath: URL
    ) throws {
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
                    throw UserFacingError(message: "现有 Claude Code 设置格式不受支持。为避免破坏配置，安装已停止。")
                }
                root = parsed
                let backup = settingsPath.deletingLastPathComponent()
                    .appendingPathComponent("settings.fastagent.bak.json")
                if FileManager.default.fileExists(atPath: backup.path) {
                    try FileManager.default.removeItem(at: backup)
                }
                try FileManager.default.copyItem(at: settingsPath, to: backup)
            }
        }
        var env = root["env"] as? [String: Any] ?? [:]
        env["ANTHROPIC_BASE_URL"] = baseURL
        env["ANTHROPIC_MODEL"] = chatModel
        env["ANTHROPIC_DEFAULT_OPUS_MODEL"] = chatModel
        env["ANTHROPIC_DEFAULT_SONNET_MODEL"] = chatModel
        env["ANTHROPIC_DEFAULT_HAIKU_MODEL"] = smallModel
        env["CLAUDE_CODE_SUBAGENT_MODEL"] = chatModel
        env["CLAUDE_CODE_EFFORT_LEVEL"] = "max"
        env["CLAUDE_CODE_AUTO_COMPACT_WINDOW"] = "786432"
        env.removeValue(forKey: "ANTHROPIC_AUTH_TOKEN")
        env.removeValue(forKey: "ANTHROPIC_API_KEY")
        root["env"] = env
        root["apiKeyHelper"] = "/bin/bash \"\(helperPath.path)\""
        let data = try JSONSerialization.data(
            withJSONObject: root,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try data.write(to: settingsPath, options: .atomic)
    }
}
