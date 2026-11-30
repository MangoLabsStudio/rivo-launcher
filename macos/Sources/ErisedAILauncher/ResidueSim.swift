import Foundation

enum ResidueSim {
    static let openaiKeyMarker = "sk-residuesim-openai"
    static let anthropicKeyMarker = "sk-ant-residuesim"
    static let bearerMarker = "sk-residuesim-bearer"
    static let sessionMarker = "keep-codex-session"
    static let historyMarker = "keep-claude-history"
    static let mcpName = "github"

    static func plantAll() throws {
        let home = AppPaths.homeDirectory
        let fm = FileManager.default
        let codex = home.appendingPathComponent(".codex")
        let claude = home.appendingPathComponent(".claude")
        let altCodex = home.appendingPathComponent(".codex-alt")
        let altClaude = home.appendingPathComponent(".claude-alt")
        for dir in [codex, claude, altCodex, altClaude,
                    codex.appendingPathComponent("sessions"),
                    codex.appendingPathComponent("skills"),
                    claude.appendingPathComponent("projects"),
                    home.appendingPathComponent(".cc-switch"),
                    home.appendingPathComponent("Library/Application Support/Code/User")] {
            try fm.createDirectory(at: dir, withIntermediateDirectories: true)
        }

        try write(codex.appendingPathComponent("auth.json"), """
        {"tokens":{"access_token":"eyJ-residuesim-openai","refresh_token":"rt-residuesim-openai"},"last_refresh":"2026-01-01T00:00:00Z"}
        """)
        try write(codex.appendingPathComponent("auth.json.bak.20260928"), "{\"tokens\":{\"access_token\":\"old\"}}")
        try write(codex.appendingPathComponent("config.toml"), """
        model = "gpt-5.4"
        model_provider = "openai"
        experimental_bearer_token = "\(bearerMarker)"

        [model_providers.openai]
        name = "ChatGPT"
        base_url = "https://api.openai.com/v1"
        wire_api = "responses"

        [mcp_servers.\(mcpName)]
        command = "npx"
        args = ["-y", "@modelcontextprotocol/server-github"]

        [history]
        persistence = true
        """)
        try write(codex.appendingPathComponent("openai.config.toml"), "model = \"gpt-4o\"\n")
        try write(codex.appendingPathComponent(".env"), """
        OPENAI_API_KEY=\(openaiKeyMarker)-dotenv
        OPENAI_BASE_URL=https://api.openai.com/v1
        """)
        try write(codex.appendingPathComponent("sessions/old.jsonl"), "{\"id\":\"\(sessionMarker)\"}\n")
        try write(codex.appendingPathComponent("history.jsonl"), "{\"id\":\"\(sessionMarker)-history\"}\n")
        try write(codex.appendingPathComponent("skills/keep-me.md"), "# keep skill\n")
        try write(codex.appendingPathComponent("AGENTS.md"), "# keep agents\n")
        try write(altCodex.appendingPathComponent("auth.json"), "{\"tokens\":{\"access_token\":\"alt-codex\"}}")
        try write(altCodex.appendingPathComponent("config.toml"), "model = \"gpt-4o\"\n")

        try write(claude.appendingPathComponent(".credentials.json"), """
        {"claudeAiOauth":{"accessToken":"\(anthropicKeyMarker)-oauth","refreshToken":"rt-claude"}}
        """)
        try write(claude.appendingPathComponent(".claude.json"), "{\"oauth\":true}")
        try write(home.appendingPathComponent(".claude.json"), "{\"oauth\":true,\"hasCompletedOnboarding\":true}")
        try write(claude.appendingPathComponent("settings.json"), """
        {
          "env": {
            "ANTHROPIC_API_KEY": "\(anthropicKeyMarker)-settings",
            "ANTHROPIC_BASE_URL": "https://api.anthropic.com",
            "ANTHROPIC_MODEL": "claude-opus-4-5"
          },
          "apiKeyHelper": "/tmp/erised-residue-hang.sh",
          "mcpServers": {
            "filesystem": { "command": "npx", "args": ["-y", "@modelcontextprotocol/server-filesystem"] }
          }
        }
        """)
        try write(claude.appendingPathComponent("settings.local.json"), """
        {
          "env": {
            "ANTHROPIC_AUTH_TOKEN": "\(anthropicKeyMarker)-local",
            "ANTHROPIC_BASE_URL": "https://api.anthropic.com"
          },
          "permissions": { "allow": ["Bash"] }
        }
        """)
        try write(claude.appendingPathComponent("history.jsonl"), "{\"id\":\"\(historyMarker)\"}\n")
        try write(claude.appendingPathComponent("projects/keep.txt"), "keep-project\n")
        try write(claude.appendingPathComponent("CLAUDE.md"), "# keep claude md\n")
        try write(altClaude.appendingPathComponent(".credentials.json"), "{\"claudeAiOauth\":{\"accessToken\":\"alt-claude\"}}")
        try write(altClaude.appendingPathComponent("settings.json"), "{\"env\":{\"ANTHROPIC_API_KEY\":\"alt\"}}")

        try write(home.appendingPathComponent(".cc-switch/settings.json"), """
        {"currentProvider":"openai-oauth","active":true}
        """)
        try write(home.appendingPathComponent(".cc-switch/live-state.json"), """
        {"codex":"chatgpt","claude":"anthropic-oauth"}
        """)

        let zsh = """
        # nvm
        export NVM_DIR="$HOME/.nvm"
        export OPENAI_API_KEY="\(openaiKeyMarker)-zshrc"
        export OPENAI_BASE_URL="https://api.openai.com/v1"
        export CODEX_HOME="$HOME/.codex-alt"
        export ANTHROPIC_AUTH_TOKEN="\(anthropicKeyMarker)-zshrc"
        export ANTHROPIC_API_KEY="\(anthropicKeyMarker)-api"
        export ANTHROPIC_BASE_URL="https://api.anthropic.com"
        export CLAUDE_CONFIG_DIR="$HOME/.claude-alt"
        export PATH="/usr/bin:$PATH"
        alias ll='ls -la'
        """
        try write(home.appendingPathComponent(".zshrc"), zsh)
        try write(home.appendingPathComponent(".zprofile"), """
        export OPENAI_API_KEY="\(openaiKeyMarker)-zprofile"
        export ANTHROPIC_API_KEY="\(anthropicKeyMarker)-zprofile"
        """)
        try write(home.appendingPathComponent(".bash_profile"), """
        export OPENAI_BASE_URL="https://openrouter.ai/api/v1"
        """)
        try write(
            home.appendingPathComponent("Library/Application Support/Code/User/settings.json"),
            """
            {
              "editor.fontSize": 13,
              "openai.apiBase": "https://api.openai.com/v1",
              "openai.apiKey": "\(openaiKeyMarker)-vscode"
            }
            """
        )
    }

