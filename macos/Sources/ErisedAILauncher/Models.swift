import Foundation

enum StepState: String {
    case pending, running, completed, skipped, failed
}

enum SetupOperation: String {
    case installOrUpdate
    case configureOnly
    case onboard
}

enum ConnectionKind: String {
    case erisedAI
    case deepSeekOfficial
    case customRelay
}

struct LauncherCredentials {
    var apiKey: String
    var relayBaseUrl: String
    var relayModel: String
}

struct ConnectionProfile: Codable {
    var connectionVersion: Int
    var useCustomRelay: Bool
    var relayBaseUrl: String
    var relayModel: String
    var claudeModel: String
    var connectionKind: String
    var installChatGPT: Bool
    var installClaudeCode: Bool
    var installWorkBuddy: Bool = false
    var installClaudeDesktop: Bool
    var installCursor: Bool
    var installGemini: Bool
    var installCline: Bool
    var installOpenCode: Bool = false
    var installT3: Bool = false
    var installKilo: Bool = false
    var customClient: String = ""
}

struct InstallRequest {
    var apiKey: String
    var launcherApiKey: String
    var launcherRelayBaseUrl: String
    var launcherRelayModel: String
    var installChatGPT: Bool
    var installClaudeCode: Bool
    var installWorkBuddy: Bool = false
    var installClaudeDesktop: Bool
    var installCursor: Bool
    var installGemini: Bool
    var installCline: Bool
    var installOpenCode: Bool = false
    var installT3: Bool = false
    var installKilo: Bool = false
    var customClient: String = ""
    var useCustomRelay: Bool
    var relayBaseUrl: String
    var relayModel: String
    var claudeModel: String
    var connectionKind: ConnectionKind
    var operation: SetupOperation
}

struct InstallUpdate {
    var stepId: String
    var state: StepState
    var detail: String
    var overallPercent: Int
    var logLine: String?
}

extension InstallRequest {
    var trimmedCustomClient: String {
        customClient.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    var hasCustomClient: Bool {
        !trimmedCustomClient.isEmpty
    }

    var selectedClientCount: Int {
        [
            installChatGPT, installClaudeCode, installWorkBuddy, installClaudeDesktop,
            installCursor, installGemini, installCline, installOpenCode, installT3, installKilo
        ]
            .filter { $0 }
            .count
            + (hasCustomClient ? 1 : 0)
    }

    var isOfficialBundle: Bool {
        installChatGPT
            && installClaudeDesktop
            && !installClaudeCode
            && !installWorkBuddy
            && !installCursor
            && !installGemini
            && !installCline
            && !installOpenCode
            && !installT3
            && !installKilo
            && !hasCustomClient
    }

    var allowsConfiguration: Bool {
        selectedClientCount >= 1
    }

    var selectedClientNames: [String] {
        var names: [String] = []
        if installChatGPT { names.append("Codex") }
        if installClaudeCode { names.append("Claude Code") }
        if installWorkBuddy { names.append("WorkBuddy") }
        if installClaudeDesktop { names.append("Claude Desktop") }
        if installCursor { names.append("Cursor") }
        if installGemini { names.append("Gemini CLI") }
        if installCline { names.append("Cline") }
        if installOpenCode { names.append("OpenCode") }
        if installT3 { names.append("T3 Code") }
        if installKilo { names.append("Kilo Code") }
        if hasCustomClient { names.append(trimmedCustomClient) }
        return names
    }
}

struct InstalledTools {
    var chatGPTVersion: String?
    var chatGPTLocation: String?
    var claudePath: String?
    var claudeVersion: String?
    var connectionLabel: String?
    var operation: SetupOperation
    var warnings: [String] = []
}

struct CodexCliOnboardingResult {
    var success: Bool
    var summary: String
    var backupDirectory: String
    var changedSources: [String]
    var installedClients: [String]
}

struct UserFacingError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
}

enum ErisedConnection {
    static let profileVersion = 4
    static let productName = "Rivo Launcher"
    static let appBundleName = "Rivo Launcher.app"
    static let siteOrigin = "https://rivoapi.ai"
    static let keysURL = URL(string: "https://rivoapi.ai/api-keys")!
    static let consoleURL = URL(string: "https://rivoapi.ai/overview")!
    static let signInURL = URL(string: "https://rivoapi.ai/sign-in")!
    static let launcherScheme = "rivo-launcher"
    static let legacyLauncherScheme = "erised-launcher"
}

