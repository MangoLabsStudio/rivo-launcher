import AppKit
import Foundation

enum GeminiCLI {
    static let installPage = URL(string: "https://github.com/google-gemini/gemini-cli")!
    static let wrapperMarker = "rivo-launcher-gemini-wrapper"

    static func detectPath() -> String? {
        detectRealPath()
    }

    static func detectRealPath() -> String? {
        RelayConfigIO.detectExecutable(
            ["gemini"],
            extraPaths: [
                AppPaths.homeDirectory.appendingPathComponent(".local/lib/node_modules/@google/gemini-cli/bundle/gemini.js").path,
                AppPaths.homeDirectory.appendingPathComponent(".local/bin/gemini").path,
                AppPaths.homeDirectory.appendingPathComponent(".npm-global/bin/gemini").path
            ]
        )
    }

    static func wrapperURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".local/bin/gemini-rivo")
    }

    static func legacyWrapperURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".local/bin/gemini-erised")
    }

    static func settingsURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".gemini/settings.json")
    }

    static func envFileURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".gemini/.env")
    }

    static func qwenSettingsURL() -> URL {
        AppPaths.homeDirectory.appendingPathComponent(".qwen/settings.json")
    }

    static func applyRelay(
        openAIBaseURL: String,
        geminiBaseURL: String,
        model: String,
        helperPath: URL
    ) throws {
        try writeGeminiSettings(
            openAIBaseURL: openAIBaseURL,
            geminiBaseURL: geminiBaseURL,
            model: model
        )
        try writeDotEnv(
            openAIBaseURL: openAIBaseURL,
            geminiBaseURL: geminiBaseURL,
            model: model,
            helperPath: helperPath
        )
        try writeQwenSettings(openAIBaseURL: openAIBaseURL, model: model)
        try writeWrapper(
            openAIBaseURL: openAIBaseURL,
            geminiBaseURL: geminiBaseURL,
            model: model,
            helperPath: helperPath
        )
    }

    /// Re-apply relay files from the last saved connection so Launch never opens a bare `gemini`.
    static func ensureRelay() throws {
        let helper = AppPaths.clientHelper
        guard FileManager.default.fileExists(atPath: helper.path) else {
            throw L10n.shared.error("err.gemini.launch")
        }
        let profile = ConnectionProfileStore.load()
        let origin = try ErisedRelayAPI.normalizeOrigin(
            profile?.relayBaseUrl ?? ErisedRelayAPI.defaultOrigin
        )
        let trimmedModel = profile?.relayModel.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        let model = trimmedModel.isEmpty ? ErisedRelayAPI.defaultClientModel : trimmedModel
        try applyRelay(
            openAIBaseURL: try ErisedRelayAPI.openAIBase(origin),
            geminiBaseURL: origin,
            model: model,
            helperPath: helper
        )
    }

    /// Back-compat for older tests that pass a single OpenAI `/v1` URL.
    static func applyRelay(baseURL: String, model: String, helperPath: URL) throws {
        let geminiBase = baseURL.lowercased().hasSuffix("/v1")
            ? String(baseURL.dropLast(3))
            : baseURL
        try applyRelay(
            openAIBaseURL: baseURL,
            geminiBaseURL: geminiBase,
            model: model,
            helperPath: helperPath
        )
    }

    private static func writeGeminiSettings(
        openAIBaseURL: String,
        geminiBaseURL: String,
        model: String
    ) throws {
        let settingsPath = settingsURL()
        var root = try RelayConfigIO.loadJSON(at: settingsPath)
        if FileManager.default.fileExists(atPath: settingsPath.path) {
            try RelayConfigIO.backup(settingsPath, name: "settings.erised.bak.json")
        }
        var security = root["security"] as? [String: Any] ?? [:]
        var auth = security["auth"] as? [String: Any] ?? [:]
        auth["selectedType"] = "gemini-api-key"
        auth["enforcedType"] = "gemini-api-key"
        security["auth"] = auth
        root["security"] = security
        root["selectedAuthType"] = "gemini-api-key"
        var modelRoot = root["model"] as? [String: Any] ?? [:]
        modelRoot["name"] = model
        root["model"] = modelRoot
        var env = root["env"] as? [String: Any] ?? [:]
        env["GOOGLE_GEMINI_BASE_URL"] = geminiBaseURL
        env["OPENAI_BASE_URL"] = openAIBaseURL
        env["OPENAI_MODEL"] = model
        env["OPENAI_COMPATIBLE_ENDPOINT"] = geminiBaseURL
        env.removeValue(forKey: "OPENAI_API_KEY")
        env.removeValue(forKey: "OPENAI_COMPATIBLE_API_KEY")
        env.removeValue(forKey: "GEMINI_API_KEY")
        env.removeValue(forKey: "GOOGLE_API_KEY")
        root["env"] = env
        try RelayConfigIO.writeJSON(root, to: settingsPath, backupName: nil)
    }

    private static func writeDotEnv(
        openAIBaseURL: String,
        geminiBaseURL: String,
        model: String,
        helperPath: URL
    ) throws {
        var pairs: [(String, String)] = [
            ("GOOGLE_GEMINI_BASE_URL", geminiBaseURL),
            ("GEMINI_DEFAULT_AUTH_TYPE", "gemini-api-key"),
            ("OPENAI_BASE_URL", openAIBaseURL),
            ("OPENAI_MODEL", model),
            ("OPENAI_COMPATIBLE_ENDPOINT", geminiBaseURL),
            ("OPENAI_COMPATIBLE_MODEL", model)
        ]
        if let key = readHelperKey(helperPath) {
            pairs.insert(("GEMINI_API_KEY", key), at: 0)
            pairs.insert(("GOOGLE_API_KEY", key), at: 1)
            pairs.append(("OPENAI_API_KEY", key))
            pairs.append(("OPENAI_COMPATIBLE_API_KEY", key))
        }
        let managed = Set(pairs.map { $0.0 })
        var output: [String] = [
            "# Written by Rivo Launcher. Official Gemini CLI reads this file on startup."
        ]
        if FileManager.default.fileExists(atPath: envFileURL().path),
           let existing = try? String(contentsOf: envFileURL(), encoding: .utf8) {
            for line in existing.split(separator: "\n", omittingEmptySubsequences: false).map(String.init) {
                let trimmed = line.trimmingCharacters(in: .whitespaces)
                if trimmed.isEmpty || trimmed.hasPrefix("#") { continue }
                let name = String(line.split(separator: "=", maxSplits: 1).first ?? "")
                if managed.contains(name) { continue }
                output.append(line)
            }
        }
        for (name, value) in pairs {
            output.append("\(name)=\(dotenvEscape(value))")
        }
        try RelayConfigIO.writeText(
            output.joined(separator: "\n") + "\n",
            to: envFileURL(),
            backupName: nil,
            posix: 0o600
        )
    }

    private static func readHelperKey(_ helperPath: URL) -> String? {
        guard FileManager.default.fileExists(atPath: helperPath.path) else { return nil }
        guard let result = try? ProcessRunner.run(
            executable: "/bin/bash",
            arguments: [helperPath.path],
            timeout: 5
        ), result.exitCode == 0 else {
            return nil
        }
        let key = result.standardOutput
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .split(separator: "\n", omittingEmptySubsequences: true)
            .first
            .map(String.init) ?? ""
        return key.isEmpty ? nil : key
    }

    private static func dotenvEscape(_ value: String) -> String {
        let escaped = value
            .replacingOccurrences(of: "\\", with: "\\\\")
            .replacingOccurrences(of: "\"", with: "\\\"")
            .replacingOccurrences(of: "$", with: "\\$")
            .replacingOccurrences(of: "`", with: "\\`")
        return "\"\(escaped)\""
    }

    private static func writeQwenSettings(openAIBaseURL: String, model: String) throws {
        let settingsPath = qwenSettingsURL()
        var root = (try? RelayConfigIO.loadJSON(at: settingsPath)) ?? [:]
        var env = root["env"] as? [String: Any] ?? [:]
        env["OPENAI_BASE_URL"] = openAIBaseURL
        env["OPENAI_MODEL"] = model
        env.removeValue(forKey: "OPENAI_API_KEY")
        root["env"] = env
        try RelayConfigIO.writeJSON(root, to: settingsPath, backupName: "settings.erised.bak.json")
    }

    static func writeWrapper(
        openAIBaseURL: String,
        geminiBaseURL: String,
        model: String,
        helperPath: URL
    ) throws {
        let preferred = detectRealPath() ?? ""
        let script = """
        #!/bin/bash
        # \(wrapperMarker)
        set -euo pipefail
        export GEMINI_API_KEY="$(/bin/bash \"\(helperPath.path)\")"
        if [ -z "${GEMINI_API_KEY}" ]; then
          echo "Rivo API key is missing. Connect Gemini CLI in Rivo Launcher first."
          exit 1
        fi
        export GOOGLE_API_KEY="$GEMINI_API_KEY"
        export GOOGLE_GEMINI_BASE_URL="\(geminiBaseURL)"
        export GEMINI_DEFAULT_AUTH_TYPE="gemini-api-key"
        export OPENAI_API_KEY="$GEMINI_API_KEY"
        export OPENAI_BASE_URL="\(openAIBaseURL)"
        export OPENAI_MODEL="\(model)"
        export OPENAI_COMPATIBLE_ENDPOINT="\(geminiBaseURL)"
        export OPENAI_COMPATIBLE_API_KEY="$GEMINI_API_KEY"
        export OPENAI_COMPATIBLE_MODEL="\(model)"
        export PATH="$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH"
        is_wrapper() {
          local path="$1"
          case "$(basename "$path")" in
            gemini-rivo|gemini-erised) return 0 ;;
          esac
          if head -c 512 "$path" 2>/dev/null | grep -q "\(wrapperMarker)"; then
            return 0
          fi
          return 1
        }
        REAL="\(preferred)"
        if [ -n "$REAL" ] && { [ -x "$REAL" ] || [ -f "$REAL" ]; } && ! is_wrapper "$REAL"; then
          :
        else
          REAL=""
          for cand in \\
            "$HOME/.local/lib/node_modules/@google/gemini-cli/bundle/gemini.js" \\
            "$HOME/.local/bin/gemini" \\
            "$HOME/.npm-global/bin/gemini" \\
            "/opt/homebrew/bin/gemini" \\
            "/usr/local/bin/gemini"
          do
            if { [ -x "$cand" ] || [ -f "$cand" ]; } && ! is_wrapper "$cand"; then
              REAL="$cand"
              break
            fi
          done
          if [ -z "$REAL" ]; then
            found="$(command -v gemini 2>/dev/null || true)"
            if [ -n "$found" ] && ! is_wrapper "$found"; then
              REAL="$found"
            fi
          fi
        fi
        if [ -z "$REAL" ]; then
          echo "Gemini CLI is not installed."
          exit 1
        fi
        if [ -x "$REAL" ]; then
          exec "$REAL" "$@"
        fi
        if command -v node >/dev/null 2>&1; then
          exec node "$REAL" "$@"
        fi
        exec "$REAL" "$@"
        """
        try RelayConfigIO.writeText(script, to: wrapperURL(), backupName: nil, posix: 0o700)
        try RelayConfigIO.writeText(script, to: legacyWrapperURL(), backupName: nil, posix: 0o700)
    }

    static func open() {
        do {
            try ensureRelay()
        } catch {
            if !FileManager.default.isExecutableFile(atPath: wrapperURL().path) {
                let message = error.localizedDescription
                    .replacingOccurrences(of: "\\", with: "\\\\")
                    .replacingOccurrences(of: "\"", with: "\\\"")
                RelayConfigIO.openInTerminal(command: "echo \"\(message)\"; read")
                return
            }
        }
        let wrapper = wrapperURL().path
        guard FileManager.default.isExecutableFile(atPath: wrapper) else {
            let message = L10n.shared.t("err.gemini.launch")
                .replacingOccurrences(of: "\\", with: "\\\\")
                .replacingOccurrences(of: "\"", with: "\\\"")
            RelayConfigIO.openInTerminal(command: "echo \"\(message)\"; read")
            return
        }
        RelayConfigIO.openInTerminal(
            command: "export PATH=\"$HOME/.local/bin:/opt/homebrew/bin:/usr/local/bin:$PATH\"; cd \"$HOME\"; exec \"\(wrapper)\""
        )
    }

    static func installOrUpdate(log: @escaping (String) -> Void) throws {
        if let existing = detectRealPath() {
            log("Gemini CLI is ready: \(existing)")
            try? ensureRelay()
            return
        }
        if DirectInstall.npmPath() != nil {
            try DirectInstall.npmInstallGlobal("@google/gemini-cli", log: log)
            if detectRealPath() != nil {
                try? ensureRelay()
                return
            }
        }
        guard let node = DirectInstall.nodePath() else {
            throw UserFacingError(message: "本机没有 Node.js / npm，无法安装 Gemini CLI。")
        }
        log("Downloading Gemini CLI bundle…")
        let zip = try DirectInstall.download([DirectInstall.geminiBundleURL()], named: "gemini-cli-bundle.zip", log: log)
        defer { try? FileManager.default.removeItem(at: zip) }
        let extract = FileManager.default.temporaryDirectory
            .appendingPathComponent("ErisedAILauncher-gemini-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: extract) }
        try DirectInstall.unzip(zip, to: extract)
        guard let js = DirectInstall.findFile(named: ["gemini.js", "gemini.mjs", "gemini"], under: extract) else {
            throw UserFacingError(message: "Gemini CLI 安装包里没有可执行文件。")
        }
        let share = DirectInstall.localShare("gemini-cli")
        if FileManager.default.fileExists(atPath: share.path) {
            try FileManager.default.removeItem(at: share)
        }
        try FileManager.default.copyItem(at: extract, to: share)
        let scriptPath = share.appendingPathComponent(js.lastPathComponent)
        let relative = js.path.replacingOccurrences(of: extract.path, with: share.path)
        let target = FileManager.default.fileExists(atPath: relative) ? URL(fileURLWithPath: relative) : scriptPath
        let wrapper = """
        #!/bin/bash
        exec "\(node)" "\(target.path)" "$@"
        """
        _ = try DirectInstall.installCLIBinary(
            writeTempScript(wrapper, name: "gemini-node-wrapper"),
            named: "gemini"
        )
        guard detectRealPath() != nil else {
            throw UserFacingError(message: "Gemini CLI 下载完成，但没有找到可执行文件。")
        }
        log("Gemini CLI installed.")
        try? ensureRelay()
    }

    private static func writeTempScript(_ text: String, name: String) throws -> URL {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("ErisedAILauncher-\(name)")
        try text.write(to: url, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: url.path)
        return url
    }
}
