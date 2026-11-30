using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace FastAgent
{
    internal static class CodexCliManager
    {
        private const string ReleaseVersion = "0.170.0";
        private const string InstallerUrl =
            "https://github.com/openai/codex/releases/download/" +
            "rust-v0.170.0/install.ps1";

        public static string EnsureInstalled(Action<string> log)
        {
            string root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FastAgent",
                "tools",
                "codex-cli");
            string installDirectory = Path.Combine(root, "bin");
            string isolatedHome = Path.Combine(root, "home");
            string installerPath = Path.Combine(
                Path.GetTempPath(),
                "FastAgent",
                "codex-install-" + Guid.NewGuid().ToString("N") + ".ps1");

            Directory.CreateDirectory(installDirectory);
            Directory.CreateDirectory(isolatedHome);
            Directory.CreateDirectory(Path.GetDirectoryName(installerPath));
            DownloadInstaller(installerPath);

            Dictionary<string, string> environment =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            environment["CODEX_HOME"] = isolatedHome;
            environment["CODEX_INSTALL_DIR"] = installDirectory;
            environment["CODEX_INSTALLER_USE_RELEASES_OPENAI_COM"] = "1";
            environment["PATH"] = BuildRestrictedPath();

            log("正在检查并下载官方 Codex CLI " + ReleaseVersion + "…");
            ProcessResult result = ProcessRunner.Run(
                WindowsPowerShell.Path,
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" +
                installerPath.Replace("\"", "\\\"") +
                "\" -Release " + ReleaseVersion,
                environment,
                delegate(string line) { log(line); },
                TimeSpan.FromMinutes(30));
            if (result.ExitCode != 0)
            {
                throw new UserFacingException(
                    "Codex CLI 自动安装失败：" + LastLine(result));
            }

            string installed = Path.Combine(installDirectory, "codex.exe");
            if (!IsUsable(installed))
            {
                throw new UserFacingException(
                    "Codex CLI 安装完成，但没有找到可执行的 codex.exe。");
            }

            log("Codex CLI " + ReleaseVersion + " 已就绪。");
            return installed;
        }

        private static bool IsUsable(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return false;
            }
            try
            {
                ProcessResult result = ProcessRunner.Run(
                    path,
                    "--version",
                    null,
                    null,
                    TimeSpan.FromSeconds(20));
                return result.ExitCode == 0 &&
                    (result.StandardOutput + result.StandardError)
                        .IndexOf("codex", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static void DownloadInstaller(string targetPath)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(InstallerUrl);
            request.UserAgent = ErisedRelayApi.ProductUserAgent;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 60000;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(
                targetPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None))
            {
                input.CopyTo(output);
            }
        }

        private static string BuildRestrictedPath()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return String.Join(
                ";",
                new[]
                {
                    Path.Combine(windows, "System32"),
                    windows,
                    Path.Combine(windows, "System32", "WindowsPowerShell", "v1.0")
                });
        }

        private static string LastLine(ProcessResult result)
        {
            string[] lines = ((result.StandardError ?? String.Empty) +
                Environment.NewLine +
                (result.StandardOutput ?? String.Empty))
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return lines.Length == 0
                ? "安装器没有返回具体原因。"
                : lines[lines.Length - 1].Trim();
        }
    }
}
