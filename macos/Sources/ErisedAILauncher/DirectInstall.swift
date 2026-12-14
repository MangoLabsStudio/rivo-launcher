import AppKit
import Foundation

enum DirectInstall {
    static var isArm64: Bool {
        #if arch(arm64)
        true
        #else
        false
        #endif
    }

    static var darwinArch: String { isArm64 ? "arm64" : "x64" }

    static func localBin() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".local/bin", isDirectory: true)
    }

    static func localShare(_ name: String) -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".local/share/\(name)", isDirectory: true)
    }

    static func npmPath() -> String? {
        RelayConfigIO.detectExecutable(["npm"])
    }

    static func nodePath() -> String? {
        RelayConfigIO.detectExecutable(["node"])
    }

    static func editorCLI() -> URL? {
        let candidates = [
            URL(fileURLWithPath: "/Applications/Cursor.app/Contents/Resources/app/bin/cursor"),
            AppPaths.userApplications.appendingPathComponent("Cursor.app/Contents/Resources/app/bin/cursor"),
            URL(fileURLWithPath: "/Applications/Visual Studio Code.app/Contents/Resources/app/bin/code"),
            AppPaths.userApplications.appendingPathComponent(
                "Visual Studio Code.app/Contents/Resources/app/bin/code"
            )
        ]
        return candidates.first { FileManager.default.isExecutableFile(atPath: $0.path) }
    }

    static func fetchJSON(_ url: URL, timeout: TimeInterval = 30) throws -> [String: Any] {
        var request = URLRequest(url: url, timeoutInterval: timeout)
        request.setValue(ErisedRelayAPI.productUserAgent, forHTTPHeaderField: "User-Agent")
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        let semaphore = DispatchSemaphore(value: 0)
        var capturedData: Data?
        var capturedResponse: URLResponse?
        var capturedError: Error?
        URLSession.shared.dataTask(with: request) { data, response, error in
            capturedData = data
            capturedResponse = response
            capturedError = error
            semaphore.signal()
        }.resume()
        if semaphore.wait(timeout: .now() + timeout + 5) == .timedOut {
            throw UserFacingError(message: "读取下载地址超时，请检查网络后重试。")
        }
        if capturedError != nil {
            throw UserFacingError(message: "无法连接下载源，请检查网络后重试。")
        }
        guard let http = capturedResponse as? HTTPURLResponse,
              (200...299).contains(http.statusCode),
              let data = capturedData,
              let root = try JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            throw UserFacingError(message: "下载地址无法解析。")
        }
        return root
    }

    static func cursorDMGURL(from json: [String: Any], arch: String = darwinArch) throws -> URL {
        if let sha = json["commitSha"] as? String, !sha.isEmpty {
            let url = URL(
                string: "https://downloads.cursor.com/production/\(sha)/darwin/\(arch)/Cursor-darwin-\(arch).dmg"
            )
            if let url { return url }
        }
        guard let raw = json["downloadUrl"] as? String,
              let url = URL(string: raw.replacingOccurrences(of: "GrokBuild-darwin", with: "Cursor-darwin"))
        else {
            throw UserFacingError(message: "Cursor 官方版本清单中没有 Mac 安装包。")
        }
        return url
    }

    static func resolveCursorDMG() throws -> (version: String, url: URL) {
        let json = try fetchJSON(
            URL(string: "https://www.cursor.com/api/download?platform=darwin-\(darwinArch)&releaseTrack=stable")!
        )
        let version = json["version"] as? String ?? "latest"
        return (version, try cursorDMGURL(from: json))
    }

    static func opencodeZipURL() -> URL {
        URL(
            string: "https://github.com/anomalyco/opencode/releases/latest/download/opencode-darwin-\(darwinArch).zip"
        )!
    }

    static func githubLatestReleaseURL(repo: String) -> URL {
        URL(string: "https://api.github.com/repos/\(repo)/releases/latest")!
    }

    static func githubLatestAsset(
        repo: String,
        matching: (String) -> Bool
    ) throws -> (version: String, url: URL) {
        let json = try fetchJSON(githubLatestReleaseURL(repo: repo))
        let version = (json["tag_name"] as? String)?.trimmingCharacters(in: CharacterSet(charactersIn: "v"))
            ?? "latest"
        guard let assets = json["assets"] as? [Any] else {
            throw UserFacingError(message: "GitHub 版本清单里没有安装包。")
        }
        for item in assets {
            guard let asset = item as? [String: Any],
                  let name = asset["name"] as? String,
                  matching(name),
                  let raw = asset["browser_download_url"] as? String,
                  let url = URL(string: raw)
            else { continue }
            return (version, url)
        }
        throw UserFacingError(message: "GitHub 最新版本里没有匹配当前系统的安装包。")
    }

    static func geminiBundleURL() -> URL {
        URL(string: "https://github.com/google-gemini/gemini-cli/releases/latest/download/gemini-cli-bundle.zip")!
    }

    static func marketplaceVSIX(publisher: String, extensionName: String) -> URL {
        URL(
            string: "https://marketplace.visualstudio.com/_apis/public/gallery/publishers/\(publisher)/vsextensions/\(extensionName)/latest/vspackage"
        )!
    }

    static func download(
        _ urls: [URL],
        named name: String,
        log: @escaping (String) -> Void
    ) throws -> URL {
        let destination = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-\(name)")
        var lastProgress = -1
        try Downloader.downloadFirst(urls: urls, to: destination, resume: true, log: log) { completed, total in
            guard total > 0 else { return }
            let percent = Int((Double(completed) / Double(total)) * 100)
            if percent >= lastProgress + 2 || percent == 100 {
                lastProgress = percent
                log("\(name) Download progress \(percent)%")
            }
        }
        return destination
    }

    static func installAppFromDMG(
        dmg: URL,
        appName: String,
        log: @escaping (String) -> Void
    ) throws -> URL {
        let mount = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-dmg-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: mount, withIntermediateDirectories: true)
        defer {
            _ = try? ProcessRunner.run(
                executable: "/usr/bin/hdiutil",
                arguments: ["detach", mount.path, "-force"],
                timeout: 30
            )
            try? FileManager.default.removeItem(at: mount)
        }
        let attach = try ProcessRunner.run(
            executable: "/usr/bin/hdiutil",
            arguments: ["attach", "-nobrowse", "-readonly", "-mountpoint", mount.path, dmg.path],
            timeout: 120
        )
        guard attach.exitCode == 0 else {
            throw UserFacingError(message: "无法打开 \(appName) 安装包：\(ProcessRunner.lastUsefulLine(attach))")
        }
        guard let app = findApp(named: appName, under: mount) else {
            throw UserFacingError(message: "安装包里没有找到 \(appName)。")
        }
        return try copyApp(app, named: appName, log: log)
    }

    static func copyApp(_ app: URL, named appName: String, log: @escaping (String) -> Void) throws -> URL {
        let destinations = [
            URL(fileURLWithPath: "/Applications/\(appName)"),
            AppPaths.userApplications.appendingPathComponent(appName)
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
                let copy = try ProcessRunner.run(
                    executable: "/usr/bin/ditto",
                    arguments: [app.path, destination.path],
                    timeout: 180
                )
                guard copy.exitCode == 0 else {
                    throw UserFacingError(message: ProcessRunner.lastUsefulLine(copy))
                }
                _ = try? ProcessRunner.run(
                    executable: "/usr/bin/xattr",
                    arguments: ["-dr", "com.apple.quarantine", destination.path],
                    timeout: 20
                )
                log("\(appName) installed at \(destination.path)")
                return destination
            } catch {
                lastError = error
                try? FileManager.default.removeItem(at: destination)
            }
        }
        throw UserFacingError(
            message: "无法把 \(appName) 放到应用程序文件夹。\(lastError.map { $0.localizedDescription } ?? "")"
        )
    }

    static func unzip(_ archive: URL, to destination: URL) throws {
        try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
        let unzip = try ProcessRunner.run(
            executable: "/usr/bin/ditto",
            arguments: ["-x", "-k", archive.path, destination.path],
            timeout: 180
        )
        guard unzip.exitCode == 0 else {
            throw UserFacingError(message: "解压失败：\(ProcessRunner.lastUsefulLine(unzip))")
        }
    }

    static func findApp(named name: String, under root: URL) -> URL? {
        if FileManager.default.fileExists(atPath: root.appendingPathComponent(name).path) {
            return root.appendingPathComponent(name)
        }
        let enumerator = FileManager.default.enumerator(at: root, includingPropertiesForKeys: nil)
        while let item = enumerator?.nextObject() as? URL {
            if item.lastPathComponent == name { return item }
        }
        return nil
    }

    static func findFile(named names: [String], under root: URL) -> URL? {
        let enumerator = FileManager.default.enumerator(at: root, includingPropertiesForKeys: [.isRegularFileKey])
        while let item = enumerator?.nextObject() as? URL {
            if item.hasDirectoryPath { continue }
            if names.contains(item.lastPathComponent) { return item }
        }
        return nil
    }

    static func installCLIBinary(_ source: URL, named name: String) throws -> URL {
        let bin = localBin()
        try FileManager.default.createDirectory(at: bin, withIntermediateDirectories: true)
        let destination = bin.appendingPathComponent(name)
        if FileManager.default.fileExists(atPath: destination.path) {
            try FileManager.default.removeItem(at: destination)
        }
        try FileManager.default.copyItem(at: source, to: destination)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: destination.path)
        _ = try? ProcessRunner.run(
            executable: "/usr/bin/xattr",
            arguments: ["-dr", "com.apple.quarantine", destination.path],
            timeout: 10
        )
        return destination
    }

    static func gunzipIfNeeded(_ url: URL) throws -> URL {
        guard Downloader.isGzip(url) else { return url }
        let output = url.deletingLastPathComponent()
            .appendingPathComponent(url.deletingPathExtension().lastPathComponent + "-plain.vsix")
        try? FileManager.default.removeItem(at: output)
        FileManager.default.createFile(atPath: output.path, contents: nil)
        let handle = try FileHandle(forWritingTo: output)
        defer { try? handle.close() }
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/gzip")
        process.arguments = ["-dc", url.path]
        process.standardOutput = handle
        process.standardError = Pipe()
        try process.run()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else {
            throw UserFacingError(message: "无法解开扩展安装包。")
        }
        return output
    }

    static func npmInstallGlobal(_ package: String, log: @escaping (String) -> Void) throws {
        guard let npm = npmPath() else {
            throw UserFacingError(message: "本机没有 npm，无法安装 \(package)。")
        }
        let prefix = AppPaths.homeDirectory.appendingPathComponent(".local")
        try FileManager.default.createDirectory(at: localBin(), withIntermediateDirectories: true)
        log("Installing \(package) with npm…")
        let result = try ProcessRunner.run(
            executable: npm,
            arguments: ["install", "-g", package, "--prefix", prefix.path],
            timeout: 10 * 60,
            onLine: { line in
                if line.contains("added") || line.contains("up to date") || line.contains(package) {
                    log(line)
                }
            }
        )
        guard result.exitCode == 0 else {
            throw UserFacingError(message: "npm 安装 \(package) 失败：\(ProcessRunner.lastUsefulLine(result))")
        }
    }

    static func installVSIX(
        publisher: String,
        extensionName: String,
        displayName: String,
        log: @escaping (String) -> Void
    ) throws {
        if extensionInstalled(publisher: publisher, extensionName: extensionName) {
            log("\(displayName) extension is already installed.")
            return
        }
        if CursorApp.detect().isInstalled == false {
            log("Downloading Cursor so \(displayName) can be installed…")
            _ = try CursorApp.installOrUpdate(log: log)
        }
        guard let cli = editorCLI() else {
            throw UserFacingError(message: "没有找到 Cursor 或 VS Code，无法安装 \(displayName)。")
        }
        log("Downloading \(displayName)…")
        let packed = try download(
            [marketplaceVSIX(publisher: publisher, extensionName: extensionName)],
            named: "\(extensionName).vsix.gz",
            log: log
        )
        defer { try? FileManager.default.removeItem(at: packed) }
        let vsix = try gunzipIfNeeded(packed)
        defer { if vsix != packed { try? FileManager.default.removeItem(at: vsix) } }
        let result = try ProcessRunner.run(
            executable: cli.path,
            arguments: ["--install-extension", vsix.path, "--force"],
            timeout: 180
        )
        guard result.exitCode == 0 else {
            throw UserFacingError(
                message: "\(displayName) 扩展安装失败：\(ProcessRunner.lastUsefulLine(result))"
            )
        }
        log("\(displayName) extension installed.")
    }

    static func extensionInstalled(publisher: String, extensionName: String) -> Bool {
        let prefix = "\(publisher).\(extensionName)"
        let roots = [
            AppPaths.homeDirectory.appendingPathComponent(".cursor/extensions"),
            AppPaths.homeDirectory.appendingPathComponent(".vscode/extensions"),
            AppPaths.homeDirectory.appendingPathComponent(
                "Library/Application Support/Cursor/CachedExtensionVSIXs"
            )
        ]
        for root in roots {
            guard let items = try? FileManager.default.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)
            else { continue }
            if items.contains(where: { $0.lastPathComponent.lowercased().hasPrefix(prefix.lowercased()) }) {
                return true
            }
        }
        return false
    }
}

