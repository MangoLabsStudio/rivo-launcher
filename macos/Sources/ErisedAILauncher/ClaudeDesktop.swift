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
        for url in candidates where FileManager.default.fileExists(atPath: url.path) {
            return ClaudeDesktopInfo(isInstalled: true, location: url)
        }
        return ClaudeDesktopInfo(isInstalled: false, location: nil)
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
