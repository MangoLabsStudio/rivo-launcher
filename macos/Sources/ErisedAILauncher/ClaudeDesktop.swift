import AppKit
import Foundation

struct ClaudeDesktopInfo {
    var isInstalled: Bool
    var location: URL?
}

enum ClaudeDesktopApp {
    static let bundleID = "com.anthropic.claudefordesktop"
    static let downloadPage = URL(string: "https://claude.ai/download")!
    static let erisedProfileID = "e1ed0000-0000-4000-8000-00000000e1ed"
    static let officialProfileID = "a0ff0000-0000-4000-8000-00000000a0ff"

    static func detect() -> ClaudeDesktopInfo {
        let candidates = [
            URL(fileURLWithPath: "/Applications/Claude.app"),
            AppPaths.userApplications.appendingPathComponent("Claude.app")
        ]
        for url in candidates where isValidBundle(at: url) {
            return ClaudeDesktopInfo(isInstalled: true, location: url)
        }
        return ClaudeDesktopInfo(isInstalled: false, location: nil)
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws -> ClaudeDesktopInfo {
        if let existing = detect().location {
            log("Claude Desktop 已就绪：\(existing.path)")
            return detect()
        }

        let architecture = LauncherMirrors.isArm64 ? "Apple Silicon" : "Intel"
        log("正在下载 Claude Desktop（\(architecture)）…")
        let dmg = FileManager.default.temporaryDirectory
            .appendingPathComponent("Claude-\(LauncherMirrors.isArm64 ? "arm64" : "x64")-latest.dmg")
        var lastProgress = -1
        try Downloader.downloadFirst(
            urls: LauncherMirrors.claudeDesktopDMGURLs(),
            to: dmg,
            resume: true,
            log: log
        ) { completed, total in
            guard total > 0 else { return }
            let percent = Int((Double(completed) / Double(total)) * 100)
            if percent >= lastProgress + 2 || percent == 100 {
                lastProgress = percent
                log("Claude Desktop 下载进度 \(percent)%")
            }
        }

        let mountPoint = FileManager.default.temporaryDirectory
            .appendingPathComponent("ClaudeDesktopMount-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: mountPoint, withIntermediateDirectories: true)
        defer {
            _ = try? ProcessRunner.run(
                executable: "/usr/bin/hdiutil",
                arguments: ["detach", mountPoint.path, "-force"],
                timeout: 30
            )
            try? FileManager.default.removeItem(at: mountPoint)
        }

        let attach = try ProcessRunner.run(
            executable: "/usr/bin/hdiutil",
            arguments: [
                "attach",
                dmg.path,
                "-nobrowse",
                "-noautoopen",
                "-readonly",
                "-noverify",
                "-mountpoint",
                mountPoint.path
            ],
            timeout: 120
        )
        guard attach.exitCode == 0 else {
            try? FileManager.default.removeItem(at: dmg)
            throw UserFacingError(
                message: "Claude Desktop 安装包挂载失败：\(ProcessRunner.lastUsefulLine(attach))"
            )
        }
        guard let app = findClaudeApp(under: mountPoint) else {
            try? FileManager.default.removeItem(at: dmg)
            throw UserFacingError(message: "Claude Desktop 安装包中没有找到 Claude.app。")
        }
        let signature = try ProcessRunner.run(
            executable: "/usr/bin/codesign",
            arguments: ["--verify", "--deep", "--strict", app.path],
            timeout: 60
        )
        guard signature.exitCode == 0 else {
            try? FileManager.default.removeItem(at: dmg)
            throw UserFacingError(
                message: "Claude Desktop 官方签名校验失败：\(ProcessRunner.lastUsefulLine(signature))"
            )
        }

        let destinations = [
            URL(fileURLWithPath: "/Applications/Claude.app"),
            AppPaths.userApplications.appendingPathComponent("Claude.app")
        ]
        var lastError: Error?
        for destination in destinations {
            do {
                try FileManager.default.createDirectory(
                    at: destination.deletingLastPathComponent(),
                    withIntermediateDirectories: true
                )
                if FileManager.default.fileExists(atPath: destination.path) {
                    try FileManager.default.removeItem(at: destination)
                }
                try FileManager.default.copyItem(at: app, to: destination)
                _ = try? ProcessRunner.run(
                    executable: "/usr/bin/xattr",
                    arguments: ["-dr", "com.apple.quarantine", destination.path],
                    timeout: 20
                )
                guard isValidBundle(at: destination) else {
                    throw UserFacingError(message: "复制后的 Claude Desktop 无法验证。")
                }
                try? FileManager.default.removeItem(at: dmg)
                log("Claude Desktop 已安装到 \(destination.path)")
                return ClaudeDesktopInfo(isInstalled: true, location: destination)
            } catch {
                lastError = error
                try? FileManager.default.removeItem(at: destination)
            }
        }
        try? FileManager.default.removeItem(at: dmg)
        throw UserFacingError(
            message: "Claude Desktop 自动安装失败。\(lastError?.localizedDescription ?? "")"
        )
    }

    static func isRunning() -> Bool {
        NSWorkspace.shared.runningApplications.contains {
            $0.bundleIdentifier == bundleID || $0.localizedName == "Claude"
        }
    }

    static func open() {
        if let location = detect().location {
            NSWorkspace.shared.open(location)
            return
        }
        NSWorkspace.shared.open(downloadPage)
    }

    static func libraryRoot() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(
            "Library/Application Support/Claude-3p/configLibrary",
            isDirectory: true
        )
    }

    static func developerSettingsURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(
            "Library/Application Support/Claude/developer_settings.json"
        )
    }

