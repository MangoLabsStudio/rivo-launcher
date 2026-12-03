import AppKit
import Foundation
import SQLite3

private let kSqliteTransient = unsafeBitCast(-1, to: sqlite3_destructor_type.self)

struct CursorAppInfo {
    var isInstalled: Bool
    var location: URL?
}

enum CursorApp {
    static let bundleID = "com.todesktop.230313mzl4w4u92"
    static let downloadPage = URL(string: "https://cursor.com/downloads")!

    static func detect() -> CursorAppInfo {
        let candidates = [
            URL(fileURLWithPath: "/Applications/Cursor.app"),
            AppPaths.userApplications.appendingPathComponent("Cursor.app")
        ]
        for url in candidates where FileManager.default.fileExists(atPath: url.path) {
            return CursorAppInfo(isInstalled: true, location: url)
        }
        return CursorAppInfo(isInstalled: false, location: nil)
    }

    static func isRunning() -> Bool {
        NSWorkspace.shared.runningApplications.contains {
            $0.bundleIdentifier == bundleID || $0.localizedName == "Cursor"
        }
    }

    static func open() {
        if let location = detect().location {
            NSWorkspace.shared.open(location)
        }
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws -> CursorAppInfo {
        if let current = detect().location {
            log("Cursor is ready: \(current.path)")
            return detect()
        }
        let release = try DirectInstall.resolveCursorDMG()
        log("Downloading Cursor \(release.version)…")
        let dmg = try DirectInstall.download([release.url], named: "Cursor-\(release.version).dmg", log: log)
        defer { try? FileManager.default.removeItem(at: dmg) }
        _ = try DirectInstall.installAppFromDMG(dmg: dmg, appName: "Cursor.app", log: log)
        let installed = detect()
        guard installed.isInstalled else {
            throw UserFacingError(message: "Cursor 下载完成，但没有找到 Cursor.app。")
        }
        return installed
    }
}

enum CursorSettingsStore {
    static let persistentKey =
        "src.vs.platform.reactivestorage.browser.reactiveStorageServiceImpl.persistentStorage.applicationUser"
    static let secretKey = "secret://cursorAuth/openAIKey"
    static let legacyKey = "cursorAuth/openAIKey"

    static func databaseURL() -> URL {
        AppPaths.homeDirectory
            .appendingPathComponent(
                "Library/Application Support/Cursor/User/globalStorage/state.vscdb"
            )
    }

    static func applyRelay(baseURL: String, model: String, apiKey: String) throws {
        if AppPaths.homeDirectory.path == FileManager.default.homeDirectoryForCurrentUser.path,
           CursorApp.isRunning() {
            throw L10n.shared.error("err.quit.cursor")
        }
        let db = databaseURL()
        try FileManager.default.createDirectory(
            at: db.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        if FileManager.default.fileExists(atPath: db.path) {
            let backup = db.deletingLastPathComponent()
                .appendingPathComponent("state.vscdb.erised.bak")
            try? FileManager.default.removeItem(at: backup)
            try FileManager.default.copyItem(at: db, to: backup)
        }
        var handle: OpaquePointer?
        guard sqlite3_open(db.path, &handle) == SQLITE_OK, let dbHandle = handle else {
            throw UserFacingError(message: "无法打开 Cursor 配置数据库。")
        }
        defer { sqlite3_close(dbHandle) }
        try exec(dbHandle, "CREATE TABLE IF NOT EXISTS ItemTable (key TEXT UNIQUE ON CONFLICT REPLACE, value BLOB)")
        var root = try loadJSON(dbHandle, key: persistentKey) ?? [:]
        root["openAIBaseUrl"] = baseURL
        root["useOpenAIKey"] = true
        var aiSettings = root["aiSettings"] as? [String: Any] ?? [:]
        aiSettings["openAIModel"] = model
        root["aiSettings"] = aiSettings
        let payload = try JSONSerialization.data(
            withJSONObject: root,
            options: [.sortedKeys, .withoutEscapingSlashes]
        )
        try upsert(dbHandle, key: persistentKey, value: payload)
        let keyData = Data(apiKey.utf8)
        try upsert(dbHandle, key: secretKey, value: keyData)
        try upsert(dbHandle, key: legacyKey, value: keyData)
        try upsert(dbHandle, key: "cursor/settingsDismissedOpenAIKeyWarning", value: Data("true".utf8))
    }

    private static func loadJSON(_ db: OpaquePointer, key: String) throws -> [String: Any]? {
        guard let data = try select(db, key: key),
              let object = try JSONSerialization.jsonObject(with: data) as? [String: Any]
        else {
            return nil
        }
        return object
    }

    private static func select(_ db: OpaquePointer, key: String) throws -> Data? {
        var statement: OpaquePointer?
        defer { sqlite3_finalize(statement) }
        guard sqlite3_prepare_v2(db, "SELECT value FROM ItemTable WHERE key = ?", -1, &statement, nil) == SQLITE_OK else {
            throw UserFacingError(message: "Cursor 配置读取失败。")
        }
        sqlite3_bind_text(statement, 1, key, -1, kSqliteTransient)
        guard sqlite3_step(statement) == SQLITE_ROW else { return nil }
        if let bytes = sqlite3_column_blob(statement, 0) {
            return Data(bytes: bytes, count: Int(sqlite3_column_bytes(statement, 0)))
        }
        if let text = sqlite3_column_text(statement, 0) {
            return Data(String(cString: text).utf8)
        }
        return nil
    }

    private static func upsert(_ db: OpaquePointer, key: String, value: Data) throws {
        var statement: OpaquePointer?
        defer { sqlite3_finalize(statement) }
        let sql = "INSERT INTO ItemTable(key, value) VALUES(?, ?) ON CONFLICT(key) DO UPDATE SET value = excluded.value"
        guard sqlite3_prepare_v2(db, sql, -1, &statement, nil) == SQLITE_OK else {
            throw UserFacingError(message: "Cursor 配置写入失败。")
        }
        sqlite3_bind_text(statement, 1, key, -1, kSqliteTransient)
        value.withUnsafeBytes { raw in
            _ = sqlite3_bind_blob(statement, 2, raw.baseAddress, Int32(value.count), kSqliteTransient)
        }
        guard sqlite3_step(statement) == SQLITE_DONE else {
            throw UserFacingError(message: "Cursor 配置没有写完。")
        }
    }

    private static func exec(_ db: OpaquePointer, _ sql: String) throws {
        var error: UnsafeMutablePointer<CChar>?
        let status = sqlite3_exec(db, sql, nil, nil, &error)
        if let error {
            sqlite3_free(error)
        }
        if status != SQLITE_OK {
            throw UserFacingError(message: "Cursor 配置数据库初始化失败。")
        }
    }
}
