import Foundation

enum AppPaths {
    private static let defaultSupportName = "RivoLauncher"

    static var homeDirectory: URL = FileManager.default.homeDirectoryForCurrentUser
    static var supportRoot: URL = FileManager.default.urls(
        for: .applicationSupportDirectory,
        in: .userDomainMask
    )[0].appendingPathComponent(defaultSupportName, isDirectory: true)

    static var logsDirectory: URL { supportRoot }
    static var lastInstallLog: URL { supportRoot.appendingPathComponent("last-install.log") }
    static var crashLog: URL { supportRoot.appendingPathComponent("crash.log") }
    static var toolsRoot: URL { supportRoot.appendingPathComponent("tools", isDirectory: true) }
    static var backupsRoot: URL { supportRoot.appendingPathComponent("backups", isDirectory: true) }
    static var helpersRoot: URL { supportRoot.appendingPathComponent("helpers", isDirectory: true) }
    static var launcherProfile: URL {
        supportRoot.appendingPathComponent("launcher/launcher-connection.json")
    }
    static var clientProfile: URL {
        supportRoot.appendingPathComponent("connection.json")
    }
    static var clientHelper: URL {
        helpersRoot.appendingPathComponent("read-client-token.sh")
    }
    static var launcherHelper: URL {
        helpersRoot.appendingPathComponent("read-launcher-token.sh")
    }
    static var desktopDirectory: URL {
        FileManager.default.urls(for: .desktopDirectory, in: .userDomainMask)[0]
    }
    static var userApplications: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Applications", isDirectory: true)
    }

    static func resetToLive() {
        homeDirectory = FileManager.default.homeDirectoryForCurrentUser
        supportRoot = FileManager.default.urls(
            for: .applicationSupportDirectory,
            in: .userDomainMask
        )[0].appendingPathComponent(defaultSupportName, isDirectory: true)
    }

    static func useTemporaryRoot(_ root: URL) {
        homeDirectory = root.appendingPathComponent("home", isDirectory: true)
        supportRoot = root.appendingPathComponent("support", isDirectory: true)
    }

    static func ensureSupportTree() throws {
        for url in [supportRoot, helpersRoot, toolsRoot, backupsRoot, launcherProfile.deletingLastPathComponent()] {
            try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        }
    }

    static func redact(_ text: String, keys: [String]) -> String {
        var output = text
        for key in keys where key.count >= 8 {
            output = output.replacingOccurrences(of: key, with: "[redacted-key]")
        }
        return output
    }
}
