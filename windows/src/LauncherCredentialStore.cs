using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FastAgent
{
    internal sealed class LauncherCredentialStore
    {
        private readonly string directory;
        private readonly SecretStore secretStore;

        public LauncherCredentialStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FastAgent",
                "launcher"))
        {
        }

        public LauncherCredentialStore(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("directory");
            }
            this.directory = Path.GetFullPath(directory);
            secretStore = new SecretStore(this.directory);
        }

        public string ProfilePath
        {
            get { return Path.Combine(directory, "launcher-connection.json"); }
        }

        public string TokenHelperPath
        {
            get { return secretStore.TokenHelperPath; }
        }

        public LauncherCredentials Load()
        {
            if (!secretStore.HasStoredKey() || !File.Exists(ProfilePath))
            {
                return null;
            }

            Dictionary<string, object> root = new JavaScriptSerializer()
                .DeserializeObject(File.ReadAllText(ProfilePath, Encoding.UTF8))
                as Dictionary<string, object>;
            if (root == null)
            {
                return null;
            }

            return new LauncherCredentials
            {
                ApiKey = secretStore.Load(),
                RelayBaseUrl = root.ContainsKey("relay_base_url")
                    ? Convert.ToString(root["relay_base_url"])
                    : ErisedRelayApi.DefaultOrigin,
                RelayModel = root.ContainsKey("relay_model")
                    ? Convert.ToString(root["relay_model"])
                    : ErisedRelayApi.DefaultAgentModel,
                ClaudeModel = root.ContainsKey("claude_model")
                    ? Convert.ToString(root["claude_model"])
                    : ErisedRelayApi.DefaultClaudeModel
            };
        }

        public void Save(LauncherCredentials credentials)
        {
            if (credentials == null ||
                String.IsNullOrWhiteSpace(credentials.ApiKey) ||
                String.IsNullOrWhiteSpace(credentials.RelayBaseUrl) ||
                String.IsNullOrWhiteSpace(credentials.RelayModel))
            {
                throw new UserFacingException("启动器连接信息不完整，请重新填写。");
            }

            secretStore.Save(credentials.ApiKey);

            Dictionary<string, object> root = new Dictionary<string, object>();
            root["relay_base_url"] = ErisedRelayApi.NormalizeOrigin(
                credentials.RelayBaseUrl);
            root["relay_model"] = credentials.RelayModel.Trim();
            root["claude_model"] = String.IsNullOrWhiteSpace(credentials.ClaudeModel)
                ? ErisedRelayApi.DefaultClaudeModel
                : credentials.ClaudeModel.Trim();

            Directory.CreateDirectory(directory);
            File.WriteAllText(
                ProfilePath,
                new JavaScriptSerializer().Serialize(root),
                new UTF8Encoding(false));
        }
    }
}
