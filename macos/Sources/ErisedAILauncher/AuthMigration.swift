import CryptoKit
import Foundation

struct AuthMigrationSession {
    var backupDirectory: URL
    var manifestPath: URL
    var cleanupPerformed = false
}

enum AuthMigration {
    static let environmentNames = [
        "ANTHROPIC_AUTH_TOKEN",
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_BASE_URL",
        "CLAUDE_CONFIG_DIR",
        "OPENAI_API_KEY",
        "OPENAI_BASE_URL",
        "CODEX_HOME"
    ]

    static let codexEnvironmentNames = ["OPENAI_API_KEY", "OPENAI_BASE_URL", "CODEX_HOME"]
    static let claudeEnvironmentNames = [
        "ANTHROPIC_AUTH_TOKEN",
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_BASE_URL",
        "CLAUDE_CONFIG_DIR"
    ]

    static var isIsolatedHome: Bool {
        AppPaths.homeDirectory.standardizedFileURL.path
            != FileManager.default.homeDirectoryForCurrentUser.standardizedFileURL.path
    }

    static func resolvedCodexHome() -> URL {
        resolvedHome(env: "CODEX_HOME", defaultName: ".codex")
    }

    static func resolvedClaudeHome() -> URL {
        resolvedHome(env: "CLAUDE_CONFIG_DIR", defaultName: ".claude")
    }

    static func createBackup(_ request: InstallRequest, log: @escaping (String) -> Void) throws -> AuthMigrationSession {
        let root = AppPaths.backupsRoot
            .appendingPathComponent("auth-migration", isDirectory: true)
            .appendingPathComponent("\(timestamp())-\(UUID().uuidString.prefix(8))", isDirectory: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("files"), withIntermediateDirectories: true)
        let key = try wrappingKey()
        var files: [[String: Any]] = []
        for (index, path) in knownBackupPaths(request).enumerated() {
            let payloadName = "files/\(index + 1).aes"
            let existed = FileManager.default.fileExists(atPath: path.path)
            let entry: [String: Any] = [
                "path": path.path,
                "existed": existed,
                "payload": payloadName
            ]
            if existed {
                let clear = try Data(contentsOf: path)
                let sealed = try AES.GCM.seal(clear, using: key)
                guard let combined = sealed.combined else {
                    throw UserFacingError(message: "无法加密鉴权备份。")
                }
                try combined.write(to: root.appendingPathComponent(payloadName))
            }
            files.append(entry)
        }
        var environment: [String: String] = [:]
        for name in environmentNames {
            let value = ProcessInfo.processInfo.environment[name] ?? ""
            environment[name] = value.isEmpty ? "" : "[present]"
        }
        let manifest: [String: Any] = [
            "version": "auth-migration-macos-v1",
            "files": files,
            "environment": environment
        ]
        let manifestPath = root.appendingPathComponent("manifest.json")
        let data = try JSONSerialization.data(withJSONObject: manifest, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: manifestPath, options: .atomic)
        log("已备份当前登录与配置，备份目录：\(root.path)")
        return AuthMigrationSession(backupDirectory: root, manifestPath: manifestPath)
    }

    static func applyCleanups(_ request: InstallRequest, session: inout AuthMigrationSession, log: @escaping (String) -> Void) throws {
        try runOfficialLogout(request, log: log)
        try removeAuthFiles(request, log: log)
        try sanitizeClientSidecars(request, log: log)
        try sanitizeProfiles(request, log: log)
        session.cleanupPerformed = true
    }

