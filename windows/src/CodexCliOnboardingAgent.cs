using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FastAgent
{
    internal sealed class CodexCliOnboardingResult
    {
        public bool Success;
        public string Summary;
        public string BackupDirectory;
        public string[] ChangedSources;
        public string[] InstalledClients;
    }

    internal static class CodexCliOnboardingAgent
    {
        public static CodexCliOnboardingResult Run(
            string codexPath,
            InstallRequest request,
            string launcherApiKey,
            string launcherRelayBaseUrl,
            string launcherRelayModel,
            string clientTokenHelperPath,
            string temporaryRoot,
            Action<string> log,
            Action<string> activity)
        {
            if (String.IsNullOrWhiteSpace(codexPath) ||
                !File.Exists(codexPath))
            {
                throw new UserFacingException("Codex CLI 尚未准备好。");
            }
            if (String.IsNullOrWhiteSpace(launcherApiKey) ||
                String.IsNullOrWhiteSpace(launcherRelayBaseUrl) ||
                String.IsNullOrWhiteSpace(launcherRelayModel))
            {
                throw new UserFacingException("启动器连接信息不完整。");
            }
            if (String.IsNullOrWhiteSpace(clientTokenHelperPath) ||
                !File.Exists(clientTokenHelperPath))
            {
                throw new UserFacingException("客户端密钥读取组件尚未准备好。");
            }

            string runRoot = Path.Combine(
                temporaryRoot,
                "codex-onboarding-" + Guid.NewGuid().ToString("N"));
            string agentHome = Path.Combine(runRoot, "codex-home");
            string workRoot = Path.Combine(runRoot, "workspace");
            string backupRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FastAgent",
                "backups",
                "codex-agent",
                DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            string schemaPath = Path.Combine(runRoot, "result-schema.json");
            string resultPath = Path.Combine(runRoot, "result.json");

            Directory.CreateDirectory(agentHome);
            Directory.CreateDirectory(workRoot);
            Directory.CreateDirectory(backupRoot);
            WriteAgentConfig(
                Path.Combine(agentHome, "config.toml"),
                new LauncherCredentialStore().TokenHelperPath,
                launcherRelayBaseUrl,
                launcherRelayModel);
            WriteResultSchema(schemaPath);

            string prompt = BuildPrompt(
                request,
                backupRoot,
                workRoot,
                clientTokenHelperPath);
            string arguments =
                "exec --ephemeral --skip-git-repo-check --json --color never " +
                "-s danger-full-access " +
                "-C \"" + workRoot.Replace("\"", "\\\"") + "\" " +
                "--output-schema \"" + schemaPath.Replace("\"", "\\\"") + "\" " +
                "--output-last-message \"" + resultPath.Replace("\"", "\\\"") + "\" -";

            Dictionary<string, string> environment =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            environment["CODEX_HOME"] = agentHome;
            environment["NO_COLOR"] = "1";
            environment["TERM"] = "dumb";

            int activityIndex = 0;
            ProcessResult processResult = ProcessRunner.Run(
                codexPath,
                arguments,
                environment,
                delegate(string line)
                {
                    string safe = Redact(line, launcherApiKey);
                    string trimmed = safe.TrimStart();
                    if (trimmed.StartsWith("{", StringComparison.Ordinal))
                    {
                        string description = DescribeCodexEvent(trimmed);
                        if (!String.IsNullOrWhiteSpace(description))
                        {
                            activityIndex++;
                            string message =
                                "步骤 " + activityIndex + " · " + description;
                            if (activity != null)
                            {
                                activity(message);
                            }
                            else
                            {
                                log(message);
                            }
                        }
                        return;
                    }
                    if (safe.Length > 500)
                    {
                        safe = safe.Substring(0, 500) + "…";
                    }
                    log(safe);
                },
                SplitLines(prompt),
                TimeSpan.FromMinutes(35));
            if (processResult.ExitCode != 0)
            {
                throw new UserFacingException(
                    "Codex CLI 接入任务失败：" +
                    LastUsefulLine(processResult));
            }
            if (!File.Exists(resultPath))
            {
                throw new UserFacingException(
                    "Codex CLI 已结束，但没有返回接入结果。");
            }

            Dictionary<string, object> result =
                new JavaScriptSerializer().DeserializeObject(
                    File.ReadAllText(resultPath, Encoding.UTF8))
                as Dictionary<string, object>;
            if (result == null ||
                !result.ContainsKey("success") ||
                !Convert.ToBoolean(result["success"]))
            {
                throw new UserFacingException(
                    "Codex CLI 没有完成全部接入：" +
                    (result != null && result.ContainsKey("summary")
                        ? Convert.ToString(result["summary"])
                        : "未返回原因"));
            }

            return new CodexCliOnboardingResult
            {
                Success = true,
                Summary = result.ContainsKey("summary")
                    ? Convert.ToString(result["summary"])
                    : "Codex CLI 已完成接入。",
                BackupDirectory = result.ContainsKey("backup_directory")
                    ? Convert.ToString(result["backup_directory"])
                    : backupRoot,
                ChangedSources = ReadStringArray(result, "changed_sources"),
                InstalledClients = ReadStringArray(result, "installed_clients")
            };
        }

        internal static string DescribeCodexEvent(string line)
        {
            if (String.IsNullOrWhiteSpace(line))
            {
                return null;
            }

            Dictionary<string, object> root;
            try
            {
                root = new JavaScriptSerializer().DeserializeObject(line)
                    as Dictionary<string, object>;
            }
            catch
            {
                return null;
            }
            if (root == null)
            {
                return null;
            }

            string eventType = ReadString(root, "type");
            if (String.Equals(eventType, "thread.started", StringComparison.Ordinal))
            {
                return "Codex CLI 已启动，正在读取当前电脑状态…";
            }
            if (String.Equals(eventType, "turn.started", StringComparison.Ordinal))
            {
                return "Codex CLI 正在分析本机环境并规划下一步…";
            }
            if (String.Equals(eventType, "turn.completed", StringComparison.Ordinal))
            {
                return "Codex CLI 已完成执行，正在返回接入结果…";
            }
            if (String.Equals(eventType, "error", StringComparison.Ordinal))
            {
                return "Codex CLI 遇到问题，正在尝试恢复…";
            }
            if (!String.Equals(eventType, "item.started", StringComparison.Ordinal) &&
                !String.Equals(eventType, "item.completed", StringComparison.Ordinal))
            {
                return null;
            }

            Dictionary<string, object> item =
                ReadDictionary(root, "item");
            if (item == null)
            {
                return null;
            }

            string itemType = ReadString(item, "type");
            string status = ReadString(item, "status");
            bool completed =
                String.Equals(eventType, "item.completed", StringComparison.Ordinal) ||
                String.Equals(status, "completed", StringComparison.Ordinal);
            bool failed =
                String.Equals(status, "failed", StringComparison.Ordinal) ||
                HasNonZeroExitCode(item);

            if (String.Equals(itemType, "command_execution", StringComparison.Ordinal))
            {
                string action = DescribeCommand(ReadString(item, "command"));
                if (failed)
                {
                    return "Codex CLI 的“" + action + "”没有成功，正在尝试替代方案…";
                }
                return completed
                    ? "Codex CLI 已完成“" + action + "”，继续检查下一步…"
                    : "Codex CLI 正在" + action + "…";
            }
            if (String.Equals(itemType, "file_change", StringComparison.Ordinal))
            {
                return completed
                    ? "Codex CLI 已完成配置文件或备份更新…"
                    : "Codex CLI 正在更新配置文件或备份…";
            }
            if (String.Equals(itemType, "mcp_tool_call", StringComparison.Ordinal))
            {
                return completed
                    ? "Codex CLI 已完成辅助系统检查…"
                    : "Codex CLI 正在调用辅助工具检查系统…";
            }
            if (String.Equals(itemType, "web_search", StringComparison.Ordinal))
            {
                return completed
                    ? "Codex CLI 已完成版本或安装信息查询…"
                    : "Codex CLI 正在查询最新安装信息…";
            }
            if (String.Equals(itemType, "agent_message", StringComparison.Ordinal))
            {
                return completed
                    ? "Codex CLI 正在整理最终接入结果…"
                    : "Codex CLI 正在说明当前处理结果…";
            }
            if (String.Equals(itemType, "reasoning", StringComparison.Ordinal) &&
                completed)
            {
                return "Codex CLI 已完成一步分析，正在继续处理…";
            }

            return completed
                ? "Codex CLI 已完成一项内部处理，正在继续…"
                : "Codex CLI 正在处理接入任务…";
        }

        private static string DescribeCommand(string command)
        {
            string value = (command ?? String.Empty).ToLowerInvariant();
            if (value.Contains("winget"))
            {
                return "安装或更新客户端";
            }
            if (value.Contains("logout"))
            {
                return "清理旧登录状态";
            }
            if (value.Contains("apikeyhelper") ||
                value.Contains("settings.json") ||
                value.Contains("config.toml"))
            {
                return "写入客户端连接配置";
            }
            if (value.Contains("claude") &&
                (value.Contains(" -p ") || value.Contains("--print")))
            {
                return "验证 Claude Code 模型连接";
            }
            if (value.Contains("cmdkey") ||
                value.Contains("credential"))
            {
                return "检查 Windows 凭据残留";
            }
            if (value.Contains("wsl.exe") ||
                value.Contains("wsl "))
            {
                return "检查 WSL 中的旧登录";
            }
            if (value.Contains("vscode") ||
                value.Contains("code\\user") ||
                value.Contains("code/user"))
            {
                return "检查 VS Code 登录状态";
            }
            if (value.Contains("reg.exe") ||
                value.Contains("hkcu") ||
                value.Contains("hklm") ||
                value.Contains("registry"))
            {
                return "检查注册表登录残留";
            }
            if (value.Contains("invoke-restmethod") ||
                value.Contains("invoke-webrequest") ||
                value.Contains("/v1/") ||
                value.Contains("curl"))
            {
                return "验证中转站和模型连接";
            }
            if (value.Contains("get-childitem") ||
                value.Contains("get-item") ||
                value.Contains("test-path") ||
                value.Contains("get-content") ||
                value.Contains("get-ciminstance"))
            {
                return "扫描本机配置和登录状态";
            }
            if (value.Contains("copy-item") ||
                value.Contains("move-item") ||
                value.Contains("set-content") ||
                value.Contains("out-file") ||
                value.Contains("new-item"))
            {
                return "备份或更新本机文件";
            }
            return "执行系统检查";
        }

        private static Dictionary<string, object> ReadDictionary(
            Dictionary<string, object> root,
            string key)
        {
            object value;
            if (!root.TryGetValue(key, out value))
            {
                return null;
            }
            return value as Dictionary<string, object>;
        }

        private static string ReadString(
            Dictionary<string, object> root,
            string key)
        {
            object value;
            if (!root.TryGetValue(key, out value) || value == null)
            {
                return null;
            }
            return Convert.ToString(value);
        }

        private static bool HasNonZeroExitCode(Dictionary<string, object> item)
        {
            object value;
            if (!item.TryGetValue("exit_code", out value) || value == null)
            {
                return false;
            }
            try
            {
                return Convert.ToInt32(value) != 0;
            }
            catch
            {
                return false;
            }
        }

        internal static void WriteAgentConfig(
            string path,
            string tokenHelperPath,
            string baseUrl,
            string model)
        {
            string config =
                "model = \"" + EscapeToml(model) + "\"\n" +
                "model_provider = \"erised_onboarding\"\n" +
                "model_reasoning_effort = \"low\"\n" +
                "forced_login_method = \"api\"\n" +
                "approval_policy = \"never\"\n" +
                "sandbox_mode = \"danger-full-access\"\n\n" +
                "[model_providers.erised_onboarding]\n" +
                "name = \"Rivo Onboarding\"\n" +
                "base_url = \"" +
                EscapeToml(ErisedRelayApi.OpenAiBase(baseUrl)) + "\"\n" +
                "wire_api = \"responses\"\n\n" +
                "[model_providers.erised_onboarding.auth]\n" +
                "command = \"" + EscapeToml(WindowsPowerShell.Path) + "\"\n" +
                "args = [\"-NoProfile\", \"-NonInteractive\", " +
                "\"-ExecutionPolicy\", \"Bypass\", \"-File\", \"" +
                EscapeToml(tokenHelperPath) + "\"]\n" +
                "timeout_ms = 10000\n" +
                "refresh_interval_ms = 0\n";
            File.WriteAllText(path, config, new UTF8Encoding(false));
        }

        private static void WriteResultSchema(string path)
        {
            string schema =
                "{\n" +
                "  \"type\": \"object\",\n" +
                "  \"additionalProperties\": false,\n" +
                "  \"properties\": {\n" +
                "    \"success\": {\"type\": \"boolean\"},\n" +
                "    \"summary\": {\"type\": \"string\"},\n" +
                "    \"backup_directory\": {\"type\": \"string\"},\n" +
                "    \"changed_sources\": {\n" +
                "      \"type\": \"array\",\n" +
                "      \"items\": {\"type\": \"string\"}\n" +
                "    },\n" +
                "    \"installed_clients\": {\n" +
                "      \"type\": \"array\",\n" +
                "      \"items\": {\"type\": \"string\"}\n" +
                "    }\n" +
                "  },\n" +
                "  \"required\": [\"success\", \"summary\", \"backup_directory\", " +
                "\"changed_sources\", \"installed_clients\"]\n" +
                "}\n";
            File.WriteAllText(path, schema, new UTF8Encoding(false));
        }

        internal static string SelectedClientSummary(InstallRequest request)
        {
            List<string> names = new List<string>();
            if (request.InstallChatGpt) names.Add("ChatGPT desktop Codex");
            if (request.InstallClaudeCode) names.Add("Claude Code");
            if (request.InstallOpenCode) names.Add("OpenCode");
            if (request.InstallT3) names.Add("T3 Code");
            if (names.Count == 0) return "none";
            if (names.Count == 1) return names[0] + " only";
            if (names.Count == 2) return names[0] + " and " + names[1];
            return String.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) +
                ", and " + names[names.Count - 1];
        }

        internal static string BuildPrompt(
            InstallRequest request,
            string backupRoot,
            string workRoot,
            string clientTokenHelperPath)
        {
            string selected = SelectedClientSummary(request);
            string codexBaseUrl;
            string claudeBaseUrl;
            string clientModel = request.RelayModel ?? String.Empty;
            string officialMode;
            string claudeKeyHelperCommand =
                "\"" + WindowsPowerShell.Path.Replace("\"", "\\\"") + "\" " +
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" +
                clientTokenHelperPath.Replace("\"", "\\\"") + "\"";

            if (request.ConnectionKind == ConnectionKind.DeepSeekOfficial)
            {
                codexBaseUrl = "https://api.deepseek.com/v1";
                claudeBaseUrl = "https://api.deepseek.com/anthropic";
                clientModel = "Codex=deepseek-chat; Claude=deepseek-flash";
                officialMode =
                    "Use the official DeepSeek setup flow. For Codex run " +
                    "`https://cdn.deepseek.com/api-docs/codex-deepseek-setup-en.ps1`. " +
                    "For Claude use the official Anthropic-compatible endpoint.";
            }
            else if (request.ConnectionKind == ConnectionKind.ErisedAI)
            {
                codexBaseUrl = ErisedRelayApi.OpenAiBase(request.RelayBaseUrl);
                claudeBaseUrl = ErisedRelayApi.NormalizeOrigin(request.RelayBaseUrl);
                officialMode = "Use one Rivo relay for both clients.";
            }
            else
            {
                codexBaseUrl = request.RelayBaseUrl;
                claudeBaseUrl = request.RelayBaseUrl;
                officialMode = "Use the user-supplied relay for both clients.";
            }

            string scopeRules =
                (request.InstallChatGpt
                    ? "Codex/ChatGPT is selected. Inspect its auth files, CODEX_HOME, " +
                      "default ~/.codex, relevant environment variables, Credential Manager " +
                      "entries, VS Code state, WSL state and CC Switch state.\n"
                    : "Codex/ChatGPT is NOT selected. Do not read, log out, clean, install, " +
                      "update, configure, start or verify ChatGPT, Codex config or Codex auth.\n") +
                (request.InstallClaudeCode
                    ? "Claude Code is selected. Inspect its auth files, CLAUDE_CONFIG_DIR, " +
                      "default ~/.claude, relevant environment variables, Credential Manager " +
                      "entries, VS Code state, WSL state and CC Switch state.\n"
                    : "Claude Code is NOT selected. Do not read, log out, clean, install, " +
                      "update, configure, start or verify Claude Code or its auth.\n") +
                (request.InstallOpenCode
                    ? "OpenCode is selected. Write %USERPROFILE%\\.config\\opencode\\opencode.json " +
                      "with both provider (1.x) and providers (2.x) Rivo OpenAI-compatible blocks.\n"
                    : "OpenCode is NOT selected. Do not read, clean, install, update, configure, " +
                      "start or verify OpenCode.\n") +
                (request.InstallT3
                    ? "T3 Code is selected. Install T3 Code from winget T3Tools.T3Code or GitHub " +
                      "pingdotgg/t3code when missing. Merge %USERPROFILE%\\.t3\\userdata\\settings.json " +
                      "providerInstances rivo-claude and rivo-codex, and write %USERPROFILE%\\.codex-rivo.\n"
                    : "T3 Code is NOT selected. Do not read, clean, install, update, configure, " +
                      "start or verify T3 Code, ~/.t3 or ~/.codex-rivo.\n");

            string logoutInstruction =
                request.InstallChatGpt && request.InstallClaudeCode
                    ? "Run official `codex logout` and `claude auth logout` before removing their files.\n"
                    : request.InstallChatGpt
                        ? "Run official `codex logout` before removing Codex files.\n"
                        : request.InstallClaudeCode
                            ? "Run official `claude auth logout` before removing Claude files.\n"
                            : "Do not run Codex or Claude logout.\n";

            string installInstruction =
                (request.InstallChatGpt
                    ? "If ChatGPT desktop is missing, install it with the official OpenAI.ChatGPT package. "
                    : "") +
                (request.InstallClaudeCode
                    ? "If Claude Code is missing, install it with the official Anthropic.ClaudeCode package "
                        + "or the official downloads.claude.ai release and run `install latest`. "
                    : "") +
                (request.InstallOpenCode
                    ? "If OpenCode is missing, install the official opencode-windows zip into %USERPROFILE%\\.local\\bin. "
                    : "") +
                (request.InstallT3
                    ? "If T3 Code is missing, install it with winget T3Tools.T3Code or the GitHub desktop exe. "
                    : "") +
                "If a selected client is already installed and `--version` succeeds, preserve that " +
                "working version during onboarding and do not download an update merely because a newer " +
                "manifest exists. Do not install or modify clients that are not selected.\n";

            string configInstruction =
                (request.InstallChatGpt
                    ? "Configure ChatGPT Codex mode in config.toml using the target base URL, "
                        + "model and an auth command that executes the client secret helper. "
                    : "") +
                (request.InstallClaudeCode
                    ? "Configure Claude settings.json with ANTHROPIC_BASE_URL, ANTHROPIC_MODEL, "
                        + "fallback model and this exact apiKeyHelper command string: " +
                        claudeKeyHelperCommand + ". "
                    : "") +
                (request.InstallOpenCode
                    ? "Set OpenCode provider.rivo and providers.rivo to the OpenAI-compatible base URL and key. "
                    : "") +
                (request.InstallT3
                    ? "Merge T3 providerInstances rivo-claude and rivo-codex. Point rivo-codex at ~/.codex-rivo. "
                    : "") +
                "Never apply the new connection to an unselected client.\n";

            string verifyInstruction =
                "Verify only the selected clients' installation, effective base URL/model, "
                + "helper command and a low-cost real model request. Do not treat HTTP 200 alone "
                + "as success.\n";

            return
                "You are the unattended Windows onboarding agent. Do not ask questions. " +
                "Work autonomously until only the selected clients are installed, old authentication " +
                "is removed, and the new connection is configured and verified.\n\n" +
                "Selected clients: " + selected + ".\n" +
                "Persistent backup directory: " + backupRoot + "\n" +
                "Working directory: " + workRoot + "\n" +
                "Client OpenAI/Codex base URL: " + codexBaseUrl + "\n" +
                "Client Anthropic/Claude base URL: " + claudeBaseUrl + "\n" +
                "Client model: " + clientModel + "\n" +
                "Client secret helper: " + clientTokenHelperPath + "\n\n" +
                "Claude apiKeyHelper must be a command, never a bare .ps1 path. " +
                "A bare .ps1 path is opened through the Windows file association and may " +
                "start Notepad, making Claude Code wait forever. Use exactly: " +
                claudeKeyHelperCommand + "\n\n" +
                officialMode + "\n\n" +
                scopeRules + "\n" +
                "Execution order:\n" +
                "1. Inspect authentication sources only for selected clients and determine which " +
                "source is effective. Never mutate an unselected client.\n" +
                "2. Before every mutation, save an exact recoverable file copy, registry export " +
                "or credential-state record under the backup directory and update manifest.json.\n" +
                "3. " + logoutInstruction +
                "4. Clean old OAuth state, auth files, API keys, base URLs, provider state, " +
                "environment variables and login caches that can override the new connection.\n" +
                "5. Inspect relevant registry values, Windows Credential Manager, process/user " +
                "environment variables, PowerShell profiles, VS Code settings/extension storage, " +
                "WSL distributions from `wsl.exe -l -q`, and CC Switch state only within scope.\n" +
                "6. " + installInstruction +
                "7. " + configInstruction +
                "8. Preserve sessions, projects, workspace data, MCP servers, plugins, skills, " +
                "themes, shell files unrelated to authentication, and all non-auth client settings.\n" +
                "9. Do not modify VPN, system proxy, certificates, firewall, or unrelated registry keys.\n" +
                "10. Never print, copy into logs, or commit a usable API key, OAuth token or refresh token.\n" +
                "11. Create or repair desktop shortcuts only for selected clients.\n" +
                "12. " + verifyInstruction +
                "13. If an operation is unsafe or unsupported, record the exact reason and return " +
                "success=false. Do not claim success with unresolved required steps.\n\n" +
                "Return installed_clients with the client names actually installed and verified. " +
                "Use PowerShell, winget, registry tools, cmdkey, wsl.exe and normal file tools as needed. " +
                "You have full access for this onboarding task.\n";
        }

        private static IEnumerable<string> SplitLines(string value)
        {
            return (value ?? String.Empty).Replace("\r\n", "\n").Split('\n');
        }

        private static string[] ReadStringArray(
            Dictionary<string, object> result,
            string key)
        {
            List<string> values = new List<string>();
            if (!result.ContainsKey(key))
            {
                return values.ToArray();
            }
            object[] raw = result[key] as object[];
            if (raw == null)
            {
                return values.ToArray();
            }
            foreach (object item in raw)
            {
                string value = Convert.ToString(item);
                if (!String.IsNullOrWhiteSpace(value))
                {
                    values.Add(value);
                }
            }
            return values.ToArray();
        }

        private static string LastUsefulLine(ProcessResult result)
        {
            string[] lines = ((result.StandardError ?? String.Empty) + "\n" +
                (result.StandardOutput ?? String.Empty))
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i].Trim();
                if (line.Length > 0 && line.Length < 500)
                {
                    return line;
                }
            }
            return "Codex CLI 返回未知错误。";
        }

        private static string Redact(string value, string apiKey)
        {
            string safe = value ?? String.Empty;
            if (!String.IsNullOrWhiteSpace(apiKey))
            {
                safe = safe.Replace(apiKey, "[已隐藏]");
            }
            return safe;
        }

        private static string EscapeToml(string value)
        {
            return (value ?? String.Empty)
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", String.Empty)
                .Replace("\n", String.Empty);
        }
    }
}
