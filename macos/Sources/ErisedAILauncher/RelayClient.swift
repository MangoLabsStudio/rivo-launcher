import Foundation

enum RelayClient {
    static func validate(apiKey: String, origin: String, model: String = "") throws -> [String] {
        guard ErisedRelayAPI.isPlausibleRelayKey(apiKey) else {
            throw L10n.shared.error("err.incomplete")
        }
        let trimmedModel = model.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmedModel.isEmpty,
           trimmedModel.count > 160 || trimmedModel.contains(where: { $0.isWhitespace || $0 == "\"" || $0 == "'" }) {
            throw L10n.shared.error("err.model.chars")
        }

        let base = try ErisedRelayAPI.openAIBase(origin)
        guard let url = URL(string: base + "/models") else {
            throw L10n.shared.error("err.origin")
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
            throw L10n.shared.error("err.timeout")
        }
        if capturedError != nil {
            throw L10n.shared.error("err.connect")
        }
        guard let http = capturedResponse as? HTTPURLResponse else {
            throw L10n.shared.error("err.verify")
        }
        if http.statusCode == 401 || http.statusCode == 403 {
            throw L10n.shared.error("err.forbidden")
        }
        if http.statusCode == 429 {
            throw L10n.shared.error("err.busy")
        }
        guard (200...299).contains(http.statusCode), let capturedData else {
            throw L10n.shared.error("err.verify")
        }

        let ids = parseModelIDs(capturedData)
        if ids.isEmpty {
            throw L10n.shared.error("err.no.models")
        }
        if !trimmedModel.isEmpty, !ids.contains(trimmedModel) {
            throw L10n.shared.error("err.model.missing", trimmedModel)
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
