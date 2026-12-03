import AppKit
import Foundation

enum ShortcutService {
    static func create(request: InstallRequest, tools: InstalledTools) throws {
        try FileManager.default.createDirectory(at: AppPaths.desktopDirectory, withIntermediateDirectories: true)
        if let launcher = Bundle.main.bundleURL as URL?, launcher.pathExtension == "app" {
            try writeAlias(named: ErisedConnection.productName, targeting: launcher)
        }
        if request.installChatGPT, let location = ChatGPTApp.detect().location {
            try writeAlias(named: "ChatGPT", targeting: location)
        }
        if request.installClaudeCode, let claude = tools.claudePath ?? ClaudeCode.detectPath() {
            try writeClaudeCommand(at: claude)
        }
        if request.installClaudeDesktop, let location = ClaudeDesktopApp.detect().location {
            try writeAlias(named: "Claude", targeting: location)
        }
        if request.installCursor, let location = CursorApp.detect().location {
            try writeAlias(named: "Cursor", targeting: location)
        }
        if request.installGemini {
            try writeGeminiCommand()
        }
        if request.installCline, let location = CursorApp.detect().location {
            try writeAlias(named: "Cline", targeting: location)
        }
        if request.installOpenCode {
            try writeCLICommand(named: "OpenCode", executable: OpenCodeApp.detectPath() ?? "opencode")
        }
        if request.installT3 {
            if let location = T3CodeApp.detect().location {
                try writeAlias(named: "T3 Code", targeting: location)
            } else {
                try writeCLICommand(named: "T3 Code", executable: T3CodeApp.detectCLI() ?? "t3")
            }
        }
        if request.installKilo, let location = CursorApp.detect().location {
            try writeAlias(named: "Kilo Code", targeting: location)
        }
    }

    static func removeLauncherShortcuts() {
        let desktop = AppPaths.desktopDirectory
        for name in [
            ErisedConnection.productName,
            ErisedConnection.appBundleName,
            "\(ErisedConnection.productName).command",
            "Erised AI Launcher",
            "Erised AI Launcher.app",
            "Erised AI Launcher.command"
        ] {
            let url = desktop.appendingPathComponent(name)
            try? FileManager.default.removeItem(at: url)
        }
    }

    private static func writeAlias(named name: String, targeting: URL) throws {
        let link = AppPaths.desktopDirectory.appendingPathComponent(name)
        if FileManager.default.fileExists(atPath: link.path) {
            try FileManager.default.removeItem(at: link)
        }
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: targeting)
    }

    private static func writeClaudeCommand(at claudePath: String) throws {
        let command = AppPaths.desktopDirectory.appendingPathComponent("Claude Code.command")
        let script = """
        #!/bin/bash
        export PATH="$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH"
        cd "$HOME"
        exec "\(claudePath)"
        """
        try script.write(to: command, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: command.path)
    }

    private static func writeGeminiCommand() throws {
        try writeCLICommand(named: "Gemini CLI", executable: GeminiCLI.wrapperURL().path)
    }

    private static func writeCLICommand(named name: String, executable: String) throws {
        let command = AppPaths.desktopDirectory.appendingPathComponent("\(name).command")
        let script = """
        #!/bin/bash
        export PATH="$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH"
        cd "$HOME"
        if [ -x "\(executable)" ]; then
          exec "\(executable)"
        fi
        exec \(executable)
        """
        try script.write(to: command, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: command.path)
    }
}
