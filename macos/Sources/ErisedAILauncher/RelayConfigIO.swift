import AppKit
import Foundation

enum RelayConfigIO {
    static func loadJSON(at url: URL) throws -> [String: Any] {
        guard FileManager.default.fileExists(atPath: url.path) else { return [:] }
        let existing = try String(contentsOf: url, encoding: .utf8)
        if existing.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { return [:] }
        guard let parsed = try JSONSerialization.jsonObject(with: Data(existing.utf8)) as? [String: Any] else {
            throw L10n.shared.error("err.config.json", url.lastPathComponent)
        }
        return parsed
    }

    static func writeJSON(
        _ object: [String: Any],
        to url: URL,
        backupName: String?
    ) throws {
        try FileManager.default.createDirectory(
            at: url.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        if let backupName, FileManager.default.fileExists(atPath: url.path) {
            try backup(url, name: backupName)
        }
        let data = try JSONSerialization.data(
            withJSONObject: object,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try data.write(to: url, options: .atomic)
    }

    static func writeText(_ text: String, to url: URL, backupName: String?, posix: Int? = nil) throws {
        try FileManager.default.createDirectory(
            at: url.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        if let backupName, FileManager.default.fileExists(atPath: url.path) {
            try backup(url, name: backupName)
        }
        try text.write(to: url, atomically: true, encoding: .utf8)
        if let posix {
            try FileManager.default.setAttributes([.posixPermissions: posix], ofItemAtPath: url.path)
        }
    }

    static func backup(_ url: URL, name: String) throws {
        let backup = url.deletingLastPathComponent().appendingPathComponent(name)
        try? FileManager.default.removeItem(at: backup)
        try FileManager.default.copyItem(at: url, to: backup)
    }

    static func detectExecutable(_ names: [String], extraPaths: [String] = []) -> String? {
        let home = FileManager.default.homeDirectoryForCurrentUser
        var candidates = extraPaths
        for name in names {
            candidates.append(contentsOf: [
                "/opt/homebrew/bin/\(name)",
                "/usr/local/bin/\(name)",
                home.appendingPathComponent(".local/bin/\(name)").path,
                home.appendingPathComponent(".nvm/current/bin/\(name)").path
            ])
        }
        if let nvm = try? FileManager.default.contentsOfDirectory(
            at: home.appendingPathComponent(".nvm/versions/node"),
            includingPropertiesForKeys: nil
        ) {
            for version in nvm {
                for name in names {
                    candidates.append(version.appendingPathComponent("bin/\(name)").path)
                }
            }
        }
        for path in candidates where FileManager.default.isExecutableFile(atPath: path) {
            if isLauncherWrapper(at: path) { continue }
            return path
        }
        for name in names {
            if let result = try? ProcessRunner.run(
                executable: "/usr/bin/env",
                arguments: ["which", name],
                timeout: 5
            ), result.exitCode == 0 {
                let path = result.standardOutput.trimmingCharacters(in: .whitespacesAndNewlines)
                if !path.isEmpty,
                   FileManager.default.isExecutableFile(atPath: path),
                   !isLauncherWrapper(at: path) {
                    return path
                }
            }
        }
        return nil
    }

    static func isLauncherWrapper(at path: String) -> Bool {
        guard let handle = FileHandle(forReadingAtPath: path) else { return false }
        defer { try? handle.close() }
        let prefix = handle.readData(ofLength: 512)
        guard let text = String(data: prefix, encoding: .utf8) else { return false }
        return text.contains("rivo-launcher-")
    }

    static func openInTerminal(command: String) {
        let escaped = command
            .replacingOccurrences(of: "\\", with: "\\\\")
            .replacingOccurrences(of: "\"", with: "\\\"")
        let script = """
        tell application "Terminal"
          activate
          do script "\(escaped)"
        end tell
        """
        _ = try? ProcessRunner.run(
            executable: "/usr/bin/osascript",
            arguments: ["-e", script],
            timeout: 10
        )
    }

    static func yamlQuote(_ value: String) -> String {
        if value.isEmpty { return "\"\"" }
        if needsYAMLQuotes(value) {
            let escaped = value
                .replacingOccurrences(of: "\\", with: "\\\\")
                .replacingOccurrences(of: "\"", with: "\\\"")
            return "\"\(escaped)\""
        }
        return value
    }

    /// Keep `https://…` and `openai/gpt-6.1-sol` unquoted. Quote spaces, comments, and flow indicators.
    static func needsYAMLQuotes(_ value: String) -> Bool {
        if let first = value.first {
            let leading: Set<Character> = [
                "-", "?", ":", "&", "*", "!", "|", ">", "%", "@", "`", "'", "\"", "{", "[", "#", ","
            ]
            if leading.contains(first) { return true }
        }
        if value.rangeOfCharacter(from: .whitespacesAndNewlines) != nil { return true }
        if value.contains(": ") { return true }
        let reserved = CharacterSet(charactersIn: "#{}[]&*?|>!%@`'\",")
        return value.rangeOfCharacter(from: reserved) != nil
    }

    static func upsertYAML(at url: URL, keys: [(String, String)], backupName: String) throws {
        var lines: [String] = []
        if FileManager.default.fileExists(atPath: url.path) {
            let existing = try String(contentsOf: url, encoding: .utf8)
            lines = existing.split(separator: "\n", omittingEmptySubsequences: false).map(String.init)
        }
        var seen = Set<String>()
        var output: [String] = []
        for line in lines {
            let trimmed = line.trimmingCharacters(in: .whitespaces)
            var replaced = false
            for (key, value) in keys {
                if trimmed == "\(key):" || trimmed.hasPrefix("\(key):") {
                    output.append("\(key): \(yamlQuote(value))")
                    seen.insert(key)
                    replaced = true
                    break
                }
            }
            if !replaced { output.append(line) }
        }
        if output.last == "" { output.removeLast() }
        for (key, value) in keys where !seen.contains(key) {
            output.append("\(key): \(yamlQuote(value))")
        }
        output.append("")
        try writeText(output.joined(separator: "\n"), to: url, backupName: backupName)
    }
}
