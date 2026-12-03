import Foundation

enum CodexCLI {
    static let releaseVersion = "0.170.0"
    static let installerURL = URL(
        string: "https://github.com/openai/codex/releases/download/rust-v\(releaseVersion)/install.sh"
    )!

    static func detectExisting() -> URL? {
        let bundled = AppPaths.toolsRoot.appendingPathComponent("codex-cli/bin/codex")
        if isComplete(bundled.deletingLastPathComponent()) { return bundled }
        if let path = RelayConfigIO.detectExecutable(["codex"]) {
            let url = URL(fileURLWithPath: path)
            if isComplete(url.deletingLastPathComponent()) { return url }
        }
        return nil
    }

    static func ensureInstalled(log: @escaping (String) -> Void) throws -> URL {
        let root = AppPaths.toolsRoot.appendingPathComponent("codex-cli", isDirectory: true)
        let installDirectory = root.appendingPathComponent("bin", isDirectory: true)
        let isolatedHome = root.appendingPathComponent("home", isDirectory: true)
        try FileManager.default.createDirectory(at: installDirectory, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: isolatedHome, withIntermediateDirectories: true)

        let binary = installDirectory.appendingPathComponent("codex")
        if isComplete(installDirectory) {
            log("Codex CLI \(releaseVersion) 已就绪。")
            return binary
        }

        log("正在下载 Codex CLI \(releaseVersion)（优先启动器镜像，无需 VPN）…")
        let archive = FileManager.default.temporaryDirectory
            .appendingPathComponent("codex-package-\(LauncherMirrors.codexVendorTarget)-\(UUID().uuidString).tar.gz")
        try Downloader.downloadFirst(
            urls: LauncherMirrors.codexPackageURLs(),
            to: archive,
            expectedSHA256: LauncherMirrors.expectedCodexChecksum(),
            log: log
        ) { completed, total in
            if total > 0 {
                let percent = Int((Double(completed) / Double(total)) * 100)
                log("Codex CLI 下载进度 \(percent)%")
            }
        }

        let extractRoot = FileManager.default.temporaryDirectory
            .appendingPathComponent("codex-package-extract-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: extractRoot, withIntermediateDirectories: true)
        let untar = try ProcessRunner.run(
            executable: "/usr/bin/tar",
            arguments: ["-xzf", archive.path, "-C", extractRoot.path],
            timeout: 120
        )
        if untar.exitCode != 0 {
            throw UserFacingError(message: "Codex CLI 安装包解压失败：\(ProcessRunner.lastUsefulLine(untar))")
        }
        guard let packageRoot = findPackageRoot(under: extractRoot) else {
            throw UserFacingError(message: "Codex CLI 安装包里没有找到 codex 和 code-mode host。")
        }

        let releaseName = "\(releaseVersion)-\(LauncherMirrors.codexVendorTarget)"
        let standalone = isolatedHome.appendingPathComponent("packages/standalone", isDirectory: true)
        let releases = standalone.appendingPathComponent("releases", isDirectory: true)
        let releaseDir = releases.appendingPathComponent(releaseName, isDirectory: true)
        try FileManager.default.createDirectory(at: releases, withIntermediateDirectories: true)
        if FileManager.default.fileExists(atPath: releaseDir.path) {
            try FileManager.default.removeItem(at: releaseDir)
        }
        try FileManager.default.copyItem(at: packageRoot, to: releaseDir)
        for name in ["bin/codex", "bin/codex-code-mode-host", "bin/codex-exec-server", "codex-path/rg"] {
            let item = releaseDir.appendingPathComponent(name)
            if FileManager.default.fileExists(atPath: item.path) {
                try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: item.path)
            }
        }
        let alias = releaseDir.appendingPathComponent("codex")
        try? FileManager.default.removeItem(at: alias)
        try FileManager.default.createSymbolicLink(
            at: alias,
            withDestinationURL: URL(fileURLWithPath: "bin/codex")
        )
        let current = standalone.appendingPathComponent("current")
        try replaceSymlink(current, pointingTo: releaseDir)

        try FileManager.default.createDirectory(at: installDirectory, withIntermediateDirectories: true)
        try replaceSymlink(
            installDirectory.appendingPathComponent("codex"),
            pointingTo: current.appendingPathComponent("bin/codex")
        )
        try replaceSymlink(
            installDirectory.appendingPathComponent("codex-code-mode-host"),
            pointingTo: current.appendingPathComponent("bin/codex-code-mode-host")
        )
        _ = try? ProcessRunner.run(
            executable: "/usr/bin/xattr",
            arguments: ["-dr", "com.apple.quarantine", installDirectory.path],
            timeout: 10
        )
        _ = try? ProcessRunner.run(
            executable: "/usr/bin/xattr",
            arguments: ["-dr", "com.apple.quarantine", releaseDir.path],
            timeout: 20
        )
        try? FileManager.default.removeItem(at: archive)
        try? FileManager.default.removeItem(at: extractRoot)
        guard isComplete(installDirectory) else {
            throw UserFacingError(message: "Codex CLI 安装完成，但缺少可执行的 codex 或 code-mode host。")
        }
        log("Codex CLI \(releaseVersion) 已就绪。")
        return binary
    }

