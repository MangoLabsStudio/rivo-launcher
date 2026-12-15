using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FastAgent
{
    /// Codex remembers which provider a chat belongs to inside the chat's own
    /// session_meta line. Chats created before the relay was connected keep
    /// "openai" (or one of our older provider ids), so resuming them goes
    /// straight to api.openai.com even though config.toml points at Rivo.
    internal static class CodexSessions
    {
        private static readonly HashSet<string> LegacyProviders = new HashSet<string>(
            new[] { "openai", "erised", "erised_onboarding", "fastagent" },
            StringComparer.OrdinalIgnoreCase);

        internal sealed class Result
        {
            public int Changed;
            public int Skipped;
            public int Failed;
        }

        public static string SessionsRoot(string codexHome)
        {
            return Path.Combine(codexHome, "sessions");
        }

        public static Result MigrateProvider(
            string codexHome,
            string provider,
            string backupRoot,
            Action<string> log)
        {
            Result result = new Result();
            if (String.IsNullOrWhiteSpace(codexHome) || String.IsNullOrWhiteSpace(provider))
            {
                return result;
            }
            string root = SessionsRoot(codexHome);
            if (!Directory.Exists(root))
            {
                return result;
            }
            string[] files;
            try
            {
                files = Directory.GetFiles(root, "*.jsonl", SearchOption.AllDirectories);
            }
            catch
            {
                return result;
            }
            foreach (string file in files)
            {
                switch (MigrateFile(file, root, provider, backupRoot))
                {
                    case 1:
                        result.Changed++;
                        break;
                    case 0:
                        result.Skipped++;
                        break;
                    default:
                        result.Failed++;
                        break;
                }
            }
            if (log != null)
            {
                if (result.Changed > 0)
                {
                    log("已把 " + result.Changed + " 个历史会话的 provider 指向 Rivo。");
                }
                if (result.Failed > 0)
                {
                    log("有 " + result.Failed + " 个历史会话没能改写，继续使用原 provider。");
                }
            }
            return result;
        }

        // 1 = changed, 0 = skipped, -1 = failed
        private static int MigrateFile(
            string path,
            string root,
            string provider,
            string backupRoot)
        {
            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch
            {
                return -1;
            }
            int newline = Array.IndexOf(data, (byte)10);
            if (newline < 0)
            {
                return 0;
            }
            string firstLine = Encoding.UTF8.GetString(data, 0, newline);
            string current;
            try
            {
                Dictionary<string, object> meta =
                    new JavaScriptSerializer().DeserializeObject(firstLine)
                    as Dictionary<string, object>;
                if (meta == null || !meta.ContainsKey("type") ||
                    Convert.ToString(meta["type"]) != "session_meta")
                {
                    return 0;
                }
                Dictionary<string, object> payload =
                    meta.ContainsKey("payload")
                        ? meta["payload"] as Dictionary<string, object>
                        : null;
                if (payload == null || !payload.ContainsKey("model_provider"))
                {
                    return 0;
                }
                current = Convert.ToString(payload["model_provider"]);
            }
            catch
            {
                return 0;
            }
            if (String.IsNullOrWhiteSpace(current) ||
                String.Equals(current, provider, StringComparison.OrdinalIgnoreCase) ||
                !LegacyProviders.Contains(current))
            {
                return 0;
            }

            string needle = "\"model_provider\":\"" + current + "\"";
            int index = firstLine.IndexOf(needle, StringComparison.Ordinal);
            if (index < 0)
            {
                return -1;
            }
            string replaced = firstLine.Substring(0, index) +
                "\"model_provider\":\"" + provider + "\"" +
                firstLine.Substring(index + needle.Length);

            string relative = path.Substring(root.Length).TrimStart('\\', '/');
            string backup = Path.Combine(backupRoot, relative);
            string temporary = path + ".rivo-tmp";
            try
            {
                string backupDirectory = Path.GetDirectoryName(backup);
                if (!String.IsNullOrWhiteSpace(backupDirectory))
                {
                    Directory.CreateDirectory(backupDirectory);
                }
                if (!File.Exists(backup))
                {
                    File.Copy(path, backup, true);
                }
                byte[] head = Encoding.UTF8.GetBytes(replaced);
                byte[] tail = new byte[data.Length - newline];
                Array.Copy(data, newline, tail, 0, tail.Length);
                using (FileStream stream = new FileStream(
                    temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(head, 0, head.Length);
                    stream.Write(tail, 0, tail.Length);
                }
                File.Replace(temporary, path, null);
                return 1;
            }
            catch
            {
                try { File.Delete(temporary); }
                catch { }
                return -1;
            }
        }
    }
}
