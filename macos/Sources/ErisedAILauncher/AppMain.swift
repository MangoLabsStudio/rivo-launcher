import AppKit
import SwiftUI

@main
enum Entrypoint {
    static func main() {
        let args = Array(CommandLine.arguments.dropFirst())
        if SelfTest.tryRun(args) {
            Darwin.exit(SelfTest.exitCode)
        }
        if args.contains("--uninstall-silent") {
            do {
                try UninstallService.perform()
                Darwin.exit(0)
            } catch {
                FileHandle.standardError.write(Data((error.localizedDescription + "\n").utf8))
                Darwin.exit(1)
            }
        }
        ErisedAILauncherApp.main()
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls {
            NotificationCenter.default.post(name: .erisedLauncherAuth, object: url)
        }
    }
}

extension Notification.Name {
    static let erisedLauncherAuth = Notification.Name("ai.erised.launcher.auth")
}

struct ErisedAILauncherApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate

    init() {
        NSWindow.allowsAutomaticWindowTabbing = false
    }

    var body: some Scene {
        WindowGroup {
            RootView()
        }
        .windowStyle(.hiddenTitleBar)
        .windowResizability(.contentMinSize)
        .defaultSize(width: 820, height: 860)
        .commands {
            CommandGroup(replacing: .newItem) {}
        }
    }
}
