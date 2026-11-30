using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FastAgent
{
    internal static class ErisedRelayApi
    {
        public const string DefaultOrigin = "https://api.rivoapi.ai";
        public const string DefaultAgentModel = "gpt-5.6-luna";
        public const string DefaultClientModel = "gpt-6.1-sol";
        public const string DefaultClaudeModel = "claude-sonnet-5";
        public const string DefaultModel = DefaultClientModel;
        public const string ProductUserAgent = "Rivo-Launcher/1.0";

        public static readonly string[] Models =
        {
            "gpt-5.6-luna",
            "gpt-5.6-sol",
            "gpt-5.6-terra",
            "gpt-6.1-sol",
            "gpt-6-astra",
            "gpt-6-luna",
            "gpt-6-sol"
        };

        public static string AsSecret(string raw)
        {
            if (String.IsNullOrWhiteSpace(raw))
            {
                return "";
            }
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
            return "sk-" + trimmed;
        }

        public static bool IsOfficialRelayHost(string host)
        {
            if (String.IsNullOrWhiteSpace(host))
            {
                return false;
            }
            string lowered = host.Trim().ToLowerInvariant();
            return lowered == "api.rivoapi.ai" || lowered == "api.erisedai.com";
        }

        public static ConnectionKind Classify(string origin)
        {
            Uri uri;
            if (!Uri.TryCreate(
                    origin == null ? "" : origin.Trim(),
                    UriKind.Absolute,
                    out uri) ||
                String.IsNullOrWhiteSpace(uri.Host))
            {
                return ConnectionKind.CustomRelay;
            }
            if (String.Equals(
                uri.Host,
                "api.deepseek.com",
                StringComparison.OrdinalIgnoreCase))
            {
                return ConnectionKind.DeepSeekOfficial;
            }
            if (IsOfficialRelayHost(uri.Host))
            {
                return ConnectionKind.ErisedAI;
            }
            return ConnectionKind.CustomRelay;
        }

        public static string PreferredGPTModel(IList<string> ids)
        {
            string[] preferred =
            {
                "gpt-6.1-sol",
                "gpt-6.2-sol",
                "gpt-6-sol",
                "gpt-5.6-sol",
                "gpt-6-astra",
                "gpt-6.1-terra",
                "gpt-5.6-luna"
            };
            return FirstMatch(ids, preferred, "gpt", DefaultClientModel);
        }

        public static string PreferredClaudeModel(IList<string> ids)
        {
            string[] preferred =
            {
                "claude-sonnet-5",
                "claude-sonnet-5-5",
                "claude-opus-5",
                "claude-opus-5-5",
                "claude-sonnet-4-6",
                "claude-fable-5"
            };
            return FirstMatch(ids, preferred, "claude", DefaultClaudeModel);
        }

        public static string NormalizeOrigin(string value)
        {
            if (String.IsNullOrWhiteSpace(value))
            {
                throw new UserFacingException("请填写中转站地址。");
            }
            Uri uri;
            if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out uri) ||
                !String.Equals(
                    uri.Scheme,
                    "https",
                    StringComparison.OrdinalIgnoreCase) ||
                !String.IsNullOrWhiteSpace(uri.Query) ||
                !String.IsNullOrWhiteSpace(uri.Fragment))
            {
                throw new UserFacingException(
                    "中转站地址必须是完整的 HTTPS 地址。");
            }

            string builder = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
            if (builder.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            {
                builder = builder.Substring(0, builder.Length - 3);
            }
            if (String.IsNullOrWhiteSpace(uri.Host))
            {
                throw new UserFacingException("中转站地址缺少域名。");
            }
            return builder;
        }

        public static string OpenAiBase(string origin)
        {
            return NormalizeOrigin(origin).TrimEnd('/') + "/v1";
        }

        public static List<string> Validate(
            string apiKey,
            string origin)
        {
            return Validate(apiKey, origin, "");
        }

        public static List<string> Validate(
            string apiKey,
            string origin,
            string model)
        {
            string secret = AsSecret(apiKey);
            if (!SecretStore.IsPlausibleRelayKey(secret))
            {
                throw new UserFacingException(
                    "API Key 不完整，请重新复制后再试。");
            }
            string trimmedModel = model == null ? "" : model.Trim();

            string normalizedOrigin = NormalizeOrigin(origin);
            try
            {
                ServicePointManager.SecurityProtocol |=
                    SecurityProtocolType.Tls12;
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(25);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd(
                        ProductUserAgent);
                    client.DefaultRequestHeaders.Authorization =
                        new AuthenticationHeaderValue("Bearer", secret);
                    HttpResponseMessage response = client
                        .GetAsync(OpenAiBase(normalizedOrigin) + "/models")
                        .GetAwaiter()
                        .GetResult();
                    if (!response.IsSuccessStatusCode)
                    {
                        if ((int)response.StatusCode == 401 ||
                            (int)response.StatusCode == 403)
                        {
                            throw new UserFacingException(
                                "Rivo API Key 无效，或当前账号没有模型权限。");
                        }
                        if ((int)response.StatusCode == 429)
                        {
                            throw new UserFacingException(
                                "Rivo 接口请求太频繁，请稍后再试。");
                        }
                        throw new UserFacingException(
                            "Rivo 暂时无法验证 Key，请稍后重试。");
                    }

                    string json = response.Content
                        .ReadAsStringAsync()
                        .GetAwaiter()
                        .GetResult();
                    Dictionary<string, object> root =
                        new JavaScriptSerializer().DeserializeObject(json)
                        as Dictionary<string, object>;
                    IEnumerable data = root != null && root.ContainsKey("data")
                        ? root["data"] as IEnumerable
                        : null;
                    List<string> available = new List<string>();
                    if (data != null)
                    {
                        foreach (object raw in data)
                        {
                            Dictionary<string, object> item =
                                raw as Dictionary<string, object>;
                            if (item != null && item.ContainsKey("id"))
                            {
                                string id = Convert.ToString(item["id"]);
                                if (!String.IsNullOrWhiteSpace(id))
                                {
                                    available.Add(id.Trim());
                                }
                            }
                        }
                    }
                    if (available.Count == 0)
                    {
                        throw new UserFacingException(
                            "Key 有效，但当前账号没有可用模型。请检查分组、订阅和模型渠道。");
                    }
                    if (!String.IsNullOrWhiteSpace(trimmedModel) &&
                        !available.Contains(trimmedModel))
                    {
                        throw new UserFacingException(
                            "当前 Key 没有模型 " + trimmedModel +
                            " 的访问权限，请重新选择模型。");
                    }
                    return available;
                }
            }
            catch (UserFacingException)
            {
                throw;
            }
            catch (TaskCanceledException)
            {
                throw new UserFacingException(
                    "连接 Rivo 超时，请检查网络后重试。");
            }
            catch (HttpRequestException exception)
            {
                throw new UserFacingException(
                    "无法连接 Rivo，请检查网络或代理设置后重试。",
                    exception);
            }
        }

        private static string FirstMatch(
            IList<string> ids,
            string[] preferred,
            string prefix,
            string fallback)
        {
            if (ids != null)
            {
                for (int i = 0; i < preferred.Length; i++)
                {
                    if (ContainsId(ids, preferred[i]))
                    {
                        return preferred[i];
                    }
                }
                for (int i = 0; i < ids.Count; i++)
                {
                    string id = ids[i];
                    if (!String.IsNullOrWhiteSpace(id) &&
                        id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return id;
                    }
                }
            }
            return fallback;
        }

        private static bool ContainsId(IList<string> ids, string value)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == value)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
