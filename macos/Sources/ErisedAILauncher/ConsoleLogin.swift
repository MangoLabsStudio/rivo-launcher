import AppKit
import Foundation

enum SiteLoginBrowser {
    static func signInURL() -> URL {
        var comps = URLComponents(url: ErisedConnection.signInURL, resolvingAgainstBaseURL: false)!
        var items = (comps.queryItems ?? []).filter { $0.name != "from" && $0.name != "t" }
        items.append(URLQueryItem(name: "from", value: "launcher"))
        items.append(URLQueryItem(name: "t", value: UUID().uuidString))
        comps.queryItems = items
        return comps.url ?? ErisedConnection.signInURL
    }

    @discardableResult
    static func open() -> Bool {
        NSWorkspace.shared.open(signInURL())
    }
}
