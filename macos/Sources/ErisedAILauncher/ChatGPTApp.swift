import AppKit
import Foundation

struct ChatGPTAppInfo {
    var isInstalled: Bool
    var version: String?
    var location: URL?
}

enum ChatGPTApp {
    static let bundleID = "com.openai.codex"
    static let downloadPage = URL(string: "https://chatgpt.com/download")!
    static let armAppcast = URL(string: "https://persistent.oaistatic.com/codex-app-prod/appcast.xml")!
    static let intelAppcast = URL(string: "https://persistent.oaistatic.com/codex-app-prod/appcast-x64.xml")!

    static func detect() -> ChatGPTAppInfo {
        let candidates = [
            URL(fileURLWithPath: "/Applications/ChatGPT.app"),
            AppPaths.userApplications.appendingPathComponent("ChatGPT.app")
        ]
        for url in candidates where FileManager.default.fileExists(atPath: url.path) {
            let plist = url.appendingPathComponent("Contents/Info.plist")
            let version = NSDictionary(contentsOf: plist)?["CFBundleShortVersionString"] as? String
            return ChatGPTAppInfo(isInstalled: true, version: version, location: url)
        }
        return ChatGPTAppInfo(isInstalled: false, version: nil, location: nil)
    }

    static func open() {
        if let location = detect().location {
            NSWorkspace.shared.open(location)
            return
        }
        NSWorkspace.shared.open(downloadPage)
    }

    static func isRunning() -> Bool {
        NSWorkspace.shared.runningApplications.contains {
            $0.bundleIdentifier == bundleID || $0.localizedName == "ChatGPT"
        }
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws -> ChatGPTAppInfo {
        if let current = detect().location {
            log("已检测到 ChatGPT 桌面版：\(current.path)")
            return detect()
        }
        log("正在下载 ChatGPT 桌面版（优先启动器镜像，无需 VPN）…")
        let enclosure = try resolveEnclosure(log: log)
        log("正在下载 ChatGPT \(enclosure.version)…")
        let zip = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-ChatGPT-\(enclosure.version).zip")
        try Downloader.downloadFirst(
            urls: enclosure.urls,
            to: zip,
            expectedSHA256: LauncherMirrors.isArm64 ? LauncherMirrors.chatGPTArmChecksum : nil,
            log: log
        ) { completed, total in
            if total > 0 {
                let percent = Int((Double(completed) / Double(total)) * 100)
                log("ChatGPT 下载进度 \(percent)%")
            }
        }
        let extractRoot = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-ChatGPT-extract-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: extractRoot, withIntermediateDirectories: true)
        let unzip = try ProcessRunner.run(
            executable: "/usr/bin/ditto",
            arguments: ["-x", "-k", zip.path, extractRoot.path],
            timeout: 120
        )
        if unzip.exitCode != 0 {
            throw UserFacingError(message: "ChatGPT 安装包解压失败，请稍后重试。")
        }
        guard let app = findApp(named: "ChatGPT.app", under: extractRoot) else {
            throw UserFacingError(message: "下载完成，但没有找到 ChatGPT.app。")
        }
        let destinations = [
            URL(fileURLWithPath: "/Applications/ChatGPT.app"),
            AppPaths.userApplications.appendingPathComponent("ChatGPT.app")
        ]
        var installed: URL?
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
                installed = destination
                break
            } catch {
                lastError = error
            }
        }
        guard let installed else {
            NSWorkspace.shared.open(downloadPage)
            throw UserFacingError(
                message: "无法自动放入应用程序文件夹。已打开官方下载页，请手动安装 ChatGPT 后重试。\(lastError.map { "（\($0.localizedDescription)）" } ?? "")"
            )
        }
        log("ChatGPT 已安装到 \(installed.path)")
        return detect()
    }

    private static var isArm64: Bool {
        #if arch(arm64)
        true
        #else
        false
        #endif
    }

    private struct Enclosure {
        var urls: [URL]
        var version: String
    }

    private static func resolveEnclosure(log: (String) -> Void) throws -> Enclosure {
        let mirrored = LauncherMirrors.chatGPTZipURLs()
        if !mirrored.isEmpty {
            return Enclosure(urls: mirrored, version: LauncherMirrors.chatGPTArmVersion)
        }
        log("启动器镜像清单为空，改查官方版本清单…")
        return try latestOfficialEnclosure()
    }

    private static func latestOfficialEnclosure() throws -> Enclosure {
        let appcast = isArm64 ? armAppcast : intelAppcast
        let data: Data
        do {
            data = try Data(contentsOf: appcast)
        } catch {
            throw UserFacingError(message: "无法读取 ChatGPT 版本清单，请检查网络后重试。")
        }
        let xml = String(data: data, encoding: .utf8) ?? ""
        let pattern = #"url="([^"]+ChatGPT-darwin-[^"]+\.zip)""#
        guard let regex = try? NSRegularExpression(pattern: pattern),
              let match = regex.firstMatch(in: xml, range: NSRange(xml.startIndex..., in: xml)),
              let range = Range(match.range(at: 1), in: xml),
              let url = URL(string: String(xml[range]))
        else {
            throw UserFacingError(message: "ChatGPT 版本清单无法解析。")
        }
        let version = url.lastPathComponent
            .replacingOccurrences(of: "ChatGPT-darwin-arm64-", with: "")
            .replacingOccurrences(of: "ChatGPT-darwin-x64-", with: "")
            .replacingOccurrences(of: ".zip", with: "")
        return Enclosure(urls: [url], version: version)
    }

    private static func findApp(named name: String, under root: URL) -> URL? {
        let enumerator = FileManager.default.enumerator(at: root, includingPropertiesForKeys: nil)
        while let item = enumerator?.nextObject() as? URL {
            if item.lastPathComponent == name {
                return item
            }
        }
        return nil
    }
}
