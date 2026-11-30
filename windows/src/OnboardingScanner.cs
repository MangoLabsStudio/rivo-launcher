using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FastAgent
{
    internal sealed class OnboardingScanResult
    {
        public string Summary;
        public readonly List<string> Warnings = new List<string>();
    }

    internal static class OnboardingScanner
    {
        public static OnboardingScanResult Scan(InstallRequest request)
        {
            OnboardingScanResult result = new OnboardingScanResult();
            StringBuilder summary = new StringBuilder();
            string home = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (String.IsNullOrWhiteSpace(codexHome))
            {
                codexHome = Path.Combine(home, ".codex");
            }
            string claudeHome =
                Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (String.IsNullOrWhiteSpace(claudeHome))
            {
                claudeHome = Path.Combine(home, ".claude");
            }

            ChatGptAppInfo chatGpt = ChatGptApp.Detect();
            string claudePath = ToolLocator.FindClaude();
            string claudeVersion = ToolLocator.ReadVersion(claudePath);
            summary.AppendLine(
                "ChatGPT 桌面版：" +
                (chatGpt.IsInstalled
                    ? "已安装 " + chatGpt.Version
                    : "未安装"));
            summary.AppendLine(
                "Claude Code：" +
                (String.IsNullOrWhiteSpace(claudePath)
                    ? "未安装"
                    : "已安装 " +
                        (String.IsNullOrWhiteSpace(claudeVersion)
                            ? "版本待读取"
                            : claudeVersion)));

            string codexConfig = Path.Combine(codexHome, "config.toml");
            if (File.Exists(codexConfig))
            {
                string text = ReadLimitedText(codexConfig);
                summary.AppendLine(
                    "Codex 配置：provider=" +
                    (ReadTomlValue(text, "model_provider") ?? "未设置") +
                    "，base_url=" +
                    (FindFirst(text, @"(?m)^\s*base_url\s*=\s*""([^""]+)""") ?? "未设置") +
                    "，model=" +
                    (ReadTomlValue(text, "model") ?? "未设置"));
            }
            else
            {
                summary.AppendLine("Codex 配置：未创建");
            }

            string codexAuth = Path.Combine(codexHome, "auth.json");
            if (request.InstallChatGpt && File.Exists(codexAuth))
            {
                result.Warnings.Add(
                    "检测到 Codex 旧登录缓存 auth.json。启动器会先备份，" +
                    "再执行 Codex 官方 logout 并清理残留。");
            }

            string claudeSettings = Path.Combine(claudeHome, "settings.json");
            if (File.Exists(claudeSettings))
            {
                string text = ReadLimitedText(claudeSettings);
                summary.AppendLine(
                    "Claude Code 配置：base_url=" +
                    (FindFirst(text, @"""ANTHROPIC_BASE_URL""\s*:\s*""([^""]+)""") ?? "未设置") +
                    "，model=" +
                    (FindFirst(text, @"""ANTHROPIC_MODEL""\s*:\s*""([^""]+)""") ?? "未设置") +
                    "，apiKeyHelper=" +
                    (text.IndexOf("apiKeyHelper", StringComparison.Ordinal) >= 0
                        ? "存在"
                        : "未设置"));
            }
            else
            {
                summary.AppendLine("Claude Code 配置：未创建");
            }

            string claudeCredentials = Path.Combine(
                claudeHome,
                ".credentials.json");
            if (request.InstallClaudeCode && File.Exists(claudeCredentials))
            {
                result.Warnings.Add(
                    "检测到 Claude Code 旧登录缓存。启动器会先备份，" +
                    "再执行 Claude Code 官方 logout 并清理残留。");
            }

            string ccSwitch = Path.Combine(home, ".cc-switch");
            summary.AppendLine(
                "CC Switch：" +
                (Directory.Exists(ccSwitch) ? "已检测到" : "未检测到"));

            AddEnvironmentWarning(
                result,
                "ANTHROPIC_AUTH_TOKEN",
                "检测到用户环境变量 ANTHROPIC_AUTH_TOKEN；迁移任务会备份并清理。");
            AddEnvironmentWarning(
                result,
                "ANTHROPIC_API_KEY",
                "检测到用户环境变量 ANTHROPIC_API_KEY；迁移任务会备份并清理。");
            AddEnvironmentWarning(
                result,
                "ANTHROPIC_BASE_URL",
                "检测到用户环境变量 ANTHROPIC_BASE_URL；迁移任务会备份并清理。");
            AddEnvironmentWarning(
                result,
                "OPENAI_API_KEY",
                "检测到用户环境变量 OPENAI_API_KEY；迁移任务会备份并清理。");
            AddEnvironmentWarning(
                result,
                "OPENAI_BASE_URL",
                "检测到用户环境变量 OPENAI_BASE_URL；迁移任务会备份并清理。");

            result.Summary = summary.ToString().Trim();
            return result;
        }

        public static string InspectClient(
            InstallRequest request,
            string client)
        {
            string home = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            StringBuilder summary = new StringBuilder();
            if (String.Equals(client, "codex", StringComparison.OrdinalIgnoreCase))
            {
                string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(codexHome))
                {
                    codexHome = Path.Combine(home, ".codex");
                }
                string configPath = Path.Combine(codexHome, "config.toml");
                string authPath = Path.Combine(codexHome, "auth.json");
                summary.AppendLine("Codex 配置目录：" + codexHome);
                summary.AppendLine("config.toml：" + (File.Exists(configPath) ? "存在" : "不存在"));
                summary.AppendLine("auth.json：" + (File.Exists(authPath) ? "存在" : "不存在"));
                if (File.Exists(configPath))
                {
                    string text = ReadLimitedText(configPath);
                    summary.AppendLine(
                        "当前 provider：" +
                        (ReadTomlValue(text, "model_provider") ?? "未设置"));
                    summary.AppendLine(
                        "当前 base_url：" +
                        (FindFirst(text, @"(?m)^\s*base_url\s*=\s*""([^""]+)""") ?? "未设置"));
                    summary.AppendLine(
                        "当前 model：" +
                        (ReadTomlValue(text, "model") ?? "未设置"));
                }
                AppendEnvironmentPresence(summary, "OPENAI_API_KEY");
                AppendEnvironmentPresence(summary, "OPENAI_BASE_URL");
            }
            else if (String.Equals(client, "claude", StringComparison.OrdinalIgnoreCase))
            {
                string claudeHome =
                    Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                if (String.IsNullOrWhiteSpace(claudeHome))
                {
                    claudeHome = Path.Combine(home, ".claude");
                }
                string settings = Path.Combine(claudeHome, "settings.json");
                string credentials = Path.Combine(
                    claudeHome,
                    ".credentials.json");
                summary.AppendLine("Claude Code 配置目录：" + claudeHome);
                summary.AppendLine("settings.json：" + (File.Exists(settings) ? "存在" : "不存在"));
                summary.AppendLine(".credentials.json：" + (File.Exists(credentials) ? "存在" : "不存在"));
                if (File.Exists(settings))
                {
                    string text = ReadLimitedText(settings);
                    summary.AppendLine(
                        "当前 base_url：" +
                        (FindFirst(text, @"""ANTHROPIC_BASE_URL""\s*:\s*""([^""]+)""") ?? "未设置"));
                    summary.AppendLine(
                        "当前 model：" +
                        (FindFirst(text, @"""ANTHROPIC_MODEL""\s*:\s*""([^""]+)""") ?? "未设置"));
                    summary.AppendLine(
                        "apiKeyHelper：" +
                        (text.IndexOf("apiKeyHelper", StringComparison.Ordinal) >= 0
                            ? "存在"
                            : "未设置"));
                }
                AppendEnvironmentPresence(summary, "ANTHROPIC_AUTH_TOKEN");
                AppendEnvironmentPresence(summary, "ANTHROPIC_API_KEY");
                AppendEnvironmentPresence(summary, "ANTHROPIC_BASE_URL");
            }
            else
            {
                string ccSwitch = Path.Combine(home, ".cc-switch");
                summary.AppendLine(
                    "CC Switch：" +
                    (Directory.Exists(ccSwitch)
                        ? "已检测到配置目录"
                        : "未检测到"));
                summary.AppendLine(
                    "说明：Agent 只读取并备份 CC Switch，不直接改写其 SQLite SSOT。");
            }
            return summary.ToString().Trim();
        }

        private static void AppendEnvironmentPresence(
            StringBuilder summary,
            string name)
        {
            string value = Environment.GetEnvironmentVariable(
                name,
                EnvironmentVariableTarget.User);
            summary.AppendLine(
                "用户环境变量 " + name + "：" +
                (String.IsNullOrWhiteSpace(value) ? "未设置" : "存在"));
        }

        private static void AddEnvironmentWarning(
            OnboardingScanResult result,
            string name,
            string message)
        {
            try
            {
                string value = Environment.GetEnvironmentVariable(
                    name,
                    EnvironmentVariableTarget.User);
                if (!String.IsNullOrWhiteSpace(value))
                {
                    result.Warnings.Add(message);
                }
            }
            catch
            {
            }
        }

        private static string ReadTomlValue(string text, string key)
        {
            return FindFirst(
                text,
                @"(?m)^\s*" + Regex.Escape(key) + @"\s*=\s*""([^""]+)""");
        }

        private static string FindFirst(string text, string pattern)
        {
            try
            {
                Match match = Regex.Match(text ?? String.Empty, pattern);
                return match.Success ? match.Groups[1].Value.Trim() : null;
            }
            catch
            {
                return null;
            }
        }

        private static string ReadLimitedText(string path)
        {
            try
            {
                if (new FileInfo(path).Length > 2 * 1024 * 1024)
                {
                    return String.Empty;
                }
                return File.ReadAllText(path, Encoding.UTF8);
            }
            catch
            {
                return String.Empty;
            }
        }
    }
}
