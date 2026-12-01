import CryptoKit
import Foundation

enum LauncherMirrors {
    static let origin = "https://api.erisedai.com/launcher/macos"

    static let chatGPTArmVersion = "26.1120.50957"
    static let chatGPTArmChecksum = "2c16671fcaad5291a2f6be135e1282961d5342639c3db55514a1af1a881dde6f"
    static let claudeVersion = "2.1.332"
    static let claudeArmChecksum = "5b8214f8f082f3187420b27b4063b9b4f4d9412cd66ea436d6d1966ad582700f"
    static let claudeX64Checksum = "3ceb285194091d45b150561ac5d58ab5a58cddcdc6d086f883039a652c037cfa"
    static let claudeArmSize: Int64 = 383_795_280
    static let claudeX64Size: Int64 = 397_278_064
    static let codexVersion = CodexCLI.releaseVersion
    static let codexArmPackageChecksum = "975524bf13aedd1b122d8d0e00c09ee67091b8f688c0b374943dbb3cf22c7893"

    static var isArm64: Bool {
        #if arch(arm64)
        true
        #else
        false
        #endif
    }

    static var darwinPlatform: String { isArm64 ? "darwin-arm64" : "darwin-x64" }

    static var codexVendorTarget: String {
        isArm64 ? "aarch64-apple-darwin" : "x86_64-apple-darwin"
    }

    static func chatGPTZipURLs() -> [URL] {
        let name = isArm64
            ? "ChatGPT-darwin-arm64-\(chatGPTArmVersion).zip"
            : "ChatGPT-darwin-x64-\(chatGPTArmVersion).zip"
        return urls([
            "\(origin)/chatgpt/\(name)",
            "https://persistent.oaistatic.com/codex-app-prod/\(name)"
        ])
    }

    static func claudeBinaryURLs() -> [URL] {
        urls([
            "\(origin)/claude/\(claudeVersion)/\(darwinPlatform)/claude",
            "https://downloads.claude.ai/claude-code-releases/\(claudeVersion)/\(darwinPlatform)/claude"
        ])
    }

    static func claudeManifestURLs() -> [URL] {
        urls([
            "\(origin)/claude/\(claudeVersion)/manifest.json",
            "https://downloads.claude.ai/claude-code-releases/\(claudeVersion)/manifest.json"
        ])
    }

    static func claudeDesktopDMGURLs() -> [URL] {
        let name = isArm64 ? "mac-arm64.dmg" : "mac-x64.dmg"
        return urls([
            "https://downloads.claude.ai/claude-science/latest/\(name)"
        ])
    }

    static func codexPackageURLs() -> [URL] {
        let asset = "codex-package-\(codexVendorTarget).tar.gz"
        return urls([
            "\(origin)/codex/\(codexVersion)/\(asset)",
            "https://github.com/openai/codex/releases/download/rust-v\(codexVersion)/\(asset)",
            "https://releases.openai.com/codex/releases/\(codexVersion)/\(asset)"
        ])
    }

    static func expectedClaudeChecksum() -> String? {
        isArm64 ? claudeArmChecksum : claudeX64Checksum
    }

    static func expectedCodexChecksum() -> String? {
        isArm64 ? codexArmPackageChecksum : nil
    }

    static func hostLabel(_ url: URL) -> String {
        url.host ?? url.absoluteString
    }

    static func prefersErised(_ urls: [URL]) -> Bool {
        guard let first = urls.first, let host = first.host?.lowercased() else { return false }
        return host == "api.erisedai.com" && first.path.hasPrefix("/launcher/macos/")
    }

    private static func urls(_ values: [String]) -> [URL] {
        values.compactMap(URL.init(string:))
    }
}

extension Downloader {
    static func downloadFirst(
        urls: [URL],
        to destination: URL,
        expectedSHA256: String? = nil,
        timeout: TimeInterval = 30 * 60,
        resume: Bool = false,
        log: ((String) -> Void)? = nil,
        onProgress: ((Int64, Int64) -> Void)? = nil
    ) throws {
        guard !urls.isEmpty else {
            throw UserFacingError(message: "没有可用的下载地址。")
        }
        var lastError: Error?
        for url in urls {
            log?("正在从 \(LauncherMirrors.hostLabel(url)) 下载 \(destination.lastPathComponent)…")
            do {
                try download(
                    url: url,
                    to: destination,
                    timeout: timeout,
                    resume: resume,
                    onProgress: onProgress
                )
                if let expectedSHA256 {
                    let actual = try sha256File(destination)
                    if actual.caseInsensitiveCompare(expectedSHA256) != .orderedSame {
                        try? FileManager.default.removeItem(at: destination)
                        throw UserFacingError(message: "下载文件校验失败，已丢弃损坏的安装包。")
                    }
                }
                log?("已从 \(LauncherMirrors.hostLabel(url)) 下载完成。")
                return
            } catch {
                lastError = error
                log?("\(LauncherMirrors.hostLabel(url)) 不可用：\(error.localizedDescription)")
                if !resume {
                    try? FileManager.default.removeItem(at: destination)
                }
            }
        }
        throw lastError ?? UserFacingError(message: "所有下载源都不可用，请稍后重试。")
    }

    static func sha256File(_ url: URL) throws -> String {
        let handle = try FileHandle(forReadingFrom: url)
        defer { try? handle.close() }
        var hasher = SHA256()
        while true {
            let chunk = handle.readData(ofLength: 1024 * 1024)
            if chunk.isEmpty { break }
            hasher.update(data: chunk)
        }
        return hasher.finalize().map { String(format: "%02x", $0) }.joined()
    }
}
