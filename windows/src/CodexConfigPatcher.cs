using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FastAgent
{
    internal static class CodexConfigPatcher
    {
        /// Provider id every relay config and every migrated chat points at.
        public const string RelayProviderId = "fastagent_relay";

        public static void Apply(string configPath, string helperPath)
        {
            if (!File.Exists(configPath))
            {
                throw new UserFacingException("Codex 配置未生成，请重新运行安装。");
            }

            string newline = Environment.NewLine;
            List<string> lines = new List<string>(
                File.ReadAllText(configPath, Encoding.UTF8)
                    .Replace("\r\n", "\n")
                    .Split('\n'));
            List<string> output = new List<string>();
            bool inAuthTable = false;

            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                if (Regex.IsMatch(
                    trimmed,
                    @"^experimental_bearer_token\s*=",
                    RegexOptions.CultureInvariant))
                {
                    continue;
                }

                if (trimmed.StartsWith("[", StringComparison.Ordinal))
                {
                    inAuthTable = trimmed.Equals(
                        "[model_providers.deepseek.auth]",
                        StringComparison.OrdinalIgnoreCase);
                    if (inAuthTable)
                    {
                        continue;
                    }
                }

                if (inAuthTable)
                {
                    continue;
                }

                output.Add(line);
            }

            while (output.Count > 0 && String.IsNullOrWhiteSpace(output[output.Count - 1]))
            {
                output.RemoveAt(output.Count - 1);
            }

            string escapedHelper = helperPath
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"");
            string escapedPowerShell = WindowsPowerShell.Path
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"");

            output.Add("");
            output.Add("[model_providers.deepseek.auth]");
            output.Add("command = \"" + escapedPowerShell + "\"");
            output.Add(
                "args = [\"-NoProfile\", \"-NonInteractive\", \"-ExecutionPolicy\", \"Bypass\", \"-File\", \"" +
                escapedHelper + "\"]");
            output.Add("timeout_ms = 10000");
            output.Add("refresh_interval_ms = 0");
            output.Add("");

            string temporaryPath = configPath + ".fast-agent.tmp";
            File.WriteAllText(
                temporaryPath,
                String.Join(newline, output.ToArray()) + newline,
                new UTF8Encoding(false));
            File.Delete(configPath);
            File.Move(temporaryPath, configPath);
        }

        public static void ApplyRelay(
            string configPath,
            string helperPath,
            string baseUrl,
            string model,
            string backupDirectory)
        {
            if (String.IsNullOrWhiteSpace(baseUrl) ||
                String.IsNullOrWhiteSpace(model))
            {
                throw new UserFacingException("中转站地址或 Model Name 为空。");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(configPath));
            if (File.Exists(configPath))
            {
                Directory.CreateDirectory(backupDirectory);
                string backupPath = Path.Combine(
                    backupDirectory,
                    "config-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" +
                    Guid.NewGuid().ToString("N").Substring(0, 6) + ".toml");
                File.Copy(configPath, backupPath, false);
            }

            string existing = File.Exists(configPath)
                ? File.ReadAllText(configPath, Encoding.UTF8)
                : String.Empty;
            string[] lines = existing
                .Replace("\r\n", "\n")
                .Split('\n');
            List<string> body = new List<string>();
            bool inSection = false;
            bool skipSection = false;

            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("[", StringComparison.Ordinal))
                {
                    inSection = true;
                    string section = trimmed.TrimStart('[');
                    int close = section.IndexOf(']');
                    if (close >= 0)
                    {
                        section = section.Substring(0, close).Trim();
                    }
                    skipSection =
                        String.Equals(
                            section,
                            "model_providers.deepseek",
                            StringComparison.OrdinalIgnoreCase) ||
                        section.StartsWith(
                            "model_providers.deepseek.",
                            StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(
                            section,
                            "model_providers.fastagent_relay",
                            StringComparison.OrdinalIgnoreCase) ||
                        section.StartsWith(
                            "model_providers.fastagent_relay.",
                            StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(
                            section,
                            "profiles",
                            StringComparison.OrdinalIgnoreCase) ||
                        section.StartsWith(
                            "profiles.",
                            StringComparison.OrdinalIgnoreCase);
                    if (skipSection)
                    {
                        continue;
                    }
                }

                if (skipSection)
                {
                    continue;
                }
                if (!inSection &&
                    Regex.IsMatch(
                        trimmed,
                        @"^(model|model_provider|model_reasoning_effort|model_catalog_json|preferred_auth_method|forced_login_method)\s*=",
                        RegexOptions.CultureInvariant))
                {
                    continue;
                }
                if (Regex.IsMatch(
                    trimmed,
                    @"^experimental_bearer_token\s*=",
                    RegexOptions.CultureInvariant))
                {
                    continue;
                }
                body.Add(line);
            }

            while (body.Count > 0 && String.IsNullOrWhiteSpace(body[body.Count - 1]))
            {
                body.RemoveAt(body.Count - 1);
            }

            List<string> output = new List<string>();
            output.Add("model = \"" + EscapeToml(model) + "\"");
            output.Add("model_provider = \"" + RelayProviderId + "\"");
            output.Add("model_reasoning_effort = \"high\"");
            output.Add("preferred_auth_method = \"apikey\"");
            output.Add("forced_login_method = \"api\"");
            output.Add("");
            output.AddRange(body);
            output.Add("");
            output.Add("[model_providers." + RelayProviderId + "]");
            output.Add("name = \"FastAgent Relay\"");
            output.Add("base_url = \"" + EscapeToml(baseUrl) + "\"");
            output.Add("wire_api = \"responses\"");
            output.Add("requires_openai_auth = false");
            output.Add("");
            output.Add("[model_providers." + RelayProviderId + ".auth]");
            output.Add("command = \"" + EscapeToml(WindowsPowerShell.Path) + "\"");
            output.Add(
                "args = [\"-NoProfile\", \"-NonInteractive\", \"-ExecutionPolicy\", \"Bypass\", \"-File\", \"" +
                EscapeToml(helperPath) + "\"]");
            output.Add("timeout_ms = 10000");
            output.Add("refresh_interval_ms = 0");
            output.Add("");

            string temporaryPath = configPath + ".fast-agent.tmp";
            File.WriteAllText(
                temporaryPath,
                String.Join(Environment.NewLine, output.ToArray()) + Environment.NewLine,
                new UTF8Encoding(false));
            if (File.Exists(configPath))
            {
                File.Delete(configPath);
            }
            File.Move(temporaryPath, configPath);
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