    static func applyRelay(baseURL: String, model: String, apiKey: String) throws {
        let liveHome = FileManager.default.homeDirectoryForCurrentUser.path
        if AppPaths.homeDirectory.path == liveHome, isRunning() {
            throw UserFacingError(message: "请先完全退出 Claude Desktop，再一键配置。")
        }
        let library = libraryRoot()
        try FileManager.default.createDirectory(at: library, withIntermediateDirectories: true)
        try writeOfficialProfileIfMissing(in: library)
        let profile = library.appendingPathComponent("\(erisedProfileID).json")
        if FileManager.default.fileExists(atPath: profile.path) {
            let backup = library.appendingPathComponent("\(erisedProfileID).erised.bak.json")
            try? FileManager.default.removeItem(at: backup)
            try FileManager.default.copyItem(at: profile, to: backup)
        }
        let payload: [String: Any] = [
            "inferenceProvider": "gateway",
            "inferenceCredentialKind": "static",
            "inferenceGatewayBaseUrl": baseURL,
            "inferenceGatewayApiKey": apiKey,
            "inferenceGatewayAuthScheme": "bearer",
            "modelDiscoveryEnabled": true,
            "inferenceModels": [
                [
                    "name": ErisedRelayAPI.anthropicClientModel(model),
                    "isFamilyDefault": true
                ]
            ]
        ]
        let data = try JSONSerialization.data(
            withJSONObject: payload,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try data.write(to: profile, options: .atomic)
        let meta: [String: Any] = ["appliedId": erisedProfileID]
        let metaData = try JSONSerialization.data(
            withJSONObject: meta,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try metaData.write(to: metaURL(), options: .atomic)
        try enableDeveloperMode()
    }

    static func metaURL() -> URL {
        libraryRoot().appendingPathComponent("_meta.json")
    }

    static func profileURL(_ id: String) -> URL {
        libraryRoot().appendingPathComponent("\(id).json")
    }

    static func appliedId() -> String? {
        guard let data = try? Data(contentsOf: metaURL()),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            return nil
        }
        return root["appliedId"] as? String
    }

    static func profileObject(_ id: String) -> [String: Any]? {
        guard let data = try? Data(contentsOf: profileURL(id)),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            return nil
        }
        return root
    }

    static func switchApplied(to id: String) throws {
        guard FileManager.default.fileExists(atPath: profileURL(id).path) else {
            throw UserFacingError(message: "找不到要切换的 Claude Desktop 配置。")
        }
        let meta: [String: Any] = ["appliedId": id]
        let data = try JSONSerialization.data(
            withJSONObject: meta,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try data.write(to: metaURL(), options: .atomic)
    }

    private static func writeOfficialProfileIfMissing(in library: URL) throws {
        let official = library.appendingPathComponent("\(officialProfileID).json")
        guard !FileManager.default.fileExists(atPath: official.path) else { return }
        let payload: [String: Any] = ["inferenceProvider": "anthropic"]
        let data = try JSONSerialization.data(
            withJSONObject: payload,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try data.write(to: official, options: .atomic)
    }

    private static func findClaudeApp(under root: URL) -> URL? {
        let enumerator = FileManager.default.enumerator(
            at: root,
            includingPropertiesForKeys: [.isDirectoryKey],
            options: [.skipsHiddenFiles]
        )
        while let item = enumerator?.nextObject() as? URL {
            if item.pathExtension == "app" && isValidBundle(at: item) {
                return item
            }
        }
        return nil
    }

    private static func isValidBundle(at url: URL) -> Bool {
        let plist = url.appendingPathComponent("Contents/Info.plist")
        guard FileManager.default.fileExists(atPath: plist.path),
              let root = NSDictionary(contentsOf: plist),
              let detected = root["CFBundleIdentifier"] as? String
        else {
            return false
        }
        return detected == bundleID
    }

    private static func enableDeveloperMode() throws {
        let url = developerSettingsURL()
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        var root: [String: Any] = [:]
        if FileManager.default.fileExists(atPath: url.path),
           let existing = try? JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any] {
            root = existing
        }
        root["allowDevTools"] = true
        let data = try JSONSerialization.data(
            withJSONObject: root,
            options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        )
        try data.write(to: url, options: .atomic)
    }
}

extension ErisedRelayAPI {
    static func anthropicClientModel(_ requested: String) -> String {
        let trimmed = requested.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.lowercased().hasPrefix("claude") {
            return trimmed
        }
        return "claude-sonnet-5"
    }
}
