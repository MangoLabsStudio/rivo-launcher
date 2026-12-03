using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace FastAgent
{
    internal static class ShortcutService
    {
        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(
            uint eventId,
            uint flags,
            IntPtr item1,
            IntPtr item2);

        public static void Create(IList<string> warnings)
        {
            Create(null, warnings);
        }

        public static void Create(InstallRequest request, IList<string> warnings)
        {
            string applicationPath = EnsureStableApplication(warnings);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            RemoveLegacyShortcuts(desktop, warnings);
            CreateLink(
                Path.Combine(desktop, ErisedConnection.ProductName + ".lnk"),
                "",
                ErisedConnection.ProductName + "，AI 客户端安装、配置与更新",
                applicationPath,
                null,
                SafeIconPath(
                    delegate { return ShortcutIconService.ErisedPath; },
                    warnings),
                warnings);

            bool includeChatGpt = request == null || request.InstallChatGpt;
            bool includeClaude = request == null || request.InstallClaudeCode;
            ChatGptAppInfo chatGpt = includeChatGpt
                ? ChatGptApp.Detect()
                : new ChatGptAppInfo();
            if (includeChatGpt &&
                chatGpt.IsInstalled &&
                !String.IsNullOrWhiteSpace(chatGpt.PackageFamilyName))
            {
                string explorer = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "explorer.exe");
                CreateLink(
                    Path.Combine(desktop, "ChatGPT.lnk"),
                    "shell:AppsFolder\\" + chatGpt.PackageFamilyName + "!App",
                    "ChatGPT 桌面版",
                    explorer,
                    null,
                    SafeIconPath(
                        delegate { return ShortcutIconService.ChatGptPath; },
                        warnings),
                    warnings);
            }

            if (includeClaude)
            {
                string claudePath = ToolLocator.FindClaude();
                if (!String.IsNullOrWhiteSpace(claudePath))
                {
                    CreateLink(
                        Path.Combine(desktop, "Claude Code.lnk"),
                        "",
                        "Claude Code",
                        claudePath,
                        Environment.GetFolderPath(
                            Environment.SpecialFolder.UserProfile),
                        SafeIconPath(
                            delegate { return ShortcutIconService.ClaudePath; },
                            warnings),
                        warnings);
                }
            }
            if (request != null && request.InstallOpenCode)
            {
                string openCodePath = OpenCodeApp.DetectPath();
                if (!String.IsNullOrWhiteSpace(openCodePath))
                {
                    CreateLink(
                        Path.Combine(desktop, "OpenCode.lnk"),
                        "",
                        "OpenCode",
                        openCodePath,
                        Environment.GetFolderPath(
                            Environment.SpecialFolder.UserProfile),
                        null,
                        warnings);
                }
            }
            if (request != null && request.InstallT3)
            {
                string t3Path = T3CodeApp.DetectPath();
                if (!String.IsNullOrWhiteSpace(t3Path))
                {
                    CreateLink(
                        Path.Combine(desktop, "T3 Code.lnk"),
                        "",
                        "T3 Code",
                        t3Path,
                        Environment.GetFolderPath(
                            Environment.SpecialFolder.UserProfile),
                        null,
                        warnings);
                }
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        private static void CreateLink(
            string shortcutPath,
            string arguments,
            string description,
            string applicationPath,
            string workingDirectory,
            string iconPath,
            IList<string> warnings)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    throw new InvalidOperationException("Windows Script Host 不可用。");
                }
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });
                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember(
                    "TargetPath",
                    System.Reflection.BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[] { applicationPath });
                shortcutType.InvokeMember(
                    "Arguments",
                    System.Reflection.BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[] { arguments });
                shortcutType.InvokeMember(
                    "WorkingDirectory",
                    System.Reflection.BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[]
                    {
                        String.IsNullOrWhiteSpace(workingDirectory)
                            ? Path.GetDirectoryName(applicationPath)
                            : workingDirectory
                    });
                shortcutType.InvokeMember(
                    "Description",
                    System.Reflection.BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[] { description });
                shortcutType.InvokeMember(
                    "IconLocation",
                    System.Reflection.BindingFlags.SetProperty,
                    null,
                    shortcut,
                    new object[]
                    {
                        String.IsNullOrWhiteSpace(iconPath)
                            ? applicationPath + ",0"
                            : iconPath + ",0"
                    });
                shortcutType.InvokeMember(
                    "Save",
                    System.Reflection.BindingFlags.InvokeMethod,
                    null,
                    shortcut,
                    null);
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
            catch (Exception exception)
            {
                warnings.Add("桌面快捷方式创建失败：" + exception.Message);
            }
        }

        private static string SafeIconPath(
            Func<string> resolve,
            IList<string> warnings)
        {
            try
            {
                return resolve();
            }
            catch (Exception exception)
            {
                warnings.Add("客户端快捷方式图标准备失败：" + exception.Message);
                return null;
            }
        }

        private static string EnsureStableApplication(IList<string> warnings)
        {
            string currentPath = System.Reflection.Assembly.GetEntryAssembly().Location;
            try
            {
                string appDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FastAgent",
                    "app");
                Directory.CreateDirectory(appDirectory);
                string stablePath = Path.Combine(appDirectory, ErisedConnection.ProductName + ".exe");
                if (!String.Equals(
                    Path.GetFullPath(currentPath),
                    Path.GetFullPath(stablePath),
                    StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(currentPath, stablePath, true);
                }
                string legacyApp = Path.Combine(appDirectory, "极速Agent.exe");
                if (!String.Equals(
                    Path.GetFullPath(legacyApp),
                    Path.GetFullPath(stablePath),
                    StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(legacyApp))
                {
                    File.Delete(legacyApp);
                }
                return stablePath;
            }
            catch (Exception exception)
            {
                warnings.Add("稳定应用目录创建失败，快捷方式将使用当前文件位置：" + exception.Message);
                return currentPath;
            }
        }

        private static void RemoveLegacyShortcuts(string desktop, IList<string> warnings)
        {
            string[] desktopShortcuts =
            {
                Path.Combine(desktop, "极速 Agent.lnk"),
                Path.Combine(desktop, "Erised AI Launcher.exe.lnk"),
                Path.Combine(desktop, "Erised AI Launcher.lnk"),
                Path.Combine(desktop, "Rivo Launcher.exe.lnk"),
                Path.Combine(desktop, "Codex · DeepSeek.lnk"),
                Path.Combine(desktop, "Claude Code · DeepSeek.lnk")
            };
            foreach (string path in desktopShortcuts)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception exception)
                {
                    warnings.Add("旧快捷方式清理失败：" + exception.Message);
                }
            }

            try
            {
                string programRoot = Environment.GetFolderPath(
                    Environment.SpecialFolder.Programs);
                string[] oldStartMenus =
                {
                    Path.Combine(programRoot, "极速 Agent"),
                    Path.Combine(programRoot, "Erised AI Launcher")
                };
                foreach (string oldStartMenu in oldStartMenus)
                {
                    if (!Directory.Exists(oldStartMenu))
                    {
                        continue;
                    }
                    foreach (string file in Directory.GetFiles(oldStartMenu))
                    {
                        if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                        {
                            File.Delete(file);
                        }
                    }
                    if (Directory.GetFileSystemEntries(oldStartMenu).Length == 0)
                    {
                        Directory.Delete(oldStartMenu);
                    }
                }
            }
            catch (Exception exception)
            {
                warnings.Add("旧开始菜单入口清理失败：" + exception.Message);
            }
        }

    }
}
