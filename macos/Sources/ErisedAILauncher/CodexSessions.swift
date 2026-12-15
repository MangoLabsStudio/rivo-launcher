import Foundation

/// Codex remembers which provider a chat belongs to inside the chat's own
/// `session_meta` line. Chats created before the relay was connected keep
/// `openai` (or one of our older provider ids), so resuming them goes straight
/// to api.openai.com even though config.toml points at Rivo. Rewriting just
/// that one field is what makes the relay apply to old chats too.
enum CodexSessions {
    /// Providers we are allowed to take over. Anything else belongs to the user.
    static let legacyProviders: Set<String> = [
        "openai",
        "erised",
        "erised_onboarding",
        "fastagent"
    ]

    struct Result {
        var changed = 0
        var skipped = 0
        var failed = 0
    }

    static func sessionsRoot(homeDirectory: URL) -> URL {
        homeDirectory.appendingPathComponent(".codex/sessions", isDirectory: true)
    }

    @discardableResult
    static func migrateProvider(
        homeDirectory: URL,
        provider: String,
        backupRoot: URL,
        log: (String) -> Void
    ) -> Result {
        var result = Result()
        let root = sessionsRoot(homeDirectory: homeDirectory)
        guard FileManager.default.fileExists(atPath: root.path),
              let walker = FileManager.default.enumerator(
                at: root,
                includingPropertiesForKeys: [.isRegularFileKey],
                options: [.skipsHiddenFiles]
              )
        else { return result }

        for case let url as URL in walker where url.pathExtension == "jsonl" {
            switch migrateFile(url, provider: provider, root: root, backupRoot: backupRoot) {
            case .changed: result.changed += 1
            case .skipped: result.skipped += 1
            case .failed: result.failed += 1
            }
        }
        if result.changed > 0 {
            log("已把 \(result.changed) 个历史会话的 provider 指向 Rivo。")
        }
        if result.failed > 0 {
            log("有 \(result.failed) 个历史会话没能改写，继续使用原 provider。")
        }
        return result
    }

    private enum Outcome {
        case changed
        case skipped
        case failed
    }

    private static func migrateFile(
        _ url: URL,
        provider: String,
        root: URL,
        backupRoot: URL
    ) -> Outcome {
        guard let data = try? Data(contentsOf: url) else { return .failed }
        guard let newline = data.firstIndex(of: 0x0A) else { return .skipped }
        let firstLine = data[data.startIndex..<newline]
        guard
            let object = (try? JSONSerialization.jsonObject(with: Data(firstLine))) as? [String: Any],
            let type = object["type"] as? String,
            type == "session_meta",
            let payload = object["payload"] as? [String: Any],
            let current = payload["model_provider"] as? String
        else { return .skipped }
        if current == provider { return .skipped }
        guard legacyProviders.contains(current) else { return .skipped }

        let original = String(decoding: firstLine, as: UTF8.self)
        let needle = "\"model_provider\":\"\(current)\""
        guard let range = original.range(of: needle) else { return .failed }
        let replaced = original.replacingCharacters(
            in: range,
            with: "\"model_provider\":\"\(provider)\""
        )

        let relative = url.path.replacingOccurrences(of: root.path + "/", with: "")
        let backup = backupRoot.appendingPathComponent(relative)
        let temporary = url.deletingLastPathComponent()
            .appendingPathComponent(url.lastPathComponent + ".rivo-tmp")
        do {
            try FileManager.default.createDirectory(
                at: backup.deletingLastPathComponent(),
                withIntermediateDirectories: true
            )
            if !FileManager.default.fileExists(atPath: backup.path) {
                try FileManager.default.copyItem(at: url, to: backup)
            }
            var output = Data(replaced.utf8)
            // Keep the newline and every later line byte for byte.
            output.append(data[newline...])
            try output.write(to: temporary, options: .atomic)
            _ = try FileManager.default.replaceItemAt(url, withItemAt: temporary)
            return .changed
        } catch {
            try? FileManager.default.removeItem(at: temporary)
            return .failed
        }
    }
}
