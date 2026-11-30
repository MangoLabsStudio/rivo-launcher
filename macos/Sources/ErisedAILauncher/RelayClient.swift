import Foundation

enum RelayClient {
    static func validate(apiKey: String, origin: String, model: String = "") throws -> [String] {
        guard ErisedRelayAPI.isPlausibleRelayKey(apiKey) else {
            throw UserFacingError(message: "API Key 不完整，请重新复制后再试。")
        }
        let trimmedModel = model.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmedModel.isEmpty,
           trimmedModel.count > 160 || trimmedModel.contains(where: { $0.isWhitespace || $0 == "\"" || $0 == "'" }) {
            throw UserFacingError(message: "Model Name 不能包含空格、引号或控制字符。")
        }

        let base = try ErisedRelayAPI.openAIBase(origin)
        guard let url = URL(string: base + "/models") else {
            throw UserFacingError(message: "中转站地址无效。")
        }
        var request = URLRequest(url: url, timeoutInterval: 25)
        request.setValue("Bearer \(apiKey.trimmingCharacters(in: .whitespacesAndNewlines))", forHTTPHeaderField: "Authorization")
        request.setValue(ErisedRelayAPI.productUserAgent, forHTTPHeaderField: "User-Agent")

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
        if semaphore.wait(timeout: .now() + 30) == .timedOut {
            throw UserFacingError(message: "连接 Rivo 超时，请检查网络后重试。")
        }
        if capturedError != nil {
            throw UserFacingError(message: "无法连接 Rivo，请检查网络或代理设置后重试。")
        }
        guard let http = capturedResponse as? HTTPURLResponse else {
            throw UserFacingError(message: "Rivo 暂时无法验证 Key，请稍后重试。")
        }
        if http.statusCode == 401 || http.statusCode == 403 {
            throw UserFacingError(message: "Rivo API Key 无效，或当前账号没有模型权限。")
        }
        if http.statusCode == 429 {
            throw UserFacingError(message: "Rivo 接口请求太频繁，请稍后再试。")
        }
        guard (200...299).contains(http.statusCode), let capturedData else {
            throw UserFacingError(message: "Rivo 暂时无法验证 Key，请稍后重试。")
        }

        let ids = parseModelIDs(capturedData)
        if ids.isEmpty {
            throw UserFacingError(message: "Key 有效，但当前账号没有可用模型。请检查分组、订阅和模型渠道。")
        }
        if !trimmedModel.isEmpty, !ids.contains(trimmedModel) {
            throw UserFacingError(message: "当前 Key 没有模型 \(trimmedModel) 的访问权限，请重新选择模型。")
        }
        return ids
    }

    private static func parseModelIDs(_ data: Data) -> [String] {
        guard
            let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
            let items = root["data"] as? [Any]
        else {
            return []
        }
        return items.compactMap { item in
            (item as? [String: Any])?["id"] as? String
        }.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
    }
}
