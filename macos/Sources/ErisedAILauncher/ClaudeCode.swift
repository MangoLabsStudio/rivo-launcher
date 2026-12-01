import AppKit
import Foundation

enum ClaudeCode {
    static let installScript = URL(string: "https://claude.ai/install.sh")!

    static func detectPath() -> String? {
        let candidates = [
            AppPaths.homeDirectory.appendingPathComponent(".local/bin/claude").path,
            "/opt/homebrew/bin/claude",
            "/usr/local/bin/claude"
        ]
        for path in candidates where FileManager.default.isExecutableFile(atPath: path) {
            return path
        }
        if let result = try? ProcessRunner.run(
            executable: "/usr/bin/which",
            arguments: ["claude"],
            timeout: 5
        ), result.exitCode == 0 {
            let path = result.standardOutput.trimmingCharacters(in: .whitespacesAndNewlines)
            if !path.isEmpty { return path }
        }
        return nil
    }

    static func version(at path: String) -> String? {
        guard let result = try? ProcessRunner.run(
            executable: path,
            arguments: ["--version"],
            timeout: 15
        ), result.exitCode == 0 else {
            return nil
        }
        return (result.standardOutput + result.standardError)
            .split(whereSeparator: \.isNewline)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .first { !$0.isEmpty }
    }

    static func isRunning() -> Bool {
        guard let result = try? ProcessRunner.run(
            executable: "/usr/bin/pgrep",
            arguments: ["-x", "claude"],
            timeout: 2
        ) else {
            return false
        }
        return result.exitCode == 0
    }

    static func open() {
        if let path = detectPath() {
            let escaped = path.replacingOccurrences(of: "\\", with: "\\\\")
                .replacingOccurrences(of: "\"", with: "\\\"")
            let script = """
            tell application "Terminal"
              activate
              do script "export PATH=\\"$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH\\"; exec \\"\(escaped)\\""
            end tell
            """
            _ = try? ProcessRunner.run(
                executable: "/usr/bin/osascript",
                arguments: ["-e", script],
                timeout: 10
            )
            return
        }
        NSWorkspace.shared.open(URL(string: "https://claude.ai/download")!)
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws -> String {
        if let existing = detectPath() {
            let installedVersion = version(at: existing) ?? ""
            if installedVersion.contains(LauncherMirrors.claudeVersion) {
                log("Claude Code \(LauncherMirrors.claudeVersion) 已就绪：\(existing)")
                return existing
            }
            log("检测到旧版 Claude Code，正在更新到 \(LauncherMirrors.claudeVersion)…")
        }
        log("正在下载 Claude Code \(LauncherMirrors.claudeVersion)（优先启动器镜像，无需 VPN）…")
        let payload = FileManager.default.temporaryDirectory
            .appendingPathComponent(
                "claude-\(LauncherMirrors.claudeVersion)-\(LauncherMirrors.darwinPlatform)"
            )
        defer { try? FileManager.default.removeItem(at: payload) }
        var lastProgress = -1
        try Downloader.downloadFirst(
            urls: LauncherMirrors.claudeBinaryURLs(),
            to: payload,
            expectedSHA256: LauncherMirrors.expectedClaudeChecksum(),
            resume: true,
            log: log
        ) { completed, total in
            if total > 0 {
                let percent = Int((Double(completed) / Double(total)) * 100)
                if percent >= lastProgress + 2 || percent == 100 {
                    lastProgress = percent
                    log("Claude Code 下载进度 \(percent)%")
                }
            }
        }
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: payload.path)

        let binDirectory = AppPaths.homeDirectory.appendingPathComponent(".local/bin", isDirectory: true)
        try FileManager.default.createDirectory(at: binDirectory, withIntermediateDirectories: true)
        let destination = binDirectory.appendingPathComponent("claude")
        if FileManager.default.fileExists(atPath: destination.path) {
            try FileManager.default.removeItem(at: destination)
        }
        try FileManager.default.copyItem(at: payload, to: destination)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: destination.path)
        _ = try? ProcessRunner.run(
            executable: "/usr/bin/xattr",
            arguments: ["-dr", "com.apple.quarantine", destination.path],
            timeout: 10
        )

        let verification = try ProcessRunner.run(
            executable: destination.path,
            arguments: ["--version"],
            environment: [
                "HOME": AppPaths.homeDirectory.path,
                "PATH": "\(binDirectory.path):/usr/bin:/bin:/usr/sbin:/sbin",
                "TERM": "dumb",
                "NO_COLOR": "1"
            ],
            timeout: 60
        )
        if verification.exitCode != 0 {
            try? FileManager.default.removeItem(at: destination)
            throw UserFacingError(
                message: "Claude Code 安装后无法运行：\(ProcessRunner.lastUsefulLine(verification))"
            )
        }
        guard let path = detectPath() else {
            throw UserFacingError(message: "Claude Code 下载完成，但没有找到可执行文件。")
        }
        log("Claude Code \(LauncherMirrors.claudeVersion) 已安装并验证：\(path)")
        return path
    }
}
