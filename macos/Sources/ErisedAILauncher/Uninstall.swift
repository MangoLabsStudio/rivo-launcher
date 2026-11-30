import AppKit
import Foundation

enum UninstallService {
    static func perform() throws {
        ShortcutService.removeLauncherShortcuts()
        try KeychainStore.deleteAll()
        if FileManager.default.fileExists(atPath: AppPaths.supportRoot.path) {
            try FileManager.default.removeItem(at: AppPaths.supportRoot)
        }
        let bundle = Bundle.main.bundleURL
        if bundle.pathExtension == "app",
           [ErisedConnection.appBundleName, "Erised AI Launcher.app"].contains(bundle.lastPathComponent) {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) {
                let task = Process()
                task.executableURL = URL(fileURLWithPath: "/bin/rm")
                task.arguments = ["-rf", bundle.path]
                try? task.run()
                NSApp.terminate(nil)
            }
        }
    }
}