    static func binDirectory(for codexPath: URL) -> URL {
        codexPath.deletingLastPathComponent()
    }

    static func isComplete(_ directory: URL) -> Bool {
        isUsable(directory.appendingPathComponent("codex")) && hasCodeModeHost(in: directory)
    }

    static func hasCodeModeHost(in directory: URL) -> Bool {
        FileManager.default.isExecutableFile(
            atPath: directory.appendingPathComponent("codex-code-mode-host").path
        )
    }

    private static func isUsable(_ url: URL) -> Bool {
        guard FileManager.default.isExecutableFile(atPath: url.path) else { return false }
        guard let result = try? ProcessRunner.run(
            executable: url.path,
            arguments: ["--version"],
            timeout: 20
        ) else {
            return false
        }
        return result.exitCode == 0 && (result.standardOutput + result.standardError).localizedCaseInsensitiveContains("codex")
    }

    static func findPackageRoot(under root: URL) -> URL? {
        let direct = root.appendingPathComponent("bin", isDirectory: true)
        if hasPackageBinaries(in: direct) { return root }
        let enumerator = FileManager.default.enumerator(
            at: root,
            includingPropertiesForKeys: [.isDirectoryKey]
        )
        while let item = enumerator?.nextObject() as? URL {
            guard item.lastPathComponent == "bin", hasPackageBinaries(in: item) else { continue }
            return item.deletingLastPathComponent()
        }
        return nil
    }

    static func hasPackageBinaries(in directory: URL) -> Bool {
        FileManager.default.isExecutableFile(atPath: directory.appendingPathComponent("codex").path)
            && hasCodeModeHost(in: directory)
    }

    private static func replaceSymlink(_ location: URL, pointingTo target: URL) throws {
        try? FileManager.default.removeItem(at: location)
        try FileManager.default.createSymbolicLink(at: location, withDestinationURL: target)
    }

    static func findCodexBinary(under root: URL) -> URL? {
        let enumerator = FileManager.default.enumerator(
            at: root,
            includingPropertiesForKeys: [.isRegularFileKey, .isExecutableKey]
        )
        var named: URL?
        while let item = enumerator?.nextObject() as? URL {
            let name = item.lastPathComponent
            guard name == "codex"
                    || name == "codex-aarch64-apple-darwin"
                    || name == "codex-x86_64-apple-darwin"
                    || (name.hasPrefix("codex-") && !name.contains("."))
            else {
                continue
            }
            if name == "codex" {
                return item
            }
            if named == nil {
                named = item
            }
        }
        return named
    }
}
