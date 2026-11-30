using System;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;

namespace FastAgent
{
    internal sealed class ChatGptAppInfo
    {
        public bool IsInstalled;
        public string Version;
        public string InstallLocation;
        public string PackageFamilyName;
    }

    internal static class ChatGptApp
    {
        public const string PackageName = "OpenAI.Codex";
        public const string WingetId = "OpenAI.ChatGPT";
        public const string DownloadUrl = "https://chatgpt.com/download";

        public static ChatGptAppInfo Detect()
        {
            ChatGptAppInfo info = new ChatGptAppInfo();
            string command =
                "$p = Get-AppxPackage -Name OpenAI.Codex | " +
                "Sort-Object Version -Descending | Select-Object -First 1; " +
                "if ($null -eq $p) { Write-Output 'NOT_INSTALLED' } else { " +
                "Write-Output ('VERSION=' + $p.Version.ToString()); " +
                "Write-Output ('FAMILY=' + $p.PackageFamilyName); " +
                "Write-Output ('LOCATION=' + $p.InstallLocation) }";
            try
            {
                ProcessResult result = ProcessRunner.Run(
                    WindowsPowerShell.Path,
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" +
                    command.Replace("\"", "\\\"") + "\"",
                    null,
                    null,
                    TimeSpan.FromSeconds(20));
                if (result.ExitCode != 0)
                {
                    return info;
                }

                string[] lines = result.StandardOutput.Split(
                    new[] { '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries);
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith("VERSION=", StringComparison.Ordinal))
                    {
                        string version = line.Substring("VERSION=".Length).Trim();
                        if (Regex.IsMatch(version, @"^[0-9]+(\.[0-9]+)+"))
                        {
                            info.Version = version;
                        }
                    }
                    else if (line.StartsWith("FAMILY=", StringComparison.Ordinal))
                    {
                        info.PackageFamilyName = line.Substring("FAMILY=".Length).Trim();
                    }
                    else if (line.StartsWith("LOCATION=", StringComparison.Ordinal))
                    {
                        info.InstallLocation = line.Substring("LOCATION=".Length).Trim();
                    }
                }
                info.IsInstalled = !String.IsNullOrWhiteSpace(info.Version);
                return info;
            }
            catch
            {
                return info;
            }
        }

        public static ChatGptAppInfo DetectAfterInstall()
        {
            ChatGptAppInfo info = Detect();
            for (int attempt = 0; attempt < 8 && !info.IsInstalled; attempt++)
            {
                Thread.Sleep(1000);
                info = Detect();
            }
            return info;
        }

        public static void OpenOfficialDownloadPage()
        {
            try
            {
                Process.Start(new ProcessStartInfo(DownloadUrl)
                {
                    UseShellExecute = true
                });
            }
            catch
            {
            }
        }

        public static void Launch()
        {
            ChatGptAppInfo info = Detect();
            if (!info.IsInstalled ||
                String.IsNullOrWhiteSpace(info.PackageFamilyName))
            {
                throw new UserFacingException(
                    "尚未找到 ChatGPT 桌面版，请先安装或更新软件。");
            }
            Process.Start(new ProcessStartInfo(
                "explorer.exe",
                "shell:AppsFolder\\" + info.PackageFamilyName + "!App")
            {
                UseShellExecute = true
            });
        }
    }
}
