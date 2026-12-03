import AppKit
import Foundation

struct T3AppInfo {
    var isInstalled: Bool
    var location: URL?
}

enum T3CodeApp {
    static let installPage = URL(string: "https://t3.codes")!
    static let githubReleases = URL(string: "https://github.com/pingdotgg/t3code/releases")!
    static let latestReleaseAPI = URL(
        string: "https://api.github.com/repos/pingdotgg/t3code/releases/latest"
    )!
    static let appName = "T3 Code.app"

    static func settingsURL() -> URL {
        if let override = ProcessInfo.processInfo.environment["T3CODE_HOME"], !override.isEmpty {
            return URL(fileURLWithPath: override, isDirectory: true)
                .appendingPathComponent("userdata/settings.json")
        }
        return AppPaths.homeDirectory.appendingPathComponent(".t3/userdata/settings.json")
    }

    static func rivoCodexHome() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".codex-rivo", isDirectory: true)
    }

    static func detect() -> T3AppInfo {
        let candidates = [
            URL(fileURLWithPath: "/Applications/\(appName)"),
            AppPaths.userApplications.appendingPathComponent(appName)
        ]
        for url in candidates where FileManager.default.fileExists(atPath: url.path) {
            return T3AppInfo(isInstalled: true, location: url)
        }
        return T3AppInfo(isInstalled: false, location: nil)
    }

    static func detectCLI() -> String? {
        RelayConfigIO.detectExecutable(["t3"])
    }

    static func detectPath() -> String? {
        detect().location?.path ?? detectCLI()
    }

    static func applyRelay(
        anthropicOrigin: String,
        openAIBase: String,
        gptModel: String,
        claudeModel: String,
        apiKey: String,
        helperPath: URL,
        includeOpenCode: Bool
    ) throws {
        var root = (try? RelayConfigIO.loadJSON(at: settingsURL())) ?? [:]
        var instances = root["providerInstances"] as? [String: Any] ?? [:]
        instances["rivo-claude"] = [
            "driver": "claudeAgent",
            "displayName": "Rivo Claude",
            "enabled": true,
            "environment": [
                env("ANTHROPIC_BASE_URL", anthropicOrigin, sensitive: false),
                env("ANTHROPIC_AUTH_TOKEN", apiKey, sensitive: true),
                env("ANTHROPIC_API_KEY", "", sensitive: false),
                env("ANTHROPIC_MODEL", claudeModel, sensitive: false)
            ]
        ]
        let codexHome = rivoCodexHome()
        instances["rivo-codex"] = [
            "driver": "codex",
            "displayName": "Rivo Codex",
            "enabled": true,
            "environment": [
                env("CODEX_HOME", codexHome.path, sensitive: false)
            ],
            "config": [
                "codexHome": codexHome.path
            ]
        ]
        if includeOpenCode {
            instances["rivo-opencode"] = [
                "driver": "opencode",
                "displayName": "Rivo OpenCode",
                "enabled": true
            ]
        }
        root["providerInstances"] = instances
        try RelayConfigIO.writeJSON(root, to: settingsURL(), backupName: "settings.erised.bak.json")
        try CodexConfigPatcher.applyRelay(
            configPath: codexHome.appendingPathComponent("config.toml"),
            helperPath: helperPath,
            baseURL: openAIBase,
            model: gptModel,
            backupDirectory: AppPaths.backupsRoot.appendingPathComponent("codex-rivo")
        )
    }

    static func open() {
        if let location = detect().location {
            NSWorkspace.shared.open(location)
            return
        }
        if let path = detectCLI() {
            RelayConfigIO.openInTerminal(
                command: "export PATH=\"$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH\"; cd \"$HOME\"; exec \"\(path)\""
            )
            return
        }
        NSWorkspace.shared.open(installPage)
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws {
        if let current = detect().location {
            log("T3 Code is ready: \(current.path)")
            return
        }
        let release = try resolveDMG()
        log("Downloading T3 Code \(release.version)…")
        let dmg = try DirectInstall.download(
            [release.url],
            named: "T3-Code-\(release.version).dmg",
            log: log
        )
        defer { try? FileManager.default.removeItem(at: dmg) }
        _ = try DirectInstall.installAppFromDMG(dmg: dmg, appName: appName, log: log)
        let installed = detect()
        guard installed.isInstalled else {
            throw UserFacingError(message: "T3 Code 下载完成，但没有找到 T3 Code.app。")
        }
        if DirectInstall.isArm64, detectCLI() == nil {
            try? installCLI(version: release.version, log: log)
        }
    }

    static func resolveDMG() throws -> (version: String, url: URL) {
        try DirectInstall.githubLatestAsset(
            repo: "pingdotgg/t3code",
            matching: { name in
                let lowered = name.lowercased()
                let suffix = DirectInstall.isArm64 ? "arm64.dmg" : "x64.dmg"
                return lowered.hasSuffix(suffix) && !lowered.contains("blockmap")
            }
        )
    }

    private static func installCLI(version: String, log: @escaping (String) -> Void) throws {
        guard let release = try? DirectInstall.githubLatestAsset(
            repo: "pingdotgg/t3code",
            matching: { name in
                let lowered = name.lowercased()
                return lowered.contains("darwin-arm64") && lowered.hasSuffix(".tar.gz")
            }
        ) else {
            return
        }
        log("Downloading T3 CLI \(release.version)…")
        let archive = try DirectInstall.download(
            [release.url],
            named: "t3-\(release.version)-darwin-arm64.tar.gz",
            log: log
        )
        defer { try? FileManager.default.removeItem(at: archive) }
        let extract = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-t3-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: extract) }
        try FileManager.default.createDirectory(at: extract, withIntermediateDirectories: true)
        let untar = try ProcessRunner.run(
            executable: "/usr/bin/tar",
            arguments: ["-xzf", archive.path, "-C", extract.path],
            timeout: 120
        )
        guard untar.exitCode == 0 else { return }
        guard let binary = DirectInstall.findFile(named: ["t3"], under: extract) else { return }
        let installed = try DirectInstall.installCLIBinary(binary, named: "t3")
        log("T3 CLI installed at \(installed.path)")
    }

    private static func env(_ name: String, _ value: String, sensitive: Bool) -> [String: Any] {
        [
            "name": name,
            "value": value,
            "sensitive": sensitive
        ]
    }
}
