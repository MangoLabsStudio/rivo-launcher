using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace FastAgent
{
    internal static class EmbeddedAssets
    {
        private static Bitmap erisedaiMark;
        private static Bitmap chatGptLogo;
        private static Bitmap claudeLogo;

        public static Bitmap ErisedaiMark
        {
            get
            {
                if (erisedaiMark == null)
                {
                    erisedaiMark = LoadBitmap(
                        "FastAgent.Assets.erisedai-frontend-logo.png");
                }
                return erisedaiMark;
            }
        }

        public static Icon LoadAppIcon(int size)
        {
            using (Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(
                    "FastAgent.Assets.erisedai-frontend-favicon.ico"))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException(
                        "缺少 Rivo Launcher 图标资源。");
                }
                return new Icon(stream, new Size(size, size));
            }
        }

        public static Bitmap ChatGptLogo
        {
            get
            {
                if (chatGptLogo == null)
                {
                    chatGptLogo = LoadBitmap("FastAgent.Assets.chatgpt-icon.png");
                }
                return chatGptLogo;
            }
        }

        public static Bitmap ClaudeLogo
        {
            get
            {
                if (claudeLogo == null)
                {
                    claudeLogo = LoadBitmap("FastAgent.Assets.claude-icon.png");
                }
                return claudeLogo;
            }
        }

        private static Bitmap LoadBitmap(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    return null;
                }
                using (Image image = Image.FromStream(stream))
                {
                    return new Bitmap(image);
                }
            }
        }
    }
}