    static func restore(_ session: AuthMigrationSession, log: @escaping (String) -> Void) throws {
        guard FileManager.default.fileExists(atPath: session.manifestPath.path),
              let data = try? Data(contentsOf: session.manifestPath),
              let manifest = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            return
        }
        let key = try wrappingKey()
        if let files = manifest["files"] as? [[String: Any]] {
            for entry in files {
                guard let path = entry["path"] as? String,
                      let existed = entry["existed"] as? Bool,
                      let payload = entry["payload"] as? String
                else { continue }
                let target = URL(fileURLWithPath: path)
                if !existed {
                    if FileManager.default.fileExists(atPath: target.path) {
                        try? FileManager.default.removeItem(at: target)
                    }
                    continue
                }
                let sealedURL = session.backupDirectory.appendingPathComponent(payload)
                let sealedData = try Data(contentsOf: sealedURL)
                let box = try AES.GCM.SealedBox(combined: sealedData)
                let clear = try AES.GCM.open(box, using: key)
                try FileManager.default.createDirectory(
                    at: target.deletingLastPathComponent(),
                    withIntermediateDirectories: true
                )
                try clear.write(to: target, options: .atomic)
            }
        }
        log("已恢复迁移前的配置文件和登录缓存。")
    }

    static func roundTripSelfTest() throws {
        let key = SymmetricKey(size: .bits256)
        let clear = Data("auth-migration-round-trip-\(UUID().uuidString)".utf8)
        let sealed = try AES.GCM.seal(clear, using: key)
        guard let combined = sealed.combined else {
            throw UserFacingError(message: "auth migration backup encryption failed")
        }
        let restored = try AES.GCM.open(try AES.GCM.SealedBox(combined: combined), using: key)
        if restored != clear {
            throw UserFacingError(message: "auth migration backup encryption failed")
        }
    }

    static func profileExports(_ name: String, in text: String) -> Bool {
        let pattern = #"(?m)^[ \t]*(?:export[ \t]+)?"# + NSRegularExpression.escapedPattern(for: name) + #"="#
        return text.range(of: pattern, options: .regularExpression) != nil
    }

    static func selectedEnvironmentNames(_ request: InstallRequest) -> [String] {
        var names: [String] = []
        if request.installChatGPT { names.append(contentsOf: codexEnvironmentNames) }
        if request.installClaudeCode { names.append(contentsOf: claudeEnvironmentNames) }
        return names
    }

    private static func wrappingKey() throws -> SymmetricKey {
        if isIsolatedHome {
            let url = AppPaths.supportRoot.appendingPathComponent("backup.key")
            if let existing = try? Data(contentsOf: url), existing.count >= 32 {
                return SymmetricKey(data: existing.prefix(32))
            }
            let key = SymmetricKey(size: .bits256)
            let data = key.withUnsafeBytes { Data($0) }
            try data.write(to: url, options: .atomic)
            return key
        }
        if let existing = try KeychainStore.load(account: .backup),
           let data = Data(base64Encoded: existing) {
            return SymmetricKey(data: data)
        }
        let key = SymmetricKey(size: .bits256)
        let data = key.withUnsafeBytes { Data($0) }
        try KeychainStore.save(data.base64EncodedString(), account: .backup)
        return key
    }

    private static func resolvedHome(env: String, defaultName: String) -> URL {
        let home = AppPaths.homeDirectory
        if !isIsolatedHome,
           let override = ProcessInfo.processInfo.environment[env],
           !override.isEmpty {
            return URL(fileURLWithPath: override)
        }
        return home.appendingPathComponent(defaultName)
    }

    private static func knownBackupPaths(_ request: InstallRequest) -> [URL] {
        var paths: [URL] = []
        let home = AppPaths.homeDirectory
        let extra = extraHomesFromProfiles()
        if request.installChatGPT {
            let codexHome = resolvedCodexHome()
            paths.append(codexHome.appendingPathComponent("auth.json"))
            paths.append(codexHome.appendingPathComponent("config.toml"))
            paths.append(codexHome.appendingPathComponent(".env"))
            if let alt = extra["CODEX_HOME"] {
                paths.append(alt.appendingPathComponent("auth.json"))
                paths.append(alt.appendingPathComponent("config.toml"))
            }
        }
        if request.installClaudeCode {
            let claudeHome = resolvedClaudeHome()
            paths.append(claudeHome.appendingPathComponent("settings.json"))
            paths.append(claudeHome.appendingPathComponent("settings.local.json"))
            paths.append(claudeHome.appendingPathComponent(".credentials.json"))
            paths.append(claudeHome.appendingPathComponent(".claude.json"))
            paths.append(home.appendingPathComponent(".claude.json"))
            if let alt = extra["CLAUDE_CONFIG_DIR"] {
                paths.append(alt.appendingPathComponent(".credentials.json"))
                paths.append(alt.appendingPathComponent("settings.json"))
            }
        }
        if request.installCursor {
            paths.append(CursorSettingsStore.databaseURL())
        }
        if request.installGemini {
            paths.append(GeminiCLI.settingsURL())
            paths.append(GeminiCLI.envFileURL())
            paths.append(GeminiCLI.wrapperURL())
            paths.append(GeminiCLI.qwenSettingsURL())
        }
        if request.installCline {
            paths.append(contentsOf: ClineApp.settingsURLs())
        }
        if request.installOpenCode {
            paths.append(OpenCodeApp.configURL())
        }
        if request.installT3 {
            paths.append(T3CodeApp.settingsURL())
            paths.append(T3CodeApp.rivoCodexHome().appendingPathComponent("config.toml"))
            paths.append(T3CodeApp.rivoCodexHome().appendingPathComponent("auth.json"))
        }
        if request.installKilo {
            paths.append(contentsOf: KiloCodeApp.settingsURLs())
        }
        if request.installClaudeDesktop {
            let library = ClaudeDesktopApp.libraryRoot()
            if let items = try? FileManager.default.contentsOfDirectory(
                at: library,
                includingPropertiesForKeys: nil
            ) {
                paths.append(contentsOf: items.filter { $0.pathExtension == "json" })
            }
            paths.append(ClaudeDesktopApp.developerSettingsURL())
        }
        paths.append(home.appendingPathComponent(".cc-switch/settings.json"))
        paths.append(home.appendingPathComponent(".cc-switch/live-state.json"))
        paths.append(home.appendingPathComponent(".cc-switch/config.json"))
        paths.append(home.appendingPathComponent(".zshrc"))
        paths.append(home.appendingPathComponent(".zprofile"))
        paths.append(home.appendingPathComponent(".bash_profile"))
        if request.installChatGPT {
            paths.append(home.appendingPathComponent("Library/Application Support/Code/User/settings.json"))
        }
        var unique: [URL] = []
        for path in paths where !unique.contains(path) {
            unique.append(path)
        }
        return unique
    }

    private static func runOfficialLogout(_ request: InstallRequest, log: @escaping (String) -> Void) throws {
        guard !isIsolatedHome else {
            log("隔离环境跳过官方 logout。")
            return
        }
        if request.installChatGPT {
            if let result = try? ProcessRunner.run(executable: "/usr/bin/env", arguments: ["codex", "logout"], timeout: 30) {
                log("codex logout exit=\(result.exitCode)")
            }
        }
        if request.installClaudeCode, let claude = ClaudeCode.detectPath() {
            if let result = try? ProcessRunner.run(executable: claude, arguments: ["auth", "logout"], timeout: 30) {
                log("claude auth logout exit=\(result.exitCode)")
            }
        }
    }

    private static func removeAuthFiles(_ request: InstallRequest, log: @escaping (String) -> Void) throws {
        let extra = extraHomesFromProfiles()
        if request.installChatGPT {
            var homes = [resolvedCodexHome()]
            if let alt = extra["CODEX_HOME"] { homes.append(alt) }
            homes.append(AppPaths.homeDirectory.appendingPathComponent(".codex-alt"))
            for home in uniqueURLs(homes) where isUnderAppHome(home) {
                try deleteIfPresent(home.appendingPathComponent("auth.json"), log: log)
            }
        }
        if request.installClaudeCode {
            var homes = [resolvedClaudeHome()]
            if let alt = extra["CLAUDE_CONFIG_DIR"] { homes.append(alt) }
            homes.append(AppPaths.homeDirectory.appendingPathComponent(".claude-alt"))
            for home in uniqueURLs(homes) where isUnderAppHome(home) {
                try deleteIfPresent(home.appendingPathComponent(".credentials.json"), log: log)
                try deleteIfPresent(home.appendingPathComponent(".claude.json"), log: log)
            }
            try deleteIfPresent(AppPaths.homeDirectory.appendingPathComponent(".claude.json"), log: log)
        }
    }

    private static func sanitizeClientSidecars(_ request: InstallRequest, log: @escaping (String) -> Void) throws {
        if request.installChatGPT {
            try sanitizeDotEnv(resolvedCodexHome().appendingPathComponent(".env"), names: codexEnvironmentNames, log: log)
            try sanitizeJSONObject(
                AppPaths.homeDirectory.appendingPathComponent("Library/Application Support/Code/User/settings.json"),
                removingKeys: ["openai.apiBase", "openai.apiKey", "openai.apiKeyCustomUrl"],
                log: log
            )
        }
        if request.installClaudeCode {
            try sanitizeJSONEnv(
                resolvedClaudeHome().appendingPathComponent("settings.local.json"),
                removing: claudeEnvironmentNames,
                log: log
            )
        }
    }

    private static func sanitizeProfiles(_ request: InstallRequest, log: @escaping (String) -> Void) throws {
        let names = selectedEnvironmentNames(request)
        guard !names.isEmpty else { return }
        let profiles = [".zshrc", ".zprofile", ".bash_profile"].map { AppPaths.homeDirectory.appendingPathComponent($0) }
        for profile in profiles {
            guard FileManager.default.fileExists(atPath: profile.path),
                  var text = try? String(contentsOf: profile, encoding: .utf8)
            else { continue }
            let original = text
            for name in names {
                let pattern = #"(?m)^[ \t]*(?:export[ \t]+)?"# + NSRegularExpression.escapedPattern(for: name) + #"=.*\n?"#
                text = text.replacingOccurrences(of: pattern, with: "# erised-launcher: removed \(name)\n", options: .regularExpression)
            }
            if text != original {
                try text.write(to: profile, atomically: true, encoding: .utf8)
                log("已清理 \(profile.lastPathComponent) 中的冲突环境变量。")
            }
        }
    }

    private static func sanitizeDotEnv(_ url: URL, names: [String], log: @escaping (String) -> Void) throws {
        guard FileManager.default.fileExists(atPath: url.path),
              var text = try? String(contentsOf: url, encoding: .utf8)
        else { return }
        let original = text
        for name in names {
            let pattern = #"(?m)^[ \t]*"# + NSRegularExpression.escapedPattern(for: name) + #"=.*\n?"#
            text = text.replacingOccurrences(of: pattern, with: "", options: .regularExpression)
        }
        if text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            try FileManager.default.removeItem(at: url)
            log("已移除 \(url.lastPathComponent) 中的冲突变量。")
            return
        }
        if text != original {
            try text.write(to: url, atomically: true, encoding: .utf8)
            log("已清理 \(url.lastPathComponent) 中的冲突变量。")
        }
    }

    private static func sanitizeJSONEnv(_ url: URL, removing names: [String], log: @escaping (String) -> Void) throws {
        guard FileManager.default.fileExists(atPath: url.path),
              let data = try? Data(contentsOf: url),
              var root = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else { return }
        var env = root["env"] as? [String: Any] ?? [:]
        var changed = false
        for name in names where env.removeValue(forKey: name) != nil {
            changed = true
        }
        guard changed else { return }
        root["env"] = env
        let payload = try JSONSerialization.data(withJSONObject: root, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes])
        try payload.write(to: url, options: .atomic)
        log("已清理 \(url.lastPathComponent) 中的明文 Key。")
    }

    private static func sanitizeJSONObject(_ url: URL, removingKeys keys: [String], log: @escaping (String) -> Void) throws {
        guard FileManager.default.fileExists(atPath: url.path),
              let data = try? Data(contentsOf: url),
              var root = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else { return }
        var changed = false
        for key in keys where root.removeValue(forKey: key) != nil {
            changed = true
        }
        guard changed else { return }
        let payload = try JSONSerialization.data(withJSONObject: root, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes])
        try payload.write(to: url, options: .atomic)
        log("已清理 \(url.lastPathComponent) 中的 OpenAI 覆盖。")
    }

    private static func extraHomesFromProfiles() -> [String: URL] {
        var result: [String: URL] = [:]
        let profiles = [".zshrc", ".zprofile", ".bash_profile"].map { AppPaths.homeDirectory.appendingPathComponent($0) }
        for profile in profiles {
            guard let text = try? String(contentsOf: profile, encoding: .utf8) else { continue }
            for name in ["CODEX_HOME", "CLAUDE_CONFIG_DIR"] {
                if let value = exportedPath(name, in: text) {
                    result[name] = value
                }
            }
        }
        return result
    }

    private static func exportedPath(_ name: String, in text: String) -> URL? {
        let pattern = #"(?m)^[ \t]*(?:export[ \t]+)?"# + NSRegularExpression.escapedPattern(for: name) + #"=("([^"]+)"|'([^']+)'|(\S+))"#
        guard let regex = try? NSRegularExpression(pattern: pattern) else { return nil }
        let ns = text as NSString
        guard let match = regex.firstMatch(in: text, range: NSRange(location: 0, length: ns.length)) else { return nil }
        var raw = ""
        for index in 2...4 {
            let range = match.range(at: index)
            if range.location != NSNotFound {
                raw = ns.substring(with: range)
                break
            }
        }
        raw = raw.replacingOccurrences(of: "$HOME", with: AppPaths.homeDirectory.path)
            .replacingOccurrences(of: "~", with: AppPaths.homeDirectory.path)
        guard !raw.isEmpty else { return nil }
        return URL(fileURLWithPath: raw)
    }

    private static func deleteIfPresent(_ url: URL, log: @escaping (String) -> Void) throws {
        guard isUnderAppHome(url), FileManager.default.fileExists(atPath: url.path) else { return }
        try FileManager.default.removeItem(at: url)
        log("已移除 \(url.lastPathComponent)")
    }

    private static func isUnderAppHome(_ url: URL) -> Bool {
        let root = AppPaths.homeDirectory.standardizedFileURL.path
        let path = url.standardizedFileURL.path
        return path == root || path.hasPrefix(root + "/")
    }

    private static func uniqueURLs(_ urls: [URL]) -> [URL] {
        var seen = Set<String>()
        var result: [URL] = []
        for url in urls {
            let path = url.standardizedFileURL.path
            if seen.insert(path).inserted {
                result.append(url)
            }
        }
        return result
    }

    private static func timestamp() -> String {
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyyMMdd-HHmmss"
        return formatter.string(from: Date())
    }
}
