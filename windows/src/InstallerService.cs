using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace FastAgent
{
    internal sealed class InstallerService
    {
        private const string ClaudeReleasesUrl = "https://downloads.claude.ai/claude-code-releases";
        private const string ClaudeWingetId = "Anthropic.ClaudeCode";
        private const string DeepSeekSetupUrl =
            "https://cdn.deepseek.com/api-docs/codex-deepseek-setup-en.ps1";
        private const string DeepSeekBalanceUrl = "https://api.deepseek.com/user/balance";
        private const decimal RecommendedFirstTopUpCny = 50m;
        private const string SetupPlaceholderKey = "sk-fastagent-setup-placeholder";
        private const int WingetNoApplicableUpgrade = -1978335189;

        private readonly Action<InstallUpdate> report;
        private readonly SecretStore secretStore;
        private readonly string homeDirectory;
        private string apiKey;
        private string launcherApiKey;
        private string launcherRelayBaseUrl;
        private string launcherRelayModel;
        private string activeStep;
        private AuthMigrationSession authMigrationSession;

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr window,
            uint message,
            UIntPtr wParam,
            string lParam,
            uint flags,
            uint timeout,
            out UIntPtr result);

        public InstallerService(Action<InstallUpdate> report)
        {
            this.report = report;
            secretStore = new SecretStore();
            homeDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }

        public SecretStore Secrets
        {
            get { return secretStore; }
        }

        public InstalledTools Run(InstallRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }
            if (!request.InstallChatGpt &&
                !request.InstallClaudeCode &&
                !request.InstallOpenCode &&
                !request.InstallT3)
            {
                throw new UserFacingException("请至少选择一个软件。");
            }

            apiKey = request.ApiKey == null
                ? String.Empty
                : request.ApiKey.Trim();
            launcherApiKey = request.LauncherApiKey == null
                ? String.Empty
                : request.LauncherApiKey.Trim();
            launcherRelayBaseUrl = request.LauncherRelayBaseUrl == null
                ? String.Empty
                : request.LauncherRelayBaseUrl.Trim();
            launcherRelayModel = request.LauncherRelayModel == null
                ? String.Empty
                : request.LauncherRelayModel.Trim();

            InstalledTools tools = new InstalledTools();
            tools.Operation = request.Operation;
            string temporaryRoot = Path.Combine(
                Path.GetTempPath(),
                "FastAgent",
                Guid.NewGuid().ToString("N"));

            try
            {
                Directory.CreateDirectory(temporaryRoot);
                if (request.Operation == SetupOperation.InstallOrUpdate)
                {
                    apiKey = null;
                    ReportStep(
                        "key",
                        StepState.Skipped,
                        "安装和更新软件不需要 API Key",
                        16);
                    RunInstallOrUpdateSteps(request, tools, temporaryRoot);
                    ReportStep(
                        "config",
                        StepState.Skipped,
                        "未执行配置，可随时使用“一键重新配置”",
                        88);
                }
                else if (request.Operation == SetupOperation.Onboard)
                {
                    RunOnboardingSteps(request, tools, temporaryRoot);
                }
                else
                {
                    RunConfigurationSteps(request, tools, temporaryRoot);
                }

                CreateLaunchers(request, tools);
                ReportStep("shortcuts", StepState.Completed, "桌面入口已准备好", 100);
                return tools;
            }
            catch (Exception exception)
            {
                if (!String.IsNullOrWhiteSpace(activeStep))
                {
                    ReportStep(activeStep, StepState.Failed, "这一步没有完成", -1);
                }
                if (exception is UserFacingException)
                {
                    throw;
                }
                throw new UserFacingException(
                    "操作没有完成。请检查网络后重试。",
                    exception);
            }
            finally
            {
                apiKey = null;
                launcherApiKey = null;
                launcherRelayBaseUrl = null;
                launcherRelayModel = null;
                TryDeleteTemporaryDirectory(temporaryRoot);
            }
        }

        private void RunInstallOrUpdateSteps(
            InstallRequest request,
            InstalledTools tools,
            string temporaryRoot)
        {
            if (request.InstallChatGpt)
            {
                RunChatGptInstall(tools, true);
            }
            else
            {
                ReportStep("chatgpt", StepState.Skipped, "未选择 ChatGPT", 38);
            }

            if (request.InstallClaudeCode)
            {
                RunClaudeInstall(temporaryRoot, tools, true);
            }
            else
            {
                ReportStep("claude", StepState.Skipped, "未选择 Claude Code", 55);
            }
            if (request.InstallOpenCode)
            {
                RunOpenCodeInstall(tools);
            }
            else
            {
                ReportStep("opencode", StepState.Skipped, "未选择 OpenCode", 66);
            }
            if (request.InstallT3)
            {
                RunT3Install(tools);
            }
            else
            {
                ReportStep("t3", StepState.Skipped, "未选择 T3 Code", 68);
            }
            if (request.InstallWorkBuddy)
            {
                ReportStep(
                    "workbuddy",
                    WorkBuddyApp.IsInstalled() ? StepState.Completed : StepState.Skipped,
                    WorkBuddyApp.IsInstalled()
                        ? "已检测到 WorkBuddy"
                        : "请先从 workbuddy.ai 安装 WorkBuddy，然后重新接入",
                    70);
            }
            else
            {
                ReportStep("workbuddy", StepState.Skipped, "未选择 WorkBuddy", 70);
            }
            RefreshInstalledTools(tools);
        }

        private void RunOnboardingSteps(
            InstallRequest request,
            InstalledTools tools,
            string temporaryRoot)
        {
            if (String.IsNullOrWhiteSpace(launcherApiKey) ||
                String.IsNullOrWhiteSpace(launcherRelayBaseUrl) ||
                String.IsNullOrWhiteSpace(launcherRelayModel))
            {
                throw new UserFacingException(
                    "启动器尚未连接，请重新完成第一步。");
            }
            authMigrationSession = null;
            List<string> tasks = BuildOnboardingTasks(request);
            ReportStep(
                "config",
                StepState.Running,
                "正在安装选中的客户端",
                2);
            try
            {
                foreach (string task in tasks)
                {
                    if (task == "migrate_auth_sources" ||
                        task == "apply_connection" ||
                        task == "prepare_chatgpt" ||
                        task == "prepare_claude" ||
                        task == "prepare_opencode" ||
                        task == "prepare_t3")
                    {
                        continue;
                    }
                    ExecuteOnboardingTask(
                        task,
                        request,
                        tools,
                        temporaryRoot);
                }

                authMigrationSession =
                    AuthMigrationService.CreateBackupOnly(
                        request,
                        delegate(string line) { LogSanitized(line); });
                authMigrationSession.CleanupPerformed = true;

                AuthMigrationService.ApplyCleanups(
                    request,
                    authMigrationSession,
                    delegate(string line) { LogSanitized(line); });

                if (request.InstallChatGpt)
                {
                    ExecuteOnboardingTask(
                        "prepare_chatgpt",
                        request,
                        tools,
                        temporaryRoot);
                }
                if (request.InstallClaudeCode)
                {
                    ExecuteOnboardingTask(
                        "prepare_claude",
                        request,
                        tools,
                        temporaryRoot);
                }
                if (request.InstallOpenCode)
                {
                    ExecuteOnboardingTask(
                        "prepare_opencode",
                        request,
                        tools,
                        temporaryRoot);
                }
                if (request.InstallT3)
                {
                    ExecuteOnboardingTask(
                        "prepare_t3",
                        request,
                        tools,
                        temporaryRoot);
                }
                ExecuteOnboardingTask(
                    "apply_connection",
                    request,
                    tools,
                    temporaryRoot);
            }
            catch
            {
                if (authMigrationSession != null &&
                    authMigrationSession.CleanupPerformed)
                {
                    try
                    {
                        AuthMigrationService.Restore(
                            authMigrationSession,
                            Log);
                        tools.Warnings.Add(
                            "接入失败，已自动恢复迁移前的配置、登录缓存和环境变量。");
                    }
                    catch (Exception restoreException)
                    {
                        Log(
                            "自动恢复失败：" + restoreException.Message +
                            "。备份目录：" +
                            authMigrationSession.BackupDirectory);
                    }
                }
                throw;
            }

            RefreshInstalledTools(tools);
        }

        private List<string> BuildOnboardingTasks(InstallRequest request)
        {
            List<string> tasks = new List<string>();
            tasks.Add("scan_environment");
            tasks.Add("validate_connection");
            tasks.Add("cleanup_launcher_conflicts");
            if (request.InstallChatGpt)
            {
                tasks.Add("prepare_chatgpt");
            }
            if (request.InstallClaudeCode)
            {
                tasks.Add("prepare_claude");
            }
            if (request.InstallOpenCode)
            {
                tasks.Add("prepare_opencode");
            }
            if (request.InstallT3)
            {
                tasks.Add("prepare_t3");
            }
            tasks.Add("migrate_auth_sources");
            tasks.Add("apply_connection");
            return tasks;
        }

        private void ExecuteOnboardingTask(
            string task,
            InstallRequest request,
            InstalledTools tools,
            string temporaryRoot)
        {
            if (task == "scan_environment")
            {
                ReportStep(
                    "config",
                    StepState.Running,
                    "正在扫描本机客户端和旧登录冲突",
                    2);
                OnboardingScanResult scan = OnboardingScanner.Scan(request);
                Log("自动接入扫描结果：" + Environment.NewLine + scan.Summary);
                tools.Warnings.AddRange(scan.Warnings);
                return;
            }
            if (task == "validate_connection")
            {
                ValidateAndStoreConnection(request);
                ReportStep(
                    "config",
                    StepState.Pending,
                    "软件准备完成后将自动写入连接配置",
                    18);
                return;
            }
            if (task == "cleanup_launcher_conflicts")
            {
                ReportStep(
                    "config",
                    StepState.Running,
                    "正在清理旧版启动器和冲突配置",
                    20);
                RemoveLegacyCodexCli(tools.Warnings);
                return;
            }
            if (task == "migrate_auth_sources")
            {
                if (authMigrationSession != null &&
                    authMigrationSession.CleanupPerformed)
                {
                    return;
                }
                ReportStep(
                    "config",
                    StepState.Running,
                    "正在备份并清理旧登录、鉴权缓存和冲突变量",
                    22);
                authMigrationSession = AuthMigrationService.CleanAndMigrate(
                    request,
                    delegate(string line) { LogSanitized(line); });
                return;
            }
            if (task == "prepare_chatgpt")
            {
                RunChatGptInstall(tools, false);
                return;
            }
            if (task == "prepare_claude")
            {
                RunClaudeInstall(temporaryRoot, tools, false);
                return;
            }
            if (task == "prepare_opencode")
            {
                RunOpenCodeInstall(tools);
                return;
            }
            if (task == "prepare_t3")
            {
                RunT3Install(tools);
                return;
            }
            if (task == "apply_connection")
            {
                RefreshInstalledTools(tools);
                ConfigureTools(request, tools, temporaryRoot);
                ConnectionProfileStore.Save(new ConnectionProfile
                {
                    ConnectionVersion = ErisedConnection.ProfileVersion,
                    ConnectionKind = request.ConnectionKind,
                    UseCustomRelay = request.UseCustomRelay,
                    RelayBaseUrl = request.RelayBaseUrl,
                    RelayModel = request.RelayModel,
                    ClaudeModel = request.ClaudeModel
                });
                return;
            }
            throw new UserFacingException("接入任务请求了未知步骤：" + task);
        }

        private void RunConfigurationSteps(
            InstallRequest request,
            InstalledTools tools,
            string temporaryRoot)
        {
            EnsureSelectedToolsAreInstalled(request);
            ValidateAndStoreConnection(request);

            ReportStep("chatgpt", StepState.Skipped, "配置时不需要下载软件", 38);
            ReportStep("claude", StepState.Skipped, "配置时不需要下载软件", 62);
            ConfigureTools(request, tools, temporaryRoot);
            ConnectionProfileStore.Save(new ConnectionProfile
            {
                ConnectionVersion = ErisedConnection.ProfileVersion,
                ConnectionKind = request.ConnectionKind,
                UseCustomRelay = request.UseCustomRelay,
                RelayBaseUrl = request.RelayBaseUrl,
                RelayModel = request.RelayModel
            });
        }

        private void ValidateAndStoreConnection(InstallRequest request)
        {
            if (request.ConnectionKind == ConnectionKind.CustomRelay)
            {
                ValidateCustomRelay(request);
            }
            else if (request.ConnectionKind == ConnectionKind.DeepSeekOfficial)
            {
                RunKeyValidation();
            }
            else
            {
                ValidateErisedRelay(request);
            }
            secretStore.Save(apiKey);
            string helperText = secretStore.RunTokenHelper();
            if (!String.Equals(helperText, apiKey, StringComparison.Ordinal))
            {
                throw new UserFacingException(
                    "本机加密密钥验证失败，请重新输入 API Key。");
            }
            helperText = null;
        }

        private void EnsureSelectedToolsAreInstalled(InstallRequest request)
        {
            if (request.InstallChatGpt && !ChatGptApp.Detect().IsInstalled)
            {
                throw new UserFacingException(
                    "Codex CLI 未能安装 ChatGPT 桌面版，请检查安装日志后重试。");
            }
            if (request.InstallClaudeCode && String.IsNullOrWhiteSpace(ResolveClaudePath()))
            {
                throw new UserFacingException(
                    "Codex CLI 未能安装 Claude Code，请检查安装日志后重试。");
            }
        }

        private void VerifyConfiguredClients(InstallRequest request)
        {
            string codexBaseUrl;
            string claudeBaseUrl;
            string codexModel;
            string claudeModel;
            GetClientConnection(
                request,
                out codexBaseUrl,
                out claudeBaseUrl,
                out codexModel,
                out claudeModel);

            if (request.InstallChatGpt)
            {
                string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(codexHome))
                {
                    codexHome = ReadUserEnvironment("CODEX_HOME");
                }
                if (String.IsNullOrWhiteSpace(codexHome))
                {
                    codexHome = Path.Combine(homeDirectory, ".codex");
                }
                string configPath = Path.Combine(codexHome, "config.toml");
                if (!File.Exists(configPath))
                {
                    throw new UserFacingException(
                        "Codex CLI 报告成功，但没有找到 ChatGPT Codex 配置。");
                }
                string config = File.ReadAllText(configPath, Encoding.UTF8);
                if (!config.Contains(codexBaseUrl) ||
                    !config.Contains(codexModel) ||
                    !ContainsConfigPath(config, secretStore.TokenHelperPath))
                {
                    throw new UserFacingException(
                        "Codex CLI 没有把 ChatGPT Codex 配置完整写入。");
                }
            }

            if (request.InstallClaudeCode)
            {
                string claudeHome = Environment.GetEnvironmentVariable(
                    "CLAUDE_CONFIG_DIR");
                if (String.IsNullOrWhiteSpace(claudeHome))
                {
                    claudeHome = ReadUserEnvironment("CLAUDE_CONFIG_DIR");
                }
                if (String.IsNullOrWhiteSpace(claudeHome))
                {
                    claudeHome = Path.Combine(homeDirectory, ".claude");
                }
                string settingsPath = Path.Combine(claudeHome, "settings.json");
                if (!File.Exists(settingsPath))
                {
                    throw new UserFacingException(
                        "Codex CLI 报告成功，但没有找到 Claude Code 配置。");
                }
                Dictionary<string, object> settings =
                    new JavaScriptSerializer().DeserializeObject(
                        File.ReadAllText(settingsPath, Encoding.UTF8))
                    as Dictionary<string, object>;
                Dictionary<string, object> environment =
                    settings != null && settings.ContainsKey("env")
                        ? settings["env"] as Dictionary<string, object>
                        : null;
                string apiKeyHelper =
                    settings != null && settings.ContainsKey("apiKeyHelper")
                        ? Convert.ToString(settings["apiKeyHelper"])
                        : null;
                if (environment == null ||
                    !environment.ContainsKey("ANTHROPIC_BASE_URL") ||
                    !environment.ContainsKey("ANTHROPIC_MODEL") ||
                    Convert.ToString(environment["ANTHROPIC_BASE_URL"]) !=
                        claudeBaseUrl ||
                    Convert.ToString(environment["ANTHROPIC_MODEL"]) !=
                        claudeModel ||
                    String.IsNullOrWhiteSpace(apiKeyHelper) ||
                    !apiKeyHelper.Contains(secretStore.TokenHelperPath))
                {
                    throw new UserFacingException(
                        "Codex CLI 没有把 Claude Code 连接配置完整写入。");
                }
            }

            if (request.InstallOpenCode)
            {
                string configPath = OpenCodeApp.ConfigPath(homeDirectory);
                if (!File.Exists(configPath))
                {
                    throw new UserFacingException(
                        "接入完成，但没有找到 OpenCode 配置。");
                }
                string config = File.ReadAllText(configPath, Encoding.UTF8);
                if (!config.Contains(codexBaseUrl) || !config.Contains("\"provider\""))
                {
                    throw new UserFacingException("OpenCode 连接配置没有写完整。");
                }
            }

            if (request.InstallT3)
            {
                string settingsPath = T3CodeApp.SettingsPath(homeDirectory);
                if (!File.Exists(settingsPath))
                {
                    throw new UserFacingException("接入完成，但没有找到 T3 Code 配置。");
                }
                string settings = File.ReadAllText(settingsPath, Encoding.UTF8);
                if (!settings.Contains("\"rivo-claude\"") ||
                    !settings.Contains("\"rivo-codex\""))
                {
                    throw new UserFacingException("T3 Code 连接配置没有写完整。");
                }
                if (request.InstallOpenCode && !settings.Contains("\"rivo-opencode\""))
                {
                    throw new UserFacingException("T3 Code 没有写入 OpenCode 实例。");
                }
                string rivoCodexPath = Path.Combine(
                    T3CodeApp.RivoCodexHome(homeDirectory),
                    "config.toml");
                if (!File.Exists(rivoCodexPath) ||
                    !File.ReadAllText(rivoCodexPath, Encoding.UTF8).Contains(codexBaseUrl))
                {
                    throw new UserFacingException("T3 Code 的隔离 Codex 配置没有写完整。");
                }
            }
        }

        private static bool ContainsConfigPath(string content, string path)
        {
            return content.Contains(path) ||
                content.Contains(path.Replace("\\", "\\\\"));
        }

        private static string ReadUserEnvironment(string name)
        {
            try
            {
                using (RegistryKey environment = Registry.CurrentUser.OpenSubKey(
                    "Environment"))
                {
                    if (environment == null)
                    {
                        return null;
                    }
                    object value = environment.GetValue(
                        name,
                        null,
                        RegistryValueOptions.DoNotExpandEnvironmentNames);
                    return value == null ? null : Convert.ToString(value);
                }
            }
            catch
            {
                return null;
            }
        }

        private static void GetClientConnection(
            InstallRequest request,
            out string codexBaseUrl,
            out string claudeBaseUrl,
            out string codexModel,
            out string claudeModel)
        {
            if (request.ConnectionKind == ConnectionKind.DeepSeekOfficial)
            {
                codexBaseUrl = "https://api.deepseek.com/v1";
                claudeBaseUrl = "https://api.deepseek.com/anthropic";
                codexModel = "deepseek-chat";
                claudeModel = "deepseek-flash";
                return;
            }
            if (request.ConnectionKind == ConnectionKind.ErisedAI)
            {
                codexBaseUrl = ErisedRelayApi.OpenAiBase(request.RelayBaseUrl);
                claudeBaseUrl = ErisedRelayApi.NormalizeOrigin(
                    request.RelayBaseUrl);
                codexModel = request.RelayModel;
                claudeModel = String.IsNullOrWhiteSpace(request.ClaudeModel)
                    ? ErisedRelayApi.DefaultClaudeModel
                    : request.ClaudeModel;
                return;
            }
            codexBaseUrl = request.RelayBaseUrl;
            claudeBaseUrl = request.RelayBaseUrl;
            codexModel = request.RelayModel;
            claudeModel = request.RelayModel;
        }

        private void RunKeyValidation()
        {
            activeStep = "key";
            ReportStep("key", StepState.Running, "正在连接 DeepSeek 官方接口", 4);
            if (!SecretStore.IsPlausibleKey(apiKey))
            {
                throw new UserFacingException("API Key 格式不正确，请粘贴完整的 sk- 开头 Key。");
            }

            string failure = null;
            string balanceDetail = null;
            try
            {
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(25);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("FastAgent/1.0");
                    client.DefaultRequestHeaders.Authorization =
                        new AuthenticationHeaderValue("Bearer", apiKey);
                    HttpResponseMessage response = client.GetAsync(DeepSeekBalanceUrl).GetAwaiter().GetResult();
                    if (!response.IsSuccessStatusCode)
                    {
                        if ((int)response.StatusCode == 401 || (int)response.StatusCode == 403)
                        {
                            failure = "API Key 无效，或这个 Key 没有模型权限。";
                        }
                        else if ((int)response.StatusCode == 429)
                        {
                            failure = "DeepSeek 接口请求太频繁，请稍后再试。";
                        }
                        else
                        {
                            failure = "DeepSeek 暂时无法验证 Key，请稍后重试。";
                        }
                    }
                    else
                    {
                        string json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        Dictionary<string, object> root = ParseJsonObject(
                            json,
                            "DeepSeek 返回的余额信息格式不正确。");
                        bool available = root.ContainsKey("is_available") &&
                            Convert.ToBoolean(
                                root["is_available"],
                                System.Globalization.CultureInfo.InvariantCulture);
                        decimal displayedBalance = 0m;
                        decimal toppedUpBalance = 0m;
                        bool foundBalance = false;
                        IEnumerable balanceInfos = root.ContainsKey("balance_infos")
                            ? root["balance_infos"] as IEnumerable
                            : null;
                        if (balanceInfos != null)
                        {
                            foreach (object rawInfo in balanceInfos)
                            {
                                Dictionary<string, object> info =
                                    rawInfo as Dictionary<string, object>;
                                if (info == null)
                                {
                                    continue;
                                }
                                string itemCurrency = info.ContainsKey("currency")
                                    ? Convert.ToString(info["currency"])
                                    : null;
                                decimal total;
                                decimal toppedUp = 0m;
                                if (itemCurrency == "CNY" &&
                                    info.ContainsKey("total_balance") &&
                                    Decimal.TryParse(
                                        Convert.ToString(info["total_balance"]),
                                        System.Globalization.NumberStyles.Number,
                                        System.Globalization.CultureInfo.InvariantCulture,
                                        out total))
                                {
                                    displayedBalance = total;
                                    if (info.ContainsKey("topped_up_balance"))
                                    {
                                        Decimal.TryParse(
                                            Convert.ToString(info["topped_up_balance"]),
                                            System.Globalization.NumberStyles.Number,
                                            System.Globalization.CultureInfo.InvariantCulture,
                                            out toppedUp);
                                    }
                                    toppedUpBalance = toppedUp;
                                    foundBalance = true;
                                    break;
                                }
                            }
                        }

                        if (!available || !foundBalance || displayedBalance <= 0m)
                        {
                            failure = "API Key 有效，但账户当前余额不可用于调用。请先到 DeepSeek 官方页面充值。";
                        }
                        else
                        {
                            bool activated = HasActivation();
                            if (!activated && toppedUpBalance < RecommendedFirstTopUpCny)
                            {
                                failure =
                                    "首次安装需要先充值至少 ¥50。当前充值余额为 ¥" +
                                    Math.Round(toppedUpBalance, 2).ToString(
                                        "0.00",
                                        System.Globalization.CultureInfo.InvariantCulture) +
                                    "；下载和配置本身不会扣额度。";
                            }
                            else
                            {
                                if (!activated)
                                {
                                    WriteActivation();
                                    activated = true;
                                }
                                string amount = Math.Round(displayedBalance, 2)
                                    .ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                                balanceDetail = "Key 验证通过，当前余额 ¥" + amount;
                                if (activated)
                                {
                                    balanceDetail += "；首次使用资格已开通";
                                }
                            }
                        }
                    }
                }
            }
            catch (TaskCanceledException)
            {
                failure = "连接 DeepSeek 超时，请检查网络后重试。";
            }
            catch (HttpRequestException)
            {
                failure = "无法连接 DeepSeek，请检查网络或代理设置后重试。";
            }

            if (failure != null)
            {
                throw new UserFacingException(failure);
            }

            ReportStep("key", StepState.Completed, balanceDetail, 16);
            Log(
                "API Key 与账户余额验证通过。余额查询不会扣除 DeepSeek 额度；" +
                "密钥将使用 Windows 当前用户加密保存。");
        }

        private void ValidateErisedRelay(InstallRequest request)
        {
            activeStep = "key";
            ReportStep(
                "key",
                StepState.Running,
                "正在验证 Rivo 中转站 Key",
                4);
            string origin = String.IsNullOrWhiteSpace(request.RelayBaseUrl)
                ? ErisedRelayApi.DefaultOrigin
                : request.RelayBaseUrl;
            string model = String.IsNullOrWhiteSpace(request.RelayModel)
                ? ErisedRelayApi.DefaultModel
                : request.RelayModel;
            ErisedRelayApi.Validate(
                apiKey,
                origin,
                model);
            request.RelayBaseUrl = ErisedRelayApi.NormalizeOrigin(origin);
            request.RelayModel = model.Trim();

            ReportStep(
                "key",
                StepState.Completed,
                "Rivo Key 验证通过",
                16);
            Log(
                "Rivo 中转站 Key 验证通过。" +
                "Codex 与 Claude Code 将使用客户端模型：" +
                request.RelayModel +
                "。");
        }

        private void ValidateCustomRelay(InstallRequest request)
        {
            activeStep = "key";
            ReportStep("key", StepState.Running, "正在检查中转站配置", 4);
            if (!SecretStore.IsPlausibleRelayKey(apiKey))
            {
                throw new UserFacingException("中转站 Key 不完整，请重新复制后再试。");
            }

            string urlError;
            string normalizedUrl = RelayConfigValidator.NormalizeBaseUrl(
                request.RelayBaseUrl,
                out urlError);
            if (!String.IsNullOrWhiteSpace(urlError))
            {
                throw new UserFacingException(urlError);
            }
            string modelError;
            string normalizedModel = RelayConfigValidator.NormalizeModel(
                request.RelayModel,
                out modelError);
            if (!String.IsNullOrWhiteSpace(modelError))
            {
                throw new UserFacingException(modelError);
            }

            request.RelayBaseUrl = normalizedUrl;
            request.RelayModel = normalizedModel;
            ReportStep("key", StepState.Completed, "中转站配置已检查", 16);
            Log(
                "中转站配置已检查：服务地址 " + normalizedUrl +
                "，模型 " + normalizedModel +
                "。Key 将使用 Windows 当前用户加密保存。");
        }

        private string ActivationPath
        {
            get
            {
                return Path.Combine(secretStore.BaseDirectory, "activation.txt");
            }
        }

        private bool HasActivation()
        {
            if (File.Exists(ActivationPath))
            {
                return true;
            }

            try
            {
                ChatGptAppInfo chatGpt = ChatGptApp.Detect();
                string claudePath = ToolLocator.FindClaude();
                string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(codexHome))
                {
                    codexHome = Path.Combine(homeDirectory, ".codex");
                }
                string codexConfigPath = Path.Combine(codexHome, "config.toml");
                string claudeSettingsPath = Path.Combine(homeDirectory, ".claude", "settings.json");
                bool configured =
                    chatGpt.IsInstalled &&
                    !String.IsNullOrWhiteSpace(claudePath) &&
                    File.Exists(codexConfigPath) &&
                    File.ReadAllText(codexConfigPath).IndexOf(
                        "[model_providers.deepseek.auth]",
                        StringComparison.Ordinal) >= 0 &&
                    File.Exists(claudeSettingsPath) &&
                    File.ReadAllText(claudeSettingsPath).IndexOf(
                        "https://api.deepseek.com/anthropic",
                        StringComparison.Ordinal) >= 0;
                if (configured)
                {
                    WriteActivation();
                    Log("检测到本机已完成过 Rivo Launcher 配置，已沿用首次使用资格。");
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private void WriteActivation()
        {
            Directory.CreateDirectory(secretStore.BaseDirectory);
            File.WriteAllText(
                ActivationPath,
                "activated_at=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                Environment.NewLine +
                "product=FastAgent" + Environment.NewLine +
                "minimum_topup_cny=50" + Environment.NewLine,
                new UTF8Encoding(false));
        }

        private void RunChatGptInstall(
            InstalledTools tools,
            bool updateExisting)
        {
            activeStep = "chatgpt";
            ChatGptAppInfo installed = ChatGptApp.Detect();
            if (installed.IsInstalled && !updateExisting)
            {
                Log("已检测到 ChatGPT 桌面版，保留当前版本并继续配置。");
                ReportStep(
                    "chatgpt",
                    StepState.Completed,
                    "已检测到 ChatGPT 桌面版",
                    38);
                return;
            }
            ReportStep(
                "chatgpt",
                StepState.Running,
                installed.IsInstalled
                    ? "正在检查 ChatGPT 桌面版更新"
                    : "正在准备安装 ChatGPT 桌面版",
                20);

            string winget = ToolLocator.FindWinget();
            if (String.IsNullOrWhiteSpace(winget))
            {
                if (installed.IsInstalled)
                {
                    tools.Warnings.Add(
                        "未找到 Windows 应用安装器，无法检查 ChatGPT 更新，已继续使用当前版本。");
                    Log("未找到 WinGet，已保留当前 ChatGPT 版本。");
                    ReportStep(
                        "chatgpt",
                        StepState.Completed,
                        "继续使用已安装的 ChatGPT",
                        38);
                    return;
                }

                ChatGptApp.OpenOfficialDownloadPage();
                throw new UserFacingException(
                    "当前电脑缺少 Windows 应用安装器，已打开 ChatGPT 官方下载页。请完成安装后返回重试。");
            }

            string verb = installed.IsInstalled ? "upgrade" : "install";
            string arguments =
                verb + " --id " + ChatGptApp.WingetId +
                " --exact --source winget --silent " +
                "--accept-package-agreements --accept-source-agreements " +
                "--disable-interactivity --nowarn";
            ReportStep(
                "chatgpt",
                StepState.Running,
                installed.IsInstalled
                    ? "正在更新 ChatGPT 桌面版"
                    : "正在安装 ChatGPT 桌面版，下载约 1 GB",
                24);

            ProcessResult result;
            try
            {
                result = ProcessRunner.Run(
                    winget,
                    arguments,
                    null,
                    delegate(string line) { LogSanitized(line); },
                    TimeSpan.FromMinutes(40));
            }
            catch (Exception exception)
            {
                if (installed.IsInstalled)
                {
                    tools.Warnings.Add(
                        "ChatGPT 更新检查没有完成，已继续使用当前版本：" +
                        exception.Message);
                    Log("ChatGPT 更新检查失败，继续使用现有版本：" + exception.Message);
                    ReportStep(
                        "chatgpt",
                        StepState.Completed,
                        "继续使用已安装的 ChatGPT",
                        38);
                    return;
                }
                throw new UserFacingException(
                    "ChatGPT 桌面版安装没有完成，请检查网络后重试。",
                    exception);
            }

            ChatGptAppInfo current = ChatGptApp.DetectAfterInstall();
            if (!current.IsInstalled)
            {
                if (installed.IsInstalled)
                {
                    tools.Warnings.Add(
                        "无法重新读取 ChatGPT 版本，已继续使用安装前的可用版本。");
                    Log("安装器已结束，但暂时没有读取到新的 ChatGPT 版本。");
                    ReportStep(
                        "chatgpt",
                        StepState.Completed,
                        "继续使用已安装的 ChatGPT",
                        38);
                    return;
                }

                string message = LastUsefulLine(
                    result.StandardError,
                    result.StandardOutput);
                throw new UserFacingException(
                    "ChatGPT 桌面版没有安装成功。" +
                    (String.IsNullOrWhiteSpace(message) ? "" : " " + message));
            }

            string currentVersion = "ChatGPT " + current.Version;
            if (installed.IsInstalled &&
                String.Equals(installed.Version, current.Version, StringComparison.Ordinal))
            {
                if (result.ExitCode != 0 &&
                    result.ExitCode != WingetNoApplicableUpgrade)
                {
                    tools.Warnings.Add(
                        "ChatGPT 更新检查未完成，已继续使用当前版本 " +
                        currentVersion + "。");
                    Log("ChatGPT 没有可用更新，继续使用 " + currentVersion + "。");
                    ReportStep(
                        "chatgpt",
                        StepState.Completed,
                        "ChatGPT 已是最新版本",
                        38);
                }
                else
                {
                    Log("ChatGPT " + current.Version + " 已是最新版本。");
                    ReportStep(
                        "chatgpt",
                        StepState.Completed,
                        "ChatGPT 已是最新版本",
                        38);
                }
                return;
            }

            Log("已安装 " + currentVersion + "。");
            ReportStep(
                "chatgpt",
                StepState.Completed,
                installed.IsInstalled
                    ? "ChatGPT 桌面版更新完成"
                    : "ChatGPT 桌面版安装完成",
                38);
        }

        private bool TryInstallClaudeWithWinget()
        {
            string winget = ToolLocator.FindWinget();
            if (String.IsNullOrWhiteSpace(winget))
            {
                return false;
            }

            string existingPath = ResolveClaudePath();
            bool isInstalled = !String.IsNullOrWhiteSpace(existingPath);
            string verb = isInstalled ? "upgrade" : "install";
            string arguments =
                verb + " --id " + ClaudeWingetId +
                " --exact --source winget --silent " +
                "--accept-package-agreements --accept-source-agreements " +
                "--disable-interactivity --nowarn";
            ReportStep(
                "claude",
                StepState.Running,
                isInstalled
                    ? "正在通过 Windows 应用安装器更新 Claude Code"
                    : "正在通过 Windows 应用安装器安装 Claude Code",
                48);

            ProcessResult result;
            try
            {
                result = ProcessRunner.Run(
                    winget,
                    arguments,
                    null,
                    delegate(string line) { LogSanitized(line); },
                    TimeSpan.FromMinutes(25));
            }
            catch (Exception exception)
            {
                Log("WinGet 安装 Claude Code 失败，准备切换直连下载：" +
                    exception.Message);
                return false;
            }

            Thread.Sleep(800);
            string installedPath = ResolveClaudePath();
            if ((result.ExitCode == 0 ||
                 result.ExitCode == WingetNoApplicableUpgrade) &&
                !String.IsNullOrWhiteSpace(installedPath))
            {
                EnsureLocalBinOnPath();
                string version = ReadVersion(installedPath);
                Log("已通过 WinGet 完成 Claude Code 安装或更新" +
                    (String.IsNullOrWhiteSpace(version) ? "。" : "：" + version + "。"));
                ReportStep(
                    "claude",
                    StepState.Completed,
                    isInstalled
                        ? "Claude Code 更新完成"
                        : "Claude Code 安装完成",
                    62);
                return true;
            }

            string message = LastUsefulLine(result.StandardError, result.StandardOutput);
            Log("WinGet 安装 Claude Code 未成功" +
                (String.IsNullOrWhiteSpace(message) ? "。" : "：" + message));
            return false;
        }

        private void RunClaudeInstall(
            string temporaryRoot,
            InstalledTools tools,
            bool updateExisting)
        {
            activeStep = "claude";
            if (!updateExisting)
            {
                string existingPath = ResolveClaudePath();
                string existingVersion = ReadVersion(existingPath);
                if (!String.IsNullOrWhiteSpace(existingPath) &&
                    !String.IsNullOrWhiteSpace(existingVersion))
                {
                    EnsureLocalBinOnPath();
                    Log(
                        "已检测到 Claude Code " + existingVersion +
                        "，保留当前版本并继续配置。");
                    ReportStep(
                        "claude",
                        StepState.Completed,
                        "已检测到 Claude Code",
                        62);
                    return;
                }
            }
            if (TryInstallClaudeWithWinget())
            {
                return;
            }

            ReportStep("claude", StepState.Running, "正在连接 Claude 官方下载源", 42);

            string version;
            try
            {
                version = DownloadText(ClaudeReleasesUrl + "/latest").Trim();
            }
            catch (UserFacingException exception)
            {
                string existingPath = ResolveClaudePath();
                if (!String.IsNullOrWhiteSpace(existingPath))
                {
                    string existingVersion = ReadVersion(existingPath);
                    tools.Warnings.Add(
                        "无法连接 Claude 官方更新源，已继续使用当前安装的 Claude Code" +
                        (String.IsNullOrWhiteSpace(existingVersion)
                            ? "。"
                            : " " + existingVersion + "。"));
                    Log("Claude Code 更新检查失败，继续使用现有版本：" +
                        exception.Message);
                    EnsureLocalBinOnPath();
                    ReportStep(
                        "claude",
                        StepState.Completed,
                        "继续使用已安装的 Claude Code",
                        62);
                    return;
                }
                throw new UserFacingException(
                    "无法连接 Claude 官方下载源。请检查系统时间是否准确，" +
                    "暂时关闭代理、VPN 或网络加速器后重试；" +
                    "如果使用公司网络，请确认允许访问 downloads.claude.ai。",
                    exception);
            }
            if (!Regex.IsMatch(version, @"^[0-9]+\.[0-9]+\.[0-9]+"))
            {
                throw new UserFacingException("无法读取 Claude Code 最新版本，请稍后重试。");
            }

            string installedPath = ResolveClaudePath();
            string installedVersion = ReadVersion(installedPath);
            if (!String.IsNullOrWhiteSpace(installedVersion) &&
                installedVersion.Contains(version))
            {
                EnsureLocalBinOnPath();
                Log("Claude Code " + version + " 已是最新版本，跳过重复下载。");
                ReportStep("claude", StepState.Completed, "Claude Code 已是最新版本", 62);
                return;
            }

            string platform =
                String.Equals(
                    Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),
                    "ARM64",
                    StringComparison.OrdinalIgnoreCase)
                ? "win32-arm64"
                : "win32-x64";
            string manifestUrl = ClaudeReleasesUrl + "/" + version + "/manifest.json";
            Dictionary<string, object> manifest = ParseJsonObject(
                DownloadText(manifestUrl),
                "Claude Code 版本信息格式不正确。");
            Dictionary<string, object> platforms =
                manifest["platforms"] as Dictionary<string, object>;
            if (platforms == null)
            {
                throw new UserFacingException("Claude Code 官方版本信息缺少平台数据。");
            }
            Dictionary<string, object> platformInfo =
                platforms[platform] as Dictionary<string, object>;
            if (platformInfo == null ||
                !platformInfo.ContainsKey("checksum") ||
                !platformInfo.ContainsKey("size"))
            {
                throw new UserFacingException("当前 Windows 架构没有可用的 Claude Code 安装包。");
            }

            string expectedChecksum = Convert.ToString(
                platformInfo["checksum"],
                System.Globalization.CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            long expectedSize = Convert.ToInt64(
                platformInfo["size"],
                System.Globalization.CultureInfo.InvariantCulture);
            string downloadDirectory = Path.Combine(homeDirectory, ".claude", "downloads");
            Directory.CreateDirectory(downloadDirectory);
            string binaryPath = Path.Combine(
                downloadDirectory,
                "claude-" + version + "-" + platform + ".exe");
            string downloadUrl =
                ClaudeReleasesUrl + "/" + version + "/" + platform + "/claude.exe";

            Log("Claude Code 最新版本：" + version + "（" +
                Math.Round(expectedSize / 1024.0 / 1024.0, 1) + " MB）");
            if (File.Exists(binaryPath) && GetFileLength(binaryPath) == expectedSize)
            {
                string existingChecksum = ComputeSha256(binaryPath);
                if (String.Equals(existingChecksum, expectedChecksum, StringComparison.OrdinalIgnoreCase))
                {
                    Log("发现已下载完成的 Claude Code 安装包，直接继续安装。");
                }
                else
                {
                    File.Delete(binaryPath);
                }
            }

            if (!File.Exists(binaryPath) || GetFileLength(binaryPath) != expectedSize)
            {
                DownloadClaudeBinary(downloadUrl, binaryPath, expectedSize, version);
            }

            string checksum = ComputeSha256(binaryPath);
            if (!String.Equals(checksum, expectedChecksum, StringComparison.OrdinalIgnoreCase))
            {
                throw new UserFacingException(
                    "Claude Code 安装包校验失败，文件可能没有下载完整。请重试，应用会继续使用已下载部分。");
            }

            ReportStep("claude", StepState.Running, "下载完成，正在安装 Claude Code", 61);
            ProcessResult result = ProcessRunner.Run(
                binaryPath,
                "install latest",
                null,
                delegate(string line) { LogSanitized(line); },
                TimeSpan.FromMinutes(8));
            if (result.ExitCode != 0)
            {
                string message = LastUsefulLine(result.StandardError, result.StandardOutput);
                throw new UserFacingException(
                    "Claude Code 安装没有完成。" +
                    (String.IsNullOrWhiteSpace(message) ? "" : " " + message));
            }

            if (String.IsNullOrWhiteSpace(ResolveClaudePath()))
            {
                throw new UserFacingException(
                    "Claude Code 安装器已结束，但没有找到启动文件。请重试。");
            }
            EnsureLocalBinOnPath();
            try
            {
                File.Delete(binaryPath);
            }
            catch
            {
            }
            ReportStep("claude", StepState.Completed, "Claude Code 最新版本安装完成", 62);
        }

        private void RunOpenCodeInstall(InstalledTools tools)
        {
            activeStep = "opencode";
            ReportStep("opencode", StepState.Running, "正在下载 OpenCode", 64);
            try
            {
                OpenCodeApp.InstallOrUpdate(delegate(string line) { Log(line); });
                EnsureLocalBinOnPath();
                ReportStep("opencode", StepState.Completed, "OpenCode 已就绪", 66);
            }
            catch (Exception exception)
            {
                tools.Warnings.Add("无法下载 OpenCode：" + exception.Message);
                Log(exception.Message);
                ReportStep("opencode", StepState.Skipped, "已跳过下载 OpenCode", 66);
            }
        }

        private void RunT3Install(InstalledTools tools)
        {
            activeStep = "t3";
            ReportStep("t3", StepState.Running, "正在下载 T3 Code", 67);
            try
            {
                T3CodeApp.InstallOrUpdate(delegate(string line) { Log(line); });
                EnsureLocalBinOnPath();
                ReportStep("t3", StepState.Completed, "T3 Code 已就绪", 69);
            }
            catch (Exception exception)
            {
                tools.Warnings.Add("无法下载 T3 Code：" + exception.Message);
                Log(exception.Message);
                ReportStep("t3", StepState.Skipped, "已跳过下载 T3 Code", 69);
            }
        }

        private void ConfigureTools(
            InstallRequest request,
            InstalledTools tools,
            string temporaryRoot)
        {
            activeStep = "config";
            ReportStep(
                "config",
                StepState.Running,
                request.ConnectionKind == ConnectionKind.CustomRelay
                    ? "正在写入高级中转站配置"
                    : request.ConnectionKind == ConnectionKind.DeepSeekOfficial
                        ? "正在写入 DeepSeek 官方配置"
                        : "正在写入 Rivo 配置",
                70);

            if (request.InstallChatGpt)
            {
                string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(codexHome))
                {
                    codexHome = Path.Combine(homeDirectory, ".codex");
                }
                Directory.CreateDirectory(codexHome);
                string configPath = Path.Combine(codexHome, "config.toml");

                if (request.ConnectionKind == ConnectionKind.CustomRelay)
                {
                    CodexConfigPatcher.ApplyRelay(
                        configPath,
                        secretStore.TokenHelperPath,
                        request.RelayBaseUrl,
                        request.RelayModel,
                        Path.Combine(
                            secretStore.BaseDirectory,
                            "backups",
                            "codex-relay"));
                    Log(
                        "ChatGPT 的 Codex 模式已配置为自定义中转站，模型：" +
                        request.RelayModel + "。");
                }
                else if (request.ConnectionKind == ConnectionKind.DeepSeekOfficial)
                {
                    string setupScript = Download(
                        DeepSeekSetupUrl,
                        Path.Combine(temporaryRoot, "deepseek-setup.ps1"));
                    Log("正在应用 DeepSeek 官方 ChatGPT Codex 配置。");
                    Dictionary<string, string> environment =
                        new Dictionary<string, string>();
                    environment["CODEX_HOME"] = codexHome;
                    environment["DEEPSEEK_API_KEY"] = SetupPlaceholderKey;
                    ProcessResult setupResult = ProcessRunner.Run(
                        WindowsPowerShell.Path,
                        "-NoProfile -ExecutionPolicy Bypass -File \"" +
                        setupScript.Replace("\"", "\\\"") + "\"",
                        environment,
                        delegate(string line) { LogSanitized(line); },
                        new[] { "1" },
                        TimeSpan.FromMinutes(3));
                    if (setupResult.ExitCode != 0)
                    {
                        throw new UserFacingException(
                            "DeepSeek 的 Codex 配置没有写入成功，请重试。");
                    }
                    CodexConfigPatcher.Apply(
                        configPath,
                        secretStore.TokenHelperPath);
                    Log(
                        "ChatGPT 的 Codex 模式已配置为 DeepSeek 官方模型，" +
                        "并通过本机加密组件读取 Key。");
                }
                else
                {
                    CodexConfigPatcher.ApplyRelay(
                        configPath,
                        secretStore.TokenHelperPath,
                        ErisedRelayApi.OpenAiBase(
                            String.IsNullOrWhiteSpace(request.RelayBaseUrl)
                                ? ErisedRelayApi.DefaultOrigin
                                : request.RelayBaseUrl),
                        String.IsNullOrWhiteSpace(request.RelayModel)
                            ? ErisedRelayApi.DefaultModel
                            : request.RelayModel,
                        Path.Combine(
                            secretStore.BaseDirectory,
                            "backups",
                            "codex-erised"));
                    Log(
                        "ChatGPT 的 Codex 模式已配置为 Rivo 中转站，模型：" +
                        (String.IsNullOrWhiteSpace(request.RelayModel)
                            ? ErisedRelayApi.DefaultModel
                            : request.RelayModel) + "。");
                }

                if (request.ConnectionKind != ConnectionKind.DeepSeekOfficial)
                {
                    // Old chats carry their own provider, so point them at Rivo too.
                    CodexSessions.Result migrated = CodexSessions.MigrateProvider(
                        codexHome,
                        CodexConfigPatcher.RelayProviderId,
                        Path.Combine(secretStore.BaseDirectory, "backups", "codex-sessions"),
                        delegate(string line) { Log(line); });
                    if (migrated.Changed == 0 && migrated.Failed == 0)
                    {
                        Log("历史 Codex 会话已经全部指向中转站。");
                    }
                }
            }

            if (request.InstallClaudeCode)
            {
                ClaudeSettingsStore settings = new ClaudeSettingsStore(
                    homeDirectory,
                    secretStore.TokenHelperPath);
                if (request.ConnectionKind == ConnectionKind.CustomRelay)
                {
                    settings.ApplyRelay(
                        request.RelayModel,
                        request.RelayBaseUrl);
                    Log(
                        "Claude Code 已连接到自定义中转站，模型：" +
                        request.RelayModel + "。");
                }
                else if (request.ConnectionKind == ConnectionKind.DeepSeekOfficial)
                {
                    settings.Apply("deepseek-flash");
                    Log(
                        "Claude Code 已连接到 DeepSeek 官方 Anthropic 兼容接口。");
                }
                else
                {
                    settings.ApplyRelay(
                        String.IsNullOrWhiteSpace(request.ClaudeModel)
                            ? ErisedRelayApi.DefaultClaudeModel
                            : request.ClaudeModel,
                        ErisedRelayApi.NormalizeOrigin(
                            String.IsNullOrWhiteSpace(request.RelayBaseUrl)
                                ? ErisedRelayApi.DefaultOrigin
                                : request.RelayBaseUrl));
                    Log(
                        "Claude Code 已连接到 Rivo Anthropic 兼容接口，模型：" +
                        (String.IsNullOrWhiteSpace(request.ClaudeModel)
                            ? ErisedRelayApi.DefaultClaudeModel
                            : request.ClaudeModel) + "。");
                }
            }

            if (request.InstallWorkBuddy)
            {
                string openAiBase;
                string claudeBase;
                string gptModel;
                string claudeModel;
                GetClientConnection(
                    request,
                    out openAiBase,
                    out claudeBase,
                    out gptModel,
                    out claudeModel);
                WorkBuddyApp.ApplyRelay(
                    homeDirectory,
                    openAiBase,
                    gptModel,
                    claudeModel,
                    apiKey);
                if (!WorkBuddyApp.IsInstalled())
                {
                    tools.Warnings.Add(
                        "尚未安装 WorkBuddy，模型配置已写入。安装 WorkBuddy 后即可使用。");
                }
                Log("WorkBuddy 已写入自定义模型配置。");
            }

            if (request.InstallOpenCode)
            {
                string openAiBase;
                string claudeBase;
                string gptModel;
                string claudeModel;
                GetClientConnection(
                    request,
                    out openAiBase,
                    out claudeBase,
                    out gptModel,
                    out claudeModel);
                OpenCodeApp.ApplyRelay(
                    homeDirectory,
                    openAiBase,
                    gptModel,
                    claudeModel,
                    apiKey);
                if (String.IsNullOrWhiteSpace(OpenCodeApp.DetectPath()))
                {
                    tools.Warnings.Add("尚未找到 OpenCode，配置已写入。安装 OpenCode 后即可使用。");
                }
                Log("OpenCode 已写入中转站配置。");
            }

            if (request.InstallT3)
            {
                string openAiBase;
                string claudeBase;
                string gptModel;
                string claudeModel;
                GetClientConnection(
                    request,
                    out openAiBase,
                    out claudeBase,
                    out gptModel,
                    out claudeModel);
                T3CodeApp.ApplyRelay(
                    homeDirectory,
                    claudeBase,
                    openAiBase,
                    gptModel,
                    claudeModel,
                    apiKey,
                    secretStore.TokenHelperPath,
                    request.InstallOpenCode);
                if (String.IsNullOrWhiteSpace(T3CodeApp.DetectPath()))
                {
                    tools.Warnings.Add("尚未找到 T3 Code，配置已写入。安装 T3 Code 后即可使用。");
                }
                if (String.IsNullOrWhiteSpace(ResolveClaudePath()) &&
                    !ChatGptApp.Detect().IsInstalled &&
                    String.IsNullOrWhiteSpace(OpenCodeApp.DetectPath()))
                {
                    tools.Warnings.Add(
                        "T3 Code 是控制面。请再安装 Claude Code、ChatGPT/Codex 或 OpenCode，T3 才有可驱动的 agent。");
                }
                Log("T3 Code 已写入 Rivo Claude 和 Rivo Codex 实例。");
            }

            RefreshInstalledTools(tools);
            tools.ConnectionLabel =
                request.ConnectionKind == ConnectionKind.CustomRelay
                    ? "自定义中转站 · " +
                        new Uri(request.RelayBaseUrl).Host +
                        " · " +
                        request.RelayModel
                    : request.ConnectionKind == ConnectionKind.DeepSeekOfficial
                        ? "DeepSeek 官方 · deepseek-flash"
                        : "Rivo 中转站 · Codex " +
                            (String.IsNullOrWhiteSpace(request.RelayModel)
                                ? ErisedRelayApi.DefaultModel
                                : request.RelayModel) +
                            " · Claude " +
                            (String.IsNullOrWhiteSpace(request.ClaudeModel)
                                ? ErisedRelayApi.DefaultClaudeModel
                                : request.ClaudeModel);
            ReportStep(
                "config",
                StepState.Completed,
                request.ConnectionKind == ConnectionKind.CustomRelay
                    ? (request.InstallChatGpt && request.InstallClaudeCode
                        ? "Codex 模式与 Claude Code 已连接高级中转站"
                        : "中转站配置已完成")
                    : request.ConnectionKind == ConnectionKind.DeepSeekOfficial
                        ? (request.InstallChatGpt && request.InstallClaudeCode
                            ? "Codex 模式与 Claude Code 都已连接 DeepSeek 官方"
                            : "DeepSeek 官方配置已完成")
                        : (request.InstallChatGpt && request.InstallClaudeCode
                            ? "Codex 模式与 Claude Code 都已连接 Rivo"
                            : "Rivo 配置已完成"),
                88);
        }

        private void RefreshInstalledTools(InstalledTools tools)
        {
            ChatGptAppInfo chatGpt = ChatGptApp.Detect();
            tools.ChatGptLocation = chatGpt.InstallLocation;
            tools.ClaudePath = ResolveClaudePath();
            tools.ChatGptVersion = chatGpt.IsInstalled
                ? "ChatGPT " + chatGpt.Version
                : null;
            tools.ClaudeVersion = ReadVersion(tools.ClaudePath);
        }

        private void CreateLaunchers(InstallRequest request, InstalledTools tools)
        {
            activeStep = "shortcuts";
            ReportStep("shortcuts", StepState.Running, "正在创建桌面启动入口", 92);

            ChatGptAppInfo chatGpt = request.InstallChatGpt
                ? ChatGptApp.Detect()
                : new ChatGptAppInfo();
            if (request.InstallChatGpt && !chatGpt.IsInstalled)
            {
                tools.Warnings.Add(
                    "已完成配置，但暂时没有读取到 ChatGPT 桌面版。请从开始菜单确认安装状态。");
            }
            if (request.InstallClaudeCode && String.IsNullOrWhiteSpace(tools.ClaudePath))
            {
                tools.Warnings.Add("已安装 Claude Code，但暂未找到启动文件。请重新打开本应用再试。");
            }

            RemoveLegacyCodexCli(tools.Warnings);
            ShortcutService.Create(request, tools.Warnings);
        }

        private void RemoveLegacyCodexCli(IList<string> warnings)
        {
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string managedRoot = Path.GetFullPath(Path.Combine(
                localAppData,
                "FastAgent",
                "tools",
                "codex"));
            try
            {
                string fastAgentRoot = Path.GetFullPath(Path.Combine(
                    localAppData,
                    "FastAgent"));
                if (Directory.Exists(managedRoot) &&
                    managedRoot.StartsWith(
                        fastAgentRoot + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(managedRoot, true);
                    Log("已清理旧版本由启动器下载的 Codex CLI。");
                }
            }
            catch (Exception exception)
            {
                warnings.Add("旧版 Codex CLI 清理失败：" + exception.Message);
            }

            string launcher = Path.Combine(homeDirectory, ".local", "bin", "codex.cmd");
            try
            {
                if (File.Exists(launcher))
                {
                    string content = File.ReadAllText(launcher, Encoding.UTF8);
                    if (content.IndexOf(
                        Path.Combine(localAppData, "FastAgent"),
                        StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        File.Delete(launcher);
                        Log("已移除旧版本创建的 codex.cmd 启动器。");
                    }
                }
            }
            catch (Exception exception)
            {
                warnings.Add("旧版 codex.cmd 清理失败：" + exception.Message);
            }
        }

        private string DownloadText(string url)
        {
            Uri uri = new Uri(url, UriKind.Absolute);
            if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                throw new UserFacingException("安装源必须使用 HTTPS。");
            }

            string lastError = null;
            string curlPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32",
                "curl.exe");
            if (File.Exists(curlPath))
            {
                string[] compatibilityFlags =
                {
                    String.Empty,
                    "--ipv4 --tlsv1.2 --ssl-no-revoke"
                };
                foreach (string compatibilityFlag in compatibilityFlags)
                {
                    ProcessResult result = ProcessRunner.Run(
                        curlPath,
                        "--fail --location --silent --show-error --retry 3 " +
                        "--retry-delay 1 --connect-timeout 20 --max-time 60 " +
                        compatibilityFlag + " " +
                        "--user-agent \"FastAgent/1.0 (Windows)\" \"" +
                        url.Replace("\"", "\\\"") + "\"",
                        null,
                        null,
                        TimeSpan.FromSeconds(75));
                    if (result.ExitCode == 0 &&
                        !String.IsNullOrWhiteSpace(result.StandardOutput))
                    {
                        return result.StandardOutput;
                    }
                    lastError = LastUsefulLine(
                        result.StandardError,
                        result.StandardOutput);
                }
            }

            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(uri);
                request.Method = "GET";
                request.UserAgent = "FastAgent/1.0 (Windows)";
                request.AllowAutoRedirect = true;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                using (HttpWebResponse response =
                    (HttpWebResponse)request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(
                    stream,
                    Encoding.UTF8,
                    true))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (Exception exception)
            {
                string message = LastUsefulLine(
                    exception.Message,
                    lastError);
                if (!String.IsNullOrWhiteSpace(lastError))
                {
                    message = lastError;
                }
                if (message.IndexOf("schannel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("TLS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("handshake", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    throw new UserFacingException(
                        "无法连接 Claude 官方下载源（SSL/TLS 握手失败）。" +
                        "请检查系统日期和时间是否准确，暂时关闭代理、VPN 或网络加速器后重试；" +
                        "公司网络需要允许访问 downloads.claude.ai。",
                        exception);
                }
                throw new UserFacingException(
                    "无法读取官方版本信息。" +
                    (String.IsNullOrWhiteSpace(message) ? "" : " " + message),
                    exception);
            }
        }

        private static Dictionary<string, object> ParseJsonObject(string json, string errorMessage)
        {
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> value =
                    serializer.DeserializeObject(json) as Dictionary<string, object>;
                if (value == null)
                {
                    throw new UserFacingException(errorMessage);
                }
                return value;
            }
            catch (UserFacingException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new UserFacingException(errorMessage, exception);
            }
        }

        private void DownloadClaudeBinary(
            string url,
            string targetPath,
            long expectedSize,
            string version)
        {
            DownloadOfficialLargeFile(
                url,
                targetPath,
                expectedSize,
                "claude",
                "Claude Code",
                version,
                42,
                18);
        }

        private void DownloadOfficialLargeFile(
            string url,
            string targetPath,
            long expectedSize,
            string stepId,
            string productName,
            string version,
            int startPercent,
            int percentSpan)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
            ReportDownloadProgress(
                stepId,
                productName,
                version,
                GetFileLength(targetPath),
                expectedSize,
                0,
                startPercent,
                percentSpan);

            string curlPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32",
                "curl.exe");
            if (File.Exists(curlPath))
            {
                try
                {
                    DownloadOfficialLargeFileWithCurl(
                        curlPath,
                        url,
                        targetPath,
                        expectedSize,
                        stepId,
                        productName,
                        version,
                        startPercent,
                        percentSpan);
                    return;
                }
                catch (Exception exception)
                {
                    Log(productName + " 的 curl 下载失败，正在切换 Windows HTTP 下载：" +
                        exception.Message);
                }
            }

            try
            {
                DownloadOfficialLargeFileWithHttp(
                    url,
                    targetPath,
                    expectedSize,
                    stepId,
                    productName,
                    version,
                    startPercent,
                    percentSpan);
            }
            catch (Exception exception)
            {
                string message = exception.Message ?? String.Empty;
                if (message.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("TLS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    message.IndexOf("handshake", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    throw new UserFacingException(
                        productName + " 下载失败（SSL/TLS 握手失败）。" +
                        "请检查系统日期和时间，暂时关闭代理、VPN 或网络加速器后重试。",
                        exception);
                }
                throw new UserFacingException(
                    productName + " 下载中断，已保留下载进度，点击重试会继续下载。" +
                    (String.IsNullOrWhiteSpace(message) ? "" : " " + message),
                    exception);
            }
        }

        private void DownloadOfficialLargeFileWithCurl(
            string curlPath,
            string url,
            string targetPath,
            long expectedSize,
            string stepId,
            string productName,
            string version,
            int startPercent,
            int percentSpan)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool stopMonitor = false;
                Thread monitor = new Thread(delegate()
                {
                    long previousBytes = GetFileLength(targetPath);
                    DateTime previousTime = DateTime.UtcNow;
                    while (!Volatile.Read(ref stopMonitor))
                    {
                        Thread.Sleep(650);
                        long bytes = GetFileLength(targetPath);
                        DateTime now = DateTime.UtcNow;
                        double seconds = (now - previousTime).TotalSeconds;
                        double speed = 0;
                        if (seconds > 0 && bytes >= previousBytes)
                        {
                            speed = (bytes - previousBytes) / 1024.0 / 1024.0 / seconds;
                        }
                        if (bytes != previousBytes)
                        {
                            ReportDownloadProgress(
                                stepId,
                                productName,
                                version,
                                bytes,
                                expectedSize,
                                speed,
                                startPercent,
                                percentSpan);
                            previousBytes = bytes;
                            previousTime = now;
                        }
                    }
                });
                monitor.IsBackground = true;
                monitor.Name = "FastAgent " + productName + " Download Monitor";
                monitor.Start();

                ProcessResult result;
                try
                {
                    string compatibilityFlags = attempt == 0
                        ? String.Empty
                        : "--ipv4 --tlsv1.2 --ssl-no-revoke";
                    string arguments =
                        "--fail --location --silent --show-error " +
                        "--retry 4 --retry-delay 2 --connect-timeout 20 " +
                        "--speed-time 60 --speed-limit 1024 --continue-at - " +
                        compatibilityFlags + " " +
                        "--user-agent \"FastAgent/1.0\" " +
                        "--output \"" + targetPath.Replace("\"", "\\\"") + "\" " +
                        "\"" + url.Replace("\"", "\\\"") + "\"";
                    result = ProcessRunner.Run(
                        curlPath,
                        arguments,
                        null,
                        delegate(string line) { LogSanitized(line); },
                        TimeSpan.FromMinutes(60));
                }
                finally
                {
                    Volatile.Write(ref stopMonitor, true);
                    monitor.Join(2000);
                }

                long finalLength = GetFileLength(targetPath);
                ReportDownloadProgress(
                    stepId,
                    productName,
                    version,
                    finalLength,
                    expectedSize,
                    0,
                    startPercent,
                    percentSpan);
                if (result.ExitCode == 0 && finalLength == expectedSize)
                {
                    return;
                }

                if (attempt == 0 && result.ExitCode == 33 && File.Exists(targetPath))
                {
                    Log("下载源不支持续传，正在从头重新下载 " + productName + "。");
                    File.Delete(targetPath);
                    continue;
                }

                string message = LastUsefulLine(result.StandardError, result.StandardOutput);
                throw new UserFacingException(
                    productName + " 下载中断，已保留下载进度，点击重试会继续下载。" +
                    (String.IsNullOrWhiteSpace(message) ? "" : " " + message));
            }
        }

        private void DownloadOfficialLargeFileWithHttp(
            string url,
            string targetPath,
            long expectedSize,
            string stepId,
            string productName,
            string version,
            int startPercent,
            int percentSpan)
        {
            long existingLength = File.Exists(targetPath) ? GetFileLength(targetPath) : 0;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.UserAgent = "FastAgent/1.0 (Windows)";
            request.AllowAutoRedirect = true;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 60000;
            if (existingLength > 0)
            {
                request.AddRange(existingLength);
            }

            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            {
                bool append = existingLength > 0 && response.StatusCode == HttpStatusCode.PartialContent;
                if (!append)
                {
                    existingLength = 0;
                }

                using (Stream input = response.GetResponseStream())
                using (FileStream output = new FileStream(
                    targetPath,
                    append ? FileMode.Append : FileMode.Create,
                    FileAccess.Write,
                    FileShare.Read))
                {
                    byte[] buffer = new byte[256 * 1024];
                    long total = existingLength;
                    DateTime lastReport = DateTime.UtcNow;
                    DateTime lastSample = DateTime.UtcNow;
                    long lastSampleBytes = total;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        total += read;
                        DateTime now = DateTime.UtcNow;
                        if ((now - lastReport).TotalMilliseconds >= 700)
                        {
                            double seconds = (now - lastSample).TotalSeconds;
                            double speed = seconds > 0
                                ? (total - lastSampleBytes) / 1024.0 / 1024.0 / seconds
                                : 0;
                            ReportDownloadProgress(
                                stepId,
                                productName,
                                version,
                                total,
                                expectedSize,
                                speed,
                                startPercent,
                                percentSpan);
                            lastReport = now;
                            lastSample = now;
                            lastSampleBytes = total;
                        }
                    }
                }
            }
        }

        private void ReportDownloadProgress(
            string stepId,
            string productName,
            string version,
            long downloaded,
            long expectedSize,
            double megabytesPerSecond,
            int startPercent,
            int percentSpan)
        {
            if (downloaded < 0)
            {
                downloaded = 0;
            }
            int percent = expectedSize > 0
                ? (int)Math.Max(0, Math.Min(100, downloaded * 100L / expectedSize))
                : 0;
            string detail =
                "正在下载 " + productName + " v" + version + "：" +
                Math.Round(downloaded / 1024.0 / 1024.0, 1) + " / " +
                Math.Round(expectedSize / 1024.0 / 1024.0, 1) + " MB  " +
                "(" + percent + "%)";
            if (megabytesPerSecond > 0.01)
            {
                detail += " · " + Math.Round(megabytesPerSecond, 1) + " MB/s";
            }
            InstallUpdate update = new InstallUpdate();
            update.StepId = stepId;
            update.State = StepState.Running;
            update.Detail = detail;
            update.OverallPercent = startPercent + percent * percentSpan / 100;
            report(update);
        }

        private static long GetFileLength(string path)
        {
            try
            {
                return File.Exists(path) ? new FileInfo(path).Length : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static string ComputeSha256(string path)
        {
            using (SHA256 sha256 = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                return ComputeSha256(sha256, stream);
            }
        }

        private static string ComputeSha256(Stream stream)
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                return ComputeSha256(sha256, stream);
            }
        }

        private static string ComputeSha256(
            SHA256 algorithm,
            Stream stream)
        {
            byte[] digest = algorithm.ComputeHash(stream);
            StringBuilder builder = new StringBuilder(digest.Length * 2);
            for (int i = 0; i < digest.Length; i++)
            {
                builder.Append(digest[i].ToString("x2"));
            }
            return builder.ToString();
        }

        private string Download(string url, string targetPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
            Uri uri = new Uri(url, UriKind.Absolute);
            if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                throw new UserFacingException("安装源必须使用 HTTPS。");
            }

            using (WebClient client = new WebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "FastAgent/1.0 (Windows)";
                client.DownloadFile(uri, targetPath);
            }
            return targetPath;
        }

        private string ResolveClaudePath()
        {
            return ToolLocator.FindClaude();
        }

        private void EnsureLocalBinOnPath()
        {
            try
            {
                string entry = Path.Combine(homeDirectory, ".local", "bin");
                using (RegistryKey environment = Registry.CurrentUser.OpenSubKey(
                    "Environment",
                    true))
                {
                    if (environment == null)
                    {
                        return;
                    }
                    object currentValue = environment.GetValue("Path");
                    string current = currentValue == null ? String.Empty : currentValue.ToString();
                    string[] parts = current.Split(
                        new[] { ';' },
                        StringSplitOptions.RemoveEmptyEntries);
                    List<string> kept = new List<string>();
                    foreach (string part in parts)
                    {
                        string trimmed = part.Trim().Trim('"');
                        string expanded = Environment.ExpandEnvironmentVariables(trimmed);
                        if (String.Equals(
                            expanded.TrimEnd('\\'),
                            entry.TrimEnd('\\'),
                            StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        kept.Add(trimmed);
                    }

                    string updated = kept.Count == 0
                        ? entry
                        : entry + ";" + String.Join(";", kept.ToArray());
                    if (String.Equals(updated, current.Trim(), StringComparison.Ordinal))
                    {
                        return;
                    }
                    RegistryValueKind kind = currentValue == null
                        ? RegistryValueKind.String
                        : environment.GetValueKind("Path");
                    if (kind == RegistryValueKind.Unknown)
                    {
                        kind = RegistryValueKind.String;
                    }
                    environment.SetValue("Path", updated, kind);
                }

                UIntPtr ignored;
                SendMessageTimeout(
                    new IntPtr(0xffff),
                    0x001A,
                    UIntPtr.Zero,
                    "Environment",
                    0x0002,
                    5000,
                    out ignored);
                Log("已将 Claude Code 启动目录加入当前用户的 PATH。");
            }
            catch (Exception exception)
            {
                Log("Claude Code 已安装，但自动更新 PATH 失败：" + exception.Message);
            }
        }

        private string ReadVersion(string executablePath)
        {
            if (String.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            {
                return null;
            }
            try
            {
                ProcessResult result = ProcessRunner.Run(
                    executablePath,
                    "--version",
                    null,
                    null,
                    TimeSpan.FromSeconds(20));
                if (result.ExitCode == 0)
                {
                    string text = result.StandardOutput.Trim();
                    if (String.IsNullOrWhiteSpace(text))
                    {
                        text = result.StandardError.Trim();
                    }
                    if (!String.IsNullOrWhiteSpace(text))
                    {
                        string[] lines = text.Split(
                            new[] { '\r', '\n' },
                            StringSplitOptions.RemoveEmptyEntries);
                        for (int i = lines.Length - 1; i >= 0; i--)
                        {
                            string line = lines[i].Trim();
                            if (Regex.IsMatch(line, @"[0-9]+\.[0-9]+\.[0-9]+"))
                            {
                                return line;
                            }
                        }
                        return lines.Length == 0 ? null : lines[lines.Length - 1].Trim();
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private void ReportStep(string stepId, StepState state, string detail, int percent)
        {
            if (state == StepState.Failed)
            {
                activeStep = null;
            }
            InstallUpdate update = new InstallUpdate();
            update.StepId = stepId;
            update.State = state;
            update.Detail = detail;
            update.OverallPercent = percent;
            report(update);
        }

        private void Log(string line)
        {
            if (String.IsNullOrWhiteSpace(line))
            {
                return;
            }
            InstallUpdate update = new InstallUpdate();
            update.LogLine = line.Trim();
            report(update);
        }

        private void LogSanitized(string line)
        {
            if (String.IsNullOrWhiteSpace(line))
            {
                return;
            }
            string safe = line.Trim();
            if (!String.IsNullOrWhiteSpace(apiKey))
            {
                safe = safe.Replace(apiKey, "[已隐藏]");
            }
            if (!String.IsNullOrWhiteSpace(launcherApiKey))
            {
                safe = safe.Replace(launcherApiKey, "[已隐藏]");
            }
            safe = safe.Replace(SetupPlaceholderKey, "sk-••••••");
            if (safe.StartsWith("- Codex CLI:", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            Log(safe);
        }

        private void ReportAgentActivity(string line)
        {
            if (String.IsNullOrWhiteSpace(line))
            {
                return;
            }
            string safe = line.Trim();
            if (!String.IsNullOrWhiteSpace(apiKey))
            {
                safe = safe.Replace(apiKey, "[已隐藏]");
            }
            if (!String.IsNullOrWhiteSpace(launcherApiKey))
            {
                safe = safe.Replace(launcherApiKey, "[已隐藏]");
            }
            safe = safe.Replace(SetupPlaceholderKey, "sk-••••••");
            if (safe.Length > 180)
            {
                safe = safe.Substring(0, 180) + "…";
            }

            InstallUpdate update = new InstallUpdate();
            update.StepId = "config";
            update.State = StepState.Running;
            update.Detail = safe;
            update.LogLine = safe;
            report(update);
        }

        private static string LastUsefulLine(string first, string second)
        {
            string[] lines = ((first ?? "") + "\n" + (second ?? ""))
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i].Trim();
                if (line.Length > 0 && line.Length < 240)
                {
                    return line
                        .Replace("NativeCommandError", "")
                        .Replace("CategoryInfo", "")
                        .Trim();
                }
            }
            return null;
        }

        private static void TryDeleteTemporaryDirectory(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return;
            }
            try
            {
                string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "FastAgent"));
                string resolved = Path.GetFullPath(directory);
                if (resolved.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(resolved, true);
                }
            }
            catch
            {
            }
        }
    }
}

