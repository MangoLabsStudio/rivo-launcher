using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FastAgent
{
    internal static class ConnectionProfileStore
    {
        private static string ProfilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent",
                    "connection.json");
            }
        }

        public static ConnectionProfile Load()
        {
            try
            {
                if (!File.Exists(ProfilePath))
                {
                    return new ConnectionProfile();
                }
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> root =
                    serializer.DeserializeObject(
                        File.ReadAllText(ProfilePath, Encoding.UTF8))
                    as Dictionary<string, object>;
                if (root == null)
                {
                    return new ConnectionProfile();
                }
                bool useCustomRelay = root.ContainsKey("use_custom_relay") &&
                    Convert.ToBoolean(root["use_custom_relay"]);
                int version = root.ContainsKey("connection_version")
                    ? Convert.ToInt32(root["connection_version"])
                    : 1;
                ConnectionKind kind = ParseConnectionKind(
                    root.ContainsKey("connection_kind")
                        ? Convert.ToString(root["connection_kind"])
                        : null,
                    version,
                    useCustomRelay);
                return new ConnectionProfile
                {
                    ConnectionVersion = version,
                    ConnectionKind = kind,
                    UseCustomRelay = kind == ConnectionKind.CustomRelay,
                    RelayBaseUrl = root.ContainsKey("relay_base_url")
                        ? Convert.ToString(root["relay_base_url"])
                        : null,
                    RelayModel = root.ContainsKey("relay_model")
                        ? Convert.ToString(root["relay_model"])
                        : null,
                    ClaudeModel = root.ContainsKey("claude_model")
                        ? Convert.ToString(root["claude_model"])
                        : ErisedRelayApi.DefaultClaudeModel
                };
            }
            catch
            {
                return new ConnectionProfile();
            }
        }

        public static void Save(ConnectionProfile profile)
        {
            if (profile == null)
            {
                return;
            }
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["connection_version"] =
                profile.ConnectionVersion > 0
                    ? profile.ConnectionVersion
                    : ErisedConnection.ProfileVersion;
            root["connection_kind"] = profile.ConnectionKind.ToString();
            root["use_custom_relay"] =
                profile.ConnectionKind == ConnectionKind.CustomRelay;
            root["relay_base_url"] = profile.RelayBaseUrl ?? String.Empty;
            root["relay_model"] = profile.RelayModel ?? String.Empty;
            root["claude_model"] = String.IsNullOrWhiteSpace(profile.ClaudeModel)
                ? ErisedRelayApi.DefaultClaudeModel
                : profile.ClaudeModel;

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
            File.WriteAllText(
                ProfilePath,
                serializer.Serialize(root),
                new UTF8Encoding(false));
        }

        private static ConnectionKind ParseConnectionKind(
            string raw,
            int version,
            bool useCustomRelay)
        {
            ConnectionKind parsed;
            if (!String.IsNullOrWhiteSpace(raw) &&
                Enum.TryParse(raw, true, out parsed))
            {
                return parsed;
            }
            if (useCustomRelay)
            {
                return ConnectionKind.CustomRelay;
            }
            return version >= 2
                ? ConnectionKind.ErisedAI
                : ConnectionKind.DeepSeekOfficial;
        }
    }
}