    static func verifyCodexClean() throws {
        let home = AppPaths.homeDirectory
        let codex = home.appendingPathComponent(".codex")
        try absent(codex.appendingPathComponent("auth.json"), "codex auth.json")
        try absent(home.appendingPathComponent(".codex-alt/auth.json"), "split CODEX_HOME auth.json")
        let config = try String(contentsOf: codex.appendingPathComponent("config.toml"), encoding: .utf8)
        try contain(config, "base_url = \"\(ErisedRelayAPI.defaultOrigin)/v1\"", "codex erised url")
        try contain(config, "command = \"/bin/bash\"", "codex helper")
        try contain(config, "[mcp_servers.\(mcpName)]", "codex mcp kept")
        try missing(config, bearerMarker, "codex bearer gone")
        try missing(config, "api.openai.com", "codex openai url gone")
        try missing(config, openaiKeyMarker, "codex config has no sim key")
        try exist(codex.appendingPathComponent("sessions/old.jsonl"), "codex session")
        try exist(codex.appendingPathComponent("skills/keep-me.md"), "codex skill")
        try exist(codex.appendingPathComponent("AGENTS.md"), "codex agents md")
        let session = try String(contentsOf: codex.appendingPathComponent("sessions/old.jsonl"), encoding: .utf8)
        try contain(session, sessionMarker, "session marker")
        if let env = try? String(contentsOf: codex.appendingPathComponent(".env"), encoding: .utf8) {
            try missing(env, "OPENAI_API_KEY", "codex dotenv key")
            try missing(env, openaiKeyMarker, "codex dotenv marker")
        }
        let zsh = try String(contentsOf: home.appendingPathComponent(".zshrc"), encoding: .utf8)
        try missing(zsh, "export OPENAI_API_KEY=", "zsh openai key")
        try missing(zsh, "export OPENAI_BASE_URL=", "zsh openai url")
        try missing(zsh, "export CODEX_HOME=", "zsh CODEX_HOME")
        try contain(zsh, "NVM_DIR", "nvm kept")
        try contain(zsh, "alias ll=", "alias kept")
        try contain(zsh, "export ANTHROPIC_AUTH_TOKEN=", "claude env left for claude")
        let vscode = try String(contentsOf: home.appendingPathComponent("Library/Application Support/Code/User/settings.json"), encoding: .utf8)
        try contain(vscode, "editor.fontSize", "vscode other settings")
        try missing(vscode, "openai.apiBase", "vscode openai base")
        try missing(vscode, openaiKeyMarker, "vscode openai key")
    }

