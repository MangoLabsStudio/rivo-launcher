using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace FastAgent
{
    internal static class ToolLocator
    {
        public static string FindWinget()
        {
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string[] candidates =
            {
                Path.Combine(localAppData, "Microsoft", "WindowsApps", "winget.exe")
            };
            return FindExecutable(candidates, "winget.exe");
        }

        public static string FindClaude()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string[] candidates =
            {
                Path.Combine(home, ".local", "bin", "claude.exe"),
                Path.Combine(home, ".claude", "local", "claude.exe"),
                Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "claude.exe"),
                Path.Combine(localAppData, "Programs", "Claude Code", "claude.exe"),
                Path.Combine(localAppData, "AnthropicClaude", "claude.exe")
            };
            string executable = FindExecutable(candidates, "claude.exe");
            if (!String.IsNullOrWhiteSpace(executable))
            {
                return executable;
            }

            try
            {
                string packages = Path.Combine(
                    localAppData,
                    "Microsoft",
                    "WinGet",
                    "Packages");
                if (Directory.Exists(packages))
                {
                    foreach (string candidate in Directory.GetFiles(
                        packages,
                        "claude.exe",
                        SearchOption.AllDirectories))
                    {
                        if (candidate.IndexOf(
                            "Anthropic.ClaudeCode",
                            StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return candidate;
                        }
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        public static string FindOnPath(string executableName)
        {
            return FindExecutable(new string[0], executableName);
        }

        public static string FindCodex()
        {
            string home = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string[] candidates =
            {
                Path.Combine(
                    localAppData,
                    "Programs",
                    "OpenAI",
                    "Codex",
                    "bin",
                    "codex.exe"),
                Path.Combine(home, ".local", "bin", "codex.exe")
            };
            return FindExecutable(candidates, "codex.exe");
        }

        public static string ReadVersion(string executablePath)
        {
            if (String.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            {
                return null;
            }
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = executablePath;
                startInfo.Arguments = "--version";
                startInfo.UseShellExecute = false;
                startInfo.CreateNoWindow = true;
                startInfo.RedirectStandardOutput = true;
                startInfo.RedirectStandardError = true;
                using (Process process = Process.Start(startInfo))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(20000))
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }
                        return null;
                    }
                    string text = String.IsNullOrWhiteSpace(output) ? error : output;
                    string[] lines = text.Split(
                        new[] { '\r', '\n' },
                        StringSplitOptions.RemoveEmptyEntries);
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        string line = lines[i].Trim();
                        if (System.Text.RegularExpressions.Regex.IsMatch(
                            line,
                            @"[0-9]+\.[0-9]+\.[0-9]+"))
                        {
                            return line;
                        }
                    }
                    return lines.Length == 0 ? null : lines[lines.Length - 1].Trim();
                }
            }
            catch
            {
                return null;
            }
        }

        private static string FindExecutable(IEnumerable<string> candidates, string executableName)
        {
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            List<string> pathParts = new List<string>();
            pathParts.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "")
                .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            using (RegistryKey userEnvironment = Registry.CurrentUser.OpenSubKey("Environment"))
            {
                if (userEnvironment != null)
                {
                    object value = userEnvironment.GetValue("Path");
                    if (value != null)
                    {
                        pathParts.AddRange(value.ToString()
                            .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                    }
                }
            }

            foreach (string part in pathParts)
            {
                string expanded = Environment.ExpandEnvironmentVariables(part.Trim().Trim('"'));
                string candidate = Path.Combine(expanded, executableName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            return null;
        }
    }
}
