import Foundation

enum ConsoleMint {
    static let storageKey = "rqy_local_session"
    static let tokenName = "Rivo Launcher"
    static let sessionCookieName = "xr_session"
    static let csrfCookieName = "xr_csrf"

    struct ListedToken {
        var id: Int
        var name: String
        var status: Int
    }

    enum Action: Equatable {
        case reuse(id: Int)
        case create
    }

    static func asSecret(_ raw: String) -> String {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.isEmpty { return "" }
        return trimmed.lowercased().hasPrefix("sk-") ? trimmed : "sk-" + trimmed
    }

    static func isSessionToken(_ value: String) -> Bool {
        let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
        guard trimmed.count >= 16,
              trimmed.rangeOfCharacter(from: CharacterSet(charactersIn: "\r\n\"\0")) == nil
        else { return false }
        return !trimmed.lowercased().hasPrefix("sk-")
    }

    static func isSignedInMarker(_ value: String) -> Bool {
        value.trimmingCharacters(in: .whitespacesAndNewlines) == "1"
    }

    static func isAuthedPath(_ url: URL?) -> Bool {
        guard let url, let host = url.host?.lowercased() else { return false }
        guard isRivoSiteHost(host) else { return false }
        let path = url.path.lowercased()
        let prefixes = [
            "/overview", "/api-keys", "/logs", "/playground",
            "/billing", "/analytics", "/settings"
        ]
        return prefixes.contains { path == $0 || path.hasPrefix($0 + "/") }
    }

    static func isRivoSiteHost(_ host: String) -> Bool {
        let lowered = host.lowercased()
        return lowered == "rivoapi.ai" || lowered == "www.rivoapi.ai"
    }

    static func rivoCookies(from cookies: [HTTPCookie]) -> [HTTPCookie] {
        cookies.filter { isRivoCookieDomain($0.domain) }
    }

    static func hasSessionCookie(_ cookies: [HTTPCookie]) -> Bool {
        rivoCookies(from: cookies).contains {
            $0.name == sessionCookieName && !$0.value.isEmpty
        }
    }

    static func csrfToken(from cookies: [HTTPCookie]) -> String {
        rivoCookies(from: cookies).first { $0.name == csrfCookieName }?.value
            ?? ""
    }

    static func cookieHeader(from cookies: [HTTPCookie]) -> String {
        rivoCookies(from: cookies)
            .map { "\($0.name)=\($0.value)" }
            .joined(separator: "; ")
    }

    static func createBody() -> [String: Any] {
        [
            "name": tokenName,
            "remain_quota": 0,
            "unlimited_quota": true,
            "expired_time": -1,
            "group": "",
            "model_limits_enabled": false,
            "model_limits": "",
            "allow_ips": ""
        ]
    }

    static func decide(_ tokens: [ListedToken]) -> Action {
        if let existing = tokens.first(where: { $0.name == tokenName && $0.status == 1 && $0.id > 0 }) {
            return .reuse(id: existing.id)
        }
        return .create
    }

    static func parseList(_ data: Data) throws -> [ListedToken] {
        let root = try jsonObject(data)
        try requireSuccess(root, fallback: "无法读取密钥列表。")
        return items(of: root["data"]).compactMap { item in
            guard let row = item as? [String: Any] else { return nil }
            let id = intValue(row["id"])
            let name = stringValue(row["name"])
            let status = intValue(row["status"])
            guard id > 0, !name.isEmpty else { return nil }
            return ListedToken(id: id, name: name, status: status)
        }
    }

    static func parseCreated(_ data: Data) throws -> (id: Int, secret: String) {
        let root = try jsonObject(data)
        try requireSuccess(root, fallback: "创建密钥失败。")
        let payload = root["data"] as? [String: Any] ?? [:]
        let id = intValue(payload["id"])
        let secret = asSecret(stringValue(payload["key"]))
        if id <= 0 && secret.isEmpty {
            throw UserFacingError(message: "创建密钥失败。")
        }
        return (id, secret)
    }

    static func parseReveal(_ data: Data) throws -> String {
        let root = try jsonObject(data)
        try requireSuccess(root, fallback: "无法读取完整密钥。")
        let payload = root["data"] as? [String: Any] ?? [:]
        let secret = asSecret(stringValue(payload["key"]))
        guard ErisedRelayAPI.isPlausibleRelayKey(secret) else {
            throw UserFacingError(message: "无法读取完整密钥。")
        }
        return secret
    }

    static func parseAccessToken(_ data: Data) throws -> String {
        let root = try jsonObject(data)
        let payload = root["data"] as? [String: Any] ?? [:]
        let token = stringValue(payload["access_token"])
        guard isSessionToken(token) else {
            throw UserFacingError(message: "登录已过期，请重新登录。")
        }
        return token
    }

    static func mint(cookies: [HTTPCookie]) throws -> String {
        guard hasSessionCookie(cookies) else {
            throw UserFacingError(message: "登录已过期，请重新登录。")
        }
        let header = cookieHeader(from: cookies)
        let csrf = csrfToken(from: cookies)
        guard !header.isEmpty else {
            throw UserFacingError(message: "登录已过期，请重新登录。")
        }
        let tokens = try listTokens(cookieHeader: header, csrf: csrf)
        switch decide(tokens) {
        case .reuse(let id):
            if let secret = try? reveal(id: id, cookieHeader: header, csrf: csrf) {
                return secret
            }
            return try create(cookieHeader: header, csrf: csrf)
        case .create:
            return try create(cookieHeader: header, csrf: csrf)
        }
    }

