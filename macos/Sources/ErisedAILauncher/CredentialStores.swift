import Foundation

enum LauncherCredentialStore {
    static func load() throws -> LauncherCredentials? {
        guard let key = try KeychainStore.load(account: .launcher),
              FileManager.default.fileExists(atPath: AppPaths.launcherProfile.path)
        else {
            return nil
        }
        let data = try Data(contentsOf: AppPaths.launcherProfile)
        guard let root = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return nil
        }
        return LauncherCredentials(
            apiKey: key,
            relayBaseUrl: (root["relay_base_url"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines)
                ?? ErisedRelayAPI.defaultOrigin,
            relayModel: (root["relay_model"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines)
                ?? ErisedRelayAPI.defaultAgentModel
        )
    }

    static func save(_ credentials: LauncherCredentials) throws {
        guard ErisedRelayAPI.isPlausibleRelayKey(credentials.apiKey),
              !credentials.relayBaseUrl.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
              !credentials.relayModel.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        else {
            throw UserFacingError(message: "启动器连接信息不完整，请重新填写。")
        }
        try AppPaths.ensureSupportTree()
        try KeychainStore.save(credentials.apiKey, account: .launcher)
        try KeychainStore.writeHelper(account: .launcher, to: AppPaths.launcherHelper)
        let origin = try ErisedRelayAPI.normalizeOrigin(credentials.relayBaseUrl)
        let payload: [String: Any] = [
            "relay_base_url": origin,
            "relay_model": credentials.relayModel.trimmingCharacters(in: .whitespacesAndNewlines)
        ]
        let data = try JSONSerialization.data(withJSONObject: payload, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: AppPaths.launcherProfile, options: .atomic)
    }
}

enum ConnectionProfileStore {
    static func load() -> ConnectionProfile? {
        guard FileManager.default.fileExists(atPath: AppPaths.clientProfile.path),
              let data = try? Data(contentsOf: AppPaths.clientProfile),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            return nil
        }
        return ConnectionProfile(
            connectionVersion: root["connection_version"] as? Int ?? 0,
            useCustomRelay: root["use_custom_relay"] as? Bool ?? false,
            relayBaseUrl: root["relay_base_url"] as? String ?? ErisedRelayAPI.defaultOrigin,
            relayModel: root["relay_model"] as? String ?? ErisedRelayAPI.defaultClientModel,
            claudeModel: root["claude_model"] as? String ?? ErisedRelayAPI.defaultClaudeModel,
            connectionKind: root["connection_kind"] as? String ?? ConnectionKind.erisedAI.rawValue,
            installChatGPT: root["install_chatgpt"] as? Bool ?? true,
            installClaudeCode: root["install_claude_code"] as? Bool ?? false,
            installWorkBuddy: root["install_workbuddy"] as? Bool ?? false,
            installClaudeDesktop: root["install_claude_desktop"] as? Bool ?? false,
            installCursor: root["install_cursor"] as? Bool ?? false,
            installGemini: root["install_gemini"] as? Bool ?? false,
            installCline: root["install_cline"] as? Bool ?? false,
            installOpenCode: root["install_opencode"] as? Bool ?? false,
            installT3: root["install_t3"] as? Bool ?? false,
            installKilo: root["install_kilo"] as? Bool ?? false,
            customClient: root["custom_client"] as? String ?? ""
        )
    }

    static func save(_ profile: ConnectionProfile) throws {
        try AppPaths.ensureSupportTree()
        let payload: [String: Any] = [
            "connection_version": profile.connectionVersion,
            "use_custom_relay": profile.useCustomRelay,
            "relay_base_url": profile.relayBaseUrl,
            "relay_model": profile.relayModel,
            "claude_model": profile.claudeModel,
            "connection_kind": profile.connectionKind,
            "install_chatgpt": profile.installChatGPT,
            "install_claude_code": profile.installClaudeCode,
            "install_workbuddy": profile.installWorkBuddy,
            "install_claude_desktop": profile.installClaudeDesktop,
            "install_cursor": profile.installCursor,
            "install_gemini": profile.installGemini,
            "install_cline": profile.installCline,
            "install_opencode": profile.installOpenCode,
            "install_t3": profile.installT3,
            "install_kilo": profile.installKilo,
            "custom_client": profile.customClient
        ]
        let data = try JSONSerialization.data(withJSONObject: payload, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: AppPaths.clientProfile, options: .atomic)
    }
}
