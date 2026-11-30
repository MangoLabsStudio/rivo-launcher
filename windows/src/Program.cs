using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FastAgent
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(
            string applicationId);

        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-2));
            }
            catch
            {
            }
            try
            {
                SetCurrentProcessExplicitAppUserModelID(
                    ErisedConnection.AppUserModelId);
            }
            catch
            {
            }

            if (SelfTest.TryRun(args))
            {
                return;
            }

            if (!Environment.Is64BitOperatingSystem)
            {
                MessageBox.Show(
                    "ChatGPT 桌面版和 Claude Code 需要 64 位 Windows 10 或 Windows 11。",
                    ErisedConnection.ProductName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs eventArgs)
            {
                ShowFatalError(eventArgs.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs eventArgs)
            {
                Exception exception = eventArgs.ExceptionObject as Exception;
                if (exception != null)
                {
                    WriteCrashLog(exception);
                }
            };

            bool showUninstaller = false;
            bool silentUninstall = false;
            bool repairShortcuts = false;
            bool installClaudeSilently = false;
            bool onboardSilently = false;
            foreach (string argument in args)
            {
                if (argument == "--uninstall")
                {
                    showUninstaller = true;
                }
                else if (argument == "--uninstall-silent")
                {
                    silentUninstall = true;
                }
                else if (argument == "--repair-shortcuts")
                {
                    repairShortcuts = true;
                }
                else if (argument == "--install-claude-silent")
                {
                    installClaudeSilently = true;
                }
                else if (argument == "--onboard-silent")
                {
                    onboardSilently = true;
                }
            }
            if (onboardSilently)
            {
                Environment.ExitCode = RunSilentOnboard(false);
                return;
            }
            if (installClaudeSilently)
            {
                Environment.ExitCode = RunSilentOnboard(true);
                return;
            }
            if (silentUninstall)
            {
                try
                {
                    UninstallService.Schedule(Process.GetCurrentProcess().Id);
                    Environment.ExitCode = 0;
                }
                catch (Exception exception)
                {
                    Environment.ExitCode = 1;
                    WriteCrashLog(exception);
                }
                return;
            }
            if (showUninstaller)
            {
                Application.Run(new UninstallForm());
                return;
            }
            if (repairShortcuts)
            {
                List<string> warnings = new List<string>();
                ShortcutService.Create(warnings);
                Environment.ExitCode = warnings.Count == 0 ? 0 : 2;
                return;
            }

            LauncherProtocol.Register();
            string protocolUrl = LauncherProtocol.ExtractUrl(args);
            bool createdNew;
            using (Mutex mutex = new Mutex(true, LauncherIpc.MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    LauncherIpc.Forward(
                        String.IsNullOrWhiteSpace(protocolUrl)
                            ? "activate:"
                            : protocolUrl);
                    return;
                }

                LauncherIpc.StartServer();
                if (!String.IsNullOrWhiteSpace(protocolUrl))
                {
                    LauncherIpc.Publish(protocolUrl);
                }

                using (LauncherAccessForm accessForm = new LauncherAccessForm())
                {
                    if (accessForm.ShowDialog() != DialogResult.OK ||
                        accessForm.Credentials == null)
                    {
                        return;
                    }
                    Application.Run(
                        new SimpleLauncherForm(accessForm.Credentials, true));
                }
            }
        }

        private static int RunSilentOnboard(bool claudeOnly)
        {
            string logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FastAgent",
                claudeOnly
                    ? "fixed-task-claude-install.log"
                    : "fixed-task-onboard.log");
            object logLock = new object();
            Action<string> appendLog = delegate(string line)
            {
                try
                {
                    lock (logLock)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                        File.AppendAllText(
                            logPath,
                            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                            " " + line + Environment.NewLine,
                            new UTF8Encoding(false));
                    }
                }
                catch
                {
                }
            };

            try
            {
                string transientKey = Environment.GetEnvironmentVariable(
                    "ERISED_LAUNCHER_API_KEY");
                Environment.SetEnvironmentVariable(
                    "ERISED_LAUNCHER_API_KEY",
                    null);
                SecretStore secrets = new SecretStore();
                LauncherCredentials launcherCredentials =
                    new LauncherCredentialStore().Load();
                string key;
                ConnectionProfile profile;
                if (!String.IsNullOrWhiteSpace(transientKey))
                {
                    key = transientKey.Trim();
                    profile = new ConnectionProfile
                    {
                        ConnectionVersion = ErisedConnection.ProfileVersion,
                        ConnectionKind = ConnectionKind.ErisedAI,
                        UseCustomRelay = false,
                        RelayBaseUrl = ErisedRelayApi.DefaultOrigin,
                        RelayModel = ErisedRelayApi.DefaultClientModel,
                        ClaudeModel = ErisedRelayApi.DefaultClaudeModel
                    };
                }
                else if (secrets.HasStoredKey())
                {
                    key = secrets.Load();
                    profile = ConnectionProfileStore.Load();
                }
                else
                {
                    appendLog("status=failed missing stored connection key");
                    return 2;
                }
                if (launcherCredentials == null ||
                    String.IsNullOrWhiteSpace(launcherCredentials.ApiKey))
                {
                    appendLog(
                        "status=failed missing launcher agent connection; open the launcher and complete step one");
                    return 4;
                }
                if (profile.ConnectionKind == ConnectionKind.ErisedAI &&
                    profile.ConnectionVersion < ErisedConnection.ProfileVersion)
                {
                    appendLog(
                        "status=failed stored key predates Erised AI connection; open the launcher and enter the new key");
                    return 3;
                }
                InstallRequest request = new InstallRequest
                {
                    Operation = SetupOperation.Onboard,
                    InstallChatGpt = !claudeOnly,
                    InstallClaudeCode = true,
                    ConnectionKind = profile.ConnectionKind,
                    UseCustomRelay = profile.UseCustomRelay,
                    RelayBaseUrl = profile.RelayBaseUrl,
                    RelayModel = profile.RelayModel,
                    ClaudeModel = profile.ClaudeModel,
                    ApiKey = key,
                    LauncherApiKey = launcherCredentials.ApiKey,
                    LauncherRelayBaseUrl = launcherCredentials.RelayBaseUrl,
                    LauncherRelayModel = launcherCredentials.RelayModel
                };
                key = null;
                launcherCredentials.ApiKey = null;
                InstallerService service = new InstallerService(
                    delegate(InstallUpdate update)
                    {
                        if (!String.IsNullOrWhiteSpace(update.LogLine))
                        {
                            appendLog(update.LogLine);
                        }
                    });
                InstalledTools tools = service.Run(request);
                appendLog(
                    "status=success chatgpt=" +
                    (tools.ChatGptVersion ?? "skipped") +
                    " claude=" +
                    (String.IsNullOrWhiteSpace(tools.ClaudeVersion)
                        ? tools.ClaudePath
                        : tools.ClaudeVersion));
                return 0;
            }
            catch (Exception exception)
            {
                appendLog(
                    "status=failed " +
                    exception.GetType().Name +
                    ": " +
                    exception.Message);
                return 1;
            }
        }

        private static void ShowFatalError(Exception exception)
        {
            WriteCrashLog(exception);
            MessageBox.Show(
                ErisedConnection.ProductName + " 遇到一个未预期的问题。请重新打开应用后再试。",
                ErisedConnection.ProductName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private static void WriteCrashLog(Exception exception)
        {
            try
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent");
                Directory.CreateDirectory(directory);
                File.AppendAllText(
                    Path.Combine(directory, "crash.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " +
                    exception.GetType().FullName + ": " +
                    exception.Message + Environment.NewLine +
                    exception.StackTrace + Environment.NewLine);
            }
            catch
            {
            }
        }
    }
}