    static func verifyClaudeUntouched() throws {
        let home = AppPaths.homeDirectory
        try exist(home.appendingPathComponent(".claude/.credentials.json"), "claude credentials kept")
        try exist(home.appendingPathComponent(".claude.json"), "home .claude.json kept")
        try exist(home.appendingPathComponent(".claude/.claude.json"), "nested .claude.json kept")
        try exist(home.appendingPathComponent(".claude-alt/.credentials.json"), "claude split home kept")
        let settings = try String(contentsOf: home.appendingPathComponent(".claude/settings.json"), encoding: .utf8)
        try contain(settings, "api.anthropic.com", "claude official url kept")
        try contain(settings, anthropicKeyMarker, "claude settings key kept")
        try exist(home.appendingPathComponent(".claude/history.jsonl"), "claude history kept")
        try exist(home.appendingPathComponent(".claude/projects/keep.txt"), "claude project kept")
    }

    static func verifyClaudeClean() throws {
        let home = AppPaths.homeDirectory
        let claude = home.appendingPathComponent(".claude")
        try absent(claude.appendingPathComponent(".credentials.json"), "claude credentials")
        try absent(home.appendingPathComponent(".claude.json"), "home .claude.json")
        try absent(claude.appendingPathComponent(".claude.json"), "nested .claude.json")
        try absent(home.appendingPathComponent(".claude-alt/.credentials.json"), "split CLAUDE_CONFIG_DIR")
        let settings = try String(contentsOf: claude.appendingPathComponent("settings.json"), encoding: .utf8)
        try contain(settings, "ANTHROPIC_BASE_URL", "claude base env")
        try contain(settings, ErisedRelayAPI.defaultOrigin, "claude erised url")
        try contain(settings, "/bin/bash", "claude helper")
        try contain(settings, "mcpServers", "claude mcp kept")
        try contain(settings, "filesystem", "claude mcp name")
        try missing(settings, anthropicKeyMarker, "claude settings key gone")
        try missing(settings, "api.anthropic.com", "claude official url gone")
        try missing(settings, "/tmp/erised-residue-hang.sh", "bare helper gone")
        let local = try String(contentsOf: claude.appendingPathComponent("settings.local.json"), encoding: .utf8)
        try contain(local, "permissions", "claude local permissions")
        try missing(local, "ANTHROPIC_AUTH_TOKEN", "local token")
        try missing(local, anthropicKeyMarker, "local marker")
        let history = try String(contentsOf: claude.appendingPathComponent("history.jsonl"), encoding: .utf8)
        try contain(history, historyMarker, "history kept")
        try exist(claude.appendingPathComponent("projects/keep.txt"), "project kept")
        try exist(claude.appendingPathComponent("CLAUDE.md"), "claude md kept")
        let zsh = try String(contentsOf: home.appendingPathComponent(".zshrc"), encoding: .utf8)
        try missing(zsh, "export ANTHROPIC_AUTH_TOKEN=", "zsh anthropic token")
        try missing(zsh, "export ANTHROPIC_API_KEY=", "zsh anthropic key")
        try missing(zsh, "export ANTHROPIC_BASE_URL=", "zsh anthropic url")
        try missing(zsh, "export CLAUDE_CONFIG_DIR=", "zsh CLAUDE_CONFIG_DIR")
        try contain(zsh, "NVM_DIR", "nvm kept")
        try contain(zsh, "export OPENAI_API_KEY=", "codex env left for codex")
    }

