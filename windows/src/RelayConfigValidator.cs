using System;
using System.Net;

namespace FastAgent
{
    internal static class RelayConfigValidator
    {
        public static string NormalizeBaseUrl(string value, out string error)
        {
            error = null;
            string trimmed = (value ?? String.Empty).Trim();
            if (trimmed.Length == 0)
            {
                error = "请填写中转站 URL。";
                return null;
            }

            Uri uri;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                error = "中转站 URL 格式不正确，请填写完整的 https:// 地址。";
                return null;
            }
            if (!String.IsNullOrEmpty(uri.UserInfo) ||
                !String.IsNullOrEmpty(uri.Query) ||
                !String.IsNullOrEmpty(uri.Fragment))
            {
                error = "中转站 URL 不要包含账号、查询参数或 # 片段。";
                return null;
            }
            if (uri.Scheme == Uri.UriSchemeHttp &&
                !IsLocalHost(uri.Host))
            {
                error = "公网中转站必须使用 HTTPS；只有本机地址可以使用 HTTP。";
                return null;
            }
            return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        }

        public static string NormalizeModel(string value, out string error)
        {
            error = null;
            string trimmed = (value ?? String.Empty).Trim();
            if (trimmed.Length == 0)
            {
                error = "请填写中转站提供的 Model Name。";
                return null;
            }
            if (trimmed.Length > 160)
            {
                error = "Model Name 太长，请检查是否复制正确。";
                return null;
            }
            foreach (char character in trimmed)
            {
                if (Char.IsControl(character) || Char.IsWhiteSpace(character) ||
                    character == '"' || character == '\'')
                {
                    error = "Model Name 不能包含空格、引号或控制字符。";
                    return null;
                }
            }
            return trimmed;
        }

        private static bool IsLocalHost(string host)
        {
            if (String.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                host == "::1" ||
                host == "[::1]")
            {
                return true;
            }

            IPAddress address;
            return IPAddress.TryParse(host, out address) &&
                (IPAddress.IsLoopback(address) ||
                 (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                  (address.GetAddressBytes()[0] == 10 ||
                   (address.GetAddressBytes()[0] == 172 &&
                    address.GetAddressBytes()[1] >= 16 &&
                    address.GetAddressBytes()[1] <= 31) ||
                   (address.GetAddressBytes()[0] == 192 &&
                    address.GetAddressBytes()[1] == 168))));
        }
    }
}
