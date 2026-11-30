using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FastAgent
{
    internal sealed class ClaudeSettingsStore
    {
        private readonly string settingsPath;
        private readonly string helperPath;

        public ClaudeSettingsStore(string homeDirectory, string helperPath)
        {
            string configRoot = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (String.IsNullOrWhiteSpace(configRoot))
            {
                configRoot = Path.Combine(homeDirectory, ".claude");
            }
            settingsPath = Path.Combine(configRoot, "settings.json");
            this.helperPath = helperPath;
        }

        public string SettingsPath
        {
            get { return settingsPath; }
        }

        public void Apply(string model)
        {
            string chatModel = model.IndexOf("pro", StringComparison.OrdinalIgnoreCase) >= 0
                ? "claude-opus-4-7"
                : "claude-sonnet-4-5";
            ApplySettings(
                "https://api.deepseek.com/anthropic",
                chatModel,
                "claude-haiku-4-5");
        }

        public void ApplyRelay(string model, string baseUrl)
        {
            ApplySettings(
                baseUrl,
                model,
                model);
        }

        private void ApplySettings(
            string baseUrl,
            string chatModel,
            string smallModel)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));

            Dictionary<string, object> root = new Dictionary<string, object>();
            if (File.Exists(settingsPath))
            {
                string existing = File.ReadAllText(settingsPath, Encoding.UTF8);
                if (!String.IsNullOrWhiteSpace(existing))
                {
                    try
                    {
                        JavaScriptSerializer serializer = new JavaScriptSerializer();
                        root = serializer.DeserializeObject(existing) as Dictionary<string, object>;
                    }
                    catch (Exception exception)
                    {
                        throw new UserFacingException(
                            "现有 Claude Code 设置不是有效 JSON。为避免破坏配置，安装已停止。",
                            exception);
                    }
                    if (root == null)
                    {
                        throw new UserFacingException(
                            "现有 Claude Code 设置格式不受支持。为避免破坏配置，安装已停止。");
                    }
                    BackupExistingSettings();
                }
            }

            Dictionary<string, object> env;
            object existingEnv;
            if (root.TryGetValue("env", out existingEnv))
            {
                env = existingEnv as Dictionary<string, object>;
                if (env == null)
                {
                    throw new UserFacingException(
                        "现有 Claude Code 的 env 设置不是对象。为避免破坏配置，安装已停止。");
                }
            }
            else
            {
                env = new Dictionary<string, object>();
                root["env"] = env;
            }

            env["ANTHROPIC_BASE_URL"] = baseUrl;
            env["ANTHROPIC_MODEL"] = chatModel;
            env["ANTHROPIC_DEFAULT_OPUS_MODEL"] = chatModel;
            env["ANTHROPIC_DEFAULT_SONNET_MODEL"] = chatModel;
            env["ANTHROPIC_DEFAULT_HAIKU_MODEL"] = smallModel;
            env["CLAUDE_CODE_SUBAGENT_MODEL"] = chatModel;
            env["CLAUDE_CODE_EFFORT_LEVEL"] = "max";
            env["CLAUDE_CODE_AUTO_COMPACT_WINDOW"] = "786432";
            env.Remove("ANTHROPIC_AUTH_TOKEN");
            env.Remove("ANTHROPIC_API_KEY");

            string quotedHelper = "\"" + helperPath.Replace("\"", "\\\"") + "\"";
            root["apiKeyHelper"] =
                "\"" + WindowsPowerShell.Path.Replace("\"", "\\\"") + "\" " +
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " +
                quotedHelper;

            string output = JsonPrettyPrinter.Serialize(root);
            string temporaryPath = settingsPath + ".fast-agent.tmp";
            File.WriteAllText(temporaryPath, output, new UTF8Encoding(false));
            if (File.Exists(settingsPath))
            {
                File.Delete(settingsPath);
            }
            File.Move(temporaryPath, settingsPath);
        }

        private void BackupExistingSettings()
        {
            string backup = settingsPath + ".fast-agent-original-backup";
            if (!File.Exists(backup))
            {
                File.Copy(settingsPath, backup, false);
            }
        }
    }
}