    static func verifyCodexUntouched() throws {
        let home = AppPaths.homeDirectory
        try exist(home.appendingPathComponent(".codex/auth.json"), "codex auth kept")
        try exist(home.appendingPathComponent(".codex-alt/auth.json"), "codex split kept")
        let config = try String(contentsOf: home.appendingPathComponent(".codex/config.toml"), encoding: .utf8)
        try contain(config, "api.openai.com", "codex openai url kept")
        try contain(config, bearerMarker, "codex bearer kept")
        try exist(home.appendingPathComponent(".codex/sessions/old.jsonl"), "codex session kept")
        let zsh = try String(contentsOf: home.appendingPathComponent(".zshrc"), encoding: .utf8)
        try contain(zsh, "export OPENAI_API_KEY=", "zsh openai kept")
        try contain(zsh, "export CODEX_HOME=", "zsh CODEX_HOME kept")
    }

    static func verifySharedUntouched() throws {
        try exist(AppPaths.homeDirectory.appendingPathComponent(".cc-switch/live-state.json"), "cc-switch kept")
        try exist(AppPaths.homeDirectory.appendingPathComponent(".cc-switch/settings.json"), "cc-switch settings kept")
    }

    static func verifyBackupHas(_ session: AuthMigrationSession, suffix: String) throws {
        let data = try Data(contentsOf: session.manifestPath)
        let text = String(data: data, encoding: .utf8) ?? ""
        try missing(text, openaiKeyMarker, "manifest openai secret")
        try missing(text, anthropicKeyMarker, "manifest anthropic secret")
        try missing(text, bearerMarker, "manifest bearer secret")
        try contain(text, suffix, "manifest path \(suffix)")
        guard let root = try JSONSerialization.jsonObject(with: data) as? [String: Any],
              let files = root["files"] as? [[String: Any]]
        else {
            throw UserFacingError(message: "manifest parse")
        }
        let backed = files.contains { entry in
            (entry["existed"] as? Bool) == true
                && ((entry["path"] as? String) ?? "").hasSuffix(suffix)
        }
        if !backed {
            throw UserFacingError(message: "backup missing \(suffix)")
        }
    }

    private static func write(_ url: URL, _ text: String) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: url, atomically: true, encoding: .utf8)
    }

    private static func exist(_ url: URL, _ message: String) throws {
        if !FileManager.default.fileExists(atPath: url.path) {
            throw UserFacingError(message: "missing \(message)")
        }
    }

    private static func absent(_ url: URL, _ message: String) throws {
        if FileManager.default.fileExists(atPath: url.path) {
            throw UserFacingError(message: "still present \(message)")
        }
    }

    private static func contain(_ text: String, _ needle: String, _ message: String) throws {
        if !text.contains(needle) {
            throw UserFacingError(message: "missing \(message)")
        }
    }

    private static func missing(_ text: String, _ needle: String, _ message: String) throws {
        if text.contains(needle) {
            throw UserFacingError(message: "leaked \(message)")
        }
    }
}