enum ErisedRelayAPI {
    static let defaultOrigin = "https://api.rivoapi.ai"
    static let defaultAgentModel = "gpt-5.6-luna"
    static let defaultClientModel = "gpt-6.1-sol"
    static let defaultClaudeModel = "claude-sonnet-5"
    static let productUserAgent = "Rivo-Launcher/1.0"

    static let models = [
        "gpt-5.6-luna",
        "gpt-5.6-sol",
        "gpt-5.6-terra",
        "gpt-6.1-sol",
        "gpt-6-astra",
        "gpt-6-luna",
        "gpt-6-sol"
    ]

    static func preferredGPTModel(in ids: [String]) -> String {
        let preferred = [
            "gpt-6.1-sol", "gpt-6.2-sol", "gpt-6-sol", "gpt-5.6-sol",
            "gpt-6-astra", "gpt-6.1-terra", "gpt-5.6-luna"
        ]
        for name in preferred where ids.contains(name) {
            return name
        }
        return ids.first { $0.lowercased().hasPrefix("gpt") } ?? defaultClientModel
    }

    static func preferredClaudeModel(in ids: [String]) -> String {
        let preferred = [
            "claude-sonnet-5", "claude-sonnet-5-5", "claude-opus-5",
            "claude-opus-5-5", "claude-sonnet-4-6", "claude-fable-5"
        ]
        for name in preferred where ids.contains(name) {
            return name
        }
        return ids.first { $0.lowercased().hasPrefix("claude") } ?? defaultClaudeModel
    }

    static func preferredGeminiModel(in ids: [String]) -> String {
        let preferred = [
            "gemini-3.8-flash", "gemini-3.1-pro", "gemini-3-flash",
            "gemini-2.5-pro", "gemini-2.5-flash", "gemini-3.7-flash"
        ]
        for name in preferred where ids.contains(name) {
            return name
        }
        return ids.first { $0.lowercased().hasPrefix("gemini") }
            ?? ids.first { $0.lowercased().contains("gemini") }
            ?? defaultClientModel
    }

    static func normalizeOrigin(_ value: String) throws -> String {
        let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let uri = URL(string: trimmed),
              let scheme = uri.scheme?.lowercased(),
              scheme == "https" || scheme == "http",
              uri.user == nil,
              uri.query == nil,
              uri.fragment == nil,
              let host = uri.host, !host.isEmpty
        else {
            throw L10n.shared.error("err.origin.https")
        }
        if scheme == "http" && !isLocalHost(host) {
            throw L10n.shared.error("err.origin.http")
        }
        var builder = uri.absoluteString
        if let fragmentRange = builder.range(of: "#") {
            builder = String(builder[..<fragmentRange.lowerBound])
        }
        if let queryRange = builder.range(of: "?") {
            builder = String(builder[..<queryRange.lowerBound])
        }
        while builder.hasSuffix("/") {
            builder.removeLast()
        }
        if builder.lowercased().hasSuffix("/v1") {
            builder = String(builder.dropLast(3))
        }
        return builder
    }

    static func openAIBase(_ origin: String) throws -> String {
        try normalizeOrigin(origin).trimmingCharacters(in: CharacterSet(charactersIn: "/")) + "/v1"
    }

    static func classify(_ origin: String) throws -> (ConnectionKind, String, Bool) {
        let normalized = try normalizeOrigin(origin)
        guard let host = URL(string: normalized)?.host?.lowercased() else {
            throw L10n.shared.error("err.origin.format")
        }
        if host == "api.deepseek.com" {
            return (.deepSeekOfficial, "https://api.deepseek.com/v1", false)
        }
        if host == "api.erisedai.com" || host == "api.rivoapi.ai" {
            return (.erisedAI, normalized, false)
        }
        return (.customRelay, normalized, true)
    }

    static func isPlausibleRelayKey(_ apiKey: String) -> Bool {
        let trimmed = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.count >= 8
            && trimmed.count <= 512
            && trimmed.rangeOfCharacter(from: CharacterSet(charactersIn: "\r\n\"\0")) == nil
    }

    static func isLocalHost(_ host: String) -> Bool {
        let lowered = host.lowercased()
        return lowered == "localhost" || lowered == "127.0.0.1" || lowered == "::1" || lowered == "[::1]"
    }
}
