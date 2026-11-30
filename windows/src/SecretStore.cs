using System;
using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FastAgent
{
    internal sealed class SecretStore
    {
        private readonly string baseDirectory;

        public SecretStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FastAgent"))
        {
        }

        public SecretStore(string baseDirectory)
        {
            if (String.IsNullOrWhiteSpace(baseDirectory))
            {
                throw new ArgumentException("baseDirectory");
            }
            this.baseDirectory = Path.GetFullPath(baseDirectory);
        }

        public string BaseDirectory
        {
            get { return baseDirectory; }
        }

        public string KeyPath
        {
            get { return Path.Combine(baseDirectory, "deepseek.key"); }
        }

        public string TokenHelperPath
        {
            get { return Path.Combine(baseDirectory, "read-deepseek-token.ps1"); }
        }

        public bool HasStoredKey()
        {
            return File.Exists(KeyPath);
        }

        public void Save(string apiKey)
        {
            if (!IsStorageSafeKey(apiKey))
            {
                throw new UserFacingException("API Key 格式不正确，请检查是否复制完整。");
            }

            Directory.CreateDirectory(baseDirectory);
            byte[] clear = Encoding.UTF8.GetBytes(apiKey.Trim());
            byte[] entropy = GetEntropy();
            byte[] protectedBytes;
            try
            {
                protectedBytes = ProtectedData.Protect(clear, entropy, DataProtectionScope.CurrentUser);
            }
            finally
            {
                Array.Clear(clear, 0, clear.Length);
            }

            string temporaryPath = KeyPath + ".tmp";
            File.WriteAllBytes(temporaryPath, protectedBytes);
            Array.Clear(protectedBytes, 0, protectedBytes.Length);

            if (File.Exists(KeyPath))
            {
                File.SetAttributes(KeyPath, FileAttributes.Normal);
                File.Delete(KeyPath);
            }
            File.Move(temporaryPath, KeyPath);
            File.SetAttributes(KeyPath, FileAttributes.Hidden);
            WriteTokenHelper();
        }

        public string Load()
        {
            if (!File.Exists(KeyPath))
            {
                return null;
            }

            byte[] protectedBytes = File.ReadAllBytes(KeyPath);
            byte[] clear = null;
            try
            {
                clear = ProtectedData.Unprotect(
                    protectedBytes,
                    GetEntropy(),
                    DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(clear).Trim();
            }
            catch (CryptographicException exception)
            {
                throw new UserFacingException(
                    "已保存的 API Key 无法解密。请重新输入 Key。",
                    exception);
            }
            finally
            {
                Array.Clear(protectedBytes, 0, protectedBytes.Length);
                if (clear != null)
                {
                    Array.Clear(clear, 0, clear.Length);
                }
            }
        }

        public void Delete()
        {
            if (File.Exists(KeyPath))
            {
                File.SetAttributes(KeyPath, FileAttributes.Normal);
                File.Delete(KeyPath);
            }
            if (File.Exists(TokenHelperPath))
            {
                File.Delete(TokenHelperPath);
            }
        }

        public string RunTokenHelper()
        {
            if (!File.Exists(TokenHelperPath))
            {
                throw new UserFacingException("本机密钥读取组件缺失，请重新运行安装。");
            }

            ProcessResult result = ProcessRunner.Run(
                WindowsPowerShell.Path,
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" +
                TokenHelperPath.Replace("\"", "\\\"") + "\"",
                null,
                null,
                TimeSpan.FromSeconds(15));
            if (result.ExitCode != 0)
            {
                throw new UserFacingException("读取本机加密密钥失败，请重新输入 API Key。");
            }
            return result.StandardOutput.Trim();
        }

        public static bool IsPlausibleKey(string apiKey)
        {
            return IsStorageSafeKey(apiKey) &&
                apiKey.Trim().StartsWith("sk-", StringComparison.Ordinal);
        }

        public static bool IsPlausibleRelayKey(string apiKey)
        {
            if (!IsStorageSafeKey(apiKey))
            {
                return false;
            }
            return apiKey.Trim().Length >= 8;
        }

        private static bool IsStorageSafeKey(string apiKey)
        {
            if (String.IsNullOrWhiteSpace(apiKey))
            {
                return false;
            }
            string trimmed = apiKey.Trim();
            return trimmed.Length >= 8 &&
                trimmed.Length <= 512 &&
                trimmed.IndexOfAny(new[] { '\r', '\n', '\0', '"' }) < 0;
        }

        private void WriteTokenHelper()
        {
            string escapedKeyPath = KeyPath.Replace("'", "''");
            string helper =
                "$ErrorActionPreference = 'Stop'\r\n" +
                "Add-Type -AssemblyName System.Security\r\n" +
                "$keyPath = '" + escapedKeyPath + "'\r\n" +
                "$entropy = [Text.Encoding]::UTF8.GetBytes('FastAgent.DeepSeek.v1')\r\n" +
                "$cipher = [IO.File]::ReadAllBytes($keyPath)\r\n" +
                "$clear = [Security.Cryptography.ProtectedData]::Unprotect($cipher, $entropy, [Security.Cryptography.DataProtectionScope]::CurrentUser)\r\n" +
                "[Console]::Out.Write([Text.Encoding]::UTF8.GetString($clear))\r\n";
            File.WriteAllText(TokenHelperPath, helper, new UTF8Encoding(false));
        }

        private static byte[] GetEntropy()
        {
            return Encoding.UTF8.GetBytes("FastAgent.DeepSeek.v1");
        }
    }
}