    private static func listTokens(cookieHeader: String, csrf: String) throws -> [ListedToken] {
        let data = try request(
            method: "GET",
            path: "/api/stripe/tokens",
            cookieHeader: cookieHeader,
            csrf: csrf
        )
        return try parseList(data)
    }

    private static func create(cookieHeader: String, csrf: String) throws -> String {
        let body = try JSONSerialization.data(withJSONObject: createBody(), options: [])
        let data = try request(
            method: "POST",
            path: "/api/stripe/tokens",
            cookieHeader: cookieHeader,
            csrf: csrf,
            body: body
        )
        let created = try parseCreated(data)
        if ErisedRelayAPI.isPlausibleRelayKey(created.secret) {
            return created.secret
        }
        guard created.id > 0 else {
            throw UserFacingError(message: "创建密钥失败。")
        }
        return try reveal(id: created.id, cookieHeader: cookieHeader, csrf: csrf)
    }

    private static func reveal(id: Int, cookieHeader: String, csrf: String) throws -> String {
        let data = try request(
            method: "POST",
            path: "/api/stripe/tokens/\(id)/key",
            cookieHeader: cookieHeader,
            csrf: csrf,
            body: Data("{}".utf8)
        )
        return try parseReveal(data)
    }

    private static func request(
        method: String,
        path: String,
        cookieHeader: String,
        csrf: String,
        body: Data? = nil
    ) throws -> Data {
        guard let url = URL(string: ErisedConnection.siteOrigin + path) else {
            throw UserFacingError(message: "中转站地址无效。")
        }
        var request = URLRequest(url: url, timeoutInterval: 25)
        request.httpMethod = method
        request.setValue(cookieHeader, forHTTPHeaderField: "Cookie")
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.setValue(ErisedRelayAPI.productUserAgent, forHTTPHeaderField: "User-Agent")
        request.setValue(ErisedConnection.siteOrigin, forHTTPHeaderField: "Origin")
        request.setValue(ErisedConnection.consoleURL.absoluteString, forHTTPHeaderField: "Referer")
        if method != "GET", !csrf.isEmpty {
            request.setValue(csrf, forHTTPHeaderField: "X-CSRF-Token")
        }
        request.httpBody = body

        let semaphore = DispatchSemaphore(value: 0)
        var capturedData: Data?
        var capturedResponse: URLResponse?
        var capturedError: Error?
        ephemeralSession.dataTask(with: request) { data, response, error in
            capturedData = data
            capturedResponse = response
            capturedError = error
            semaphore.signal()
        }.resume()
        if semaphore.wait(timeout: .now() + 30) == .timedOut {
            throw UserFacingError(message: "连接 Rivo 控制台超时，请检查网络后重试。")
        }
        if capturedError != nil {
            throw UserFacingError(message: "无法连接 Rivo 控制台，请检查网络后重试。")
        }
        guard let http = capturedResponse as? HTTPURLResponse, let capturedData else {
            throw UserFacingError(message: "Rivo 控制台暂时无法创建密钥，请稍后重试。")
        }
        if http.statusCode == 401 || http.statusCode == 403 {
            throw UserFacingError(message: "登录已过期，请重新登录。")
        }
        if http.statusCode == 429 {
            throw UserFacingError(message: "Rivo 接口请求太频繁，请稍后再试。")
        }
        guard (200...299).contains(http.statusCode) else {
            throw UserFacingError(message: "Rivo 控制台暂时无法创建密钥，请稍后重试。")
        }
        return capturedData
    }

    private static let ephemeralSession: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieAcceptPolicy = .never
        config.httpShouldSetCookies = false
        return URLSession(configuration: config)
    }()

    private static func isRivoCookieDomain(_ domain: String) -> Bool {
        let host = domain.lowercased().trimmingCharacters(in: CharacterSet(charactersIn: "."))
        return host == "rivoapi.ai" || host.hasSuffix(".rivoapi.ai")
    }

    private static func jsonObject(_ data: Data) throws -> [String: Any] {
        guard let root = try JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw UserFacingError(message: "控制台返回无法解析。")
        }
        return root
    }

    private static func requireSuccess(_ root: [String: Any], fallback: String) throws {
        if let success = root["success"] as? Bool, success == false {
            let message = stringValue(root["message"])
            throw UserFacingError(message: message.isEmpty ? fallback : message)
        }
    }

    private static func items(of data: Any?) -> [Any] {
        if let items = data as? [Any] { return items }
        if let object = data as? [String: Any], let items = object["items"] as? [Any] {
            return items
        }
        return []
    }

    private static func stringValue(_ value: Any?) -> String {
        if let text = value as? String { return text.trimmingCharacters(in: .whitespacesAndNewlines) }
        if let number = value as? NSNumber { return number.stringValue }
        return ""
    }

    private static func intValue(_ value: Any?) -> Int {
        if let number = value as? Int { return number }
        if let number = value as? NSNumber { return number.intValue }
        if let text = value as? String, let parsed = Int(text) { return parsed }
        return 0
    }
}

enum LauncherAuthURL {
    static func parse(_ url: URL) -> (key: String, origin: String)? {
        let scheme = url.scheme?.lowercased() ?? ""
        guard scheme == ErisedConnection.launcherScheme || scheme == ErisedConnection.legacyLauncherScheme else { return nil }
        let items = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems ?? []
        let incomingKey = items.first(where: { $0.name == "key" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        let incomingOrigin = items.first(where: { $0.name == "origin" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        guard ErisedRelayAPI.isPlausibleRelayKey(incomingKey) else { return nil }
        return (incomingKey, incomingOrigin)
    }
}
