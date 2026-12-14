import AppKit
import Foundation

struct WorkBuddyAppInfo {
    var isInstalled: Bool
    var location: URL?
}

enum WorkBuddyApp {
    static let installPage = URL(string: "https://www.workbuddy.ai/")!
    static let appName = "WorkBuddy.app"
    static let vendorName = "OpenAI"

    static func configURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".workbuddy/models.json")
    }

    static func detect() -> WorkBuddyAppInfo {
        let candidates = [
            URL(fileURLWithPath: "/Applications/\(appName)"),
            AppPaths.userApplications.appendingPathComponent(appName)
        ]
        for url in candidates where FileManager.default.fileExists(atPath: url.path) {
            return WorkBuddyAppInfo(isInstalled: true, location: url)
        }
        return WorkBuddyAppInfo(isInstalled: false, location: nil)
    }

    static func isConfigured() -> Bool {
        FileManager.default.fileExists(atPath: configURL().path)
    }

    static func isRunning() -> Bool {
        NSWorkspace.shared.runningApplications.contains {
            $0.localizedName == "WorkBuddy" || $0.bundleIdentifier?.lowercased().contains("workbuddy") == true
        }
    }

    static func open() {
        if let location = detect().location {
            NSWorkspace.shared.open(location)
            return
        }
        NSWorkspace.shared.open(installPage)
    }

    /// WorkBuddy only speaks the OpenAI Chat Completions protocol, and its
    /// custom-model entries store the full endpoint instead of a base URL.
    static func chatCompletionsURL(_ baseURL: String) throws -> String {
        var base = baseURL.trimmingCharacters(in: .whitespacesAndNewlines)
        while base.hasSuffix("/") { base.removeLast() }
        guard !base.isEmpty else { throw L10n.shared.error("err.origin.format") }
        if base.hasSuffix("/chat/completions") { return base }
        return base + "/chat/completions"
    }

    static func applyRelay(
        baseURL: String,
        gptModel: String,
        claudeModel: String,
        apiKey: String
    ) throws {
        let endpoint = try chatCompletionsURL(baseURL)
        var root = (try? RelayConfigIO.loadJSON(at: configURL())) ?? [:]
        var models = root["models"] as? [[String: Any]] ?? []

        var wanted: [String] = []
        for model in [gptModel, claudeModel] where !model.isEmpty && !wanted.contains(model) {
            wanted.append(model)
        }
        let managed = Set(wanted)
        // Drop only our own entries (same id + vendor) so other providers survive.
        models.removeAll { entry in
            guard let id = entry["id"] as? String, managed.contains(id) else { return false }
            return (entry["vendor"] as? String) == vendorName
        }
        for model in wanted {
            models.append([
                "id": model,
                "name": model,
                "vendor": vendorName,
                "url": endpoint,
                "apiKey": apiKey,
                "maxInputTokens": 200_000,
                "maxOutputTokens": 8_192
            ])
        }
        root["models"] = models

        var available = root["availableModels"] as? [String] ?? []
        for model in wanted where !available.contains(model) {
            available.append(model)
        }
        root["availableModels"] = available

        try RelayConfigIO.writeJSON(root, to: configURL(), backupName: "models.rivo.bak.json")
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws -> WorkBuddyAppInfo {
        let current = detect()
        if let location = current.location {
            log("WorkBuddy is ready: \(location.path)")
            return current
        }
        log("WorkBuddy has no unattended installer; opening the download page.")
        NSWorkspace.shared.open(installPage)
        throw UserFacingError(message: L10n.shared.t("warn.workbuddy.install"))
    }
}