enum ClientRuntime {
    static func isInstalled(_ choice: ClientChoice) -> Bool {
        switch choice {
        case .codex: return ChatGPTApp.detect().isInstalled
        case .claude: return ClaudeCode.detectPath() != nil
        case .workbuddy: return WorkBuddyApp.detect().isInstalled
        case .claudeDesktop: return ClaudeDesktopApp.detect().isInstalled
        case .cursor: return CursorApp.detect().isInstalled
        case .gemini: return GeminiCLI.detectRealPath() != nil
        case .opencode: return OpenCodeApp.detectPath() != nil
        case .t3: return T3CodeApp.detectPath() != nil
        case .cline: return DirectInstall.extensionInstalled(
            publisher: "saoudrizwan",
            extensionName: "claude-dev"
        )
        case .kilo: return DirectInstall.extensionInstalled(
            publisher: "kilocode",
            extensionName: "kilo-code"
        )
        }
    }

    static func install(_ choice: ClientChoice, log: @escaping (String) -> Void) throws {
        switch choice {
        case .codex: _ = try ChatGPTApp.installOrUpdate(log: log)
        case .claude: _ = try ClaudeCode.installOrUpdate(log: log)
        case .workbuddy: _ = try WorkBuddyApp.installOrUpdate(log: log)
        case .cursor: _ = try CursorApp.installOrUpdate(log: log)
        case .gemini: try GeminiCLI.installOrUpdate(log: log)
        case .opencode: try OpenCodeApp.installOrUpdate(log: log)
        case .t3: try T3CodeApp.installOrUpdate(log: log)
        case .cline: try ClineApp.installOrUpdate(log: log)
        case .kilo: try KiloCodeApp.installOrUpdate(log: log)
        }
    }

    static func launch(_ choice: ClientChoice) {
        switch choice {
        case .codex: ChatGPTApp.open()
        case .claude: ClaudeCode.open()
        case .workbuddy: WorkBuddyApp.open()
        case .cursor: CursorApp.open()
        case .gemini: GeminiCLI.open()
        case .opencode: OpenCodeApp.open()
        case .t3: T3CodeApp.open()
        case .cline: ClineApp.open()
        case .kilo: KiloCodeApp.open()
        }
    }
}
