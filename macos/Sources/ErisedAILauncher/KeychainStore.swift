import Foundation
import Security

enum KeychainAccount: String {
    case launcher = "launcher-api-key"
    case client = "client-api-key"
    case backup = "backup-wrapping-key"
}

enum KeychainStore {
    static let service = "ai.rivo.launcher"

    static func save(_ value: String, account: KeychainAccount) throws {
        let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
        guard ErisedRelayAPI.isPlausibleRelayKey(trimmed) || account == .backup else {
            throw UserFacingError(message: "API Key 格式不正确，请检查是否复制完整。")
        }
        try delete(account: account)
        let payload = Data(trimmed.utf8)
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: account.rawValue,
            kSecAttrAccessible as String: kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly,
            kSecValueData as String: payload
        ]
        let status = SecItemAdd(query as CFDictionary, nil)
        guard status == errSecSuccess else {
            throw UserFacingError(message: "无法把 Key 写入钥匙串，请稍后重试。")
        }
    }

    static func load(account: KeychainAccount) throws -> String? {
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: account.rawValue,
            kSecReturnData as String: true,
            kSecMatchLimit as String: kSecMatchLimitOne
        ]
        var item: CFTypeRef?
        let status = SecItemCopyMatching(query as CFDictionary, &item)
        if status == errSecItemNotFound {
            return nil
        }
        guard status == errSecSuccess, let data = item as? Data, let value = String(data: data, encoding: .utf8) else {
            throw UserFacingError(message: "已保存的 API Key 无法读取。请重新输入 Key。")
        }
        let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }

    static func delete(account: KeychainAccount) throws {
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: account.rawValue
        ]
        let status = SecItemDelete(query as CFDictionary)
        if status != errSecSuccess && status != errSecItemNotFound {
            throw UserFacingError(message: "无法清除钥匙串中的启动器凭据。")
        }
    }

    static func deleteAll() throws {
        try delete(account: .launcher)
        try delete(account: .client)
        try delete(account: .backup)
    }

    static func writeHelper(account: KeychainAccount, to url: URL) throws {
        try FileManager.default.createDirectory(
            at: url.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        let script = """
        #!/bin/bash
        set -euo pipefail
        /usr/bin/security find-generic-password -s "\(service)" -a "\(account.rawValue)" -w
        """
        try script.write(to: url, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes(
            [.posixPermissions: 0o700],
            ofItemAtPath: url.path
        )
    }
}
