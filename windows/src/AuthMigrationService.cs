using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace FastAgent
{
    internal sealed class AuthMigrationSession
    {
        public string BackupDirectory;
        public string ManifestPath;
        public bool CleanupPerformed;
    }

    internal static class AuthMigrationService
    {
        private const string BackupVersion = "auth-migration-v1";
        private static readonly string[] AuthEnvironmentNames =
        {
            "ANTHROPIC_AUTH_TOKEN",
            "ANTHROPIC_API_KEY",
            "ANTHROPIC_BASE_URL",
            "OPENAI_API_KEY",
            "OPENAI_BASE_URL"
        };

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr window,
            uint message,
            UIntPtr wParam,
            string lParam,
            uint flags,
            uint timeout,
            out UIntPtr result);

        public static AuthMigrationSession CleanAndMigrate(
            InstallRequest request,
            Action<string> log)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }
            AuthMigrationSession session = CreateBackupOnly(request, log);
            try
            {
                return ApplyCleanups(request, session, log);
            }
            catch
            {
                Restore(session, log);
                throw;
            }
        }

        internal static AuthMigrationSession CreateBackupOnly(
            InstallRequest request,
            Action<string> log)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }
            return CreateBackup(request, log);
        }

        internal static AuthMigrationSession ApplyCleanups(
            InstallRequest request,
            AuthMigrationSession session,
            Action<string> log)
        {
            EnsureClientsStopped(request);
            RunOfficialLogout(request, log);
            RemoveAuthFiles(request, log);
            string[] environmentNames = SelectedAuthEnvironmentNames(request);
            RemoveConflictingEnvironmentVariables(environmentNames, log);
            PatchPowerShellProfiles(environmentNames, log);
            CleanupCredentialManagerTargets(request, log);
            session.CleanupPerformed = true;
            return session;
        }

        internal static void RunEncryptionSelfTest()
        {
            byte[] clear = Encoding.UTF8.GetBytes(
                "auth-migration-round-trip-" + Guid.NewGuid().ToString("N"));
            byte[] encrypted = Protect(clear);
            byte[] restored = Unprotect(encrypted);
            try
            {
                if (!String.Equals(
                    Encoding.UTF8.GetString(restored),
                    Encoding.UTF8.GetString(clear),
                    StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "auth migration backup encryption failed");
                }
            }
            finally
            {
                Array.Clear(clear, 0, clear.Length);
                Array.Clear(encrypted, 0, encrypted.Length);
                Array.Clear(restored, 0, restored.Length);
            }
        }

        public static void Restore(
            AuthMigrationSession session,
            Action<string> log)
        {
            if (session == null ||
                String.IsNullOrWhiteSpace(session.ManifestPath) ||
                !File.Exists(session.ManifestPath))
            {
                return;
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> manifest =
                serializer.DeserializeObject(
                    File.ReadAllText(session.ManifestPath, Encoding.UTF8))
                as Dictionary<string, object>;
            if (manifest == null)
            {
                throw new UserFacingException(
                    "鉴权迁移备份清单损坏，无法自动恢复。");
            }

            RestoreEnvironment(manifest, session.BackupDirectory, log);
            IEnumerable files = manifest.ContainsKey("files")
                ? manifest["files"] as IEnumerable
                : null;
            if (files != null)
            {
                foreach (object raw in files)
                {
                    Dictionary<string, object> entry =
                        raw as Dictionary<string, object>;
                    if (entry == null ||
                        !entry.ContainsKey("path") ||
                        !entry.ContainsKey("payload") ||
                        !entry.ContainsKey("existed"))
                    {
                        continue;
                    }
                    string targetPath = Convert.ToString(entry["path"]);
                    bool existed = Convert.ToBoolean(entry["existed"]);
                    if (!existed)
                    {
                        if (File.Exists(targetPath))
                        {
                            File.Delete(targetPath);
                        }
                        continue;
                    }

                    string payload = Path.Combine(
                        session.BackupDirectory,
                        Convert.ToString(entry["payload"]));
                    byte[] clear = Unprotect(File.ReadAllBytes(payload));
                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                    File.WriteAllBytes(targetPath, clear);
                    Array.Clear(clear, 0, clear.Length);
                }
            }
            log("已恢复迁移前的配置文件、登录缓存和环境变量。");
        }

        private static AuthMigrationSession CreateBackup(
            InstallRequest request,
            Action<string> log)
        {
            string root = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "FastAgent",
                "backups",
                "auth-migration",
                DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" +
                Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);

            List<string> paths = KnownBackupPaths(request);
            List<object> files = new List<object>();
            int index = 0;
            foreach (string path in paths)
            {
                index++;
                string payloadName = "files/" + index + ".dpapi";
                bool existed = File.Exists(path);
                Dictionary<string, object> entry =
                    new Dictionary<string, object>();
                entry["path"] = path;
                entry["existed"] = existed;
                entry["payload"] = payloadName;
                if (existed)
                {
                    byte[] clear = File.ReadAllBytes(path);
                    entry["sha256"] = ComputeSha256(clear);
                    byte[] encrypted = Protect(clear);
                    Array.Clear(clear, 0, clear.Length);
                    string payloadPath = Path.Combine(root, payloadName);
                    Directory.CreateDirectory(Path.GetDirectoryName(payloadPath));
                    File.WriteAllBytes(payloadPath, encrypted);
                    Array.Clear(encrypted, 0, encrypted.Length);
                }
                files.Add(entry);
            }

            Dictionary<string, object> environment =
                new Dictionary<string, object>();
            List<string> presentEnvironment = new List<string>();
            foreach (string name in AuthEnvironmentNames)
            {
                string value = Environment.GetEnvironmentVariable(
                    name,
                    EnvironmentVariableTarget.User);
                environment[name] = value;
                if (!String.IsNullOrWhiteSpace(value))
                {
                    presentEnvironment.Add(name);
                }
            }
            byte[] environmentJson = Encoding.UTF8.GetBytes(
                new JavaScriptSerializer().Serialize(environment));
            byte[] environmentEncrypted = Protect(environmentJson);
            Array.Clear(environmentJson, 0, environmentJson.Length);
            File.WriteAllBytes(
                Path.Combine(root, "environment.dpapi"),
                environmentEncrypted);
            Array.Clear(environmentEncrypted, 0, environmentEncrypted.Length);

            Dictionary<string, object> manifest =
                new Dictionary<string, object>();
            manifest["version"] = BackupVersion;
            manifest["created_at"] = DateTime.Now.ToString("o");
            manifest["files"] = files.ToArray();
            manifest["environment_present"] = presentEnvironment.ToArray();
            string manifestPath = Path.Combine(root, "manifest.json");
            File.WriteAllText(
                manifestPath,
                new JavaScriptSerializer().Serialize(manifest),
                new UTF8Encoding(false));

            log(
                "已创建迁移前备份：" + root +
                (presentEnvironment.Count == 0
                    ? ""
                    : "；发现冲突环境变量 " +
                        presentEnvironment.Count + " 项"));
            return new AuthMigrationSession
            {
                BackupDirectory = root,
                ManifestPath = manifestPath
            };
        }

        private static List<string> KnownBackupPaths(InstallRequest request)
        {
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

            HashSet<string> paths = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            if (request.InstallChatGpt)
            {
                AddPath(paths, Path.Combine(codexHome, "config.toml"));
                AddPath(paths, Path.Combine(codexHome, "auth.json"));
            }
            if (request.InstallClaudeCode)
            {
                AddPath(paths, Path.Combine(claudeHome, "settings.json"));
                AddPath(paths, Path.Combine(claudeHome, ".credentials.json"));
                AddPath(paths, Path.Combine(claudeHome, ".claude.json"));
                AddPath(paths, Path.Combine(home, ".claude.json"));
            }
            if (request.InstallOpenCode)
            {
                AddPath(paths, OpenCodeApp.ConfigPath(home));
            }
            if (request.InstallT3)
            {
                AddPath(paths, T3CodeApp.SettingsPath(home));
                AddPath(paths, Path.Combine(T3CodeApp.RivoCodexHome(home), "config.toml"));
                AddPath(paths, Path.Combine(T3CodeApp.RivoCodexHome(home), "auth.json"));
            }
            AddPath(paths, Path.Combine(home, ".cc-switch", "settings.json"));
            AddPath(paths, Path.Combine(home, ".cc-switch", "live-state.json"));
            AddPath(paths, Path.Combine(home, ".cc-switch", "config.json"));
            foreach (string profile in PowerShellProfilePaths(home))
            {
                if (File.Exists(profile))
                {
                    AddPath(paths, profile);
                }
            }
            return new List<string>(paths);
        }

        private static void AddPath(HashSet<string> paths, string path)
        {
            if (!String.IsNullOrWhiteSpace(path))
            {
                paths.Add(Path.GetFullPath(path));
            }
        }

        private static IEnumerable<string> PowerShellProfilePaths(string home)
        {
            string documents = Environment.GetFolderPath(
                Environment.SpecialFolder.MyDocuments);
            string[] paths =
            {
                Path.Combine(documents, "WindowsPowerShell", "profile.ps1"),
                Path.Combine(documents, "WindowsPowerShell", "Microsoft.PowerShell_profile.ps1"),
                Path.Combine(documents, "PowerShell", "profile.ps1"),
                Path.Combine(documents, "PowerShell", "Microsoft.PowerShell_profile.ps1"),
                Path.Combine(documents, "WindowsPowerShell", "Microsoft.VSCode_profile.ps1")
            };
            return paths;
        }

        internal static string[] RequiredProcessNames(InstallRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }
            List<string> names = new List<string>();
            if (request.InstallChatGpt)
            {
                names.Add("ChatGPT");
                names.Add("OpenAI.Codex");
                names.Add("codex");
            }
            if (request.InstallClaudeCode)
            {
                names.Add("claude");
            }
            if (request.InstallOpenCode)
            {
                names.Add("opencode");
            }
            if (request.InstallT3)
            {
                names.Add("T3 Code");
                names.Add("t3");
            }
            return names.ToArray();
        }

        private static string[] SelectedAuthEnvironmentNames(
            InstallRequest request)
        {
            List<string> names = new List<string>();
            if (request.InstallClaudeCode)
            {
                names.Add("ANTHROPIC_AUTH_TOKEN");
                names.Add("ANTHROPIC_API_KEY");
                names.Add("ANTHROPIC_BASE_URL");
            }
            if (request.InstallChatGpt)
            {
                names.Add("OPENAI_API_KEY");
                names.Add("OPENAI_BASE_URL");
            }
            return names.ToArray();
        }

        private static void EnsureClientsStopped(InstallRequest request)
        {
            string[] names = RequiredProcessNames(request);
            foreach (string name in names)
            {
                Process[] processes = Process.GetProcessesByName(name);
                try
                {
                    if (processes.Length > 0)
                    {
                        throw new UserFacingException(
                            "检测到 " + name +
                            " 正在运行。请完全退出后重新执行一键安装并配置。");
                    }
                }
                finally
                {
                    foreach (Process process in processes)
                    {
                        process.Dispose();
                    }
                }
            }
        }

        private static void RunOfficialLogout(
            InstallRequest request,
            Action<string> log)
        {
            if (request.InstallChatGpt)
            {
                string codex = ToolLocator.FindCodex();
                if (!String.IsNullOrWhiteSpace(codex))
                {
                    ProcessResult result = ProcessRunner.Run(
                        codex,
                        "logout",
                        null,
                        null,
                        TimeSpan.FromSeconds(30));
                    if (result.ExitCode != 0)
                    {
                        log(
                            "Codex 官方 logout 未完成：" +
                            (LastUsefulLine(result.StandardError, result.StandardOutput) ??
                                "未知错误"));
                    }
                    else
                    {
                        log("已执行 Codex 官方 logout。");
                    }
                }
            }

            if (request.InstallClaudeCode)
            {
                string claude = ToolLocator.FindClaude();
                if (!String.IsNullOrWhiteSpace(claude))
                {
                    ProcessResult result = ProcessRunner.Run(
                        claude,
                        "auth logout",
                        null,
                        null,
                        TimeSpan.FromSeconds(30));
                    if (result.ExitCode != 0)
                    {
                        log(
                            "Claude Code 官方 logout 未完成：" +
                            (LastUsefulLine(result.StandardError, result.StandardOutput) ??
                                "未知错误"));
                    }
                    else
                    {
                        log("已执行 Claude Code 官方 logout。");
                    }
                }
            }
        }

        private static void RemoveAuthFiles(
            InstallRequest request,
            Action<string> log)
        {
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

            if (request.InstallChatGpt)
            {
                DeleteFile(Path.Combine(codexHome, "auth.json"), log);
            }
            if (request.InstallClaudeCode)
            {
                DeleteFile(Path.Combine(claudeHome, ".credentials.json"), log);
            }
        }

        private static void DeleteFile(string path, Action<string> log)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    log("已清理旧鉴权文件：" + path);
                }
            }
            catch (Exception exception)
            {
                throw new UserFacingException(
                    "无法清理旧鉴权文件：" + path,
                    exception);
            }
        }

        private static void RemoveConflictingEnvironmentVariables(
            string[] names,
            Action<string> log)
        {
            foreach (string name in names)
            {
                try
                {
                    Environment.SetEnvironmentVariable(
                        name,
                        null,
                        EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable(
                        name,
                        null,
                        EnvironmentVariableTarget.Process);
                }
                catch (Exception exception)
                {
                    throw new UserFacingException(
                        "无法清理冲突环境变量 " + name,
                        exception);
                }
            }
            BroadcastEnvironmentChange();
            log("已清理会抢占新配置的用户环境变量。");
        }

        private static void PatchPowerShellProfiles(
            string[] environmentNames,
            Action<string> log)
        {
            string home = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            int changed = 0;
            foreach (string path in PowerShellProfilePaths(home))
            {
                if (!File.Exists(path))
                {
                    continue;
                }
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                List<string> kept = new List<string>();
                bool fileChanged = false;
                foreach (string line in lines)
                {
                    bool conflict = false;
                    foreach (string name in environmentNames)
                    {
                        if (IsAuthEnvironmentAssignment(line, name))
                        {
                            conflict = true;
                            break;
                        }
                    }
                    if (conflict)
                    {
                        fileChanged = true;
                    }
                    else
                    {
                        kept.Add(line);
                    }
                }
                if (!fileChanged)
                {
                    continue;
                }
                string temporary = path + ".fast-agent.tmp";
                File.WriteAllLines(
                    temporary,
                    kept.ToArray(),
                    new UTF8Encoding(false));
                File.Delete(path);
                File.Move(temporary, path);
                changed++;
            }
            if (changed > 0)
            {
                log("已清理 " + changed + " 个 PowerShell Profile 中的冲突变量。");
            }
        }

        private static bool IsAuthEnvironmentAssignment(
            string line,
            string name)
        {
            string trimmed = (line ?? String.Empty).Trim();
            if (trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                return false;
            }
            string envPrefix = "$env:" + name;
            if (trimmed.StartsWith(envPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string remainder = trimmed.Substring(envPrefix.Length).TrimStart();
                return remainder.StartsWith("=", StringComparison.Ordinal);
            }
            string commandPrefix =
                "[Environment]::SetEnvironmentVariable(";
            return trimmed.StartsWith(
                    commandPrefix,
                    StringComparison.OrdinalIgnoreCase) &&
                trimmed.IndexOf(
                    "\"" + name + "\"",
                    StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void CleanupCredentialManagerTargets(
            InstallRequest request,
            Action<string> log)
        {
            string cmdkey = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "cmdkey.exe");
            if (!File.Exists(cmdkey))
            {
                return;
            }
            ProcessResult result = ProcessRunner.Run(
                cmdkey,
                "/list",
                null,
                null,
                TimeSpan.FromSeconds(15));
            string[] lines = result.StandardOutput.Split(
                new[] { '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                int targetIndex = line.IndexOf(
                    "target=",
                    StringComparison.OrdinalIgnoreCase);
                if (targetIndex < 0)
                {
                    continue;
                }
                string target = line.Substring(targetIndex + "target=".Length).Trim();
                bool codexTarget = request.InstallChatGpt &&
                    target.EndsWith(
                        ".codex",
                        StringComparison.OrdinalIgnoreCase);
                bool claudeTarget = request.InstallClaudeCode &&
                    target.IndexOf(
                        "Claude Code-credentials",
                        StringComparison.OrdinalIgnoreCase) >= 0;
                if (codexTarget || claudeTarget)
                {
                    ProcessResult deleteResult = ProcessRunner.Run(
                        cmdkey,
                        "/delete:" + target.Replace("\"", String.Empty),
                        null,
                        null,
                        TimeSpan.FromSeconds(15));
                    if (deleteResult.ExitCode == 0)
                    {
                        log("已清理 Windows 鉴权条目：" + target);
                    }
                    else
                    {
                        log(
                            "注意：Windows Credential Manager 仍存在鉴权条目 " +
                            target +
                            "；请重新打开客户端或联系支持人工清理。");
                    }
                }
            }
        }

        private static void RestoreEnvironment(
            Dictionary<string, object> manifest,
            string backupDirectory,
            Action<string> log)
        {
            string environmentPath = Path.Combine(
                backupDirectory,
                "environment.dpapi");
            if (!File.Exists(environmentPath))
            {
                return;
            }
            byte[] clear = Unprotect(File.ReadAllBytes(environmentPath));
            try
            {
                string json = Encoding.UTF8.GetString(clear);
                Dictionary<string, object> values =
                    new JavaScriptSerializer().DeserializeObject(json)
                    as Dictionary<string, object>;
                if (values == null)
                {
                    return;
                }
                foreach (KeyValuePair<string, object> pair in values)
                {
                    Environment.SetEnvironmentVariable(
                        pair.Key,
                        pair.Value == null ? null : Convert.ToString(pair.Value),
                        EnvironmentVariableTarget.User);
                }
                BroadcastEnvironmentChange();
            }
            finally
            {
                Array.Clear(clear, 0, clear.Length);
            }
        }

        private static byte[] Protect(byte[] clear)
        {
            return ProtectedData.Protect(
                clear,
                Encoding.UTF8.GetBytes(BackupVersion),
                DataProtectionScope.CurrentUser);
        }

        private static byte[] Unprotect(byte[] encrypted)
        {
            return ProtectedData.Unprotect(
                encrypted,
                Encoding.UTF8.GetBytes(BackupVersion),
                DataProtectionScope.CurrentUser);
        }

        private static string ComputeSha256(byte[] bytes)
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] digest = sha256.ComputeHash(bytes);
                StringBuilder builder = new StringBuilder(digest.Length * 2);
                foreach (byte value in digest)
                {
                    builder.Append(value.ToString("x2"));
                }
                return builder.ToString();
            }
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
                    return line;
                }
            }
            return null;
        }

        private static void BroadcastEnvironmentChange()
        {
            UIntPtr ignored;
            SendMessageTimeout(
                new IntPtr(0xffff),
                0x001A,
                UIntPtr.Zero,
                "Environment",
                0x0002,
                5000,
                out ignored);
        }
    }
}
