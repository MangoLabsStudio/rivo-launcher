using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace FastAgent
{
    internal static class OpenCodeApp
    {
        public static string ConfigPath()
        {
            return ConfigPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        public static string ConfigPath(string home)
        {
            return Path.Combine(home, ".config", "opencode", "opencode.json");
        }

        public static string DetectPath()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates =
            {
                Path.Combine(home, ".local", "bin", "opencode.exe"),
                Path.Combine(home, ".opencode", "bin", "opencode.exe")
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            return ToolLocator.FindOnPath("opencode.exe");
        }

        public static void ApplyRelay(
            string home,
            string baseUrl,
            string gptModel,
            string claudeModel,
            string apiKey)
        {
            if (String.IsNullOrWhiteSpace(home))
            {
                throw new UserFacingException("OpenCode 配置目录无效。");
            }
            string path = ConfigPath(home);
            Dictionary<string, object> root = ReadObject(path);
            root["$schema"] = "https://opencode.ai/config.json";
            root["model"] = "rivo/" + gptModel;
            Dictionary<string, object> models = new Dictionary<string, object>();
            Dictionary<string, object> gpt = new Dictionary<string, object>();
            gpt["name"] = gptModel;
            models[gptModel] = gpt;
            Dictionary<string, object> claude = new Dictionary<string, object>();
            claude["name"] = claudeModel;
            models[claudeModel] = claude;

            Dictionary<string, object> v1 = new Dictionary<string, object>();
            v1["npm"] = "@ai-sdk/openai-compatible";
            v1["name"] = "Rivo";
            Dictionary<string, object> v1Options = new Dictionary<string, object>();
            v1Options["baseURL"] = baseUrl;
            v1Options["apiKey"] = apiKey;
            v1["options"] = v1Options;
            v1["models"] = models;

            Dictionary<string, object> v2 = new Dictionary<string, object>();
            v2["name"] = "Rivo";
            v2["package"] = "@opencode/ai/providers/openai-compatible";
            Dictionary<string, object> v2Settings = new Dictionary<string, object>();
            v2Settings["baseURL"] = baseUrl;
            v2Settings["apiKey"] = apiKey;
            v2["settings"] = v2Settings;
            v2["models"] = models;

            Dictionary<string, object> provider = ChildObject(root, "provider");
            provider["rivo"] = v1;
            root["provider"] = provider;
            Dictionary<string, object> providers = ChildObject(root, "providers");
            providers["rivo"] = v2;
            root["providers"] = providers;
            WriteJson(path, root);
        }

        public static void InstallOrUpdate(Action<string> log)
        {
            string existing = DetectPath();
            if (!String.IsNullOrWhiteSpace(existing))
            {
                log("OpenCode is ready: " + existing);
                return;
            }
            log("正在下载 OpenCode…");
            string zipUrl = ZipUrl();
            string zip = Path.Combine(
                Path.GetTempPath(),
                "FastAgent",
                "opencode-windows.zip");
            CommunityDownload.Download(zipUrl, zip);
            string extract = Path.Combine(
                Path.GetTempPath(),
                "FastAgent",
                "opencode-" + Guid.NewGuid().ToString("N"));
            try
            {
                if (Directory.Exists(extract))
                {
                    Directory.Delete(extract, true);
                }
                ZipFile.ExtractToDirectory(zip, extract);
                string binary = FindFile(extract, "opencode.exe");
                if (String.IsNullOrWhiteSpace(binary))
                {
                    throw new UserFacingException("OpenCode 安装包里没有找到 opencode.exe。");
                }
                string installed = InstallCliBinary(binary, "opencode.exe");
                log("OpenCode installed at " + installed);
            }
            finally
            {
                try { File.Delete(zip); }
                catch { }
                try
                {
                    if (Directory.Exists(extract))
                    {
                        Directory.Delete(extract, true);
                    }
                }
                catch { }
            }
        }

        public static void Launch()
        {
            string path = DetectPath();
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new UserFacingException("尚未找到 OpenCode，请重新执行一键接入。");
            }
            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                WorkingDirectory = Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile)
            });
        }

        public static string ZipUrl()
        {
            return "https://github.com/anomalyco/opencode/releases/latest/download/opencode-windows-" +
                (CommunityDownload.IsArm64() ? "arm64" : "x64") +
                ".zip";
        }

        private static Dictionary<string, object> ReadObject(string path)
        {
            if (!File.Exists(path))
            {
                return new Dictionary<string, object>();
            }
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (String.IsNullOrWhiteSpace(text))
            {
                return new Dictionary<string, object>();
            }
            Dictionary<string, object> root =
                new JavaScriptSerializer().DeserializeObject(text)
                as Dictionary<string, object>;
            if (root == null)
            {
                throw new UserFacingException(
                    "现有 OpenCode 设置不是合法 JSON。为避免覆盖，安装已停止。");
            }
            return root;
        }

        private static Dictionary<string, object> ChildObject(
            Dictionary<string, object> root,
            string key)
        {
            if (root.ContainsKey(key))
            {
                Dictionary<string, object> child =
                    root[key] as Dictionary<string, object>;
                if (child != null)
                {
                    return child;
                }
            }
            return new Dictionary<string, object>();
        }

        private static void WriteJson(string path, Dictionary<string, object> root)
        {
            string directory = Path.GetDirectoryName(path);
            if (!String.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            if (File.Exists(path))
            {
                string backup = Path.Combine(
                    directory,
                    "opencode.erised.bak.json");
                File.Copy(path, backup, true);
            }
            File.WriteAllText(path, JsonPrettyPrinter.Serialize(root), new UTF8Encoding(false));
        }

        private static string FindFile(string root, string name)
        {
            if (File.Exists(Path.Combine(root, name)))
            {
                return Path.Combine(root, name);
            }
            foreach (string candidate in Directory.GetFiles(
                root,
                name,
                SearchOption.AllDirectories))
            {
                return candidate;
            }
            return null;
        }

        private static string InstallCliBinary(string source, string name)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string bin = Path.Combine(home, ".local", "bin");
            Directory.CreateDirectory(bin);
            string destination = Path.Combine(bin, name);
            File.Copy(source, destination, true);
            return destination;
        }
    }

    internal static class WorkBuddyApp
    {
        public const string VendorName = "OpenAI";

        public static string ConfigPath()
        {
            return ConfigPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        public static string ConfigPath(string home)
        {
            if (String.IsNullOrWhiteSpace(home))
            {
                throw new UserFacingException("WorkBuddy 配置目录无效。");
            }
            return Path.Combine(home, ".workbuddy", "models.json");
        }

        public static bool IsInstalled()
        {
            string local = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string programFiles = Environment.GetFolderPath(
                Environment.SpecialFolder.ProgramFiles);
            string[] candidates =
            {
                Path.Combine(local, "Programs", "WorkBuddy", "WorkBuddy.exe"),
                Path.Combine(programFiles, "WorkBuddy", "WorkBuddy.exe")
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return true;
                }
            }
            return false;
        }

        /// WorkBuddy 只支持 OpenAI Chat Completions 协议，自定义模型存的是完整地址。
        public static string ChatCompletionsUrl(string baseUrl)
        {
            string value = (baseUrl ?? String.Empty).Trim();
            while (value.EndsWith("/", StringComparison.Ordinal))
            {
                value = value.Substring(0, value.Length - 1);
            }
            if (value.Length == 0)
            {
                throw new UserFacingException("中转站地址无效。");
            }
            if (value.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
            return value + "/chat/completions";
        }

        public static void ApplyRelay(
            string home,
            string baseUrl,
            string gptModel,
            string claudeModel,
            string apiKey)
        {
            string endpoint = ChatCompletionsUrl(baseUrl);
            string path = ConfigPath(home);
            Dictionary<string, object> root = ReadObject(path);

            List<string> wanted = new List<string>();
            foreach (string model in new[] { gptModel, claudeModel })
            {
                if (!String.IsNullOrWhiteSpace(model) && !wanted.Contains(model))
                {
                    wanted.Add(model);
                }
            }

            List<object> models = new List<object>();
            IList existing = root.ContainsKey("models") ? root["models"] as IList : null;
            if (existing != null)
            {
                foreach (object entry in existing)
                {
                    Dictionary<string, object> dict = entry as Dictionary<string, object>;
                    if (dict != null &&
                        dict.ContainsKey("id") &&
                        dict.ContainsKey("vendor") &&
                        wanted.Contains(Convert.ToString(dict["id"])) &&
                        Convert.ToString(dict["vendor"]) == VendorName)
                    {
                        continue;
                    }
                    models.Add(entry);
                }
            }
            foreach (string model in wanted)
            {
                Dictionary<string, object> entry = new Dictionary<string, object>();
                entry["id"] = model;
                entry["name"] = model;
                entry["vendor"] = VendorName;
                entry["url"] = endpoint;
                entry["apiKey"] = apiKey;
                entry["maxInputTokens"] = 200000;
                entry["maxOutputTokens"] = 8192;
                models.Add(entry);
            }
            root["models"] = models;

            List<object> available = new List<object>();
            IList existingAvailable =
                root.ContainsKey("availableModels") ? root["availableModels"] as IList : null;
            if (existingAvailable != null)
            {
                foreach (object model in existingAvailable)
                {
                    available.Add(model);
                }
            }
            foreach (string model in wanted)
            {
                if (!available.Contains(model))
                {
                    available.Add(model);
                }
            }
            root["availableModels"] = available;

            WriteJson(path, root);
        }

        private static Dictionary<string, object> ReadObject(string path)
        {
            if (!File.Exists(path))
            {
                return new Dictionary<string, object>();
            }
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (String.IsNullOrWhiteSpace(text))
            {
                return new Dictionary<string, object>();
            }
            Dictionary<string, object> root =
                new JavaScriptSerializer().DeserializeObject(text)
                as Dictionary<string, object>;
            if (root == null)
            {
                throw new UserFacingException(
                    "现有 WorkBuddy 配置不是合法 JSON。为避免覆盖，安装已停止。");
            }
            return root;
        }

        private static void WriteJson(string path, Dictionary<string, object> root)
        {
            string directory = Path.GetDirectoryName(path);
            if (!String.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            if (File.Exists(path))
            {
                File.Copy(path, Path.Combine(directory, "models.rivo.bak.json"), true);
            }
            File.WriteAllText(
                path,
                JsonPrettyPrinter.Serialize(root),
                new UTF8Encoding(false));
        }
    }

    internal static class T3CodeApp
    {
        public static string SettingsPath()
        {
            return SettingsPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        public static string SettingsPath(string home)
        {
            string overrideHome = Environment.GetEnvironmentVariable("T3CODE_HOME");
            if (!String.IsNullOrWhiteSpace(overrideHome))
            {
                return Path.Combine(overrideHome, "userdata", "settings.json");
            }
            return Path.Combine(home, ".t3", "userdata", "settings.json");
        }

        public static string RivoCodexHome()
        {
            return RivoCodexHome(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        public static string RivoCodexHome(string home)
        {
            return Path.Combine(home, ".codex-rivo");
        }

        public static string DetectPath()
        {
            string localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            string programFiles = Environment.GetFolderPath(
                Environment.SpecialFolder.ProgramFiles);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates =
            {
                Path.Combine(localAppData, "Programs", "T3 Code", "T3 Code.exe"),
                Path.Combine(localAppData, "Programs", "t3-code", "T3 Code.exe"),
                Path.Combine(programFiles, "T3 Code", "T3 Code.exe"),
                Path.Combine(home, ".local", "bin", "t3.exe")
            };
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            return ToolLocator.FindOnPath("t3.exe");
        }

        public static void ApplyRelay(
            string home,
            string anthropicOrigin,
            string openAiBase,
            string gptModel,
            string claudeModel,
            string apiKey,
            string helperPath,
            bool includeOpenCode)
        {
            if (String.IsNullOrWhiteSpace(home))
            {
                throw new UserFacingException("T3 Code 配置目录无效。");
            }
            string path = SettingsPath(home);
            Dictionary<string, object> root = ReadObject(path);
            Dictionary<string, object> instances = ChildObject(root, "providerInstances");
            instances["rivo-claude"] = ClaudeInstance(anthropicOrigin, claudeModel, apiKey);
            string codexHome = RivoCodexHome(home);
            instances["rivo-codex"] = CodexInstance(codexHome);
            if (includeOpenCode)
            {
                Dictionary<string, object> opencode = new Dictionary<string, object>();
                opencode["driver"] = "opencode";
                opencode["displayName"] = "Rivo OpenCode";
                opencode["enabled"] = true;
                instances["rivo-opencode"] = opencode;
            }
            root["providerInstances"] = instances;
            WriteJson(path, root);
            CodexConfigPatcher.ApplyRelay(
                Path.Combine(codexHome, "config.toml"),
                helperPath,
                openAiBase,
                gptModel,
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent",
                    "backups",
                    "codex-rivo"));
        }

        public static void InstallOrUpdate(Action<string> log)
        {
            string existing = DetectPath();
            if (!String.IsNullOrWhiteSpace(existing))
            {
                log("T3 Code is ready: " + existing);
                return;
            }
            if (TryWinget(log))
            {
                return;
            }
            log("正在从 GitHub 下载 T3 Code…");
            GitHubAsset asset = GitHubRelease.LatestAsset(
                "pingdotgg/t3code",
                delegate(string name)
                {
                    string lowered = name.ToLowerInvariant();
                    string suffix = CommunityDownload.IsArm64()
                        ? "-arm64.exe"
                        : "-x64.exe";
                    return lowered.Contains("t3-code") &&
                        lowered.EndsWith(suffix) &&
                        !lowered.Contains("blockmap");
                });
            string setup = Path.Combine(
                Path.GetTempPath(),
                "FastAgent",
                asset.Name);
            CommunityDownload.Download(asset.Url, setup);
            try
            {
                ProcessResult result = ProcessRunner.Run(
                    setup,
                    "/S",
                    null,
                    delegate(string line) { log(line); },
                    TimeSpan.FromMinutes(10));
                if (result.ExitCode != 0 || String.IsNullOrWhiteSpace(DetectPath()))
                {
                    InstallCliZip(log);
                }
            }
            finally
            {
                try { File.Delete(setup); }
                catch { }
            }
            if (String.IsNullOrWhiteSpace(DetectPath()))
            {
                throw new UserFacingException("T3 Code 安装完成，但没有找到启动文件。");
            }
        }

        public static void Launch()
        {
            string path = DetectPath();
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new UserFacingException("尚未找到 T3 Code，请重新执行一键接入。");
            }
            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true
            });
        }

        private static Dictionary<string, object> ClaudeInstance(
            string origin,
            string model,
            string apiKey)
        {
            Dictionary<string, object> instance = new Dictionary<string, object>();
            instance["driver"] = "claudeAgent";
            instance["displayName"] = "Rivo Claude";
            instance["enabled"] = true;
            ArrayList environment = new ArrayList();
            environment.Add(Env("ANTHROPIC_BASE_URL", origin, false));
            environment.Add(Env("ANTHROPIC_AUTH_TOKEN", apiKey, true));
            environment.Add(Env("ANTHROPIC_API_KEY", "", false));
            environment.Add(Env("ANTHROPIC_MODEL", model, false));
            instance["environment"] = environment;
            return instance;
        }

        private static Dictionary<string, object> CodexInstance(string codexHome)
        {
            Dictionary<string, object> instance = new Dictionary<string, object>();
            instance["driver"] = "codex";
            instance["displayName"] = "Rivo Codex";
            instance["enabled"] = true;
            ArrayList environment = new ArrayList();
            environment.Add(Env("CODEX_HOME", codexHome, false));
            instance["environment"] = environment;
            Dictionary<string, object> config = new Dictionary<string, object>();
            config["codexHome"] = codexHome;
            instance["config"] = config;
            return instance;
        }

        private static Dictionary<string, object> Env(
            string name,
            string value,
            bool sensitive)
        {
            Dictionary<string, object> item = new Dictionary<string, object>();
            item["name"] = name;
            item["value"] = value;
            item["sensitive"] = sensitive;
            return item;
        }

        private static bool TryWinget(Action<string> log)
        {
            string winget = ToolLocator.FindWinget();
            if (String.IsNullOrWhiteSpace(winget))
            {
                return false;
            }
            log("正在通过 Windows 应用安装器安装 T3 Code");
            ProcessResult result;
            try
            {
                result = ProcessRunner.Run(
                    winget,
                    "install --id T3Tools.T3Code --exact --source winget --silent " +
                    "--accept-package-agreements --accept-source-agreements " +
                    "--disable-interactivity --nowarn",
                    null,
                    delegate(string line) { log(line); },
                    TimeSpan.FromMinutes(20));
            }
            catch (Exception exception)
            {
                log("WinGet 安装 T3 Code 失败：" + exception.Message);
                return false;
            }
            return (result.ExitCode == 0 || result.ExitCode == -1978335189) &&
                !String.IsNullOrWhiteSpace(DetectPath());
        }

        private static void InstallCliZip(Action<string> log)
        {
            GitHubAsset asset;
            try
            {
                asset = GitHubRelease.LatestAsset(
                    "pingdotgg/t3code",
                    delegate(string name)
                    {
                        string lowered = name.ToLowerInvariant();
                        string arch = CommunityDownload.IsArm64() ? "arm64" : "x64";
                        return lowered.Contains("win32-" + arch) &&
                            lowered.EndsWith(".zip");
                    });
            }
            catch
            {
                return;
            }
            log("正在安装 T3 CLI…");
            string zip = Path.Combine(Path.GetTempPath(), "FastAgent", asset.Name);
            CommunityDownload.Download(asset.Url, zip);
            string extract = Path.Combine(
                Path.GetTempPath(),
                "FastAgent",
                "t3-" + Guid.NewGuid().ToString("N"));
            try
            {
                ZipFile.ExtractToDirectory(zip, extract);
                string binary = null;
                foreach (string name in new[] { "t3.exe", "t3" })
                {
                    string[] matches = Directory.GetFiles(
                        extract,
                        name,
                        SearchOption.AllDirectories);
                    if (matches.Length > 0)
                    {
                        binary = matches[0];
                        break;
                    }
                }
                if (String.IsNullOrWhiteSpace(binary))
                {
                    return;
                }
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string bin = Path.Combine(home, ".local", "bin");
                Directory.CreateDirectory(bin);
                File.Copy(binary, Path.Combine(bin, "t3.exe"), true);
            }
            finally
            {
                try { File.Delete(zip); }
                catch { }
                try
                {
                    if (Directory.Exists(extract))
                    {
                        Directory.Delete(extract, true);
                    }
                }
                catch { }
            }
        }

        private static Dictionary<string, object> ReadObject(string path)
        {
            if (!File.Exists(path))
            {
                return new Dictionary<string, object>();
            }
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (String.IsNullOrWhiteSpace(text))
            {
                return new Dictionary<string, object>();
            }
            Dictionary<string, object> root =
                new JavaScriptSerializer().DeserializeObject(text)
                as Dictionary<string, object>;
            if (root == null)
            {
                throw new UserFacingException(
                    "现有 T3 Code 设置不是合法 JSON。为避免覆盖，安装已停止。");
            }
            return root;
        }

        private static Dictionary<string, object> ChildObject(
            Dictionary<string, object> root,
            string key)
        {
            if (root.ContainsKey(key))
            {
                Dictionary<string, object> child =
                    root[key] as Dictionary<string, object>;
                if (child != null)
                {
                    return child;
                }
            }
            return new Dictionary<string, object>();
        }

        private static void WriteJson(string path, Dictionary<string, object> root)
        {
            string directory = Path.GetDirectoryName(path);
            if (!String.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            if (File.Exists(path))
            {
                File.Copy(path, Path.Combine(directory, "settings.erised.bak.json"), true);
            }
            File.WriteAllText(path, JsonPrettyPrinter.Serialize(root), new UTF8Encoding(false));
        }
    }

    internal sealed class GitHubAsset
    {
        public string Name;
        public string Url;
        public string Version;
    }

    internal static class GitHubRelease
    {
        public static GitHubAsset LatestAsset(string repo, Predicate<string> match)
        {
            string json = CommunityDownload.DownloadText(
                "https://api.github.com/repos/" + repo + "/releases/latest");
            Dictionary<string, object> root =
                new JavaScriptSerializer().DeserializeObject(json)
                as Dictionary<string, object>;
            if (root == null)
            {
                throw new UserFacingException("GitHub 版本清单无法解析。");
            }
            string version = root.ContainsKey("tag_name")
                ? Convert.ToString(root["tag_name"])
                : "latest";
            if (version != null && version.StartsWith("v", StringComparison.Ordinal))
            {
                version = version.Substring(1);
            }
            ArrayList assets = root.ContainsKey("assets")
                ? root["assets"] as ArrayList
                : null;
            if (assets == null)
            {
                throw new UserFacingException("GitHub 版本清单里没有安装包。");
            }
            foreach (object item in assets)
            {
                Dictionary<string, object> asset = item as Dictionary<string, object>;
                if (asset == null)
                {
                    continue;
                }
                string name = asset.ContainsKey("name")
                    ? Convert.ToString(asset["name"])
                    : "";
                if (!match(name))
                {
                    continue;
                }
                string url = asset.ContainsKey("browser_download_url")
                    ? Convert.ToString(asset["browser_download_url"])
                    : null;
                if (String.IsNullOrWhiteSpace(url))
                {
                    continue;
                }
                GitHubAsset found = new GitHubAsset();
                found.Name = name;
                found.Url = url;
                found.Version = version;
                return found;
            }
            throw new UserFacingException("GitHub 最新版本里没有匹配当前系统的安装包。");
        }
    }

    internal static class CommunityDownload
    {
        public static bool IsArm64()
        {
            string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
            if (String.Equals(arch, "ARM64", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            string wow = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432");
            return String.Equals(wow, "ARM64", StringComparison.OrdinalIgnoreCase);
        }

        public static string Download(string url, string targetPath)
        {
            string directory = Path.GetDirectoryName(targetPath);
            if (!String.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            Uri uri = new Uri(url, UriKind.Absolute);
            if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                throw new UserFacingException("安装源必须使用 HTTPS。");
            }
            using (WebClient client = new WebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "Rivo-Launcher/1.0";
                client.Headers[HttpRequestHeader.Accept] = "application/octet-stream";
                client.DownloadFile(uri, targetPath);
            }
            return targetPath;
        }

        public static string DownloadText(string url)
        {
            Uri uri = new Uri(url, UriKind.Absolute);
            if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                throw new UserFacingException("安装源必须使用 HTTPS。");
            }
            using (WebClient client = new WebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "Rivo-Launcher/1.0";
                client.Headers[HttpRequestHeader.Accept] = "application/json";
                return client.DownloadString(uri);
            }
        }
    }
}
