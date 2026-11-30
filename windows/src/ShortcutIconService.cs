using System;
using System.IO;
using System.Reflection;

namespace FastAgent
{
    internal static class ShortcutIconService
    {
        public static string ErisedPath
        {
            get
            {
                return Ensure(
                    "FastAgent.Assets.erisedai-frontend-favicon.ico",
                    "erisedai.ico");
            }
        }

        public static string ChatGptPath
        {
            get
            {
                return Ensure(
                    "FastAgent.Assets.chatgpt-icon.ico",
                    "chatgpt.ico");
            }
        }

        public static string ClaudePath
        {
            get
            {
                return Ensure(
                    "FastAgent.Assets.claude-icon.ico",
                    "claude.ico");
            }
        }

        private static string Ensure(string resourceName, string fileName)
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FastAgent",
                "icons");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, fileName);
            using (Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException(
                        "缺少客户端图标资源：" + resourceName);
                }
                using (FileStream output = new FileStream(
                    path,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.Read))
                {
                    stream.CopyTo(output);
                }
            }
            return path;
        }
    }
}
