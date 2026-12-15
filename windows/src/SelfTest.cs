using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FastAgent
{
    internal static class SelfTest
    {
        private const string TestKey = "sk-fastagent-self-test-1234567890";

        public static bool TryRun(string[] args)
        {
            if (args == null)
            {
                return false;
            }

            string logPath = Path.Combine(Path.GetTempPath(), "FastAgent-self-test.log");
            bool requested = false;
            foreach (string argument in args)
            {
                if (argument == "--self-test")
                {
                    requested = true;
                }
                else if (argument.StartsWith("--self-test-log=", StringComparison.Ordinal))
                {
                    logPath = argument.Substring("--self-test-log=".Length);
                    requested = true;
                }
            }
            if (!requested)
            {
                return false;
            }

            List<string> results = new List<string>();
            int failures = 0;
            try
            {
                RunTest("encrypted key round-trip", delegate { TestSecretRoundTrip(); }, results, ref failures);
                RunTest("launcher credential isolation", delegate { TestLauncherCredentialIsolation(); }, results, ref failures);
                RunTest("Claude settings merge", delegate { TestClaudeSettings(); }, results, ref failures);
                RunTest("Codex config redaction", delegate { TestCodexConfig(); }, results, ref failures);
                RunTest("Codex session migration", delegate { TestCodexSessionMigration(); }, results, ref failures);
                RunTest("community harness settings", delegate { TestCommunityHarnessSettings(); }, results, ref failures);
                RunTest("Relay config validation", delegate { TestRelayConfig(); }, results, ref failures);
                RunTest("Onboarding preflight", delegate { TestOnboardingPreflight(); }, results, ref failures);
                RunTest("Codex CLI onboarding contract", delegate { TestCodexCliOnboardingContract(); }, results, ref failures);
                RunTest("Auth migration backup encryption", delegate { TestAuthMigrationEncryption(); }, results, ref failures);
                RunTest("official logo assets", delegate { TestLogoAssets(); }, results, ref failures);
                RunTest("UI construction", delegate { TestUiConstruction(); }, results, ref failures);
                RunTest("system browser sign-in url", delegate { TestSystemBrowserSignIn(); }, results, ref failures);
                RunTest("auth callback", delegate { TestAuthCallback(); }, results, ref failures);
                RunTest("rivo product defaults", delegate { TestRivoDefaults(); }, results, ref failures);
            }
            catch (Exception exception)
            {
                failures++;
                results.Add("FAIL harness: " + exception.GetType().Name + " " + exception.Message);
            }

            results.Add(failures == 0 ? "PASS all tests" : "FAIL " + failures + " test(s)");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(logPath)));
                File.WriteAllLines(logPath, results.ToArray(), new UTF8Encoding(false));
            }
            catch
            {
            }
            Environment.ExitCode = failures == 0 ? 0 : 1;
            return true;
        }

        private static void RunTest(string name, Action test, List<string> results, ref int failures)
        {
            try
            {
                test();
                results.Add("PASS " + name);
            }
            catch (Exception exception)
            {
                failures++;
                results.Add("FAIL " + name + ": " + exception);
            }
        }

        private static void TestSecretRoundTrip()
        {
            string directory = NewTempDirectory("secret");
            try
            {
                SecretStore store = new SecretStore(directory);
                store.Save(TestKey);
                Require(store.HasStoredKey(), "key file was not created");
                Require(store.Load() == TestKey, "decrypted key did not match");
                Require(
                    store.RunTokenHelper() == TestKey,
                    "token helper output did not match");
            }
            finally
            {
                TryDelete(directory);
            }
        }

        private static void TestClaudeSettings()
        {
            string directory = NewTempDirectory("claude");
            try
            {
                string configDirectory = Path.Combine(directory, ".claude");
                Directory.CreateDirectory(configDirectory);
                string settingsPath = Path.Combine(configDirectory, "settings.json");
                File.WriteAllText(
                    settingsPath,
                    "{\"theme\":\"dark\",\"env\":{\"KEEP\":\"yes\",\"ANTHROPIC_AUTH_TOKEN\":\"sk-old-token\"}}",
                    new UTF8Encoding(false));

                string helper = Path.Combine(directory, "helper.ps1");
                File.WriteAllText(helper, "Write-Output ''", new UTF8Encoding(false));
                ClaudeSettingsStore store = new ClaudeSettingsStore(directory, helper);
                store.Apply("deepseek-flash");

                string text = File.ReadAllText(settingsPath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> root =
                    (Dictionary<string, object>)serializer.DeserializeObject(text);
                Require(Convert.ToString(root["theme"]) == "dark", "existing setting was lost");
                Dictionary<string, object> env =
                    (Dictionary<string, object>)root["env"];
                Require(Convert.ToString(env["KEEP"]) == "yes", "existing env was lost");
                Require(
                    Convert.ToString(env["ANTHROPIC_BASE_URL"]) ==
                    "https://api.deepseek.com/anthropic",
                    "DeepSeek base URL missing");
                Require(
                    Convert.ToString(env["ANTHROPIC_MODEL"]).StartsWith(
                        "claude-",
                        StringComparison.Ordinal),
                    "Claude-compatible model alias missing");
                Require(root.ContainsKey("apiKeyHelper"), "apiKeyHelper missing");
                Require(
                    !env.ContainsKey("ANTHROPIC_AUTH_TOKEN"),
                    "plaintext authorization token was kept in env");
                Require(
                    !text.Contains(TestKey),
                    "plaintext API key leaked into Claude settings");

                store.ApplyRelay("relay-model", "https://relay.example.com");
                text = File.ReadAllText(settingsPath, Encoding.UTF8);
                root = (Dictionary<string, object>)serializer.DeserializeObject(text);
                env = (Dictionary<string, object>)root["env"];
                Require(
                    Convert.ToString(env["ANTHROPIC_BASE_URL"]) ==
                    "https://relay.example.com",
                    "custom relay base URL missing");
                Require(
                    Convert.ToString(env["ANTHROPIC_MODEL"]) == "relay-model",
                    "custom relay model missing");
                Require(
                    Convert.ToString(env["ANTHROPIC_DEFAULT_HAIKU_MODEL"]) ==
                    "relay-model",
                    "custom relay fallback model missing");

                store.ApplyRelay(
                    ErisedConnection.ClaudeModel,
                    ErisedConnection.AnthropicOrigin);
                text = File.ReadAllText(settingsPath, Encoding.UTF8);
                root = (Dictionary<string, object>)serializer.DeserializeObject(text);
                env = (Dictionary<string, object>)root["env"];
                Require(
                    Convert.ToString(env["ANTHROPIC_BASE_URL"]) ==
                    ErisedConnection.AnthropicOrigin,
                    "Erised Anthropic origin missing");
                Require(
                    Convert.ToString(env["ANTHROPIC_MODEL"]) ==
                    ErisedConnection.ClaudeModel,
                    "Erised Claude model missing");
            }
            finally
            {
                TryDelete(directory);
            }
        }

        private static void TestLauncherCredentialIsolation()
        {
            string directory = NewTempDirectory("launcher-credentials");
            string targetDirectory = Path.Combine(directory, "target");
            try
            {
                LauncherCredentialStore launcherStore =
                    new LauncherCredentialStore(Path.Combine(directory, "launcher"));
                launcherStore.Save(new LauncherCredentials
                {
                    ApiKey = TestKey,
                    RelayBaseUrl = ErisedRelayApi.DefaultOrigin,
                    RelayModel = ErisedRelayApi.DefaultAgentModel
                });

                LauncherCredentials loaded = launcherStore.Load();
                Require(loaded != null, "launcher credentials were not saved");
                Require(loaded.ApiKey == TestKey, "launcher key did not round-trip");
                Require(
                    !new SecretStore(targetDirectory).HasStoredKey(),
                    "launcher key leaked into the client credential store");
            }
            finally
            {
                TryDelete(directory);
            }
        }

        private static void TestCodexConfig()
        {
            string directory = NewTempDirectory("codex");
            try
            {
                string configPath = Path.Combine(directory, "config.toml");
                File.WriteAllText(
                    configPath,
                    "model = \"deepseek-flash\"\n\n" +
                    "[model_providers.deepseek]\n" +
                    "base_url = \"https://api.deepseek.com/\"\n" +
                    "experimental_bearer_token = \"sk-dummy-placeholder\"\n\n" +
                    "[model_providers.deepseek.auth]\n" +
                    "command = \"old\"\n\n" +
                    "[desktop]\n" +
                    "enabled-reasoning-efforts = [\"high\"]\n",
                    new UTF8Encoding(false));

                string helper = Path.Combine(directory, "read-deepseek-token.ps1");
                CodexConfigPatcher.Apply(configPath, helper);
                string text = File.ReadAllText(configPath, Encoding.UTF8);

                Require(
                    !text.Contains("sk-dummy-placeholder"),
                    "placeholder token was not removed");
                Require(
                    !text.Contains("command = \"old\""),
                    "old auth command was not replaced");
                Require(
                    Count(text, "[model_providers.deepseek.auth]") == 1,
                    "auth table must appear exactly once");
                Require(
                    text.Contains("command = \"") &&
                    text.Contains("read-deepseek-token.ps1"),
                    "auth helper command was not written");

                string backupDirectory = Path.Combine(directory, "backups");
                CodexConfigPatcher.ApplyRelay(
                    configPath,
                    helper,
                    "https://relay.example.com",
                    "relay-model",
                    backupDirectory);
                text = File.ReadAllText(configPath, Encoding.UTF8);
                Require(
                    text.Contains("model = \"relay-model\""),
                    "relay model was not written");
                Require(
                    text.Contains("model_provider = \"fastagent_relay\""),
                    "relay provider was not selected");
                Require(
                    text.Contains("base_url = \"https://relay.example.com\""),
                    "relay base URL was not written");
                Require(
                    text.Contains("[model_providers.fastagent_relay.auth]"),
                    "relay auth helper was not written");
                Require(
                    !text.Contains("[model_providers.deepseek]"),
                    "old DeepSeek provider was not removed");
                Require(
                    Directory.GetFiles(backupDirectory).Length == 1,
                    "Codex relay backup was not created");

                CodexConfigPatcher.ApplyRelay(
                    configPath,
                    helper,
                    ErisedConnection.OpenAiBaseUrl,
                    ErisedConnection.CodexModel,
                    backupDirectory);
                text = File.ReadAllText(configPath, Encoding.UTF8);
                Require(
                    text.Contains(
                        "base_url = \"" +
                        ErisedConnection.OpenAiBaseUrl +
                        "\""),
                    "Erised Codex base URL missing");
                Require(
                    text.Contains(
                        "model = \"" +
                        ErisedConnection.CodexModel +
                        "\""),
                    "Erised Codex model missing");
            }
            finally
            {
                TryDelete(directory);
            }
        }

        private static void TestCodexSessionMigration()
        {
            string directory = NewTempDirectory("codex-sessions");
            try
            {
                string home = Path.Combine(directory, "home");
                string sessions = Path.Combine(
                    home, ".codex", "sessions", "2026", "12", "07");
                Directory.CreateDirectory(sessions);
                string file = Path.Combine(sessions, "s.jsonl");
                string meta =
                    "{\"timestamp\":\"2026-12-07T09:33:51.000Z\",\"type\":\"session_meta\"," +
                    "\"payload\":{\"model_provider\":\"openai\",\"session_id\":\"s1\"}}";
                string later =
                    "{\"type\":\"event_msg\",\"payload\":{\"model_provider\":\"openai\"}}";
                File.WriteAllText(file, meta + "\n" + later + "\n", new UTF8Encoding(false));

                string backupRoot = Path.Combine(directory, "backup");
                CodexSessions.Result first = CodexSessions.MigrateProvider(
                    Path.Combine(home, ".codex"),
                    CodexConfigPatcher.RelayProviderId,
                    backupRoot,
                    null);
                Require(first.Changed == 1, "old chat was not repointed");
                string text = File.ReadAllText(file, Encoding.UTF8);
                Require(
                    text.Contains("\"model_provider\":\"fastagent_relay\""),
                    "session meta was not rewritten");
                Require(text.Contains(later), "later session lines changed");
                Require(
                    File.Exists(Path.Combine(backupRoot, "2026", "12", "07", "s.jsonl")),
                    "session backup missing");

                CodexSessions.Result second = CodexSessions.MigrateProvider(
                    Path.Combine(home, ".codex"),
                    CodexConfigPatcher.RelayProviderId,
                    backupRoot,
                    null);
                Require(second.Changed == 0, "second migration is not a no-op");
            }
            finally
            {
                TryDelete(directory);
            }
        }

        private static void TestCommunityHarnessSettings()
        {
            string previousT3Home = Environment.GetEnvironmentVariable("T3CODE_HOME");
            Environment.SetEnvironmentVariable("T3CODE_HOME", null);
            try
            {
                string openCodeHome = NewTempDirectory("opencode");
                try
                {
                    OpenCodeApp.ApplyRelay(
                        openCodeHome,
                        "https://api.rivoapi.ai/v1",
                        "gpt-6.1-sol",
                        "claude-sonnet-5",
                        TestKey);
                    string openCode = File.ReadAllText(
                        OpenCodeApp.ConfigPath(openCodeHome),
                        Encoding.UTF8);
                    Require(openCode.Contains("\"provider\""), "opencode v1 provider");
                    Require(openCode.Contains("\"providers\""), "opencode v2 providers");
                    Require(
                        openCode.Contains("@ai-sdk/openai-compatible"),
                        "opencode 1.x package");
                    Require(
                        openCode.Contains("@opencode/ai/providers/openai-compatible"),
                        "opencode 2.x package");
                    Require(
                        openCode.Contains("https://api.rivoapi.ai/v1"),
                        "opencode origin");
                    Require(
                        !File.Exists(T3CodeApp.SettingsPath(openCodeHome)),
                        "opencode wrote t3 settings");
                }
                finally
                {
                    TryDelete(openCodeHome);
                }

                string t3Home = NewTempDirectory("t3");
                try
                {
                    string helper = Path.Combine(t3Home, "read-token.ps1");
                    File.WriteAllText(helper, "echo test\r\n", new UTF8Encoding(false));
                    T3CodeApp.ApplyRelay(
                        t3Home,
                        "https://api.rivoapi.ai",
                        "https://api.rivoapi.ai/v1",
                        "gpt-6.1-sol",
                        "claude-sonnet-5",
                        TestKey,
                        helper,
                        false);
                    string settings = File.ReadAllText(
                        T3CodeApp.SettingsPath(t3Home),
                        Encoding.UTF8);
                    Require(settings.Contains("\"rivo-claude\""), "t3 claude instance");
                    Require(settings.Contains("\"rivo-codex\""), "t3 codex instance");
                    Require(settings.Contains("claudeAgent"), "t3 claude driver");
                    Require(settings.Contains("ANTHROPIC_AUTH_TOKEN"), "t3 claude token");
                    Require(settings.Contains(".codex-rivo"), "t3 isolated codex home");
                    Require(
                        !settings.Contains("\"rivo-opencode\""),
                        "exclusive t3 wrote opencode instance");
                    string rivoCodex = File.ReadAllText(
                        Path.Combine(T3CodeApp.RivoCodexHome(t3Home), "config.toml"),
                        Encoding.UTF8);
                    Require(
                        rivoCodex.Contains("base_url = \"https://api.rivoapi.ai/v1\""),
                        "t3 isolated codex url");
                    Require(
                        !File.Exists(Path.Combine(t3Home, ".codex", "config.toml")),
                        "exclusive t3 wrote default codex");
                    Require(
                        !File.Exists(OpenCodeApp.ConfigPath(t3Home)),
                        "exclusive t3 wrote opencode config");

                    T3CodeApp.ApplyRelay(
                        t3Home,
                        "https://api.rivoapi.ai",
                        "https://api.rivoapi.ai/v1",
                        "gpt-6.1-sol",
                        "claude-sonnet-5",
                        TestKey,
                        helper,
                        true);
                    string withOpenCode = File.ReadAllText(
                        T3CodeApp.SettingsPath(t3Home),
                        Encoding.UTF8);
                    Require(
                        withOpenCode.Contains("\"rivo-opencode\""),
                        "t3 opencode instance");
                }
                finally
                {
                    TryDelete(t3Home);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("T3CODE_HOME", previousT3Home);
            }
        }

        private static void TestRelayConfig()
        {
            string error;
            string normalized = RelayConfigValidator.NormalizeBaseUrl(
                "https://relay.example.com/v1/",
                out error);
            Require(error == null, "valid HTTPS relay URL was rejected");
            Require(
                normalized == "https://relay.example.com/v1",
                "relay URL was not normalized");
            Require(
                RelayConfigValidator.NormalizeBaseUrl(
                    "http://relay.example.com",
                    out error) == null &&
                !String.IsNullOrWhiteSpace(error),
                "public HTTP relay URL was accepted");
            Require(
                RelayConfigValidator.NormalizeModel(
                    "deepseek-chat",
                    out error) == "deepseek-chat" &&
                error == null,
                "valid model name was rejected");
        }

        private static void TestLogoAssets()
        {
            Require(EmbeddedAssets.ErisedaiMark != null, "Erisdai logo was not embedded");
            Require(EmbeddedAssets.ChatGptLogo != null, "ChatGPT logo was not embedded");
            Require(EmbeddedAssets.ClaudeLogo != null, "Claude logo was not embedded");
            using (Icon icon = EmbeddedAssets.LoadAppIcon(32))
            {
                Require(icon != null, "launcher window icon was not embedded");
            }
        }

        private static void TestOnboardingPreflight()
        {
            InstallerService service = new InstallerService(delegate { });
            InstallRequest request = new InstallRequest
            {
                Operation = SetupOperation.Onboard,
                InstallChatGpt = true,
                InstallClaudeCode = true,
                ConnectionKind = ConnectionKind.CustomRelay,
                UseCustomRelay = true,
                RelayBaseUrl = "https://relay.example.com",
                RelayModel = "relay-model",
                ApiKey = String.Empty,
                LauncherApiKey = TestKey,
                LauncherRelayBaseUrl = ErisedRelayApi.DefaultOrigin,
                LauncherRelayModel = ErisedRelayApi.DefaultAgentModel
            };

            bool rejected = false;
            try
            {
                service.Run(request);
            }
            catch (UserFacingException exception)
            {
                rejected = exception.Message.IndexOf(
                    "Key",
                    StringComparison.OrdinalIgnoreCase) >= 0;
            }
            Require(rejected, "onboarding accepted an empty connection key");

            InstallRequest missingLauncherAgent = new InstallRequest
            {
                Operation = SetupOperation.Onboard,
                InstallChatGpt = true,
                InstallClaudeCode = false,
                ConnectionKind = ConnectionKind.CustomRelay,
                UseCustomRelay = true,
                RelayBaseUrl = "https://relay.example.com",
                RelayModel = "relay-model",
                ApiKey = TestKey
            };
            rejected = false;
            try
            {
                service.Run(missingLauncherAgent);
            }
            catch (UserFacingException exception)
            {
                rejected = exception.Message.IndexOf(
                    "启动器",
                    StringComparison.OrdinalIgnoreCase) >= 0;
            }
            Require(
                rejected,
                "onboarding started without a launcher Agent connection");

            string[] claudeProcessNames =
                AuthMigrationService.RequiredProcessNames(new InstallRequest
                {
                    InstallChatGpt = false,
                    InstallClaudeCode = true
                });
            Require(
                claudeProcessNames.Length == 1 &&
                String.Equals(
                    claudeProcessNames[0],
                    "claude",
                    StringComparison.Ordinal),
                "Claude-only migration must not require ChatGPT to be closed");

            string[] openCodeProcessNames =
                AuthMigrationService.RequiredProcessNames(new InstallRequest
                {
                    InstallChatGpt = false,
                    InstallClaudeCode = false,
                    InstallOpenCode = true
                });
            Require(
                openCodeProcessNames.Length == 1 &&
                String.Equals(
                    openCodeProcessNames[0],
                    "opencode",
                    StringComparison.Ordinal),
                "OpenCode-only migration must not require ChatGPT or Claude to be closed");

            string[] t3ProcessNames =
                AuthMigrationService.RequiredProcessNames(new InstallRequest
                {
                    InstallChatGpt = false,
                    InstallClaudeCode = false,
                    InstallT3 = true
                });
            Require(
                t3ProcessNames.Length == 2 &&
                String.Equals(t3ProcessNames[0], "T3 Code", StringComparison.Ordinal) &&
                String.Equals(t3ProcessNames[1], "t3", StringComparison.Ordinal),
                "T3-only migration must not require ChatGPT or Claude to be closed");
        }

        private static void TestCodexCliOnboardingContract()
        {
            string directory = NewTempDirectory("codex-cli-onboarding");
            try
            {
                string configPath = Path.Combine(directory, "config.toml");
                string helperPath = Path.Combine(directory, "read-token.ps1");
                CodexCliOnboardingAgent.WriteAgentConfig(
                    configPath,
                    helperPath,
                    ErisedRelayApi.DefaultOrigin,
                    ErisedRelayApi.DefaultAgentModel);
                string config = File.ReadAllText(configPath, Encoding.UTF8);
                Require(config.Contains("model = \"gpt-5.6-luna\""),
                    "Codex CLI did not use the low-cost default model");
                Require(
                    config.Contains(
                        "base_url = \"" + ErisedRelayApi.DefaultOrigin + "/v1\""),
                    "Codex CLI relay URL missing");
                Require(config.Contains("sandbox_mode = \"danger-full-access\""),
                    "Codex CLI cleanup sandbox policy missing");
                Require(config.Contains("read-token.ps1"),
                    "Codex CLI auth helper missing");

                InstallRequest request = new InstallRequest
                {
                    InstallChatGpt = false,
                    InstallClaudeCode = true,
                    ConnectionKind = ConnectionKind.ErisedAI,
                    RelayBaseUrl = ErisedRelayApi.DefaultOrigin,
                    RelayModel = ErisedRelayApi.DefaultClientModel
                };
                string prompt = CodexCliOnboardingAgent.BuildPrompt(
                    request,
                    Path.Combine(directory, "backup"),
                    Path.Combine(directory, "work"),
                    helperPath);
                Require(prompt.Contains("Claude Code only"),
                    "Claude-only cleanup scope missing");
                Require(prompt.Contains("Codex/ChatGPT is NOT selected"),
                    "Claude-only cleanup must explicitly exclude Codex");
                Require(prompt.Contains("wsl.exe -l -q"),
                    "WSL cleanup is not included");
                Require(prompt.Contains("VS Code settings"),
                    "VS Code cleanup is not included");
                Require(prompt.Contains("Windows Credential Manager"),
                    "Windows credential cleanup is not included");
                Require(prompt.Contains("Anthropic.ClaudeCode"),
                    "Claude Code installation is not included");
                Require(prompt.Contains("apiKeyHelper"),
                    "Claude Code connection configuration is not included");
                Require(prompt.Contains("-NoProfile -NonInteractive -ExecutionPolicy Bypass -File"),
                    "Claude apiKeyHelper must invoke PowerShell explicitly");
                Require(prompt.Contains("never a bare .ps1 path"),
                    "Bare apiKeyHelper path hang guard missing");
                Require(prompt.Contains("preserve that working version during onboarding"),
                    "Onboarding must not replace a working installed client");
                Require(!prompt.Contains("Configure ChatGPT Codex mode"),
                    "Claude-only onboarding must not configure Codex");
                Require(prompt.Contains("OpenCode is NOT selected"),
                    "Claude-only onboarding must exclude OpenCode");
                Require(prompt.Contains("T3 Code is NOT selected"),
                    "Claude-only onboarding must exclude T3");

                InstallRequest t3Request = new InstallRequest
                {
                    InstallChatGpt = false,
                    InstallClaudeCode = false,
                    InstallT3 = true,
                    ConnectionKind = ConnectionKind.ErisedAI,
                    RelayBaseUrl = ErisedRelayApi.DefaultOrigin,
                    RelayModel = ErisedRelayApi.DefaultClientModel
                };
                string t3Prompt = CodexCliOnboardingAgent.BuildPrompt(
                    t3Request,
                    Path.Combine(directory, "backup"),
                    Path.Combine(directory, "work"),
                    helperPath);
                Require(t3Prompt.Contains("T3 Code only"),
                    "T3-only cleanup scope missing");
                Require(t3Prompt.Contains("providerInstances"),
                    "T3-only must configure providerInstances");
                Require(t3Prompt.Contains(".codex-rivo"),
                    "T3-only must use isolated Codex home");
                Require(t3Prompt.Contains("Codex/ChatGPT is NOT selected"),
                    "T3-only must not rewrite default Codex");
                Require(t3Prompt.Contains("OpenCode is NOT selected"),
                    "T3-only must not configure OpenCode unless selected");
                Require(!t3Prompt.Contains("Configure ChatGPT Codex mode"),
                    "T3-only onboarding must not configure default Codex");

                InstallRequest openCodeRequest = new InstallRequest
                {
                    InstallChatGpt = false,
                    InstallClaudeCode = false,
                    InstallOpenCode = true,
                    ConnectionKind = ConnectionKind.ErisedAI,
                    RelayBaseUrl = ErisedRelayApi.DefaultOrigin,
                    RelayModel = ErisedRelayApi.DefaultClientModel
                };
                string openCodePrompt = CodexCliOnboardingAgent.BuildPrompt(
                    openCodeRequest,
                    Path.Combine(directory, "backup"),
                    Path.Combine(directory, "work"),
                    helperPath);
                Require(openCodePrompt.Contains("OpenCode only"),
                    "OpenCode-only cleanup scope missing");
                Require(openCodePrompt.Contains("provider (1.x) and providers (2.x)"),
                    "OpenCode-only must write both config shapes");
                Require(openCodePrompt.Contains("T3 Code is NOT selected"),
                    "OpenCode-only must exclude T3");

                string wingetEvent =
                    "{\"type\":\"item.started\",\"item\":{" +
                    "\"type\":\"command_execution\",\"command\":\"" +
                    "winget install Anthropic.ClaudeCode\"," +
                    "\"status\":\"in_progress\"}}";
                Require(
                    (CodexCliOnboardingAgent.DescribeCodexEvent(wingetEvent) ?? "")
                        .Contains("安装或更新客户端"),
                    "Codex CLI live activity did not describe WinGet");

                string credentialEvent =
                    "{\"type\":\"item.started\",\"item\":{" +
                    "\"type\":\"command_execution\",\"command\":\"" +
                    "cmdkey /list | Select-String Claude\"," +
                    "\"status\":\"in_progress\"}}";
                Require(
                    (CodexCliOnboardingAgent.DescribeCodexEvent(credentialEvent) ?? "")
                        .Contains("Windows 凭据"),
                    "Codex CLI live activity did not describe credential cleanup");

                Require(
                    CodexCliOnboardingAgent.DescribeCodexEvent(
                        "{\"type\":\"turn.completed\"}")
                        .Contains("返回接入结果"),
                    "Codex CLI completion activity missing");
            }
            finally
            {
                TryDelete(directory);
            }
        }

        private static void TestAuthMigrationEncryption()
        {
            AuthMigrationService.RunEncryptionSelfTest();
        }

        private static void TestUiConstruction()
        {
            using (MainForm form = new MainForm())
            {
                form.CreateControl();
                Require(form.Controls.Count >= 5, "main window did not build");
                Require(form.ClientSize.Width >= 1360, "window layout is too narrow");
                Require(form.ClientSize.Height >= 1000, "window layout is too short");
            }
            using (UninstallForm form = new UninstallForm())
            {
                form.CreateControl();
                Require(form.Controls.Count >= 8, "uninstall window did not build");
                Require(
                    form.ClientSize.Width >= 700,
                    "uninstall window layout is too narrow");
            }
            using (LauncherAccessForm form = new LauncherAccessForm())
            {
                form.CreateControl();
                Require(form.Controls.Count >= 8, "access window did not build");
                Require(
                    form.ClientSize.Width >= 760,
                    "access window layout is too narrow");
                Require(
                    form.Controls.Find("DeleteLauncherButton", true).Length == 1,
                    "access window is missing one-click delete");
                Require(
                    form.Controls.Find("LoginActivity", true).Length == 1,
                    "access window is missing animated login feedback");
            }
            using (SimpleLauncherForm form = new SimpleLauncherForm(
                new LauncherCredentials
                {
                    ApiKey = TestKey,
                    RelayBaseUrl = ErisedRelayApi.DefaultOrigin,
                    RelayModel = ErisedRelayApi.DefaultAgentModel
                }))
            {
                form.CreateControl();
                Require(form.Controls.Count >= 8, "simple launcher did not build");
                Require(
                    form.ClientSize.Width >= 820,
                    "simple launcher layout is too narrow");
                Require(
                    form.ClientSize.Height >= 680,
                    "simple launcher layout does not leave room for installation guidance");
                Require(
                    form.Controls.Find("DeleteLauncherButton", true).Length == 1,
                    "config window is missing one-click delete");
                Require(
                    form.Controls.Find("ActivityRow", true).Length == 1,
                    "config window is missing animated activity feedback");
                Require(
                    form.Controls.Find("CompletionPanel", true).Length == 1,
                    "config window is missing post-install guidance");
                Require(
                    form.Controls.Find("OpenChatGptFromCompletion", true).Length == 1 &&
                    form.Controls.Find("OpenClaudeFromCompletion", true).Length == 1 &&
                    form.Controls.Find("OpenOpenCodeFromCompletion", true).Length == 1 &&
                    form.Controls.Find("OpenT3FromCompletion", true).Length == 1,
                    "completion guidance is missing client launch actions");
                Require(
                    form.Controls.Find("ChatGptOption", true).Length == 1 &&
                    form.Controls.Find("ClaudeCodeOption", true).Length == 1 &&
                    form.Controls.Find("WorkBuddyOption", true).Length == 1 &&
                    form.Controls.Find("ConfigureButton", true).Length == 1,
                    "client selection controls are incomplete");
                LauncherSelectionUiState claudeOnly =
                    SimpleLauncherForm.BuildSelectionUiState(
                        false,
                        true,
                        false,
                        false,
                        true,
                        false);
                Require(
                    claudeOnly.ActionEnabled &&
                    !claudeOnly.HasWarning &&
                    claudeOnly.ActionText == "一键接入 Claude Code",
                    "unselected running ChatGPT incorrectly blocked Claude-only setup");
                LauncherSelectionUiState chatGptOnly =
                    SimpleLauncherForm.BuildSelectionUiState(
                        true,
                        false,
                        false,
                        false,
                        false,
                        true);
                Require(
                    chatGptOnly.ActionEnabled &&
                    !chatGptOnly.HasWarning &&
                    chatGptOnly.ActionText == "一键接入 ChatGPT",
                    "unselected running Claude incorrectly blocked ChatGPT-only setup");
                LauncherSelectionUiState empty =
                    SimpleLauncherForm.BuildSelectionUiState(
                        false,
                        false,
                        false,
                        false,
                        false,
                        false);
                Require(
                    !empty.ActionEnabled &&
                    empty.ActionText == "请选择要接入的应用",
                    "empty client selection was not handled");
                LauncherSelectionUiState runningSelected =
                    SimpleLauncherForm.BuildSelectionUiState(
                        true,
                        true,
                        false,
                        false,
                        true,
                        false);
                Require(
                    runningSelected.HasWarning &&
                    !runningSelected.ActionEnabled &&
                    runningSelected.StatusText.Contains("ChatGPT / Codex"),
                    "selected running client warning was not shown");
                LauncherSelectionUiState t3Only =
                    SimpleLauncherForm.BuildSelectionUiState(
                        false,
                        false,
                        false,
                        true,
                        false,
                        false);
                Require(
                    t3Only.ActionEnabled &&
                    !t3Only.HasWarning &&
                    t3Only.ActionText == "一键接入 T3 Code",
                    "t3-only setup was not enabled");
                LauncherSelectionUiState openCodeOnly =
                    SimpleLauncherForm.BuildSelectionUiState(
                        false,
                        false,
                        true,
                        false,
                        true,
                        true);
                Require(
                    openCodeOnly.ActionEnabled &&
                    !openCodeOnly.HasWarning &&
                    openCodeOnly.ActionText == "一键接入 OpenCode",
                    "unselected running clients incorrectly blocked OpenCode-only setup");
            }
        }

        private static void TestSystemBrowserSignIn()
        {
            string url = SiteLoginBrowser.SignInUrl();
            Uri uri;
            Require(Uri.TryCreate(url, UriKind.Absolute, out uri), "sign-in url");
            Require(
                String.Equals(uri.Host, "rivoapi.ai", StringComparison.OrdinalIgnoreCase),
                "rivo host");
            Require(uri.AbsolutePath == "/sign-in", "sign-in path");
            Require(
                String.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase),
                "https");
            string query = uri.Query ?? "";
            Require(query.IndexOf("from=launcher", StringComparison.Ordinal) >= 0, "from=launcher");
            Require(query.IndexOf("t=", StringComparison.Ordinal) >= 0, "nonce");
        }

        private static void TestAuthCallback()
        {
            string key;
            string origin;
            Require(
                LauncherAuthURL.TryParse(
                    "rivo-launcher://auth?key=sk-callback-key-123456&origin=https://api.rivoapi.ai",
                    out key,
                    out origin),
                "parse rivo callback");
            Require(key == "sk-callback-key-123456", "callback key");
            Require(origin == "https://api.rivoapi.ai", "callback origin");
            Require(
                LauncherAuthURL.TryParse(
                    "erised-launcher://auth?key=sk-callback-key-123456&origin=https://api.erisedai.com",
                    out key,
                    out origin),
                "parse legacy callback");
            Require(key == "sk-callback-key-123456", "legacy callback key");
            Require(
                !LauncherAuthURL.TryParse(
                    "https://rivoapi.ai/sign-in",
                    out key,
                    out origin),
                "ignore https");
            Require(
                !LauncherAuthURL.TryParse(
                    "rivo-launcher://auth?key=ab",
                    out key,
                    out origin),
                "reject short");
            Require(
                LauncherAuthURL.TryParse(
                    "rivo-launcher://auth?key=plain-secret-key&origin=" +
                    Uri.EscapeDataString("https://api.rivoapi.ai"),
                    out key,
                    out origin),
                "prefix sk");
            Require(key == "sk-plain-secret-key", "prefixed secret");
        }

        private static void TestRivoDefaults()
        {
            Require(
                ErisedConnection.ProductName == "Rivo Launcher",
                "product name");
            Require(
                ErisedRelayApi.DefaultOrigin == "https://api.rivoapi.ai",
                "default origin is rivo");
            Require(
                ErisedConnection.LauncherScheme == "rivo-launcher",
                "launcher scheme");
            Require(
                ErisedRelayApi.IsOfficialRelayHost("api.rivoapi.ai"),
                "rivo host is official");
            Require(
                ErisedRelayApi.IsOfficialRelayHost("api.erisedai.com"),
                "erised host stays official");
            Require(
                ErisedRelayApi.Classify("https://api.rivoapi.ai") ==
                ConnectionKind.ErisedAI,
                "classify rivo");
            Require(
                ErisedRelayApi.PreferredGPTModel(new string[]
                {
                    "claude-sonnet-5",
                    "gpt-6.1-sol",
                    "gpt-5.6-luna"
                }) == "gpt-6.1-sol",
                "prefer 6.1-sol");
            Require(
                ErisedRelayApi.PreferredClaudeModel(new string[]
                {
                    "gpt-6.1-sol",
                    "claude-opus-5",
                    "claude-sonnet-5"
                }) == "claude-sonnet-5",
                "prefer sonnet-5");
            Require(
                SiteLoginBrowser.SignInUrl() != SiteLoginBrowser.SignInUrl(),
                "nonce changes");
        }

        private static int Count(string value, string needle)
        {
            int count = 0;
            int index = 0;
            while ((index = value.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += needle.Length;
            }
            return count;
        }

        private static string NewTempDirectory(string name)
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "FastAgent-self-test-" + name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TryDelete(string directory)
        {
            try
            {
                string root = Path.GetFullPath(Path.GetTempPath());
                string resolved = Path.GetFullPath(directory);
                if (resolved.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(resolved).StartsWith(
                        "FastAgent-self-test-",
                        StringComparison.Ordinal))
                {
                    Directory.Delete(resolved, true);
                }
            }
            catch
            {
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
