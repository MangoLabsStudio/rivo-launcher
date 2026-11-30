import Foundation

struct ResidueFinding: Equatable {
    var id: String
    var client: String
    var overrides: Bool
    var detail: String
}

enum ResidueScanner {
    static func scan(_ request: InstallRequest) -> [ResidueFinding] {
        var findings: [ResidueFinding] = []
        let home = AppPaths.homeDirectory
        let fm = FileManager.default

        if request.installChatGPT {
            let codexHome = AuthMigration.resolvedCodexHome()
            let auth = codexHome.appendingPathComponent("auth.json")
            if fm.fileExists(atPath: auth.path) {
                findings.append(ResidueFinding(id: "codex.auth", client: "codex", overrides: true, detail: "Codex 旧登录缓存 auth.json"))
            }
            let config = codexHome.appendingPathComponent("config.toml")
            if fm.fileExists(atPath: config.path), let text = try? String(contentsOf: config, encoding: .utf8) {
                if text.contains("experimental_bearer_token") {
                    findings.append(ResidueFinding(id: "codex.bearer", client: "codex", overrides: true, detail: "config.toml 含 experimental_bearer_token"))
                }
                if text.contains("api.openai.com") {
                    findings.append(ResidueFinding(id: "codex.openai-url", client: "codex", overrides: true, detail: "config.toml 仍指向 api.openai.com"))
                }
            }
            let dotEnv = codexHome.appendingPathComponent(".env")
            if fm.fileExists(atPath: dotEnv.path), let text = try? String(contentsOf: dotEnv, encoding: .utf8),
               text.contains("OPENAI_API_KEY") || text.contains("OPENAI_BASE_URL") {
                findings.append(ResidueFinding(id: "codex.dotenv", client: "codex", overrides: true, detail: ".codex/.env 含 OpenAI 连接变量"))
            }
            let alt = home.appendingPathComponent(".codex-alt/auth.json")
            if fm.fileExists(atPath: alt.path) {
                findings.append(ResidueFinding(id: "codex.split-home", client: "codex", overrides: true, detail: "额外 CODEX_HOME 仍有 auth.json"))
            }
            appendProfileFindings(&findings, client: "codex", names: AuthMigration.codexEnvironmentNames)
            let vscode = home.appendingPathComponent("Library/Application Support/Code/User/settings.json")
            if fm.fileExists(atPath: vscode.path), let text = try? String(contentsOf: vscode, encoding: .utf8),
               text.contains("openai.apiBase") || text.contains("openai.apiKey") {
                findings.append(ResidueFinding(id: "codex.vscode", client: "codex", overrides: true, detail: "VS Code settings 含 OpenAI 覆盖"))
            }
        }

        if request.installClaudeCode {
            let claudeHome = AuthMigration.resolvedClaudeHome()
            if fm.fileExists(atPath: claudeHome.appendingPathComponent(".credentials.json").path) {
                findings.append(ResidueFinding(id: "claude.credentials", client: "claude", overrides: true, detail: "Claude Code 旧登录 .credentials.json"))
            }
            if fm.fileExists(atPath: home.appendingPathComponent(".claude.json").path) {
                findings.append(ResidueFinding(id: "claude.home-json", client: "claude", overrides: true, detail: "家目录遗留 .claude.json"))
            }
            if fm.fileExists(atPath: claudeHome.appendingPathComponent(".claude.json").path) {
                findings.append(ResidueFinding(id: "claude.nested-json", client: "claude", overrides: true, detail: "~/.claude/.claude.json 遗留登录"))
            }
            let settings = claudeHome.appendingPathComponent("settings.json")
            if fm.fileExists(atPath: settings.path), let text = try? String(contentsOf: settings, encoding: .utf8) {
                if text.contains("ANTHROPIC_API_KEY") || text.contains("ANTHROPIC_AUTH_TOKEN") {
                    findings.append(ResidueFinding(id: "claude.settings-key", client: "claude", overrides: true, detail: "settings.json env 含明文 Anthropic Key"))
                }
                if text.contains("api.anthropic.com") {
                    findings.append(ResidueFinding(id: "claude.official-url", client: "claude", overrides: true, detail: "settings.json 仍指向 api.anthropic.com"))
                }
                if text.contains("apiKeyHelper"), !text.contains("/bin/bash") {
                    findings.append(ResidueFinding(id: "claude.bare-helper", client: "claude", overrides: true, detail: "apiKeyHelper 不是 bash 命令"))
                }
            }
            let local = claudeHome.appendingPathComponent("settings.local.json")
            if fm.fileExists(atPath: local.path), let text = try? String(contentsOf: local, encoding: .utf8),
               text.contains("ANTHROPIC_API_KEY") || text.contains("ANTHROPIC_AUTH_TOKEN") {
                findings.append(ResidueFinding(id: "claude.local-key", client: "claude", overrides: true, detail: "settings.local.json 含明文 Anthropic Key"))
            }
            let alt = home.appendingPathComponent(".claude-alt/.credentials.json")
            if fm.fileExists(atPath: alt.path) {
                findings.append(ResidueFinding(id: "claude.split-home", client: "claude", overrides: true, detail: "额外 CLAUDE_CONFIG_DIR 仍有登录缓存"))
            }
            appendProfileFindings(&findings, client: "claude", names: AuthMigration.claudeEnvironmentNames)
        }

        if request.installClaudeDesktop {
            if let applied = ClaudeDesktopApp.appliedId(),
               applied != ClaudeDesktopApp.erisedProfileID {
                findings.append(ResidueFinding(
                    id: "desktop.applied-other",
                    client: "claude-desktop",
                    overrides: true,
                    detail: "Claude Desktop 当前启用的不是 Rivo 第三方推理配置"
                ))
            }
        }

        let cc = home.appendingPathComponent(".cc-switch")
        if fm.fileExists(atPath: cc.path) {
            findings.append(ResidueFinding(id: "shared.cc-switch", client: "shared", overrides: true, detail: "CC Switch 配置目录仍在，可能接管客户端"))
        }
        return findings
    }

    static func summary(_ request: InstallRequest) -> String {
        let findings = scan(request)
        if findings.isEmpty {
            return "残留扫描：未发现会覆盖新连接的旧登录文件。"
        }
        var lines = ["残留扫描："]
        for item in findings {
            lines.append("- \(item.detail)")
        }
        return lines.joined(separator: "\n")
    }

    static func overridingIds(_ request: InstallRequest) -> Set<String> {
        Set(scan(request).filter(\.overrides).map(\.id))
    }

    private static func appendProfileFindings(_ findings: inout [ResidueFinding], client: String, names: [String]) {
        let home = AppPaths.homeDirectory
        let profiles = ["zshrc", "zprofile", "bash_profile"].map { home.appendingPathComponent(".\($0)") }
        var seen = Set<String>()
        for profile in profiles {
            guard let text = try? String(contentsOf: profile, encoding: .utf8) else { continue }
            for name in names where AuthMigration.profileExports(name, in: text) && seen.insert(name).inserted {
                findings.append(ResidueFinding(
                    id: "\(client).profile.\(name)",
                    client: client,
                    overrides: true,
                    detail: "shell profile 导出 \(name)"
                ))
            }
        }
    }
}
